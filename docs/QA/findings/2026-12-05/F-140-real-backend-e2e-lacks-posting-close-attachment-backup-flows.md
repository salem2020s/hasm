# F-140 - Real-backend E2E covers no posting, reversal, period-close, attachment or backup flow

- **Finding ID:** F-140
- **Severity:** Medium
- **Classification:** Improvement opportunity
- **Area:** 2 - missing unit/integration/concurrency/E2E coverage
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0
- **Affected components:** `src/frontend/e2e-fullstack/specs/` (7 specs), `docs/E2E-FULLSTACK.md:27-40`, `docs/VERIFICATION-BACKLOG.md:13` (V-7)

## Evidence
- The only real-stack specs are `e2e-001-startup`, `-002-authentication`, `-003-company-access`, `-004-master-data` (one chart account), `-005-import-approval` (chart import, non-posting), `-006-fail-closed` (403/refusal probes only), `-007-mobile-web`.
- `docs/E2E-FULLSTACK.md:38`: "no stock read is possible; an account import cannot write ..." (seed has no warehouse, the Company Administrator gets 403 on stock endpoints).
- `docs/VERIFICATION-BACKLOG.md:13` V-7 records only "journal, pagination lists, preferences and the assistance guide" as missing real-backend scenarios.
- All other screens (about 50 hash routes in `App.tsx`) are exercised by vitest (rendered through `renderApp` with a mocked api-client) and by the mocked Playwright suites `src/frontend/e2e*/`, never by browser -> React -> ASP.NET -> PostgreSQL. I verified per route: each route has at least one `#<route>` reference in a `*.test.tsx`; `/company/fiscal-closing`, `/company/approval-policies`, `/company/numbering`, `/inventory/accounting`, `/accounting/statements`, `/accounting/statement-mapping`, `/inventory/units`, `/account/security`, `/accounting/report-center`, `/admin/party-proposals`, `/account/notes` have no Playwright reference at all.

## Impact
The business-critical write paths that ship in Release 1 (journal posting and reversal, stock posting and reversal, fiscal soft/final close and year-end closing, cash voucher/transfer approval, attachment upload/download, backup/restore) are proven in the backend integration suites (strong: see the Coverage log) but the UI-to-API contract for them (If-Match/ETag header wiring, 412 conflict dialog, error-code to message mapping, cookie vs bearer transport) is only proven against hand-written mocks. A drift between the mock api-client and the real endpoint (header name, body shape, status code) would pass CI. V-7 is already known for the journal; the other flows are not recorded.

## Recommended action
Extend `docs/E2E-FULLSTACK.md` / V-7 and add real-stack scenarios (new specs E2E-008...), seeding a warehouse and a second user through the existing harness SQL/`support.ts`.

## Owner approval required
No (test-only, routine). Protected CI files are not touched unless a new workflow is needed (the existing `e2e-fullstack.yml` runs the folder).

## Confidence
High that the specs do not cover these flows (read all spec names and `docs/E2E-FULLSTACK.md`); medium on the severity (the contract is partly pinned by `EndpointConstraintMatrix*` and api-client tests).

## Proposed verification tests
1. E2E-008 journal: create draft in UI, submit, independent approver approves, post, read the number back through the API; stale second tab then edits -> UI shows the 412 conflict message.
2. E2E-009 stock: seed warehouse + item, receipt posts, issue posts, reversal; assert on-hand and ledger through the API; viewer gets a disabled button and 403 on direct call.
3. E2E-010 period: soft close March with an unposted entry -> UI shows `period_close_blocked`; post, close, then a posting dated in March is refused in the UI.
4. E2E-011 attachment: upload PDF to a party, download byte-equal, remove with reason, outsider 403.
5. E2E-012 cash voucher: draft -> submit -> approve -> post with a second user (the dual-role refusal path).

## Duplicate check
Searched `docs/E2E-FULLSTACK.md`, `docs/VERIFICATION-BACKLOG.md`, `docs/ROADMAP.md`, `docs/INTEGRATION-STATUS.md`, `docs/RESTART-HANDOFF.md` for e2e/journal/stock/fiscal gaps. Only V-7 (journal, pagination, preferences, guide) and the stock-read limitation (E2E-FULLSTACK.md:38) are recorded; posting/reversal/close/attachment/backup/cash approval are not. Partial overlap with V-7 for the journal item only.
