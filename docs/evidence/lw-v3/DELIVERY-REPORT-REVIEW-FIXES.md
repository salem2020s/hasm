# LW-V3 consolidated delivery report: review-fix pass

Base: `d4813953c` (previous FINAL). Code HEAD at the time of writing: `6be996cc72dac9751ef9d18ee0ea3e15aa9cc649` (the commit adding this report follows it; use `git log -1` for the final SHA).
No parent was reclassified wholesale; only T-LNX-003, T-PRT-002, T-UI-* and T-CASH-006 rows/evidence were touched.

## New commits since d4813953c (oldest first)
| SHA | Subject |
|---|---|
| 8733cd211 | Health smoke hardening + negative tests. Also carries the first review-fix files (the earlier commit attempt had nothing staged): synthetic secret-scan fixtures, build-package backslash refusal, extra manifest tests, RecurringScheduler null-element fix + 2 tests |
| 76a35805b | INSTALL runbook (root-owned extraction, TOCTOU), evidence reconciliation |
| 9fe4a3978 | EntityFilter bounds (50 options / 50 selections) + 2 tests |
| 34005107b | Operations guides EN/AR reconciled |
| d98925884 | STATE reflects the pass |
| dd455d53c | Record package suite 44/0 |
| 724aefa2c | Health smoke refuses an explicit empty URL (owner run found 38/39) |
| 9c7c096b4, 761b5a27d | Record health-smoke 38/39 then 39/0 |
| 21e211f8b | Fragment credential-assignment patterns so scan-secrets no longer flags test-linux-package.sh:22 (scanner untouched) |
| c3eb326ac, d8546b86e | Record scan-secrets exit 0 and package suite rerun 44/0 |
| 6be996cc7 | L-9 fix (below) |

## Test results (actual output seen)
| Check | Result | Who ran it |
|---|---|---|
| `node tools/verify/scan-secrets.js` | exit 0, "Secret scan passed (6105 tracked files, 2 documented allowances)"; scanner not modified | owner |
| `bash scripts/linux/tests/test-linux-package.sh` | passed=44 failed=0, before and after the pattern fragmenting | owner |
| `bash scripts/linux/tests/V3-health-smoke-test.sh` | run 1 passed=38 failed=1 (empty URL defect, fixed); run 2 passed=39 failed=0. Loopback stub server only; NOT native validation | owner |
| RecurringSchedulerTests | 17 passed, 0 failed (15 + 2 new) | Local |
| V3BankReopenWorkflowResidualTests | 7 passed, 0 failed; `FullyQualifiedName~Reopen` filter 40 passed, 0 failed | Local |
| Web `npm run test` | 3020 passed / 3 failed (messages.test, errorCodes x2); api-client 118/118; ui 445/445. The 3 failures are NOT proven pre-existing: baseline comparison pending | Local |
| Web typecheck | clean | Local |

## Review findings
Resolved:
- Secret-scan false positives (test-linux-package.sh): synthetic/fragmented fixtures; scanner and assertions preserved. Verified by owner scan + 44/0.
- Backslash package filenames: refused at build time (installer already refused). NOT behaviourally tested (needs `dotnet publish`): syntax check and code review only.
- Traversal and duplicate-manifest tests: 4 new refusal cases (duplicate of a real file, bare `..`, embedded `..`, absolute path), pass.
- INSTALL runbook root-owned extraction / TOCTOU: corrected.
- Evidence and operations-guide statements: reconciled (smoke is stub-only evidence; web-failure attribution marked unproven). The Arabic text is an unreviewed machine draft.
- RecurringScheduler.SweepAsync null element: reported Failed (Guid.Empty), others still run. Starvation: examined, no change; the approved contract has the caller re-offer Deferred templates and no durable cursor exists (no policy invented).
- Unbounded EntityFilter: client-side bounds, 50/50. The number is a Local choice from the documented lookup default limit, not a contract value; Cloud to confirm.
- V3-health-smoke.sh: exact JSON status, strict URL parsing, curl exit-code handling, proxy/curlrc isolation, no redirects; 39 checks pass.
- L-9 (V3BankReopenWorkflowResidualTests): was NOT resolved. `Evidence()` used `Guid.NewGuid()` for BankAccountId, so each seal differed and the NotEqual assertions passed regardless of the variable. Now a fixed BankAccountId, an equal-inputs control, Voided-only and difference-only seals compared against the baseline and against each other, and a different difference value. 7/7 pass. (Not shown to fail on the old fixture; the old assertions could not fail for the intended reason.)

## Remaining genuine dependencies
- N-5: native Linux host validation (T-LNX-001/002/003), real TLS edge.
- Cloud: web catalog/error-code registration (3 web failures, 5 lwb1.entity.* keys, a Cloud-registered key for a "selection limit reached" message), baseline comparison, entity lookup adapters (N-4), lease table/scheduler persistence, shared registration.
- `AllocationEndpointsInertTests.cs` untouched until the Cloud version is imported (N-7); new E2E paths await the owner allowlist update (N-10).
- Human Arabic review, screenshots, independent accounting/security sign-off.
- Other parents stay BLOCKED / BLOCKED-PARTIAL on N-1..N-13 as recorded in STATE.md and NEEDS.md.
