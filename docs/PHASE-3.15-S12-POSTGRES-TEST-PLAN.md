# Phase 3.15 S12: PostgreSQL test plan for the S6 clearing register (PLAN ONLY, no tests exist)

Status: REVISION 2 (extended after the independent review of the S6 draft, findings M-4, H-1 to H-3, M-2). Plan for the real slice that follows the owner's authorization of `docs/PHASE-3.15-S6-MIGRATION-AUTHORIZATION-PACKAGE.md`. **No test is written or claimed: the table does not exist; a test against a table that does not exist would be fabricated.** This is the proof list of TR-3.15-PROOFS for the register part. All tests run only on the isolated 5433 cluster (`scripts/test-pg/run-isolated.sh` / `run-oneshot.sh`), never on 5432.

Proposed class `SupplierInvoiceClearingTests` (Hasm.Database.IntegrationTests; registry line added at the real slice under DP-02; the count is stated only after execution). Real services for orders, receipts, valuation, stock postings and the real approval; a test-only insert helper only where a rule is not reachable through valid data (stated in the test).

| # | Test | Proves |
|---|---|---|
| C1 | partial invoices then final invoice of one receipt line (7 boxes in 3+2+2, valuation 1,000,000.00, SYP 2 minor units) | amounts 428,571.43 / 285,714.29 / residual 285,714.28, sum = valuation; GRNI ledger balance reaches 0; shared vectors SQL equals C# `ReceiptValuationDerivation`, INCLUDING near-midpoint vectors (for example amount 1.00, quantity 1, received 200.0000000001 and 200.00000000000000001 at 2 minor units; amount 0.01 / 0.03 over 2; 1.005 and 2.675 over 1; a received quantity with 10 decimals; 60 random numeric(28,6)/(28,10) cases) executed on both sides with identical outputs |
| C2 | invoice value one minor unit off | refused `value_differs_from_receipt_valuation`, whole approval rolled back |
| C3 | quantity above received, cumulative over two invoices | refused `quantity_exceeds_received` (insert and commit check) |
| C4 | double clearing: same receipt line in two invoices after full clearing | refused; register unchanged |
| C5 | concurrency: N parallel invoices (16) against one receipt line, each in its own transaction with the 0030-order locks | no deadlock, no overclearing, exactly one residual, sum = valuation |
| C6 | mixed concurrency: an invoice and a receipt approval/posting on different lines | no deadlock (lock order document, line, position, account) |
| C7 | rollback: refusal at any step (journal post, period closed, missing mapping) | no register row, no journal, no stock; atomic |
| C8 | journal equals register (H-2): journal total below the register; two journal entries for one invoice; ONE journal entry referenced by TWO invoices; an entry that is a draft, not posted, manual (Source 1), of another source key, not normal type, a reversed entry or one that has a reversal entry; base amounts (a foreign-currency entry with equal document amounts but different base amounts); a posted register entry later reversed or set to status 5 | each refused (insert or commit) with its stable message |
| C9 | approved separate-mode invoice without rows | refused at commit (fail closed) |
| C10 | append-only as the REAL least-privileged runtime role | INSERT ok; UPDATE, DELETE, TRUNCATE denied (permission and trigger) |
| C11 | party differs, foreign currency, receipt not approved, not valued, direct-mode invoice | each refused with its stable message |
| C12 | wrong hash; a txid that is not the writing transaction (refused explicitly, never overwritten); wrong residual flag | each refused with ITS OWN message (`the content hash does not match the row`, `a clearing row is written in the transaction that records it`, `the residual flag differs from the derivation`) |
| C13 | SERIALIZABLE | refused (READ COMMITTED required) |
| C14 | company isolation: two company databases with identical ids | rows and caps independent; no cross-company reference possible; one company's runtime role cannot read the other's register |
| C15 | RBAC and audit through the service: caller without purchasing permission refused; the approval writes its audit event; period lock (closed period refused) | TR-3.15-PROOFS items not provable for pure code |
| C16 | optimistic concurrency: stale invoice version at approval | refused, nothing written |
| C17 | GRNI identity after every step: `GrniRegister.Reconcile(ledger GRNI balance, register)` holds across receipts, partial, final invoices | S9 identity on real data |
| C18 | migration mechanics: generator `--check`, loader count, `CompanyRuntimePrivileges` entry, physical-naming tests | no gap, names opaque, no number in names |
| C19 | idempotent retry of an approval after disconnection | no duplicate register row, journal or counter (SRS 21.6) |
| C20 | row bound to the invoice document (H-1): row quantity differs from the invoice line quantity; sealed invoice line net differs from the cleared value; invoice line without a sealed purchase row; item or unit of the invoice line differs from the receipt line; no Kind 2 link, a link with another quantity, a link for another line pair | each refused (insert or commit) |
| C21 | invoice with rows cannot leave approved (H-3): cancel 3 to 5 and re-approval 3 to 1 through the REAL service path and with the 0030 D-075 guard unreachable (test-only), a re-approval with edited lines, a journal reversal through the ledger service | all refused; register, journal and receipt consumption unchanged |
| C22 | lock order and deadlock freedom (M-2): N invoices (16) each clearing the same several receipt lines in ascending order from separate connections; plus an invoice written in descending order | no deadlock, no overclearing, exactly one residual per line; the descending order is refused with `ascending receipt line order`; the receipt document share lock blocks a concurrent receipt state change |
| C23 | two opposite-order multi-line invoices against lines L1, L2 started together (the attempt that deadlocked in revision 1) | the descending one is refused, the other commits; never a deadlock error |
| C24 | invoice lines not tied to a receipt line (Q-S6-7): after the owner decides, tests for the chosen option (equality of the check, per-kind postings, or refusal); until then a test pinning the documented lower-bound behaviour | as decided |
| C25 | the invoice line sorting contract of the wiring: invoice lines sorted by (receipt document, receipt line) | the wiring produces ascending rows for every multi-line input |
| C26 | the SourceKey convention `supplier-invoice:<id>` of the journal entry and its unique source key index (a second posting of the same invoice refused) | idempotent retry never creates a second entry |

Depends on Q-S6-1 (if returns are persisted too: add return/invoice mixed-series, span-refusal and `invoiceable = received - returned - invoiced` tests) and Q-S6-2 (if tax is enforced in SQL: expected-tax tests). Foreign-currency end-to-end proofs (TR-3.15-FX-GRNI) are out of scope until 3.18.
