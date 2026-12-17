# F-331 Fiscal-closing screen "Reverse opening" / "Reverse closing" buttons always fail: no entry date is sent but the server requires one

- **Finding ID:** F-331
- **Title:** Year-end reversal actions on the Fiscal-year closing screen send `entryDate: null`; the journal engine refuses with `entryDate required`, so the documented correction workflow is unreachable from the UI
- **Severity:** Medium
- **Classification:** Confirmed defect
- **Area:** Fiscal year closing / reversal workflow (Web and Tauri shared UI)
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0

## Affected components
- `src/frontend/apps/web/src/pages/FiscalClosing.tsx:153-154,161` (buttons call `reverseYearOpening(c.yearId)` / `reverseYearClosing(c.yearId)` without a date)
- `src/frontend/packages/api-client/src/index.ts:1547-1548` (`{ body: { entryDate: entryDate ?? null } }`)
- `src/backend/Hasm.Infrastructure/Ledger/FiscalYearClosingService.cs:472,484` (passes `input?.EntryDate` through)
- `src/backend/Hasm.Infrastructure/Ledger/JournalService.cs:505` (refuses a null date)

## Evidence
```tsx
// FiscalClosing.tsx:153-154
onClick={() => void runner.run(() => auth.api.reverseYearOpening(c.yearId), t("fyc.reversal_drafted"))}
onClick={() => void runner.run(() => auth.api.reverseYearClosing(c.yearId), t("fyc.reversal_drafted"))}
```
```ts
// api-client/src/index.ts:1548
reverseYearClosing: (yearId: string, entryDate?: string) => request<...>("POST", `.../years/${enc(yearId)}/reverse-closing`, { body: { entryDate: entryDate ?? null } }),
```
```csharp
// FiscalYearClosingService.cs:484
return await journal.ReverseAsync(..., new ReversalInput(input?.EntryDate, "Reversal of year-end closing"), ct);
// JournalService.cs:505
if (input?.EntryDate is null) return ConfigResult<JournalEntryView>.Invalid([new("entryDate", "required")]);
```
Every backend test passes an explicit date (`FiscalClosingTests.cs:314,319`, `YearEndHardeningTests.cs:76,262,265,324,368-369`), while the UI test mocks the client (`fiscalclosing.test.tsx:38-39,130,138` expects a call with `"y1"` only), so the mismatch is never exercised end to end. `docs/PHASE-3.2C.md` S3 describes the reversals as having an "optional date".

## Reproduction
1. Close year 2026 and carry forward (both posted).
2. On Company > Fiscal-year closing click "Reverse opening": request body `{"entryDate":null}` -> 400 `validation_failed` / `entryDate: required`. Same for "Reverse closing".

## Impact
The only supported correction of a reopened/stale year (reverse opening, reverse closing, close again; `docs/PHASE-3.2C.md` S3 item 2) cannot be done from the dedicated screen on Web or Desktop. Workaround: the generic journal reversal on the Journal screen (needs the journal reverse permission and the right date chosen manually), which bypasses the screen's guidance and, combined with F-330, invites a wrong date.

## Recommended action
Either default the date on the server (opening reversal = the opening entry's date; closing reversal = the year end, see F-330) and make the parameter truly optional, or add a date field to the screen with that default. Add a shared component test that asserts the request body and an API-level test with an empty body.

## Owner approval required
No (aligns the implementation with the documented "optional date"; no accounting policy change).

## Confidence
High (static trace of UI -> client -> endpoint -> service). Not executed.

## Proposed verification tests
- API integration: `POST /api/v1/company/fiscal-closing/years/{id}/reverse-opening` with `{}` -> 200 draft dated the opening date.
- Same for reverse-closing -> draft dated the year end.
- Frontend: FiscalClosing test asserts the request body contains the expected date (or that the server default is relied on).

## Duplicate check
Searched findings F-100..F-240, F-370 and AUDIT-SUMMARY.md (F-140 notes missing E2E for close flows but not this defect); grepped `docs/INTEGRATION-STATUS.md`, `docs/RESTART-HANDOFF.md`, `docs/ROADMAP.md`, `docs/DECISIONS.md` for "reverse-opening"/"reverse-closing"/"optional date": no known-limitation entry.
