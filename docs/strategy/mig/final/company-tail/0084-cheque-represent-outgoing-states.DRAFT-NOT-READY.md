# Company 0084: cheque forward fix B, re-presentation and outgoing Returned/Stopped (Q-CASH-005, Q-CASH-006)

Status: **DRAFT-NOT-READY** (design stub; NO SQL candidate exists). Provisional number company 0084 (D-668; was 0083 per D-659) (`docs/strategy/mig/FINAL-NUMBERING-2026-12-15.md`). Nothing here is authorized, applied or a decision; no accounting rule is invented. Prepared 2026-12-15 on `claude/mig-system-final`. PostgreSQL: NOT RUN.

## Why no SQL candidate
Both answers are 'PROPOSED, ACCEPTED-CONDITIONAL': Q-CASH-005 = explicit transition Returned to Portfolio with reason and audit, reversing return entries per policy, CONFIGURABLE per company, DEFAULT OFF until legal/practice validation (RP-04); Q-CASH-006 = add outgoing Returned (bank refused, liability restored) and a distinct Stopped (reversal before presentation). The migration must change three things in 0071: the IMMUTABLE rule function `f_de1c4b3e` (outgoing allows only 0 to 3 and 0 to 5; no transition into 0), the transition-log CHECK `k_57a96766` (`from_state BETWEEN 0 AND 4`, `to_state BETWEEN 1 AND 5`) and the UNIQUE (cheque, from state) of the log (a re-presentation leaves Portfolio twice), and the forward-only commit-time consistency trigger. Not specified anywhere: the numeric value of the new Stopped state (the register CHECK is `state BETWEEN 0 AND 5`; 6 was reserved for Endorsed which is refused pending R-01), the replacement of the log uniqueness (per-cycle counter?), where the per-company 're-presentation allowed' flag is stored (a policy-version column on `cheque_policy_version` or a new table), what 'reversing the return entries per policy' means (posting is closed, D-214, D-618), and whether Stopped may map onto existing outgoing Cancelled (R2 C4 says possible without a migration if owner and specialist accept). Function replacement (CREATE OR REPLACE) needs `MigrationGuard.ApprovedFunctionReplacements` (protected).

## What exists (inputs, read)
- 0071 facts (R2 C4 lines 48, 74, 80, 18-21, 181-196), C# `ChequeStateMachine` (SQL twin compared over every triple by a test), PHASE-3.19 Q-CHQ-2/3, conditions of Q-CASH-005/006 in the register.

## What is missing before candidate SQL can be written (owner or reviewed-design inputs)
1. Owner + specialist decisions: re-presentation semantics, state values and names, Stopped vs Cancelled, per-company flag storage, treatment of the accounting effect (no automatic debt extinguishment; posting closed).
2. Design of the log uniqueness and the consistency trigger for non-forward-only transitions, then independent database review.
3. Rule-function replacement approval path.

## Protected changes this item will need (not applied, not drafted beyond this list)
- `ApprovedFunctionReplacements` (and possibly constraint-drop allow path) in `MigrationGuard`; generator `--check`; `ChequeStateMachine` + parity test update (companion).

## Unlocks
T-CASH-005/T-CASH-008 return/re-presentation and outgoing Returned/Stopped routes. Numbering: 0085..0087 wait on it.
