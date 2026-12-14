# CT-4: Verified Lows and hardening of merged inert code (Batch D, 3.12, key ids), Cloud, Sonnet

Audit stamp: `origin/main` = `152851e291d928339b6b266df165611b3027cbb4` at 2026-12-13T22:32Z. Recheck before launch.
Branch / worktree: `claude/ct4-lows-hardening` from `origin/main`, worktree `/home/user/wt-ct4`. Model: Sonnet author; Sonnet review (Opus not required: no accounting posting, no new privilege path; V-25 touches shared key-id rules, review it as security-relevant).
Owner-decision dependencies: NONE. No migration (V-58 needs one and is EXCLUDED). Items are independent small commits so a partial delivery is still valuable.
Not duplicated: V-20 already has the independent branch `claude/v20-fix2` (`50660175`, review approve at that head, `docs/review-records/V-20-fix2-review.md`; the lead's PostgreSQL shard-7 run 9431 result is not recorded in the repository: the lead folds that branch in or records the run; this task does NOT re-do V-20). V-24 is merged (main contains `a3b25868`). Q3=B and option A (V-35, D-627) are COMPLETE on main.

## Pre-assignment audit
| Item | Final class | Evidence (`path:line @sha`) | Missing |
|---|---|---|---|
| V-26 L2 (50-company cap counted before the permission filter), L5 (unavailable company database gives 500), no admission gate, endpoint tests for hidden-branch amounts and non-zero opening/closing | NOT IMPLEMENTED | `Hasm.Api/Company/AggregationEndpoints.cs:36-45 @18b4517b` (cap applied to `ids` after MFA filter but before per-company permission filter in `AggregationReportService` `Reporting/AggregationReport.cs:19,27 @18b4517b`); tests `AggregationEndpointTests.cs` (8) lack the two cases | filter-then-cap, translated 503 code (AR/EN), admission via `Reporting/ExportGate.cs:11` (as in `LedgerReportEndpoints.cs:38`), tests |
| LW-M2 F5 (negative local floor clamped silently, empty lineage reported with the wrong code) | NOT IMPLEMENTED | `Licensing/Gate/TrialFloorReconciler.cs:82 @040a9cb2` (`Math.Max(0, input.LocalFloor ?? 0)`) | blocking finding code instead of clamp; correct code for empty lineage |
| LW-M2 F6 (`trial_` prefix doubles: `trial_trial_chain_invalid`) | NOT IMPLEMENTED | `Licensing/Gate/LicenceStatusProjection.cs:33 @4b60818e` | stable codes before Codex relies on them; update `docs/api-contracts/licence-status.md` |
| LW-M2 F7 (scan blind spot: a multi-line `ItemAsync(` call escapes the opt-in scan) | NOT IMPLEMENTED | `tests/unit/Hasm.Infrastructure.Tests/TrackingOptInCallSiteScanTests.cs` (regex `[^\r\n;]*`) | multi-line aware scan with a mutation proof; `EngineCallerEnumerationTests` stays the primary guard |
| LW-M3 L4 (composite codes `print_template_body_invalid:<issue>`, `template_invalid:<issue>` escape the superset scan) and L3 (opening a reconciliation session gated by Match permission) | NOT IMPLEMENTED (inert code) | `PrintTemplates/PrintTemplateLifecycle.cs:92,125 @8e92923d`, `PrintTemplateRendering.cs:196`, `BankReconciliation/ReconciliationSessionManager.cs:~97 @df0bf505` | stable single codes + AR/EN texts or recorded not-a-client-code reasons; own permission code NOT added (permission catalog is Cloud/lead-owned: record the need instead) |
| V-25 key-id regex anchor `$` accepts a trailing newline | NOT IMPLEMENTED | `Audit/AuditKeys.cs:104-105 @98900fff`, `Security/FileEncryption.cs:87-88 @452de585` (`^[a-z0-9][a-z0-9-]{0,31}$`) | `\z` in both with a trailing-newline test for each |
| V-54 clean upload scan evidence (scanner ON): `UploadAsync` scans but writes no scan row | PARTIALLY IMPLEMENTED | upload audit suffix `scan=clean` exists: `Attachments/AttachmentService.ScanWorkflow.cs:81,132 @160708a3`; upload transaction `AttachmentService.cs:340-405 @160708a3` writes no `SC` row | insert state-2 scan row in the upload transaction (0072 permits INSERT as pending or clean); decide with 4.3 slice 7 whether `ReenrolAfterRestoreAsync` keeps blocking scanner-off uploads after a restore (document only) |
| V-19 optional follow-up (stats and page queries under one REPEATABLE READ snapshot) | status: V-19 merged in #764; follow-up NOT IMPLEMENTED | `docs/VERIFICATION-BACKLOG.md` V-19 | optional; include only if time remains |
| V-55 audit of refused attachment downloads | NOT IMPLEMENTED | `docs/VERIFICATION-BACKLOG.md` V-55 says decide when endpoints are built; `Hasm.Api/Company/AttachmentEndpoints.cs` now exists | EXCLUDED here: needs an audit-policy decision (what is audited); record as a question for the lead, do not invent |
| V-58 indexed evidence source | BLOCKED | needs a new company migration = individual owner exact-hash authorization | excluded |

## Existing components to REUSE
| Component | Path | Commit | How to use it |
|---|---|---|---|
| `ExportGate` (admission/slot/retry-after) | `Reporting/ExportGate.cs:11`; usage `Hasm.Api/Company/LedgerReportEndpoints.cs:38` | main | V-26 admission; same pattern, no new gate class |
| `AggregationReportService`, `AccessEndpoints.Error`, `CompanyConfigurationEndpoints.Map` | `Reporting/AggregationReport.cs`, `Hasm.Api/Company/` | 18b4517b | filter by report permission first, then cap |
| `AttachmentService.UploadAsync`, `ScanAsync`, `DownloadGateAsync`, scan table `SC` | `Attachments/` | 160708a3 | the download gate already accepts state 2 as scanned (`ScanWorkflow.cs:~100`) |
| `INTERNAL_API_TRIPWIRE`, `NOT_A_CLIENT_CODE` | `src/frontend/apps/web/src/errorCodes.test.ts:94` | 7f0ead53/8b3bca44 | add only real type names (LW-M3 review M1 lesson); never edit the scan logic itself |

## Scope
The nine items above except those marked EXCLUDED, one small commit each, each with its own test and mutation proof. Update `docs/VERIFICATION-BACKLOG.md` rows (V-25, V-26, V-54) and the LW-M2/LW-M3 note files with the results.

## Allowed files
`Hasm.Api/Company/AggregationEndpoints.cs`, `Reporting/AggregationReport.cs` (coordinate: `Reporting/*` is reserved to Local LW-M6 for the 3.23 endpoints; these two files are 3.24 and not in the LW-M6 audit file list: the lead confirms), `Licensing/Gate/*`, the named tests, `PrintTemplates/*`, `BankReconciliation/ReconciliationSessionManager.cs`, `Audit/AuditKeys.cs`, `Security/FileEncryption.cs`, `Attachments/AttachmentService.cs`, `docs/api-contracts/{aggregation,licence-status}.md`, frontend message catalogs for new client codes only (AR and EN), tests. Forbidden: migrations, `.github/**` except DP-02 raise-only registry lines, permission catalog, Local-reserved report files.

## Tests
Unit and PostgreSQL (isolated 5433). PostgreSQL validation on the Cloud VM: only via `scripts/test-pg/cloud-validate.sh --sha <40-hex>` per `docs/CLOUD-PG-VALIDATION.md`; never run `run-isolated.sh`/`dotnet test` against PostgreSQL directly there; never bypass admission/limits. Needed classes: aggregation endpoint (hidden-branch exclusion, non-zero balances, member of 51+ companies with fewer reportable, unavailable company database), upload with scanner ON writes the state-2 row in the same transaction and a later scanner outage does not refuse the download, key-id trailing newline for both rings, F5/F6/F7 units. `errorCodes.test.ts` (vitest) and `node tools/verify/check-qa.js` for new texts.

## Acceptance criteria
Each included item closed with a failing-before/passing-after test; no existing assertion weakened; registry bookkeeping raise-only after validation; V-26/V-25/V-54 rows updated; EXCLUDED items recorded with their blocker.
