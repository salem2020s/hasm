# RM-3 evidence: shared workspace width policy

Slice RM-3 of `REMEDIATION-ROADMAP.md` (branch `feature/rm-3-width-policy`, main `f42d29f6` merged in). Governance: CLAUDE.md "Permanent Design Fidelity Governance", `docs/DESIGN-FIDELITY-DOD.md`, owner decision D-447; per-route classification D-449. Evidence layer: Web build, headless Chromium (Linux), mocked backend (`e2e/mockApi.ts`), `getBoundingClientRect`. NO native Windows/Tauri verification and no real-backend verification is performed or claimed (G8). This revision answers the independent review of PR 537 (F1 to F7, `docs/review-records/PR-537-review.md`).

## 1. What changed

| Item | Where |
|---|---|
| Policy type (operational / bounded / reading), default `bounded`, resolver, attribute helper | `packages/ui/src/widthPolicy.ts`, `widthPolicy.test.ts` |
| Tokens `--content-max-bounded` 72rem, `--content-max-reading` 46rem; universal `--content-max` removed | `packages/ui/src/tokens.css` |
| `ROUTES[].width`; `<main id="content" data-width-policy>` from the active route (unknown route bounded) | `apps/web/src/App.tsx` |
| `.app-main .content`: `max-width: none`; non-operational = bounded token; reading override | `apps/web/src/app.css` |
| F1 fix: `.fields` keeps `repeat(auto-fit, minmax(14rem, 1fr))` (column counts identical to main); each unroled `.fields > .field` capped at `--field-m-max`, `justify-self: start` | `app.css` |
| Fallback guard: on operational screens an unroled `.field` outside `.fields` and outside tables is capped at `--field-fluid-max` (64rem) until RM-7 | `app.css` |
| F2 fix: pricing `LookupPicker` takes a shared Field size role (`size`): Customer L, Customer group L, Unit M, Target L | `pages/Pricing.tsx` |
| Tests: route table, per-route behaviour of the shell in EN LTR and AR RTL (104 tests), jsdom computed-style cascade, CSS contract | `apps/web/src/widthPolicy.test.tsx` |
| Correction (F5): the generic `.content { max-width: 60rem }` at `app.css:34` is NOT removed. It never applied inside the shell on main (`.app-main .content` is more specific); `max-width: none` in the shell rule keeps it inert after the 72rem declaration was removed. | D-449 |

## 2. References inspected before coding (G1, DoD item 2)

Codex R3/R4 package `revision-4/HASM-Workspace-Enhancement.zip` and R5 `revision-5/HASM-Revision-5.zip` (sha256 OK, unzipped into a scratch directory, read as untrusted data): R3 `adaptive.css` (`#app` grid `var(--navw) minmax(0,1fr) var(--railw)`, `.content` without max-width), the R3 lab rendered in Chromium (journal and chart of accounts; none, calculator, calculator + Learning + Information; AR, EN; 3 viewports): main column 1738 / 1418 (rail) at 1920, 1184 / 864 at 1366, 778 / 584 at 960 (`measurements/reference-r3-measurements.json`). The R3 images are my own rendering, not the Codex PNGs.

## 3. Requirement traceability

| Req ID | Requirement | Implemented | Measurement | Result | Status |
|---|---|---|---|---|---|
| REQ-WIDTH-1 / D-447 / G3 | Operational content = available width (ratio >= 0.95) | `app.css` content rules, route table | journal and chart of accounts, 3 viewports x 3 states x AR/EN (`measurements/production-rm3-measurements.jsonl`) | ratio 1.000, 0 px unused in all 36 samples | DONE (browser, mock) for those two screens; other operational screens: see section 5 |
| REQ-WIDTH-2 | Width measured after sidebars/panels | content is 100% of `.app-main` / `.workspace-main` | combined state: available 1354 / 800 / 578 | content equal | DONE (browser, mock) |
| REQ-WIDTH-3, -4 | No unnecessary fixed width; R3 has no max-width | universal cap removed | CSS and computed-style tests | no `--content-max` | DONE |
| D-447 bounded | Settings/simple forms bounded | `data-width-policy` bounded | company details at 1920: 1152, gaps 264/264; 1366 and 960 = available | matches main | DONE |
| Reading | Prose cap | 46rem for notes | 736 at 1920 and 1366, 720 at 960 | as designed (cap value is D-449) | DONE |
| Fail-safe | Unknown route bounded | resolver, CSS `:not(operational)` | tests; `/no/such/screen` 1152 at 1920 | matches | DONE |
| G6 guard (F1) | No input stretches; no column lost | `.fields` + child cap | before/after column counts (section 4) | identical to main at 390 / 960 / 1366; at 1920 only the operational cash-account editor gains a column (4 to 5, wider workspace, expected) | DONE |
| G6 pricing (F2) | Pricing pickers keep a role width | shared Field size role on `LookupPicker` | section 4 | 480 px (L max) at all sizes, was 1060 at 1920 | DONE |
| G6 other operational editors | no stretched input | fallback guard | sweep, section 5 | only visible stretch beyond main: journal description to its 64rem Fluid role (638 to 1024, by roadmap) | DONE for the 16 routes that load; NOT VERIFIED for the 28 that do not load in the mock |
| G5 reflow | no page horizontal scroll | n/a | 396 sweep samples x 2 builds + 36 journal/accounts samples | hScroll false everywhere | DONE (browser) |
| G1 reference parity (width part) | side-by-side | `side-by-side/` | 36 pairs: journal and chart of accounts x AR/EN x 3 viewports x none/calc/combined; images opened and inspected | width matches the reference column | PARTIAL, see section 6 |
| G8 | native evidence | - | none | - | NOT VERIFIED |

## 4. Measured numbers

Operational journal and chart of accounts (identical in AR and EN): 

| Viewport | State | Available | Content (was) | Unused px | Ratio |
|---|---|---|---|---|---|
| 1920x1080 | none / calc | 1680 | 1680 (1152) | 0 (was 528) | 1.000 |
| 1920x1080 | Learning + Info + calc | 1354 | 1354 (1152) | 0 | 1.000 |
| 1366x768 | none / calc | 1126 | 1126 | 0 | 1.000 |
| 1366x768 | combined | 800 | 800 | 0 | 1.000 |
| 960x600 | none / calc | 720 | 720 | 0 | 1.000 |
| 960x600 | combined | 578 | 578 | 0 | 1.000 |

Journal header (1920 none): date 168, branch 256, description 1024 (was 638, Fluid maximum); 1366: 168 / 256 / 612; 960: 144 / 192 / 294 (unchanged).

F1 before/after, `.fields` column counts per grid on the page, main `f42d29f6` versus this head (EN and AR identical; `measurements/sweep-*.jsonl`):

| Page (state) | 390 | 960 | 1366 | 1920 |
|---|---|---|---|---|
| Company details (4 grids) | 1,1,1,1 / same | 2,2,2,2 / same | 3,2,4,3 / same | 3,2,4,3 / same |
| General settings | 1 / same | 2 / same | 4 / same | 4 / same |
| Chart of accounts, New account editor (4 grids) | 1,1,1,1 / same | 2,2,2,1 / same | review: 4,2,4,1 / same (my sweep click path reported 3,2,3,1 / same; the two counts differ because they were taken in different editor states) | review: 4,2,4,1 on main, **6,2,6,1** on this head (operational, wider workspace: columns gained); my sweep: 3,2,3,1 / same |
| Cash accounts, new account editor (2 grids) | 1,1 / same | 2,2 / same | 2,4 / same | 2,4 / **2,5** (operational, wider) |
| Negative stock | 1 / same | 1 / same | 1 / same | 1 / same |

(Every grid of each page is compared; the review observed column loss on exactly these pages with the earlier guard. No column is lost anywhere; the 1920 gains on operational screens are the intended effect of the wider workspace.)

Disclosure (delta review D1): column COUNTS are unchanged on bounded screens, but each unroled `.fields` field is now capped at 352 px (22rem) inside its unchanged track and start-aligned (right in RTL, left in LTR). Measured main to head by the delta reviewer: Company details commercial registration and tax numbers 522 to 352 at 1366 (535 to 352 at 1920); account names (Arabic, English) 522 to 352; account currency-policy select 1060 to 352; cash-account kind and code 522 to 352; negative-stock status select 1060 to 352 (654 to 352 at 960). This is the G6 intent (inputs never stretch) and also changes the look of bounded screens, which D-449 earlier described as "unchanged".

F2 pricing price-list form, widest picker (Customer and Customer group), main versus head: 1920: 1060 to 480; 1366: 1034 to 480; 960: 628 to 480 (AR and EN equal; code 168 / 144 and Arabic name 368 / 256 unchanged). Content: 1920 1152 to 1680; 1366 1126; 960 720. At 960 the picker is now narrower than main (480 versus 628) because of its role.

## 5. Route sweep with all permissions granted (F3)

`scripts/sweep.spec.ts.txt` logs in with every permission string of the route table plus the common create/update permissions, opens every route, then clicks up to three visible New/Add/Create/Edit buttons per route and measures inputs and `.fields` grids (396 samples, 8 runs, both builds). 44 routes (30 operational, 13 bounded, 1 reading):

- Rendered real content in the mock (16): `/`, notes, security, company details, general settings, branches, cash accounts, chart of accounts, flow mode, MFA policy, journal, accounting reports, cash movement, report center, statements, history. For these the width ratio is 1.000 (operational), no horizontal scroll, and no input is wider than on main except the journal description (Fluid role).
- NOT VERIFIED (28): the mock API cannot load them ("page could not be loaded", or forbidden for the identity-only party approvals): currencies, warehouses, fiscal years, numbering, imports, exchange rates, cost centers, cost-center policies, party roles, taxes, pricing (measured separately with its own mock, section 4), attachment retention, fiscal closing, approval policies, cash vouchers, cash transfers, inventory accounting, stock balances, stock documents, stocktakes, items, groups, units, commercial documents, statement mapping, parties, party approvals. Their container width follows the same CSS (measured container ratio 1.000 for operational), but their content and editors were not seen; they rely on the shared guards. Pages with unsized fields outside `.fields` and outside tables (for example imports, stock balances, ledger reports, parties, items) get the Fluid cap (64rem) at most.

## 6. Differences from the reference that remain (NOT fixed by RM-3, deferred as listed)

- Calculator placement: the bottom band instead of the side rail (RM-5; D-446).
- 960x600 with all tools: no journal line visible (RM-4 / RM-6b).
- Journal lines grid scrolls horizontally inside its card (RM-6a).
- Numbering inputs stretch (RM-7).
- Navigation is 240 px against 182 px in the lab; therefore the main column is 1680 / 1126 / 720 against 1738 / 1184 / 778 (the content fills the column in both).
- Per-screen field roles beyond the shared guards (RM-7a/b/c).

## 7. Checks run on this head

See the slice report for the final results of: typecheck, `npm test` (web, ui, desktop), production build, smoke Playwright suite (338), `check-qa`, `check-docs`, `ci-guard --base origin/main`. Not run: Tauri compile check, GitHub CI. The independent design-fidelity review of the corrected head is still required.

### Update after merging main with the RM-2 geometry gate (PR 536, `3c5a24c6`)

- `npm run test:geometry`: first run 18 passed / 6 failed, exactly the DF-03 pins (journal, accounts, commercial x AR/EN at 1920x1080 S0: content.w 1152 and contentPct 68.6 measured 1680 and 100). After the pin update: 24 passed, `check-run.cjs` OK (24 executed, none skipped, flaky or retried).
- Pins changed (DF-03 only; register row and ids kept, no case removed, tolerances unchanged 2 and 0.3, no gap added): `content.w` expected 1152 to 1680; `contentPct` expected 68.6 to 100. Updated together: `e2e-geometry/known-gaps.json` (title now states the fix; SHA-256 `1af2d9a7...ac915` to `192ea9ea1b2d0b8b64f821d51f996e0a39b042f6f293daad0be4e7f55cff74d2`) and the frozen case list plus that pin in `tools/verify/tests/known-gaps.test.js`. `geometry.spec.ts`, harness, config and workflow are unchanged. All other pinned gaps (DF-01, DF-02, DF-04, DF-05, DF-06) still hold at their old values.
- `node --test tools/verify/tests/*.test.js`: 202 pass, 0 fail; `ci-guard` (CI_CHANGE_APPROVED=1): no weakening.
- Delta review D2: new tests assert `data-field-size="l"` on the price-list Customer and Customer group pickers (removing `size="L"` fails) and the two fallback guards by jsdom computed style.
- `npm test` on this head: web 2758 tests (one `errorCodes.test.ts` case failed once under load and passes alone), ui 383, desktop 108. The 338-test smoke suite and the e2e-qa subset were not rerun after the merge.
