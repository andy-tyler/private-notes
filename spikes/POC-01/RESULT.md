# POC-01 result — platform shell

Status: **In progress**. Build, test, format, locked restore, Windows launch, Linux compile and Android APK evidence are complete. Linux/Android launch and CI execution still need owner/device or remote confirmation.

## Versions

- .NET SDK `10.0.405` (installed user-local at `C:\Users\andy_\.dotnet`; pinned by root `global.json` and `spikes/POC-01/global.json`)
- Uno templates `7.0.22`; `Uno.Sdk` `7.0.22`
- .NET for Android workload `10.0.405.2` / Android manifest `36.1.135`
- Android SDK command-line tools `19.0`; Microsoft OpenJDK `17.0.14`
- Test packages: `Microsoft.NET.Test.Sdk` `17.14.1`, `xunit` `2.9.3`, `xunit.runner.visualstudio` `3.1.4`

## What changed

- Added `spikes/POC-01/PrivateNotes.Poc01.sln` with the Uno shell plus placeholder projects mirroring the AGENTS layout: `src/Client`, `src/Domain`, `src/Application`, `src/Documents`, `src/Import`, `src/Persistence`, `src/Security`, `src/Sync`, `src/Relay.Server`, `src/Recovery.Tool`, and `tests/PrivateNotes.Poc01.Tests`.
- Client targets `net10.0-android;net10.0-desktop` (`desktop` covers Windows and Linux/X11 under Uno 7).
- Added central package management, NuGet lock files, root/spike `global.json` pins, `.github/workflows/poc-01-ci.yml`, and POC-01 commands in `docs/testing.md`.

## Commands and evidence

Run from `spikes/POC-01` unless noted.

- `dotnet workload restore` — installed the `android` workload.
- `dotnet restore PrivateNotes.Poc01.sln --locked-mode` — restored all 11 projects.
- First-time Android dependency install:
  `dotnet build src/Client/PrivateNotes.Poc01/PrivateNotes.Poc01.csproj -t:InstallAndroidDependencies -f net10.0-android -p:AndroidSdkDirectory="$ANDROID_HOME" -p:JavaSdkDirectory="$JAVA_HOME" -p:AcceptAndroidSDKLicenses=True`
  Installed Android SDK/JDK under `C:\Users\andy_\AppData\Local\Android\{Sdk,jdk}`.
- `dotnet build PrivateNotes.Poc01.sln -warnaserror` — **Build succeeded, 0 warnings, 0 errors** for `net10.0-desktop` and `net10.0-android`.
- `dotnet test PrivateNotes.Poc01.sln --no-build` — **Passed: 1/1**.
- `dotnet format PrivateNotes.Poc01.sln --verify-no-changes --no-restore` — exit `0`.
- Linux compile check:
  `dotnet build src/Client/PrivateNotes.Poc01/PrivateNotes.Poc01.csproj -f net10.0-desktop -r linux-x64 -p:TargetFrameworks=net10.0-desktop -p:UseMonoRuntime=false -warnaserror`
  — **Build succeeded, 0 warnings, 0 errors**.
- Windows launch: ran `src/Client/PrivateNotes.Poc01/bin/Debug/net10.0-desktop/PrivateNotes.Poc01.exe`; process stayed up and was then terminated.
- Android artifact: `src/Client/PrivateNotes.Poc01/bin/Debug/net10.0-android/com.companyname.privatenotes_poc01-Signed.apk`.
- Repo root: `python tools/check_docs.py` — `OK: 121 backlog items, SQL, schema and API checks passed`.

## Criteria

| Criterion | Result | Evidence |
| --- | --- | --- |
| Solution skeleton per AGENTS.md | Pass for spike scope | `PrivateNotes.Poc01.sln` mirrors the AGENTS project boundaries as placeholders; production implementation remains FND-01. |
| Empty Uno app on Windows, Linux, Android | Partial | Windows launched locally; Linux `linux-x64` compile succeeded; Android APK built. Linux/Android launch needs owner devices. |
| CI build | Partial | `.github/workflows/poc-01-ci.yml` added for review; not executed because there is no remote yet. |
| Pinned SDK and lock files | Pass | `global.json` pins SDK `10.0.405`; `spikes/POC-01/global.json` pins `Uno.Sdk` `7.0.22`; `packages.lock.json` exists for all projects and `--locked-mode` restore passes. |
| Commands recorded | Pass | `docs/testing.md` POC-01 section records the commands above. |

## Open risks and owner actions

- POC-00 is still owner-run; G0 cannot pass until the owner reviews M0 results.
- Confirm D-09 (Android first phone) at G0.
- Linux launch needs an X11/XWayland machine or VM; Android launch needs a device/emulator.
- CI workflow needs a remote push before it can be observed.
- Branch protection and required review need a remote host; local repo has `main` and `poc-01-platform-shell` only.
- Android SDK/JDK paths above are machine-local; CI installs to `C:/android-sdk` and `C:/jdk`.
