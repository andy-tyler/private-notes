# Sync protocol v1

Wire contract: `api/openapi.yaml`. Encryption and signatures: `crypto.md`.

## Principles
The service is untrusted. It routes by device ID, stores ciphertext and cannot create trusted devices: clients verify the signed roster themselves. Losing the service loses no notes.

## Request authentication
Headers `X-PN-Vault`, `X-PN-Device`, `X-PN-Time` (RFC 3339), `X-PN-Nonce` (16 random bytes, base64url), `X-PN-Signature`.
Signature: Ed25519 over `"pn/v1/req\n" + METHOD + "\n" + path-and-query + "\n" + vault + "\n" + device + "\n" + time + "\n" + nonce + "\n" + hex(SHA-256(body))`.
Reject clock skew over 5 minutes, repeated nonces and revoked devices.

## Bootstrap and pairing
1. The operator starts the service with a one-time setup token. `POST /v1/vaults` with the token and roster entry 0.
2. A trusted device creates an invitation (10 minutes, single use) and shows a QR code or string: service URL, vault ID, invitation ID, 32-byte pairing secret, hash of roster entry 0, fingerprint of the issuer’s signing key.
3. The new device posts its public keys and label with `HMAC-SHA256(secret, those fields)`. The service never sees the secret.
4. The issuer verifies the MAC. Both screens show the same 6-digit code derived from the transcript. The user confirms.
5. The issuer appends the roster entry, then sends the sealed epoch key and an encrypted snapshot.
The new device polls the inbox; it is refused until step 5 has added it. The snapshot records each sender’s highest sequence number, so earlier numbers are not treated as gaps.
6. The new device verifies the roster from entry 0 before trusting anything.

## Delivery
- Upload is idempotent by `itemId`. The service fans out to every active device except the sender.
- Fetch returns items after a per-device cursor, oldest first.
- Acknowledge only after the database transaction that applied the item commits.
- The sender polls item status and keeps an outbox row until every active device has acknowledged.
- Unacknowledged items expire after 30 days. A device whose cursor predates expiry gets `410 resync_required` and asks a peer for a snapshot.
- A sender sequence gap holds later items from that sender until it is filled or a resync occurs.

Blob chunks follow the same 30-day expiry as the item that references them.

## Merge rules
- A revision names its parents. If it descends from the current head, advance. If neither descends from the other, keep both heads and show a conflict.
- Identical content hashes merge automatically.
- Title, location, tags, sensitivity and deletion are part of the note revision, so one mechanism covers them. Edit against delete is a conflict; the note stays visible.
- Notebooks and tags use (Lamport counter, device ID) ordering; the superseded value stays in history. A move that would create a cycle places the node at the root.
- Purge removes revision payloads and keeps revision IDs as tombstones.

## Freshness
After each sync a device sends an encrypted `status` item: last sync time and unsent count. The UI states these as last reported, never as current.

## Limits (configurable)
Item 1 MiB; blob chunk 1 MiB plus overhead; 2 GiB queued per vault; 60 requests per minute per device with a burst of 120. Errors: `{code, message}`; codes `unauthorized`, `replay`, `revoked`, `roster_conflict`, `quota`, `too_large`, `unsupported_version`, `resync_required`.
