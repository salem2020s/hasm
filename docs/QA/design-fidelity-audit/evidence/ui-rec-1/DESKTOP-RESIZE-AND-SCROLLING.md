# Owner requirement for desktop resizing and bidirectional scrolling

Owner directive 2026-12-06. Coordination issue #551. Proposed canonical insertion text for Claude's documentation lane. The requirement applies to every existing and future shared screen, workspace, form, table and report.

## UI/UX specification and shared UI standard

Use available space for operational content at large widths. Maintain semantic field sizes, readable text and bounded simple settings, dialogs and reading content. Adapt navigation, optional tools and layout to available workspace. Reflow first, preserving workflow and readability. The narrow journal editor must reflow its lines as specified by REQ-JRN-3 and RM-6a. When necessary, let a wide form scroll within its workspace or a wide table scroll within its own viewport. Preserve all business information, values and actions.

One logical owner controls horizontal scroll per overflow scope. Keep its accessible horizontal control reachable at the block end of the visible content area whenever the active scope overflows, including with a long document or table. Use normal platform scrolling and reveal the full range in LTR and RTL. Avoid duplicate controls, including competitors between a wide table and a workspace bar. Show vertical scrolling when needed and allow keyboard access to content beyond the visible area. Navigation, menus, workflow actions, totals and window controls remain reachable. Hide unnecessary scroll controls when content fits. Use the same architecture for Web and Tauri.

Resize and scroll preserve unsaved drafts, selected accounts and items, active tabs, filters and calculator state. Keep the same mounted document, focused control and selection through resizing and scrolling. A user-opened modal that takes focus must restore the original logical focus and selection on dismissal. A resize-driven modal must also restore focus when dismissed or when the layout returns to its prior mode. Resizing is presentational and never creates business writes.

## Implementation checklist

- Survey shared scroll owners and all special table wrappers. Prefer the standard shared scroll area for wide forms and shared table components for scoped overflow. Verify focus accessibility for read-only wide tables.
- Preserve semantic widths and reflow at the available content width, after navigation and optional tools. Preserve the existing rem-based roles and local content relationships.
- Treat horizontal scroll reachability as independent from vertical document length. Verify both logical endpoints and any sticky header, footer, or action bar. Avoid bars outside the relevant visible area or obscured by sticky actions.
- Exercise all supported calculator placements, Learning Mode, Information Panel, collapsed navigation, workspace tabs where available, and Focus Mode. UI remounts, lost focus, value loss and unexpected business requests are regressions.
- Integrate with RM-6a, RM-5 and RM-6b constraints, existing geometry infrastructure, and a dedicated shared scroll slice. Preserve existing baseline pins until coordinated with Claude.

## Additions to the Definition of Done

These checks supplement the existing G1–G8 gates. All eight continue to apply, including G4 business-row and action visibility and G5 reflow and overflow. No additive check relaxes a current gate.

| Gate | Required evidence |
|---|---|
| Width and readability | Operational workspace use measured at each required size; semantic minimums respected; no unnecessarily stretched inputs; no missing essential columns or actions. |
| Horizontal axis | Measure viewport width, scroll width, scrollbar rect and both logical scroll extremes. If overflowing, the active horizontal control is reachable on first display of the relevant workspace/table without traversing all vertical content. Exercise left/right by keyboard and pointer in AR and EN. No document-wide overflow where local scrolling is intended; no duplicate horizontal controls. |
| Vertical axis | Populate long forms and tables, use keyboard and scrollbar to reach last row, fields, totals and actions, and verify an essential sticky action is never an unrecoverable obstruction. No needless nested vertical scrolling. |
| Dynamic resize | Test 2560×1440, 1920×1080, 1600×900, 1366×768, 1280×720, 1024×768 and 960×600, plus any smaller officially supported desktop sizes. Exercise maximize → restore → minimize workspace → restore. Use realistic many-row and many-column fixtures. |
| Preservation | Compare open document/component identity, draft, account/item selection, filters, tabs, calculator history/state, programmatic focus/selection and allowed side effects before and after each transition. Assert no unintended financial writes. |
| Release layers | Retain screenshots, exact head, geometry and automated regression tests. Report browser with synthetic and real backend separately from native Windows/WebView2 UI, actual system scrollbars, keyboard and assistive-technology evidence. |

The supported Windows desktop minimum at the audit baseline is 960×600. An 800×500 Chromium probe is additional stress evidence. It does not change the supported Tauri window range.
