# UI roadmap slice 2: Adaptive Workspace hardening

Scope: `docs/UI-DESIGN-IMPLEMENTATION-ROADMAP.md` row 2. Baseline: the owner-approved Codex "HASM Revision 3 Final" package (`adaptive.css`, `adaptive.js`, `screenshots/*`), reimplemented on the production architecture (WorkspaceFrame, AppShell, PreferenceStore from W1/W2). Frontend only: no backend, calculator redesign, pagination or terminology changes. One shared implementation for Web and Tauri.

## 1. What main already did (measured before changing anything)

| Area | State on main |
|---|---|
| Regions (secondary, bottom, status), splitters, collapse, Focus Mode, persistence | Done (W1/W2). The main content is rendered once, in a fixed DOM position: no remount on region changes. |
| Learning + Information share the secondary region (Tabs), Calculator + Widgets share the bottom region | Done (W2). Panels stay mounted when switching tabs. |
| Responsive rule | One media query, `max-width: 48rem` (viewport). Below it navigation and panels are drawers; above it everything is docked, whatever the real width. |
| State preservation tests | Existing tests cover region show/hide/collapse and the phone drawer. Nothing exercised the real width or combined tool states. |

## 2. Original gaps addressed by slice 2

1. Layout decisions use the viewport, not the width the workspace actually has. With a 320px panel at 960px the editor was about 400px wide and nothing folded.
2. No navigation fold: the 15rem sidebar always took its width (package: icon rail first).
3. No width-driven panel rule: a docked panel never became a drawer; a 640px panel could leave the editor unusable (package: minimum editor width 560).
4. A drawer entered because of width must fold rather than close (package: Escape folds, state kept), and focus must return to the field the user was in even when the browser already blurred it because the page became inert.
5. Page content queries (`@media`) saw the viewport, so a docked panel did not narrow content layouts (package: container queries on the editor column).
6. Bottom region height cap was 50vh (package: 34vh).
7. No tests for the width/panels/tools combinations, and no 960x600 captures.

Not in scope, recorded: floating / side-docked calculator (package feature; needs a calculator redesign), the package's "Panel width" slider (HASM keeps the W1 splitter), table-to-card reflow of journal lines at 850px (belongs with the journal screen slice), a persisted "collapse navigation" preference (needs a new preference key; a follow-up).

## 3. Rules implemented (pure state machine `packages/ui/src/adaptiveLayout.ts`)

Input: measured shell width (ResizeObserver on `.app-shell`), phone flag, Focus Mode, secondary {visible, collapsed, size}, bottom {visible}. Output: modes of navigation, secondary and bottom. Constants mirror the package: editor preferred 620, minimum 560, folded strip 44, rail 56 and expanded navigation 182 CSS px after the F-1 owner decision.

1. Navigation folds first: if `width - 182 - panel < 620` with a panel docked, or `width - 182 < 560` with none (the 768 px phone cutoff is covered by `e2e/mobile-shell.spec.ts`), the sidebar becomes a 56px icon rail. A click on the rail or the top-bar menu button opens the full menu as the existing modal drawer (focus trap, Escape, focus return).
2. A docked panel becomes a modal drawer, at its chosen width (max 90vw), when `width - navWidth - panel < 560`. Escape or the backdrop folds it (collapsed strip, state and content kept); the close button hides it.
3. A folded panel is a 44px strip and never a drawer. The bottom region is always docked under the editor (max 34vh) and never changes the nav/panel decision.
4. Focus Mode hides navigation and panels (state untouched). Phone viewport (48rem) keeps the previous drawer behaviour unchanged. An unmeasured width (no layout engine, first paint) folds nothing.
5. No remount: the drawer/dock/rail changes only classes, attributes and CSS; the editor subtree and each region's content stay at the same position in the React tree. Tests assert DOM node identity, value, selection, filter, checkbox, calculator display and panel state across widths and tool combinations.
6. Page content adapts to its container (`.app-main` and, while a panel is docked, `.workspace-main`, container name `work`) for the content rules that were phone-only media queries.

## 4. Deviations from the package (justified)

| Deviation | Why |
|---|---|
| Panel width via the existing keyboard/pointer splitter, not a slider | W1 production control, already accessible and tested. |
| Calculator stays in the bottom region (no side/floating dock) | "No calculator redesign" bound of this slice; the folding rules treat the bottom region as the package's bottom dock. |
| Drawer is a full-height modal with backdrop and the top bar inert; package keeps the header active | One consistent modal pattern with the phone drawers; the close/fold controls are in the drawer. |
| Rail click opens the menu drawer (package expands the sidebar in place) | Expanding in place would squeeze the editor below the minimum the rule protects. |
| No persisted "collapse navigation" toggle | Needs a new preference key and server whitelist (backend); recorded as follow-up. |
| Drawer is at most 90vw wide (package: 80% of the shell) | The drawer is a viewport-level modal with a backdrop, so the visible strip of the dimmed page is measured against the window, and 640px must stay reachable at 960px. |
| One content breakpoint (`@container work`, 48rem) instead of the package's 1080px and 850px steps | HASM screens already have one phone rule set; moving them to the container keeps their tested behaviour and only changes what they measure. The two package steps belong with the journal/table reflow slice. |
| Bottom region is capped at 34vh also at 960x600 (about 204px) | Package rule; the region body scrolls, and the editor keeps two thirds of the height. The user can fold or close it. |
| Preferred editor width is 620 beside a panel and 560 with none | Docked tools compete for space. The 560 px editor minimum applies before panels adapt. |
| Adjustable tool column | F-1 supersedes the original slice's splitter-only decision. The tool column defaults to 320 CSS px, and the existing keyboard/pointer width slider retains the 240–640 px range. |

### F-1 and F-3 owner reconciliation

- **Navigation.** The R5 lab used a 154 px expanded navigation and a 128 px reduced navigation. The previous production shell used 240 px expanded. F-1 selects the R3 182 px expanded navigation and 56 px icon rail. At 960×600 with tools docked the workspace uses the rail. The mobile drawer cutoff remains 768 px.
- **Tools.** The R5 lab used a 205 px tool column and 170 px in its reduced layout. F-1 selects the R3 320 px default and retains the adjustable 240–640 px production slider. Dock and drawer decisions still preserve the 560 px minimum editor width.
- **Operational content.** At 1920 px without tools, the 182 px navigation yields a 1738 px operational editor and the content fills 100% of it. DF-03 still pins both 1680 px from the previous 240 px navigation and 100% coverage. An owner-authorized width-pin decision is required to reconcile the gate.
- **Information height.** F-3 supersedes R3 RG-4's fixed 28% height budget. The panel uses spare visible height after reserving the tool bay, with a keyboard-scrollable viewport when its content exceeds the budget. At 1366×768 and 960×600, the docked calculator still causes partial rows at rest. The follow-up is tracked in the evidence record.

[Owner decisions D-610 and D-612](OWNER-DIRECTIVE-RECORD-2026-12-13.md#conflicts-and-escalations) · [AR/EN measurements and comparisons](QA/design-fidelity-audit/evidence/ui-f1-f6/README.md)

## 4a. Coordination and stability rules (review of PR 416)

- One modal drawer owns the page at a time. If the window shrinks while the menu drawer is open and the panel becomes a drawer, the menu yields in the same render, so focus moves into the panel and Tab/Escape work. Page scroll is locked through one reference-counted lock (`scrollLock.ts`), so any close order unlocks it.
- Hysteresis: once folded, the navigation and the panel need 24px more room to unfold (`ADAPTIVE_LIMITS.hysteresis`), so a scrollbar appearing or disappearing at the 560/620 boundary cannot make the layout flap. Folding is never delayed.
- When the phone breakpoint flips, the render that still holds the previous width neither uses nor leaves hysteresis memory (otherwise 768 -> 820 stayed on the rail; caught by `e2e/mobile-shell.spec.ts`, pinned by a component test).
- Folding a docked panel that holds focus moves focus to its fold button. After a drawer is dismissed, focus returns to the element that was focused when it opened; this was verified in real Chromium (the browser still reports the field as focused when the drawer effect runs, so no extra tracking is needed; an earlier `lastFocus` fallback was removed as dead code after mutation testing showed no test, jsdom or browser, needed it).

## 5. Verification

Unit: `adaptiveLayout.test.ts` (11 tests: thresholds, wide panel, folded strip, bottom, Focus Mode, phone, unmeasured, monotonicity). Component: `WorkspaceAdaptive.test.tsx` (shell with regions) and `apps/web/src/adaptiveWorkspace.test.tsx` (real App, real Learning, Information and Calculator panels, unsaved notes editor), each in English LTR and Arabic RTL. Visual: `e2e-qa/workspace.spec.ts` captures the journal screen with every tool combination at 1920x1080, 1366x768 and 960x600 in both locales (`WORKSPACE_VIEWPORTS`; the existing screens keep their two sizes). The result of the runs is in the pull request description.
