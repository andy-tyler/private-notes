# Technical and product specification

Status: implementation baseline, 23 December 2026. Replaces the PDF editions. decisions.md takes precedence.

**Document purpose**

This specification consolidates the agreed product direction. It is an implementation baseline, not a claim that all technologies have passed cross-platform testing. Decisions marked POC must be proven before production commitments.

## 1. Executive summary

Private Notes is a privacy-first, local-first personal knowledge management application. Desktop is the primary writing and management environment; mobile is a first-class reading, search and quick-capture client. Each device holds its own encrypted vault. Devices synchronise encrypted changes through a small, portable service that can run on a cloud platform or user-owned hardware.

The product must remain useful without cloud connectivity. It must not require a hosted notes database, central file store or provider-specific identity service. An independently held encrypted recovery package and offline recovery tool provide an additional access path.

Devices do not need to be online together. The same container that handles pairing also holds encrypted changes until each paired device has collected them. It holds ciphertext only and never holds keys (decision D-01, awaiting owner approval).

Positioning: private notes whose sync state and recovery you can verify. End-to-end encryption and local-first storage are expected by users of this category and are not treated as differentiators on their own.

Before building beyond the proof of concept, trial Anytype and Joplin for one week with non-sensitive notes and record what fails. Continue only if the gaps matter, or if learning and control are stated as the goal.

**Current architecture baseline**

C# / .NET 10 LTS, Uno Platform 7 for native clients, an ASP.NET Core container for pairing and encrypted store-and-forward sync, SQLite encrypted with SQLCipher built from pinned source, and an offline recovery tool. Direct peer connections and browser access are later phases. .NET 10 is an LTS release supported through 14 November 2028; re-check before public release.

## 2. Product goals and principles

- Private by design: notes and attachments are encrypted on the device before they leave it.
- Local first: each device can read its previously synchronised notes without a network connection.
- Devices own the data: the service relays and temporarily holds ciphertext, but cannot read it and is not the system of record. Direct peer transfer is a later optimisation.
- Provider agnostic: the same container image and protocol can be hosted on different providers or locally.
- Portable data: export and restore must not depend on the continued existence of the application.
- Verifiable: the user can see how current each device is and when a restore was last proven.
- Commercially viable: dependency licences, release signing, support obligations and update security are considered from the start.
- No unnecessary collaboration scope: no real-time multi-user editing, drawing canvas or handwriting recognition in the initial product.

## 3. Users and usage profile

Initial use is single-owner and personal. The user writes, manages and organises notes on Windows or Linux desktop or laptop devices and primarily reads and searches them on a phone. Android and iOS both remain target platforms; the first release ships on whichever the owner uses daily, and the other follows.

| Platform | Primary use | Minimum capability |
| --- | --- | --- |
| Windows desktop | Authoring and management | Full editor, notebook management, search, attachments, backup, pairing. |
| Linux desktop | Authoring and management | Same functional scope; validate supported display environments, especially X11/Wayland/XWayland. |
| Android | Reading and capture (first release) | Offline reading, search, favourites, attachment viewing, quick capture and foreground sync. |
| iOS | Reading and capture (follows) | Offline reading, search, favourites, attachment viewing, quick capture and foreground sync. |

## 4. Scope

### 4.1 In scope for the first useful multi-device release

- Rich-text notes with headings, lists, links, quotes, code and tables, subject to the editor pass/fail criteria.
- Hierarchical notebooks, sections and nested pages, tags, favourites, recent notes, internal links and a quick switcher.
- Full-text search over encrypted local storage.
- Encrypted attachments with in-app image and PDF viewing.
- Local autosave, trash, revision history and purge-from-history.
- OneNote import with a fidelity report; Markdown export.
- Share-sheet quick capture on the first mobile platform.
- Scheduled encrypted backups, retention and automatic restore verification.
- Device pairing, revocation, store-and-forward sync, conflict view and a freshness indicator.
- Windows, Linux and one mobile platform.
- An offline recovery secret, recovery package and recovery tool.
- Signed client updates with downgrade protection.

### 4.2 Deferred or out of scope

- Real-time collaboration or sharing notes with other users.
- Handwriting recognition, drawing canvas and stylus-centric workflows.
- Mandatory hosted storage or a provider-owned notes database.
- AI processing or external AI services.
- Deferred to later phases: browser access, passkeys and FIDO2, direct peer-to-peer transport (STUN/TURN), LAN discovery, multi-instance server and Travel Mode automation.
- Guaranteed continuous mobile background synchronisation.
- Direct peer-to-peer connectivity in the first release.
- Stealth, covert or deceptive modes intended to defeat lawful inspection.

## 5. Functional requirements

| ID | Area | Requirement |
| --- | --- | --- |
| FR-01 | Notes | Create, read, edit, move, archive and delete notes. |
| FR-02 | Organisation | Create and reorder notebooks, sections and nested pages. |
| FR-03 | Formatting | Provide rich text with a versioned app-owned document representation. |
| FR-04 | Search | Search titles, body text and tags using a local index inside encrypted storage. |
| FR-05 | Attachments | Add, view and remove common document and image attachments. |
| FR-06 | Links | Support stable-ID internal links between notes. |
| FR-07 | History | Preserve note revisions and allow restoration without deleting prior history. |
| FR-08 | Offline | Read and edit locally while offline; queue outbound changes. |
| FR-09 | Sync | Synchronise encrypted revision events between paired devices, including when the sender is offline at collection time; preserve conflicting branches. |
| FR-10 | Relay | Hold encrypted changes until acknowledged by each paired device, within a stated retention limit and quota. |
| FR-11 | Pairing | Pair a new device only after approval by an existing trusted device or recovery process. |
| FR-12 | Revocation | Revoke a device and prevent future sync authorisation. |
| FR-13 | Backup | Create a consistent, encrypted full-vault backup. |
| FR-14 | Restore | Restore and validate a vault on a clean installation or replacement device. |
| FR-15 | Export | Export Markdown plus attachments and documented metadata. |
| FR-16 | Import | Import supported formats with conversion warnings. |
| FR-17 | Emergency access | Open a recovery package offline with a recovery tool. Browser access to a live peer is deferred. |
| FR-18 | Recovery package | Export a portable encrypted snapshot and protected recovery envelope. |
| FR-19 | Travel profile | Create a separate travel vault and reduce local data/network exposure. |
| FR-20 | Administration | Show paired devices, last-seen status, pending sync and recovery status. |
| FR-21 | Migration | Import OneNote content through a Joplin Markdown export (D-07), keeping hierarchy, dates and attachments, and report what was lost or cannot be checked. |
| FR-22 | Capture | Accept text, links, images and files from the mobile share sheet. |
| FR-23 | Freshness | Show on each device how current it is and any unsent changes last reported by others. |
| FR-24 | Proven restore | Restore the latest backup to a temporary vault on a schedule, verify it and show the last success. |
| FR-25 | Recovery rehearsal | Periodically ask the user to confirm the recovery secret still works. |
| FR-26 | Purge | Remove chosen content from revisions, trash and queued data; report per-device confirmation and remaining backups. |
| FR-27 | Sensitivity | Per-notebook levels controlling mobile sync, second unlock, export and travel. |
| FR-28 | Travel preview | List exactly what a travel device will hold before departure. |
| FR-29 | Secret hygiene | Detect likely passwords or card numbers on device and offer to purge them. |
| FR-30 | Exit report | State what each export transferred, changed and omitted. |
| FR-31 | Discovery | On-device search in PDFs and images; web clipper; templates; daily note; backlinks; reuse of stored files. |
| FR-32 | Next of kin | Optional split recovery (for example two of three shares); requires specialist review. |

## 6. Technology baseline

| Layer | Working choice | Decision status |
| --- | --- | --- |
| Native client | Uno Platform 7, C#, XAML | Selected subject to platform POC. |
| Runtime | .NET 10 LTS | Baseline; confirm Uno and package support at build start. |
| Rich-text editor | RichEditBox, else TipTap in a WebView, behind IEditorAdapter | Gated at POC-03 (D-02). |
| Domain/application logic | Shared .NET class libraries | Selected. |
| Local database | SQLCipher Community built from pinned source | Default (D-03); prove at POC-05. |
| Database access | Microsoft.Data.Sqlite or another maintained .NET binding | POC decision. |
| Cryptography | NSec (libsodium) and .NET HKDF; design/crypto.md | Default (D-11); prove at POC-06. |
| OS credentials | Windows DPAPI/credential storage; Linux Secret Service; Android Keystore; Apple Keychain | Platform adapters required. |
| Sync service | ASP.NET Core container, HTTPS only, api/openapi.yaml | Accepted (D-01, D-04). |
| Peer data transport | Later: WebRTC via libdatachannel, or a private overlay network (Tailscale or WireGuard) | Deferred. Check binding licences [R19]. |
| Local discovery | mDNS | Deferred. |
| Recovery tool | Small offline .NET tool that opens a recovery package | Replaces the browser client in the first release. |
| Server state | Persistent encrypted-payload store with retention and quotas | Required by the mailbox. |
| Container | OCI image, rootless-capable, Docker/Podman | Selected. |

Platform notes: Uno 7 implements RichEditBox across targets as a recent managed engine. Table layout is a documented limitation and keyboard and accessibility defects have been reported. Treat feature support as unproven until POC-03 passes. Linux documentation names X11 and framebuffer; validate Wayland separately.

.NET 10 is an LTS release with published support through 14 November 2028. Current .NET 11 is an STS release. A production release must re-check the supported LTS and Uno compatibility at the time of dependency freeze. Reference R3.

## 7. Solution structure and separation of concerns

    PrivateNotes/src/
    Client · Domain · Application · Documents
    Persistence · Security · Sync · Import
    Relay.Server (pairing, mailbox)
    Recovery.Tool · Recovery.Protocol
    PrivateNotes/tests/
    Unit · Integration · Security · Platform · Recovery · Sync · Migration
The Domain and Application projects must not reference Uno or provider-specific cloud SDKs. The sync service must not reference the note persistence layer. The recovery tool may share document parsing and protocol packages but not unsafe native storage assumptions.

## 8. Data model and document representation

Use stable opaque identifiers (for example UUIDv7 or another reviewed ID scheme) for vaults, devices, notebooks, notes, attachments, revisions and sync events. IDs must survive renames and moves.

| Entity | Key fields / purpose |
| --- | --- |
| Vault | Vault ID, schema version, key epoch, owner identity, created timestamp. |
| Device | Device ID, public identity key, label, platform, status, sync key epoch, last acknowledged cursor, last-seen. |
| Notebook / Section | Stable ID, parent ID, order key, title, sensitivity level, timestamps, tombstone state. |
| Note | Stable ID, notebook ID, parent note ID (nullable, for nested pages), order key, title, canonical payload, revision heads, timestamps, sensitivity, tombstone state. |
| Revision | Revision ID, note ID, parent revision IDs, content hash, encrypted payload reference, device ID, sequence. |
| Attachment | Attachment ID, encrypted object reference, size, media type, integrity hash, encryption metadata. |
| Tag / NoteTag | Stable tag IDs and many-to-many association. |
| Sync event | Event ID, device ID, sequence, schema version, key epoch, object and revision IDs, parent IDs, encrypted envelope, type. |
| Recovery manifest | Vault schema, included object IDs, snapshot metadata, encrypted key envelope and integrity data. |
| Mailbox item | Recipient device ID, event or chunk reference, ciphertext, expiry, acknowledgement state. |
| Purge marker | Target IDs, issuing device, per-device confirmation. |

Canonical content should be a versioned, application-owned document tree or JSON schema. Do not make RTF, HTML or Markdown the database source of truth. Uno RichEditBox is an editor adapter. Markdown import/export should preserve supported formatting and report any losses. Keep fixtures for round-trip tests. Attachment data is separately encrypted and referenced by stable IDs.

Schema versioning: every event carries a schema version. A device that receives a newer version keeps unknown fields intact, does not overwrite them and asks to be updated.

## 9. Local storage and encryption

Each device maintains its own encrypted local vault. The chosen SQLite encryption implementation must protect the database, indexes, write-ahead log and relevant metadata. No plaintext FTS index or plaintext attachment staging directory is permitted.

Keys, envelopes, pairing and backup formats are defined in design/crypto.md (D-08). In summary: each device has its own local master key; sync uses numbered epoch keys; backups are sealed to a public key derived from the offline recovery secret, so they run unattended.

**Database encryption route**

The free SQLitePCLRaw SQLCipher bundle is deprecated. The project builds SQLCipher Community from pinned source and owns patching (D-03). POC-05 must prove this on each platform.

## 10. Authentication, device identity and recovery

Separate device identity, authorisation to unlock, and recovery. A single-owner, device-paired system has no account to sign in to, so passkeys and FIDO2 are deferred until a hosted service exists (D-05).

| Mechanism | Role | Constraints |
| --- | --- | --- |
| Passkeys / WebAuthn | Deferred: account sign-in if a hosted service appears | Needs a stable relying-party domain. |
| FIDO2 security key | Deferred: optional strong authenticator | Must never be the only route to the vault. |
| OS biometrics | Convenient local unlock gate for an OS- protected key | Not a portable vault credential and not a substitute for recovery. |
| Master passphrase | Fallback key-envelope protection | Use memory-hard KDF and clear setup/recovery guidance. |
| Offline recovery secret | Independent restoration path | High entropy; stored separately from everyday devices; recovery must be tested. |
| WebAuthn PRF extension | Deferred | Only after compatibility and recovery tests. |

Pairing uses a one-time, short-lived invitation (for example a QR code) and explicit approval on an existing trusted device, or the offline recovery process. A new device receives the current sync key and a snapshot through the encrypted mailbox. Revocation blocks future sync and starts a new key epoch; it cannot erase copied data.

## 11. Synchronisation

Store-and-forward over HTTPS (D-01, D-04). The normative rules are in design/sync-protocol.md and api/openapi.yaml. Direct connections are a later phase.

### 11.4 Sync and conflict model

Immutable revisions with parent IDs; idempotent delivery; divergent note revisions are preserved and shown; purge leaves tombstones. See design/sync-protocol.md.

## 12. Container portability and outage recovery

The sync service deploys from the same signed image in cloud or local environments. A provider outage does not affect local vaults. A local instance restores sync for devices that can reach it.

- Support Docker and Podman-compatible OCI deployment.
- Run rootless where available; non-root application user; read-only filesystem where practical.
- Drop unnecessary Linux capabilities; use seccomp; no privileged mode; no host container socket mounts.
- Expose only required ports; do not act as a general-purpose proxy into the host network.
- Inject secrets at runtime; never embed secrets in the image.
- Pin base images and dependencies; produce an SBOM; sign and verify images; scan and patch regularly.
- Cache signed images, configuration and deployment instructions for offline redeployment.
- Use a stable, user-controlled endpoint identity or explicit trust pinning for self-hosted deployment.
- Document that containerisation does not isolate the host kernel or make a compromised host safe.

## 13. Emergency access

A small offline recovery tool opens a recovery package with the recovery secret, lists and searches notes read-only and exports them. It needs no server, original device or network. It is released, signed and tested with each format change.

The browser client is deferred: it depends on a live trusted peer and on the integrity of served JavaScript. If revived, it must keep no plaintext or long-lived keys in browser storage.

### 13.1 Everyday local exposure (baseline, not only Travel Mode)

- Exclude windows from screen capture and Windows Recall, and blur app-switcher previews, where the platform allows.
- Ask mobile keyboards not to learn note text; suppress notification previews.
- Exclude vault data from OS cloud backup unless encrypted by the app.
- View images and PDFs in the app; warn before opening externally and clean temporary files.

## 14. Travel security mode

Travel Mode is data minimisation and operational restriction, not anti-forensic protection or a method to defeat lawful inspection. It should support a separate travel vault with its own key hierarchy and only deliberately selected information.

- Do not synchronise the primary vault onto a travel device unless essential.
- Disable automatic peer discovery and background synchronisation in the travel profile.
- Suppress sensitive notification previews and minimise local attachment caches, thumbnails, temporary files and recent-item metadata.
- Use device encryption, current patches and a strong device passcode; avoid unnecessary applications and accounts.
- Provide a preparation checklist and post-travel review.
- Do not provide stealth vaults, deceptive authentication or claims that the application can prevent lawful inspection.
- Users should check current FCDO advice and applicable local law; the application cannot guarantee confidentiality under coercion or device seizure.

## 15. Backup, recovery and portability

- Encrypted full-vault snapshot including schema, notes, revisions, tags, links, attachments and manifests.
- Recovery-key envelope is independent of cloud-provider identity and independently stored.
- Test backup restore to a clean device and across supported platforms.
- Provide Markdown export with attachments and documented metadata; report unsupported formatting.
- Recovery package must be independently usable when no original device or sync service service is available.
- Regularly verify backups by restoring samples; a successful export is not a verified backup until restored.
- Back up automatically on a schedule to a second location, with retention, and verify by test restore.

## 16. Non-functional requirements

| Area | Requirement |
| --- | --- |
| Security | Threat-modelled, encrypted at rest and in transit, authenticated peers, least privilege, secure updates. |
| Availability | Local notes remain readable without network or sync service. Sync is eventual/best-effort, not real- time guaranteed. |
| Performance | Search over a realistic personal vault should feel immediate; define and benchmark a representative fixture. |
| Reliability | Autosaved local commits survive process termination; event replay is idempotent; conflicts preserve data. |
| Portability | Windows, Linux, Android and iOS; same container runs locally and on supported OCI hosts. |
| Accessibility | Keyboard navigation, screen reader labels, scalable text, contrast and mobile input. |
| Maintainability | Modular .NET solution, dependency inventory, schema migrations, documented protocols and automated tests. |
| Privacy | No note telemetry; minimal sync service metadata; configurable and documented retention. |
| Commercial readiness | Licence inventory, SBOM, signed artefacts, vulnerability process, release support policy. |
| Updates | Signed updates with downgrade protection; mixed-version devices never lose data. |
| Regulatory | Before distribution, assess the EU Cyber Resilience Act: reporting duties have applied since 11 September 2026 and main obligations apply from 11 December 2027 [R20]. Non-monetised open source is treated differently. Check app store encryption declarations. Take legal advice. |

## 17. Release gates (same IDs as the backlog)

| Gate | Proof | Pass condition |
| --- | --- | --- |
| G0 | Feasibility: POC-00 to POC-07, POC-09 and POC-10 | Need confirmed; editor criteria met; encrypted database route chosen; keys proven; offline-sender sync works. |
| G1 | Local vault and recovery | Encrypted vault, backup, restore and recovery secret work on first-release platforms. |
| G2 | Notes and migration | Core notes, search, attachments, OneNote import and share capture work. |
| G3 | Multi-device | Pairing, revocation, offline-sender sync, conflict view and freshness work. |
| G4 | First release | Security tests, lost-device drill, signed builds and updates, licence inventory. |
| G5 | Public distribution | External review, penetration test, SBOM, support, vulnerability process and regulatory assessment. |

## 18. Open decisions

See decisions.md for accepted, default and gated decisions and the questions still needing the owner.

## References and technical reading

Links were checked on 23 December 2026 where practical. Platform capabilities, service pricing, supported OS versions and licences can change. Re-check them before selecting production dependencies.

[R1] Uno Platform supported platforms and requirements: https://platform.uno/docs/articles/getting-started/requirements.html - Windows, Linux, Android and iOS targets; Linux environment notes.

[R2] Uno Platform RichEditBox: https://platform.uno/docs/articles/controls/RichEditBox.html - Rich-text feature matrix and RTF stream support.

[R3] .NET support policy: https://dotnet.microsoft.com/en-us/platform/support/policy - .NET 10 LTS and current support dates; re-check at implementation.

[R4] Standalone Blazor WebAssembly hosting models: https://learn.microsoft.com/en-us/aspnet/core/blazor/hosting-models - Client-side execution and static hosting model.

[R5] Blazor WebAssembly deployment: https://learn.microsoft.com/en-us/aspnet/core/blazor/host-and-deploy/webassembly - Static deployment details and mobile browser considerations.

[R6] SQLCipher licensing: https://www.zetetic.net/sqlcipher/license/ - Community and commercial licence distinctions.

[R7] SQLCipher for .NET: https://www.zetetic.net/sqlcipher/sqlcipher-for-dotnet/ - Official .NET commercial package position; compare with supported community build options.

[R8] WebAuthn passkeys in ASP.NET Core: https://learn.microsoft.com/en-us/aspnet/core/security/authentication/passkeys - Passkey authentication concepts and implementation constraints.

[R9] WebRTC specification: https://www.w3.org/TR/webrtc/ - Peer connection and data channel APIs.

[R10] WebRTC data channel protocol: https://www.rfc-editor.org/rfc/rfc8831 - Data channel transport protocol.

[R11] ICE: Interactive Connectivity Establishment: https://www.rfc-editor.org/rfc/rfc8445 - NAT traversal and path selection.

[R12] NIST SP 800-190: Application Container Security Guide: https://csrc.nist.gov/pubs/sp/800/190/final - Container threat and operational controls.

[R13] Docker rootless mode: https://docs.docker.com/engine/security/rootless/ - Reducing host privilege exposure.

[R14] Sigstore Cosign: https://docs.sigstore.dev/cosign/ - Container and artifact signature verification.

[R15] NPSA travel security guidance: https://www.npsa.gov.uk/system/files/secure-innovation-travel-security-guidance.pdf - Travel device preparation and data minimisation.

[R16] UK FCDO foreign travel advice: https://www.gov.uk/foreign-travel-advice - Current jurisdiction-specific travel guidance.

[R17] SQLitePCLRaw 3.0 release notes (free encrypted builds discontinued): https://github.com/ericsink/SQLitePCL.raw/blob/main/v3.md

[R18] Uno RichEditBox table layout limitation: https://github.com/unoplatform/uno/issues/26496

[R19] libdatachannel: https://libdatachannel.org/

[R20] European Commission, Cyber Resilience Act reporting duties: https://commission.europa.eu/news-and-media/news/safer-and-more-secure-digital-products-2026-09-11_en

