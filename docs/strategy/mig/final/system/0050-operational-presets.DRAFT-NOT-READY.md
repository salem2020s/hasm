# System 0050: least-privilege operational presets (T-ADM-001; Q-ADM-001, Q-ADM-003): prepared, never granted

Status: **DRAFT-NOT-READY** (design stub; NO SQL candidate exists). Final number system 0050 per D-659 (`docs/strategy/mig/FINAL-NUMBERING-2026-12-15.md`). Nothing here is authorized, applied or a decision; no accounting rule is invented. Prepared 2026-12-15 on `claude/mig-system-final`. PostgreSQL: NOT RUN.

## Why no SQL candidate
The only matrix is a PROPOSAL (`docs/strategy/c0/PRESET-MATRIX.md`, Part B): it states that no separation-of-duties analysis, no independent review and no owner statement exist for it, and that the business preset list of Q-ADM-001 (Accountant, Cashier, Sales clerk, Purchasing clerk, Storekeeper, Read-only auditor, Report designer) is NOT drafted. Q-ADM-001 is ACCEPTED-CONDITIONAL: the owner approves the matrix, then one preset migration is authorized by exact hash. Writing role rows now would invent the permission-to-role assignment, which is an accounting-security policy (D-254, D-096).

## What exists (inputs, read)
- `docs/strategy/c0/PRESET-MATRIX.md` Part A (codes) and Part B (nine proposed presets: report-exporter-documents, reconciliation-preparer/-reviewer, print-designer, print-operator, recurring-operator, report-designer, tracking-reporter, allocation-viewer); role-id series `5c1b0f6e-0000-4a00-8000-0000000000NN`, 0e is taken by 0049, proposed new ids start at 0f.
- Pattern: system 0046 (Cash Approver) and the 0049 candidate in this package (both immutability triggers paused, role row + permission rows, no assignment to any user).
- Q-ADM-003 (default approval policies for new companies) is DATA seeded per company by a migration; it belongs to the COMPANY database, not to a system preset migration: no company number is allocated for it in D-659 (flag to the lead).

## What is missing before candidate SQL can be written (owner or reviewed-design inputs)
1. Owner-approved matrix (preset key, display name, exact permission codes, privileged or not) incl. the business presets of Q-ADM-001.
2. Lead decisions still open in PRESET-MATRIX Part A: scope and class of `company.stocktracking.export` (A3), class of `company.reconciliation.export` (A2), the back-date code name (A10); which of the A1..A10 codes actually exist in `PermissionCatalog.cs` at the batch head (a preset may only reference existing codes).
3. Separation-of-duties review of the matrix (SoD pairs, e.g. reconciliation preparer vs reviewer).
4. Where Q-ADM-003 policy defaults live (company migration number and seed matrix, D-212 voucher approval never bypassed, D-141 open).

## Protected changes this item will need (not applied, not drafted beyond this list)
- `ApprovedTriggerSwitches` entry per preset migration (pattern: 0049 patch in this package); `backend.yml` `--check` line; generator under `tools/schema/`; `PresetRoles.Definitions`, preset-parity and Company-Administrator-equals-seed tests (companion, non-protected).

## Unlocks
T-ADM-001 activation; LW-M12/M13/M14 endpoint wiring that is blocked on 'codes in no preset'. Dense numbering: 0051..0055 cannot merge before this number exists (gap rule).
