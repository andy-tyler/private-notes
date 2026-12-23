# Project history

Background only. Not a source of requirements.

**How to use this archive**

Use this document to restore project context in a future conversation. It records the material decisions, reasoning, risks and open items in chronological order. It is not a word-for-word transcript and should not override newer approved specifications.

Sections 1 to 9 are history. Where they differ from section 13, section 13 and the current specification apply.

## 1. Original request: secure alternatives to OneNote

The project began with research into popular secure alternatives to Microsoft OneNote. The main distinction was between service-side encryption and end-to-end encryption. Applications considered included Joplin, Notesnook, Obsidian, Standard Notes, Anytype and Apple Notes, alongside mainstream cloud services such as Notion, Evernote and Craft.

The security discussion distinguished encryption in transit, encryption at rest and end-to-end encryption. It also covered local file ownership, optional sync providers, account controls and export portability. The user does not require drawing, handwriting or collaboration features.

## 2. Decision to consider building a bespoke application

The user asked whether a private note-taking application could be built for one person initially, with possible distribution later. The desired product is not intended to compete commercially at the outset, but future commercial potential should not be blocked by early design choices.

The product direction became a local-first knowledge management application: rich-text notes, notebooks/sections, nested pages, tags, search, attachments, history, backup, import/export and internal links. The initial approach avoids sharing, collaboration, handwriting and drawing.

## 3. Multi-device requirement

The user clarified that notes are consumed on mobile devices but written and managed on desktop/laptop, using Windows or Linux. Multi-device access therefore became a core requirement rather than a later enhancement. Desktop is the primary editor/management environment; mobile prioritises reading, search, favourites, attachment viewing and quick capture. All devices should retain offline copies.

## 4. Technology choices and revisions

| Option considered | Reason considered | Outcome |
| --- | --- | --- |
| Joplin / Notesnook / Obsidian etc. | Existing products may meet needs quickly. | Useful benchmark; custom build pursued for control and extensibility. |
| Tauri + TypeScript + Rust | Web editor ecosystem plus native backend. | Strong alternative; not selected after user stated C#/.NET experience. |
| Flutter + Dart | Single cross-platform UI for four platforms. | Superseded; introduced a separate language ecosystem without a decisive project advantage. |
| Avalonia + C# | C# cross-platform UI and .NET tooling. | Credible alternative; rich-text editor/licensing trade-offs made it less compelling. |
| Uno Platform + C#/.NET | C#-first cross-platform client and RichEditBox. | Current working choice, subject to platform/editor POCs. |

The current working client framework is Uno Platform with C# and XAML. .NET 10 LTS is the baseline candidate. Current Uno documentation lists Windows, Linux, Android and iOS targets and RichEditBox support across those platforms. Linux documentation lists X11 and framebuffer; Wayland compatibility must be tested. References in the technical specification.

## 5. Local encrypted storage and key management

The application should maintain an independent encrypted local vault on every device. SQLite is the likely storage engine, but the exact encryption implementation and .NET native binding are not frozen. SQLCipher Community Edition, official commercial SQLCipher packages and other encrypted SQLite options require a packaging, support and licensing proof. A canonical app-owned document schema is preferred over using RTF, HTML or Markdown as the database source of truth.

The intended logical key model uses a randomly generated vault root key, purpose-specific derived keys and multiple key envelopes (passphrase, device-protected, hardware/authenticator and offline recovery). Passkey authentication, device identity, vault-key unlocking and data recovery are separate concepts.

## 6. Peer-to-peer synchronisation and rendezvous

The user preferred avoiding paid hosting and vendor-dependent cloud note storage. Pure P2P was discussed, including local mDNS discovery, direct network connections, NAT traversal and the limitations of iOS background execution. Syncthing was considered but not selected as the core solution because it is file-oriented, does not provide an official iOS client and should not synchronise a live SQLite database.

The design then evolved to a small rendezvous/signalling service. Devices check in, advertise short-lived presence and exchange connection-negotiation messages. The service must not store note content or possess vault keys. Devices establish direct encrypted connections where possible and exchange encrypted revision events and attachments. Optional TURN relaying may be necessary for some networks; it has cost and metadata implications.

The user preferred a portable container so that the same service could run on a cloud provider or local hardware during a major provider outage. The recommended direction is a provider-neutral ASP.NET Core WebSocket service packaged as an OCI container. Azure SignalR, AWS API Gateway WebSocket, Google Firebase/Cloud Run and Cloudflare were considered as managed equivalents, but should remain optional adapters/hosting choices rather than the core protocol.

## 7. Emergency browser access and recovery

A portable emergency access client was proposed. The current candidate is a standalone Blazor WebAssembly PWA, read-only initially, that retrieves notes from an explicitly approved trusted peer over an authenticated encrypted connection. It is not a notes server and cannot recover data if no device or backup contains it. Browser storage should not persist plaintext notes or long-lived keys. A compromised browser, extension, host OS or maliciously replaced web bundle can still expose decrypted content.

An independent encrypted recovery package was added to cover the situation where no peer is available. It should contain a validated snapshot, attachments, metadata, schema information and a separately protected recovery-key envelope.

## 8. Authentication preferences

The user asked about passkeys and physical security keys. The working recommendation is passkeys/WebAuthn for phishing-resistant authentication, FIDO2/YubiKey support as an optional high-assurance authenticator, OS biometrics for local convenience unlock and an independent offline recovery secret. Authentication must not be conflated with vault decryption. WebAuthn PRF/hmac-secret may be evaluated for hardware-backed key derivation, but is not a baseline dependency until exact browser/authenticator/platform combinations pass.

## 9. Security, privacy, container hardening and travel

The rendezvous service and hosting provider are treated as untrusted intermediaries. The system should minimise presence/IP/timing metadata and sign/authenticate signalling. Container hardening includes non-root/rootless operation, read-only filesystem where practical, dropped capabilities, seccomp, no host container socket, pinned images/dependencies, SBOM, image signatures, vulnerability scans and offline deployment bundles.

The user asked about travel through higher-risk jurisdictions including the US, Russia and China. Travel Mode is defined as data minimisation, not anti-inspection or evasion. It should use a separate travel vault and key hierarchy, selected content only, disabled automatic sync/discovery, reduced local caches and a travel preparation/post-travel checklist. The product must not claim to defeat lawful inspection or coercion. Current FCDO/NPSA advice should be checked before actual travel.

## 10. Current working direction (revised)

| Area | Current working decision |
| --- | --- |
| Product | Single-owner, local-first private knowledge manager; possible future public/commercial distribution. |
| Platforms | Windows, Linux and one phone platform first; Android and iOS both remain targets. |
| Primary language | C#. |
| Client framework | Uno Platform / XAML; .NET 10 LTS baseline subject to support review. |
| Rich text | RichEditBox or web editor, decided by POC-03; app-owned versioned model. |
| Local storage | Encrypted SQLite; paid or self-built encryption route to be chosen. |
| Sync | Encrypted store-and-forward mailbox (proposed, D-01); direct P2P later. |
| Rendezvous | Same container, extended with pairing and ciphertext mailbox. |
| Recovery web | Deferred; offline recovery tool instead. |
| Backup | Independent encrypted recovery package and tested restore. |
| Authentication | Device keys, OS biometrics, recovery secret; passkeys and FIDO2 deferred. |
| Travel | Separate travel vault and data-minimisation profile; no anti-inspection claims. |
| Distribution | Signed native releases and signed container image; SBOM, licence review and vulnerability process. |

## 11. Superseded proposals and cautions

- The earlier Flutter/Dart specification and backlog are superseded by the C#/.NET/Uno direction.
- Tauri + TypeScript + Rust remains a credible alternative but is not the selected architecture.
- Managed cloud-specific services are not the core protocol. Provider adapters may be developed later.
- A rendezvous server does not guarantee P2P connectivity. STUN/ICE helps; TURN may be required for some networks.
- A container is portable but shares the host kernel; container hardening and host security still matter.
- Passkeys authenticate; they do not automatically decrypt vault data. WebAuthn PRF is optional pending POC.
- Browser emergency access is lower assurance than a trusted native client and should not be used on untrusted public computers.
- Travel Mode reduces local exposure but cannot guarantee protection against seizure, inspection, coercion or endpoint compromise.

## 12. Immediate next steps

1. POC: Uno build and RichEditBox feature coverage on Windows, Linux, Android and iOS; validate Linux

X11/Wayland conditions.

2. POC: select encrypted SQLite library and supported .NET binding; validate encryption, FTS, WAL, backups and

licences.

3. POC: key hierarchy, passkeys, hardware keys, OS credential stores and offline recovery. 4. POC: native-to-native and browser-to-native peer connections across LAN, IPv6, NAT, CGNAT and mobile

networks.

5. POC: run the same provider-neutral rendezvous container locally and on two different cloud/container

platforms.

6. POC: prove read-only browser recovery and verify no plaintext persistence. 7. Complete formal threat model, container assessment, travel mode tests and offline disaster-recovery exercise. 8. Only after the POCs pass, freeze dependencies and implement the full backlog.

## 12. Design review, 23 December 2026

A review of the version 2.0 baseline found: direct sync fails when devices are not online together; no OneNote migration; editor table and accessibility limits; the free encrypted SQLite bundle is deprecated; no named transport library; gaps in revocation, leakage, updates and versioning; and inconsistent gates, dependencies and data fields. The owner asked for these to be addressed. The resolutions below are proposals until approved.

## 13. Post-review decisions

| ID | Decision | Status |
| --- | --- | --- |
| D-01 | Encrypted mailbox so devices need not be online together. Changes the earlier rule that the service stores no payloads and postpones peer-to-peer. | Needs owner approval |
| D-02 | Editor pass/fail test with a web editor fallback. | Decide at POC-03 |
| D-03 | Fund or self-build encrypted SQLite. | Open |
| D-04 | One sync route (HTTPS) first; WebRTC or overlay later. | Follows D-01 |
| D-05 | Defer passkeys, FIDO2, browser client, direct P2P. | Proposed |
| D-06 | Offline recovery tool replaces browser client. | Proposed |
| D-07 | OneNote import, share capture, scheduled backup and proven restore in first release. | Proposed |
| D-08 | Separate device database keys and sync key epochs. | Needs security review |
| D-09 | One set of gate IDs; pairing and recovery moved ahead of dependent work. | Applied |
| D-10 | Add differentiators: freshness, proven restore, rehearsal, sensitivity levels, travel preview, secret hygiene, next of kin, exit report. | Proposed |
| D-11 | Add regulatory assessment before distribution. | Proposed |

## 14. Immediate next steps

- Trial Anytype and Joplin for one week with non-sensitive notes.
- Test the editor with tables, paste, Tab, phone keyboard and accessibility.
- Choose and price the encrypted database package.
- Prove a phone receives a change from a laptop that is now asleep.
- Pair, revoke and restore onto a clean device.
- Answer the open questions in section 18 of the technical specification.

## 15. Readiness for AI-led development

The owner accepted the encrypted mailbox and asked for the documents to be refined for AI-led development. Markdown files in this repository replace the PDF versions. decisions.md records the choices made since.

## References and technical reading

Links were checked on 23 December 2026 where practical. Platform capabilities, service pricing, supported OS versions and licences can change. Re-check them before selecting production dependencies.

[R1] Uno Platform supported platforms and requirements: https://platform.uno/docs/articles/getting-started/requirements.html - Windows, Linux, Android and iOS targets; Linux environment notes.

[R2] Uno Platform RichEditBox: https://platform.uno/docs/articles/controls/RichEditBox.html - Rich-text feature matrix and RTF stream support.

[R3] .NET support policy: https://dotnet.microsoft.com/en-us/platform/support/policy - .NET 10 LTS and current support dates; re-check at implementation.

[R4] Standalone Blazor WebAssembly hosting models: https://learn.microsoft.com/en-us/aspnet/core/blazor/hosting-models - Client-side execution and static hosting model.

[R5] SQLCipher licensing: https://www.zetetic.net/sqlcipher/license/ - Community and commercial licence distinctions.

[R6] SQLCipher for .NET: https://www.zetetic.net/sqlcipher/sqlcipher-for-dotnet/ - Official .NET commercial package position; compare with supported community build options.

[R7] WebAuthn passkeys in ASP.NET Core: https://learn.microsoft.com/en-us/aspnet/core/security/authentication/passkeys - Passkey authentication concepts and implementation constraints.

[R8] WebRTC specification: https://www.w3.org/TR/webrtc/ - Peer connection and data channel APIs.

[R9] WebRTC data channel protocol: https://www.rfc-editor.org/rfc/rfc8831 - Data channel transport protocol.

[R10] NIST SP 800-190: Application Container Security Guide: https://csrc.nist.gov/pubs/sp/800/190/final - Container threat and operational controls.

[R11] Docker rootless mode: https://docs.docker.com/engine/security/rootless/ - Reducing host privilege exposure.

[R12] NPSA travel security guidance: https://www.npsa.gov.uk/system/files/secure-innovation-travel-security-guidance.pdf - Travel device preparation and data minimisation.

[R13] UK FCDO foreign travel advice: https://www.gov.uk/foreign-travel-advice - Current jurisdiction-specific travel guidance.

[R14] SQLitePCLRaw 3.0 release notes (free encrypted builds discontinued): https://github.com/ericsink/SQLitePCL.raw/blob/main/v3.md

[R15] Uno RichEditBox table layout limitation: https://github.com/unoplatform/uno/issues/26496

[R16] libdatachannel: https://libdatachannel.org/

[R17] European Commission, Cyber Resilience Act reporting duties: https://commission.europa.eu/news-and-media/news/safer-and-more-secure-digital-products-2026-09-11_en

