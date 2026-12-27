# POC-05 — Encrypted database (SQLCipher) — RESULT

Status: **Pass** (all acceptance criteria verified; see evidence below).
Date: 2026-12-23. Branch: `poc-05-encrypted-database`.

## What was built

SQLCipher Community Edition **4.21.0** (SQLite 3.54.1 baseline) built from
pinned source, statically linked against OpenSSL **3.5.10** (Apache-2.0),
for three targets. .NET access goes through `Microsoft.Data.Sqlite.Core`
10.0.16 + `SQLitePCLRaw` 3.0.5 (`provider.dynamic_cdecl`), loading our own
`sqlcipher` shared library via `NativeLibrary.Load` — the supported path
for a self-built SQLite, per decision D-03.

| Target | Toolchain | Artifact | Verified |
| --- | --- | --- | --- |
| linux-x64 | gcc (Ubuntu 24.04 container) | `native/out/linux-x64/sqlcipher.so` (ELF x86-64) | 4/4 tests in Docker |
| win-x64 | mingw-w64 cross (same container) | `native/out/win-x64/sqlcipher.dll` (PE x64) | 4/4 tests on Windows |
| android-arm64 | Android NDK r27d clang, API 21 | `native/out/android-arm64/libsqlcipher.so` (ELF AArch64) | builds; on-device run not exercised |

All native builds run inside the `poc05-native` Docker image
(`native/Dockerfile`); host wrapper `native/build.ps1` (or `build.sh` inside
the container). Source archives are pinned by URL **and SHA-256** in
`native/versions.env`; `build.sh` verifies hashes before extracting.
Licences: `native/NOTICE`.

## Acceptance criteria → evidence

| Criterion | Result | Evidence |
| --- | --- | --- |
| Builds for win-x64, linux-x64, android-arm64 | Pass | `native/build.ps1 -Target all`; artifacts above; ELF/PE machine verified (`readelf`: 0x3e / 0xb7, PE 0x8664) |
| Wrong key fails | Pass | `WrongKey_FailsClosed`: `SqliteException` "file is not a database", SQLCipher log `hmac check failed for pgno=1` |
| No canary in db/WAL/journal | Pass | `Canary_NotPresentInDatabaseWalOrJournal`: byte-scan of `.db`, `-wal`, `-shm`, `-journal` before and after `wal_checkpoint(TRUNCATE)` finds neither the canary nor the `SQLite format 3` header |
| FTS5 works | Pass | `ClientSchema_Loads_And_Fts5_Works`: `db/client.sql` executes on the encrypted DB; `note_fts MATCH 'milk'` returns the row |
| Backup opens | Pass | `Backup_VacuumInto_OpensWithSameKey`: `VACUUM INTO` copy opens with same key, wrong key fails |
| Build script reproducible | Pass | pinned versions + SHA-256 in `versions.env`; `build.sh` re-run for linux-x64 after toolchain fixes rebuilt cleanly |
| Licence notice | Pass | `native/NOTICE` (SQLCipher BSD-style/Zetetic, OpenSSL Apache-2.0, SQLite public domain, toolchain-only notices) |

Test run (identical on both host OSes):

```
dotnet test tests/PrivateNotes.Poc05.Tests -c Release
Passed!  - Failed: 0, Passed: 4, Skipped: 0, Total: 4
```

- linux-x64: inside `mcr.microsoft.com/dotnet/sdk:10.0` container with
  `POC05_SQLCIPHER_PATH=.../out/linux-x64/sqlcipher.so`
- win-x64: on Windows with `POC05_SQLCIPHER_PATH=.../out/win-x64/sqlcipher.dll`

## Critical finding for production code

**Microsoft.Data.Sqlite 10 pools connections by default** (`Pooling=true`).
`Dispose()` returns the underlying `sqlite3*` handle — including its
SQLCipher codec context and derived key — to the pool. A pooled handle
silently ignores a subsequent `PRAGMA key`: SQLCipher refuses to re-key a
codec context that is already in use, so a second "connection" reads and
writes with the *first* connection's key and no error is raised.

Every encrypted-database connection string in this project **must** set
`Pooling=false` (the tests also set `Cache=Private` as defence-in-depth
against SQLite shared-cache page sharing). This applies to the future
`Persistence` implementation and must be recorded in its design/security
docs when FND work starts.

## Build notes / deviations

- VS 2026 C++ workload was **not** installed (installer requires elevation);
  the spike does not need MSVC — win-x64 is produced by the mingw-w64
  cross toolchain inside Docker. The production Windows build will still
  need a decision on MSVC vs. shipping the mingw-built DLL (record for G0).
- SQLCipher 4.22.0 (SQLite 3.55.0) existed but was released 2026-12-15;
  4.21.0 was pinned per the ≥14-day rule. Revisit at FND-01.
- android-arm64 links `libz` (configure detected zlib); Android provides it.
  On-device execution of the .so was not tested — no device/emulator run
  was required by the acceptance criteria; flag for owner if desired.
- `tools/Probe` scratch project used during diagnosis was removed; the
  xunit suite covers all criteria.
