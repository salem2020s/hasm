# LW-M20 M-A (T-QA-008): refreshed copy of the Release 1 traceability evidence

Basis: working tree of branch `local/LW-BATCH1`, base HEAD `2b79f37e76bfb489a620c44232c4574fed4edfc7` (read 2026-12-15). The authoritative files `docs/RELEASE1-TRACEABILITY.md` (last edited 2026-12-11, 128 rows) and `docs/roadmap-evidence.json` are NOT Local's to edit; this is a delivered COPY of the stale rows. Proposed edits are in `CLOUD-REQUESTS.md`.

Allowed statuses used here: MERGED, CONSTRAINT, NOT MANDATORY (R1), NOT VERIFIED. **Local ran no CI, no hosted check and no native check for any row below.** "Code present" means only that a file exists in the tree (directory listing or grep), which is NOT "merged and CI-tested" and NOT "wired" (the 2026-12-14 audit, `docs/PROGRESS-AUDIT-2026-12-14.md`, states that most new routes are inert and fail-closed, and that D-214 keeps accounting posting off). Merge/CI status of each row therefore stays with the audit's figures (VERIFIED there by the audit's author, not re-verified here).

## Method
1. Listed `src/backend/Hasm.Infrastructure/*` families and `docs/api-contracts/*` (existence by `ls`).
2. Compared with the matrix rows still marked NOT STARTED.
3. For each row: status NOT STARTED is overstated when code exists; the means that would justify MERGED/verified is named. No row is promoted to "verified": SRS section 5.3 (final acceptance) is the only verification milestone.

## Rows whose NOT STARTED status is stale (code present in tree; status NOT VERIFIED, missing means named)

| ID | Old | Refreshed | Evidence by listing (existence only) | Missing means for MERGED/verified |
|---|---|---|---|---|
| 2.6 | NOT STARTED | NOT VERIFIED | `Installer/` (InstallLayout, PostgresPreflight, AclPlan...) | native Windows installer run (audit V-2); per-model deployment tests; installer executors split to branch `claude/lw-m12-installer` |
| 6.1, 6.2, 6.3 | NOT STARTED | NOT VERIFIED | `Taxes/` (TaxEngine, TaxResolver, TaxSnapshot, TaxConfigService) | CI result on merge head; wiring in `Program.cs` unverified here; snapshot use by documents |
| 8.1, 8.2, 8.4 | NOT STARTED | NOT VERIFIED | `Pricing/` (PricingEngine, PricingSnapshot, PricingConfigService) | same; 8.3 (margin approval) not located: stays NOT STARTED |
| 7.1-7.3 | NOT STARTED | NOT VERIFIED | `Commercial/`, `Sales/`, `Purchasing/`, `FlowMode/`, `docs/api-contracts/sales-documents.md`, `purchase-documents.md`, `document-flow.md` | endpoints deliberately unmapped (audit, LW-M13 M-D/E/F); accounting posting disabled (D-214); scenario 21.1 test |
| 10.1-10.4 | NOT STARTED | NOT VERIFIED | `Receivables/`, `Cash/`, `docs/api-contracts/allocation-read.md`, `receivables-statement.md`, `credit-limit-and-notes-read.md` | allocation write routes not wired (LW-M21 M-D/T-AR-001, D-214); read surface only |
| 11.1, 11.2 | NOT STARTED | NOT VERIFIED | `Cheques/` (ChequeModel, ChequePolicyService, ChequeRegisterService), `docs/api-contracts/cheque-report.md` | cheque-state posting gated (D-214); policy decisions OD-13 |
| 11.3, 11.4 | NOT STARTED | NOT VERIFIED | `BankReconciliation/` (parsers, StatementMatcher, Session rules), `docs/api-contracts/bank-reconciliation*.md` | close/adjustment path not wired (LW-M12 note: API without close) |
| 12.1-12.3 | NOT STARTED | NOT VERIFIED | `Recurring/` (RecurrenceSchedule, RecurringRunEngine, run ledger), `docs/api-contracts/recurring-documents.md` | scheduler host and approvals gate; scenario 21.7 test |
| 14.3 | NOT STARTED | NOT VERIFIED | `Attachments/` (service, guard, scan workflow, retention) | key management and encryption verification (LW-M18); real SMB/NFS not exercised |
| 14.4, 16.1, 16.2 | NOT STARTED | NOT VERIFIED | `Backup/` (CompanyBackupService, EncryptedSets, Retention, Replica*, Cutover) | restore drill 21.8 (LW-M20 M-C scripts; real run is Cloud/owner); scheduled backup service |
| 15.1-15.6 | NOT STARTED | NOT VERIFIED | `Licensing/` (EntitlementVerifier, Gate, State, StatusTokenVerifier), `docs/api-contracts/licence-status.md` | activation blocked (D-569); signed-licence issuance authority |
| 16.5 | NOT STARTED | NOT VERIFIED | `Updates/` (UpdatePackageVerifier, UpdateApplyEngine, rollback journal) | apply is inert behind `Hasm__Update__ApplyEnabled` (audit 2.2); UPD-002 contract |
| 17.6 | NOT STARTED | NOT VERIFIED | `Diagnostics/`, `Alerts/`, `docs/RUNBOOK-OPERATIONS-ALERTS-AND-DIAGNOSTICS.md` | redaction verification at all sinks (LogRedactor pin test exists in the unit suite: observed passing 5970/5970 in this session) |
| 13.1, 13.2 | PARTIAL | PARTIAL (more code) | `Reporting/`, `DailyTransactions/`, `DocumentReports/`, `docs/api-contracts/operational-reports.md`, `daily-transaction-report.md`, `stock-valuation-export.md` | wiring and permission codes (LW-M14 PERMISSION requests) |
| 13.3, 13.4 | NOT STARTED | NOT VERIFIED | `Reporting/Designer` (persistence under LW-M19-era paths), `PrintTemplates/`, `docs/api-contracts/report-designer.md`, `print-templates.md` | designer UI (3.25/3.26, LW-M21 M-B), P-20 security review |
| 14.1, 14.2 | PARTIAL | PARTIAL (more code) | `DataMigration/` (canonical reader, control analysis; this batch: ControlConfigurationReader, MigrationAnalysisRunner), `docs/api-contracts/data-migration-templates.md`, `lw-migration-analysis.md` | M2b OQ-1/OQ-2 owner answers; 0049 SQL (Cloud); production `IMigrationContextProvider` (NEEDS N-8) |
| 4.6 | NOT STARTED | NOT VERIFIED | `Inbox/`, `docs/api-contracts/notification-center.md`, `security-notices.md` | NC slices S1-S8 integration; D-575 gate closed |
| RR-1, RR-2 | NOT STARTED | NOT VERIFIED | `docs/api-contracts/stock-valuation-export.md`, `tracking-reports.md`, `document-movement-report.md` | wiring; 3.8E readiness doc `PHASE-3.8E-READINESS-2026-12-12.md` |
| RR-3 | NOT STARTED | NOT VERIFIED | `docs/api-contracts/receivables-statement.md`, LW-M17 open-items export (this batch, unmapped) | wiring, permission code |
| RR-4, RR-5, RR-6 | NOT STARTED | NOT VERIFIED | `Cash/`, `DocumentReports/`, `DailyTransactions/` | wiring |
| RR-7 | NOT STARTED | NOT STARTED | no profitability source located (NEEDS N-2) | needs posted COGS (D-214) |

## Rows unchanged (not re-verified here)
All other rows (2.1-2.5, 2.7, 2.8, 3.1-3.8, 4.1-4.5, 5.x, 7.4-7.6, 9.x, 13.5-13.7, 16.3, 16.4, 17.1-17.5, 18.x, 19.x, 21.x, RR-8..RR-12) keep their 2026-12-11 status. Counts in the stale file header (MERGED 23 etc.) are not recomputed because merge/CI evidence is the audit's, not Local's.

## Scenario rows
21.8 (restore drill) and 21.10 stay as in the matrix; LW-M20 M-C supplies scripts/tests only, the real run is Cloud's. 21.1, 21.5, 21.6, 21.7 remain NOT STARTED as scenario tests (no scenario test file located by listing of `tests/`; not exhaustively grepped).

## Constraint
`docs/roadmap-evidence.json` (5143 lines, per-slice evidence) was NOT regenerated: its refresh tool `scripts/ops/roadmap-evidence-refresh.js` is Cloud's (node, not allowed to write there). Request: run it against this base.
