# Design input: system 0050, least-privilege operational presets

Status: DESIGN INPUT (2026-12-15, Cloud, D-664). Documentation only: NOT a decision, NOT an authorization, no SQL, no hash issued, nothing applied or activated. Numbering per D-659/D-660 (`docs/strategy/mig/FINAL-NUMBERING-2026-12-15.md`). Sources are cited by id; where they are silent this document says so. PostgreSQL: NOT RUN. Answered questions are not reopened; "Undecided" lists only what the approved sources leave open, each once, with a proposed configurable default (a proposal, never an approval).

## 1. Approved (sources)
- Q-ADM-001 (ACCEPTED-CONDITIONAL, Owner approves matrix; Cloud drafts and writes SQL): option A; Cloud drafts the matrix (code by preset); least privilege; SoD check before grants; NO auto-grant to existing users; a preset never activates a feature (D-254); no Company Administrator widening; one preset migration authorized by exact hash. Supplement proposal (not approval): accountant prepares journals and reconciliation; cashier prepares cash documents; sales/purchase clerks own documents; storekeeper inventory; separately scoped approvers approve; read-only auditor reads approved scope; privileged report designer and migration analyst use dedicated MFA roles.
- D-254 (preset-role pattern: transactional migration, paired DISABLE/ENABLE only where required, allow-listed by migration identity and checksum). D-528 ODP-03 = C. D-637: allocations codes classification (view ordinary; allocate and unallocate.request ordinary; unallocate.approve privileged; placement only in the dedicated operational presets).
- Q-ADM-002: cost/price visibility codes are privileged and in no preset; grants only through Q-ADM-001.
- Q-MIG-002 option A: migration analyst is a dedicated privileged preset (system 0049, separate).
- Q-ADM-003 (default approval policies) is company DATA, seeded by a COMPANY migration, not by this system migration; D-212 voucher approval never bypassed; D-141 owner-open. No company number is allocated for it in D-659/D-660: flagged for the lead.
- Proposal only (no review): `docs/strategy/c0/PRESET-MATRIX.md` Part B (nine presets) and Part A (catalogue-only codes).

## 2. Semantics the approvals imply
- Each preset = one role row + its permission rows (like 0046/0049), role ids in series `5c1b0f6e-0000-4a00-8000-0000000000NN` (0e taken; new from 0f per the matrix), created with no user assignment; Company Administrator seed unchanged and the "Administrator equals seed" test stays true (new codes added to exclusion lists).
- A preset may reference only permission codes that exist in `PermissionCatalog.cs` at the head; a privileged role is flagged as privileged by the existing rule (`IsPrivilegedRole`).
- Operational preset list required by Q-ADM-001: Accountant, Cashier, Sales clerk, Purchasing clerk, Storekeeper, Read-only auditor, Report designer (privileged), plus the proposal-matrix technical presets; approvers are separately scoped presets so a preparer preset never holds the matching approve code (SoD).
- Tests: preset-parity (definitions == seed), Company-Administrator-equals-seed, SoD pair tests per matrix (no preset holds both sides of a pair), no assignment rows created, trigger pause/resume paired and allow-listed.
- Per-company default approval policies (Q-ADM-003) are out of this migration.

## 3. Genuinely undecided (listed once)
| # | Item | Proposed configurable default | Decides |
|---|---|---|---|
| U1 | The approved matrix itself (preset key, name, exact codes, privileged flag) for the Q-ADM-001 business presets; none is drafted | Cloud drafts as one owner sitting from Part A/B proposal, business presets from supplement proposal | Owner approves; Cloud drafts |
| U2 | Part A open points: scope/class of `company.stocktracking.export` (A3), class of `company.reconciliation.export` (A2), name of the back-date code (A10), which A-codes exist at the head | A3 Company scope privileged; A2 privileged (resource classification); A10 `company.journal.backdate`-style name left to lead; verify existence at drafting | Lead (D-048) |
| U3 | SoD pairs (e.g. reconciliation preparer vs reviewer) | split into two presets as in the proposal | Independent SoD review, then Owner |
| U4 | Home and number of Q-ADM-003 default approval policy seed | a company migration allocated after the last number (not inside D-659), after the matrix is approved | Lead allocates; Owner authorizes hash |

## 4. Dependencies and ordering
- Number 0050 per D-659: after 0049 (analyst preset), before 0051..0055 (gap rule). Protected: `ApprovedTriggerSwitches` entry per preset migration, `backend.yml` `--check` line, generator in `tools/schema/`. Unlocks T-ADM-001 and LW-M12/M13/M14 endpoint wiring blocked on "codes in no preset". Independent of 0051 content, but the migration duty codes (D-642) are NOT granted here.
