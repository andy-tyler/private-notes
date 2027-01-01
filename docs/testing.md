# Testing and definition of done

## Commands
`dotnet restore --locked-mode` · `dotnet build -warnaserror` · `dotnet test` · `dotnet format --verify-no-changes` · `python3 tools/check_docs.py`
POC-01 creates the solution and records any additional per-platform commands here.

### POC-01 platform shell

Run from `spikes/POC-01` with .NET SDK `10.0.405` (`global.json` files pin the SDK; `spikes/POC-01/global.json` also pins `Uno.Sdk` `7.0.22`). Android commands need an Android SDK and JDK; the first-time dependency install used:

```bash
dotnet workload restore
dotnet restore PrivateNotes.Poc01.sln --locked-mode
dotnet build src/Client/PrivateNotes.Poc01/PrivateNotes.Poc01.csproj \
  -t:InstallAndroidDependencies -f net10.0-android \
  -p:AndroidSdkDirectory="$ANDROID_HOME" \
  -p:JavaSdkDirectory="$JAVA_HOME" \
  -p:AcceptAndroidSDKLicenses=True
```

Then, with `ANDROID_HOME`, `ANDROID_SDK_ROOT` and `JAVA_HOME` set:

```bash
dotnet build PrivateNotes.Poc01.sln -warnaserror
dotnet test PrivateNotes.Poc01.sln --no-build
dotnet format PrivateNotes.Poc01.sln --verify-no-changes --no-restore
```

Linux desktop compile check (does not launch):

```bash
dotnet build src/Client/PrivateNotes.Poc01/PrivateNotes.Poc01.csproj \
  -f net10.0-desktop -r linux-x64 \
  -p:TargetFrameworks=net10.0-desktop \
  -p:UseMonoRuntime=false \
  -warnaserror
```

Windows desktop launch was verified by running `src/Client/PrivateNotes.Poc01/bin/Debug/net10.0-desktop/PrivateNotes.Poc01.exe` and confirming the process stayed up. Android produced `src/Client/PrivateNotes.Poc01/bin/Debug/net10.0-android/com.companyname.privatenotes_poc01-Signed.apk`; device launch is an owner check.

### POC-05 encrypted SQLite stack

Run from `spikes/POC-05`. Native libraries are built inside the `poc05-native` Docker image (Ubuntu 24.04 + mingw-w64 + Android NDK r27d); the spike directory is mounted at `/work`:

```bash
powershell native/build.ps1 -Target all   # or: docker run --rm -v "$PWD:/work" poc05-native /work/native/build.sh <target>
```

Targets: `linux-x64` → `native/out/linux-x64/sqlcipher.so`, `win-x64` → `native/out/win-x64/sqlcipher.dll`, `android-arm64` → `native/out/android-arm64/libsqlcipher.so`. Source archives are pinned by SHA-256 in `native/versions.env`.

Tests need `POC05_SQLCIPHER_PATH` pointing at the built library for the current OS (otherwise the test walks up from the output directory looking for `native/out/<rid>/`).

Windows:

```powershell
$env:POC05_SQLCIPHER_PATH = "$PWD\native\out\win-x64\sqlcipher.dll"
dotnet test PrivateNotes.Poc05.slnx -c Release
```

Linux (Docker):

```bash
docker run --rm -v "$PWD:/repo" -w /repo/spikes/POC-05 \
  -e POC05_SQLCIPHER_PATH=/repo/spikes/POC-05/native/out/linux-x64/sqlcipher.so \
  mcr.microsoft.com/dotnet/sdk:10.0 dotnet test tests/PrivateNotes.Poc05.Tests -c Release
```

Note: encrypted-database connection strings must use `Pooling=false` — Microsoft.Data.Sqlite pools by default and a pooled handle keeps the previous SQLCipher key (see `spikes/POC-05/RESULT.md`).

### POC-06 key hierarchy and OS keystores

Run from `spikes/POC-06` with .NET SDK `10.0.405`:

```bash
dotnet test PrivateNotes.Poc06.slnx
```

This runs all KAT, envelope, recovery and keystore tests. On non-Linux hosts the Secret Service test returns early; on Linux without a session bus it also returns early (passphrase fallback is the documented path).

To exercise the **real** Secret Service path (gnome-keyring), run in Docker:

```bash
docker run --rm -v "$PWD:/repo" mcr.microsoft.com/dotnet/sdk:10.0 bash -c \
  "apt-get update -qq && apt-get install -y -qq dbus dbus-x11 gnome-keyring dbus-user-session && \
   cd /repo/spikes/POC-06 && dbus-run-session -- bash -c \
   'echo -n \"\" | gnome-keyring-daemon --unlock --components=secrets >/dev/null 2>&1; \
    sleep 1; dotnet test tests/PrivateNotes.Poc06.Tests'"
```

KAT vectors are regenerated with `python tools/gen_vectors.py` (requires `pynacl` and `cbor2`).

### POC-09 pairing and mailbox service

Run from `spikes/POC-09` with .NET SDK `10.0.405`:

```bash
dotnet restore PrivateNotes.Poc09.slnx --locked-mode
dotnet build PrivateNotes.Poc09.slnx -warnaserror
dotnet test PrivateNotes.Poc09.slnx
dotnet format PrivateNotes.Poc09.slnx --verify-no-changes --no-restore
```

Tests host the real ASP.NET Core service in-memory (`WebApplicationFactory`) against a temp `Pn:DataDir`; no network or device needed. `python3 tools/check_docs.py` covers the repo-level contract checks.

### POC-04 document schema

Run from `spikes/POC-04` with .NET SDK `10.0.405` (`global.json` also pins `Uno.Sdk` `7.0.22`):

```bash
dotnet restore PrivateNotes.Poc04.slnx --locked-mode
dotnet build PrivateNotes.Poc04.slnx -warnaserror
dotnet test PrivateNotes.Poc04.slnx
dotnet format PrivateNotes.Poc04.slnx --verify-no-changes --no-restore
```

Editor round-trip (real `RichEditBox`, Windows desktop; writes engine RTF and `roundtrip-report.json`):

```bash
dotnet build src/PrivateNotes.Poc04.Harness -f net10.0-desktop
./src/PrivateNotes.Poc04.Harness/bin/Debug/net10.0-desktop/PrivateNotes.Poc04.Harness.exe \
  roundtrip fixtures/documents fixtures/editor-rtf-roundtrip
```

Pass arguments space-separated and unquoted — a single quoted argument arrives with embedded quote characters and the mode switch will not match. `python3 tools/check_docs.py` covers the repo-level contract checks.

### POC-10 service container

Requires Docker, `cosign` on `PATH` (or `$COSIGN`), and `python` with `cbor2` + `pynacl`. Run from the repo root:

```bash
bash spikes/POC-10/verify.sh
```

The script generates a self-signed certificate, builds the POC-09 service image with an SBOM attestation, pushes it to a throwaway local `registry:2`, pulls the exact manifest **by digest** (a hard check fails the run if the pulled repo digest does not match), signs and verifies it with a generated cosign key pair, then runs that image with `--read-only`, a single `/data` bind mount, a `/tmp` tmpfs and the TLS certificate mounted at `/run/secrets`. The image has no plaintext listener (`ASPNETCORE_URLS=https://+:8443` and it fails closed without a certificate), so `smoke.py` drives the real signed API over HTTPS (vault create, pairing, item upload, inbox, ack, blob chunk), re-verifies persistence across `docker restart`, and the script confirms a plaintext HTTP request to the port is refused. For loopback spike endpoints only, `smoke.py` exempts verification of the generated self-signed certificate; other endpoints retain normal certificate verification. It prints `PASS`/`ok:` lines per criterion; evidence summary is in `spikes/POC-10/RESULT.md`.

## Levels
| Level | Covers |
| --- | --- |
| Unit | Domain, documents, merge rules |
| Property | Merge converges for any delivery order, duplication and restart |
| Known-answer | Every construction in design/crypto.md |
| Integration | Real encrypted database; real service over HTTP; contract matches api/openapi.yaml |
| Platform | Manual or device scripts for keystore, editor, IME, screen capture |
| Leakage | Scan database files, temp folders, logs and service storage for planted canary strings |

## Definition of done for a backlog item
1. Acceptance criteria are each shown by a named test or a recorded manual result.
2. All commands above pass.
3. No new dependency without an entry in `docs/dependencies.md` (version, licence, why, at least 14 days old).
4. No secrets, note content or titles in logs.
5. Documents and schemas updated in the same change.
6. The item’s status in backlog.md is updated with a link to the evidence.

## Proposed performance targets (mid-range phone, 10,000 synthetic notes)
Open to list under 3 s; search under 300 ms; edit committed within 1 s of a typing pause.
