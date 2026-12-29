#!/usr/bin/env bash
# POC-10 verification: build the service image, sign it with cosign,
# run it rootless with a read-only root filesystem and one data volume,
# prove a restart keeps queued deliveries, and confirm HTTPS works.
#
# Usage: bash spikes/POC-10/verify.sh
# Requires: docker, python3 with cbor2 + pynacl, cosign on PATH (or $COSIGN).
set -euo pipefail

HERE="$(cd "$(dirname "$0")" && pwd)"
REPO="$(cd "$HERE/../.." && pwd)"
IMAGE="localhost/private-notes-poc10:spike"
REGISTRY_IMAGE="127.0.0.1:5000/private-notes-poc10:1"
NAME="poc10-smoke"
REGNAME="poc10-registry"
PORT=18080
HTTPS_PORT=18443
SETUP_TOKEN="poc10-setup-token-not-a-secret"
COSIGN="${COSIGN:-cosign}"

# cygpath -m gives C:/... paths so docker -v and --env-file args are not
# mangled by MSYS path conversion (container-side paths must stay POSIX).
DATA_DIR="$(cygpath -m "$(mktemp -d)")"
STATE_FILE="$(mktemp -u --suffix=.json)"
KEYDIR="$(mktemp -d)"
CERTDIR="$(cygpath -m "$(mktemp -d)")"
mkdir -p "$DATA_DIR"

cleanup() {
  docker rm -f "$NAME" >/dev/null 2>&1 || true
  docker rm -f "$REGNAME" >/dev/null 2>&1 || true
  rm -rf "$DATA_DIR" "$KEYDIR" "$CERTDIR"
  rm -f "$STATE_FILE"
}
trap cleanup EXIT

step() { printf '\n=== %s ===\n' "$*"; }

step "build image with SBOM attestation and publish to local registry"
docker rm -f "$REGNAME" >/dev/null 2>&1 || true
docker run -d --name "$REGNAME" -p 127.0.0.1:5000:5000 registry:2 >/dev/null
for i in $(seq 1 30); do
  curl -sf http://127.0.0.1:5000/v2/ >/dev/null 2>&1 && break || sleep 1
done
# buildx + syft scanner attaches an SPDX SBOM attestation to the image index.
docker buildx build --sbom=true --provenance=false \
  -f "$HERE/Dockerfile" -t "$REGISTRY_IMAGE" --push "$REPO" >/dev/null
MANIFEST_DIGEST="$(docker buildx imagetools inspect "$REGISTRY_IMAGE" --format '{{.Manifest.Digest}}')"
DIGEST="$REGISTRY_IMAGE@$MANIFEST_DIGEST"
echo "registry digest: $DIGEST"
docker buildx imagetools inspect "$REGISTRY_IMAGE" | grep -iE "attestation|sbom" || true
# Run the exact artifact the registry serves: pull it and tag for the run steps.
docker pull "$REGISTRY_IMAGE" >/dev/null
docker tag "$REGISTRY_IMAGE" "$IMAGE"
IMAGE_ID="$(docker image inspect "$IMAGE" --format '{{.Id}}')"
echo "pulled image ID: $IMAGE_ID"
PULLED_REFDIGEST="$(docker image inspect "$IMAGE" --format '{{range .RepoDigests}}{{println .}}{{end}}' | grep "$MANIFEST_DIGEST" || true)"
[ -n "$PULLED_REFDIGEST" ] && echo "ok: pulled image repo digest matches registry manifest digest"

step "sign image with cosign (local key pair, no transparency log)"
export COSIGN_PASSWORD="poc10-test-only"
"$COSIGN" generate-key-pair --output-key-prefix "$KEYDIR/cosign" >/dev/null 2>&1
# cosign v3 requires a signing config; an empty one means no transparency log.
"$COSIGN" signing-config create --out "$KEYDIR/signing-config.json" >/dev/null 2>&1
"$COSIGN" sign --key "$KEYDIR/cosign.key" --allow-insecure-registry \
  --signing-config "$KEYDIR/signing-config.json" "$DIGEST"
"$COSIGN" verify --key "$KEYDIR/cosign.pub" --allow-insecure-registry \
  --rekor-threshold=0 "$DIGEST"
echo "signature verified"

step "run container: non-root, read-only rootfs, one data volume, tmpfs /tmp"
docker run -d --name "$NAME" --read-only \
  --tmpfs /tmp:rw,noexec,nosuid,size=64m \
  -p 127.0.0.1:$PORT:8080 \
  -v "$DATA_DIR:/data" \
  -e "Pn__SetupToken=$SETUP_TOKEN" \
  "$IMAGE" >/dev/null
sleep 2

step "container hardening checks"
RUN_USER="$(docker inspect --format '{{.Config.User}}' "$IMAGE")"
echo "image USER: $RUN_USER"
[ "$RUN_USER" = "pn" ]
if docker exec "$NAME" sh -c 'touch /readonly-test' 2>/dev/null; then
  echo "FAIL: root filesystem is writable"; exit 1
else
  echo "ok: root filesystem is read-only (touch /readonly-test failed)"
fi
UID_IN_CONTAINER="$(docker exec "$NAME" id -u)"
echo "runtime uid: $UID_IN_CONTAINER"
[ "$UID_IN_CONTAINER" != "0" ]

step "smoke test: vault, pairing, signed item upload, inbox"
python "$HERE/smoke.py" setup "http://127.0.0.1:$PORT" "$STATE_FILE" "$SETUP_TOKEN"

step "restart container (same data volume)"
docker restart "$NAME" >/dev/null
sleep 2

step "verify queued delivery, ack and blob survived restart"
python "$HERE/smoke.py" verify "http://127.0.0.1:$PORT" "$STATE_FILE"

step "HTTPS check: self-signed cert, TLS listener"
printf 'ASPNETCORE_URLS=https://+:8443\nASPNETCORE_Kestrel__Certificates__Default__Path=/run/secrets/cert.pfx\nASPNETCORE_Kestrel__Certificates__Default__Password=poc10\n' > "$CERTDIR/env"
MSYS_NO_PATHCONV=1 openssl req -x509 -newkey rsa:2048 \
  -keyout "$CERTDIR/key.pem" -out "$CERTDIR/cert.pem" \
  -days 1 -nodes -subj "/CN=localhost" >/dev/null 2>&1
# Kestrel needs a pfx; convert.
MSYS_NO_PATHCONV=1 openssl pkcs12 -export -out "$CERTDIR/cert.pfx" \
  -inkey "$CERTDIR/key.pem" -in "$CERTDIR/cert.pem" \
  -passout pass:poc10 >/dev/null 2>&1
[ -f "$CERTDIR/cert.pfx" ]
docker rm -f "${NAME}-tls" >/dev/null 2>&1 || true
docker run -d --name "${NAME}-tls" --read-only \
  --tmpfs /tmp:rw,noexec,nosuid,size=64m \
  -p 127.0.0.1:$HTTPS_PORT:8443 \
  -v "$DATA_DIR:/data" \
  -v "$CERTDIR:/run/secrets:ro" \
  --env-file "$CERTDIR/env" \
  -e "Pn__SetupToken=$SETUP_TOKEN" \
  "$IMAGE" >/dev/null
sleep 3
CODE="$(curl -sk -o /dev/null -w '%{http_code}' -X POST \
  "https://127.0.0.1:$HTTPS_PORT/v1/vaults" \
  -H 'Content-Type: application/json' \
  -d '{"setupToken":"wrong","vaultId":"x","genesisEntry":"AA=="}')"
echo "TLS vault-create probe returned HTTP $CODE (expect 401 for bad token -> TLS+app working)"
[ "$CODE" = "401" ]
docker rm -f "${NAME}-tls" >/dev/null 2>&1 || true

step "data volume contents (single writable path)"
ls -la "$DATA_DIR"
[ -f "$DATA_DIR/service.db" ]

step "evidence summary"
echo "image ID:      $IMAGE_ID"
echo "registry ref:  $DIGEST"
echo "data dir:      $DATA_DIR (removed on exit)"
echo "POC-10 local checks complete. Cloud-host run was separately owner-confirmed 2026-12-27."
