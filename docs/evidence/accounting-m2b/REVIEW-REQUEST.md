# Independent accounting review: Phase 3.27 M2b control-account classification (2026-12-13)

## Round 1: DONE, verdict request changes
Reviewed head c48893cd (separate Opus subagent, record `docs/review-records/ACCOUNTING-M2B-design-review.md` on branch `docs/review-accounting-m2b`). Findings and their resolution in revision 2 (this branch head):
| Finding | Resolution |
|---|---|
| H1 (High) per-party control-account binding missing; false D-571 consistency claim | design 2a: `party_control_account_mismatch`; payables = own ACTIVE supplier role account only (D-571), receivables fail closed pending OQ-1; claim withdrawn |
| M1 fail-open derivation, missed sources | design 2: all roles and all mapping versions count, inactive-only reported; cheque, cash, unbilled, obligation/counter accounts = `subledger_bound_not_migratable_v1` (blocks); ECL contra stays ordinary |
| M2 Q2, Q5 reopened settled decisions | design 8 S-1, S-2 with the cited decisions |
| M3 stock template has no unit cost; engine methods Fifo/MovingAverage | design 4, S-6: moved to the M6 costing review |
| M4 preset default contradicted D-254 | SQL redrafted as dedicated preset `migration-analyst`, new hash `80c90237...dee36`; request revised |
| L1 IAS 32.42 permits offsetting | rule labelled PROPOSED HASM, IAS 1.32 closer reference (register 6.1, 6.3; design 4) |
| L2 abnormal sign informational | now BLOCKING, never classifies |
| L3 "ambiguous" undefined | defined precisely (design 3) |
| L4 `PermissionAction` has no Analyze | stated as later code (design 7, request 3) |

## Round 2: REQUESTED, not performed
A separate independent accounting reviewer (Opus; not the author, not the round-1 reviewer's context only if practicable) reviews the full diff `origin/main...docs/accounting-m2b` and the resolution table above. Questions: are H1/M1-M4 genuinely fixed; are OQ-1 and OQ-2 the only genuine owner questions; are the Tier-1 citations correct (the reviewer must read the standards personally; the owner's research and round 1 are model knowledge, not readings); SQL bytes, hash `80c9023720924c67c2a84f4faf69d53ed1e298c2d03b3c8096e627432c2dee36`, parity with 0046. Record per `docs/review-records/TEMPLATE.md`. No review is claimed until it exists. This is not professional accounting sign-off.
