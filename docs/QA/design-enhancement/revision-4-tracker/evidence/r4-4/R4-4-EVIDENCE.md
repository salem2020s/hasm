# R4-4 evidence: guided Locate reveals the owning tab first (tracker rows R4-F08, R4-4)

Branch `feature/r4-4-locate-reveals-tab` (from `origin/main` 0776b177). Measured or observed in this session only; nothing here is an approved visual baseline.

## What was built
- `learning/assistant/events.ts`: `LocateRoute` (owning tab, optional disclosure path, optional `permitted` / `available` predicates) and `LocateSupport` (routes + synchronous `reveal`); `OpenDocument.locate` is optional and copied by the registry.
- `learning/assistant/highlight.ts`: `locateTarget(id, doc)` returns `located | unauthorized | unavailable`: permission, availability, modal ownership, editor reveal, then the existing `focusTarget`. `focusTarget` is unchanged.
- `GuidedHost.tsx`: Locate calls `locateTarget`; a refusal shows a localized `role=status` note (`guide.locate_unauthorized`, `guide.locate_unavailable`, AR and EN) that clears when the step or phase changes. Pause/resume, steps and the 16 learning-setting combinations are untouched (existing suites pass).
- `pages/CashAccounts.tsx`: first target `cash.bank-name` (bank name, "Bank details" tab, bank kind only); the form registers its record with `locate` (reveal = `flushSync(setTab)`), no CSS, no change to draft, validation, Save or revision.
- `learning/tours/targets.ts`: `CROSS_TAB_TARGETS`. `procedures.ts`: a one-step cash procedure compiled in only when `VITE_E2E_LOCATE=1` (set in `playwright.qa.config.ts`); verified absent from a normal production bundle (`grep` of `apps/web/dist`: 0 files).

## Limits
- No production procedure points at `cash.bank-name` yet, so Locate across tabs is not reachable from product UI until a reviewed guide uses it. The screenshots use the test-build procedure, so the guide panel shows the journal pilot title and no step text; that is a test artefact, not product content.
- The disclosure path is part of the contract and unit-tested; no production editor has a collapsed section on a target yet.

## Tests actually run (this worktree)
- `npm test` in `src/frontend`: web 134 files / 2260 tests passed; ui 19 / 329; api-client 3 / 108.
- New: `learning/assistant/locate.test.ts` (9: reveal then focus, disclosure order, unauthorized/unavailable reveal nothing, missing/hidden without route, visible target unchanged, modal ownership, no click/dispatch/value change, throwing reveal isolated, cash anchor carries `data-tour` and maps to the `bank` tab, checked in the screen source) and `cashAccountsLocate.test.tsx` (5 on the real screen, real Tabs, real GuidedHost: AR RTL and EN LTR reveal + focus with typed input kept and no write; keyboard Enter and Space; bank tab removed after Start gives the localized explanation in both locales, focus stays on Locate).
- Mutation checks (each made the new tests fail, then reverted): no reveal call (6 fail), host ignores the document (4), no permission check (1), no availability check (1), editor declares no routes (5), no modal guard (1).
- `npm run typecheck` (web, api-client, ui, e2e): 0 errors. `npm run build`: built. `node tools/verify/check-qa.js`: OK.
- Playwright: whole smoke suite `npx playwright test` 227 passed (Chrome); `e2e-qa/guidedLocate.spec.ts` 6 passed (AR/EN x 1920x1080, 1366x768, 960x600: keyboard Enter on Locate, Bank details selected, bank name focused and in viewport, typed Details input survives, no non-GET request to `/cash-accounts`); `journalGuide`, `errorTargets`, `tabStrip` specs 35 passed.

## Screenshots (opened and inspected)
`ar-1920x1080.png`, `en-1920x1080.png`, `ar-1366x768.png`, `en-1366x768.png`, `ar-960x600.png`, `en-960x600.png` (full viewport). Observed in all six: Bank details tab selected, Details tab shows its unsaved dot (the typed input), bank name has the focus ring and is inside the viewport (near the lower edge at 960x600), Locate and the learning panel visible, RTL mirrored, identity (kind, code) and Save/Close present (below the fold at 1366x768 and 960x600, reachable by scrolling).
