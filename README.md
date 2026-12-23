# Private Notes development pack

An encrypted, local-first notes app for one owner: written on Windows or Linux, read on Android (iOS later), synced through a self-hostable service that only holds ciphertext.

## Readiness
| Scope | State |
| --- | --- |
| M0 feasibility | **Ready to start.** Task cards with pass criteria are in docs/tasks/M0.md. |
| M1 to M4 (first release) | Specified, **not yet released for coding.** Depends on gate G0; write and review task cards first. |
| Real personal notes | Not before G1 and a human security review. |
| Public distribution | Not before G5. |

Nothing here has been built or tested on a device. The documentation checks (`python3 tools/check_docs.py`) only test internal consistency.

## Contents
`AGENTS.md` agent rules · `docs/decisions.md` · `docs/specification.md` · `docs/security.md` · `docs/design/` crypto, sync, documents and import · `docs/backlog.md` · `docs/tasks/M0.md` · `docs/testing.md` · `docs/dependencies.md` · `api/openapi.yaml` · `db/` · `schemas/` · `tools/` · `docs/history.md`

## Start
1. Put this folder in a new Git repository; protect the main branch and require review.
2. Do POC-00 yourself.
3. Give your agent this first instruction:

> Read AGENTS.md and follow it. Carry out POC-01 from docs/tasks/M0.md. First show me your plan and how you will prove each criterion, and wait for my approval.
