# POC-10 — Same signed container locally and on one cloud host — RESULT

Status: **In progress — local verification passed; cloud-host rerun pending**.
The hardened implementation was restored from `refs/stash` during
reconciliation. A fresh `bash spikes/POC-10/verify.sh` run completed with exit
code `0` after setting `COSIGN` to the installed Sigstore cosign v3.1.7 binary.

## What was built

`spikes/POC-10/` containerizes the POC-09 sync service:

- `Dockerfile` (build context = repo root so the POC-06 project reference
  and embedded `db/server.sql` resolve): multi-stage `dotnet/sdk:10.0` →
  `dotnet/aspnet:10.0`, **both pinned by digest**. Restore uses
  `--locked-mode`; publish is framework-dependent. Runtime runs as
  non-root user `pn` (uid/gid 10001); `Pn:DataDir=/data` is the only
  writable path (`VOLUME ["/data"]`), `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1`.
  **HTTPS only (D-04):** `ASPNETCORE_URLS=https://+:8443` and Kestrel loads
  its certificate from `/run/secrets/tls.pfx`. There is no plaintext listener
  in the image configuration; a missing certificate should fail startup.
- `Dockerfile.dockerignore`: whitelists only the two project trees and
  `db/server.sql`, including the parent directories needed for Docker's
  ignore/re-include rules to work; excludes `bin/`/`obj/`.
- `verify.sh`: one-command evidence run — buildx build **with SBOM
  attestation** (`--sbom=true`, syft scanner → SPDX), push to a local
  `registry:2`, **pull by manifest digest** (not the mutable tag), hard-fail
  unless the pulled image's `RepoDigests` matches the registry manifest
  digest, cosign sign/verify with a generated local key pair (no
  transparency log), hardening checks, signed-request smoke test over TLS,
  `docker restart` persistence check, and plaintext-HTTP refusal check.
- `smoke.py`: Python client implementing the wire contract — `pn/v1/req`
  request signatures and `pn/v1/item` item signatures. `setup` performs vault
  create, roster read, invitation → join → roster add, signed item upload,
  inbox fetch for the second device, and blob chunk upload; `verify` re-checks
  inbox/cursor/ack/blob after restart. For loopback spike endpoints only, it
  exempts certificate verification for the generated self-signed certificate;
  non-loopback endpoints retain normal certificate verification.

## Acceptance criteria → evidence

| Criterion | Status | Evidence |
| --- | --- | --- |
| Rootless image, non-root user | **Pass — local run** | `image USER: pn`; runtime uid `10001`. |
| Read-only root filesystem | **Pass — local run** | `touch /readonly-test` failed inside the container. |
| One data volume | **Pass — local run** | The data directory contained `service.db` and `blobs/` only. |
| Same image digest locally and on host | **Local pass; cloud pending** | The local registry digest was `sha256:ed8914bc1cf92a4fdeff8794132fd8c42e417059c8e7c1af3952e287348c13ad`; the image was pulled by that digest and its `RepoDigests` matched. The earlier owner cloud-host confirmation applies to pre-hardening digest `sha256:15ba90cf…`, so no same-digest cloud claim is made. |
| Restart keeps queued items | **Pass — local run** | All 7 post-restart checks passed: inbox readable, queued item retained, cursor stable, ack recorded, item status updated, blob readable, and blob bytes intact. |
| TLS identity / HTTPS only | **Pass for spike TLS — local run** | The smoke suite ran over HTTPS; the TLS probe returned HTTP `401` for a bad setup token; plaintext HTTP to the TLS port was refused. A real CA-signed identity check remains for the cloud-host run. |
| Signed image | **Pass — local run** | cosign sign and verify succeeded against the pushed digest with a generated local key pair. The transparency log was intentionally not used; cosign emitted its warning about skipping tlog verification. |
| SBOM | **Pass — local run** | The pushed image index contained an `attestation-manifest`. |
| Pinned dependencies | **Pass — local build** | Both base images were digest-pinned and restore used `--locked-mode`. |

## Fresh observed run

```text
registry digest: 127.0.0.1:5000/private-notes-poc10@sha256:ed8914bc1cf92a4fdeff8794132fd8c42e417059c8e7c1af3952e287348c13ad
ok: pulled image repo digest matches registry manifest digest
signature verified
image USER: pn
runtime uid: 10001
ok: root filesystem is read-only (touch /readonly-test failed)
PASS setup: 11 setup checks passed
PASS verify: 7 post-restart checks passed
TLS vault-create probe returned HTTP 401
ok: plaintext HTTP to the TLS port refused
data dir: service.db + blobs/ only
POC-10 local checks complete. Cloud-host half remains owner-pending.
```

The earlier stash result also recorded local checks for this hardened digest;
the fresh run above is the current local evidence. The earlier owner
cloud-host confirmation was for the previous digest `sha256:15ba90cf…` and
does not establish the cloud-host half for `sha256:ed8914bc…`.

## Open risks / next actions

- Repeat the run on one reachable cloud host with the same signed image digest
  `sha256:ed8914bc…` and a real CA-signed TLS identity; update the status only
  after that evidence exists.
- Health/readiness endpoint does not exist; `verify.sh` sleeps 2–3 s. A
  `/healthz` would be a service change — out of spike scope.
- Single-instance assumptions carry over from POC-09 (per-process rate limit,
  nonce table, file blob store on one volume).
- cosign key pair is generated per run and discarded; no key management. The
  local-key/no-transparency-log configuration is spike-grade.
- `smoke.py` ciphertext is random bytes, not real AEAD output. This proves
  opaque-service behavior only; POC-09 covers real encryption end-to-end.
- Human review is required before merge because container/signing configuration
  is on the AGENTS.md review list.
