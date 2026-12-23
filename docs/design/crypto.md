# Cryptographic design, suite 1

Draft for implementation and human review. Agents must not change algorithms, parameters or formats without an approved decision.

## Primitives
| Use | Algorithm |
| --- | --- |
| AEAD | XChaCha20-Poly1305, random 24-byte nonce per encryption |
| Passphrase KDF | Argon2id, 64 MiB, 3 passes, parallelism 1; parameters stored with the envelope |
| Key derivation | HKDF-SHA256 with the info labels below |
| Signatures | Ed25519 |
| Key agreement | X25519 |
| Randomness | OS generator only |
| Encoding | Deterministic CBOR (System.Formats.Cbor, canonical mode) for everything signed or used as associated data |

## Keys
| Key | Origin | Stored |
| --- | --- | --- |
| Local master key (LMK), 32 B | Random per device | Only inside envelopes: passphrase, OS keystore |
| Database key | HKDF(LMK, "pn/v1/db") | Never |
| Object wrap key | HKDF(LMK, "pn/v1/object") | Never; wraps one random key per attachment |
| Device signing and agreement pairs | Random per device | Encrypted database |
| Sync epoch key, 32 B | Random, numbered from 1 | Encrypted database |
| Recovery secret, 32 B | Random at vault creation | Shown once; user keeps it offline; never stored |
| Recovery agreement pair | Seed = HKDF(secret, "pn/v1/recovery-kx") | Public key only |
| Authority signing pair | Seed = HKDF(secret, "pn/v1/authority") | Public key only |

The recovery secret is displayed as Base32 groups with a checksum.

## Sealed box
To seal to X25519 public key R: create ephemeral pair (e, E); `k = HKDF(X25519(e,R), salt = E || R, info = "pn/v1/seal")`; encrypt with AEAD, associated data = context header. Output `E || nonce || ciphertext`.

## Device roster
An append-only, hash-chained list. Each entry: `{v, vaultId, index, previousHash, action: add|revoke, deviceId, signPublic, kxPublic, label, epoch, signerId, signature}`.
- Entry 0 is signed by the authority key at vault creation.
- Later entries are signed by an active device or the authority key.
- A revoked device’s entries after its revocation are invalid. An authority-signed entry overrides device-signed entries.
- A `rotate-recovery` entry replaces the recovery public keys. It is signed by the old authority key, or, if the secret is lost, by an unlocked active device with a warning on every device. Old backups still need the old secret.
- A fork or broken chain stops sync and asks for the recovery secret. Never pick a branch silently.

## Epochs and revocation
Revoking a device creates epoch n+1. The new key is sealed to each remaining device. The service deletes the revoked device’s inbox. Unsent items are re-encrypted under n+1. Receivers reject items signed by a revoked device that they had not already applied. Data already on that device stays readable.

## Sync item
Header: `{v:1, suite:1, itemId, vaultId, senderId, senderSeq, epoch, kind}`.
`ciphertext = AEAD(HKDF(epochKey, "pn/v1/item"), nonce, plaintext, aad = header)`
`signature = Ed25519(senderSign, "pn/v1/item" || header || nonce || ciphertext)`
Verify signature and roster membership before decrypting. Reject unknown `v` or `suite`.

## Attachments
Random 32-byte key per attachment. Chunks of 1 MiB, each AEAD with associated data `{attachmentId, chunkIndex, chunkCount}`. The manifest inside an encrypted item carries the key and the SHA-256 of the plaintext.

## Backup and recovery package
Random data key per backup, sealed to the recovery agreement public key, so scheduled backups never need the secret. Contents are chunk-encrypted as above. The manifest lists every object and hash, includes the roster, and is signed by the creating device. Restore: derive both recovery pairs from the secret, verify the roster from entry 0, verify the manifest signature, open the data key, verify every hash, then write a new vault with a new LMK. Restoring never overwrites the active vault before verification.

## Required tests
Known-answer vectors generated from libsodium and committed; round trips; bit-flip rejection on header, nonce, ciphertext and signature; wrong key; revoked signer; roster fork; nonce uniqueness over 100,000 encryptions; no key material in logs or exceptions.
