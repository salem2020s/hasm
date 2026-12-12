# UI consolidated takeover (Claude, branch claude/ui-consolidated-takeover)

Merges `codex/ui-modernization-followups` (PR 751: L7, R5-B4 modal wizard, R5-B7) and `codex/nc-d1-frontend` (NC-S5/S6, D1) because Codex's later fixes never reached a remote branch; only what the two review records require was redone. Codex branches were not touched. D9/D10 `approvalRequestId` UI is deliberately NOT included (not authorized).

## Merge decisions
- `Imports.tsx`: PR 751 wizard stages kept AND the NC document-link behaviour kept (`useDocumentRoute` open id, `linked.base` on close, neutral unavailable page for a refused linked batch). `COORDINATION.md`: both rows kept. `e2e-005`: auto-merged.
- Regression found while merging: the wizard lost the "a followed link re-selects the permitted adapter" behaviour (importDeepLinks test); restored in UploadCard and the wizard now opens for a followed adapter link.

## Review findings fixed (PR-751-review-2, NC-D1-frontend-review)
- 7 failing unit tests (fileMenu x2, importDeepLinks x3, inventoryImport x2): the upload stage lives in the New import wizard; tests open it first (same pattern as imports.test.tsx); every assertion kept (the "starts no upload" test now clicks Continue to reach the upload button and still asserts it is disabled).
- H-1: statusBar pin measures timers after the shell is up (the Notification Center owns its own 60 s visible-only poll; the bar must still add none); noHardcodedText false positive removed by restructuring the JSX (no strings moved: there were none); workbookTabRegister adds detail/groups/warehouses/items (total 60 -> 64, original-rows formula adjusted); pilot.test route-gate pin follows the new linked-document fallback while still pinning the exact gate expression.
- H-2: the bell sits in the first (company name) row of the phone header, absolutely positioned at the inline end, taking no width from the menu row; mobile-header spec 73/73 (was 6 failing). Count is a badge on the icon corner.
- L-1: Mark all seen uses the newest server item time (approvals / my requests, newest first), never earlier than the stored one, rounded up to the next second; no browser clock. The e2e-qa pin was updated to that value (intent: not the browser clock).
- L-2: company chooser appends "+" for truncation too, when the server supplies `truncated`. NOT VERIFIED server side: the backend `/me/inbox/companies` does not currently send `truncated` per company (no backend change in this task); the client is tolerant.
- Lows of review 2: 960x600 stage heading: scroll-padding and scroll-margin added to the wizard body; the default stage view shows the heading whole; after interaction scrolling (sample checkbox) the body still scrolls its first heading partly under the fixed stage header, which is ordinary body scroll. Red Cancel operation and the missing Revision 5 zip are documented in the ui-modernization-followups README.

## Validation executed (this worktree, local fonts/browser: Chromium 1243 linked as 1194 through scratch)
- typecheck incl. e2e: pass. Production build: pass. `node tools/verify/check-qa.js`: OK.
- `npm test` all workspaces: web 170 files / 2865 tests, api-client 4 / 118, ui 26 / 442: all pass.
- Full default Playwright suite (`npx playwright test --trace off`, incl. mobile-header 73/73, e2e-015 notification spec): 339 passed.
- QA specs importMapping, importDeepLinks, calculatorUnified, notificationCenter: 68 passed.
- `scripts/ops/local-ci.sh --only ui-geometry`: PASS.
- NOT run: real-backend e2e-fullstack (no PostgreSQL), native Windows/Tauri, hosted CI, manual screen reader. Hosted fonts differ from local.

## Screenshots opened and inspected by me (this folder; AR and EN)
- en-960x600 / ar-1920x1080 import mapping default (stage header, progress, footer with Save and close / Cancel operation at inline start, Back/Continue at inline end, mirrored in AR; heading whole in default state).
- ar-960x600 import mapping sample-on (RTL table; first heading partly under the stage header after scrolling, see Low above).
- en-1920x1080 notification approvals, en-1366x768 alerts, ar-960x600 approvals (dialog from inline end, full width at 960, tabs, pager, RTL mirrored, Open absent for the unsafe link).
- ar-1366x768 activity section on a journal (RTL, document number LTR-isolated).
- ar-390x844 phone header with the bell in the first row (header not taller, no overlap).
Not individually re-opened: the remaining generated captures of the same specs (EN/AR at the other sizes); they pass the spec assertions.
