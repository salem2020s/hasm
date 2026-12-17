# Q-L7 STATUS

- Work item: Q-L7 (Lows and hardening, fallback item)
- Implementation owner: Claude Local (CLI)
- Responsible: Q-L7 implementer agent under the Local lead
- Branch: local/q-l7-lows-hardening
- Start commit: 83b31f255f3089985ea09279b726ad762fa1a869 (origin/feature/batch-1-2-cloud)
- Start UTC: 2026-12-17 (claim commit bf740ea34)
- Status: DELIVERED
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
| M2 L-08 | same | Master2RecurringLifecyclePgTests.NonDraftEffects | NO (probe had journal, line, cost entry, non-draft documents only) | probe extended with stock_posting, cost_layer, stock_reservation, number_counter, number_issue; class re-run 6/6 pass (still asserts 0). S03's "rollback" wording: accepted as a validation refusal before any write (Cloud NEEDS wording) |
| M2 L-10 | same | docs/evidence/lb-next/FINAL.md | YES: FINAL.md line 23 states only MasterRecurringTemplateSqlTests grew (11 to 15) | none |
| M3 L-2 | lbm-03 delivery review | Report definitions export code "" | not a defect: owner/Cloud permission decision (no invented code) | none (decision stays Cloud/owner) |
| M3 L-3 | same | ChequePrintSource doc comment | YES (b02a69cec): comment now says exceptions propagate | none |
| M3 L-4 | same | PrintPreviewService.Mark | YES (b02a69cec): `preview_roll_too_long` | none |
| M3 L-5 | same | OperationalAlertEvaluator redacted-subject merge | NO | merged alert carries fact `collapsed=<n>` (numbers only) + unit test |
| PR-636 L-1 | PR-636-review | TrackingLineCurrentSet (tracked-item predicate) | NO test pinned it | new PG fact in StockTrackingApiTests (item un-tracked after the document was saved: document read and trace both return 0). The 0054 trigger refuses un-tracking an item in use, so the fact disables that trigger for one statement and re-enables it; mutation (predicate dropped from `TrackingLineCurrentSet.From`) FAILS the new fact (Expected 0, Actual 1) and the source was restored |
| wiring-review L-1, L-3, L-4, AdminCli rows | | | Cloud fixed in f457ba0524cb | skipped per brief |
| S-2 | PART-A S-2 | NEW Purchasing/SqlGrniReadSession.cs, SqlGrniReadSessionFactory.cs | did not exist | implemented (REPEATABLE READ + READ ONLY, one connection; reads only existing schema objects: commercial_document(+line), receipt_valuation, clearing register, ledger tables via LedgerReportService) |
| S-3 | PART-A S-3 | NEW Alerts/OperationalAlertPoller.cs | did not exist | implemented as plain class (no hosting, no timer) |

## Expected counts (written before the PostgreSQL runs) and executed results
All PostgreSQL runs: `flock -o /tmp/hasm-q-heavy.lock scripts/test-pg/local-pg-test.sh ...` (LOCAL EVIDENCE only).
| Class | expected | executed | result |
|---|---|---|---|
| SqlGrniReadSessionPgTests (new, --expect 5) | 5 | 5 | strict gate PASS, 0 skipped (after two test-fixture fixes: S03 needed its own receipt/invoice for the second journal; first attempts failed `entry_not_draft`, `over_fulfilment`, fixture issues, not product code) |
| Master2RecurringLifecyclePgTests (registry 6) | 6 | 6 | 6 passed (with the extended L-08 probe) |
| StockTrackingApiTests (registry 6, one fact added = 7) | 7 | 7 | 7 passed, 0 failed; the gate reports only "expected 6 (registry), executed 7": the registry is Cloud's number (CLOUD-REQUESTS Q7-1); `--expect` is refused for a registry class |

Unit (`dotnet test tests/unit/Hasm.Infrastructure.Tests`, offline restore): new OperationalAlertPollerTests 8, OperationalAlertEvaluatorTests +1, Master2RecurringAlertProjectionTests +1, PurchasingNoPostingScanTests +1. Full project run: 8288 tests, 8287 passed, 1 failed (`Purchasing_sources_outside_allow_list_reference_no_write_api`: my new files contain Npgsql); fixed by two reviewed allow-list entries with reasons plus the new `Grni_read_session_files_are_read_only` pin; targeted re-run of PurchasingNoPostingScan, Licens*, OperationalAlert*, LogRedactor adopting-sinks pin: 46/46 passed. The complete project was NOT re-run after that fix (Cloud: allow-list edit in a Cloud-owned scan test needs your review, Q7-5).

## Self-review (adversarial)
- Poller: single-flight (`SemaphoreSlim.Wait(0)`), source and channel exceptions contained (text never kept), cancellation reported, remembered set pruned each poll (bounded by evaluator bounds), no timer/thread/hosting, no "LogRedactor" or licensing mention (asserted by a test over the source). A poll whose alert the channel drops (its own duplicate window) is not remembered and is retried next poll.
- S-2: one connection, REPEATABLE READ plus SET TRANSACTION READ ONLY (verified by SHOW and by the database refusing DELETE/UPDATE), dispose = rollback, company mismatch refused, no wiring. Receipt keys = all approved goods receipt lines: a line without a valuation record refuses the whole read (fail closed); valuation coverage of approved receipts NOT VERIFIED (Q7-3). The register reader still does one query per key (existing design, not changed).
- L-5 change adds a `collapsed` fact only to the redacted subject when more than one alert merged; existing assertions unaffected.
- L-04 bound is on derived alerts, not on rows read (Q7-4).

## NOT RUN / NOT VERIFIED
Hosted CI; whole-solution unit and integration suites other than the classes above; the complete Hasm.Infrastructure.Tests project after the allow-list fix; Hasm.Api.Tests; mutation checks for L-04 and L-5 (tests written, not mutated); frontend, Tauri, Windows.

## Lead verification (after delivery)
* Full `dotnet test tests/unit/Hasm.Infrastructure.Tests --no-restore` on the delivered head (after the allow-list fix): **Passed 8289, Failed 0, Skipped 0** (3 min 46 s; q-l7/unit-full-lead.txt). Closes the "complete project not re-run" gap for this project; Hasm.Api.Tests and other integration classes remain NOT RUN.
* Lead review notes: the two allow-list entries follow the existing pattern of the other read-only Purchasing SQL adapters and are tightened by a new pin (no guard weakened; Cloud review Q7-5). The PR-636 L-1 fact disables the 0054 trigger only around one UPDATE on the disposable test database and re-enables it immediately.
* L-04: the cap `MaxAlertsPerTemplate = 1000` and the refusal code `recurring_alert_projection_too_many_alerts_for_template` are a Local PROPOSAL (the finding asks for a bound; the standing rule forbids error-code inventions without Cloud approval): Cloud request Q7-6.

## WIRED status (Q-L27 cross-reference, appended)
WIRED: no, by decision. `SqlGrniReadSessionFactory` (GRNI accounting, no route/contract) and `OperationalAlertPoller` (no snapshot source, thresholds or channel consumer) are BLOCKED with reasons in `docs/evidence/queue/q-l24/WIRING-INVENTORY.md` (branch `local/q-l24-q-l7-wiring`); Cloud requests Q-L24-1..3.
