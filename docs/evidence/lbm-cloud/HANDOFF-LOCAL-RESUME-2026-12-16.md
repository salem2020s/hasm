# Owner-side handoff for the EXISTING Claude Local session (LB-MASTER-01), 2026-12-16 (v2: supersedes the earlier merge-based text)

Why v2: the earlier text told Local to `git fetch`/`merge`. The Local console forbids fetch, merge and rebase, the Owner Bridge rejects merge commits in the delivery history, and the admission base and exact path scope are immutable (a resume event cannot change them). Nothing below changes the runtime, launcher, console, bridge or validation policy. Nothing here authorizes a migration, a protected-file change or a merge into a shared branch. Cloud cannot message or launch Local; the owner relays.

## Cloud status behind this handoff
- N-3 contract: `claude/lbm-n2n3` @ `10959d071e7255a39937c84ce13c8356d31f4241`, three Opus review rounds, round 3 APPROVED. Unproven on PostgreSQL: PG facts 4a-4c of `docs/evidence/lbm-n2n3/SPEC-atomic-replace-sql.md` must pass in Local's SQL store work.
- Continuation base CANDIDATE (not admitted): `claude/lb-master-01b-base-candidate` @ `fcb63d5a2b7ba55e44d400d0bee5683bd6dbc018`. ONE parent, `f9a8bdc51a22c5ec3caa4409674dc1209b027a8d` (Local's published delivery, all its commits preserved as history); its tree adds exactly the 13 files of the N-3 contract. No merge commit. This is the precedent used for `launch/lb-next-2` (Cloud builds the base, the owner admits it).
- N-6 (three guard tests, designer SQL isolation): Cloud-owned, branch `claude/lbm-n6-guards` (in progress, then independent review). It will be folded into the FINAL base. Local must not edit `ReportDesignerFormulaTests`, `PurchasingNoPostingScanTests`, `EngineCallerEnumerationTests` or move `SqlReportDesignStore.cs`.
- N-2 (durable snapshot persistence) needs a migration: NOT authorized, NOT implemented, not required for the SQL template store (the in-memory/`DurableRecurringSnapshotRegistry` port stays).

## Two phases
### Phase A: now, in the CURRENT admission, no base or scope change
Local fixes everything that is executable inside its current scope (`docs/local-worker/next/LB-NEXT-ADMISSION.json` on its base) and commits normally (no merge, no fetch). Paste into the existing session:
```
LB-MASTER-01 RESUME (Phase A). N-1 and N-4 are closed. Do not fetch, merge or rebase; stay inside the current admission scope; do not restart.
Correct, with tests, every independent-review finding of docs/review-records/lb-master-01-local-delivery-review-2026-12-16.md (F1-F13; brief in docs/evidence/lbm-cloud/RESPONSE-N1-N4-2026-12-16.md) that is executable inside the current scope, and report per finding: fixed / already fixed in <commit> / not executable here + why:
 - F2: M-SAL-06 needs a behavioural real-PG test through scripts/test-pg/local-pg-test.sh (strict TRX gate, skipped = 0), not a source-text grep.
 - F3: mutation evidence: kill the 4 surviving mutants with tests or document each as an equivalent mutant.
 - F4: MasterSalesDraftWorkflow must compose the readers; no caller-supplied figure is trusted.
 - F5: MasterSalesReturnApplication must carry the tracked flag; tracked-return expiry stays FAIL-CLOSED.
 - F8: the GRNI verdict must not be disclosed to supplier-scoped callers.
 - A missing approved tax source must never become a silent zero-tax transaction: unknown tax is a refusal; add a test.
 - F6, F7, F9-F13 (Lows): fix or record.
Do NOT work on: SqlRecurringTemplateStore, RecurringTemplateService, the recurring contract files, the three guard tests above, SqlReportDesignStore relocation (Cloud-owned or awaiting the Phase B base). Do not wait for N-2. Run the full unit project, report exact counts, push local/lb-next, report the new head.
```
### Phase B: after Phase A is delivered (owner-mediated continuation, existing mechanism)
1. Local reports its new head `H`. Cloud runs the independent delta review of `f9a8bdc5..H` and the PostgreSQL validation of Local's SQL through `cloud-validate.sh`.
2. Cloud completes N-6 (reviewed) and rebuilds the continuation base as a single-parent commit on top of `H` (all Local commits preserved), containing: the N-3 contract (13 files, fcb63d5a recipe), the reviewed N-6 corrections. Cloud publishes `launch/lb-master-01b` with a NEW admission and assignment under `docs/local-worker/next/` in the same format as `launch/lb-master-01` / `launch/lb-next-2` (status `PREPARED_NOT_ADMITTED` until the owner stamps it), and states the exact base SHA.
3. Remaining Local scope in that admission (nothing already delivered is repeated; the evidence of the delivery is part of the base): P-REC M-REC-01/02 (`SqlRecurringTemplateStore.cs` with the Claim/Edit unit of work per the SPEC, its unit contract tests and real-PG tests incl. facts 1-4, 4a-4c), M-REC-05 completion on the SQL unit, M-REC-07 PG, P-QA M-QA-01 (depends on N-5, now released), plus any F correction found not executable in Phase A. Contract files stay immutable.
4. Owner: runs the existing launcher procedure for the new base and admission (ChatGPT owns that tooling; the exact command text is theirs, Cloud does not alter or restate it), then pastes the Phase B continuation prompt Cloud supplies with the stamped base SHA.
Cloud will not stamp or publish `launch/lb-master-01b` before Phase A is delivered, N-6 is reviewed and the owner instruction for admission exists.
