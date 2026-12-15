# Company 0085: runtime INSERT grant for the 3.8D execution tables (T-INV-007; Q-INV-008)

Status: **DRAFT-NOT-READY** (design stub; NO SQL candidate exists). Final number company 0085 per D-659 (`docs/strategy/mig/FINAL-NUMBERING-2026-12-15.md`). Nothing here is authorized, applied or a decision; no accounting rule is invented. Prepared 2026-12-15 on `claude/mig-system-final`. PostgreSQL: NOT RUN.

## Why no SQL candidate
FINDING: this item is NOT a SQL migration by its own design. `docs/PHASE-3.8D-EXECUTOR-PLAN.md` sections 6 and 7 and the comment in `CompanyRuntimePrivileges.cs` (about line 190-200) state that INSERT on the four execution tables (execution, its journals, epoch members, epoch lineage) 'returns with the reviewed executor slice, as a grant in this catalog (no migration is needed for it)', applied by `Hasm.Admin grant-company-runtime`. The grant ships only with the FIRST REAL CALLER (the endpoint slice) AND the owner's decision on T2 (OPEN, owner: accept that a holder of the runtime credential could write a back-dated replay provided the audit authentication code and the period-close probe (b) protect it, or require in-database prevention, SECURITY DEFINER writer needing a search_path exception). Allocating a migration number for it would put a no-op or invented SQL into the dense sequence.

## What exists (inputs, read)
- PHASE-3.8D-EXECUTOR-PLAN sections 6-7 (T2 question verbatim), `CompanyRuntimePrivileges.cs` (SELECT only on `CompensationPlanExecution`, `CompensationPlanExecutionJournal`, `EpochMember`, `EpochEntryLineage`), test `PlanExecutionRuntimeRoleDisabledTests`, the test-scoped grant in E5.

## What is missing before candidate SQL can be written (owner or reviewed-design inputs)
1. Lead decision (recommended): RELEASE company 0085 as a migration number (the grant is code), which renumbers 0086..0088 to 0085..0087 and VOIDS their hashes; or keep 0085 for a real SQL need that is not specified in any document (e.g. a database-side guard for T2 option (b)): none is specified.
2. Owner T2 decision (OPEN) and the endpoint slice.
3. If in-database prevention is chosen: a separate security design with a MigrationGuard search_path exception (protected).

## Protected changes this item will need (not applied, not drafted beyond this list)
- none for the grant itself (catalog code + `Hasm.Admin grant-company-runtime`); registry/test pins; any T2 database-side guard would be protected.

## Unlocks
T-INV-007 wiring and T-INV-008 revaluation. Numbering consequence is for the lead (see missing item 1).
