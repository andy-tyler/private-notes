# Security, privacy and resilience

Status: implementation baseline, 23 December 2026. Replaces the PDF editions. decisions.md takes precedence.

**Security position**

Private Notes is designed to keep note content confidential from sync service and hosting providers. It does not guarantee protection against a compromised endpoint, coercion, physical seizure, denial of service or every unknown vulnerability. Do not market it as invulnerable or as a way to defeat lawful inspection.

## 1. Purpose and assurance level

This document defines the security and privacy baseline for the application, its local encrypted vault, device pairing, encrypted store-and-forward sync service, recovery tool and travel profile. It is a design specification. Cryptographic choices and implementations require tests, threat modelling and independent review before public security claims.

## 2. Assets to protect

| Asset | Examples | Primary concern |
| --- | --- | --- |
| Note content | Text, titles, internal links, metadata | Confidentiality and integrity. |
| Attachments | PDFs, images, office files | Confidentiality, integrity and safe rendering. |
| Vault keys | Local master keys, epoch keys, recovery secret, envelopes | Prevent extraction, misuse or permanent loss. |
| Device identities | Public/private keys, trusted-device list | Prevent impersonation and unauthorised pairing. |
| Sync history | Events, revisions, tombstones, cursors | Prevent replay, tampering and data loss. |
| Recovery material | Offline key, encrypted backup | Confidentiality and recoverability. |
| Service data and metadata | Queued ciphertext, IP addresses, timings, sizes, device IDs | Minimise exposure and retention. |
| Release infrastructure | Signing keys, CI secrets, container registry | Prevent malicious builds and updates. |

## 3. Trust boundaries

- Trusted endpoint: an authorised device while it is under the owner’s control and not compromised.
- Untrusted network: public Wi-Fi, mobile carrier, ISP, hotel networks and arbitrary internet paths.
- Untrusted sync service: assume it can be inspected, copied or compromised. It holds only ciphertext and routing metadata.
- Untrusted network relays (later phases): may observe metadata but must not decrypt payloads.
- Untrusted local surfaces: screen capture, app previews, keyboards, OS backups and external viewers may retain plaintext.
- Untrusted container host: the host kernel, administrator and runtime remain security-critical; container isolation is not a full VM boundary.

## 4. Threat actors and scenarios

| Actor / scenario | Capabilities | Security response |
| --- | --- | --- |
| Network attacker | Observe, block, replay or modify traffic. | TLS, authenticated device identities, AEAD payloads, replay protection, fail closed. |
| Compromised sync service | Copy queued ciphertext, observe metadata, drop, delay, replay or reorder items. | No keys at server; signed and encrypted events; sequence gap and replay detection; senders retain until acknowledged. |
| Malicious paired device | Send invalid revisions, replay data, attempt unauthorised access. | Per-device authorisation, schema validation, limits, revocation and key epochs. |
| Lost/stolen device | Offline access to local storage; possible coercion. | Full-disk/device encryption, vault lock, minimal caches, revocation limits disclosed. |
| Endpoint malware | Capture decrypted notes, keystrokes or keys. | Hardening, OS protections, patching; residual risk remains. |
| Supply-chain compromise | Inject malicious application/container build. | Pinned dependencies, SBOM, signed builds/images, protected CI, review and rollback. |
| Cloud outage or attack | Sync service unavailable. | Local vault access; local instance of the signed container; recovery package. |
| Border inspection/coercion | Physical device inspection or pressure to unlock. | Data minimisation, separate travel vault, legal guidance; no guarantee against coercion. |

## 5. Security invariants

- The sync service never receives decryption keys or plaintext. It may hold encrypted payloads until acknowledged or expired.
- Service authentication alone is never sufficient to decrypt a vault.
- Device pairing requires cryptographic proof and explicit owner approval or an independently controlled recovery path.
- All synchronised data is signed and encrypted at the application layer, independently of TLS.
- No plaintext database, FTS index, attachment staging area, crash log or telemetry export is permitted.
- Revocation stops future authorised synchronisation; it cannot erase data already copied to a device.
- A local vault remains available without the sync service, subject to local authentication.
- Recovery must not rely exclusively on a cloud identity provider or a single physical key.
- Clients accept a device only through a roster chain signed back to the recovery authority; the service cannot add one.
- A sender keeps a change until every paired device acknowledges it.
- A backup is not treated as verified until it has been restored.

## 6. Cryptographic design requirements

The cryptographic suite must be selected from established, reviewed implementations. No custom cipher, password KDF or public-key protocol is to be written by the project.

design/crypto.md is the normative design. It needs human security review before real notes are stored.

| Function | Requirement / candidate | Validation |
| --- | --- | --- |
| Randomness | OS cryptographic random generator. | Known platform tests; no weak fallback. |
| Local master key | Random 256-bit per device, inside passphrase and keystore envelopes. | Envelope and clean-restore tests. |
| Password KDF | Argon2id, versioned parameters. | Timing and memory on target phone. |
| Authenticated encryption | XChaCha20-Poly1305. | Known-answer and tamper tests. |
| Key derivation | HKDF with explicit context/domain separation. | Independent subkeys for DB, object, sync and envelope uses. |
| Device identity | Ed25519 signing, X25519 agreement, signed roster. | Pairing, revocation and fork tests. |
| Sync key epochs | Per-epoch sync key, encrypted to each active device key. | Revocation, rotation and missed-epoch tests. |
| Database | Maintained encrypted SQLite build with a per-device key. | Named patch owner; DB, WAL, FTS and backup tests. |

**Important distinction**

Passkeys authenticate a user to a relying party. They do not automatically decrypt the vault. Keep account authentication, device identity, vault-key protection and offline recovery as separate but integrated mechanisms.

## 7. Authentication and recovery

- Device keys and approval on a trusted device are the first-release pairing mechanism.
- OS biometrics are a convenience gate for an OS-protected credential, never the only recovery route.
- An offline high-entropy recovery secret protects a key envelope; store it away from everyday devices and rehearse it periodically.
- Passkeys, FIDO2 and WebAuthn PRF are deferred until there is an account or hosted service that needs them.
- Next-of-kin split recovery is optional, later and subject to specialist design review.
- Warn clearly that losing all recovery methods may make data permanently inaccessible.

## 8. Sync service and protocol security

- Authenticated TLS, device-signed requests and explicit protocol and schema versions.
- Sequence numbers, expiry, nonces and replay, gap and reordering detection.
- Quotas and limits on size, rate, storage and connections; no generic proxy or callbacks.
- Delete payloads on full acknowledgement or expiry; document what backups of the service retain.
- Logs exclude content, titles, attachment names, keys and tokens, with a defined retention period.
- Direct peer transport, STUN/TURN and LAN discovery, if added, need identity binding and a fresh review.

## 9. Container and service security

- Use an OCI image, non-root process and rootless container runtime where practical.
- No privileged container, host container socket, unnecessary host mount or broad host-network access.
- Read-only root filesystem where practical; explicit writable paths and resource limits.
- Drop unnecessary capabilities, retain syscall restrictions and use minimal maintained base images.
- Keep secrets outside image layers; inject at deployment and rotate them.
- Pin images/dependencies; scan vulnerabilities; generate an SBOM; sign images and verify signatures before deployment.
- Protect CI/CD and signing keys separately; use reviewed release workflow and provenance records.
- Container portability does not mean container isolation is complete. The host kernel and administrator remain trusted infrastructure.
- Provide offline deployment bundle and documented configuration for local recovery.

## 10. Local exposure, attachments and recovery tool

- By default, block screen capture and Windows Recall, blur app-switcher views, disable keyboard learning and notification previews where platforms allow; document where they do not.
- Exclude plaintext from OS cloud backups and diagnostics; clear sensitive clipboard items best-effort.
- View images and PDFs in the app with hardened, maintained parsers; warn before external open.
- Purge-from-history removes content from revisions, trash and queues and reports devices and backups still holding it. It cannot prove erasure.
- The offline recovery tool is signed, works without network, is read-only and writes plaintext only on explicit export.
- Client updates are signed and reject downgrades.
- The browser client is deferred; reviving it requires a new threat review.

## 11. Travel security and data minimisation

Travel Mode is a restricted data profile, not an anti-inspection or concealment capability. It is intended to reduce the amount of information carried and to make offline operation predictable.

- Use a separate travel vault with separate key envelopes; never treat hidden notebooks as equivalent to separate storage.
- Synchronise only deliberately selected data to the travel device. Do not sync the primary vault by default.
- Disable automatic peer discovery, background synchronisation and attachment prefetch in the travel profile.
- Suppress notification previews and minimise recent items, thumbnails, temporary files, clipboard persistence and diagnostic content.
- Use device-wide encryption, strong device passcode, current patches and minimal software. Verify backups before departure.
- Do not provide deceptive/stealth vaults, duress screens or claims that the product defeats inspection.
- Check current FCDO travel advice and applicable local law. This specification is not legal advice.

## 12. Residual risks we cannot eliminate

| Residual risk | Why it remains | User-facing disclosure |
| --- | --- | --- |
| Compromised unlocked endpoint | Decrypted content must be available to the user and can be captured by malware. | A compromised or unlocked device can expose notes. |
| Coercion / compelled unlock | Software cannot reliably prevent physical compulsion or legal demands. | Encryption does not remove legal or physical coercion risk. |
| Service and network metadata | The service and network see addresses, timing and sizes. | Usage patterns are visible to the host. |
| DoS and network outages | Devices, ISPs, DNS, cloud sync service or relays may be unavailable. | Offline local data remains available; remote sync may stop. |
| Revocation after data download | A device may retain a local copy while offline. | Revocation blocks future sync; it cannot guarantee erasure of prior copies. |
| Unknown vulnerabilities | No software stack is free of zero-days. | Security is maintained through updates and reviews, not guaranteed. |
| Loss of all recovery material | Strong encryption intentionally has no provider backdoor. | All copies may become inaccessible if all keys and backups are lost. |
| Malicious trusted update | A compromised build pipeline or signer could distribute hostile code. | Signed releases reduce but do not eliminate supply- chain risk. |
| Queued ciphertext | A service host can copy encrypted data and keep it. | Future key compromise could expose copied items. |

## 13. Incident and recovery procedures

| Incident | Response |
| --- | --- |
| Lost device | Revoke, start a new sync epoch, review purge and sync status; warn that cached data remains. |
| Suspected endpoint compromise | Disconnect device; preserve relevant evidence; revoke identity; restore from verified backup; rotate credentials and keys as risk assessment requires. |
| Sync service compromise | Disable the endpoint, deploy a clean instance, rotate service credentials and sync epoch, assess metadata exposure. |
| Cloud outage | Run the cached signed container locally; senders retain changes until delivered. |
| Lost recovery secret | If another valid envelope/device exists, generate new recovery material; otherwise disclose that data loss may be irreversible. |
| Malicious release suspected | Stop updates, revoke release channel, verify artefacts, publish incident notice and distribute signed known-good build. |

## 14. Assurance and release gates

- Threat model reviewed before the first multi-device release and after material architecture changes.
- Cross-platform encryption, key storage, sync and backup restore tests pass on all target platforms.
- Penetration testing covers client, sync service, pairing, import parsers, recovery tool, container and update pipeline before public release.
- Cryptographic design and implementation receive independent specialist review; do not infer assurance from use of a recognised library alone.
- SBOM and third-party licence notices accompany each public release.
- Security contact, vulnerability disclosure and patch process are published before commercial distribution.
- Disaster recovery drill proves local container deployment and recovery-package restore without public cloud access.
- Before distribution, assess Cyber Resilience Act duties, including vulnerability reporting applicable since 11 September 2026.

## References and technical reading

Links were checked on 23 December 2026 where practical. Platform capabilities, service pricing, supported OS versions and licences can change. Re-check them before selecting production dependencies.

[R1] WebAuthn passkeys in ASP.NET Core: https://learn.microsoft.com/en-us/aspnet/core/security/authentication/passkeys - Passkey authentication concepts and implementation constraints.

[R2] WebRTC specification: https://www.w3.org/TR/webrtc/ - Peer connection and data channel APIs.

[R3] WebRTC data channel protocol: https://www.rfc-editor.org/rfc/rfc8831 - Data channel transport protocol.

[R4] ICE: Interactive Connectivity Establishment: https://www.rfc-editor.org/rfc/rfc8445 - NAT traversal and path selection.

[R5] NIST SP 800-190: Application Container Security Guide: https://csrc.nist.gov/pubs/sp/800/190/final - Container threat and operational controls.

[R6] Docker rootless mode: https://docs.docker.com/engine/security/rootless/ - Reducing host privilege exposure.

[R7] Sigstore Cosign: https://docs.sigstore.dev/cosign/ - Container and artifact signature verification.

[R8] OWASP MASVS: https://mas.owasp.org/MASVS/ - Mobile application security verification baseline.

[R9] OWASP ASVS: https://owasp.org/www-project-application-security-verification-standard/ - Application and API security verification.

[R10] NPSA travel security guidance: https://www.npsa.gov.uk/system/files/secure-innovation-travel-security-guidance.pdf - Travel device preparation and data minimisation.

[R11] UK FCDO foreign travel advice: https://www.gov.uk/foreign-travel-advice - Current jurisdiction-specific travel guidance.

[R12] OWASP HTML5 Security Cheat Sheet: https://cheatsheetseries.owasp.org/cheatsheets/HTML5_Security_Cheat_Sheet.html - Browser storage and client-side security considerations.

[R13] Web Crypto API: https://developer.mozilla.org/en-US/docs/Web/API/Web_Crypto_API - Browser cryptographic primitives and secure- context requirements.

[R14] Yubico WebAuthn / PRF guidance: https://docs.yubico.com/ - Authenticator capabilities and compatibility; test exact browser/device combinations.

[R15] SQLitePCLRaw 3.0 release notes (free encrypted builds discontinued): https://github.com/ericsink/SQLitePCL.raw/blob/main/v3.md

[R16] Uno RichEditBox table layout limitation: https://github.com/unoplatform/uno/issues/26496

[R17] libdatachannel: https://libdatachannel.org/

[R18] European Commission, Cyber Resilience Act reporting duties: https://commission.europa.eu/news-and-media/news/safer-and-more-secure-digital-products-2026-09-11_en

