# Instructions for AI development agents

Private Notes is an encrypted, local-first notes app: C#, .NET 10, Uno Platform; first release Windows, Linux, Android; self-hostable sync service.

## Read first, in this order
`docs/decisions.md` → `docs/specification.md` → `docs/security.md` → the relevant `docs/design/*` → your task in `docs/backlog.md` and `docs/tasks/`.
If documents disagree: decisions, then design files, schemas and API, then security, specification, backlog. `docs/history.md` is background only. Report every conflict you find.

## Working loop
1. Take one backlog item whose dependencies are Done. One item per branch and pull request.
2. State your plan and the tests that will prove each acceptance criterion.
3. Write the tests, then the code.
4. Run every command in `docs/testing.md`. Report real output. Never claim a test or platform check you did not run.
5. Update status, evidence and any affected document.

## Stop and ask the owner when
- a decision would need to change, or a gate fails;
- a criterion cannot be tested in your environment (physical device, keystore, camera);
- you need a new dependency with a copyleft or commercial licence;
- you would change crypto, key handling, authentication, a wire format or a schema beyond the documents.

## Never
Invent cryptography, weaken or skip a failing test, add telemetry, log content or keys, fall back to plaintext, commit secrets or real notes, fetch remote content from imported files, or publish releases.

## Human review required before merge
`Security`, `Sync`, `Relay.Server`, `Persistence` encryption code, migrations, dependency changes and CI or signing configuration.

## Layout
`src/{Client,Domain,Application,Documents,Import,Persistence,Security,Sync,Relay.Server,Recovery.Tool}`, `tests/`. Domain has no dependencies; Application depends on Domain; infrastructure implements Application interfaces; the service never references Persistence.
