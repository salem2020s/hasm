# LB-2 PROGRESS

## Store (V-36 condition 2), commit cfffd35e8
- `EncryptedStatementSourceStore` over `EnvelopeEncryptor` + read-only reuse of `EncryptedFileStore.Create/Read/Exists` (its `Replace` and `Delete` are never called; the type family has no delete/replace/purge member, pinned by a reflection test).
- File `<sha256[..32]>.enc` per company folder; envelope context `stmt-source|company|sha256|format` so a file moved to another company or renamed fails authentication; plaintext framing carries format and parser version.
- SHA-256 recomputed on store (caller hash is only a claim: `source_hash_mismatch`), on read-back after store, and on every retrieval/verification.
- No overwrite: identical re-retain is accepted only after the existing file decrypts, verifies and equals; otherwise `source_conflict`. Tampered file is kept as found and reported `source_tampered`.
- Key rotation: files under a retired key open while the key is in the ring; a removed key is `source_key_unavailable` (not tampering).
- Root must be absolute without `..`; root, company folder and file must not be links (`source_path_unsafe`); the hash is `^[0-9a-f]{64}$` so no path can be built from it. Refusals are faulted tasks, never synchronous throws.
- `StatementSourceStoreTests` 19/19. Windows behaviour NOT VERIFIED (symlink tests ran on Linux).

## Pipeline
- `StatementImportPipeline`: parse (fail closed, nothing retained for an unparsable file) -> retain (hash from the store) -> retrieve -> parse the RETRIEVED bytes -> both parses must agree (`source_parse_unstable`) -> result with hash, key id and lines. Formats 1 (canonical CSV), 3 (MT940), 4 (CAMT.053); XLSX and others `statement_format_unsupported`.
- Parser versions: `canonical-csv-1` (existing), `mt940-1`, `camt053-1` (new names defined here; confirm).
- `StatementSourcePipelineTests` 11 cases, together with the store tests `FullyQualifiedName~StatementSource` 30/30 passed (unit).

## PostgreSQL facts (local-pg-test.sh, LOCAL EVIDENCE)
- `StatementSourceDatabaseTests` 5/5: retained hash == `BankStatementImport.FileSha256`, format and parser version equal the row, pipeline lines import under the retained hash with line count 2, tamper detected while the DB hash stays the anchor, company isolation, failing store refuses the import with no row written.
- Existing `ReconciliationIsolationTests` 4/4 and `BankReconciliationEndpointTests` 9/9 still green (not edited).

Requests: REQUEST-001. No owner question was needed.
