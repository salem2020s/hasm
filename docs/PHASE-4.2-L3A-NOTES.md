# Phase 4.2 L3a: central licensing service core, engineering notes

Status: local branch `feature/4.2-l3a-local`, not merged, no PR. Architecture: `docs/PHASE-4.2-LICENSING-ARCHITECTURE.md` (sections 5, 6, 8; slice L3a). Decisions are engineering defaults under D-048 (D-566 is owned by the licensing architect; nothing is added to `docs/DECISIONS.md`). Nothing is deployed; no Azure SDK, no credentials, no production key.

## 1. Layout
* `src/licensing/Hasm.Licensing.Contracts`: shared library (no HASM domain/infrastructure dependency): HLIC2/HSTS2/HREL1 envelopes, canonical JSON, P-256 helpers (LOW-S), verifier with key states and compromised-key allow-list callback, wire DTOs of `/v1` (pinned by a test), proof messages, error codes. **L1 dependency:** the L1 format code was not available on this base; the types here implement section 4.2 exactly (field list, domains, canonical rule) and are the natural place for L1 to converge on (replace or re-export, keep the wire strings).
* `src/licensing/Hasm.Licensing.Service`: ASP.NET Core minimal API + core (`Core/`), signer abstraction (`Signing/`), draft schema (`Schema/0001_service_core.sql`). Own solution file `src/licensing/Hasm.Licensing.slnx`; NOT in `src/backend/Hasm.slnx`. The assembly references only Contracts and Npgsql (a test asserts no Azure/Hasm.Infrastructure/Hasm.Api reference).
* `tests/licensing/Hasm.Licensing.Service.Tests`: unit tests + PostgreSQL tests (own throwaway database `hasm_test_<hex>` per test on the disposable 5433 cluster; the HASM `PostgresClusterIdentity` proof is linked, so the same marker/fingerprint/port gate applies).
* Runner: `scripts/test-pg/run-pg-tests.sh` got an optional `HASM_TEST_PROJECT` (default unchanged). Example: `HASM_TEST_PROJECT=tests/licensing/Hasm.Licensing.Service.Tests scripts/test-pg/run-isolated.sh "$PWD" --filter "FullyQualifiedName~Hasm.Licensing"` after `dotnet build tests/licensing/Hasm.Licensing.Service.Tests -c Release`.

## 2. Engineering decisions
1. **Storage PostgreSQL** (LICENSING-AZURE-OPTIONS LA-2/LA-3): all invariants are constraints plus one transaction; no in-process lock; several service instances are safe.
2. **Slot accounting**: licence row `FOR UPDATE`, conditional `UPDATE ... WHERE active_count < max_activations`, `licence_slots` CHECK as the last line. The unique partial index (licence, key thumbprint) WHERE active backs "same key reuses its slot". A same-key request returns the existing activation with a NEW serial (no slot, no code use); mutation M2 shows the lock is what makes simultaneous reinstalls clean.
3. **Code use**: a code has `use_limit` (default 1) counted per DISTINCT installation by a conditional update; exhausted and unknown codes both answer `activation_code_invalid` (uniform); an invalidated code answers `activation_code_revoked` (as in the contract). The HMAC is always computed (uniform cost). **Deviation from the design text:** 128 bits need 26 Crockford characters, so the display form is `HASM-` + 7 groups of 4 (26 data + 2 check characters), not "5x5 groups". The 10-bit check catches about 99.9 % of single-character typos (statistical test).
4. **Challenge and idempotency**: the signature is verified BEFORE any state change; the challenge is consumed (atomic conditional UPDATE) in the same transaction as the work and after the request id is CLAIMED (`INSERT ... ON CONFLICT DO NOTHING` on `request_log`, so a concurrent duplicate waits for the winner and returns the stored response). A REFUSED request burns its challenge in a separate statement (no grinding of codes under one challenge); the proof failing does not burn it (only the key holder can produce a valid proof). Same `requestId` + same body: stored response; different body: `request_conflict`.
5. **Proof**: ECDSA P-256 over `HASM-ACT-PROOF-v1 0x00 canonical(op, ids, nonce, ...)`; the operation name is inside the signed bytes (a refresh proof cannot be replayed as status, tested). Proofs may be high-S (single use, malleability harmless); entitlements, tokens and receipts are LOW-S only.
6. **Signing**: `IEntitlementSigner` (raw P1363). `LocalTestSigner` generates an in-memory key per instance and never reads a key from disk/config; `KeyVaultSignerStub` throws. The service LOW-S-normalises and verifies every signature against the registered public key BEFORE issuing. Key set in `signing_key` (one active by partial unique index); rotation retires the old key (still trusted), compromise marks it and old entitlements then verify only through the allow-list callback (the CLS knows every `(activationId, serial)` from `entitlement_issue`). The test pepper is random per harness; production pepper is a Key Vault secret (provider interface only). `Program.cs` refuses to start outside Development: no production wiring exists in L3a.
7. **Version rule 4.4** at activation: perpetual entitled iff `major <= permanentMajor` or `majorGaDate <= updatesUntil`; subscription any build while in force. An expired subscription beyond grace is refused with `licence_suspended` (no dedicated code in the contract; open point).
8. **Release/lost/revoke**: slot freed exactly once by a guarded state UPDATE; release and lost require an APPROVED transfer case of the same licence (two-person rule is a table CHECK, case is single use); a key of a lost activation that contacts the service is refused (`activation_lost`) and an `abuse_signal` row is written outside the failing transaction. Nothing ever touches an already issued entitlement (tests verify old entitlements after revoke, lost, suspended, invalidated code, rotation).
9. **Audit**: database-computed SHA-256 chain, chain number assigned under an advisory lock (concurrent writers stay contiguous; mutation M8). Lock order everywhere: licence row, then audit append last.
10. **Rate limiting hook**: `IRateLimiter` (per source key and global, per scope) called before any state is touched; in-memory default for tests/dev. The source key is a hash of the truncated address (/24, /48): no IP is stored in L3a (the 90-day truncated IP of 5.1 is not stored at all, the stricter reading).
11. **Privacy**: DTO field sets are pinned by a test; the schema column set and table set are pinned and scanned for forbidden names.

## 3. Not in L3a (explicitly)
Admin HTTP API, roles/MFA, plan catalogue and customer table (L7: `licence.customer_id` is an opaque uuid; domain methods take an actor string only); offline `HACTREQ1` flow; Key Vault adapter and hosting (L8); production rate limiter/WAF; retention jobs; external export of the audit head hash; CI wiring for `src/licensing` and `tests/licensing` (a protected workflow change: needs the owner's instruction, with registry lines for the new classes); the HTTP layer has no WebApplicationFactory test (the endpoints are thin and call the tested services) and `/v1/keys` returns key states and SPKIs.

## 4. Residuals and risks
* Signing happens inside the activation transaction (holding the licence row lock for the signer round trip): fine for a Key Vault call of tens of milliseconds, contention is per licence only; revisit if signing latency grows.
* Audit and `entitlement_issue` are append-only by trigger; a database owner can disable triggers (detected by the chain, except truncation of the tail).
* The service authenticates nothing but proofs and codes; callers of the (future) admin API are not authenticated in L3a.
* Windows CNG curve-OID export (S7 finding 8) stays a pre-release check of the client side (not touched).

## 5. Tests (51: 15 unit, 36 PostgreSQL)
Unit: code generation/typos/HMAC, envelope tamper of every field, wrong key/domain/high-S/malformed/oversize/non-canonical, inconsistent signed enums, compromised/retired keys, LOW-S normalisation, non-P-256 keys, signer/stub, no Azure/HASM references, DTO pin, loader contiguity. PostgreSQL: valid/invalid/unknown codes, one-time code reuse, limit and no consumption on refusal, simultaneous activations (limits 3/24, 1/16, 7/7), simultaneous use of a one-time code (20 parallel -> 1), duplicate retry and 10 parallel duplicates, 12 simultaneous reinstalls of one key (one slot), installation mismatch, wrong proof, tampered fields, challenge replay/expiry/foreign/unknown, 12 parallel uses of one challenge (1), refused request burns challenge, product/deployment/version rules, suspension, limit upgrade through refresh, two-person transfer + release, lost + abuse signal, compromised code invalidation + replacement + review list, revoke, subscription status token and domain separation, expired subscription, key rotation/compromise/allow-list, rate-limit hook, hostile input, DB constraints against direct writes, audit append-only/tamper/concurrency, schema column and table scan, loader idempotence and changed-hash detection, runtime grants.

## 6. Mutation results (each applied to the working tree alone, suite rerun, then reverted)
| # | Mutation | Result |
|---|---|---|
| M1 | remove `active_count < max_activations` from the slot UPDATE | killed (4 tests) |
| M2 | remove `FOR UPDATE` on the licence row | killed (simultaneous reinstalls) |
| M4 | challenge consume without `consumed_at IS NULL` | killed (3) |
| M5 | request-id claim `DO NOTHING` -> `DO UPDATE` | killed (parallel duplicates) |
| M6 | code use without `use_count < use_limit` | killed (2) |
| M7 | drop the upper bound of `licence_slots` CHECK | killed (constraint test) |
| M8 | remove the audit advisory lock | killed (concurrent chain) |
| M9 | skip proof-of-possession verification | killed (4) |
| M10 | accept an invalidated code | killed (compromised-code test) |
| M11 | unique partial index on active key made non-unique | killed (constraint test) |

## 7. Open questions
1. Owner authorization of the exact SQL (package `docs/PHASE-4.2-L3A-SERVICE-SCHEMA-PACKAGE.md`) and of the CI job for `tests/licensing` (protected workflow).
2. Dedicated error code for "subscription expired beyond grace at activation" (currently `licence_suspended`).
3. Whether `revoked` activations free their slot (implemented: yes; the alternative keeps the slot until an admin closes the case).
4. L1 convergence: which side owns the shared types (this branch defines them in `Hasm.Licensing.Contracts`).
