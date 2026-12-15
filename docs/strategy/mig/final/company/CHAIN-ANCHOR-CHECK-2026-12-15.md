# Chain anchor check: do the company chain patches apply on S6 delta-7 and delta-8? (2026-12-15; offline, NO PostgreSQL; nothing authorized or applied to the real tree)

Base: `origin/feature/batch-1-2-cloud` at 36c03269a (the chain INDEX names c4b3ac94 as its original base). Two throwaway worktrees (removed afterwards), each: S6 patch, then 0078, 0079, 0080, 0081, 0082, 0086 (`company/patches/*-protected-change.patch`), `integration-pins-0077-0086.patch`, `pg-tests-0078-0086.patch`, `pg-tests-qr7-guard.patch`, `pg-tests-resv-resolution-store.patch`, `pg-tests-n4-entity-lookup.patch`; each with `git apply --check` then `git apply`, cumulatively. Anchors: delta-7 `s6/owner-patch/s6-protected-changes.patch` b2b1c7093135e6d2ee6ea8ad4cadd7132ef2c148186b2d773a1ac932c6629bfa; delta-8 `s6/delta8-draft/owner-patch/s6-protected-changes.patch` 13702109ccc2bec63ac48214922cb500f72d3f4a592ae2c66d45cd57e7ae5910. `pg-tests-local-v2-m1.patch` was NOT tested (it needs the Local V2 integration head, not in this base).

## Result matrix (identical for both anchors)
| Patch (sha256 prefix) | on delta-7 | on delta-8 |
|---|---|---|
| S6 patch | clean | clean |
| 0078 (6da9ddd1) | clean | clean |
| 0079 (82a61300) | clean | clean |
| 0080 (c7e6417c) | clean | clean |
| 0081 (2d22d091) | clean | clean |
| 0082 (47c483ac) | clean | clean |
| 0086 (dfed72ec) | clean | clean |
| integration-pins-0077-0086 (f6b08943) | clean | clean |
| pg-tests-0078-0086 (4b9f1d99) | clean | clean |
| pg-tests-qr7-guard (e2a9204a) | clean | clean |
| pg-tests-resv-resolution-store (d16e1857) | clean | clean |
| pg-tests-n4-entity-lookup (45f03d24) | clean | clean |

No conflict hunks: no rebased variant was needed, so `rebased-on-delta7/` and `rebased-on-delta8/` were NOT created and no hash changes. The delta-7 and delta-8 patched trees differ in exactly three files, all comment text of delta-8's L-1/L-2 fix: `0076_*.sql`, `tools/schema/company-0076-*.cjs`, `.github/workflows/backend.yml` (one comment line). No hunk the chain touches is affected.

## Consistency checks (both anchors, same result)
- Installed migration SQL byte-identical to the `.candidate` files: 0076 (delta-7 resp. delta-8 candidate), 0078, 0079, 0080, 0081, 0082, 0086: yes. So all chain SQL hashes in INDEX.md stay valid.
- Generators `--check` (0076, 0078, 0079, 0080, 0081, 0082, 0086): "schema files match the generator" in all 7, both anchors, i.e. generated names and dictionaries consistent.
- S6 `verify-candidate-equivalence.cjs` and `verify-patch-test-equivalence.cjs` (own folder for each delta): EQUIVALENT; test files identical minus banner (the schema-derivation test differs by the allowed loader variant). No equivalent scripts exist for the chain patches (INDEX documents the generator `--check` and diff method instead).
- Pins: with comment-only scratch placeholders for 0077, 0083, 0084, 0085 (never part of a patch; the loader refuses gaps) `dotnet build src/backend/Hasm.slnx`: 0 errors on both; integration test project builds, 0 errors (263 warnings, pre-existing kind). `dotnet test tests/unit/Hasm.Infrastructure.Tests` (no PostgreSQL; schema derivation, runtime-privilege completeness, pinned counts): 6549 passed, 0 failed on both. PostgreSQL integration tests: NOT RUN (the pin values in `integration-pins` are consistent only as far as unit/compile level shows). Note: the unit run includes `EngineCallerEnumerationTests`, which passes here.
- The delta-8 draft keeps the unexecuted-evidence caveat: its backend.yml comment says counts were run as LOCAL EVIDENCE on delta-7 bytes only and need re-verification on delta-8 bytes.

## Recommendation
The chain is anchor-neutral: it applies and builds identically on both. The "old S6 hash 10b2896c" in INDEX.md and the owner packages is merely stale text (the bindings are on the chain patch hashes, which still apply). Authorize the chain against delta-8 IF the owner is willing to authorize the delta-8 S6 patch (13702109...): it only removes the Low findings L-1/L-2 (stale "not executed" wording) with no SQL change, and avoids authorizing a known-stale delta-7 text. If delta-7 is already authorized by hash, the chain needs no change either (apply order S6 first, as in INDEX). Either way the INDEX/consolidated authorization text should name the exact S6 hash. Do not mix: the S6 patch hash chosen by the owner must be the one named in the chain request. Limits: apply/compile/unit-level only; PostgreSQL behaviour of every migration remains NOT VERIFIED.
