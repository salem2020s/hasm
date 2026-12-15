# LB-2 PLAN (phase 3.20 statement source store and import evidence pipeline)

Base 2224d4f0b. Reservation: `BankReconciliation/Source/**`, `StatementSource*Tests.cs`, `docs/evidence/lb-2/**`. No edit of existing `BankReconciliation/*.cs`, no `*Setup.cs`, no migration, no delete/purge code.

| Slice | Content | State |
|---|---|---|
| store | `EncryptedStatementSourceStore` (retain, retrieve, verify) | DONE (19 unit) |
| pipeline | `StatementImportPipeline` CSV, MT940, CAMT.053 | DONE (11 unit) |
| pg facts | `StatementSourceDatabaseTests` 5/5; existing reconciliation classes green | DONE |
| review | S-store, S-pipeline: REVIEW-REQUEST.md | filed |

Cloud: REQUEST-001 (registration, binding, MT940/CAMT activation, key scan, registry line). V-36 conditions 1, 3, 4, 5 are already enforced (clarification of Cloud commit 6bbd17df4, per owner message; commit not present locally). Two Cloud requests remain: (A) production store registration and import binding, (B) manager integration for MT940/CAMT.053.
