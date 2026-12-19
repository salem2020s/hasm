# LB-2 REVIEW REQUEST

Base 2224d4f0b; store commit cfffd35e8; pipeline and PG tests in the following commit (see `git log -3`).
- S-store (encryption, key handling, evidence integrity, path safety): `Source/EncryptedStatementSourceStore.cs`. Risks: context binding of the envelope (company, hash, format guessed over four values on read), idempotent re-retain rule, symlink checks are check-then-use (TOCTOU acknowledged), tamper leaves the damaged file as found, no deletion member.
- S-pipeline (hash binding, company isolation): `Source/StatementImportPipeline.cs`. Risks: lines come from the retrieved bytes; the parse-stability comparison uses a signature string; new parser version names for MT940/CAMT.
Tests: unit `FullyQualifiedName~StatementSource` 30/30; PG `StatementSourceDatabaseTests` 5/5 (strict gate), `ReconciliationIsolationTests` 4/4, `BankReconciliationEndpointTests` 9/9 (LOCAL EVIDENCE).
