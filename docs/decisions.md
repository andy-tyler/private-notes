# Decision record

These decisions bind implementation. Change one only by editing this file with the owner’s approval.
Status: **Accepted** (owner), **Default** (chosen on the owner’s behalf, reversible until the stated gate), **Gated** (decided by a test with a fixed rule).

| ID | Decision | Status |
| --- | --- | --- |
| D-01 | Sync is encrypted store-and-forward through a self-hostable service. It holds ciphertext until all recipients acknowledge or 30 days pass. | Accepted 23 Dec 2026 |
| D-02 | Editor: test RichEditBox first, then TipTap/ProseMirror in a WebView. Rule: pick the first that passes every POC-03 criterion on Windows, Linux (X11/XWayland) and Android. If neither passes, stop and ask. | Gated G0 |
| D-03 | Database: SQLCipher Community built from pinned source, with attribution. Fallback if the build fails on a platform: SQLite3 Multiple Ciphers from source. No paid or abandoned packages without approval. | Default, proven at POC-05 |
| D-04 | Transport: HTTPS only. Clients poll on open, on resume, after local commits and every 30 s in the foreground. No WebSocket, presence, WebRTC or LAN discovery in the first release. | Default G0 |
| D-05 | Passkeys, FIDO2, browser client, direct peer-to-peer are deferred (M7). | Default |
| D-06 | Emergency access is an offline recovery tool. | Default |
| D-07 | OneNote migration goes through Joplin: Joplin imports OneNote and exports Markdown with front matter; we import that. We write no OneNote binary parser. | Default G1 |
| D-08 | Keys: per-device local master key, sync key epochs, and a recovery key pair derived from the recovery secret. See design/crypto.md. Replaces the single vault root key. | Default, security review before real notes |
| D-09 | Phone platform for the first release: Android (builds from Windows or Linux). iOS follows (PLT-01) and needs macOS and an Apple developer account. | Default G0, owner to confirm |
| D-10 | Linux support means X11 or XWayland. Native Wayland is not a release requirement. | Default |
| D-11 | Cryptography: NSec (libsodium) and .NET HKDF. No custom primitives. | Default, proven at POC-06 |
| D-12 | Sync service storage: SQLite for metadata and ciphertext items, files for blob chunks. | Default |

## Still needs the owner (none blocks starting M0)

| Question | Needed by |
| --- | --- |
| Confirm Android as the first phone (D-09) | G0 |
| Repository licence and whether it is public | First commit to a shared remote |
| Where the sync service runs, and how the phone reaches it over TLS | Start of M3 |
| Run POC-00 (trial of Anytype and Joplin) and decide to build | G0 |
| Who performs the human security review | Before real notes (G1) |
