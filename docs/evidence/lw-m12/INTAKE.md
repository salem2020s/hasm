# LW-M12 Cloud intake record

Base: `origin/local/LW-M12` f3badbb6 (22 commits, 142 files, all additions) merged without squash into `claude/lw-m12-integration` on `origin/main` 124677b7. Scope check: no protected file (CLAUDE.md, .github, tools/verify, policy JSON, migrations, SQL schema generators, SESSION-ROTATION, OPERATIONS-REFERENCE), no migration, no SQL in the delivery. All Cloud-owned items were delivered as request files.

## Applied (routine Cloud-owned requests)
- **Catalog (M-A, M-B CATALOG-REQUEST):** `PermissionCatalog`: `company.printtemplates.{design,publish,retire,print}` (company scope), `company.reconciliation.{import,match,review,acknowledge}` (added to the existing privileged resource; `close` and `decide` NOT registered), `company.recurring.{view,retry}`; eight new `PermissionAction` values appended (enum order kept). In NO preset role (excluded from the Company Administrator preset; tests pin it). Classification: `company.printtemplates` ordinary with `publish` and `retire` privileged; `company.recurring` and `company.reconciliation` privileged resources (fail-closed). Existing pinned tests updated (AccessModelTests, PrivilegedAccessTests).
- **Host wiring (M-A, M-B WIRING-REQUEST):** `Program.cs`: `AddHasmPrintApi`, `AddHasmBankReconciliationApi`, `AddHasmRecurringApi` and the three `Map*`. Effects: print and reconciliation/recurring endpoints are now mapped but nobody holds a permission (403); bank statement import answers 501 (no `IStatementSourceStore`); the route inventory tests (authorization, 401 without database, request size) cover them automatically.
- **Request-size limits (found by the existing hardening tests):** explicit limits on every new body route (16 KiB actions, 64 KiB bank JSON, 10 MiB statement source, 1.3 MB template body); two visible exception entries per class in `RequestSizeLimitTests` with reasons (template body documents, statement source).
- **Error codes (ERRORCODES-REQUEST):** `messages.lwm12.ts` (AR and EN, 107 texts) merged into the catalog; `errorCodes.test.ts`: the wired areas (PrintTemplates, BankReconciliation, Recurring) are no longer "internal" so their codes are translated instead of listed; new internal entries with reasons for the installer executors, alert worker and support bundle data source (never an API response). check-qa OK.
- **API contract docs:** `docs/api-contracts/print-templates.md` (intake corrections), `recurring-documents.md` (retry disabled).
- **Registry (separate commit `protected(registry)`, DP-02 raise-only):** DocumentPrintServiceTests 10, PrintEndpointTests 7, BankReconciliationEndpointTests 9, RecurringEndpointTests 6, ReconciliationIsolationTests 4, RecurringIsolationTests 3, SupportBundleDataSourceDatabaseTests 5 = +44; header 3316 -> 3360 (exact class sum, 567 classes). Counts are from source discovery ([PostgresFact], no theories); NOT executed by Cloud yet.

## Fixes from the two independent Opus reviews (records `docs/review-records/lw-m12-review-*.md` on the review branches)
| ID | Fix | Test |
|---|---|---|
| H-1 print bypassed document view permission and branch scope | `ServicePrintDocumentSource` now loads through `JournalManagementService` / `CashVoucherManagementService` with the USER id (`company.journal.view`, `company.cashvouchers.view` with the voucher's branch); denial answers like a missing document | unit `ADocumentTheUserMayNotSeeIsAnsweredAsMissingAndNeverSealed`; PG `DocumentPrintServiceTests` +1 (NOT RUN) |
| M-1 layout failure left a permanent seal | candidate version laid out BEFORE sealing | unit `ALayoutFailureNeverLeavesASealOnTheDocument` |
| M-2 no export admission, no print audit | `ExportGate` slot (429) and audit event 2724 per delivered PDF; failed audit refuses delivery | unit `EveryDeliveredPdfIsAuditedAndAFailedAuditRefusesDelivery`; PG assertion |
| M-3 recurring retry never retried | route fails closed: `501 recurring_retry_not_available`, writes nothing; contract updated | PG `Retry_is_disabled_fail_closed...` (rewritten, NOT RUN) |
| M-4 no status field | `doc.status` in both dictionaries, `X-Print-Document-Status` | unit `BothDictionariesCarryTheDocumentStatus...` |
| MC M-1 growth wrote | no write context (no setup writes, no approver login) when the ratio has no write share; assertion tightened to sign-in routes only, plus a test that proves a write command DOES issue product writes | node `stage3-step` (97 tests) |
| MD M-2 admin patch throws | `ADMIN-WIRING.patch` amended (guarded connection build, runtime credential); `git apply --check` passes; NOT applied (owner decision TR-4.6-BUNDLE-AUDIT-APPROVAL) | n/a |
| L-3 alert worker restart | restart after stop refused (`alert_dispatch_worker_stopped`) | unit |
| L-4 bundle scope ArgumentException | filter extended; the other scopes still run | unit |
| L-5 ratio name | `firstOverLastRatio` renamed `lastOverFirstRatio` | node |
| L-6 guard `05432` | numeric compare (zero-padded and spaced ports refused) | node smoke |

## Deferred (with reason)
- **L-1 (InstallExecutor leaves the service stopped after upgrade/repair or rollback) and L-2 (no readiness gate or version monotonicity):** need a `Start` port and the Windows adapter slice and the D-175 update-apply readiness gate (Batch E CT-1 not on main yet); executors are INERT and a source-scan test pins that nothing references them. Tracker: follow-up of the Windows adapter slice.
- **Review L-1 (publish/retire permission pre-check before reading the 1.3 MB body), L-2 (in-memory paging), L-3 (preview accepts any templateId), L-4 (account ids printed, N-326-10), L-5 (QR not built, rowspan 1, PNGs not human reviewed):** recorded, not blocking while nobody holds the permissions.
- **Admin support-bundle wiring:** patch amended, not applied, owner decision TR-4.6-BUNDLE-AUDIT-APPROVAL.
- **Alert worker host wiring:** needs the host's hosted-service composition and the SMTP options decision; not wired (M-D WIRING-REQUEST item 2).
- **Migration request, CI request:** `docs/owner-requests/LW-M12-OWNER-REQUESTS.md` (nothing applied). **D-214 posting stays closed.**

## Verification (executed here)
`Hasm.Infrastructure.Tests` 5383 passed (5377 before the fixes + 6 new), `Hasm.Api.Tests` 441 passed, loadtest node tests 97 passed, vitest `errorCodes`/`messages`/`messagesUnique`/`languageQa`/`noHardcodedText`/`neutralWording`/`contentLanguageGuard` pass, `check-qa` OK, integration test project compiles. PostgreSQL classes: NOT RUN (lead runs `cloud-validate.sh`): DocumentPrintServiceTests 10, PrintEndpointTests 7, BankReconciliationEndpointTests 9, RecurringEndpointTests 6, ReconciliationIsolationTests 4, RecurringIsolationTests 3, SupportBundleDataSourceDatabaseTests 5.
NOT VERIFIED: all PostgreSQL behaviour (including the rewritten retry test and the changed principals of the print PG tests, which now use the company administrator's id; audit-event count assertions elsewhere unchanged), PDF visual quality, Windows executors, real SMTP, any performance statement, hosted CI.

## Second round (Opus integration review `docs/review-records/lw-m12-integration-review.md`, head fcddf23e: request changes)
- **M-1** `RequestSizeLimitTests`: the inline path-word predicate is replaced by the exact dictionary `DocumentSizedBodies` (`METHOD pattern -> limit`, three entries); new test asserts every entry is a real route whose limit EQUALS the listed value (stale and wrong-limit checks); no other rule loosened.
- **M-2** `origin/main` f8a759a9 (Batch E, registry 3352) merged with a normal merge; `backend.yml` conflict resolved raise-only (both sides kept); header recomputed from the block: 3352 + 44 + 1 = 3397; `ci-guard --base origin/main`: 8 classes added, 0 raised, no weakening.
- **L-1** the trial layout version is passed to `SealAsync` (no "latest" re-read at seal time); the dry run still covers only the requested language, paper and thermal width: a later print of the sealed version in the other language or a 58 mm roll can still fail on layout. Documented residual (a per-language pre-check needs the document loaded in both languages).
- **L-2** PG class `PrintVoucherBranchAuthorizationTests` (1 test, NOT RUN): branch-scoped voucher viewer plus company print permission on a voucher of another branch -> 404, no seal, no audit event; the company-wide viewer reaches the draft (409 `print_document_not_final`).
- **L-3** voucher `doc.status` derives from the accounting state (Voided, Reversed, ReversalPending "REVERSAL PENDING", Inconsistent "UNDER REVIEW", Pending/Posted "Approved"); unit test covers values in EN and AR.
- **L-4** recorded as decision D-630 (reads of bank reconciliation use `company.reconciliation.view`; alternative: a split view code before any preset grant).
- **L-5** "INERT" wording removed from the bank reconciliation and recurring contracts and from the print service comment. **L-6** documented in the owner requests (item 2).
