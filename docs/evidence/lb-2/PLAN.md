# LB-2 PLAN (phase 3.20 statement source store and import evidence pipeline)

Base 2224d4f0b. Reservation: `BankReconciliation/Source/**`, `StatementSource*Tests.cs`, `docs/evidence/lb-2/**`. No edit of existing `BankReconciliation/*.cs`, no `*Setup.cs`, no migration, no delete/purge code.

| Slice | Content | State |
|---|---|---|
| store | `EncryptedStatementSourceStore` (IStatementSourceStore + IStatementSourceReader): envelope encryption, hash recomputed on store/retrieve, no overwrite, no deletion member, traversal/symlink refusal, key rotation | DONE (19 unit tests) |
| pipeline | `StatementImportPipeline`: original bytes -> retained original -> lines for CSV, MT940, CAMT.053 | next |
| pg facts | hash binding to `BankStatementImport.FileSha256`, company isolation via `local-pg-test.sh` | queued |

Requests to Cloud: see REQUEST-*.md in this folder.
