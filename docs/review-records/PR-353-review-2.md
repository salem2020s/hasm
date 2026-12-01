# Independent review record

* **Pull request:** #353 (feature/phase-3-13-s4-reconciliation, Phase 3.13 S4-R1 read-only reconciliation report, D-318), round 2
* **Head SHA reviewed (full 40 characters):** 42f2c8e380168c0eb7df4efe5ddc8530adbc577c
* **Reviewer context:** separate agent (Claude, Anthropic Opus family, claude-opus-5-5), own detached worktree under the scratchpad, not the author's context. Prompt: independent adversarial review of the FULL diff origin/main...origin/feature/phase-3-13-s4-reconciliation and the delta 87958965..42f2c8e3; verify the round-1 fixes (M1 no-journal posting is not pending, mirroring StockPostingService.DeriveState; M2 separate-mode exclusion of I2 pinned; L1-L4), D-318 accuracy, mutation checks, registry 2163, read-only guarantees, report not wired and Complete/Clean false, hosted check-runs.
* **Scope read:** full diff origin/main (ec3841fb)...42f2c8e3 (12 files: backend.yml, DECISIONS.md D-318, PR-353-review-1.md, PermissionCatalog.cs, PrivilegedAccess.cs, CommercialReconciliationService.cs, PhysicalEventReader.cs, CommercialReconciliationTests.cs, AccessModelTests.cs, CommercialReconciliationReportTests.cs, ExecutionIntegritySchemaDerivationTests.cs, PrivilegedAccessTests.cs) and the delta 87958965..42f2c8e3; context: StockPosting.cs:91-95 (DeriveState) and 318-330 (journal created only when the bookable total > 0 or a negative-stock plan exists), InventoryValuationPeriodCloseProbe (no locks), round-1 record.
* **Checks run (commands and results):**
  * `bash scripts/session/disk-guard.sh ensure 15` (65% used) before; `clean` after.
  * Isolated 5433 cluster only, `scripts/test-pg/run-isolated.sh <worktree> --build --filter "FullyQualifiedName~CommercialReconciliationTests|FullyQualifiedName~Hasm.Database.IntegrationTests.Execution"`: 81/81 passed (CommercialReconciliationTests 4 plus every Execution* class).
  * Mutants (each applied alone, class run on the isolated cluster, file restored with git checkout; worktree clean afterwards):
    * no-journal rule (re-add `p.JournalEntryId IS NULL OR` to the pending check): fails exactly 1 test (A_free_goods_event_...).
    * separate-mode exclusion (ExecutingDocument drops `AND d.mode = 1`): fails exactly 1 test (A_consistent_company_...).
    * failed set `IN (5, 6)` -> `IN (6)`: fails exactly 1 test (Every_check_...).
    * pending set `IN (1, 2, 3)` -> `IN (1)`: fails exactly 1 test (Every_check_...).
  * Unit tests `dotnet test tests/unit/Hasm.Infrastructure.Tests` filtered to CommercialReconciliationReportTests, AccessModelTests, PrivilegedAccessTests, ExecutionIntegritySchemaDerivationTests, PhysicalEventSchemaDerivationTests: 50/50 passed (the IgnoreCase write regex does not match either source file).
  * main's `tools/verify/ci-guard.js --base origin/main` at head: "no weakening of verification found".
  * Registry: backend.yml 358 classes, per-class sum 2163 = step title (main 2159 + 4); CommercialReconciliationTests 4 = 4 [PostgresFact].
  * `gh api repos/salem2020s/hasm/commits/42f2c8e3.../check-runs?per_page=100`: backend-build-test, ci-guard, secret-scan, dependency-scan, docs-traceability, guard-selftest, e2e-fullstack, pg-shard (1..4) and postgres-integration all completed success; skipped entries are the self-hosted twins.
  * `git merge-tree --write-tree origin/main HEAD`: CONFLICTS (main moved to 686481a7, PR 350 merged) in backend.yml, DECISIONS.md, PermissionCatalog.cs, PrivilegedAccess.cs, AccessModelTests.cs, PrivilegedAccessTests.cs. REST `mergeable` = null/unknown.
* **Findings:** 0 Critical, 0 High, 0 Medium, 1 Low (round-1 items all resolved).
  * Round-1 M1 FIXED in 42f2c8e3: the pending check now requires an existing journal with status 1, 2 or 3; a posting without a journal is reported nowhere, which mirrors DeriveState exactly (reversed first via NotReversed; no journal = NotRequired; 4 posted; 5/6 failed; else pending, the journal status CHECK being 1..6). The free-goods test is real: a zero-value receipt and a direct invoice of that item, the premise asserts the event's stock posting has a NULL journal, and the report is empty; the mutant fails it.
  * Round-1 M2 FIXED: the consistent-company test approves a covered separate-mode invoice (asserts Mode = Separate) and the report stays empty; the mode mutant fails it.
  * Round-1 L1 FIXED (statuses 2, 3, 5 cases added; both set mutants fail), L2 FIXED (contract documented in service summary, reader summary and D-318), L3 FIXED (comments aligned), L4 FIXED (IgnoreCase).
  * D-318 accurate for the head (no-journal state, as-of contract, registry +4 = 2163, 4 PostgreSQL tests and their content).
  * Unchanged and re-confirmed: one REPEATABLE READ transaction with SET TRANSACTION READ ONLY, rollback, no FOR UPDATE/SHARE or advisory lock in service, reader or probe; CommercialReconciliationService not referenced anywhere outside its file (no route); commercial_accounting Implemented=false so Complete and Clean are false.
  * Low L5 (process, not code): the branch conflicts with the current origin/main (PR 350 merged after this head). Merging main changes the SHA; registry total, permission catalog/privileged pins and DECISIONS must be re-reconciled and every exact-head gate repeated. The conflict resolution diff should be confirmed by a delta review.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** `node tools/verify/verify-head.js --pr 353 --expect-sha 42f2c8e3...` (main's copy) could not run: GraphQL is blocked (HTTP 403) in this session; check-runs verified through REST instead. Full local PostgreSQL regression not run (hosted 4-shard run of this head is green). Mergeability at this head: conflicts exist (see L5).
* **Verdict:** approve

## Resolution (author, validated against reviewed head 42f2c8e380168c0eb7df4efe5ddc8530adbc577c)

* **L5 fixed by merging main** (686481a7, PR 350 G7-1 with company migration 0048): both sides' permissions are kept (`company.reconciliation.view` and the three `company.flowmode.*` codes, both in no preset, both resources privileged, pins and tests list both); registry 2182 (main) + 4 = 2186 exactly (title and per-class entry; summed from the file); DECISIONS order D-315, D-317 (main), D-318. Checks after the merge: dotnet build 0 errors; unit tests 2300 of 2300; all 33 `--check` generator steps of backend.yml pass; base ci-guard clean. Full isolated PostgreSQL run on the merged tree (5433): 2242 of 2242 passed, registry found 2186, expected 2186, none skipped. The delta review of the merge is requested.
