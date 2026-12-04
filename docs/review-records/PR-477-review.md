# Independent review record

* **Pull request:** #477 (Draft, docs-only, branch `docs/migration-wizard-design-pilot`)
* **Head SHA reviewed (full 40 characters):** 03c11c58fa6b9da0221618e67c98fb43cc6374f8
* **Reviewer context:** separate agent (Claude, Opus model family), not the author's context. Prompt (summary): "You are the INDEPENDENT reviewer of PR 477 ... review the FULL diff vs origin/main for scope fidelity to the Revision 5 authorization (design refinement + isolated READ-ONLY pilot only), no invented accounting rules, the zero-writes definition verified against real code, P1/P2/P3 accuracy and safety, owner-reserved T6 and T8 not decided, server-side RBAC/company isolation/audit/licence enforcement, reuse of existing import services, DB-safety rules, vendor neutrality, tracker honesty, docs checks; write the record per TEMPLATE; do not merge."
* **Scope read:** full `git diff origin/main...03c11c58` (`docs/DATA-MIGRATION-WIZARD-DESIGN-PILOT.md` new, 123 lines; `docs/QA/design-enhancement/revision-5-tracker/IMPLEMENTATION-TRACKER.md` one row). Context: `CLAUDE.md`, `docs/review-records/TEMPLATE.md`, `docs/OWNER-DECISION-PACKAGE-DATA-MIGRATION-2026-12-03.md` (scope, T1, T6, T8, T9), tracker section 5, Revision 5 `specification/DESIGN-AND-ARCHITECTURE.md` and `ACCEPTANCE.md` (pilot lines), `src/backend/Hasm.Infrastructure/Imports/ImportService.cs` (UploadAsync, StageAsync, class summary), `ImportService.DryRun.cs` (plan computation), `ImportOptions.cs`, `ImportManagementService.cs`, `src/backend/Hasm.Api/Company/ImportEndpoints.cs`, `PermissionCatalog` import codes.
* **Checks run (commands and results):** `node tools/verify/check-docs.js` -> "Documentation and traceability check passed"; `node tools/verify/check-qa.js` -> "check-qa OK"; `node tools/verify/scan-secrets.js` -> "Secret scan passed (2568 tracked files, 2 documented allowances)"; grep of the diff for competing product names (common accounting/ERP/spreadsheet vendors) -> no hits (only false positives "message", "storage"). Hosted CI not inspected by this reviewer.

## Findings

Severity scale: Critical, High, Medium, Low.

No Critical. No High: the document stays inside the Revision 5 authorization (design + read-only analysis; no financial adapter, posting, history, replay, migration stock movement, overwrite or cutover; terminal states exclude "Applied"; financial categories unselectable; Phase 3.27 untouched), invents no accounting rule, labels T6 and T8 "NOT DECIDED HERE", keeps enforcement server-side, forbids a parallel engine, states 5432/5433 and no-migration-without-approval correctly, and is vendor-neutral.

1. **Medium, section 4 "Fact on main" (zero-writes basis is inaccurate).** The text says "the existing upload stores an encrypted original and writes staged rows, mapping, plan and an immutable event history". In code (`ImportService.UploadAsync`) upload writes the encrypted original to the filesystem store (`EncryptedFileStore`, not a table), one `import_batch` row and the Uploaded history event with its audit event; staged rows are written by `StageAsync` (separate `/stage` call), mapping by `SetMapping`, plan and plan hash by `/dry-run`. The quoted phrase "and nothing else is ever written" is the class summary of the whole framework, not of upload. Fix: list the writes per existing step (upload, stage, mapping, dry run, resolutions) and name the filesystem ciphertext as a write outside the database, so the P1/P2 footprint comparison is exact.
2. **Medium, sections 2 vs 4/3 (internal contradiction: P1 needs a new path).** Section 2 says "the wizard calls the same endpoints a routine import calls ... reused verbatim" and "No second upload path, parser, staging store". P1 (stateless in-memory analysis, nothing stored) cannot be served by any existing endpoint: `POST /imports` always stores ciphertext and a batch row, and the dry-run plan hash (`ImportService.DryRun.cs`) is computed from `batch.RowsHash`, staged rows read from the staging table and the stored mapping. Step 5 "the plan hash the existing dry run would produce" is therefore not obtainable under P1 without a new analysis endpoint and a refactor of the plan computation into a pure function. Fix: state that P1 requires one new read-only endpoint that reuses `ImportFileReader`, the adapter analysis and the plan computation as shared functions (no second parser), or drop the plan-hash claim under P1.
3. **Medium, section 4 P2 (isolation gap).** Under P2 the pilot creates an ordinary import batch for one of the five adapters. Nothing in the document prevents that batch from being mapped, dry-run, submitted, approved and applied through the existing Data Import Center by a user holding `company.imports.submit/approve/apply`, which writes real master records and breaks the pilot's "no destination write" isolation (tracker R5-C3). Marking a batch as pilot-only would itself need a schema change (P3 territory). Fix: state that a P2 batch is indistinguishable from a routine batch and its applying is governed by the existing approved Phase 3.2D flow, outside the pilot; or require that the pilot never creates batches (P1 only) unless a non-applicable marker is separately approved.
4. **Medium, section 5 Licence and section 11 T8 row (non-existent check; "fail-closed" mislabelled).** "The analysis runs on the server-side entitlement check" implies an existing check; the import framework (`Imports/`, `ImportEndpoints.cs`) contains no licence or entitlement check today, so this is new work for R5-C3. Calling "Trial and paid may analyse" the "fail-closed default" adopts the permissive half of the package's T8 recommendation A; it is not fail-closed. Fix: say the import framework has no entitlement check now, that the pilot inherits exactly the routine import's licence behaviour (no new commercial position), and that any Trial-specific gating awaits T8; or make the pilot unavailable until T8 is answered. Either way remove the "fail-closed" label from a permissive default.
5. **Low, section 5 Concurrency.** "rate and processing-time limits from `ImportOptions`": `ImportOptions` has `MaxProcessingSeconds` but no rate limit. Fix wording (rate limiting, if any, is new or comes from the API host).
6. **Low, section 5 Company isolation.** "returns the same denial as not found": `ImportManagementService` returns `forbidden`, never `not found`, for an inaccessible batch (no existence oracle). Align the wording.
7. **Low, tracker R5-C3 note vs document default.** The pre-existing R5-C3 note proposes reusing "the existing staged-upload evidence rules" (P2-like), while the document's default is P1. Not introduced by this PR, but the R5-C2 row could point to section 4 so the two do not read as conflicting.

## Tracker row

Honest: "DESIGN DRAFTED ... Draft PR; NOT merged, NOT independently reviewed" was true at authoring; after this record it should read "independently reviewed (changes requested)" or be updated when the findings are fixed.

* **Blocker or High findings open:** none
* **NOT VERIFIED:** hosted GitHub Actions status on the head; code facts were read, not executed (no tests run, which is correct for a docs-only change); no owner answers to T1 to T12 exist to check against.
* **Verdict:** request changes (fix the four Medium findings per the Per-task rule; Lows fixed or recorded). No Critical or High.

## Delta confirmation (head 2f953016e64863ec94cec152668d05a5089ff64b)

* **Reviewer context:** same independent reviewer agent (Opus family), separate from the author. Prompt (summary): "delta-confirm the fixes of the 7 findings against the real import code, re-scan vendor names, rerun check-docs/check-qa/scan-secrets." This adds to the full-diff review above; it does not replace it.
* **Scope read:** `git diff 6898dca5 2f953016` (one commit, `docs(r5-c2): address PR 477 review (M1-M4, L5-L7)`, design doc + tracker), re-checked against `ImportService.cs` (UploadAsync, StageAsync), `ImportService.DryRun.cs` (mapping update, plan/plan hash from `RowsHash` and stored mapping, resolutions update on staged rows), `ImportOptions.cs`, `ImportManagementService.cs`.
* **Checks run:** `node tools/verify/check-docs.js` passed; `node tools/verify/check-qa.js` OK; `node tools/verify/scan-secrets.js` passed (2569 files, 2 documented allowances); vendor-name grep of the full diff vs `origin/main`: no product names (only the generic word "oracle" in "existence oracle").

| Finding | Status | Evidence |
|---|---|---|
| M1 upload writes | Fixed | Section 4 now lists per-step writes (upload: filesystem ciphertext + batch row + Uploaded event/audit; stage: staged rows; mapping; dry run: analysis, plan, hash; resolutions), matching the code. |
| M2 P1 needs a new path | Fixed | Section 2 states P1 needs ONE new read-only endpoint over the shared reader/adapter/plan functions with its own approved plan; step 5 and section 6 show the plan hash only where a persisted batch exists; P1 explicitly cannot show it. The audit-without-batch-subject point is flagged as to be confirmed, correctly. |
| M3 P2 isolation | Fixed | P2 declared unsafe and disabled; a pilot-only marker is P3 (schema, owner approval). Default: pilot not built until approval. |
| M4 licence | Fixed | States there is no entitlement check today; default is pilot disabled until T8 is answered; no part of the T8 recommendation adopted (Trial analysis no longer asserted). Genuinely fail-closed. |
| L5 rate limit | Fixed | `ImportOptions` has no rate limit, stated. |
| L6 forbidden vs not found | Fixed | Matches `ImportManagementService`. |
| L7 tracker | Fixed | R5-C2 row records the review and that section 4 supersedes the R5-C3 staged-upload proposal; R5-C3 note no longer proposes P2. |

New finding:
- **Low, section 11 T10 row** still reads "P2 uses existing defaults" although P2 is now disabled (section 7 is already conditional on an approved P2/P3). Wording only; follow-up: align on the next edit. Not blocking.

* **Blocker or High findings open:** none. Medium open: none.
* **NOT VERIFIED:** hosted CI on 2f953016 or on the head that carries this record (not inspected by this reviewer).
* **Verdict (delta):** approve. All 7 findings are fixed. One new Low is recorded above.
