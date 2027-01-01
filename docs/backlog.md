# Backlog

Statuses: Todo, In progress, Blocked, Done (with evidence link). Sizes S, M, L are relative. Priorities: P0 gate, P1 required, P2 should, P3 deferred. First release is M0 to M4.

M0 task cards: tasks/M0.md. Cards for later milestones are written and reviewed after the preceding gate. M7 is not to be started without a new decision.

## M0 - Feasibility

Exit: Build decision made; editor, database, keys and offline-sender sync proven.

### POC-00 Trial existing products
P0 · Product · S · Depends: none · Status: Done

Use Anytype and Joplin for one week with non-sensitive notes; record failures and make a build/no-build decision. Evidence: `spikes/POC-00/RESULT.md` (owner trial; decision: **build**; Joplin OneNote import kept what matters — informs D-07).

### POC-01 Build the platform shell
P0 · Platform · M · Depends: none · Status: Done

Uno shell launches on Windows, Linux and Android; iOS compile check optional. Evidence: `spikes/POC-01/RESULT.md` (owner confirmed Windows, Linux and Android launches on 2026-12-23; CI workflow committed, execution pending remote).

### POC-02 Validate Linux desktop display compatibility
P0 · Platform · M · Depends: POC-01 · Status: Done

Test the intended Linux distributions, X11 and Wayland/XWayland environments, keyboard, clipboard, scaling and packaging. Document supported combinations. Evidence: `spikes/POC-02/RESULT.md` (owner-verified: Ubuntu 24.04 LTS on X11 and Wayland/XWayland; keyboard, clipboard, scaling, packaging all work).

### POC-03 Decide the editor
P0 · Editor · L · Depends: POC-01 · Status: Done

Pass requires: editable grid tables, clean paste, Tab and standard keys, phone keyboard/IME, undo and screen-reader use on first-release platforms. If RichEditBox fails, apply the same test to a web editor in a web view. Evidence: `spikes/POC-03/RESULT.md` (owner-verified: RichEditBox passed every criterion on Windows, Linux and Android; TipTap fallback not needed — D-02 resolved to RichEditBox).

### POC-04 Define canonical document schema prototype
P0 · Documents · L · Depends: POC-03 · Status: Done

Round-trip a representative note between the app-owned versioned model and the chosen editor. Markdown export reports unsupported formatting. Evidence: `spikes/POC-04/RESULT.md` (canonical model + validator for `schemas/document.v1.json`; RTF codec with metadata anchors; 7/7 fixtures lossless through a real RichEditBox; unknown nodes preserved; Markdown loss report).

### POC-05 Prove encrypted SQLite stack
P0 · Persistence · L · Depends: POC-01 · Status: Done

Build SQLCipher from pinned source for Windows, Linux and Android; wrong key fails; no plaintext in database or journals; FTS5 and backup work; licence notice. Evidence: `spikes/POC-05/RESULT.md` (SQLCipher 4.21.0 + OpenSSL 3.5.10 built for win-x64/linux-x64/android-arm64; 4/4 tests pass on Windows and Linux; android-arm64 artifact verified as AArch64 ELF; owner confirmed on-device Android run 2026-12-27).

### POC-06 Validate key hierarchy and OS keystores
P0 · Security · L · Depends: POC-01 · Status: Done

Implement design/crypto.md constructions with committed vectors; store keys on Windows, Linux Secret Service and Android Keystore; clean restore. Evidence: `spikes/POC-06/RESULT.md` (23/23 tests pass on Windows and Linux incl. real gnome-keyring Secret Service round trip in Docker; owner confirmed Android Keystore on-device run 2026-12-27).

### POC-09 Build pairing and mailbox service prototype
P0 · Rendezvous · M · Depends: POC-06 · Status: Done

Service implements api/openapi.yaml; contract, replay, revocation and no-plaintext tests pass. Evidence: `spikes/POC-09/RESULT.md` (ASP.NET Core service over db/server.sql; 29/29 tests pass on Windows incl. OpenAPI contract match, replay/skew/revocation rejection, idempotent fan-out delivery, no-plaintext canary scan).

### POC-07 Prove sync when the sender is offline
P0 · Sync · M · Depends: POC-09 · Status: Done

Laptop uploads an encrypted change and sleeps; phone on mobile data collects and decrypts it. Service storage contains no plaintext. Evidence: `spikes/POC-07/RESULT.md` (owner-observed on real devices over TLS against the POC-10 container on a temporary host, 2026-12-27).

### POC-10 Run the same signed container locally and on one cloud host
P0 · Container · M · Depends: POC-09 · Status: Done

Run the same signed image locally and on one cloud host, including persistent storage and TLS identity. Evidence: `spikes/POC-10/RESULT.md` (rootless read-only container with one data volume; SBOM-attested image pushed to a registry, cosign-verified, pulled and run; restart keeps queued deliveries; TLS listener verified; owner confirmed the cloud-host run 2026-12-27 — same signed image digest works locally and on the host).

## M1 - Local vault and recovery

Exit: Encrypted vault restores onto a clean device.

### FND-01 Create modular .NET solution
P0 · Architecture · M · Depends: POC-01 · Status: Todo

Separate Client, Domain, Application, Documents, Import, Persistence, Security, Sync, Relay.Server, Recovery.Tool and tests. No cloud SDK in the domain layer.

### FND-02 Set up CI for four client platforms
P1 · Build · M · Depends: FND-01 · Status: Todo

Build and test first-release platforms, keeping all four compiling; pin SDK and dependency versions.

### FND-03 Set up code quality and test gates
P1 · Build · S · Depends: FND-01 · Status: Todo

Enable formatting, analyzers, unit/integration test pipeline, dependency scanning and build artefact retention.

### FND-04 Implement stable entity identifiers and schema migrations
P0 · Data model · M · Depends: FND-01, POC-05 · Status: Todo

db/client.sql as versioned migrations with upgrade tests; UUIDv7 identifiers.

### FND-05 Implement the key model
P0 · Security · L · Depends: POC-06 · Status: Todo

design/crypto.md keys and envelopes; recovery secret shown once; vectors and tamper tests pass.

### FND-06 Implement fail-closed encrypted database open
P0 · Security · M · Depends: POC-05, FND-05 · Status: Todo

No plaintext fallback. Incorrect key or missing encryption provider fails clearly and does not create an unencrypted vault.

### FND-07 Implement local unlock and inactivity lock
P1 · Security · M · Depends: FND-05 · Status: Todo

Master passphrase and OS-protected convenience unlock; manual lock and configurable timeout. Secrets excluded from logs.

### FND-08 Build desktop application shell
P1 · UI · M · Depends: FND-01 · Status: Todo

Navigation, notebook tree, note list, editor panel, status area and responsive layout.

### FND-09 Build mobile library shell
P1 · UI · M · Depends: FND-01 · Status: Todo

Mobile navigation for notebooks, recent notes, favourites and search. Large touch targets and accessible reading layout.

### FND-10 Implement encrypted repository layer
P0 · Persistence · L · Depends: FND-04, FND-06 · Status: Todo

Transactions, database opening, migrations and repository tests on all targets.

### FND-11 Implement privacy-safe diagnostics
P1 · Diagnostics · M · Depends: FND-01, FND-06 · Status: Todo

Diagnostics exclude note text, title, attachment names, keys, tokens and raw payloads; user can inspect export before sharing.

### FND-12 Suppress local leakage
P0 · Security · M · Depends: FND-08, FND-09 · Status: Todo

Screen capture and Recall exclusion, preview blur, keyboard learning, notification and OS backup exclusion where supported; document gaps.

### AUTH-04 Implement OS biometric convenience unlock
P1 · Key management · L · Depends: FND-07 · Status: Todo

Use platform key storage to gate access to a local key envelope; biometric failure has a controlled fallback.

### AUTH-05 Implement offline recovery secret
P0 · Recovery · L · Depends: FND-05 · Status: Todo

Generate high-entropy recovery material, stored separately; unlock the key envelope on a clean device without cloud identity.

### APP-13 Implement encrypted full-vault backup
P1 · Backup · L · Depends: FND-05, FND-10 · Status: Todo

Consistent, independently protected snapshot of database, attachments (as they are added), schema metadata and key envelope.

### APP-14 Implement verified restore
P0 · Backup · L · Depends: APP-13, AUTH-05 · Status: Todo

Restore to a new location; verify DB, notes, revisions, tags, links and attachment integrity before replacing active vault.

### APP-18 Schedule backups and prove restores
P0 · Backup · M · Depends: APP-14 · Status: Todo

Scheduled backup to a second location with retention; periodic temporary restore and verification; show last success.

### APP-19 Rehearse the recovery secret
P1 · Recovery · S · Depends: AUTH-05 · Status: Todo

Periodic confirmation without storing the secret.

## M2 - Notes and migration

Exit: OneNote library imported; notes usable offline on desktop and phone.

### APP-01 Implement notebook and section management
P1 · Notes · M · Depends: FND-10, FND-08 · Status: Todo

Create, rename, reorder, nest, move and archive. Stable IDs and links survive moves and renames.

### APP-02 Implement note create/read/edit/delete
P1 · Notes · M · Depends: FND-10, APP-01 · Status: Todo

Notes persist offline with title, canonical document payload, timestamps and revision head. Deletion is recoverable.

### APP-03 Integrate RichEditBox adapter
P1 · Editor · L · Depends: POC-03, POC-04, APP-02 · Status: Todo

Editor loads/saves versioned canonical document model; editing semantics remain outside the persistence model.

### APP-04 Implement transactional autosave
P1 · Editor · M · Depends: APP-03 · Status: Todo

Debounced edits commit locally; UI distinguishes saved locally from synced; process termination does not lose acknowledged changes.

### APP-05 Implement tags and favourites
P1 · Organisation · S · Depends: APP-02 · Status: Todo

Multiple tags, tag filters, pinned notes and favourite list on desktop/mobile.

### APP-06 Implement encrypted full-text search
P1 · Search · M · Depends: FND-06, APP-02 · Status: Todo

Search title/body/tags using an index inside encrypted DB; no plaintext sidecar or external index.

### APP-07 Implement note revision history
P1 · History · M · Depends: APP-02, APP-04 · Status: Todo

Meaningful saves create immutable revisions; restoring creates a new revision.

### APP-08 Implement internal note links
P2 · Links · S · Depends: APP-02 · Status: Todo

Stable-ID links open target notes and display useful broken-link state when deleted.

### APP-09 Implement encrypted attachment store
P1 · Attachments · L · Depends: FND-05, FND-10 · Status: Todo

Per-object encrypted file payload, opaque identifiers, integrity checks and safe temporary-file handling.

### APP-10 Implement trash and restore
P1 · Trash · M · Depends: APP-02, APP-09 · Status: Todo

Soft-delete with tombstones; restore without orphaning attachments; explicit permanent purge.

### APP-11 Implement Markdown export
P1 · Portability · M · Depends: POC-04, APP-09 · Status: Todo

Export supported document content, metadata and attachments; warn about formatting losses.

### APP-12 Implement Markdown import
P1 · Portability · M · Depends: APP-11 · Status: Todo

Import supported Markdown and attachments into new note IDs; validate and report conversion issues.

### APP-15 Implement offline reader and local search
P1 · Mobile · M · Depends: FND-09, APP-03, APP-06 · Status: Todo

Read all locally available notes, browse hierarchy, search, favourite and view supported attachments offline.

### APP-16 Implement mobile quick capture
P1 · Mobile · S · Depends: APP-02, APP-04 · Status: Todo

Capture a simple note into Inbox and save immediately to local encrypted DB. Queue for later sync.

### APP-20 Import OneNote content via Joplin export
P1 · Migration · L · Depends: APP-09, APP-03, APP-12 · Status: Todo

Import Markdown with front matter; dry run and report per design/documents-and-import.md; hostile-input tests.

### APP-21 Share-sheet capture
P1 · Mobile · M · Depends: APP-16, APP-09 · Status: Todo

Text, links, images and files saved encrypted to Inbox while offline.

### APP-22 In-app image and PDF viewers
P1 · Attachments · M · Depends: APP-09 · Status: Todo

No plaintext copies; warn on external open.

### APP-24 Nested pages, recents and quick switcher
P1 · Organisation · S · Depends: APP-02 · Status: Todo

Parent page field, recent list and keyboard switcher.

## M3 - Pairing and sync

Exit: Paired devices sync without being online together.

### SYN-01 Define versioned sync service protocol
P0 · Protocol · M · Depends: POC-09 · Status: Todo

api/openapi.yaml and design/sync-protocol.md implemented; unknown versions fail safely.

### SYN-02 Implement device registration and request signing
P1 · Server · M · Depends: SYN-01 · Status: Todo

Devices derive from roster entries; signature, skew, nonce and revocation checks.

### SYN-04 Implement container hardening
P0 · Server · M · Depends: POC-10 · Status: Todo

Non-root, rootless-compatible, read-only root where practical, drop capabilities, seccomp, resource limits, no host socket/mount.

### SYN-17 Implement encrypted mailbox
P0 · Server · L · Depends: SYN-02, SYN-04 · Status: Todo

Persistent ciphertext, per-recipient acknowledgement, expiry, quotas and rate limits.

### SYN-05 Implement local single-instance mode
P1 · Server · M · Depends: SYN-17 · Status: Todo

Single-instance service on local hardware with persistent ciphertext storage; senders retain unacknowledged changes.

### SYN-15 Implement paired-device list and revocation
P1 · Device management · M · Depends: SYN-02, FND-05 · Status: Todo

List device label, platform, last seen; revoke future access and show cached-data limitation.

### AUTH-07 Implement device pairing approval
P0 · Device management · L · Depends: SYN-15, FND-05 · Status: Todo

Trusted device approves a one-time invitation; expired or replayed invitations fail; new device receives the current sync key.

### AUTH-08 Implement sync key epochs
P0 · Device management · L · Depends: AUTH-07 · Status: Todo

New epoch on revocation; revoked device excluded; document that held data remains.

### SYN-10 Implement durable outbound event queue
P0 · Sync · L · Depends: APP-07, SYN-01 · Status: Todo

Every committed change creates an event transactionally; retries safe; server cannot decrypt payload.

### SYN-11 Implement incremental peer reconciliation
P0 · Sync · L · Depends: SYN-17, SYN-10, AUTH-07 · Status: Todo

Upload and fetch by cursor; apply events transactionally and idempotently; acknowledge only after commit.

### SYN-21 Mixed-version compatibility
P0 · Protocol · M · Depends: FND-04, SYN-10 · Status: Todo

Schema version on events; unknown fields preserved; prompt to update.

### SYN-12 Implement revision ancestry and conflict preservation
P0 · Sync · L · Depends: APP-07, SYN-11 · Status: Todo

Divergent revisions retained; no timestamp-only last-write-wins; conflict resolution creates a new merge revision.

### SYN-18 Bootstrap and expired-cursor resync
P0 · Sync · M · Depends: SYN-11, AUTH-07 · Status: Todo

New or stale device receives a verified encrypted snapshot.

### SYN-19 Conflict view
P1 · Sync · M · Depends: SYN-12 · Status: Todo

Desktop side-by-side comparison; resolution creates a merge revision.

### SYN-20 Freshness indicator
P1 · Sync · S · Depends: SYN-11 · Status: Todo

Show last sync time and peers’ last reported unsent count.

### SYN-13 Implement resumable attachment transfer
P1 · Sync · L · Depends: APP-09, SYN-11 · Status: Todo

Encrypted resumable chunks through the mailbox; available only after full verification.

### SYN-14 Implement sync status and retry UX
P1 · Sync · M · Depends: SYN-10, SYN-11 · Status: Todo

Display local-save, pending, syncing, up-to-date and error; manual retry; show last successful peer sync.

### APP-23 Purge from history
P1 · History · M · Depends: APP-07, SYN-11 · Status: Todo

Remove content from revisions, trash and queues; per-device confirmation; list outstanding backups.

## M4 - First release assurance

Exit: Drills and security tests pass; signed, updatable builds.

### REC-01 Define encrypted recovery package format
P1 · Recovery · M · Depends: APP-13, AUTH-05 · Status: Todo

Portable manifest, encrypted snapshot, attachments, schema version, hashes and recovery-key envelope.

### REC-02 Test recovery package on fresh installation
P0 · Recovery · L · Depends: REC-01, APP-14 · Status: Todo

Restore full vault, notes and attachments without original devices or cloud identity.

### REC-08 Offline recovery tool
P0 · Recovery · M · Depends: REC-01 · Status: Todo

Signed, networkless, read-only: open package, search and export.

### SEC-01 Create cryptographic regression suite
P0 · Testing · L · Depends: FND-05 · Status: Todo

Known-answer tests, tamper rejection, nonce uniqueness controls, wrong-key checks, envelope versioning and migration fixtures.

### SEC-02 Create sync fault-injection suite
P0 · Testing · L · Depends: SYN-11, SYN-12 · Status: Todo

Duplicate/out-of-order events, interruption, restart, stale cursor, offline edits, concurrent revisions and malformed signalling.

### SEC-03 Inspect traffic, files and logs
P0 · Testing · L · Depends: FND-06, SYN-11 · Status: Todo

No plaintext in database sidecars, traffic, service storage or logs, crash reports or temporary files.

### SEC-04 Run mobile application security verification
P1 · Testing · L · Depends: AUTH-04, APP-15 · Status: Todo

Use OWASP MASVS as a baseline for storage, crypto, authentication, network and platform integration.

### SEC-05 Run container security assessment
P1 · Testing · M · Depends: SYN-04 · Status: Todo

Rootless/non-root, capability restrictions, no dangerous mounts, image scanning, signature validation and runtime limits.

### SEC-06 Conduct independent threat-model review
P1 · Testing · L · Depends: AUTH-08, SYN-17, REC-08 · Status: Todo

Review pairing, mailbox, key epochs, recovery and endpoint assumptions with a security specialist.

### DR-01 Demonstrate cloud outage operation
P0 · Resilience · M · Depends: SYN-05 · Status: Todo

Disable cloud service; local vaults work; devices sync through a local instance.

### DR-02 Document recovery endpoint configuration
P1 · Resilience · M · Depends: SYN-01, SYN-05 · Status: Todo

Service endpoint is user-configurable; changing host keeps device trust; restore on a new host documented.

### DR-03 Run backup restore and lost-device exercise
P0 · Resilience · M · Depends: APP-14, SYN-15, AUTH-05 · Status: Todo

Recover from backup, revoke a lost device and explain that prior local copies cannot be remotely erased.

### REL-01 Create signed platform release builds
P1 · Distribution · L · Depends: FND-02 · Status: Todo

Produce Windows/Linux installers and Android/iOS packages; signing keys protected and documented.

### REL-03 Create dependency and licence inventory
P0 · Licensing · M · Depends: FND-01, POC-05 · Status: Todo

Identify direct/transitive/native licences; verify Uno, .NET, editor, SQLite encryption, cryptography, WebRTC and container dependencies.

### REL-09 Signed client updates
P0 · Distribution · M · Depends: REL-01 · Status: Todo

Signed update channel with downgrade protection and tested rollback plan.

## M5 - Second platform and enhancements

Exit: Second phone platform and selected enhancements accepted.

### PLT-01 Ship iOS
P1 · Platform · L · Depends: APP-15, APP-21, SYN-11 · Status: Todo

Parity for reading, search, capture, security and sync.

### APP-17 Implement mobile attachment cache controls
P2 · Mobile · M · Depends: APP-09, APP-15 · Status: Todo

On-demand or automatic cache policy; display download state; avoid large mobile-data transfers without consent.

### APP-25 Search PDFs and images
P2 · Search · L · Depends: APP-06, APP-09 · Status: Todo

On-device text extraction and OCR; index stays encrypted.

### APP-26 Web clipper
P2 · Capture · M · Depends: APP-21 · Status: Todo

Save article or selection into the vault without a third-party service.

### APP-27 Templates and daily note
P2 · Notes · S · Depends: APP-02 · Status: Todo

Create from template; one-step daily note.

### APP-28 Backlinks and file reuse
P3 · Links · M · Depends: APP-08, APP-09 · Status: Todo

Backlinks for notes and attachments; attach an existing stored file.

### APP-29 Notebook sensitivity levels
P2 · Security · M · Depends: FND-07, SYN-11 · Status: Todo

Control mobile sync, second unlock, export and travel.

### APP-30 Detect secrets
P2 · Security · M · Depends: APP-23 · Status: Todo

On-device detection of likely passwords and card numbers; offer purge.

### APP-31 Exit report
P2 · Portability · S · Depends: APP-11 · Status: Todo

Every export states transferred, changed and omitted content.

### TRV-01 Implement separate travel vault
P1 · Travel · L · Depends: FND-05, APP-02 · Status: Todo

Independent database and key envelope; selected notes only; never a view/filter over the primary vault.

### TRV-02 Implement travel profile controls
P1 · Travel · M · Depends: TRV-01 · Status: Todo

Disable automatic peer discovery/background sync and attachment prefetch; suppress note notification previews.

### TRV-03 Audit local plaintext leakage
P0 · Travel · L · Depends: APP-06, APP-09, TRV-02 · Status: Todo

Inspect thumbnails, recents, temp files, clipboard, FTS sidecars, crash logs and OS previews. Document unavoidable platform caches.

### TRV-04 Implement pre-travel checklist
P1 · Travel · M · Depends: TRV-01, APP-14 · Status: Todo

Verify separate travel vault, device encryption, patch status, backups, credentials and network policy; no misleading green status.

### TRV-05 Implement post-travel review
P2 · Travel · S · Depends: TRV-04, SYN-15 · Status: Todo

Review device activity, revoke travel device if unused, check for security updates and guide user through compromise response.

### TRV-06 Travel packing preview
P2 · Travel · S · Depends: TRV-01, APP-29 · Status: Todo

Exact list, size, attachments, links and history before departure.

### AUTH-09 Next-of-kin split recovery
P3 · Recovery · L · Depends: AUTH-05, SEC-06 · Status: Todo

For example two of three shares; specialist design review required.

## M6 - Distribution readiness

Exit: Public release requirements met.

### REL-02 Create signed OCI image release
P1 · Distribution · M · Depends: SYN-04, SEC-05 · Status: Todo

Image uses pinned base, non-root user, SBOM, signature/provenance and deployment verification.

### REL-04 Write self-hosting and outage runbook
P1 · Operations · M · Depends: REL-02, DR-01 · Status: Todo

Docker/Podman deployment, rootless mode, TLS, endpoint identity, backup, restore, upgrades and offline deployment.

### REL-05 Write security and privacy documentation
P1 · Operations · M · Depends: SEC-06 · Status: Todo

Threat model summary, data flows, residual risks, metadata disclosure, travel limitation and recovery warnings.

### REL-06 Create vulnerability disclosure and patch policy
P1 · Operations · M · Depends: REL-05 · Status: Todo

Public security contact, triage process, supported versions, patch cadence and incident notices.

### REL-07 Define distribution and support model
P2 · Commercial · M · Depends: REL-03, REL-05 · Status: Todo

Free/self-hosted rendezvous, optional managed rendezvous, supported platforms, upgrade policy and commercial service boundaries.

### REL-08 Perform accessibility and usability review
P1 · Quality · M · Depends: APP-03, APP-15 · Status: Todo

Keyboard support, screen readers, contrast, scalable text and mobile reading flows.

### REL-10 Regulatory and store assessment
P1 · Legal · S · Depends: REL-03 · Status: Todo

Cyber Resilience Act role and duties; app store encryption declarations; legal advice.

## M7 - Deferred

Exit: Only started on a new decision.

### POC-08 Prove WebRTC browser-to-native transport
P3 · Networking · L · Depends: POC-13 · Status: Todo

Connect standalone browser client to a native trusted peer. Test Safari iOS and Chromium Android/desktop. Verify peer identity binding and reconnection.

### POC-11 Validate passkeys and FIDO2 on target platforms
P3 · Auth · M · Depends: POC-01 · Status: Todo

Register and authenticate with platform passkeys and USB/NFC security keys. Confirm relying-party domain and offline/local-auth behaviour.

### POC-12 Evaluate WebAuthn PRF compatibility
P3 · Auth · L · Depends: POC-11 · Status: Todo

Test exact browser/authenticator combinations, including YubiKey and mobile platforms. Treat as optional unless support is reliable and recoverable.

### POC-13 Compare direct transports
P3 · Networking · L · Depends: POC-07 · Status: Todo

Compare libdatachannel (WebRTC) with a private overlay network; check binding licences.

### SYN-06 Implement local LAN peer discovery
P3 · Networking · M · Depends: POC-13 · Status: Todo

Use mDNS or equivalent; discovery never implies trust; authenticate discovered device before data exchange.

### SYN-07 Implement direct peer connection and identity binding
P3 · Networking · L · Depends: POC-13, AUTH-07 · Status: Todo

Establish encrypted peer session and verify remote device public identity against trusted-device record.

### SYN-08 Implement remote ICE/STUN connectivity
P3 · Networking · L · Depends: SYN-07 · Status: Todo

Test direct connectivity on IPv6, home NAT, mobile data, CGNAT and restrictive firewall. UI explains failure modes.

### SYN-09 Evaluate TURN relay fallback
P3 · Networking · L · Depends: SYN-08 · Status: Todo

Optional TURN relay; app-layer encryption remains; document metadata exposure, cost and self-host options.

### SYN-16 Add optional multi-instance rendezvous state adapter
P3 · Scale · L · Depends: SYN-05 · Status: Todo

Portable Redis/NATS-compatible state/pub-sub adapter for commercial scale; core protocol unchanged.

### AUTH-01 Implement passkey registration and authentication
P3 · Authentication · L · Depends: POC-11 · Status: Todo

Use WebAuthn with a stable configured RP ID; validate origin, challenge, expiry and credential status.

### AUTH-02 Support FIDO2 security keys
P3 · Authentication · M · Depends: AUTH-01 · Status: Todo

Register primary and backup security keys; test USB/NFC and user verification across target platforms.

### AUTH-03 Keep account authentication separate from vault unlock
P3 · Key management · M · Depends: FND-05, AUTH-01 · Status: Todo

Passkey assertion alone does not expose vault keys; key envelopes are explicit and independently recoverable.

### AUTH-06 Evaluate WebAuthn PRF key envelope
P3 · Recovery · L · Depends: POC-12, AUTH-03 · Status: Todo

Only enable when browser/authenticator support, interoperability and backup/recovery pass; do not require for baseline.

### REC-03 Create standalone Blazor WebAssembly PWA
P3 · Emergency web · L · Depends: FND-01 · Status: Todo

Static client bundle; no server-side circuit; shared domain/recovery protocol packages.

### REC-04 Implement read-only trusted-peer recovery
P3 · Emergency web · L · Depends: REC-03, SYN-07, AUTH-07 · Status: Todo

Browser client authenticates and retrieves selected notes from an approved peer; no server-side note repository.

### REC-05 Prevent persistent plaintext browser data
P3 · Emergency web · M · Depends: REC-04 · Status: Todo

No note content or long-lived keys in localStorage, IndexedDB, service-worker cache, analytics or crash telemetry.

### REC-06 Implement browser session expiry and lock
P3 · Emergency web · M · Depends: REC-04 · Status: Todo

Short-lived session, explicit lock, best-effort memory clearing, no silent session restoration.

### REC-07 Harden recovery client distribution
P3 · Emergency web · M · Depends: REC-03 · Status: Todo

CSP, no third-party scripts, pinned dependencies, release verification, separate offline bundle and provenance.

### SYN-03 Implement short-lived signalling relay
P3 · Server · M · Depends: SYN-01, SYN-02 · Status: Todo

Route authenticated offers/answers/candidates only to paired device IDs. Strict size, rate and replay limits.
