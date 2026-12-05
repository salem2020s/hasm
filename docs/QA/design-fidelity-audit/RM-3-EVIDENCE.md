# RM-3 evidence: shared workspace width policy

Slice: RM-3 of `REMEDIATION-ROADMAP.md` (branch `feature/rm-3-width-policy`, based on `origin/main` `66d0f780`). Governance: CLAUDE.md "Permanent Design Fidelity Governance", `docs/DESIGN-FIDELITY-DOD.md`, owner decision D-447; per-route classification recorded as D-449. Scope of the evidence: Web build in headless Chromium (Linux), mocked backend (`e2e/mockApi.ts`), `getBoundingClientRect`, deviceScaleFactor 1, fixed clock, reduced motion. NO native Windows or Tauri verification was performed or is claimed (G8).

## 1. What changed

| Item | Where |
|---|---|
| Policy type, default (`bounded`), resolver, attribute helper | `src/frontend/packages/ui/src/widthPolicy.ts` (exported from `packages/ui`), test `widthPolicy.test.ts` |
| Tokens: `--content-max-bounded` 72rem, `--content-max-reading` 46rem; universal `--content-max` removed | `packages/ui/src/tokens.css` |
| `ROUTES[].width`; `<main id="content" data-width-policy>` from the active route (unknown route: bounded) | `apps/web/src/App.tsx` |
| Content rule: `max-width: none` base (also neutralises the generic `.content { max-width: 60rem }` at `app.css:34`, a second cap the roadmap did not name), bounded = `:not([data-width-policy="operational"])`, reading override | `apps/web/src/app.css` |
| Stretch guard (RM-7.0, G6): `.fields` tracks `minmax(14rem, var(--field-m-max))`, `justify-content: start` | `apps/web/src/app.css` |
| Tests: route table, shell attribute AR RTL / EN LTR, unknown route, CSS contract | `apps/web/src/widthPolicy.test.tsx` |
| Decision row D-449 (classification, ambiguous rows, alternatives) | `docs/DECISIONS.md` |

Business logic, authorization, accounting and screens' own code are untouched; Web and Tauri load the same CSS and the same `App`.

## 2. Reference inspected before coding (G1, DoD item 2)

- Packages unzipped into a fresh scratch directory after `sha256sum -c` (OK for both), read with `python3 -I` / opened read-only from `file://` (untrusted data): `revision-4/HASM-Workspace-Enhancement.zip` (R3 lab `revision3/index.html`, `adaptive.css`: `#app` grid `var(--navw) minmax(0,1fr) var(--railw)`, `.content{padding:18px 20px;min-width:0}`, no max-width) and `revision-5/HASM-Revision-5.zip` (R5 lab fluid business column).
- Rendered R3 lab (journal and chart of accounts, no tools and calculator open in its default side-rail placement): main column 1738 / 1418 px at 1920, 1184 / 864 at 1366, 778 / 584 at 960 (`measurements/reference-r3-measurements.json`; equals RG-7 of the roadmap).
- Reference screenshots were opened with the image reader (`side-by-side/*.png`, left panel).

## 3. Requirement traceability checklist

| Req ID | Source | Requirement (measurable) | Implemented in | Test / measurement | Result (value vs target) | Status |
|---|---|---|---|---|---|---|
| REQ-WIDTH-1 / D-447 | v1.0 spec section 3; DoD G3 | Operational content = available width (ratio >= 0.95) | `app.css` content rules, `App.tsx` route table | `measurements/production-rm3-measurements.jsonl`, all 30 operational routes x 6 locale/viewport runs (180 samples) | min ratio 1.000, max unused px 0 (target ratio >= 0.95, <= 2 px) | DONE (browser, mock) |
| REQ-WIDTH-2 | R4 design.md:28 | Width measured after sidebars/panels | content is `width:100%` of `.app-main` / `.workspace-main` | journal and accounts, "combined" row (Info + Learning panel): available 1354 / 800 / 578, content equal | ratio 1.000 | DONE (browser, mock) |
| REQ-WIDTH-3 | OWNER-2026-12-03-REVISION-4 (3) | No unnecessary fixed widths | universal cap removed | CSS test | no `--content-max`, base rule `max-width: none` | DONE |
| REQ-WIDTH-4 | R3 `adaptive.css` | No max-width on the workspace | same | side-by-side images | production uses the whole column like R3 | DONE for width; layout differences below |
| D-447 bounded | CLAUDE.md governance, D-447 | Simple settings/forms stay bounded | `data-width-policy` bounded (72rem) | 13 bounded routes, 1920: 1152 centred, gaps 264/264; 1366 and 960: = available | matches | DONE |
| Roadmap RM-3 reading | roadmap RM-3 | Prose has a reading cap | `reading` 46rem for personal notes | notes: 736 at 1920 and 1366 (gaps 472/472, 195/195), 720 at 960 | as designed | DONE (cap value 46rem is this slice's choice, D-449) |
| Fail-safe default | roadmap RM-3 | Unlisted route is bounded | `resolveWidthPolicy`, CSS `:not(operational)` | unit tests; `/no/such/screen` measured 1152 at 1920 | matches | DONE |
| G6 stretch guard | DoD G6, roadmap RM-7.0 | Wider workspace never stretches unroled inputs | `.fields` track maximum | CSS test; journal header 1920 none: date 168, branch 256, description 1024 (Fluid max 64rem); chart of accounts filter inputs visibly not stretched (image, not measured) | not stretched | DONE for the shared guard; per-screen roles remain RM-7 |
| G5 reflow | DoD G5 | No horizontal page scroll | n/a | `hScroll` false in all 300 samples | none | DONE (browser) |
| G1 reference parity (width part) | DoD G1 | Reference and production side by side | `side-by-side/` | 24 pairs inspected (section 5) | width matches; calculator placement and journal lines layout still differ | PARTIAL: calculator -> RM-5, journal reflow -> RM-6a, field roles -> RM-7 |
| G2 calculator placement, G4 editing visibility, G7 combined states | DoD | not part of RM-3 | - | images show production still bottom-docks the calculator | unchanged | DEFERRED (RM-4, RM-5, RM-6a/b) |
| G8 native evidence | DoD G8 | Windows/Tauri evidence kept separate | - | none | - | NOT VERIFIED (Web only) |

## 4. Measured numbers (production, `getBoundingClientRect`)

Available = `.workspace-main` when regions are active, else `.app-main`. Operational content (journal and chart of accounts; every operational route shows the same widths):

| Viewport | State | Available | Content (was) | Unused beside content | Ratio |
|---|---|---|---|---|---|
| 1920x1080 | no tools, calculator open | 1680 | 1680 (1152) | 0 (was 528) | 1.000 |
| 1920x1080 | Learning + Info + calculator | 1354 | 1354 (1152) | 0 (was 202) | 1.000 |
| 1366x768 | no tools / calc | 1126 | 1126 (1126) | 0 | 1.000 |
| 1366x768 | combined | 800 | 800 | 0 | 1.000 |
| 960x600 | no tools / calc | 720 | 720 | 0 | 1.000 |
| 960x600 | combined (compact nav) | 578 | 578 | 0 | 1.000 |

Same values in Arabic RTL and English LTR (content x: AR 0, EN 240 at 1920, mirrored sidebar). Bounded routes: 1152 at 1920 (264 px each side), 1126 / 720 (= available) at 1366 / 960. Reading: 736 at 1920 and 1366, 720 at 960. Journal header fields at 1920 none: date 168, branch 256, description 1024 (was 638); at 1366: 168 / 256 / 612 (unchanged); at 960: 144 / 192 / 294 (unchanged).

Reference (R3 lab, no tools): main column 1738 (1920), 1184 (1366), 778 (960); production main column is 1680 / 1126 / 720 because the production navigation is 240 px against 182 px in the lab: the content fills the column in both. With the calculator the reference has a 320 px side rail (1418 / 864 / 584); production still uses the bottom region, so its column stays full width (RM-5).

## 5. Side-by-side images (opened and inspected)

`evidence/rm-3/side-by-side/sbs-<journal|accounts>-<en|ar>-<1920x1080|1366x768|960x600>-<none|calc>.png`, 24 images, left = Codex R3 lab, right = production at this head (1920 scaled 0.5, 1366 scaled 0.6, 960 scaled 0.8). Inspected personally: journal en 1920 none, journal ar 1920 calc, accounts en 1920 none, accounts ar 960 calc, journal en 1366 calc. Observations: at 1920 production now fills the main column up to the right edge like the reference; journal Description grows to its 64rem role maximum; chart of accounts table and the info banners use the whole column; at 960 the production page is full width, with the calculator still a bottom band (reference: side rail); no horizontal scroll. The "combined" state (Learning + Info) was measured (section 4) but not captured as an image in this slice.

## 6. Tests and checks run on this head (all executed locally)

| Check | Result |
|---|---|
| `npm run typecheck` (all workspaces + e2e) | pass |
| `npm test`: apps/web 165 files / 2662 tests (includes the 10 new `widthPolicy.test.tsx` tests); desktop 3 / 108; packages/ui 24 / 383 (includes 4 new) | all pass, no existing test edited |
| Production build (`VITE_E2E_WORKSPACE=1`) | pass |
| `node tools/verify/check-qa.js`, `check-docs.js`, `ci-guard.js --base origin/main` | OK / passed / no weakening |
| Smoke Playwright suite (`e2e/`, local Chromium 1243, 338 tests) | 338 passed |
| `e2e-qa` fieldSizing, inventoryFieldSizing, pricingFieldSizing, journalEditor (1366 field targets) | 80 passed |
| Tauri compile check, CI on GitHub | NOT RUN here |

## 7. NOT VERIFIED / limits

- Native Windows/Tauri rendering and the Tauri compile check were not run in this slice (the change is CSS and a shared route table, identical in both clients); Arabic font metrics on Windows not measured.
- Real backend not used (mock data); wide tables with real data at 1920 not assessed.
- Ratio asserted by this slice's own measurement script (`scripts/*.txt`, not wired into CI): the CI geometry spec and the pinned DF-03 value in `known-gaps` belong to RM-2 and a later PR.
- Independent design-fidelity review has not been performed (author evidence only).
- Pages whose forms have no field roles (RM-7) rely on the shared `.fields` guard only; forms laid out with other containers than `.fields` were not audited for stretching.
- `.fields` tracks now stop at 22rem: in a container between 22rem and about 29rem a single-column form no longer fills the row (inline-start aligned).
