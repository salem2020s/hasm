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
| Editor widths with 320 column incl. 6 px splitter: 1354 / 800 / 578 +-2 | 1354 / 800 / 578 measured, AR and EN; nav full/full/compact | DONE |
| AR mirrored, column at x = 0 +-1 | x = 0, EN right edge = viewport | DONE |
| Regions non-overlapping, inside viewport, no hscroll (36 samples) | asserted in all samples | DONE |
| Folding order; clamp; drawer < 560 | unit tests with boundary values; tool-only strip + drawer in component tests | DONE |
| Height-aware bottom (fallback-side / folded) at 960x600 | 960x600 combined: bottom none, calculator in bay; journal rows above footer 2/2 (was 0); `folded` when column cannot fit (component test only, no browser sample at < 856 px) | DONE / folded NOT browser-measured |
| State, focus, selection preserved | component tests (document, tool, calculator text, focus follows into bay); Playwright test keeps description and calculator display across 1366x768 -> 960x600 -> 1366x768 | DONE |
| Keyboard: splitter keys mirrored; Escape closes tool drawer | component tests | DONE |
| Calculator fully visible without scrolling in the bay (RM-5 acceptance) | NOT MET: pre-RM-5 box 377 px; column body scrolls inside; calculator reachable (bottom 592 <= 600 after scroll) | RM-5 |
| 5.  Native Windows/Tauri | not run | NOT VERIFIED |

## 4. Measurements (journal; accounts identical in the jsonl)
| Locale | Viewport | State | Nav | Editor x,y,wxh | Column | Tab section h | Bottom region | Calc in bay | Rows above footer |
|---|---|---|---|---|---|---|---|---|---|
| ar | 1920x1080 | tools | full | 326,69,1354x1011 | 0,69,320x441 | 370 | none | False | 2/2 |
| ar | 1920x1080 | combined | full | 326,69,1354x805 | 0,69,320x441 | 370 | 0,880,1680x200 | False | 2/2 |
| ar | 1366x768 | tools | full | 326,69,800x699 | 0,69,320x441 | 370 | none | False | 2/2 |
| ar | 1366x768 | combined | full | 326,69,800x612 | 0,69,320x441 | 370 | 0,568,1126x200 | False | 2/2 |
| ar | 960x600 | tools | compact | 326,69,578x681 | 0,69,320x441 | 370 | none | False | 2/2 |
| ar | 960x600 | combined | compact | 326,69,578x681 | 0,69,320x531 | 144 | none | True | 2/2 |
| en | 1920x1080 | tools | full | 240,69,1354x1011 | 1600,69,320x421 | 350 | none | False | 2/2 |
| en | 1920x1080 | combined | full | 240,69,1354x805 | 1600,69,320x421 | 350 | 240,880,1680x200 | False | 2/2 |
| en | 1366x768 | tools | full | 240,69,800x699 | 1046,69,320x421 | 350 | none | False | 2/2 |
| en | 1366x768 | combined | full | 240,69,800x597 | 1046,69,320x421 | 350 | 240,568,1126x200 | False | 2/2 |
| en | 960x600 | tools | compact | 56,69,578x714 | 640,69,320x421 | 350 | none | False | 2/2 |
| en | 960x600 | combined | compact | 56,69,578x714 | 640,69,320x531 | 144 | none | True | 2/2 |

Editor w 1354 / 800 / 578 in every tools/combined state. Bottom region at 1920 and 1366 stays docked (200 px) with the calculator clipped as before (RM-5).

## 5. Pinned geometry cases that change (protected files NOT edited; a separate owner-approved PR updates the pins)
All at 960x600, journal/accounts/commercial/settings, AR and EN: (a) `DF-01-no-side-dock` `bottom.w` state calc: pinned 720 -> measured null (no bottom region; 8 cases); (b) `DF-01-calculator-clipped` `calc.b` state calc: EN 675 -> 526, AR 691 -> 529 (8 cases; calculator now in the bay); (c) `DF-04-no-editable-row` journal: `jrnRowsAboveFooter` calc 0 -> 2, combined 0 -> 2; `secBottomOverlap` combined 63 -> 0 (6 cases). 1920 and 1366 pins unchanged; `DF-02` float aria-disabled unchanged (still pinned true). Geometry run on this head: 16 passed, 8 failed (the 8 journal/accounts/commercial/settings x AR/EN 960x600 tests, exactly these cases). New numbers are not DF-04 closure for the journal header (RM-6b) nor DF-01 closure (RM-5).

## 6. Limits and deviations
- `minEditorHeight` 440 derives from audit header 201/208 plus estimated line card (~96) and action bar (~56); it is a configurable constant, not a measured per-screen value.
- The tool bay has no real tool yet (calculator joins in RM-5); the bay is exercised by a test tool and by the fallback bottom region.
- Phone layout unchanged; a registered tool is not shown on phones until RM-5 defines it. Tool-only drawer leaves the sidebar non-inert (focus trap keeps Tab inside).
- R5's 205 px tool column not adopted (roadmap uses R3 320).
- Roadmap file `e2e-geometry/adaptive.spec.ts` not created: that directory is protected; the spec is `e2e-qa/toolColumn.spec.ts`.
- Screenshots opened and inspected: journal AR 960x600 combined, journal EN 1366x768 combined, accounts EN 960x600 combined (others not individually opened; numbers cover them). Assets: `evidence/rm-4/{reference,production,side-by-side,measurements,scripts}`, palette-quantized PNGs.
- Independent Opus review, Tauri compile check, GitHub CI: not run in this task.

## 7. Checks run on this head
typecheck OK; ui vitest 424 passed (25 files); web vitest 2761 passed (165 files); production build OK (built by the Playwright web server); \`check-qa\` OK; \`ci-guard --base origin/main\` no weakening; smoke Playwright 338 passed; e2e-qa workspace + calculator + shellHeight + toolColumn 48 passed; geometry gate 16 passed / 8 failed (exactly the pinned cases of section 5). Existing specs updated (not weakened): \`e2e-qa/calculator.spec.ts\`, \`shellHeight.spec.ts\`, \`workspace.spec.ts\` (calculator may be in the tool bay at 960x600), \`e2e/workspace-regions.spec.ts\` (1280x600 with status bar: bottom content in the bay, still exactly one). Defect fixed during the run: a height listener made a resize re-render before the width was re-measured and broke the 768 -> 820 tablet contract; the listener is now active only while the bottom region is visible. No desktop (Tauri) package exists in this tree (\`apps/\` has only web): Tauri build/compile NOT run.
