# POC-09 — Pairing and mailbox service prototype — RESULT

Status: **Pass** (all acceptance criteria verified on Windows; the service is
platform-neutral ASP.NET Core, so Linux behaves identically — see Open risks).
Date: 2026-12-27. Branch: `poc-09-pairing-mailbox`.

## What was built

`spikes/POC-09/` implements the sync service described by
`api/openapi.yaml` and `docs/design/sync-protocol.md`:

- `src/PrivateNotes.Poc09.Service` (net10.0, ASP.NET Core minimal API):
  all 12 operations — vault creation with setup token, roster read/append,
  invitation create/join/read, item upload/status, inbox fetch/ack,
  blob chunk put/get.
- `Store`: SQLite via `db/server.sql` as an embedded resource (schema 1,
  routing metadata and ciphertext only). Roster hash chain
  (`hash = SHA-256(entry)`, `previousHash` must equal prior head), device
  registration and sticky revocation from roster `add`/`revoke` actions,
  single-use unexpired invitations, idempotent item upload with fan-out to
  every active device except the sender, per-device ack cursors, 30-day item
  expiry with `410 resync_required`, vault quota (2 GiB ciphertext).
- `DeviceAuthMiddleware`: Ed25519 request signatures exactly per
  sync-protocol.md (`pn/v1/req` + method + path-and-query + vault + device +
  time + nonce + hex SHA-256(body)), 5-minute skew window, nonce replay table,
  revocation check, token-bucket rate limit (120 burst, 60/min refill).
- Item upload additionally verifies the crypto.md item signature
  (`pn/v1/item || header || nonce || ciphertext`) and header fields
  (`v`, `suite`, `itemId`, `vaultId`, `senderId`) before storing.
- `BlobStore`: chunk files under `{Pn:DataDir}/blobs/{vault}/{blob}/{index}`
  per D-12, 1 MiB + 1 KiB cap, 30-day expiry by file creation time.
- `tests/PrivateNotes.Poc09.Tests`: 29 tests over real HTTP via
  `WebApplicationFactory`, with a signing client implementing the wire
  contract and CBOR roster/item builders reusing POC-06's canonical CBOR.

## Acceptance criteria → evidence

| Criterion | Result | Evidence |
| --- | --- | --- |
| Service implements api/openapi.yaml | Pass | `ContractTests.OpenApi_Paths_And_Methods_Are_All_Implemented` parses the spec with YamlDotNet and asserts every path+method has a route; `HappyPath_PairedDevices_SyncItem_And_Chunk` exercises the full flow |
| Contract tests | Pass | Same tests; error bodies verified as `{code, message}` (`Errors_Use_Code_And_Message_Shape`) |
| Replay rejected | Pass | `AuthTests.ReplayedNonce_Rejected` — byte-identical replay → 401 `replay` |
| Skew rejected | Pass | `StaleTimestamp_Rejected`, `FutureTimestamp_Rejected` (±10 min → 401) |
| Revoked device rejected | Pass | `AuthTests.RevokedDevice_Rejected` — roster `revoke` entry → 403 `revoked` |
| No plaintext canary in storage or logs | Pass | `NoPlaintextTests.Canary_Plaintext_Never_Reaches_Storage_Or_Logs` — planted plaintext canary absent from every file under the data dir (incl. `service.db`) and all captured logs; ciphertext confirmed present as scan sanity |

Test run:

```
dotnet test PrivateNotes.Poc09.slnx
  → Passed! Failed: 0, Passed: 29, Skipped: 0, Total: 29
```

Also run: `dotnet restore --locked-mode`, `dotnet build -warnaserror`,
`dotnet format --verify-no-changes`, `python tools/check_docs.py`
(→ `OK: 121 backlog items, SQL, schema and API checks passed`).

## Interpretation decisions (flagged for review)

These were unspecified; chosen conservatively and reversible:

- **Setup token** (`Pn:SetupToken` / `PN_SETUP_TOKEN` env): required for
  `POST /v1/vaults`, compared in constant time, reusable for multiple vaults.
  "One-time" is treated as a deployment/bootstrap credential, not
  single-use — revisit if the owner wants single-vault services.
- **Roster signatures are not verified server-side.** crypto.md defines the
  roster entry fields but not the signed message, and the design states
  "clients verify the signed roster themselves". The service parses entries
  for routing state (index, previousHash, action, deviceId, signPublic) and
  enforces the hash chain, but treats signatures as opaque. A malicious
  service could forge roster state — acceptable because the service is
  untrusted by design; clients must not trust it.
- **Roster `add` does not clear `revoked`** (sticky revocation); a
  re-joining device needs a new device ID or an explicit unrevoke decision.
- **Signature/nonce encoding**: base64url, tolerant decoder also accepts
  padded base64. Request time must be RFC 3339.
- **Error codes beyond the spec list**: `invalid_request`, `not_found`,
  `conflict`, `expired`, `rate_limited`, `internal` are used where the
  spec's enumerated codes did not fit; HTTP mappings are documented in code.
- **Item limit** applies to the decoded `ciphertext` field (1 MiB);
  chunk limit is 1 MiB + 1 KiB for AEAD overhead.
- **Blob expiry** uses file creation time (no metadata table exists in
  server.sql for chunks); a `.tmp`+rename write keeps uploads atomic.

## Open risks / not done

- Linux run not exercised (code is platform-neutral; POC-05/06 ran the same
  stack in Docker — cheap to repeat if wanted).
- Rate limiter and nonce table are per-process; a multi-instance deployment
  would need shared state (single-instance is the POC-10 model anyway).
- Item `senderSeq` gap detection, snapshot/resync transfer and epoch-key
  handling are client concerns — the service stores and forwards only.
- `device`/`nonce`/`delivery` tables key on `device_id` without `vault_id`
  (schema constraint); device IDs are assumed globally unique (UUIDs).
- Human security review still required before merge per AGENTS.md
  (auth-adjacent code).
