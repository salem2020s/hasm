# P1 DONE: Phase 3.17 R4 and R5

## Delivered vs planned
All planned tasks T1 to T5 delivered except the read endpoints (none planned to be built; contract only) and the persistent warning sink (migration request).
New production files (all in `Receivables/`): `CreditLimitEvaluator.cs`, `ReceivableCreditLimitCheck.cs`, `CreditNoteSkeleton.cs`. **No existing file was changed** except the allowed document `docs/PHASE-3.17.md` (appended section). `CreditLimitSeam.cs` untouched (contract pinned by an existing test).
Docs: `docs/api-contracts/credit-limit-and-notes-read.md`, `MIGRATION-REQUEST-1.md`, `NEEDS.md`.

## Tests (run by me)
- `dotnet build src/backend/Hasm.Infrastructure --no-restore -v q`: succeeded (exit 0). Integration project build: succeeded.
- New unit tests: `CreditLimitEvaluatorTests` 18, `ReceivableCreditLimitCheckTests` 8, `CreditNoteSkeletonTests` 31 = 57, all passed.
- Whole `tests/unit/Hasm.Infrastructure.Tests`: Passed 4859, Failed 0.
- PostgreSQL (written, NOT RUN): `ReceivableCreditLimitEnforcementTests` (3 tests: warn-only approves and records, within records nothing, explicit Refuse aborts and leaves the document submitted).
- Each rule's test fails without the code in the sense that the tests reference the new types (they cannot compile/pass without them); no separate mutation run was done: NOT VERIFIED beyond that.

## NOT VERIFIED
PostgreSQL tests; `OpenItemExposureSource` against a real database; that the pre-existing 3.17 open-item sign convention (Q-PT-4) allows exposure to be summed as I did; behaviour when wired in a host.

## Defects fixed
None found in existing code. One of my own: a mangled edit (compile error) fixed before the first build passed.

## Open questions
- Interpretation: Q-R4 default says notes are capped by the original's remaining amount; I applied the cap to CREDIT notes only (a debit note increases the receivable; capping it would invent a rule). Confirm.
- Credit currency: the role limit is in the base currency (PartyRoleService); foreign open items are Indeterminate rather than converted (items carry no rate).
- Exposure excludes credit-note netting (sign unresolved, Q-PT-4) so it is conservative.
