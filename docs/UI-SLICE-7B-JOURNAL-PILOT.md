# UI slice 7b: journal pilot of the interactive assistant

Decision record: D-371 (`docs/DECISIONS.md`). Baseline: the Codex "HASM Revision 3 Final" package (`ASSISTANT-CONTRACT.txt`, `INTERACTIVE-EDITORIAL-STANDARD.txt`, `GUIDE-STANDARD.txt`, `FINAL-REVIEW.txt`, the journal rows of `ASSISTANCE-FINDINGS.csv` and `SOURCE-CONTENT-REGISTER.csv`, `assistant.js`, the screenshots), reimplemented on the HASM architecture (no prototype code copied; the package was read as untrusted data and none of its scripts was run). Builds on slice 7a-1 (`docs/UI-SLICE-7A1-ASSISTANT-ENGINE.md`) and slice 6a (`docs/UI-SLICE-6A-LEARNING-PREFERENCES.md`). Scope: the journal only, one procedure family. No backend, no migration, no accounting change. Status: implemented, NOT MERGED.

**CONTENT STATUS: UNREVIEWED.** Every text added here (the procedure, the validation explanations, the field help, the revised journal lesson) has had NO human accounting review and NO native-language editorial review. The reviewer fields (`accountingReviewer`, `editorialReviewer`, `reviewedOn`) are EMPTY placeholders marked `UNREVIEWED` in `guideContent.ts`, `fieldHelp.ts` and the journal lesson, and the panel itself says so. A reviewer's name is never to be invented. An independent accounting-aware review AND a bilingual editorial review are required before the content is relied on, and a change of the journal fields, statuses or validation codes reopens it (INTERACTIVE-EDITORIAL-STANDARD section 6).

## What exists now
With "Interactive guided assistance" on, the Learning panel offers a Start button on an editable journal draft. The user does every action in the form; the guide highlights the control, shows "Step x of y" and verifies each step only from a typed event the journal form publishes after its own validation or the API's confirmed answer.

| File (all under `apps/web/src`) | Role |
|---|---|
| `journalAssist.ts` | The form's publishing side: `useJournalAssist` (registers the open document, `emit(factory)`, context and balance events), the stable client codes, `failureBody` (server error code of a refused save, revision conflict). Imports only `learning/assistant/events`. |
| `pages/Journal.tsx` | Hooks only: `emit` calls on date change, description blur, account selection, amount blur, save; `data-tour` anchors and `data-field-help` ids. No change to a value, payload, validation, timer or focus. |
| `learning/assistant/events.ts` | Adds the open-document registry (`assistantDocuments`, a read-only projection getter) and `bus.onClear`. |
| `learning/assistant/journalProcedure.ts`, `procedures.ts` | The journal procedure as data for the 7a-1 engine. |
| `learning/assistant/guideContent.ts` | Bilingual step text, known validation explanations, end-reason texts, content version metadata (`UNREVIEWED`). |
| `learning/assistant/GuidedHost.tsx` | The lazy host and panel UI (the same chunk as before; about 26 kB, 9 kB gzip). |
| `learning/fieldHelp.ts` (+ `registry.ts` `FIELD_HELP_PAGE_IDS`) | Field-level help content, its own lazy module requested on the first focus while Field-level help is on (about 4 kB). |
| `learning/pages/journal.ts` | Lesson v3: JOD example with exact decimals, البيان / سطور القيد wording, review record `UNREVIEWED`. |
| `learning/settings.tsx` | Switching guided assistance off, and the shell going away (sign-out, company switch), call `assistantBus.clear()`. |
| `messages.guided.ts`, `app.css` | Interface strings (AR/EN) and the guide styles (tokens, logical properties); `[data-assist-target]` is an outline only. |

### Events published by the journal form
| Event | Target / code | When |
|---|---|---|
| `fieldCommitted` | `journal.date` | the date input changes to a non-empty value |
| `fieldCommitted` | `journal.description`, code `filled` or `empty` | the optional field is LEFT (an empty description is a deliberate blank, not a skip) |
| `fieldCommitted` | `journal.line-account` | an account is chosen on any line |
| `fieldCommitted` / `validationRejected` | `journal.line-amount`, code `debit` or `credit` / `amount_*` | an amount field is left: a readable positive amount, or the form's own refusal |
| `fieldCommitted` | `journal.difference`, code `balanced` or `unbalanced` | the display verdict of the totals changes after a user edit (single base-currency case, as the difference chip; the server alone decides balance) |
| `validationRejected` | `journal.save-draft`, the form's code (`date_missing`, `lines_min_two`, `line_account_missing`, ...) | the form refuses to send |
| `validationRejected` | `journal.save-draft`, the SERVER error code (4xx other than 401 and 412) | the API refused the save |
| `revisionConflict` | server code | the API answered 412 |
| `draftSaveSucceeded` | request id, status, NEW revision | only after the API success |
| `contextChanged` | status, revision | the entry's status or revision changed (reload, submit) |

Identity of every event: company, document (the entry id, or `draft-<n>` for an unsaved entry), status, revision, request id. Events never carry a typed amount, the description text, an account, or personal data (test: the serialized events of a full flow contain none of them). `publish` takes a factory: with no subscriber for that document nothing is constructed (test: 0 factories run through a complete flow). A click on Save, a focus change or the absence of an error is never an event.

### The procedure (six steps, draft only)
1. Set the entry date, 2. Write the description (البيان, optional), 3. Choose an account on an entry line (سطور القيد), 4. Enter a positive amount on one side, 5. Compare debits with credits (verified only by a `balanced` verdict), 6. Save the draft (verified only by `draftSaveSucceeded` with a request id).
- A step completes only from the matching event of the same document. A rejected save never advances: the step stays and shows the explanation. Wrong-document, duplicate, stale and unrelated events are inert (7a-1 engine, re-tested with the real procedure). A status other than draft ends it; a revision conflict ends it with a plain explanation and Restart is offered.
- Skipping any step ends as completed-with-skips, distinct from verified completion. An unbalanced draft is therefore saved by skipping step 5.
- Pause keeps the step and observes nothing; closing, folding or hiding the panel (View menu, Focus Mode, the Information tab) pauses it and reopening shows the same step. Dismiss ends it for that entry. Restart resets only the guidance cursor. Closing the entry ends it. Switching the choice off (by the user or by a preference sync), sign-out and a company switch end every procedure, paused ones too.
- Locate moves keyboard focus to the highlighted control only when the user presses it, and does nothing while a modal dialog is open; Escape inside the guide pauses; the primary control keeps its place (Start, Pause, Resume, Restart), so keyboard focus is not lost.

### Explanations of known validation outcomes
`JOURNAL_EXPLANATIONS` pairs 11 client codes (the form's own checks) and 25 server-side codes with a plain bilingual meaning and correction. It is shown in the guide IN ADDITION to the form's own operational message and field messages (unchanged, always shown); an unknown code gets no entry.
Real response shapes (read from `JournalService.PrepareHeaderAsync` and `ComputeLinesAsync`): a refused draft save is HTTP 400 `validation_failed` with `fields: [{ field: "lines[0].accountId", code: "account_not_postable" }]`. The event code is the FIRST field code; for codes whose meaning depends on the field (`required`, `out_of_range`, `too_many`, `too_many_decimals`) it is `<field>.<code>` without the line index (for example `lines.accountId.required`). Top-level codes on a save: 403 `rate_override_forbidden`, 409 `entry_not_draft`, 412 revision conflict.
Which code can appear on which action: draft SAVE: the header codes (`entryDate.*`, `branchId.required`, `lines.*`), line codes (account, currency, branch, amount, cost center) as field codes, plus the two top-level codes above. SUBMIT, APPROVE, POST (outside this procedure): the database-trigger codes `entry_needs_two_lines`, `base_currency_mismatch`, `cost_center_required`, `cost_center_not_eligible` and the trigger variants of the line codes arrive as top-level codes; they have NO explanation here because the guide never reaches those actions (they were removed rather than left unreachable). A bare `validation_failed` without a known field code gets no explanation.

### Field-level help
Eight journal fields (date, branch, البيان, line account, line description, debit, credit, Save draft) have bilingual help shown in the panel on focus while Field-level help is on, independent of the other choices. Nothing is read from or written to the field.

## No mutation
The 7a-1 purity scanner and the runtime no-interaction test are unchanged and green; `journalProcedureRuntime.test.ts` repeats the runtime test with the real procedure (no click, submit, dispatch or input event reaches the host controls; values and focus untouched; every mark and subscription released). The form imports only `learning/assistant/events`; the host imports nothing that can reach the API client.

## Gap list against the package, and deviations
- **Steps:** the package journal flow has four steps (date, account, amount, commit); the owner scope adds description and balance check, so there are six. The package's amount step accepted any "changed" event; here it needs a readable POSITIVE amount committed on one side.
- **Highlight, no popover:** the package highlights with a dashed outline and a Locate button in the panel. Same here (outline mark only, no overlay, so there is no pointer event to forward). The first line's cells carry the anchors; an equivalent valid line on another row also satisfies the step.
- **Steps verify actions taken after Start.** A field already filled before Start does not complete its step (that needs the context-snapshot predicates of the contract, item 2, not built); the user can Skip or edit the field. Recorded as a follow-up.
- **Skip of the balance step** is the way to save an unbalanced draft; the outcome is then completed-with-skips. The balance verdict is published only when all lines use the base currency (as the difference chip); for a foreign-currency entry the step cannot be verified, so it must be skipped (the step text says so).
- **Restart offers no read-only inspection** (the package offers it after account creation and posting): the journal pilot ends at a saved draft, which has nothing to inspect.
- **Result after the first save:** a new entry reopens under its real id after the save. The verified result stays readable in the panel; Start is offered again for the saved entry.
- **Lesson example currency:** SYP became JOD with three decimals (the package's currency); the effect text now states the cash movement (2,000.000 to 1,500.000) and a details paragraph the 0.125 variant (2,000.000 - 0.125 = 1,999.875), verified with BigInt arithmetic in tests.
- **Slice 6b:** the roadmap lists 6b (educational content) as a dependency of 7b; 6b is not on `main`. Only the journal content needed by 7b was written here; no other page was touched.
- **Field help** exists for the journal only; other pages keep "no field on this page has help yet". The removed 7a-1 sentence "none is available on this page yet" is replaced by the host's own state messages.
- **Not verified here:** screen-reader announcements in the Tauri runtime (manual acceptance task of the package); a real-backend run (see Tests).
- **Known engine behaviour kept:** a published event without a revision is not stale-checked (7a-1 rule); the host shows at most one session per browser tab.

## Tests
New: `journalAssistEvents.test.tsx` (events and identity, privacy, no factory without subscribers, server code, 412, new revision, read-only projection, and the full flow under all 16 preference combinations with a byte-identical request payload and the same validation text; with guided on the guide is started), `journalGuide.test.tsx` (offer, EN LTR and AR RTL rendering, happy path through the real form, rejected save, unknown code, revision conflict and restart, completed-with-skips, wrong-document events, pause/resume, restart/dismiss, Escape and Locate, closing the entry, hiding and reopening the panel, input/selection/focus preservation, mark-only highlight, keyboard and live-region accessibility), `learning/assistant/journalProcedure.test.ts` (the real procedure through the reducer, explanations, terminology, content hygiene, UNREVIEWED metadata, exact decimals, field-help binding to the screen), `journalProcedureRuntime.test.ts` (no interaction), `journalAssistLatency.test.tsx` (100-line journal: no event built while typing, bounded work with a running guide), `journalFieldHelp.test.tsx`, `learningFieldHelpLazyOff/On.test.tsx` (the field-help bundle and guided chunk are requested only when their choice is on). Existing tests updated for the intended changes: `learningCombinations` (the journal date now has help text) and `tours.screens` (four more anchors).
Visual QA: `e2e-qa/journalGuide.spec.ts` captures the offer, the running step with the highlighted editable control, the paused state, the verified completion and the refused-save explanation in Arabic RTL and English LTR at 1920x1080, 1366x768 and 960x600 (30 screenshots under `src/frontend/qa-artifacts`, git-ignored). They were opened and inspected against the package assistant screenshots: the guide stays in the side panel, never covers fields, totals or the Save bar, the highlighted account control stays editable, text wraps at the 320 px region width and mirrors in RTL, and the region body scrolls at 960x600.
