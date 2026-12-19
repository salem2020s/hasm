# Design input: company 0083, cheque forward fix B, re-presentation and outgoing Returned/Stopped

Status: DESIGN INPUT (2026-12-15, Cloud, D-664). Documentation only: NOT a decision, NOT an authorization, no SQL, no hash issued, nothing applied or activated. Numbering per D-659/D-660 (`docs/strategy/mig/FINAL-NUMBERING-2026-12-15.md`). Sources are cited by id; where they are silent this document says so. PostgreSQL: NOT RUN. Answered questions are not reopened; "Undecided" lists only what the approved sources leave open, each once, with a proposed configurable default (a proposal, never an approval).

## 1. Approved (sources)
- Q-CASH-005 (Q-CHQ-2): ACCEPTED-CONDITIONAL, PO + Lead. Answer A: explicit transition Returned to Portfolio with reason and audit, configurable per company, DEFAULT OFF until legal/practice validation (RP-04, PO approval); no duplicate recognition; forward-fix migration with exact-hash AUTH (the log CHECK allows no transition into Portfolio and the log is UNIQUE per (cheque, from state)).
- Q-CASH-006 (Q-CHQ-3): ACCEPTED-CONDITIONAL, PO + Specialist. Add outgoing Returned (bank refused, liability restored) and a distinct Stopped (reversal before presentation), each audited with a reason; each needs a forward-fix migration changing the rule function, the transition-log CHECK and the forward-only consistency trigger (AUTH). A stop before presentation MAY map onto existing outgoing Cancelled (0 to 5) without migration if owner and specialist accept those semantics. Accounting effect is derived from the prior recognized state; NO automatic extinguishment of debt; stop-payment legality is a professional (PROF) matter.
- Q-CASH-008: endorsement stays refused (OPEN, RP-04); state 6 is therefore not used for Endorsed.
- Posting is closed (D-214, D-618): the migration makes no accounting entries; "reversing return entries per policy" is not implemented by SQL.

## 2. Semantics the approvals imply
- Rule function `f_de1c4b3e` (IMMUTABLE) gains: incoming Returned->Portfolio (state 0) only when the company flag is on (a flag cannot live in an IMMUTABLE function: the flag is checked by the service and by a trigger reading policy, or the function only widens the structural graph; this split is undecided, U3); outgoing Returned and Stopped (or Cancelled) transitions.
- Log CHECK `k_57a96766` (from_state 0..4, to_state 1..5) must admit to_state 0 (re-presentation) and any new state; the UNIQUE (cheque, from_state) must be replaced by a per-cycle form because a re-presented cheque leaves Portfolio more than once.
- Commit-time consistency trigger (forward-only) must accept the one backward edge Returned->Portfolio and nothing else backward; every such transition requires a reason and writes an audit event (existing audit infrastructure; new event codes are a catalog matter).
- Default: flag OFF, so after the migration behaviour equals today until a company enables it through the policy maker-checker (Q-CASH-007: policy versions maker-checker; codes `company.chequepolicy.configure|approve`, privileged).
- Existing rows and logs are unchanged; nothing is deleted.
- Tests required: SQL twin parity with C# `ChequeStateMachine` over every (direction, from, to) triple; re-presentation refused when the flag is off; allowed once per cycle when on; no duplicate recognition; outgoing Returned/Stopped audited with reason; all other backward transitions still refused by the trigger; legacy log rows valid under the new CHECK; replacement of function approved through MigrationGuard.

## 3. Genuinely undecided (listed once)
| # | Item | Proposed configurable default | Decides |
|---|---|---|---|
| U1 | Numeric value and name of Stopped; Stopped vs existing Cancelled | map Stopped onto Cancelled (no new state) unless owner and specialist reject; else next free value above 5 other than 6 | PO + Specialist (Q-CASH-006) |
| U2 | Replacement of log uniqueness | add a cycle counter column to the log, unique (cheque, cycle, from_state), cycle incremented on each re-presentation | Lead, independent database review |
| U3 | Where the per-company flag lives (column on the policy-version table or new table) and whether the DB trigger enforces it | column on the policy version table, default false, enforced in the service plus the trigger | Lead |
| U4 | What "reversing the return entries per policy" means | nothing automatic; no ledger effect from this migration; accounting treatment left to a later posting-enabled slice and professional review | PO + Specialist, outside this migration |
| U5 | Stop-payment legal conditions | none encoded; reason code mandatory | Specialist (PROF) |

## 4. Dependencies and ordering
- After 0077 and 0082 in the gap order; before 0084..0087 (D-660 numbering). Needs protected `MigrationGuard.ApprovedFunctionReplacements` entry for `f_de1c4b3e` (owner-reserved, one consolidated protected request) and, if the log CHECK/UNIQUE are replaced rather than extended, the DROP CONSTRAINT/INDEX allow path already requested for system 0053/0054 (D-661, `final/system/PROTECTED-CHANGE-REQUEST-DROP-CONSTRAINT.md`). If U4 of 0077 keeps the old key, this is the only cheque item needing guard work.
- Depends on Q-CASH-007 codes/policy storage existing at the head. Unlocks T-CASH-005/T-CASH-008 return and outgoing routes.
