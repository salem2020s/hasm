# LB-MASTER-01C launch record (Cloud lead)

Candidate: `32c9d8604c535d8917ec00c3f7331687f6106cd2`, tree `f60236705c1db07de1bc2db248b45d7a97e5bf6e` (branch `validation/cand-final`). Assignment sha256 `08d86e78e24327c95a40dad94252590b33bb0e9676561dcacf690ab474f4df72`. The launch ref is NOT published; nothing here authorizes a migration, SQL activation or protected change.

## Evidence (LOCAL EVIDENCE unless stated; hosted CI none, no PR)
- Unit `Hasm.Infrastructure.Tests` on code commit `e9fba2ad`: 7805 total / 7805 passed / 0 failed / 0 skipped (the launch commit differs from it by documents only).
- Admission pre-flight (real `manifest_error` + validator): `PREFLIGHT OK`, hash matches.
- Targeted PostgreSQL via `cloud-validate.sh` (run 1797426763, `--trusted-ref validation/cand-final`, shards 2,5,8 of 8): **SUBSET PASS, not a full-suite result.**
  - shard 2: executed 398 / passed 398 / failed 0; 79 classes at registered counts
  - shard 5: executed 483 / passed 483 / failed 0; 82 classes at registered counts
  - shard 8: executed 533 / passed 533 / failed 0; 83 classes at registered counts
- Full PostgreSQL run on the exact SHA started in parallel with Local development (Option 2); result will be appended here. Only `FULL SUITE PASS` counts.
- NOT covered by Cloud PG: `MasterReportDesignerAtomicCreatePgTests`(3), `MasterSalesDraftImmutabilityPgTests`(4), `MasterSupplierClearingSqlTests`(7) are not in the backend.yml registry, so no shard executes them; owner-side `local-pg-test.sh` evidence is required (NOT VERIFIED).
- NOT VERIFIED: hosted CI, native Windows/Tauri, owner-side WSL validation of this candidate.

## Owner approval and publication
- Owner approval of the isolated Local launch for exactly this commit/tree/assignment hash was given in the owner's message of 2026-12-16 (isolated Local development only; no migration, protected change, production activation or final integration authorized; S1 budget checkpoint binding; the three unregistered PostgreSQL classes are validated separately on the owner's machine).
- `launch/lb-master-01c` published at `32c9d8604c535d8917ec00c3f7331687f6106cd2`; remote SHA verified with `git ls-remote`; tree `f60236705c1db07de1bc2db248b45d7a97e5bf6e` verified; sha256 of `docs/local-worker/next/LB-NEXT-ASSIGNMENT.md` at that commit = `08d86e78e24327c95a40dad94252590b33bb0e9676561dcacf690ab474f4df72`.
- Full PostgreSQL run on this SHA and N-6 hardening continue independently (not launch prerequisites).

## Full PostgreSQL result (LOCAL EVIDENCE)
- `cloud-validate.sh --sha 32c9d8604c535d8917ec00c3f7331687f6106cd2 --trusted-ref validation/cand-final`: verdict **FULL SUITE PASS** (8 of 8 shards, aggregate verify run). Per-shard executed = passed, 0 failed: 556, 398, 433, 479, 483, 529, 527, 533 (sum 3938, including the SafetyGateTests facts of shard 1). Hosted CI none (no PR).
- Still NOT covered by Cloud PG: the three unregistered classes (3/4/7) and Local's recurring classes (22/22 reported by Local, LOCAL EVIDENCE of Local).
