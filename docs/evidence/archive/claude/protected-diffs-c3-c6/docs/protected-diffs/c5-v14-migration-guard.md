# Protected diff C-5: MigrationGuard V-14 hardening (L-1 and L-2)

Status: PREPARED ONLY (owner directive C-5, 2026-12-13). Not applied. Base: `origin/main` @ eb84fec0. Patch `c5-v14-migration-guard.patch`, SHA-256 `32769cc06d6fc6931c90f337ab55aa404c7e30692cdef7d9cc75368d4ddbffd9`; `git apply --check` on main: OK. Source: `docs/VERIFICATION-BACKLOG.md` V-14 (D-487, security review round 1 L-1/L-2). Needs the owner's explicit instruction, an independent review (security + database integrity) and the owner-applied label.

## Exact files (3, +43/-7 lines)
- `src/backend/Hasm.Infrastructure/SystemDatabase/MigrationGuard.cs`
- `src/backend/Hasm.Infrastructure/MigrationSafety/ApprovedNotNullDrops.cs` (the two existing 0061 entries gain `MigrationSet.Company, 61`)
- `tests/unit/Hasm.Infrastructure.Tests/MigrationGuardTests.cs`

## What changes
- L-1: after the statement loop, a refusal when the count of `NotNullDropText` matches in the raw SQL (only `--` line comments removed, exactly as the existing destructive scan does) differs from the number of accepted whole top-level statements. A "DROP NOT NULL" statement text inside a block comment or a string is now refused fail-closed (new message "contains the text of a NOT NULL removal that is not a whole top-level statement").
- L-2: `GuardNotNullDrop` gets `Set` and `Version` (positional, first); `NotNullDropProblem` takes optional `set`/`version`; `EnsureAcceptableSet` (loaded scripts, set and number known) requires the entry to match them, like `ApprovedTriggerSwitches`. Design choice made explicit: the single-script `EnsureAcceptable` runs inside `MigrationScript.Parse` BEFORE a set is assigned, so it keeps name + checksum binding (unchanged strictness); the set path adds the stricter binding. The same approved text under another set or number is refused in the ordered set.

## Behaviour change to note
The existing test that accepted `/* ALTER TABLE ... DROP NOT NULL; */` inside a block comment was changed to expect refusal (that is exactly L-1). No embedded migration is affected (the whole 305-test guard/trigger-switch suite passes, including loading both embedded sets).

## Not weakened
Every previous refusal is retained; only new refusals are added (no allowlist entry is added, widened or relaxed; entries only gain binding fields). Test expectations: one test inverted per L-1 as above; 3 test methods added (2 facts, 1 theory of 3 cases); none removed or skipped.

## Evidence (local)
`dotnet test tests/unit/Hasm.Infrastructure.Tests --filter MigrationGuard|MigrationTriggerSwitch`: 305 passed, 0 failed (no PostgreSQL). Mutation tests: removing the set/version condition fails 2 new L-2 tests (291 pass of 293); disabling the L-1 check fails 3 L-1 tests (290 of 293). Adversarial cases covered: block comment before a real statement, string literal before a real statement, block comment alone, other set, unspecified set, other version, entry with wrong set/version. NOT RUN: full backend build/test, PostgreSQL integration, ci-guard.

## Rollback
Revert the PR; the allowlist reverts to name+checksum binding. No migration, schema or data is touched.
