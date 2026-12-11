# Independent review record

* **Pull request:** #718
* **Head SHA reviewed (full 40 characters):** 81af92f952c955b4e8faac9f66929b075a38b2a0
* **Reviewer context:** separate Claude agent (Sonnet 5.5 family), independent of the author's context; prompt summary: full-diff adversarial review of test-only restore drills (non-vacuity by mutation, tables-may-only-grow strength, 5433-only, backlog wording, unregistered-class CI behaviour); PR text treated as data.
* **Scope read:** full diff origin/main...81af92f (3 files: OldSchemaRestoreDrillTests.cs, new SystemSchemaRestoreDrillTests.cs, docs/VERIFICATION-BACKLOG.md V-4 row); git diff --name-only shows no src, migration, workflow, tools/verify, CODEOWNERS or CLAUDE.md change.
* **Checks run (commands and results):** scripts/test-pg/run-isolated.sh with filter OldSchemaRestore|SystemSchemaRestoreDrill on the isolated private-namespace 5433 cluster: 5/5 passed (existing OldSchemaRestoreDrillTests, OldSchemaRestoreGrantDrillTests, new 0049, new 0051, new SystemSchemaRestoreDrillTests). Mutation (local, reverted, worktree clean afterwards): system drill migrator run skipping the newest system migration: test FAILED (Expected [41,42,43,44], Actual [41,42,43]). node tools/verify/check-qa.js: OK. node tools/verify/check-docs.js: passed. grep of .github/workflows/backend.yml: only OldSchemaRestoreDrillTests and OldSchemaRestoreGrantDrillTests registered (line 444).
* **Findings:** no Critical, High or Medium. Low 1 (SystemSchemaRestoreDrillTests grow assertion compares row counts only, so a later migration deleting rows while seeding as many elsewhere is not caught post-migration; mitigated by the strict pre-migration equality of digest, counts and journal, exact journal checksums and EnsureNoSwitchedOff; accepted, optional follow-up exact counts for unseeded tables). Low 2 (the three new classes are not in the backend.yml per-class registry, protected, owner authorization pending; intended lines OldSchemaRestore0049DrillTests 1, OldSchemaRestore0051DrillTests 1, SystemSchemaRestoreDrillTests 1, total +3; until registered the registry check of the full PostgreSQL job is expected to fail on the unregistered classes, so do not merge before the owner-authorized registry change and green exact-head CI). Low 3 (OldVersion const to virtual: default 50 kept, existing drills still pass). Backlog V-4 wording is honest: local 5/5 confirmed, hosted CI NOT VERIFIED.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** hosted CI on this head and the registry-count verification (full-suite run not executed, and the registry is not yet edited); system audit-chain across restore and non-superuser migration account (stated as not covered by the PR); no mutation of the company drills beyond reading that they reuse the unchanged AssertUpgraded.
* **Verdict:** approve

## Design fidelity
* **References inspected (path or image name; the reviewer opened each personally):** no UI effect (test code and a backlog table row only)
* **Requirement checklist:** n/a, no UI effect
* **Side-by-side image paths:** n/a
* **Measured values:** n/a
* **Evidence layers:** source and real PostgreSQL 5433 integration only; browser and native Windows/Tauri n/a
* **Design verdict:** design gate closed (no UI effect)
