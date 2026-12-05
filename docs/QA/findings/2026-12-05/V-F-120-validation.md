# V-F-120: Validation of F-120 (automatic stock journals editable through the generic journal update)

- **Finding validated:** F-120, "Automatic stock journals can be edited through the generic journal update path"
- **Verdict:** Partly correct. The code path is real and reachable through both the API and the web UI. However, the editability is a **known and deliberately retained** behavior, and F-120's duplicate check missed that record. Detection is planned only for the commercial COGS (cost of goods sold) case. Plain stock receipts, issues, adjustments and negative-stock settlements have no guard and no planned detection.
- **Source commit:** audit branch 7aba3b18ec1e95a5be2cc9775012788702b655e2; code 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0
- **Validator:** independent re-examination. The code, the company migrations, the frontend, the decision records and the tests were re-read. No test was executed.

## Evidence (re-read, not copied from F-120)
1. **Service, no source guard.** `src/backend/Hasm.Infrastructure/Ledger/JournalService.cs:267-292` (`UpdateDraftAsync`) refuses only three cases: `entry_not_draft`, `reversal_not_editable`, and `RevenueJournalProtection.GuardMutationAsync`. That third check is a no-op for every key except `commdoc:<id>:accounting:revenue`. `RevenueJournalProtection.cs:26` says explicitly: "for every other key, including the `stock_document:<id>` journals ... it is a no-op". The UPDATE then rewrites the date, branch, base total and every line (`WriteLinesAsync`). Source and source key are not touched, so the entry **stays `Automatic`**.
2. **API.** `JournalManagementService.cs:140-147` (`UpdateAsync`) checks only `company.journal.update` plus branch and cost-center coverage of the *new* lines.
3. **UI.** `src/frontend/apps/web/src/pages/Journal.tsx:163`: `editable = ... status === "draft" && entry.entry.type !== "reversal" && can.create`. The editor does not check `source`, so the web and Tauri editors also open automatic stock drafts for editing.
4. **Database.** Company migration 0008 makes identity, source and source key immutable (as recorded in `docs/PHASE-3.13-S4D3-5-IMPLEMENTATION-PLAN.md:24`), but the lines of a Draft change freely. No company migration contains a trigger that ties journal lines to `stock_posting` or the cost entries. The searches covered `source_key`, `automatic` and `stock_document:` across all 97 `CompanyDatabase/Migrations/*.sql` files.
5. **Stock state.** `StockPosting.cs:112`: `journalStatus switch { 4 => Posted, 5 or 6 => Failed, _ => Pending }`. An edited entry that is later posted shows "Posted".
6. **Close probe.** `InventoryValuationProbe.cs:41-42` compares the costing-ledger total with the GL balance of **every** inventory account of **any** version (the `UNION` of the default and group accounts). An edit that leaves the inventory side unchanged, or that swaps inventory accounts with the same total, is not detected.
7. **Known and retained (missed by F-120's duplicate check).** `docs/PHASE-3.13-S4D3-5-IMPLEMENTATION-PLAN.md:24` describes this exact path: "a user with the update permission can change the counter debit account and amounts of a stock-issue journal ... Option (i), a service refusal to edit such drafts, would remove an ability users have today (a workflow change) and is NOT adopted." `docs/DECISIONS.md` D-421 relies on "Draft lines stay editable" and adds a re-check **only** when a COGS reclass journal is posted (`CogsReclassProtection.GuardPostAsync`). `docs/INTEGRATION-STATUS.md:497` (a) defers the derived finding "for a Draft issue journal edited after the issue" (code `accounting_cogs_inconsistent`, D-383) to a follow-up. The test `CogsReclassPostGuardTests.cs:117` deliberately edits an automatic draft. So this is a *team* decision (D-048) that is scoped to commercial COGS. It is **not** an owner decision that edited stock journals are acceptable in general.

## Extension F-120 did not state: bypass of the R9 "obligation account is automatic-only" guard
Migration `0020_company_negative_stock.sql:479-489` (`f_e324c81a`) refuses a journal line on the negative-stock obligation account only when the entry's `Source = 1` (manual: column `c_41c437ea` = `JournalEntry.Source`, `CompanySchema.LedgerJournal.cs:40`) and the entry is not a reversal. An edited automatic draft keeps `Source = 2`, so a user can add or retarget lines onto the obligation account. The database trigger that exists to stop manual postings there does not stop this. Same root cause, so no new F-ID is created.

## Reproduction scenario (API, realistic roles)
Permissions needed: `company.stockdocs.create/submit/approve/post` (the storekeeper and the approver, which may be different users), plus `company.journal.update`, `company.journal.submit` and `company.journal.post` (an accountant). `company.journal.approve` is also needed if a journal approval policy applies to automatic entries. With no matching policy, submit approves at once. Branch scope must cover the entry's branch.

1. Configuration: group G maps to inventory account 1131; issue counter (COGS) 5101; receipt counter (GRNI) 2105.
2. Receipt R: 10 units of item X at 100 = 1,000. Post the receipt, then post its journal (Dr 1131 1,000 / Cr 2105 1,000).
3. Issue I: 4 units, FIFO/AVG cost 400. `POST /api/v1/company/stock-documents/{I}/posting` creates a draft automatic journal J with key `stock_document:{I}`: Dr 5101 400 / Cr 1131 400.
4. `PUT /api/v1/company/journal/{J}` (If-Match: revision 1) with the lines changed to Dr 3101 (retained earnings, equity) 400 / Cr 1131 400. Expected result: 200 OK. The entry is still `source: automatic`.
5. Submit, approve if needed, then post J. The stock document's accounting state becomes 3 "Posted".
6. Result: the costing ledger is 600 and GL 1131 is 600, so the probe finds no difference and the period closes. COGS is understated by 400, net profit is overstated by 400, and equity is debited directly.
   - Variant A: change the amount to Dr 5101 250 / Cr 1131 250. The probe then reports a 150 "valuation difference" at close, with no link to issue I.
   - Variant B: change the entry date into a different open period.
   - Variant C (R9 bypass): add the line pair Dr 5101 50 / Cr <obligation account> 50. The obligation account balance then drifts without any negative-stock obligation behind it.
7. A later stock reversal of I mirrors the *edited* J, so the misstatement is never corrected automatically.

## Business impact
- The P&L and balance sheet can be misstated permanently while every stock-side indicator shows "Posted" and the close probe stays green. Only counter-account edits and same-total inventory swaps escape the probe. Amount and date edits surface only as an unexplained total difference.
- It needs only ordinary accountant permissions and no direct SQL. Separation of duties limits it only where an approval policy covers automatic journals, and even then the approver sees the edited lines with nothing marking them as changed from the generated version. The audit event `JournalUpdated` records only "N lines", not the before and after values.

## Severity re-assessment
**Medium, unchanged.** It is a deliberate behavior for COGS-related flows. For plain stock documents it is an unguarded integrity gap with planned detection only for the commercial COGS case. The R9 bypass is a material aggravation, but it still needs a privileged user acting deliberately. Not High, because the user needs journal-update rights and every edit is audited at entry level.

## Recommended action
Choose one of these and record the choice. It is a workflow change, so take it to the owner: plan item 10 of the S4d3-5 plan calls the refusal "a workflow change", and that is not adopted under D-048.
- (a) Refuse `UpdateDraftAsync` for keys `stock_document:`, `stock_adjustment:` and the negative-settlement keys (`automatic_entry_not_editable`). Corrections then go through a stock reversal plus a new document. This is the fail-closed option.
- (b) Keep editability, but add a derived close finding that compares each stock-owned Posted journal with its `stock_posting` plan (accounts and amounts per line). This generalizes the deferred `accounting_cogs_inconsistent` follow-up beyond commercial COGS. Also apply the R9 obligation-account rule to edited automatic entries, by refusing obligation-account lines on any update rather than on `Source = 1` only.
- Either way, log the before and after lines in the `JournalUpdated` audit detail for automatic entries.

## Recommended regression tests (PostgreSQL, isolated 5433 cluster)
1. `StockIssueJournal_DraftEdit_CounterAccount`: steps 1-5 above. Assert the chosen behavior: a 409 refusal (option a), or the close probe or derived finding flagging issue I by id (option b).
2. The same test for a stock-adjustment journal (`stock_adjustment:{id}`) and for a negative-stock settlement journal.
3. `EditedAutomaticDraft_ObligationAccountLine_IsRefused`: update a stock draft to add a line on the obligation account. Expect `account_automatic_only` or an equivalent refusal. Today it succeeds.
4. Same-total inventory swap (two groups mapped to 1131 and 1132; swap the credit accounts of a two-line issue journal). The probe or finding must flag it.
5. Regression: the untouched automatic draft still submits, approves and posts, and the state moves Pending to Posted. The existing COGS reclass tests (`CogsReclassPostGuardTests`) stay green.

## Owner approval required
Yes. The project records refusing edits to automatic drafts as a workflow change that was NOT adopted (S4d3-5 plan item 10). Either a refusal (a) or a generalized blocking finding (b) changes user-visible behavior beyond commercial COGS. The R9 extension is a database-safeguard alignment, which can follow under D-048 once the policy is chosen.

## Duplicate check
Searched for "automatic ... edit", "option (i)", "edited ... draft" and "accounting_cogs_inconsistent" in DECISIONS.md, INTEGRATION-STATUS.md, ROADMAP.md, OWNER-DECISION-PACKAGE-2026-12-05.md, RESTART-HANDOFF.md, PHASE-3.7*.md and PHASE-3.13*.md. Hits: S4d3-5 plan item 10, D-421, INTEGRATION-STATUS.md:497(a). All of them are COGS-scoped. No other finding in `docs/QA/findings/2026-12-05/` covers this.
