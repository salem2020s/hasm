# Q-L7 STATUS

- Work item: Q-L7 (Lows and hardening, fallback item)
- Implementation owner: Claude Local (CLI)
- Responsible: Q-L7 implementer agent under the Local lead
- Branch: local/q-l7-lows-hardening
- Start commit: 83b31f255f3089985ea09279b726ad762fa1a869 (origin/feature/batch-1-2-cloud)
- Start UTC: 2026-12-17 (claim commit bf740ea34)
- Status: ACTIVE
- Functional scope: M2 L-01/02/04/07/08/10, M3 L-2..5, PR-636 L-1; S-2 production SQL IGrniLedgerReadSession + factory (registration stays Cloud); S-3 OperationalAlertPoller plain class.
- Last pushed SHA: see git log of this branch.

## Duplicate check (done before touching each Low)
Historical branches fetched with explicit refspecs and compared with `git diff origin/feature/batch-1-2-cloud...origin/<b>`: claude/purchasing-s2-lows (1 docs line only, INTEGRATION-STATUS.md), claude/review-lows-followup, claude/n4-repin-and-lows, claude/local-v2-lows, claude/local-v2-lows2, claude/local-sdk-lows2, claude/cloud-pg-lows: the last six are ancestors of the integration head (0 commits ahead): already integrated, no Q-L7 file in them. `git ls-remote` shows no branch named grni/alert-poller/read-session. HYG2-RECOVERY-CANDIDATES.md (origin/claude/hygiene-02-inventory) names nothing for these files. Q-C9/Q-C13 files untouched; Q-L1/Q-L2 files (Recurring/Scheduler/*, RecurringRunEngine.cs, tests Acceptance/*) untouched.

## Per-Low verdicts
| Low | Source | File | Already fixed? | Action |
|---|---|---|---|---|
| M2 L-01 | full review 2026-12-16 | MasterRecurringTemplateSqlTests, Master2RuntimeRoleInvariantTests, Master2ReportDesigner*PgTests, Master2FxRateCompositionPgTests, Master2ArtifactRedactionInvariantTests | YES: every role fact uses `[PostgresRoleFact]` (commit 94aa45779 `git log -S`); the remaining `[PostgresFact]`s of MasterRecurringTemplateSqlTests do not call AsRuntime/RealResolver | none |
| M2 L-02 | same | SqlRecurringTemplateStore.SkipCycleHasRunRule | YES: documented on the constant (distinct code, DB race answer; 94aa45779) | none |
| M2 L-04 | same | Master2RecurringAlertProjection | NO | bound alerts per template (`MaxAlertsPerTemplate` 1000, refusal `recurring_alert_projection_too_many_alerts_for_template`, never truncated) + unit test. The store's `ListAsync` still materialises all rows of a template (interface lives in RecurringRunEngine.cs, Q-L2's file): Cloud request |
| M2 L-07 | same | Master2RuntimeRoleInvariantTests.P02 | Cloud answered with wording (NEEDS.md); adapter-level reads under the runtime role exist in Master2GrniClearingCompositionPgTests, Master2FxRateCompositionPgTests, ReportDesigner PG tests | accepted with reason, no change |
| M2 L-08 | same | Master2RecurringLifecyclePgTests.NonDraftEffects | NO (probe had journal, line, cost entry, non-draft documents only) | probe extended with stock_posting, cost_layer, stock_reservation, number_counter, number_issue (Local PG run below) |
| M2 L-10 | same | docs/evidence/lb-next/FINAL.md | YES: FINAL.md line 23 states only MasterRecurringTemplateSqlTests grew (11 to 15) | none |
| M3 L-2 | lbm-03 delivery review | Report definitions export code "" | not a defect: owner/Cloud permission decision (no invented code) | none (decision stays Cloud/owner) |
| M3 L-3 | same | ChequePrintSource doc comment | YES (b02a69cec): comment now says exceptions propagate | none |
| M3 L-4 | same | PrintPreviewService.Mark | YES (b02a69cec): `preview_roll_too_long` | none |
| M3 L-5 | same | OperationalAlertEvaluator redacted-subject merge | NO | merged alert carries fact `collapsed=<n>` (numbers only) + unit test |
| PR-636 L-1 | PR-636-review | TrackingLineCurrentSet (tracked-item predicate) | NO test pinned it | new PG fact in StockTrackingApiTests (item untracked after posting: document read and trace both return 0) |
| wiring-review L-1, L-3, L-4, AdminCli rows | | | Cloud fixed in f457ba0524cb | skipped per brief |
| S-2 | PART-A S-2 | NEW Purchasing/SqlGrniReadSession.cs, SqlGrniReadSessionFactory.cs | did not exist | implemented (REPEATABLE READ + READ ONLY, one connection; reads only existing schema objects: commercial_document(+line), receipt_valuation, clearing register, ledger tables via LedgerReportService) |
| S-3 | PART-A S-3 | NEW Alerts/OperationalAlertPoller.cs | did not exist | implemented as plain class (no hosting, no timer) |

## Expected counts (written BEFORE the PostgreSQL runs)
- `SqlGrniReadSessionPgTests` (new class): 5 facts (S01..S05).
- `Master2RecurringLifecyclePgTests`: unchanged 7... (class count recorded in the registry; no fact added).
- `StockTrackingApiTests`: registry says 6, now 7 (one new fact): the registry line is Cloud's.
- Unit: OperationalAlertPollerTests 8 (new), OperationalAlertEvaluatorTests +1, Master2RecurringAlertProjectionTests +1.
