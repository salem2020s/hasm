# Independent review record: Cloud integration of Local delivery LW-M12 (branch `claude/lw-m12-integration`)

Round 2 (current, bound to the head below) re-reviews the FULL diff against the updated `origin/main`; round 1 (head fcddf23e, request changes) is kept below unchanged as history.

* **Pull request:** none yet (branch `claude/lw-m12-integration`; merge base with `origin/main` = `f8a759a91ddde730a7cf17671822f01e6088dd9e` after the merge commit dde99915; full diff 162 files, +9313/-30)
* **Head SHA reviewed (full 40 characters):** e5df69d1c03c06f5d1c5cb46666b693ea26c0355
* **Reviewer context:** the same separate Claude agent as round 1, model family Claude Opus (`claude-opus-5-5`), launched by the Cloud lead (session 8545199c-2e23-5690-bfb8-daab8bcb474e). Round-2 brief (summary): re-review the FULL diff vs `origin/main` f8a759a9 (not only the delta); confirm M-1/M-2 closed; verify the registry header, each class count vs `[PostgresFact]` in source and that the merge-resolved `backend.yml` is raise-only with nothing else changed (ci-guard); check the new PG test and the D-630 row format (`hasm-query.js` must still parse DECISIONS.md); D-214 closed; non-PostgreSQL suites plus check-qa/check-docs/scan-secrets/ci-guard; PostgreSQL is run by the lead afterwards. NOT the author's context (authors: Claude Local and the Cloud intake session); this reviewer wrote none of the code. `git ls-remote` and `git rev-parse HEAD` in a fresh detached worktree both gave the head above.
* **Scope read:** `git log fcddf23e..e5df69d1` (merge dde99915 of `origin/main` f8a759a9, fix commit 6864d5e6, registry commit e5df69d1); `git diff --stat origin/main...e5df69d1` (162 files, +9313/-30: the same deletions as round 1, so the merge reverted nothing of `main`) and the full file list (no migration, SQL, CLAUDE.md, CODEOWNERS, required-checks, verification.yml, tools/verify; only `.github/workflows/backend.yml` registry lines); every hunk of 6864d5e6 (`RequestSizeLimitTests.cs`, `DocumentPrintService.cs`, `PrintDocumentDictionaries.cs`, `PrintDocumentServiceTests.cs`, new `PrintVoucherBranchAuthorizationTests.cs`, `docs/DECISIONS.md` D-630, the two API contracts, INTAKE.md) and of e5df69d1; `git diff origin/main e5df69d1 -- .github` (5 changed lines). The rest of the LW-M12 diff is unchanged since round 1 (identical content apart from the merge) and was reviewed there in full.
* **Checks run (commands and results):** `flock /run/hasm-cloud-pg/heavy-build.lock dotnet build` of `tests/unit/Hasm.Infrastructure.Tests`, `tests/integration/Hasm.Api.Tests`, `tests/integration/Hasm.Database.IntegrationTests` (compiles the new PG class): 0 errors each. `dotnet test tests/unit/Hasm.Infrastructure.Tests --no-build`: Passed 5462, Failed 0, Skipped 0 (includes `main`'s new tests). `dotnet test tests/integration/Hasm.Api.Tests --no-build`: Passed 444, Failed 0, Skipped 0 (includes the new `The_document_sized_body_list_has_only_real_routes_carrying_exactly_the_listed_limit`). `node --test tools/loadtest/tests/*.test.js`: 97 passed. vitest (`npm ci`): `errorCodes`, `messages*`, `contentLanguageGuard`, `languageQa`, `neutralWording`, `noHardcodedText`: 9 files, 70 tests passed (errorCodes after the auto-merge with `main`'s change). `node tools/verify/check-qa.js`: OK. `check-docs.js`: passed. `scan-secrets.js`: passed (5172 files, 2 documented allowances). `ci-guard.js --base origin/main`: "registry bookkeeping edit: 8 classes added, 0 counts raised, header 3352->3397, registry total 3352->3397 ... no weakening of verification found". Registry recount (node over the EXPECTED block): 572 classes, sum 3397 = header, no duplicate keys; `[PostgresFact]` count in source equals the registry for all 8 classes (DocumentPrintServiceTests 10, PrintEndpointTests 7, BankReconciliationEndpointTests 9, RecurringEndpointTests 6, ReconciliationIsolationTests 4, RecurringIsolationTests 3, SupportBundleDataSourceDatabaseTests 5, PrintVoucherBranchAuthorizationTests 1; each class name defined once; no Fact/Theory/InlineData); `git diff origin/main e5df69d1 -- .github`: only the header name line and three added registry lines (two comments, one class line). `node scripts/ops/hasm-query.js decision D-630`: found, parsed (line 621); `hasm-query.js ready`: parses. PostgreSQL: not run (brief; the lead runs `scripts/test-pg/cloud-validate.sh`). Worktree, bin/obj and node_modules removed afterwards.
* **Findings:** round-1 M-1 and M-2 CLOSED, L-1 to L-5 CLOSED (L-1 partly, see R2-L-1), L-6 recorded; new in round 2: 0 Critical, 0 High, 0 Medium, 2 Low (table "Round 2 findings").
* **Blocker or High findings open:** none
* **NOT VERIFIED:** all PostgreSQL behaviour, now 8 classes / 45 tests, including the new `PrintVoucherBranchAuthorizationTests` (its direct `role_permission`/`role_assignment` arrangement with `ScopeEpoch` 1 for a branch grant is plausible by reading only) and every round-1 PG item; Admin patch compile; no C# mutation testing; hosted CI (no PR open); Windows, SMTP and performance items as in round 1.
* **Verdict:** approve

## Round 2: status of the round-1 findings (verified on e5df69d1)

| ID | Status | Evidence |
|---|---|---|
| M-1 (path-word exception in RequestSizeLimitTests) | CLOSED | `DocumentSizedBodies`: exact `METHOD pattern -> limit` dictionary (three keys); the small-body rule uses `TryGetValue` on the exact key, no path words remain; new fact asserts every key is a real route, the route's limit EQUALS the listed value, and the three keys are also documented in `LargeLimits`; passes in the 444-test run |
| M-2 (merge conflict, registry) | CLOSED | `origin/main` f8a759a9 merged (dde99915, no rebase); header 3397 = exact sum over 572 classes; ci-guard raise-only, no weakening; workflow diff vs `main` is only the registry |
| L-1 (seal version TOCTOU) | CLOSED for the TOCTOU; residual accepted (R2-L-1) | `SealAsync(..., candidate.Version)`; unit test checks the explicit version |
| L-2 (cross-branch voucher test) | CLOSED in source (NOT RUN) | `PrintVoucherBranchAuthorizationTests`: branch-scoped voucher viewer with company-wide print -> 404 `print_document_not_found`; company-wide viewer reaches the same voucher (409 `print_document_not_final`), which makes the 404 a branch refusal; no seal, no 2724 event; registered (1) |
| L-3 (voucher status) | CLOSED | `VoucherStatus` maps the derived `AccountingState` (VOID, REVERSED, REVERSAL PENDING, UNDER REVIEW, Approved) with AR/EN texts; unit test covers each value |
| L-4 (shared reconciliation view code) | CLOSED (recorded) | D-630 in `docs/DECISIONS.md` (routine D-048 decision, alternative and the split-before-any-grant condition stated); parsed by `hasm-query.js` |
| L-5 (stale INERT wording) | CLOSED | both contracts and the `DocumentPrintService` comment now say WIRED, nobody holds the codes |
| L-6 (stage-3 node tests not in CI) | Recorded (owner request item 2) | unchanged |

## Round 2 findings

| ID | Severity | Location | Problem | Resolution |
|---|---|---|---|---|
| R2-L-1 | Low | `src/backend/Hasm.Infrastructure/PrintTemplates/Documents/DocumentPrintService.cs:44-46`; `tests/unit/Hasm.Infrastructure.Tests/PrintDocumentServiceTests.cs` (`TheSealedVersionIsTheOneThatWasLaidOutEvenWhenANewerOneIsPublishedMeanwhile`) | The trial layout still covers only the requesting language, paper and thermal width, so an AR or 58 mm print of the sealed version can still fail later; the unit test's name claims a concurrent publish but it only checks that an explicit version (1) is passed. | Accepted for now (nobody holds the print code); follow-up: rename the test or simulate a publish between list and seal, and consider a both-language trial layout. |
| R2-L-2 | Low | `tests/integration/Hasm.Database.IntegrationTests/PrintVoucherBranchAuthorizationTests.cs:19-35` | The arrangement writes `role_permission` and `role_assignment` rows directly with the admin connection (bypassing the access service), so its validity depends on the schema details (`ScopeEpoch` 1 for a branch grant). If the arrangement is wrong the test fails rather than passes falsely, because the 409 control assertion requires the voucher to be reachable. | Confirm in the lead's `cloud-validate.sh` run. |

## Round 2: unchanged surface re-confirmed
- D-214 stays closed: no posting, claiming or producing path was added; round-2 code changes are limited to the print service and dictionaries and tests.
- Tenant isolation, permission catalog, privileged classification, Program.cs wiring and error texts are unchanged since round 1 (same content after the merge); the error-code test still passes after the auto-merge with `main`.

---

# Round 1 (history; head fcddf23e2c4ac48f82023b0fb0d0d495d597b130, verdict request changes)

Round-1 header (superseded by round 2 above): Pull request none yet; head fcddf23e2c4ac48f82023b0fb0d0d495d597b130; merge base 124677b730906202dc2ccd7641120930351a69b5 (160 files, +9178/-30). Checks run in round 1: builds 0 errors; Hasm.Infrastructure.Tests 5383 passed; Hasm.Api.Tests 441 passed; loadtest node tests 97 passed; growth-guard mutation killed; vitest 47 + 35 passed; check-qa, check-docs, scan-secrets passed; ci-guard raise-only 3316->3360; registry 567 classes, sum 3360, 7 class counts equal source; `git apply --check` of the Admin patch passed; audit code 2724 unique; `git merge-tree` with `origin/main` f8a759a9 conflicted. Round-1 verdict: request changes (M-1, M-2).

## Round 1 findings

| ID | Severity | Location | Problem | Resolution |
|---|---|---|---|---|
| M-1 | Medium | `tests/integration/Hasm.Api.Tests/RequestSizeLimitTests.cs:153` | The default-deny small-body security test was loosened with an inline PATH-WORD predicate (`Pattern.Contains("/print/templates/") && EndsWith("/check"/"/versions")` -> 1 300 000; `EndsWith("/statements") && Contains("bank-reconciliation")` -> 10 MiB), against the test's own contract (judged never by path words; visible keyed entries with stale checks): method-agnostic, no stale check, future matching routes inherit the ceiling, ceiling not exact. The limits themselves are real and bounded. | Fixed in 6864d5e6 (round 2) |
| M-2 | Medium | `.github/workflows/backend.yml` | Head did not merge cleanly with `origin/main` f8a759a9 (registry 3352). | Fixed in dde99915 + e5df69d1 (round 2) |
| L-1 | Low | `DocumentPrintService.cs:42-46` | Trial layout of `LatestVersion` but seal with `version: null` (TOCTOU); trial only for one language/width. | TOCTOU fixed in 6864d5e6; residual R2-L-1 |
| L-2 | Low | `DocumentPrintServiceTests.cs` | No PG test of the cross-branch cash-voucher denial. | Fixed in 6864d5e6 |
| L-3 | Low | `PrintDocumentDictionaries.cs:50` | Voucher status from void kind only (pending reversal printed REVERSED); values untested. | Fixed in 6864d5e6 |
| L-4 | Low | `PermissionCatalog.cs:215` | `company.reconciliation.view` shared by the commercial reconciliation report and bank reconciliation reads. | Recorded as D-630 in 6864d5e6 |
| L-5 | Low | the two API contracts, `DocumentPrintService.cs:11` | Stale "INERT" wording. | Fixed in 6864d5e6 |
| L-6 | Low | `docs/owner-requests/LW-M12-OWNER-REQUESTS.md` item 2 | Stage-3 node tests not in hosted CI until the owner approves. | Recorded |

## Round 1: status of the earlier reviews' findings (verified on fcddf23e)

| Earlier ID | Status | Evidence |
|---|---|---|
| MA/MB H-1 (print bypassed document view and branch scope) | CLOSED in code | `ServicePrintDocumentSource` loads through `JournalManagementService` / `CashVoucherManagementService` with the user id; denial and absence -> 404, nothing sealed |
| MA/MB M-1 (seal before layout) | CLOSED | trial layout before `SealAsync`; unit test asserts no seal on layout failure |
| MA/MB M-2 (no ExportGate, no print audit) | CLOSED | `ExportGate.TryEnter` before load/render (429); audit event 2724 per delivered PDF; failed audit -> 409, no PDF |
| MA/MB M-3 (retry did not retry) | CLOSED | 501 `recurring_retry_not_available`, no ledger call |
| MA/MB M-4 (no status field) | CLOSED | `doc.status` in both dictionaries, `X-Print-Document-Status` |
| MA/MB L-1..L-5 | Deferred with reasons (INTAKE.md) | nobody holds the codes |
| MC/MD M-1 (growth wrote) | CLOSED | no write context without a write share; tightened assertion; mutation killed |
| MC/MD M-2 (Admin patch threw) | CLOSED as a document (not applied, compile NOT VERIFIED) | guarded runtime connection string; `git apply --check` passes |
| MC/MD L-1, L-2 | Deferred with reason | INTAKE.md |
| MC/MD L-3..L-6 | CLOSED | worker restart refused; ArgumentException filter; ratio rename; numeric 5432 guard |

## Round 1: new surface checked (no finding)
- `PermissionAction`: eight names appended (names persisted, no ordinal use); new codes in NO preset (pinned); `close`/`decide` not registered; `company.recurring` and `company.reconciliation` privileged, `company.printtemplates` ordinary with `publish`/`retire` privileged.
- `Program.cs`: only the three `Add*`/`Map*` pairs; no hosted service, no posting path (D-214 closed); company and actor only from the session.
- Error texts: AR/EN, language QA and check-qa pass; `errorCodes.test.ts` stricter (wired areas must be translated).
- No migration, no SQL, no protected file other than the DP-02 registry lines.

## Untrusted text
No text in the diff, evidence files, contracts, decisions or commit messages (rounds 1 and 2) attempted to direct this review.

## Design fidelity (required for every PR that changes a visible screen, layout, component, token, workspace tool or UI string; otherwise write "no UI effect" and why)
* **References inspected (path or image name; the reviewer opened each personally):** none for screens (no screen, layout, component or token changed); UI strings changed are server error texts only (`messages.lwm12.ts`) and printed status words; one rendered print sample `docs/evidence/lw-m12/M-A/P4/png/a4-ar-p1.png` opened in round 1 (Arabic shaping and RTL table order correct)
* **Requirement checklist (ID, requirement, measured value vs target, DONE / DEFERRED with tracker row / OPEN):** not applicable (no screen); language rules checked by check-qa and the language vitest suites (pass)
* **Side-by-side image paths (reference vs production, per screen, locale, viewport, tool state):** not applicable
* **Measured values (gates G1 to G8 of `docs/DESIGN-FIDELITY-DOD.md`, rechecked by the reviewer):** not applicable
* **Evidence layers (source / browser mock / real backend / native Windows/Tauri), each stated separately:** source and unit/vitest only; no browser, real-backend or native evidence of the error texts in a screen
* **Design verdict:** functional-only for the error texts (no screen design gate applies); printed-document visual quality stays NOT VERIFIED beyond one sample page
