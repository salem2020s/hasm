# Evidence correction and registry exact-hash request (follows owner Decision 1, 2026-12-15)

Does not modify the authorized document (`OWNER-AUTHORIZATION-0076-0082-FINAL-2026-12-15.md` @ `fea4acd1`).

## 1. Correction of the validation evidence description
- The authorization document and the lead's presentation said r8 Run A is "the same migration SQL bytes as Run B". That is WRONG. Run A (`validation/r8-run-a` @ `44cc77a4`) contains migration 0076 only; Run B (`ad1ea8f1`) and the candidates contain 0076..0082 (checked by listing the Migrations directory of each tree: Run A 1 file, Run B 7, candidate 7).
- Consequence: Run A is NOT a second validation of 0077..0082. The validation of 0076..0082 bytes is Run B (3922 executed, 3922 passed, 0 failed, 0 skipped) plus the exact-head candidate run below. Run A is only a second run of the 0076-only tree.
- Owner's own check (ChatGPT): the 52 pinned final-tree files are identical between Run B and candidate `693211b6`.

## 2. Registry gap for Batch 1 and Batch 2 integration facts (DP-02, protected `.github/workflows/backend.yml`)
The registry (3864 tests, 649 classes at the authorized bytes) does not list four invariant classes that exist on the launch base; the harness only runs registered classes, and the registry text says an unregistered class must fail. Not silently omitted:
| Class | Facts | Source |
|---|---|---|
| `RecurringRunLedgerInvariantTests` | 5 | Batch 1 (registry request `PG-REGISTRY-REQUEST-LB-NEXT-B1-INVARIANTS.md`) |
| `ReservationResolutionInvariantTests` | 5 | Batch 1 |
| `RecurringClaimRaceInvariantTests` | 3 | Batch 2 |
| `StockLedgerReconcileInvariantTests` | 3 (corrected: tautological fact removed, constructed-difference fact added; verified by `--list-tests`) | Batch 2 delta review `0783d975` |
Total +16, header 3864 to 3880, classes 649 to 653 (recomputed from the file: 653 classes, sum 3880).

Requested change: on `.github/workflows/backend.yml` at the authorized bytes (`b6bb2a7d`) add one comment line and one registry line before the closing `}` of the EXPECTED block and change `(3864 tests,` to `(3880 tests,`. Candidate: branch `claude/final-cand-lb-master-01-reg` @ `8e1d34f64405c330eeeaf62b83c3d3a53e3a30ce`; resulting file sha256 `de0b604da184d32eb81cdf2dbe0c1a0da06f35d990fa9170894c424304afa314`. It contains no lowering, removal, filter or workflow-execution change.

## 3. Validation plan
- The exact-head candidate PostgreSQL run is on `8e1d34f6` (= `693211b6` + only this registry change), so every launch-relevant fact, including the four classes, runs under strict registry accounting. The registry change is NOT applied anywhere until the owner approves the exact hash.
- r8 Run A continues (second run of the 0076-only tree).
