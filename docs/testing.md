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
