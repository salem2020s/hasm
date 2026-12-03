# Independent review record

* **Pull request:** #429 (UI slice 7b: journal pilot of the interactive assistant, D-371)
* **Head SHA reviewed (full 40 characters):** 1d5372fa75d145666a5a1acdfb4124d28876667f
* **Reviewer context:** separate review agent (Claude Opus family, model claude-opus-5-5), NOT the author's context. The lead asked for an independent adversarial code review AND an accounting-correctness review of the content. This is a MODEL-BASED review: it claims NO human accounting sign-off and NO native-language editorial sign-off. The content stays `UNREVIEWED`. The bilingual editorial review is separate and follows.
* **Scope read:** the FULL diff `git diff origin/main...1d5372fa` (35 files, +1853/-55). Read in full: `journalAssist.ts`, the `pages/Journal.tsx` hooks, `components.tsx`, `learning/assistant/{events,GuidedHost,guideContent,journalProcedure,procedures,highlight,engine}.ts(x)`, `learning/{AssistancePanel,settings,fieldHelp,registry,types}.ts(x)`, `learning/pages/journal.ts`, `learning/tours/targets.ts`, `messages.guided.ts`, `messages.learningprefs.ts`, every new test, the two changed existing tests, `e2e-qa/journalGuide.spec.ts`, `docs/UI-SLICE-7B-JOURNAL-PILOT.md` and D-371. Also read: the 7a-1 engine `procedure.ts`, `noInteraction.test.ts`, `learningAssistantPurity.test.ts`, `ledgerCommon.tsx useRunner`, the backend `JournalService.cs` (`PrepareHeaderAsync`, `ComputeLinesAsync`, `UpdateDraftAsync`, `MapDatabaseRule`), migrations 0008/0009 (the submit/post trigger `f_ba4c6a0d` and `f_03f44dbc`), `CompanyConfigurationEndpoints.cs` (Invalid maps to 400). Codex package (read-only, untrusted, no script run): `ASSISTANT-CONTRACT.txt`, `GUIDE-STANDARD.txt`, `INTERACTIVE-EDITORIAL-STANDARD.txt`, `FINAL-REVIEW.txt`.
* **Checks run (commands and results):**
  - `bash scripts/session/session-lock.sh verify-owner ... --for finish`: OWNER.
  - `npm run typecheck` (all workspaces + e2e): pass. `@hasm/ui` 315/315. `@hasm/api-client` 107/107. `apps/web npm test`: 123 files, 2139/2139.
  - Mutation: in `Journal.tsx` the description-blur `emit` factory was made to call `setDescription("mutated")`. The 16-combination test then FAILED in all 8 guided-on combinations (byte-identical payload broken). File restored and the worktree is clean. The test therefore catches a hook that changes state.
  - `npm run build`: pass. Lazy `GuidedHost-*.js` is 25.85 kB (9.01 kB gzip) and `fieldHelp-*.js` 4.15 kB. Procedure, step and explanation text is only in those chunks. Only the catalog's interface strings (`guide.*`) are in the entry chunk.
  - `node tools/verify/check-qa.js`: OK.
  - `qa:screens` `e2e-qa/journalGuide.spec.ts` (QA_CHROMIUM_PATH=google-chrome, port 4173 free): 12/12 passed, 30 screenshots. Opened and inspected EN/AR at 960x600, 1366x768 and 1920x1080 (step-account, explanation, completed). The guide stays in the side panel and covers no field, total or Save bar. The highlighted account combobox is outlined and stays editable. RTL mirrors correctly. At 960x600 the panel body scrolls.
  - Reviewer-only spec (temporary, deleted, not committed): calculator docked plus guide at step 5, EN/AR, 960x600 and 1366x768. No horizontal page scroll. The guide covers nothing. The highlighted Difference row starts under the slice-3a sticky Save bar (an existing layout, not the guide). Pressing Locate scrolls it into view (elementFromPoint hits `jrn-metrics`).
  - `E2E_CHANNEL=chrome npx playwright test`: 227 passed.
  - Diffs: `learningAssistantPurity.test.ts`, `test-support/assistantPurity.ts`, `noInteraction.test.ts`, `review.test.ts`, `events.test.ts`, `session.test.ts` and `procedure.test.ts` are UNCHANGED. No change under `src/backend`, `tools`, `.github` or `CLAUDE.md`.
  - D-371: absent on `origin/main` (ends at D-370) and on the only other open PR head (#428, 0b9f9777, ends at D-370). No 5g PR or remote branch exists yet. The local 5g worktree has no D-371.
  - Hosted check runs on 1d5372fa (REST): every non-skipped job succeeded, including `e2e-fullstack`.
* **Adversarial results (no defect):**
  - The publisher is factory-based (`publish` returns before `build` when no subscriber exists for that document). A test with assistance off proves that 0 factories run through a full flow. `emit` never reads guidance state.
  - The save path catches and re-throws, so error handling is unchanged. `draftSaveSucceeded` is emitted only after the API resolves, with the server's status and the NEW revision (it overrides `live.current`).
  - A rejected save gives `validationRejected`, which keeps the step. A 412 gives `revisionConflict`, which ends the procedure. `useRunner` reloads on a 412, so the END_TEXT "latest version was loaded" is true. A 401, 5xx or network error emits nothing.
  - Events from the wrong document, duplicates and stale events are inert (7a-1 reducer).
  - Events carry no amount, description text, account id or PII. Only the codes `debit`/`credit`, `filled`/`empty` and `balanced`/`unbalanced` are sent.
  - Pause, resume, skip, restart and dismiss work. Escape pauses only inside the guide (`stopPropagation` is scoped to the guide container). Unmounting or hiding the panel pauses.
  - Locate changes only focus and scroll, which the contract (item 5) allows.
  - Changed existing tests: `learningCombinations` now asserts the real lazy help text instead of the 6a placeholder (stronger). `tours.screens` extends an exact-equality anchor list by the four ASSIST_TARGETS (still exact). Neither is weakened.
  - 100-line journal: `journalAssistLatency.test.tsx` passes. `balanceCode` reuses the memoised totals. Teardown: `onClear`, registry unregister and the provider-unmount `clear()`.
* **Accounting content verified:**
  - Lesson v3: rent 500.000 JOD Dr Rent expense / Cr Cash on hand. Cash goes 2,000.000 to 1,500.000. In the 0.125 variant 2,000.000 - 0.125 = 1,999.875, balanced only with 0.125 on both sides. All correct. Exact decimals and no rounding match `amt.err.precision` and the server's `too_many_decimals` refusal.
  - Debit/credit semantics are correct: debit increases the expense, credit decreases cash, and an amount sits on one side only, always positive.
  - Balance wording is correct: an unbalanced draft may be saved (true: the balance check `f_ba4c6a0d` runs only on transition to status 2/3/4), and submission requires debits = credits.
  - Draft, submission, approval and posting are kept distinct. The posted-immutable, reversal-not-deletion and closed-period statements are unchanged.
  - Field help (8 entries) is consistent with the screen. A line branch select appears only with more than one branch.
  - 11 form codes, checked against `lineProblem`, `amountErrorKey` and the `save()` guard: `date_missing`, `branch_missing`, `lines_min_two`, `line_account_missing`, `line_side_invalid` (see L4), `amount_not_positive`, `amount_negative`, `amount_grouping`, `amount_too_precise`, `amount_too_large` and `amount_invalid` all match.
  - 12 server codes, checked against the emitter and condition. Each MEANING matches its code:
    - `entry_needs_two_lines`, `base_currency_mismatch`, `cost_center_required` and `cost_center_not_eligible` come only from `MapDatabaseRule` (database trigger).
    - `account_not_postable` (Group or inactive), `currency_not_enabled`, `currency_policy_violation` (policy 1 base-only, policy 3 specific), `branch_inactive` and `cost_center_not_allocatable` (group or inactive centre) come from the service field errors and the trigger.
    - `rate_override_forbidden` is a 403 for a rate override without the permission.
    - `entry_not_draft` is a 409 when the status is not Draft.
    - `validation_failed`: see M1.
  - No explanation mis-teaches accounting.
* **Findings:** 1 Medium (M1), 5 Low (L1-L5), 1 language note; no Critical or High.
  - MEDIUM M1 (`journalAssist.ts failureBody`, `guideContent.ts JOURNAL_EXPLANATIONS`, tests): most server explanations can never appear when a draft is saved, and the evidence uses a response shape the API does not produce.
    - Explanations are keyed on the TOP-LEVEL `ApiError.code`. On a draft save, the service reports line and header problems as HTTP 400 `validation_failed` with the specific code in `fields[]` (`ComputeLinesAsync` and `PrepareHeaderAsync`). Examples: `account_not_postable`, `currency_not_enabled`, `currency_policy_violation`, `branch_inactive` and `cost_center_not_allocatable`.
    - The database-mapped top-level codes are raised only by the status-transition triggers (submit, approve or post; 0008 lines 641/649 and 0009 `f_03f44dbc`), never by a draft save. Codes affected: `entry_needs_two_lines`, `base_currency_mismatch`, `cost_center_required`, `cost_center_not_eligible`, plus the trigger variants of the five codes above.
    - So 9 of the 12 "answers of the journal API when a draft is saved" cannot appear in the save step.
    - `journalGuide.test.tsx`, `journalAssistEvents.test.tsx` and the QA spec mock a top-level 422 `account_not_postable`, which the real API does not return for a save.
    - The `validation_failed` meaning ("refused one or more values in the entry lines") is also inaccurate: it covers header fields as well (`entryDate` required or out of range, `branchId` not found or inactive, `lines` too many).
    - Fix: for `validation_failed`, publish the first `details.fields[].code` (a stable code, no value) or key the explanation on it. Reword `validation_failed`. Relabel or drop the trigger-only codes from the "draft save" set. Switch the tests to the real 400 shape.
    - No accounting statement is wrong, so this is not an accounting defect, but the feature does not do what the slice document claims.
  - LOW L1 (`learning/settings.tsx`): `assistantBus.clear()` runs only in `set()` and on provider unmount. When a preference-store sync (the `version` effect) turns guided off, a paused session is not ended, and it can reappear when guided is turned back on. Follow-up: clear when `settings.guided` goes from true to false in any path.
  - LOW L2 (`highlight.ts focusTarget`): Locate does not check modal ownership (ASSISTANT-CONTRACT: "Locate ... must respect modal ownership"). Follow-up: no-op while an `aria-modal` dialog is open.
  - LOW L3 (`e2e-qa/journalGuide.spec.ts`): the "office rent" visual evidence debits Cash and credits Sales, which contradicts the guide's own rent example. The completed capture shows mock base totals of 125.500 next to lines of 1,999.875. Follow-up: use an expense account from the mock chart, or neutral wording.
  - LOW L4 (`line_side_invalid`): the code is also emitted for a line with no amount at all. The correction "leave one of the two fields empty and enter the amount in the other" fits only the both-sides case.
  - LOW L5: the balance step can verify only in the single base-currency case (`balanceCode` returns `none` otherwise), so a foreign-currency entry must skip it. The slice document mentions the single-currency case but not this consequence. Also, the 16-combination test carries an unused `validations` field.
  - Language (for the separate editorial review): the lesson says "Rent expenses" (plural, existing text) while the guide and field help say "Rent expense".
* **Blocker or High findings open:** none
* **NOT VERIFIED:** screen-reader announcements in the Tauri runtime and the local Tauri compile (hosted `desktop-build` succeeded). No real-backend save rejection was exercised through the guide: M1 was established by reading the service and the triggers. The bilingual editorial quality is out of scope (separate review). No human accounting sign-off is claimed. The `verify-head.js` exact-head gate was not run (it is the lead's merge step).
* **Verdict:** request changes
