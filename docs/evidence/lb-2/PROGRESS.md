# LB-2 PROGRESS

## Store (V-36 condition 2)
- `EncryptedStatementSourceStore` over `EnvelopeEncryptor` + read-only reuse of `EncryptedFileStore.Create/Read/Exists` (its `Replace` and `Delete` are never called; the type family has no delete/replace/purge member, pinned by a reflection test).
- File `<sha256[..32]>.enc` per company folder; envelope context `stmt-source|company|sha256|format` so a file moved to another company or renamed fails authentication; plaintext framing carries format and parser version.
- SHA-256 recomputed on store (caller hash is only a claim: `source_hash_mismatch`), on read-back after store, and on every retrieval/verification.
- No overwrite: identical re-retain is accepted only after the existing file decrypts, verifies and equals; otherwise `source_conflict`. Tampered file is kept as found and reported `source_tampered`.
- Key rotation: files under a retired key open while the key is in the ring; a removed key is `source_key_unavailable` (not tampering).
- Root must be absolute without `..`; root, company folder and file must not be links (`source_path_unsafe`); hash is `^[0-9a-f]{64}$` so no path can be built from it.
- Tests: `StatementSourceStoreTests` 19/19 (round trip, ciphertext-only on disk, wrong company, rename, tamper, idempotent, conflict, rotation, traversal, symlink dir and file, no deletion member, cancellation). Windows behaviour NOT VERIFIED (symlink tests ran on Linux).
