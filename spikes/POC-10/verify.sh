#!/usr/bin/env bash
# POC-10 verification: build the service image, sign it with cosign,
# run it rootless with a read-only root filesystem, one data volume and
# the mandatory TLS listener, prove a restart keeps queued deliveries,
# and confirm there is no plaintext HTTP endpoint.
#
# Usage: bash spikes/POC-10/verify.sh
# Requires: docker, python with cbor2 + pynacl, cosign on PATH (or $COSIGN).
set -euo pipefail

HERE="$(cd "$(dirname "$0")" && pwd)"
REPO="$(cd "$HERE/../.." && pwd)"
IMAGE="localhost/private-notes-poc10:spike"
REGISTRY_REPO="127.0.0.1:5000/private-notes-poc10"
REGISTRY_IMAGE="$REGISTRY_REPO:1"
NAME="poc10-smoke"
REGNAME="poc10-registry"
PORT=18443
BASE="https://127.0.0.1:$PORT"
SETUP_TOKEN="poc10-setup-token-not-a-secret"
COSIGN="${COSIGN:-cosign}"

# cygpath -m gives C:/... paths so docker -v and --env-file args are not
# mangled by MSYS path conversion (container-side paths must stay POSIX).
DATA_DIR="$(cygpath -m "$(mktemp -d)")"
STATE_FILE="$(mktemp -u --suffix=.json)"
KEYDIR="$(mktemp -d)"
CERTDIR="$(cygpath -m "$(mktemp -d)")"
mkdir -p "$DATA_DIR" "$CERTDIR/secrets"

cleanup() {
  docker rm -f "$NAME" >/dev/null 2>&1 || true
  docker rm -f "$REGNAME" >/dev/null 2>&1 || true
  rm -rf "$DATA_DIR" "$KEYDIR" "$CERTDIR"
  rm -f "$STATE_FILE"
}
trap cleanup EXIT

step() { printf '\n=== %s ===\n' "$*"; }

step "generate self-signed TLS certificate (image has no plaintext listener)"
MSYS_NO_PATHCONV=1 openssl req -x509 -newkey rsa:2048 \
  -keyout "$CERTDIR/key.pem" -out "$CERTDIR/cert.pem" \
  -days 1 -nodes -subj "/CN=localhost" >/dev/null 2>&1
MSYS_NO_PATHCONV=1 openssl pkcs12 -export -out "$CERTDIR/secrets/tls.pfx" \
  -inkey "$CERTDIR/key.pem" -in "$CERTDIR/cert.pem" \
  -passout pass:poc10 >/dev/null 2>&1
[ -f "$CERTDIR/secrets/tls.pfx" ]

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
DIGEST="$REGISTRY_REPO@$MANIFEST_DIGEST"
echo "registry digest: $DIGEST"
docker buildx imagetools inspect "$REGISTRY_IMAGE" | grep -iE "attestation|sbom" || true

step "pull the exact artifact by digest (never the mutable tag)"
docker pull "$DIGEST" >/dev/null
IMAGE_ID="$(docker image inspect "$DIGEST" --format '{{.Id}}')"
# RepoDigests records repo@digest without the tag, so compare against the
# tagless ref; a mismatch here means the pulled bytes are not the signed
# manifest and the run must not proceed.
EXPECTED_REFDIGEST="$DIGEST"
PULLED_REFDIGEST="$(docker image inspect "$DIGEST" --format '{{range .RepoDigests}}{{println .}}{{end}}' | grep -F "$EXPECTED_REFDIGEST" || true)"
if [ -z "$PULLED_REFDIGEST" ]; then
  echo "FAIL: pulled image repo digest does not match the registry manifest digest"
  exit 1
fi
echo "ok: pulled image repo digest matches registry manifest digest ($PULLED_REFDIGEST)"
docker tag "$IMAGE_ID" "$IMAGE"
echo "pulled image ID: $IMAGE_ID"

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

step "run container: non-root, read-only rootfs, one data volume, tmpfs /tmp, TLS only"
docker run -d --name "$NAME" --read-only \
  --tmpfs /tmp:rw,noexec,nosuid,size=64m \
  -p 127.0.0.1:$PORT:8443 \
  -v "$DATA_DIR:/data" \
  -v "$CERTDIR/secrets:/run/secrets:ro" \
  -e "ASPNETCORE_Kestrel__Certificates__Default__Password=poc10" \
  -e "Pn__SetupToken=$SETUP_TOKEN" \
  "$IMAGE" >/dev/null
sleep 3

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

step "smoke test over TLS: vault, pairing, signed item upload, inbox"
python "$HERE/smoke.py" setup "$BASE" "$STATE_FILE" "$SETUP_TOKEN"

step "restart container (same data volume)"
docker restart "$NAME" >/dev/null
sleep 3

step "verify queued delivery, ack and blob survived restart"
python "$HERE/smoke.py" verify "$BASE" "$STATE_FILE"

step "transport checks: TLS required, no plaintext HTTP"
CODE="$(curl -sk -o /dev/null -w '%{http_code}' -X POST \
  "$BASE/v1/vaults" \
  -H 'Content-Type: application/json' \
  -d '{"setupToken":"wrong","vaultId":"x","genesisEntry":"AA=="}')"
echo "TLS vault-create probe returned HTTP $CODE (expect 401 for bad token -> TLS+app working)"
[ "$CODE" = "401" ]
if curl -s --max-time 3 -o /dev/null "http://127.0.0.1:$PORT/v1/vaults"; then
  echo "FAIL: plaintext HTTP request to the service port succeeded"
  exit 1
else
  echo "ok: plaintext HTTP to the TLS port refused"
fi

step "data volume contents (single writable path)"
ls -la "$DATA_DIR"
[ -f "$DATA_DIR/service.db" ]

step "evidence summary"
echo "image ID:      $IMAGE_ID"
echo "registry ref:  $DIGEST"
echo "data dir:      $DATA_DIR (removed on exit)"
echo "POC-10 local checks complete. Cloud-host half remains owner-pending."
