# Independent review record

* **Pull request:** #429 (UI slice 7b: journal pilot of the interactive assistant, D-371). This is a re-review after the fixes for `PR-429-review-1.md` (head 1d5372fa).
* **Head SHA reviewed (full 40 characters):** 666ea5606772e46bb0056743be3a34a272c0ce3a
* **Reviewer context:** separate review agent (Claude Opus family, model claude-opus-5-5), NOT the author's context. It is the same reviewer as review 1. The lead asked for an adversarial re-review of the FULL diff, covering real response shapes, the reachability of every explanation, accounting correctness and the L1/L2 fixes. This is a MODEL-BASED review: it claims NO human accounting sign-off and NO native-language editorial sign-off. The content stays `UNREVIEWED`. The bilingual editorial review is separate.
* **Scope read:** the FULL diff `git diff origin/main...666ea560`, which now includes the `main` merge. Focus on the delta since 1d5372fa:
  - `journalAssist.ts` (`fieldFailureCode`, `failureBody`), `guideContent.ts`, `highlight.ts` (modal guard) and `settings.tsx` (clear on any guided-off transition)
  - `journalProcedure.test.ts`, `journalProcedureRuntime.test.ts`, `journalGuide.test.tsx`, `journalAssistEvents.test.tsx`, `e2e-qa/journalGuide.spec.ts` and the slice document
  - Compared against the backend `JournalService.PrepareHeaderAsync`/`ComputeLinesAsync`/`UpdateDraftAsync`/`RequireAsync`/`MapDatabaseRule`, `CompanyConfigurationEndpoints.cs` (`Invalid` returns 400 `{error, fields:[{field, code}]}`) and the api-client `ApiError.details.fields` parser (index.ts lines 1018-1037).
* **Checks run (commands and results):**
  - `session-lock.sh verify-owner --for finish`: OWNER.
  - `npm ci`. `npm run typecheck` (all workspaces + e2e): pass. `@hasm/ui` 317/317, `@hasm/api-client` 107/107, `apps/web npm test` 125 files 2151/2151.
  - Mutation repeated on this head: a `setDescription` inside the description `emit` factory makes all 8 guided-on combinations of the 16-combination byte-identical payload test FAIL. The file was restored and the tree is clean.
  - `npm run build`: pass. `GuidedHost-*.js` 29.73 kB (9.67 kB gzip), `fieldHelp-*.js` 4.15 kB. `node tools/verify/check-qa.js`: OK.
  - `qa:screens e2e-qa/journalGuide.spec.ts`: 12/12. Opened EN 960x600 (explanation), AR 1366x768 (explanation) and EN 1920x1080 (completed):
    - The rejected save shows the form's own field message (`lines[0].accountId: The account is inactive or a group ...`) AND the banner AND the guide explanation. Nothing is hidden or covered.
    - The completed capture now debits 5101 Rent expenses and credits 1101 Cash (125.500 each), consistent with the lesson.
  - `E2E_CHANNEL=chrome npx playwright test`: 227 passed.
  - Unchanged against `origin/main`: `learningAssistantPurity.test.ts`, `test-support/assistantPurity.ts`, `noInteraction.test.ts`. There is no diff under `src/backend`, `tools`, `.github` or `CLAUDE.md`. The backend and tools changes between the two heads come only from the `main` merge.
  - D-371: absent on `origin/main`. #429 is the only open PR.
  - Hosted check runs on 666ea560: 11 succeeded, 8 skipped, none pending or failed.
* **Real response shapes:**
  - A refused draft save is HTTP 400 `{error:"validation_failed", fields:[{field:"lines[0].accountId", code:...}]}`. The api-client maps it to `ApiError(400, "validation_failed", {fields})`. The tests and the QA spec now use exactly this shape.
  - 403 `rate_override_forbidden` and 409 `entry_not_draft` are top-level `Abort` codes.
  - A 412 is detected by status. The test uses the code `precondition_failed` while the server sends `revision_conflict`, but the code is not used for a conflict, so this has no effect.
  - Unknown codes or shapes degrade safely and are tested:
    - an unknown field code gives no explanation;
    - an unsafe field name is skipped;
    - a bare `validation_failed` returns the top-level code, which has no entry;
    - 401, 5xx and network errors return null.
* **Explanation reachability (code -> action -> source):**
  - The 11 client codes come from a save attempt by Enter, or from leaving an amount field (`lineProblem`/`amountErrorKey`). Their meanings were verified in review 1.
  - Draft save -> `PrepareHeaderAsync`: `entryDate.out_of_range` (a year outside 2000-2100 typed in the date input; the client checks only that a value exists) and `lines.too_many`.
  - Draft save -> `ComputeLinesAsync`:
    - `account_not_found`, `account_not_postable` and `currency_not_enabled`: an account or currency changed after the lists loaded;
    - `currency_policy_violation`: line currency against the account policy;
    - `branch_not_found` and `branch_inactive` (header or line);
    - `lines.debit|credit.too_many_decimals`: the client allows 4 decimals, the server allows the currency's minor units (JOD 3);
    - `lines.debit.out_of_range`;
    - `cost_center_not_allocatable`, `cost_center_not_found`, `duplicate_cost_center` and `allocation_sum_mismatch`: the allocation editor.
  - Draft save -> `UpdateDraftAsync`: `entry_not_draft` (409; reachable because a status change does not bump the revision, so another user's submit leaves the editor's revision valid).
  - Draft save -> `ComputeLinesAsync`: `rate_override_forbidden` (403).
  - The trigger-only codes and the bare `validation_failed` were correctly removed. The slice document now states which code appears on which action.
  - No explanation mis-teaches accounting. The new texts on date range, decimals, allocation sum and duplicate cost centre match the service conditions. The step 5 foreign-currency note is correct (`balanceCode` returns `none`).
* **L1/L2 fixes:** `settings.tsx` now clears the bus on every true-to-false transition of `settings.guided`, including the store-version sync path. Locate returns without moving focus while an `aria-modal="true"` dialog that does not contain the target is open; this is tested.
* **Findings:** no Critical, High or Medium finding remains. Review-1 M1 and L1-L5 are FIXED. Two new Lows, recorded with follow-ups:
  - LOW L6 (`guideContent.ts`): several server-side entries are defence-in-depth only. The form's own checks block them before any request, so through the HASM UI they appear only if a client check and the server diverge:
    - `entryDate.required`, `branchId.required`, `lines.required` and `lines.accountId.required`;
    - `must_not_be_negative`, `debit_and_credit` and `amount_required`;
    - `lines.credit.out_of_range`: the service always reports `out_of_range` on the `debit` field.

    They are accurate and harmless, but the slice document's "draft SAVE: the header codes ..." overstates their reachability. Follow-up: mark them defence-in-depth in the document, or drop `lines.credit.out_of_range`.
  - LOW L7 (tests): the 412 fixtures use `precondition_failed`; the real code is `revision_conflict`. Follow-up: align the fixture.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** screen-reader announcements in the Tauri runtime and the local Tauri compile (hosted `desktop-build` succeeded). No real-backend save rejection was run through the guide: the shapes were established from the service, endpoint and client code. Bilingual editorial quality is out of scope (separate review). No human accounting sign-off is claimed. The `verify-head.js` exact-head gate was not run (it is the lead's merge step).
* **Verdict:** approve
