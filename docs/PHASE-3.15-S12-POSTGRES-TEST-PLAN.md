# Phase 3.15 S12: PostgreSQL test plan for the S6 clearing register (PLAN ONLY, no tests exist)

Status: plan for the real slice that follows the owner's authorization of `docs/PHASE-3.15-S6-MIGRATION-AUTHORIZATION-PACKAGE.md`. **No test is written or claimed: the table does not exist; a test against a table that does not exist would be fabricated.** This is the proof list of TR-3.15-PROOFS for the register part. All tests run only on the isolated 5433 cluster (`scripts/test-pg/run-isolated.sh` / `run-oneshot.sh`), never on 5432.

Proposed class `SupplierInvoiceClearingTests` (Hasm.Database.IntegrationTests; registry line added at the real slice under DP-02; the count is stated only after execution). Real services for orders, receipts, valuation, stock postings and the real approval; a test-only insert helper only where a rule is not reachable through valid data (stated in the test).

| # | Test | Proves |
|---|---|---|
| C1 | partial invoice then final invoice of one receipt line (7 boxes, valuation 1,000,000.00, SYP 2 minor units) | amounts 428,571.43 / 285,714.29 / residual 285,714.28, sum = valuation; GRNI ledger balance reaches 0; shared vectors SQL equals C# `ReceiptValuationDerivation` |
| C2 | invoice value one minor unit off | refused `value_differs_from_receipt_valuation`, whole approval rolled back |
| C3 | quantity above received, cumulative over two invoices | refused `quantity_exceeds_received` (insert and commit check) |
| C4 | double clearing: same receipt line in two invoices after full clearing | refused; register unchanged |
| C5 | concurrency: N parallel invoices (16) against one receipt line, each in its own transaction with the 0030-order locks | no deadlock, no overclearing, exactly one residual, sum = valuation |
| C6 | mixed concurrency: an invoice and a receipt approval/posting on different lines | no deadlock (lock order document, line, position, account) |
| C7 | rollback: refusal at any step (journal post, period closed, missing mapping) | no register row, no journal, no stock; atomic |
| C8 | journal equals register: tampered journal total, second credit line, two journal entries for one invoice | refused at commit |
| C9 | approved separate-mode invoice without rows | refused at commit (fail closed) |
| C10 | append-only as the REAL least-privileged runtime role | INSERT ok; UPDATE, DELETE, TRUNCATE denied (permission and trigger) |
| C11 | party differs, foreign currency, receipt not approved, not valued, direct-mode invoice | each refused with its stable message |
| C12 | wrong hash, wrong txid, wrong residual flag | refused |
| C13 | SERIALIZABLE | refused (READ COMMITTED required) |
| C14 | company isolation: two company databases with identical ids | rows and caps independent; no cross-company reference possible; one company's runtime role cannot read the other's register |
| C15 | RBAC and audit through the service: caller without purchasing permission refused; the approval writes its audit event; period lock (closed period refused) | TR-3.15-PROOFS items not provable for pure code |
| C16 | optimistic concurrency: stale invoice version at approval | refused, nothing written |
| C17 | GRNI identity after every step: `GrniRegister.Reconcile(ledger GRNI balance, register)` holds across receipts, partial, final invoices | S9 identity on real data |
| C18 | migration mechanics: generator `--check`, loader count, `CompanyRuntimePrivileges` entry, physical-naming tests | no gap, names opaque, no number in names |
| C19 | idempotent retry of an approval after disconnection | no duplicate register row, journal or counter (SRS 21.6) |

Depends on Q-S6-1 (if returns are persisted too: add return/invoice mixed-series, span-refusal and `invoiceable = received - returned - invoiced` tests) and Q-S6-2 (if tax is enforced in SQL: expected-tax tests). Foreign-currency end-to-end proofs (TR-3.15-FX-GRNI) are out of scope until 3.18.
