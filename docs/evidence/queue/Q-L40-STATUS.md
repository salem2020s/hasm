# Q-L40 STATUS (A7-M1 business-date default, A7-M3, BR-27-2 draft retention)

| Field | Value |
|---|---|
| Work item | Q-L40 |
| Responsible agent | Local agent A |
| Working branch | local/q-l40-date-drafts (from integration head 0b5307b37) |
| Status | DELIVERED (Opus review follows; see commit SHA in the report) |
| Environment | own `npm ci --offline`; `readlink -f node_modules/@hasm/api-client` and `@hasm/ui` point into this worktree |

## 1. A7-M1 and A7-M3 (ExchangeRates)
- NEW `companyToday(timeZone, now?)` in `format.ts`: the company-zone calendar date (`yyyy-MM-dd`), built on the same `zonedParts` as every date helper (null or unknown zone = UTC), the client counterpart of `FiscalCalendarService.TodayAsync`. No accounting rule added.
- `ExchangeRates.tsx`: "Effective from" defaults to `companyToday(useDisplayFormat().format.timeZone)`; it follows the zone while the field is untouched and never overrides a date the user typed; the field stays visible, required and editable. A7-M3: `toLocaleString()` replaced by `formatDateTime(..., format)`; the now-stale allow-list entry for that file was removed from `numberPolicy.test.ts` (the list only shrinks).
- Tests: `format.test.ts` (company zone, 2026-12-17T22:30Z -> 2026-12-18 in Asia/Damascus, the 21:00Z boundary, null and unknown zone = UTC, western zone a day behind, month end); `ledger.test.tsx` (UTC+3 00:00-03:00 default, unset zone default, typed date kept when the zone arrives later).
- Other fields with the same UTC-default pattern (listed, NOT changed: they feed journal date/period and report ranges and each needs its own check against existing expectations): `Journal.tsx:135` (entry date) and `:101` (date prompt), `CashMovementReport.tsx:17`, `FinancialStatements.tsx:22`, `LedgerReports.tsx:20`, and the expectation in `journalGuide.test.tsx:228`. Browser-local (not UTC) date, correct only when device zone equals company zone: `cashDocs.tsx:18` (used by `CashTransfers.tsx:27`, `CashVouchers.tsx:38`). Source: review record R-1/section 4.

## 2. BR-27-2 (syncEngine)
- `switchScope(next, { wipeOthers?: boolean })` and `logout({ wipe?: boolean })`: DEFAULT is keep. `wipeOthers`/`wipe` delete only on an explicit `true` (the user chose to delete). Unsent drafts stay in the store under their own user, company and server scope; the engine only reads and writes the scope it is bound to, so another user or company never sees them.
- Existing tests that asserted the unconditional wipe were changed to request the wipe explicitly (stale against decided Q2, not weakened); new default-keep tests: logout, different user after logout (no send, cannot discard), different company, switch keeps others, same user returning gets drafts back and sends them, explicit `false` keeps, store spy proves wipe/wipeOthers only on request, corrupted store (logout and switch never delete; read failure reported, nothing deleted).
- NOT built: the sign-out prompt (WP-C27-7 visual part, HELD with BR-27-3 composition root): nothing calls `createSyncEngine` from a sign-out path yet; with the default now keeping, wiring it is no longer blocked by the wipe, but the "keep or delete" prompt and the account-disabled wipe (PHASE-4.7) stay held. The native (Tauri) store was not changed or run.

## Commands (real results)
- Focused: `syncEngine.test.ts` + `format.test.ts` 61 passed; `ledger.test.tsx` 55 passed; `numberPolicy.test.ts` 36 passed.
- Mutation probes killed: company zone replaced by UTC in `companyToday`, zone-follow guard removed, `wipeOthers` made default, `wipe` made default, `wipe: false` treated as wipe, `wipeOthers: false` treated as wipe. One equivalent mutant (initial state `new Date()...`) survives because the effect re-seeds the untouched field on mount.
- api-client full vitest 23 files, 418 passed; `tsc -p .` 0. Web full vitest (before the numberPolicy fix): 208 files, 6 failed, 3357 passed; the 5 `errorCodes.test.ts` failures are the open Q-L38 requests, the 6th (numberPolicy allow-list) was caused by this change and fixed; web `tsc --noEmit` 0; `npm run build` OK; `check-qa` OK. The web suite was not rerun in full after that last fix (only `numberPolicy.test.ts`, 36 passed).
## NOT RUN
Playwright, hosted CI, native Tauri store, real backend, desktop UI prompt.

## Review delta (M1, L1)
- M1: `ledger.test.tsx` "C8 A3 second half" (slow settings, untouched field: 2026-12-17 then 2026-12-18 when the zone arrives). Mutation: removing the zone-follow `useEffect` in `ExchangeRates.tsx` now fails exactly this test (ledger 56 tests: 1 failed, 55 passed); with the effect `ledger.test.tsx` + `format.test.ts` 73 passed.
- L1: `format.ts` comment reworded (same as `TodayAsync` for a configured zone; UTC for no or unknown zone per C8 F-4 and D-278 (3), whereas the server returns null or throws).
