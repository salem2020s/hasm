# Visual QA environment: setup and use (provider-independent)

One-time infrastructure for an external audit-only reviewer (OpenAI Codex Cloud; see `docs/EXTERNAL-AUDIT-AGENTS.md`). It is provider-independent: nothing here is specific to one agent. Layer: **mock-based Visual QA**, the initial layer only. It does not replace real-backend end-to-end tests (`npm run e2e:fullstack`) or testing of the Windows desktop application.

## Exact commands (clean Linux cloud container)
```
# once: system packages (Arabic-capable fonts are REQUIRED, otherwise Arabic renders as empty boxes and the run refuses to start)
apt-get update && apt-get install -y fontconfig fonts-noto-core fonts-dejavu-core && fc-cache -f
fc-list :lang=ar family      # must print at least one family; the run refuses to start otherwise
# once: Node 20+ and npm are required (Node 22 was used to write this)
cd src/frontend
npm ci
npx playwright install --with-deps chromium
# every run
npm run qa:screens
```
`npm run qa:screens` = `playwright test -c playwright.qa.config.ts`. It builds the production bundle (`npm run build`), serves it with `vite preview` on 127.0.0.1:4173, captures every screen with Playwright Chromium and merges `manifest.json`. No backend, no database, no secrets, no network beyond npm (the API address is a closed local port; every API call is answered by the in-memory mock in `e2e/mockApi.ts`).

Optional environment variables: `QA_CHROMIUM_PATH` (absolute path of an already installed Chromium/Chrome when `npx playwright install` cannot download one), `QA_WORKERS` (parallel workers, default 2), `E2E_CHANNEL` (Playwright browser channel, default `chromium`).

## Expected result
* Runtime: about 1 minute in total after `npm ci`, build included (measured on a small container).
* Console ends with `N passed` (the count grows with the suite; 151 on 2026-12-03, including the 12 axe accessibility tests of `e2e-qa/axe.spec.ts`, docs/QA/AXE-BASELINE.md) and `qa:screens: 84 screenshots, manifest at .../qa-artifacts/manifest.json`.
* Output (git-ignored; never committed; **no image is an approved baseline**): `src/frontend/qa-artifacts/<locale>/<viewport>/<screen>--<state>.png`, locales `ar` (RTL) and `en` (LTR), viewports `1920x1080` and `1366x768`: 21 screenshots per locale and viewport, 84 in total.

| Screen | States captured |
|---|---|
| `sign-in` | default, error (wrong password) |
| `company-selection` | default |
| `dashboard` | default |
| `shell-view-menu` | menu-open (shell with navigation and the View menu) |
| `chart-of-accounts` | default, long-text-many-rows (62 rows, long bilingual names; full-page capture), empty, loading, error (HTTP 500) |
| `chart-of-accounts-new-account` | editor (the New account Editor View, heading focused and inside the first viewport; asserted), validation (empty form submitted; full-page capture; one shared name message asserted) |
| `journal` | empty, long-text-many-rows (46 entries, long English and, in the Arabic locale, long Arabic descriptions; full-page capture) |
| `journal-new-entry` | dialog, validation (amounts entered but no account chosen: the form lists "Choose an account for every line" and Save draft is disabled; a draft may itself be saved unbalanced, that is NOT what is shown) |
| `trial-balance` | default (filters), with-data (4 synthetic rows and totals) |
| `company-settings` | default |
| `learning-panel` | default (journal page, Learning Mode open) |
| `walkthrough` | step-1 (guided tour popover on the chart of accounts) |

Evidence rule: every capture whose name promises a state (validation, many rows) asserts that the evidence element is visible (exception: `chart-of-accounts-new-account--validation` asserts no element; its field errors are checked in the image), and either scrolls it into the viewport or is a full-page capture (the whole scrollable document; the image is then taller than the viewport). The other captures are viewport-only.

### Captured viewports versus the policy
Captured: 1920x1080 and 1366x768. The policy (`docs/VISUAL-LOCALIZATION-QA.md`) also names 1280x800, a narrow width and 960x600 (Tauri minimum): none of these three is captured by this first layer (1366x768 is the nearest size to 1280x800). Adding them would more than double the run and is left to a reviewed follow-up; findings at those sizes must be reported as NOT COVERED, not as passed.

### manifest.json schema
```
{ "schema": 1, "commit": "<git rev-parse HEAD, 40 hex>", "workingTreeDirty": bool, "generatedBy": "npm run qa:screens",
  "mock": "e2e/mockApi.ts (synthetic data)", "fixedClock": "2026-03-31T09:00:00Z", "timezone": "UTC", "count": 84,
  "screenshots": [ { "screen", "state", "locale": "ar|en", "viewport": "1920x1080|1366x768", "route": "#/...",
                     "permissions": ["<permission granted to the session in the selected company>", ...], "file": "ar/1366x768/<screen>--<state>.png", "commit": "<sha>" } ] }
```
`permissions` is the list the mock granted for the screenshot's session (empty before a company is chosen). It is the mock's list, not a statement about the real backend. Put `commit` in every finding (docs/QA/FINDING-FORMAT.md); `workingTreeDirty: true` means the whole repository (not only `src/frontend`) had uncommitted changes (`git status --porcelain`; ignored files such as `qa-artifacts/` do not count).

## Determinism
Fixed clock (`2026-03-31T09:00:00Z`, `page.clock.setFixedTime`), timezone UTC, browser locale en-US (so native date inputs show `mm/dd/yyyy` in BOTH languages: that is the browser's rendering, not the application's), light colour scheme, reduced motion, CSS animations/transitions/caret disabled, device scale factor 1, pointer parked at (1,1) and focus cleared before each capture, fonts awaited (`document.fonts.ready`), no mock request in flight, network idle, two animation frames. Three consecutive runs produced byte-identical images except a handful (about 5 of 84) that differ in 2 to 14 anti-aliased pixels by at most a few colour levels at the edge of a rounded button; compare images visually or with a tolerance, never by file hash.

Fonts: the application's font stack starts with Segoe UI (Windows). On Linux the browser falls back to the installed sans fonts (Linux runs use whatever sans fonts are installed, typically DejaVu Sans), so glyph shapes and metrics differ from the Windows desktop app. Judge layout, alignment, wording and states here; judge exact typography on Windows.

## What the mock layer covers and does not cover
Covers: the REAL production bundle (web transport) with synthetic demonstration data: user "amal", companies "Amal Co"/«شركة الأمل» (the mock's `FULL` permission set plus `company.ledgerreports.view`; it has no company-settings update permission, so the company settings screen is captured view-only ("You have view-only access") and its editable state is NOT captured) and "Limited Co", two demonstration accounts, branch MAIN, currency JOD, synthetic journal entries and a canned trial balance. The QA run only extends the mock with synthetic data and canned responses (`replaceAccounts`, `seedManyAccounts`, `seedManyJournalEntries`, `trialBalanceRows`, `extraPermissions`, the report-definitions and trial-balance GET); it implements no business rule. Loading and error states are produced by holding or failing one request in the browser, not by the mock.

Does not cover: any backend rule (validation, posting, balances, permissions enforcement, licensing, audit, concurrency), real data volumes, PostgreSQL behaviour, authentication hardening, the Windows (Tauri) shell, native printing/file dialogs, real report calculations (the trial balance numbers are canned and not necessarily consistent), email, attachments.

### Screens that cannot be captured with the mock (and why)
* Journal list with posted/approved entries, entry detail with real lines and approvals, posting and reversal outcomes: the mock only creates and lists drafts and does not implement the workflow.
* General ledger and reconciliation results, financial statements, report center outputs, exports: no canned responses (only the trial balance is provided).
* Fiscal years and periods, exchange rates, cost centers, taxes, pricing, numbering, approval policies, fiscal closing, imports: the mock answers 404 for these endpoints.
* Inventory screens (items, groups, units, stock balances, stock documents, stocktakes, negative stock), warehouses, commercial documents (sales/purchase), parties and party approvals, cash vouchers and transfers: no mock endpoints (cash accounts exist in the mock but are not captured here).
* Dashboard widgets with data (sales overview, inventory status): the mock has no data, so they show their "not available yet" placeholders.
* Desktop (bearer-token) transport and the Tauri window: web transport only.
* Mobile/narrow breakpoints and 960x600 (Tauri minimum): not in scope of this first layer (the policy asks for them on new UI work).
Adding one of these needs a new synthetic endpoint in `e2e/mockApi.ts` plus a capture in `e2e-qa/screens.spec.ts`, as a reviewed change.

## Troubleshooting
| Symptom | Cause and fix |
|---|---|
| `No Arabic-capable font found` | install fonts: `apt-get install -y fontconfig fonts-noto-core fonts-dejavu-core`, then `fc-cache -f` |
| `Executable doesn't exist at .../chromium-NNNN/...` | `npx playwright install --with-deps chromium`; if downloads are blocked, point `QA_CHROMIUM_PATH` at an installed Chromium |
| Port 4173 in use / `strictPort` error | stop the process holding 4173 (the config never reuses a running server) |
| Build fails | run `npm ci` again in `src/frontend`; check the Node version (20+) |
| Arabic text looks like boxes | a font is missing; see the first row |
| A capture times out | rerun; use `QA_WORKERS=1` on a very small container |
| Screenshots differ slightly between runs | expected sub-pixel noise, see Determinism |
| `qa-artifacts/` appears in `git status` | it must not: it is in `.gitignore`; never commit it |

## Rules for the reviewer
Open the images; do not report from DOM or CSS alone. Findings follow `docs/QA/FINDING-FORMAT.md` and include the manifest `commit`. Terminology is checked against `docs/QA/GLOSSARY.md`; terms in its "Open terms" list are owner questions, not defects. The reviewer approves no baseline and changes no source.
