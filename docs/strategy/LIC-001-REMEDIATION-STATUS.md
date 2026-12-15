# T-LIC-001 remediation status (D-569 blockers B1 to B9)

Branch `claude/lic001` (from `feature/batch-1-2-cloud`). Source: `docs/PHASE-4.2-D569-BLOCKER-AUDIT.md`. Nothing is activated, wired, migrated or generated; gates stay closed. The independent exact-head security re-review (B1) has NOT happened; this document does not claim it.

New in this slice (D-651): `EntitlementCodec.KeySetIsValid`, used by `EntitlementVerifier`, `StatusTokenVerifier` and `SignedAllowList`. A trusted key set with the same public key under two ids (for example a good alias id next to a compromised id) is refused as a whole, because the holder of a compromised key could otherwise sign under the good alias and bypass the compromised flag (audit L4 follow-up, review L-4).
Tests: `EntitlementVerifierTests.Same_public_key_under_a_good_alias_id_and_a_compromised_id_fails_closed_for_the_whole_set`, `StatusTokenTests.Key_confusion_unknown_wrong_compromised_reserved_and_domain_separation` (alias line), `SignedAllowListTests.Duplicate_key_ids_and_an_oversized_file_fail_closed` (alias line), `SignedAllowListTests.A_signer_that_is_itself_marked_compromised_or_same_material_under_another_id_is_refused` (code now `allowlist_invalid`, still a refusal). Mutation check: removing the duplicate-key test in `KeySetIsValid` fails 4 tests; removing the first-import guard of the compromised key in `EntitlementVerifier` fails `Compromised_key_accepts_only_the_exact_allow_listed_payload_and_never_on_first_import`.

| # | Item | Status | Blocked on / evidence |
|---|---|---|---|
| B1 | Independent exact-head security re-review | BLOCKED (review gate) | Opus review of the head after this slice; L4b/L4c has no review record. Not claimed here. |
| B2 | Review records on `main` | BLOCKED (docs integration, not code) | records live on `docs/review-*` branches; fold in by a docs PR. Records present on this branch: `licensing-exact-head-review.md`, `licensing-delta-review.md`, `licensing-delta2-review.md`, `4.2-L3A-licensing-service-review.md` |
| B3 | Migrations (Trial counter, L4b tables, local floor file, service schema, `status_token` column) | BLOCKED, owner exact-SQL authorization | migration request only; no SQL written |
| B4 | Protected CI for licensing service tests | BLOCKED, protected change | `docs/PROTECTED-CHANGE-REQUEST-LICENSING-CI.md` |
| B5 | Key custody, hosting, production keys, issuance (DP-13/DP-21, OD-7) | BLOCKED, owner | untouched; fail closed. Signed allow-list distribution (HSAL1 producer, persisted highest serial per key) depends on it |
| B6 | Two-person approvers as verified principals; 64-bit serial | BLOCKED (design + schema; the serial change needs SQL: migration request) | client side already 64-bit (D-569) |
| B7 | L4b/L4c wiring, Program.cs, seat leases, activation flows, HACTREQ1 | BLOCKED (later slices, activation gated); intentionally not wired | no wiring added |
| B8 | Option A before any company selection; re-selection cooldown | BLOCKED, owner/lead question (recorded once in the audit) | fail closed stays |
| B9 | Native Windows verification (CNG/TPM/DACL/DPAPI), real PostgreSQL service tests | NOT VERIFIED | target-platform validation per `docs/PRE-MERGE-TARGET-VALIDATION.md` |
| code | N1, N2, L1, L3, D3 to D5 of the earlier audit | DONE earlier (see audit) | tests named in the audit |
| code | Key-alias / duplicate-SPKI key-set validation (review L-4) | DONE in this slice | tests above |
