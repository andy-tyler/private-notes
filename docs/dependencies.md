# Dependency register

| Component | Version | Licence | Purpose | Status |
| --- | --- | --- | --- | --- |
| .NET SDK | 10.0.405 | MIT | Runtime | Pinned in `global.json` at POC-01 |
| Uno Platform (`Uno.Sdk`) | 7.0.22 | Apache-2.0 | Client | Pinned in `spikes/POC-01/global.json` at POC-01 |
| Microsoft.NET.Test.Sdk | 17.14.1 | MIT | Test runner | Pinned in `spikes/POC-01/Directory.Packages.props` |
| xunit | 2.9.3 | Apache-2.0 | Unit tests | Pinned in `spikes/POC-01/Directory.Packages.props` |
| xunit.runner.visualstudio | 3.1.4 | Apache-2.0 | Test runner | Pinned in `spikes/POC-01/Directory.Packages.props` |
| SQLCipher Community | 4.21.0 | BSD-style, attribution | Database encryption | Built from pinned source at POC-05 (`spikes/POC-05/native/versions.env`) |
| OpenSSL | 3.5.10 | Apache-2.0 | SQLCipher crypto provider | Built from pinned source at POC-05 |
| Android NDK | r27d (27.3.13750724) | Android SDK licence | android-arm64 native build | Pinned in `spikes/POC-05/native/Dockerfile` |
| mingw-w64 | Ubuntu 24.04 package | GPL-2.0+ runtime exception | win-x64 native build in Docker | Toolchain only, not shipped |
| Microsoft.Data.Sqlite.Core | 10.0.16 | MIT | ADO.NET SQLite access | Pinned in `spikes/POC-05/tests` |
| SQLitePCLRaw.core / provider.dynamic_cdecl | 3.0.5 | Apache-2.0 | Native SQLite binding | Pinned in `spikes/POC-05/tests` |
| NSec.Cryptography | 26.4.0 | MIT (libsodium) | Cryptography primitives | Pinned in `spikes/POC-06` at POC-06 |
| Tmds.DBus | 0.95.2 | MIT | Secret Service (D-Bus) client | Pinned in `spikes/POC-06` at POC-06 |
| System.Security.Cryptography.ProtectedData | 10.0.0 | MIT | Windows DPAPI | Pinned in `spikes/POC-06` at POC-06 |
| Microsoft.Data.Sqlite | 10.0.16 | MIT | ADO.NET SQLite access for the sync service | Pinned in `spikes/POC-09` at POC-09 |
| Microsoft.AspNetCore.Mvc.Testing | 10.0.0 | MIT | In-memory service host for contract tests | Pinned in `spikes/POC-09` at POC-09 |
| YamlDotNet | 18.1.2 | MIT | Parse `api/openapi.yaml` in contract tests | Pinned in `spikes/POC-09` at POC-09; 18.1.2 is a security fix (GHSA-r5w3-c3gf-w53h) released 2026-12-20, under 14 days old at adoption — test-only dependency on a trusted local file |
| mcr.microsoft.com/dotnet/sdk + aspnet | 10.0 (digest-pinned) | MIT | Container build/runtime base images | Pinned by sha256 in `spikes/POC-10/Dockerfile` at POC-10 |
| registry:2 | 2.x (Docker Official Image) | Apache-2.0 | Local registry for push/pull/sign verification | Used by `spikes/POC-10/verify.sh` at POC-10; throwaway, not shipped |
| cosign | 3.1.7 | Apache-2.0 | Image signing/verification | External tool for `spikes/POC-10/verify.sh`; not shipped |
| buildx syft scanner | stable-1 (bundled) | Apache-2.0 | SBOM attestation generation | Invoked via `docker buildx build --sbom=true` at POC-10 |
| TipTap/ProseMirror | Only if D-02 selects it | Confirm at POC-03 | Editor | Candidate |
| Joplin | External tool, not shipped | n/a | OneNote conversion | Owner use |
