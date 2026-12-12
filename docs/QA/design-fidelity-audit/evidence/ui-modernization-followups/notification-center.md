# Notification Center design for NC-S5 and NC-S6

Design handoff for a future implementation after the backend lands. This branch contains no Notification Center routes, preferences, client calls or feature activation. Specification source is the [contract at `bb491cc5`](https://github.com/salem2020s/hasm/blob/bb491cc583653510b29786fab8f4b38ee54800be/docs/api-contracts/notification-center.md) and the [NC phase plan](../../../../PHASE-NOTIFICATION-CENTER.md).

## S5 · Shell and inbox

Place an icon button at the inline end of the signed-in top menu with the localized accessible name “Notifications” / “الإشعارات”. Add a textual unread count when available, with an explicit partial or unavailable state. At desktop widths it opens an inline-end dialog overlay, preserving the workspace width. Use the shared dialog focus management, Tabs, DataTable and Pagination. At 960×600 and below, the dialog takes the available width and its body scrolls vertically. The title, close control, active tab and pager remain accessible. The trigger shows expanded state, opening focuses the heading, Escape closes and focus returns to the trigger. When opening a document, close the dialog and move focus to the destination heading after the route resolves. In Arabic the overlay opens from the left, while document numbers, currency codes and dates stay isolated.

| Tab | Arabic | Primary layout |
|---|---|---|
| Approvals | بانتظار قراري | Source filter, reference and kind, submitter where resolvable, submission time, optional amount and stage, then Open. |
| My requests | طلباتي | Source filter, reference, status, last change, applicable rejection note, then Open. Explain the contract’s 30-day decision window and that this view covers the source records currently retained in eligible states. |
| Alerts | التنبيهات | Low-stock item and warehouse, on hand, minimum, shortfall and base unit, then Open stock balances. |
| Security | الأمان | Reserved for S4. Omit the live tab and unread category until the security feed and its authorization are available. |

The initial selected tab is Approvals. Filter and paginate only the active view. Display loading, empty, retry, unavailable sources and truncated sources distinctly. A truncated source makes its counts lower bounds. An unavailable source has no count. Never describe a partial response as “All caught up”. Keep dates and exact decimal strings in existing HASM display conventions without converting amounts to JavaScript floating point.

**Summary and freshness.** Fetch the selected company summary with its ETag. Run one sequential refresh on visibility/focus, every 60 seconds while visible, and after a confirmed own decision. Coalesce simultaneous triggers, keep the same-company state on 304, and avoid immediate retries on 429. Cancel or fence pending requests on company change, sign-out or session invalidation. Clear the previous company’s visible data and ETag, and confirm the new session company before showing new data. Do not fetch the cross-company endpoint in this polling loop. Load its count-only view on demand in the company chooser. “Second factor required” and “Unavailable” have no zero-count badge. Company selection and MFA keep their existing flow.

**Read state.** Opening the panel does not mark items seen. “Mark all seen” writes the selected company’s existing `notificationsSeen` preference using the request’s revision, a UTC time at second precision and the current summary’s alert digest when available. Skip a seen write if the summary cannot be safely obtained for the current company. Mute categories through the existing `notificationsMute` preference. A muted category keeps its rows and total and shows a mute state. Re-read preference state after a stale revision refusal and re-poll after a confirmed write. Saved preferences are per user and per company.

## S6 · Source navigation and activity

Use an allowlist keyed by source. Reconstruct the expected router path with a validated ID and verify it matches the returned link. Route list-only requests (fiscal reopening, flow mode, commercial accounting, attachment retention, low stock) to the existing allowlisted screens and never infer an ID page from them. For import, the contract emits `/company/imports/{id}` while main opens `?batch={id}`; S6 must bind this link to the current batch route or add a shared alias after agreement with Claude. Each document is authorized through its own GET. An inaccessible or deleted record shows the same neutral “This document is unavailable” / “هذا المستند غير متاح”. Preserve normal source access checks and source-owned decisions. Inline approval is outside S5/S6 and remains a separate E3 decision.

Add an Activity / النشاط tab or section after the normal authorized document loads. Use the document’s existing status label, stage progress when present, recorded decisions with notes, and the chronological event list. Resolve actor names through the existing permission-scoped lookup with a neutral fallback. The supported types are journal, commercial, stock document, stocktake, cash voucher, and cash transfer. Hide attachments while `attachmentsSupported` is false. Imports keep their existing events view and list-only sources keep their own history.

## Implementation acceptance after backend merge

- Exercise 1920×1080, 1366×768 and 960×600 in Arabic and English. Verify keyboard opening and dismissal, focus return, arrow-key tabs, named pagination, internal overflow and accessible badge announcements.
- Cover 200, 304, unavailable or truncated sources, 429, network retry, hidden-tab polling and a company change during a stale response or preference write. Confirm only one polling request starts per trigger window.
- Verify recognized and invalid links, workspace focus after navigation, indistinguishable unavailable records, activity authorization, ordered events, missing notes, unsupported attachments, and an existing source decision followed by one refresh. Check the security tab stays dormant while S4 is absent and that the D-214 cash gates remain intact.
