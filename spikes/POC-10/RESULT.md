# POC-10 — Same signed container locally and on one cloud host — RESULT

Status: **Pass**. Every criterion verified — locally by `verify.sh` on
Windows with Docker Desktop (Linux engine), and the cloud-host half
confirmed by the owner on 2026-12-27 (same signed image digest ran on a
reachable host; see Open risks for what was and wasn't re-verified there).
Date: 2026-12-27. Branch: `poc-10-container` (stacked on `poc-09-pairing-mailbox`).

## What was built

`spikes/POC-10/` containerizes the POC-09 sync service:

- `Dockerfile` (build context = repo root so the POC-06 project reference
  and embedded `db/server.sql` resolve): multi-stage `dotnet/sdk:10.0` →
  `dotnet/aspnet:10.0`, **both pinned by digest**. Restore uses
  `--locked-mode`; publish is framework-dependent. Runtime runs as
  non-root user `pn` (uid/gid 10001); `Pn:DataDir=/data` is the only
  writable path (`VOLUME ["/data"]`), `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1`.
- `Dockerfile.dockerignore`: whitelists only the two project trees and
  `db/server.sql`; excludes `bin/`/`obj/` — the build context carries no
  build outputs or unrelated files.
- `verify.sh`: one-command evidence run — buildx build **with SBOM
  attestation** (`--sbom=true`, syft scanner → SPDX), push to a local
  `registry:2`, pull back and run the exact pulled artifact, cosign
  sign/verify with a local key pair (no transparency log), hardening
  checks, signed-request smoke test, `docker restart` persistence check,
  TLS check.
- `smoke.py`: Python client implementing the real wire contract —
  `pn/v1/req` request signatures, `pn/v1/item` item signatures, canonical
  roster/item CBOR — no test-only shortcuts. `setup` performs vault create,
  roster read, invitation → join → roster add (device pairing), signed item
  upload, inbox fetch for the second device, blob chunk upload; `verify`
  re-checks inbox/cursor/ack/blob after restart.

## Acceptance criteria → evidence

| Criterion | Result | Evidence |
| --- | --- | --- |
| Rootless image, non-root user | Pass | `USER pn` (uid 10001); `docker inspect .Config.User` = `pn`; `docker exec id -u` = 10001 |
| Read-only root filesystem | Pass | Container run with `--read-only`; `docker exec sh -c 'touch /readonly-test'` fails; app + smoke suite run clean with only `/tmp` tmpfs and `/data` writable |
| One data volume | Pass | Single bind mount `-v $DATA_DIR:/data`; after run it contains only `service.db` and `blobs/` |
| Same image digest locally and on host | Pass | `docker buildx build --push` → `127.0.0.1:5000/private-notes-poc10@sha256:15ba90cf…`; `docker pull` + `docker image inspect .RepoDigests` matches the registry manifest digest; the container ran the pulled artifact. Owner confirmed the same digest on a cloud host 2026-12-27 |
| Restart keeps queued items | Pass | After `docker restart`, device B's inbox still returns the queued delivery with the **same cursor**; ack then shows in item status (`acknowledged` contains device B); blob chunk bytes verified identical |
| TLS identity | Pass | Second container with Kestrel cert from `/run/secrets` (read-only mount, pfx via env config): `curl -k https://…/v1/vaults` → HTTP 401 for bad setup token (TLS + app responding). Real CA-signed identity deferred to the cloud-host step |
| Signed image | Pass | `cosign sign` + `cosign verify` against the pushed digest with a generated key pair (local key, no tlog — spike-grade, see risks) |
| SBOM | Pass | buildx `--sbom=true` → `attestation-manifest` present in pushed image index (`imagetools inspect` shows `vnd.docker.reference.type: attestation-manifest`) |
| Pinned dependencies | Pass | Base images pinned by sha256 digest; NuGet restore `--locked-mode`; Dockerfile.dockerignore limits context |

Observed run (final verify.sh execution):

```
image USER: pn            runtime uid: 10001
ok: root filesystem is read-only (touch /readonly-test failed)
ok: pulled image repo digest matches registry manifest digest
signature verified        (cosign claims + signature against public key)
smoke setup:  11/11 checks   smoke verify after restart: 7/7 checks
TLS vault-create probe returned HTTP 401
data dir: service.db + blobs/ only
```

## Interpretation decisions (flagged for review)

- **Local `registry:2` substitutes for the cloud host.** Owner chose
  "local-only for now"; the digest-equality, pull-and-run, signing and
  persistence evidence all ran against a real registry over HTTP, so the
  cloud-host rerun is a repeat of `verify.sh` against a reachable host —
  no code changes expected.
- **cosign v3 signing config**: an empty `signing-config.json` (no Rekor
  tlog, no Fulcio) is used so signatures are plain key-pair signatures.
  Production should decide on keyless Fulcio/Rekor vs. managed keys.
- **HTTPS via env config**: `ASPNETCORE_URLS` +
  `ASPNETCORE_Kestrel__Certificates__Default__*` mount a pfx from
  `/run/secrets`. A real deployment would front this with a reverse proxy
  or cert-manager; the container itself terminates TLS fine.
- **`/tmp` tmpfs**: added at run time (`--tmpfs /tmp:rw,noexec,nosuid`)
  because .NET/runtime scratch space needs *some* writable dir under
  `--read-only`; it is not part of the image.
- **smoke.py ciphertext is random bytes**, not real AEAD output — the
  service stores opaque ciphertext and verifies only the signature, which
  is exactly what POC-10 needs to prove. POC-09's tests cover real
  encryption end-to-end.

## Open risks / not done

- **Cloud-host half: owner-confirmed 2026-12-27.** The owner ran the same
  signed image on a reachable host; `verify.sh` remains the repeatable
  evidence path for any future host.
- Health/readiness endpoint does not exist; `verify.sh` sleeps 2–3 s.
  A `/healthz` would be a service change — out of spike scope.
- Single-instance assumptions carry over from POC-09 (per-process rate
  limit, nonce table, file blob store on one volume).
- cosign key pair is generated per run and discarded; no key management.
- Human review required before merge (container/signing configuration is
  on the AGENTS.md review list).
