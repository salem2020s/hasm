# LW-M16 requests for Cloud or the lead

Source: `docs/evidence/lw-batch1/lw-m16/M-A/AUDIT.md`; updated for the refreshed base (a7bcfa4e).

| # | kind | request |
|---|---|---|
| C-1 | permissions | `company.receivables.view` and `company.cheques.view` are in no preset role (cheques-receivables-read.md:9): the ageing and cheque screens are unreachable for a normal user until Cloud grants. No new preset grants were made by Local. |
| C-2 | gated | Statement route answers `501 statement_source_not_registered` in production (receivables-statement.md:17): the UI renders the gated state (tested) until a source is registered. |
| C-3 | wiring | STALE for numbering register; mapped routes were not re-verified here for movement, daily transactions, tracking reports, document flow, bank-reconciliation report. |
| C-4 | documentation drift | DS-01 section 2 status cells are stale or UNCONFIRMED (see audit table). |
| C-5 | unlock | SUPERSEDED: the continuation instruction authorises the slices below. |
| C-6 | transport | `@hasm/api-client` exposes no generic GET or file download. Screens take an injected `ReportTransport { getJson(path), download?(path) }` (pages/Lw16/kit/reportSpec.ts). Cloud supplies an authenticated implementation that throws `ApiError` on non-2xx. |
| C-7 | messages | `messages.ts` is Cloud-owned. Merge `lwb1Ar` / `lwb1En` from `pages/Lw16/kit/catalog.ts` into the catalog; until then the shared test `messages.test.ts` "defines every literal translation key" will fail for these keys. Files: `messages.lwb1.common.ts`, `.numreg.ts`, `.reports.ts` (`.index.ts` is intentionally empty). |
| C-8 | routes/menu | Route, menu entry, permission, width and view id registration for: `numbering-register`, `receivables-statement`, `receivables-ageing-export`, `inter-branch-clearing-balance`, `commercial-reconciliation`, `stock-valuation-export`, `cheque-report` (components in `pages/Lw16/*`). `cheques-receivables-read` already exists in `pages/chequesReceivables`; not duplicated. |
| C-9 | contract gap | `document-movement-report.md` does not specify the `groups[]` fields; that slice is NOT built. |
| C-10 | not run | Playwright, geometry checks, screenshots and real-browser Arabic review: NOT RUN. No human Arabic sign-off (Q-UI-001/002 OPEN). |
| C-11 | not built | Only the document-movement slice is unbuilt (C-9). Built since: bank reconciliation report (`pages/Lw16/bank-reconciliation-report`, `messages.lwb1.bank.ts`; 4 tests; gated state, matches-not-listed notice), operational reports (`pages/Lw16/operational-reports`, `reports/{branch-summary,cost-center-summary,tax-report}`, `messages.lwb1.operational.ts`; 5 tests), tracking reports (`pages/Lw16/tracking-reports`, 3 routes under `stock-tracking/reports`, `messages.lwb1.tracking.ts`; 6 tests), document flow (`pages/Lw16/document-flow`, route `commercial-documents/{id}/flow`, `messages.lwb1.flow.ts`; 3 tests), daily transactions (`pages/Lw16/daily-transactions`, route `document-reports/daily-transactions`, `messages.lwb1.daily.ts`; 4 tests). |
| C-12 | docs | PAGE-PATTERNS 6a/6b notes in the repository are outdated relative to the kit. |
