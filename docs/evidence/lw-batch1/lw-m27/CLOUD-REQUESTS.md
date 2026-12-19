# LW-M27 requests for Cloud

Delivered: cheque-due alert view `src/frontend/apps/web/src/pages/Lw27/cheque-due-alerts/` over `GET /api/v1/company/inbox/alerts?source=cheque_due` (notification-center.md). 6 vitest tests passed (targeted run with the Lw16 suites, 67 total), typecheck clean. Texts in `messages.lwb1.alerts.ts` (registered in `pages/Lw16/kit/catalog.ts`, same Cloud merge as lw-m16 C-7).

For Cloud:
1. Provide the same authenticated `ReportTransport` as lw-m16 C-6; route, menu entry and width registration for `cheque-due-alerts`; the permission shown is `company.cheques.view` (display probe only, the server decides per branch).
2. The notification-center indicator, inbox, my-requests, summary polling and the cross-company counts are NOT built: the contract's summary/preferences interplay needs the shell (App.tsx, shared packages, preference client), outside Local's paths. Recorded as N-19.
3. Playwright, geometry and screenshots NOT RUN; no human Arabic sign-off (Q-UI-001/002 OPEN).
