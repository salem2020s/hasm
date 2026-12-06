# RM-4 evidence: adaptive workspace engine (tool column, height-aware bottom region)

Slice RM-4 of `REMEDIATION-ROADMAP.md`, branch `feature/rm-4-tool-column` (from main `689a84f5`). Governance: CLAUDE.md Permanent Design Fidelity Governance, D-446/D-447, decision D-458. Evidence layer: Web build, headless Chromium (Linux), mocked backend, `getBoundingClientRect`. NO native Windows/Tauri verification.

## 1. What changed
| Item | Where |
|---|---|
| Pure engine: inputs `height`, `tool`, `status`; `bottom` = docked / folded / fallback-side; `toolBay`, `bottomHeight`; tool-column clamp max(240, min(320, w-nav-560)); limits `minEditorHeight` 440, hysteresis 24 | `packages/ui/src/adaptiveLayout.ts` |
| Tool bay: `useWorkspaceToolBay` (non-persisted slot under the Learning/Information tabs) | `WorkspaceLayout.tsx` |
| Frame: column exists for a tool or the fallback; bay markup; tool-only strip + drawer; folded bottom with note; focus follows a moved region; `--workspace-top` bound | `WorkspaceFrame.tsx`, `AppShell.tsx` (viewport height, props) |
| CSS (before the Mobile web slice 3 marker): `.has-bay`, tab section capped 28vh (min 7.5rem), bay, note | `apps/web/src/app.css` |
| Strings (AR/EN): `workspace.bottom_folded` | `messages.base.ts` |
| Tests | `adaptiveLayout.test.ts` (27: S0..S4 matrix, clamp, height grid, hysteresis), `WorkspaceToolColumn.test.tsx` (26, EN LTR + AR RTL), `e2e-qa/toolColumn.spec.ts` (13 Playwright) |

## 2. References inspected before coding
Codex R3 package (`revision-4/HASM-Workspace-Enhancement.zip`) unzipped into a scratch directory (untrusted data, `python -I`), lab `revision3/index.html` rendered in Chromium at 1920x1080, 1366x768, 960x600, AR and EN, journal and chart of accounts: none / tools (Learning+Information) / combined (+ calculator side). Measured rail 320 x (full height) at the inline end (AR x=0, EN x=right edge), main 1418 / 864 / 584, nav 182 / 182 / 56 (`evidence/rm-4/measurements/ref-measurements.json`). R3 `adaptive.js` rules re-read (clamp, drawer below 560, nav compact below 620). R5 lab not re-rendered (its tool column is 205 wide; roadmap RG-6; RM-4 follows R3's 320 per the roadmap).

## 3. Traceability
| Req | Result | Status |
|---|---|---|
| Inline-end tool column with bay (RG-2, RG-4) | column 320 at inline end, bay under tabs, tab section <= 28vh and >= 120 | DONE (browser, mock) |
| Editor widths with 320 column incl. 6 px splitter: 1354 / 800 / 578 +-2 | 1354 / 800 / 578 measured, AR and EN; nav full/full/compact; the engine now subtracts the splitter itself (review L5), so its minimum editor of 560 is real | DONE |
| AR mirrored, column at x = 0 +-1 | x = 0; EN right edge = viewport | DONE |
| Regions non-overlapping, inside the viewport, no hscroll | asserted in all 36 samples | DONE |
| Folding order; clamp; drawer < 560 | unit tests with boundary values (incl. hysteresis for the clamped column); tool-only strip + drawer | DONE |
| Height-aware bottom (fallback-side) | 960x600: no docked region, calculator in the bay; docked at 1366x768 and above | DONE |
| Calculator reachable at 769..855 px wide and short height (review M1) | the content goes to the bay behind the column's strip; its expand control opens the modal drawer (calculator, Float, close reachable; sidebar inert; Escape closes); 856+ docks the column. Playwright 820x600 and 800x600 EN+AR, 880x600; unit 769/800/820/855/880 | DONE (browser, mock) |
| Controls do what they say (review M2) | a column holding only a moved tool has no collapse control and never writes `secondary.collapsed`; each tool in the bay has its own title bar with a close control (`workspace-toolbay-close-*`, `RegionSpec.onClose`); Learning turned on afterwards opens unfolded | DONE |
| State, focus, selection preserved | component tests; focus returns to the SAME control (L2); no mount in the wrong place at first render (L3); Playwright keeps description and calculator display across 1366x768 -> 960x600 -> 1366x768 | DONE |
| Journal lines complete above the Save bar at 960x600 (review M3) | measured above min(footer, Save bar) with 1 px tolerance: AR 1, EN **0** with the column open (the 578 px journal: header and line card height); the earlier "2/2" ignored the sticky Save bar and is WRONG. Moving the calculator into the bay costs no line versus the column alone (asserted). | NOT MET for EN: RM-6a/RM-6b (journal reflow and header compaction); not fixable inside RM-4 without page-level changes |
| Calculator fully visible without scrolling in the bay (RM-5 acceptance) | NOT MET: pre-RM-5 box 377 px; the column body scrolls internally and the calculator is reachable | RM-5 |
| Native Windows/Tauri | not run here (src/desktop/src-tauri exists, minWidth 960 x minHeight 600, hosted desktop-build is the compile check); no native visual or WebView2 evidence | NOT VERIFIED |

## 4. Measurements (journal; accounts in the jsonl)
Last column: journal lines complete above the lower of the footer and the Save bar (1 px tolerance).

| Locale | Viewport | State | Nav | Editor x,y,wxh | Column | Tab section h | Bottom region | Calc in bay | Lines above bar |
|---|---|---|---|---|---|---|---|---|---|
| ar | 1920x1080 | tools | full | 326,69,1354x1011 | 0,69,320x441 | 370 | none | False | 2 |
| ar | 1920x1080 | combined | full | 326,69,1354x805 | 0,69,320x441 | 370 | 0,880,1680x200 | False | 2 |
| ar | 1366x768 | tools | full | 326,69,800x699 | 0,69,320x441 | 370 | none | False | 2 |
| ar | 1366x768 | combined | full | 326,69,800x612 | 0,69,320x441 | 370 | 0,568,1126x200 | False | 2 |
| ar | 960x600 | tools | compact | 326,69,578x681 | 0,69,320x441 | 370 | none | False | 1 |
| ar | 960x600 | combined | compact | 326,69,578x681 | 0,69,320x531 | 144 | none | True | 1 |
| en | 1920x1080 | tools | full | 240,69,1354x1011 | 1600,69,320x421 | 350 | none | False | 2 |
| en | 1920x1080 | combined | full | 240,69,1354x805 | 1600,69,320x421 | 350 | 240,880,1680x200 | False | 2 |
| en | 1366x768 | tools | full | 240,69,800x699 | 1046,69,320x421 | 350 | none | False | 2 |
| en | 1366x768 | combined | full | 240,69,800x597 | 1046,69,320x421 | 350 | 240,568,1126x200 | False | 2 |
| en | 960x600 | tools | compact | 56,69,578x714 | 640,69,320x421 | 350 | none | False | 0 |
| en | 960x600 | combined | compact | 56,69,578x714 | 640,69,320x531 | 144 | none | True | 0 |

Editor w 1354 / 800 / 578 in every tools/combined state. Bottom region at 1920 and 1366 stays docked (200 px) with the calculator clipped as before (RM-5).

## 5. Pinned geometry cases that change (protected files NOT edited; a separate owner-approved PR updates the pins)
All at 960x600, journal/accounts/commercial/settings, AR and EN: (a) `DF-01-no-side-dock` `bottom.w`, calc: pinned 720 -> null (8 cases); (b) `DF-01-calculator-clipped` `calc.b`, calc: EN 675 -> 547, AR 691 -> 552 (8 cases; the calculator is now in the bay, 552 <= 600); (c) `DF-04-no-editable-row` journal: `jrnRowsAboveFooter` calc 0 -> 2 and combined 0 -> 2 (6 cases with the next line); `secBottomOverlap` combined 63 -> 0. Geometry run on this head: 16 passed, 8 failed (exactly these). 1920 and 1366 pins and DF-02 are unchanged.
Recommended TARGET assertions for the pin PR (review): DF-01-no-side-dock: no bottom region, calculator in the bay, column 320 +-2 at the inline end, editor 578 +-2; DF-01-calculator-clipped: calculator bottom <= viewport in the calculator-only state; DF-04: at least one line fully above the lower of the footer and the Save bar with the Save bar in the viewport (1 px tolerance), NOT "== 2" (the protected metric `jrnRowsAboveFooter` ignores the Save bar and overstates; EN currently has 0 such lines with the column open: RM-6b); drop the `secBottomOverlap` gap.

## 6. Limits, deviations and follow-ups (no tracker row yet)
- `minEditorHeight` 440 derives from audit header 201/208 plus estimated line card (~96) and action bar (~56); a configurable constant, not a per-screen measurement.
- The tool bay has no real tool yet (the calculator joins in RM-5); exercised by a test tool and by the fallback bottom region.
- Phone layout unchanged; a registered tool is not shown on phones until RM-5 defines it.
- Differences from the references to follow up (RM-5/RM-8 candidates): the column ends at its content height (R3: full height); its title is "Side panel" (R3: "Workspace tools"); its width is set by the splitter (R3: 240-640 slider); navigation is 240 px (R3 182); R5's 205/170 tool column is not adopted (the roadmap uses R3's 320).
- Roadmap file `e2e-geometry/adaptive.spec.ts` not created (protected directory); the RM-4 assertions live in `e2e-qa/toolColumn.spec.ts`, which runs only through `npm run qa:screens`, NOT in CI, until the protected pin PR adopts the target assertions (review L8; DoD section 2). The changed existing specs (`e2e-qa/calculator|shellHeight|workspace`, `e2e/workspace-regions`) do run in CI where applicable.
- `e2e/workspace-regions.spec.ts`: the original strict assertion (bottom content inside the footer) is kept at 1280x800 where the region docks; 1280x600 is a separate case where the content is in the bay and NOT in the footer (review M4).
- Screenshots opened and inspected: journal AR 960x600 combined (re-captured with the bay title and close), earlier journal EN 1366x768 combined and accounts EN 960x600 combined; the others are covered by the numbers. Assets: `evidence/rm-4/{reference,production,side-by-side,measurements,scripts}`; scripts are parameterised (no local paths).
- Independent review of PR 546: request changes (M1..M4, L1..L8); this head addresses them (L4: the sidebar is inert while the tool-only drawer is open; L6: the four unrelated CSS edits are reverted). Independent re-review, Tauri visual check and GitHub CI of this head: not run here.

## 7. Checks run on this head
typecheck OK; ui vitest 433 passed; web vitest 2761 passed; `check-qa` OK; `ci-guard --base origin/main` no weakening; smoke Playwright 339 passed (338 + the 1280x800 footer case); e2e-qa workspace + calculator + shellHeight + toolColumn 54 passed; geometry gate 16 passed / 8 failed (the pins of section 5). Not run: Tauri build, GitHub CI, independent re-review.
