# HASM Windows internal preview 17: acceptance checklist

**UNSIGNED INTERNAL TEST PREVIEW, commit `a890a1224212efed6473b8aa0dd9690e2730c99d`. Use a disposable PostgreSQL server and invented data only; never real or customer data.** Each scenario says what to do, what to expect and its exact limits. The capability classes (A to E) are defined in `WINDOWS-PREVIEW-17-CAPABILITIES.md`. Record every result in section 7, with the date and PASS/FAIL/BLOCKED.

> **Known open defect, NOT fixed: QA-2026-12-05/F-120.** `JournalService.UpdateDraftAsync` has no automatic-source guard. A journal draft that was created automatically (for example by a stock posting) may be editable through the edit path, where it should be refused. Scenario J-5 checks this; report what you see.

## 0. Reproducible demo setup (sanctioned path, no seed tool)

1. Run the setup with **two** companies, so that isolation can be tested: `.\setup-test-environment.ps1 ... -CompanyCount 2 -ConfirmDisposable -TrustCa` (see `WINDOWS-PREVIEW-17.md` section 4). Expected: `[setup]` ends with health `healthy` and prints both company ids.
2. Approver users. A privileged grant needs TWO different, MFA-enrolled identity administrators: `approval-approve` refuses the requester (`self_approval`) and the target user of the grant. The approver user must therefore be a third account, not one of the two administrators. In this order:
   1. Create a user `admin2` (REST steps of `WINDOWS-TEST-GUIDE.md` section 10) and run `Hasm.Admin bootstrap-second-admin admin2 --operator testadmin`. This is allowed **once per installation**, and only while exactly one administrator exists. **Never bootstrap `approver1`**: that uses up the one bootstrap, and `approver1` is then refused as the target of its own grants, which blocks S-4, J-3 and A-3 on that installation.
   2. Sign in as `admin2` with the one-time enrolment code, and enrol TOTP.
   3. Create the user `approver1` (section 10 again), add it as a member of company 1, and have it enrol TOTP.
   4. `Hasm.Admin approval-request approver1 <company-id> --role journal-approver --operator testadmin`. The TOTP of `testadmin` goes in `HASM_OPERATOR_MFA_CODE` or the hidden prompt. The command prints the request id.
   5. `Hasm.Admin approval-approve <request-id> --operator admin2 --confirm-hash <payload hash shown>`.
   6. `Hasm.Admin grant-journal-approver approver1 <company-id> --approval <request-id>`.
   7. Repeat steps 4 to 6 with `--role import-approver` and `grant-import-approver`. Optional, for the cash account screens: repeat them with `--role cash-account-manager` and `grant-cash-account-manager`, also for `approver1`. The target must differ from both the requester and the approver, so do not try to grant it to `testadmin` or `admin2`.

   If any step is refused, record the exact exit code and message: that is a valid result. **These steps are NOT VERIFIED on Windows.**
3. In company 1, as `testadmin`, enter this data (all invented):
   - **Currencies:** base currency as offered, plus one foreign currency (for example USD) with a rate on today's date (`/company/exchange-rates`).
   - **Fiscal year:** the current calendar year with monthly periods (`/company/fiscal-years`).
   - **Chart of accounts:** apply a business-type template (`/company/accounts`). Then add one asset account `1190 Test clearing`.
   - **Branches and warehouses:** branch `B1`, warehouses `W1` and `W2` (`/company/branches`, `/company/warehouses`).
   - **Customers and suppliers:** `C-001 Test customer` and `S-001 Test supplier` (`/company/parties`, submit, then approve the proposal in `/admin/party-proposals`).
   - **Inventory:** unit `pcs`; group `G1`; item `I-100` (FIFO) and item `I-200` (moving average) in `G1`; inventory accounting mapping for `G1` (`/inventory/accounting`).
   - **Cost centre:** `CC1` (`/company/cost-centers`).

## 1. Company and accounting configuration

| ID | Steps | Expected | Limits |
|---|---|---|---|
| S-1 | Sign in as `testadmin`, enrol TOTP, sign in again | The company picker shows both companies | The desktop session is in memory only, so every app start asks for the password |
| S-2 | Company details, currencies, numbering, history | Changes are saved; the history lists each change | |
| S-3 | Fiscal year and periods; close a period; try to post into it | Posting into a closed period is refused | Approving an exceptional reopen needs a Fiscal Approver: a second privileged grant, optional |
| S-4 | Chart of accounts import (download the template on `/company/imports`, add 3 accounts, upload, dry run, submit); `approver1` approves; `testadmin` applies | The accounts appear; the dry run reports invalid rows | The approver must be a different user |

## 2. Journals and ledger

| ID | Steps | Expected | Limits |
|---|---|---|---|
| J-1 | Create a balanced 2-line journal (debit 1190, credit a liability), submit, post | Posted with a number from the numbering series; ledger and trial balance updated | Without an approval policy, the post is direct |
| J-2 | Try to post an unbalanced journal | Refused with a field-level error | |
| J-3 | Activate an approval policy for journals; submit; `approver1` approves; post | Approval is required and the submitter cannot approve their own journal | |
| J-4 | Foreign-currency line (USD) at the day rate and with a rate override | The base amount uses the rate; the override is recorded | No FX revaluation or closing-rate approval (class D) |
| J-5 (F-120) | After S-6, open the automatically created journal draft or entry and try to edit it | Intended: refused. **Known defect: it may be accepted.** Record the result | Do not count a refusal as a fix without evidence |
| J-6 | Reverse a posted journal | A reversal entry; the trial balance stays balanced | |
| R-1 | Trial balance, general ledger, account statement, report centre, financial statements (after statement mapping), XLSX/PDF export | Debit total equals credit total; the statements agree with the trial balance | The aggregation export answers 501 (class D) |
| R-2 | Multi-company trial balance (`/accounting/aggregation`) | Both companies are listed, each with its own totals | |

## 3. Inventory and costing

| ID | Steps | Expected | Limits |
|---|---|---|---|
| S-5 | Receipt into W1: I-100 qty 10 at 5, then qty 10 at 7; I-200 qty 10 at 5, then qty 10 at 7 (stock documents: create, submit, approve, post) | Stock balances: I-100 = 20, I-200 = 20 | |
| S-6 | Issue qty 15 of each item from W1 | I-100 (FIFO) cost = 10x5 + 5x7 = 85. I-200 (moving average) cost = 15 x 6 = 90. The item ledger shows the layers. The ledger postings follow the inventory accounting mapping | Compare the ledger with the trial balance |
| S-7 | Transfer I-100 qty 2 from W1 to W2 | The quantity moves; the total value is unchanged | |
| S-8 | Issue more than is on hand | Refused, or routed to a negative-stock exception (`/inventory/negative-stock`) according to the settings | |
| S-9 | Stocktake in W2: count 1 instead of 2, submit, approve | An adjustment is posted; the balance becomes 1 | |
| S-10 | Lots, serials and expiry | Activation only (`Hasm.Admin tracking-precheck` / `activate-tracking`). The tracking screens and reports are NOT available (class D) | Expected: not visible |

## 4. Sales, purchasing, receivables, payables, cash and bank

| ID | Steps | Expected (this build) |
|---|---|---|
| P-1 | Look for quotations, orders, sales or supplier invoices, returns | **Not available (class D).** `/commercial/documents` shows no type you can create. The reports `/commercial/daily-transactions`, `/commercial/document-movement` and `/commercial/document-flow` open but are empty |
| P-2 | Receivables and payables, statements, ageing, allocations | **Not available (class D)**: no menu entry for `testadmin` |
| P-3 | Cash vouchers, cash transfers, cheques, bank statement import, bank reconciliation | **Not available (class D).** With Cash Account Manager, `/company/cash-accounts` works (create a cash account and a bank account) and `/accounting/cash-movement` opens |
| P-4 | Print templates, recurring runs, report designer | **Not available (class D)** |

Any of these appearing to a default user would be a defect: report it.

## 5. Authorization, isolation, approvals

| ID | Steps | Expected |
|---|---|---|
| A-1 | Sign in as `approver1` (approver roles only, plus Cash Account Manager if granted) | Only the screens for its permissions are visible; any other URL typed into the address shows the forbidden state; the API answers 403 |
| A-2 | Switch to company 2 | No data of company 1 is visible (accounts, journals, stock) |
| A-3 | The submitter tries to approve their own journal or import | Refused |
| A-4 | Sign out, then use the back button or reopen the app | The session is gone and sign-in is required |

## 6. Language, layout, backup

| ID | Steps | Expected |
|---|---|---|
| L-1 | Switch Arabic/English on login and on 5 screens (journal, accounts, stock documents, trial balance, items) | Arabic is right to left and English left to right, with no clipped or overlapping text, and numbers are formatted correctly |
| L-2 | Window sizes 1920x1080, 1366x768 and about 960x600 | All actions reachable; no unintended horizontal scroll |
| B-1 (optional, advanced) | `Hasm.Admin backup-recovery-keygen`, `backup-signing-keygen`, then `backup-company <company-id> <dir>` and `trial-restore-company <set> <company-id> <attachment-dir>`, with the environment variables of `docs/PHASE-4.3.md` and `docs/DEVELOPMENT.md` (admin database account, `Hasm__Attachments__StorageDirectory`, `Hasm__Backup__RecoveryPublicKeyFile`, `Hasm__Backup__SigningKeyDirectory`) | Without the recovery and signing keys the backup is refused (`backup_encryption_not_configured`, exit 3); this refusal is the expected safe default. With them, the set is verified and the trial restore exits 0 | CLI only (class B). **The setup script does not configure backup.** This scenario is NOT prepared or verified in this package |

## 7. Result log

| ID | Result | Date | Notes |
|---|---|---|---|
| S-1..S-10 | | | |
| J-1..J-6 (J-5 = F-120) | | | |
| R-1..R-2 | | | |
| P-1..P-4 | | | |
| A-1..A-4 | | | |
| L-1..L-2, B-1 | | | |
