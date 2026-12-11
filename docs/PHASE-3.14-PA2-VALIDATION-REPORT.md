# Phase 3.14 PA-2 validation report (cash and bank funds rule)

Owner decision PA-2 (D-545/D-551, 2026-12-10): "conditionally confirm after validating bank overdraft and cash-account scenarios". This report is validation only: no product code, migration or protected file other than the authorized registry bookkeeping of `.github/workflows/backend.yml` (DP-02, count 9 to 14 for `CashPostingPreActivationTests`, header 2894 to 2899) is changed. Overdraft functionality is not activated, D-214 is not opened, no Class B migration is added. Basis: `docs/PHASE-3.14-PRE-ACTIVATION-GAP-AUDIT.md` (sections 4 and 8), `CashFundsAtPosting.cs`, the voucher and transfer posting services and the tests named below. All PostgreSQL runs on the isolated cluster 127.0.0.1:5433 (`scripts/test-pg/run-isolated.sh`).

## 1. Scenario matrix

Test classes: PRE = `CashPostingPreActivationTests`, VF = `CashVoucherPostingFundsTests`, TF = `CashTransferPostingFundsTests`, VL = `CashVoucherPostingLifecycleTests`, TL = `CashTransferPostingLifecycleTests`. Tests marked NEW are added by this PR (all in PRE).

| Scenario | Evidence | Result | Gap |
|---|---|---|---|
| Physical cash: manual credit above balance refused at posting, nothing posted, no number | PRE `A_manual_journal_that_would_overdraw...` | pass (existing) | none |
| Physical cash: payment above balance refused at approval, pending payments reserve money | VF `A_payment_above_the_available_balance...` | pass (existing) | none |
| Physical cash: spend exactly the balance, receipt needs no funds | VF `A_payment_may_spend_exactly...` | pass (existing) | none |
| Normal bank account (kind bank): posting and payment approval | NEW PRE `A_bank_account_follows_the_same_no_overdraft_rule...` | pass | was NOT covered: all earlier tests used a cashbox only |
| Authorized overdraft limit | NEW same test: at zero balance the smallest credit (0.01) is refused at posting and at approval; no column or code models a limit | pass: refused as designed, no limit honoured | the facility does not exist (Q-E); not activated |
| Insufficient funds (voucher, transfer, manual, reversal) | VF, TF `A_transfer_above_the_available_balance...`, `The_reversal_of_a_posted_transfer_credits_the_target...`, PRE reversal-of-manual test | pass (existing) | none |
| Money reserved by pending owned entries protected from manual credits | PRE `A_manual_journal_cannot_take_the_money...`, `A_pending_reversal_of_a_voucher_entry_reserves...` | pass (existing) | none |
| Concurrent: two payment approvals, two manual postings, simultaneous transfers, opposite transfers | VF `Two_payments_approved...`, PRE `Two_manual_drafts...`, TF `Simultaneous_approvals...` | pass (existing) | none |
| Concurrent: payment approval racing a manual posting | NEW PRE `A_payment_approval_racing_a_manual_posting...` | pass: exactly one wins, loser `cash_insufficient_funds` or `concurrent_change`, nothing else written | was NOT covered |
| Concurrent: reversal of a posted receipt racing a payment approval | NEW PRE `The_reversal_of_a_posted_receipt_racing_a_payment_approval...` | pass: exactly one wins, a refused reversal drafts and voids nothing | was NOT covered |
| Lock order (cash row before entry row, no deadlock) | PRE `Posting_takes_the_cash_account_row_lock_before...` (deterministic, holds the row, NOWAIT probe) | pass (existing) | none |
| Reversal of a posted receipt (needs funds), pending reversal reserves, reversed original counts as posted | VF `The_reversal_of_a_posted_receipt_is_refused...`, PRE two reversal tests | pass (existing) | none |
| Reversal of a posted payment returns money, needs no funds, money spendable once | NEW PRE `The_reversal_of_a_posted_payment_returns_the_money...` | pass | was NOT covered |
| Period boundary: voucher and transfer approval and reversal date in soft closed, final closed, missing period | VL `The_voucher_date_must_fall_in_an_open_fiscal_period...`, PRE `The_reversal_date_of_a_posted_voucher...`, TL `The_reversal_date_of_a_posted_transfer...` | pass (existing) | soft-closed always refused (no `company.journalsoftclosed.post` rule): PA-1, not in scope |
| Period boundary: a pending entry blocks the period close | VL, TL `A_pending_..._entry_blocks_the_close...` | pass (existing) | none |
| Year-end carryforward does not double the cash balance | PRE and TF carryforward tests | pass (existing) | none |
| Period boundary and entry date in the funds rule | NEW PRE `The_funds_rule_uses_the_running_balance_not_the_entry_date...` | pass: the rule is the running total, a credit dated before the funding that fits the total is accepted; 31 March and 1 April make no difference | see finding F-1 (documented, by design D-159) |

## 2. Findings

No defect found; no product code changed. Observations to record (none blocks PA-2 confirmation; each is for the owner or reviewer to accept):

- F-1 (Low, documented design): the funds rule is a running total and ignores the entry date (audit section 4, item 5; D-159: no stored dated balance). A back-dated credit that fits the current total is accepted although the balance on that date was lower. No negative closing balance results, but a historical point-in-time balance can be negative. Pinned by the NEW test so any change is deliberate.
- O-1 (Low, behaviour to know): approval of a voucher or transfer counts EVERY pending credit on the cash account (also a manual draft that is Approved but unposted, or a refused one still pending) as committed, while posting counts only owned entries. A forgotten pending manual credit can therefore block approvals until it is posted or cancelled (conservative, fail-closed). The bank test cancels the refused draft first for this reason.
- O-2: no overdraft facility, limit or approval flow exists; banks follow the cashbox rule. An authorized overdraft needs a facility master (separate migration, Q-E) and is not activated by this PR.
- Existing residuals stay as in the audit: a direct-SQL writer on the owner connection can post an overdrawing entry (no database guard, PA-2 chose none); item (g) reversal-line guard (PA-3) and soft-closed permission (PA-1) are separate decisions.

## 3. NOT VERIFIED

- Hosted CI on the exact head: see the PR; not claimed here.
- The full PostgreSQL suite was not run locally (only the PRE class and the voucher and transfer funds classes, 23 tests); the per-class registry check of the whole suite is done by the hosted Backend workflow.
- Races were run once each locally (deterministic outcome: exactly one winner whichever order); no repeated-run stress loop. Scheduling-dependent paths (`concurrent_change` through deadlock rollback) are accepted as an alternative loser code, as in the existing race tests.
- Bank transfers (bank to cashbox) were not added as separate tests: the transfer service uses the same cash row and the same `RequireFundsAsync` for both kinds, but only the voucher and manual-posting paths were exercised on a bank account here.
- A voucher on a closed-period bank account, multi-currency accounts and branch-scoped permissions are out of scope.
- No human accounting sign-off is claimed.

## 4. Tests run

Isolated cluster 5433: `CashPostingPreActivationTests` 14/14 passed (9 existing + 5 new); `CashPostingPreActivationTests` + `CashVoucherPostingFundsTests` + `CashTransferPostingFundsTests` 23/23 passed; `node tools/verify/ci-guard.js --base origin/main`: registry bookkeeping edit only, no weakening found.
