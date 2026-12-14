# Contract: receivables statement and ageing export (Phase 3.17 R2 / 3.23 d, LW-M6/P3)

Read-only, non-posting, `Cache-Control: no-store`, company ONLY from the session (a `companyId` parameter is refused). Not changed: `GET /receivables/open-items` and `GET /receivables/ageing` (wired, see `cheques-receivables-read.md`).

Order of checks (both routes): 401 -> 409 `company_not_selected` -> `company.receivables.view` held anywhere (403 `forbidden`, BEFORE any parameter) -> unknown or malformed parameter (400 `invalid_request` with `fields`) -> authorization of the engine (branch-scoped view) -> result. No separate export permission exists (NEEDS N-6): the view permission plus the shared export gate (429 `export_busy|export_rate_limited`, 409 `export_too_large`, audit of every file) apply.

## GET /api/v1/company/receivables/ageing/export
Parameters: `kind` (`receivable`|`payable`, required), `asOf` (`yyyy-MM-dd`, default today UTC), `buckets` (comma list, default 30,60,90; validated by the engine), `partyId`, `branchId`, `format` (`csv`|`xlsx`|`pdf`, REQUIRED, else 400 `format_required`), `columns`, `lang` (`ar`|`en`). Same engine, same branch scope as the screen: a branch-limited caller's figures never include a hidden branch.
File `<kind>-ageing-<asOf>.<ext>`; `reportId` `receivables-ageing` / `payables-ageing`. Columns (keys): `partyId`, `currency`, `current`, one band per bound (`1-30`, `31-60`, `61-90`, ...), `over_<last>`, `noDueDate`, `total` (Money). One detail row per party and currency, then one `Total` row per currency (never added across currencies). Basis: DUE date; an item with no due date is only in `noDueDate` (Q-R7, PHASE-3.17).

## GET /api/v1/company/receivables/statement
Parameters (all required except the output ones): `kind`, `partyId` (non-empty guid), `currency` (3 letters), `from`, `to` (`from <= to`, else 400 `statement_period_invalid`), optional `format` (absent = JSON), `columns`, `lang`.
JSON: `{ kind, partyId, currency, from, to, opening, closing, lines: [{ date, documentId, reference, amount, balance }] }` (exact decimal strings `0.######`; `amount` is the SIGNED movement; `balance` the running balance). ONE currency per statement: a source that returns another currency is refused `409 statement_currency_mismatch`.
File `<kind>-statement-<from>-<to>.<ext>`; `reportId` `receivables-statement` / `payables-statement`; columns `date`, `reference`, `documentId` (not default), `amount`, `balance`; rows: opening balance (Subtotal), one Detail per movement, closing balance (Total).

### Availability (IMPORTANT for the UI)
Production registers NO statement entry source: `IStatementEntrySource` is `NoStatementEntrySource`, so after permission and parameters are validated the answer is `501 { "error": "statement_source_not_registered" }` (also for `format=`; no file, no audit record). Reason (PHASE-3.17 Q-PT-4): the sign convention per document type and the receivable/payable classification belong to the 3.15/3.16 type registrations and must not be guessed; the existing readers return open items only (no settled documents, allocations are undated, Q-PT-3). The route, the document and the builder are ready; a registration of an `IStatementEntrySource` (which authorizes the caller itself) activates the statement with no further change.

Blocked / not delivered: base-currency totals of a statement (need the document rate), open-items export, dunning/interest (Q-R10).
