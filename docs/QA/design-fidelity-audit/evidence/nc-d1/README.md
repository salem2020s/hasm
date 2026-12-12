# Notification Center and stock movement UI verification

This batch implements dependency-ready NC-S5/S6 and D1 from main `d9f526ae`. The preceding L7 and routine-import work remains on its original branch and draft PR #751.

## Design comparison

The left side of each sheet summarizes the approved written layout. The right side shows the locally served production bundle in Chromium with synthetic records. The design handoff contains written specifications for these screens. The comparison uses those requirements as its reference.

[Notification Center design](https://github.com/salem2020s/hasm/blob/b3d0d7d736c2fc08aeb9e53e493378f99b8bbeda/docs/QA/design-fidelity-audit/evidence/ui-modernization-followups/notification-center.md) · [Stock movement design](https://github.com/salem2020s/hasm/blob/b3d0d7d736c2fc08aeb9e53e493378f99b8bbeda/docs/QA/design-fidelity-audit/evidence/ui-modernization-followups/stock-movement.md) · [Merged NC contract](../../../../api-contracts/notification-center.md)

| CSS viewport | Arabic RTL | English LTR |
|---|---|---|
| 1920×1080 | [Approvals and stock subtotals](comparison-ar-1920x1080.jpg) | [Approvals and stock subtotals](comparison-en-1920x1080.jpg) |
| 1366×768 | [Approvals and stock subtotals](comparison-ar-1366x768.jpg) | [Approvals and stock subtotals](comparison-en-1366x768.jpg) |
| 960×600 | [Approvals and stock subtotals](comparison-ar-960x600.jpg) · [Alerts](alerts-ar-960x600.jpg) · [Activity](activity-ar-960x600.jpg) | [Approvals and stock subtotals](comparison-en-960x600.jpg) · [Alerts](alerts-en-960x600.jpg) · [Activity](activity-en-960x600.jpg) |

## Scope and verification

| Requirement | Production behavior |
|---|---|
| Company-scoped unread | The shell shows the unread count and handles partial or truncated responses. Summary refresh runs sequentially while visible and after a confirmed source decision. Company changes clear the panel and invalidate previous requests. The company chooser loads count-only results on demand. |
| Approvals, My requests, Alerts | The existing source screens own decisions. The inbox displays permission-scoped server results, has keyboard tabs and shared pagination, and omits the Security category until S4 is available. |
| Seen and mute preferences | Company-specific reads and writes use the existing preference route and revision headers. Opening the panel leaves read state alone. |
| Deep links and activity | Exact allowlisted paths open the existing source editor and its ordinary authorization. Forbidden and missing linked records share a generic message. Activity loads on demand after the source read and displays the server's events, stages and decisions. Imports use their existing history. For users other than the signed-in actor, the UI shows a neutral label unless a permission-scoped display name is available. |
| D1 | Group and warehouse subtotals cover the whole filtered report. The item tab shares detail paging and retains each displayed item's all-matching-warehouses subtotal. Mixed-unit rows retain the amounts and suppress the quantities. |
| D9/D10 | Tracked with Claude on Issue #741. Approval request ID wiring awaits the lead's confirmation of the exact approved frontend flow. |

## Local results

- Frontend and E2E typecheck, production build, QA and documentation checks passed.
- 118 API-client tests and all 574 focused Web regressions passed.
- Six Notification Center and stock browser cases passed, with targeted axe checks in both languages and all three viewports. Eight calculator cases also passed. The geometry executed-run check passed all 24 cases without skips or retries.
- All 35 focused smoke, workspace and transport parity cases passed across the initial and focused reruns. The wire assertions require the summary request after confirmed reauthentication and forbid it while the shell is locked.
- Six real-backend cases passed against the production bundle, HTTPS API and disposable PostgreSQL 16. These covered the four import cases, company notification preferences and a neutral activity refusal, and the scoped stock report and authorized document history.

Conditional summaries work wherever the browser can read the response's `ETag`. Current split-origin CORS exposes `Retry-After` only, so the client uses ordinary re-fetching in that deployment. The real API confirmed a bodyless 304 when given the tag. [Backend coordination on Issue #741](https://github.com/salem2020s/hasm/issues/741#issuecomment-7646159236)

Native Windows/Tauri rendering and manual screen-reader testing were outside the local run. The browser parity cases exercised both client transports.
