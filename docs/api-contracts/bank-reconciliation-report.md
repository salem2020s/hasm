# Bank reconciliation report and export (LW-M14 M-E)

Status: IMPLEMENTED as functions; NOT WIRED; not operational. Read-only presentation of the merged 3.20 engine; no accounting is added. No close, no decide, no write: closing stays blocked by N-320-2..5, V-37 and the unauthorized 0074 activation.

## Wiring (Cloud)
```
builder.Services.AddHasmBankReconciliationApi();      // merged
builder.Services.AddHasmBankReconciliationReport();   // M-E (needs CashAccountService from AddHasmCashAccounts)
app.MapBankReconciliationReportEndpoints();           // M-E
```

## Route
`GET /api/v1/company/bank-reconciliation/accounts/{bankAccountId}/report?sessionId=&format=json|csv|xlsx|pdf&columns=&lang=en|ar`

- Gate, principal and errors are those of `BankReconciliationEndpoints` (`ReconGate`): 501 `reconciliation_not_enabled` until the reconciliation permissions are registered, 401 without a session, 403 `forbidden` without `company.reconciliation.view` (company scope), `no-store`.
- Unknown query parameter, repeated key, malformed or empty `sessionId`, `format` other than json/csv/xlsx/pdf, `columns`/`lang` without an export: `400 invalid_request` with the field.
- `404 bank_account_not_found`: the id is not a BANK account of the session's company (also for another company's account: no existence leak). `404 session_not_found`: the session does not exist or belongs to another account. An empty account id: `400`.
- Company and user come only from the server session.

## JSON body
`{ bankAccountId, sessionId, sessionState, sessionIsOpen, matchesIncluded: false, currencies: [ { currency, unmatchedStatementNet, unmatchedLedgerNet, difference, unmatchedStatementLines, unmatchedLedgerLines, isFullyMatched, statementLines: [ { id, date, amount, remainingAmount, reference } ], ledgerLines: [ { id, date, remainingAmount, reference } ] } ], openFlags: [ <flag as the flags route> ] }`
Amounts are exact decimal strings. `difference` = unmatched statement net − unmatched ledger net, as `ReconciliationDifference.Compute` (the engine) returns it, computed over the same two lists that are listed. One entry per currency, ordered by currency code; currencies are never added together (the engine refuses statement lines in another currency than the account's, so one section is expected per account). Lines ordered by date then id.
`sessionId` is optional: it adds the session's state; the figures do not depend on it (the engine's difference is per account).

## Exports
csv / xlsx / pdf through the shared exporter (audited, formula-injection neutralised, `export_too_large` as the shared limit, admission control `429`). Bilingual headings, one section per currency (group header, statement lines, ledger lines, nets, difference), then the open reversal flags. Columns: section, currency, date, id, reference, amount, count.

## What is NOT in the report (honest limits)
- Matches in exports: when a `sessionId` is named the JSON response lists the session's ACTIVE (not voided) matches (`matchesIncluded: true`, `matches[]`: id, statementLineId, journalLineId, matchedAmount, matchedAtUtc, statementLineDate, statementLineReference, journalLineDate, journalLineReference; FIN-12 closed NEEDS N-E-1 with a scoped list-matches read). Without a session `matchesIncluded` is `false` and `matches` is null. The csv/xlsx/pdf export defines no match columns: it carries the notice `matches_not_in_export` (session named) or `matches_not_listed` (no session); the figures are the still-unmatched remainders.
- No closing state beyond the session state; no write-off, no adjustment; the closing rule (N-320-3) is untouched.

## Safety
Nothing is written except the export audit event of an export call. Row counts of the reconciliation tables and the journal are unchanged by reads and exports (asserted by tests).

## ACTIVATION BOUNDARY
Uses `company.reconciliation.view` (temporary fail-closed boundary, also for exports). Proposed: `company.reconciliation.export` (bank reconciliation, not privileged, company scope). Routes stay unmapped until decided.


## C2 contract requests (CLEARANCE-C2 section 13; no migration, no new permission; implemented by Q-L23)
- **R-9 `statementLines[].remainingAmount`**: exact decimal string, SIGNED like the statement line, computed by PostgreSQL as the line amount minus the sum of the ACTIVE (not voided) matches of that line (`UnmatchedStatementLinesAsync`; lines whose remainder is zero are absent). It never comes from client input. FINDING: `statementLines[].amount` of this report is produced by the same read and therefore ALREADY equals `remainingAmount` (the clearance assumed `amount` was the full line amount: it is not). `amount` is unchanged for compatibility; the full original amount of a line is not served (a decision for the design owner: would need a read of the line amount, no migration).
- **R-2 `matches[]`** (only with `sessionId`) gains `statementLineDate` (`yyyy-MM-dd`), `statementLineReference` (statement line reference or null), `journalLineDate` (journal entry date) and `journalLineReference` (journal entry number). Read with the same scope as the match list (bank account AND named session, voided matches excluded); a match whose detail row cannot be read carries null in these four fields.
- **R-3 size of the unpaged report**: there is NO row limit today and none is added: the figures (net, difference, counts) are computed over the SAME lists that are printed, so truncating the lists would make the displayed figures disagree with the lines. Existing bounds: an import holds at most 10000 lines (`MaxLinesPerImport`) and the file 10 MiB; the csv/xlsx/pdf export is limited by the shared exporter (`export_too_large`). A limit with a refusal (not a silent `truncated` note) needs a decision of the design owner.
