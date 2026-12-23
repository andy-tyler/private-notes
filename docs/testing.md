# Testing and definition of done

## Commands
`dotnet restore --locked-mode` · `dotnet build -warnaserror` · `dotnet test` · `dotnet format --verify-no-changes` · `python3 tools/check_docs.py`
POC-01 creates the solution and records any additional per-platform commands here.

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
