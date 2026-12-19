# Independent delta review 2: batch 8/9/10 integrated, 80b3898e..ef659f85 (fix of N-1)

* **Pull request:** #0 (no PR yet; batch branch `batch/8-9-10-integrated`, delta confirmation of finding N-1 of `batch-8-9-integrated-delta-review.md`)
* **Head SHA reviewed (full 40 characters):** ef659f85d9fe811786ec7e6bf9ee045b9e93a898
* **Reviewer context:** separate Claude agent (model family Claude Sonnet 5.5), own worktree at the head, not the author's context. Prompt summary: check both changed role lookups in ApprovalDescriber.cs, the 2 new PostgresFact tests, the backend.yml bookkeeping (5 to 7, 3166 to 3168), and mutation-check both tests. This adds to, and does not replace, the full-diff review of the final head (not repeated here).
* **Scope read:** the full delta `git diff 80b3898e ef659f85` (3 files: ApprovalDescriber.cs, AccessApprovalRegressionTests.cs, .github/workflows/backend.yml); RoleAsync permission query in ApprovalDescriber.cs.
* **Checks run (commands and results):** by script, the sum of the EXPECTED registry block of backend.yml is 3166 at 80b3898e and 3168 at ef659f85, and the header text says 3168; the diff of backend.yml is exactly the header number and the one line `AccessApprovalRegressionTests` 5 to 7 (raise-only, nothing else). `scripts/test-pg/run-isolated.sh /home/user/wt-d2 --build --filter FullyQualifiedName~AccessApprovalRegressionTests` with HASM_ISO_RESULTS=/tmp/hasm-res-rv: Passed 7, Failed 0 (subset run, no per-class registry check). Mutant 1 (both lookups reverted to `company_id = @c`): Failed 1, Passed 6; the failing test is `The_describer_resolves_a_preset_role_with_company_null_and_its_permission_list`. Mutant 2 (company filter dropped entirely, `WHERE id = @i`): Failed 1, Passed 6; the failing test is `The_describer_does_not_resolve_a_role_that_belongs_to_another_company`. Both mutants were reverted (`git status` clean).
* **Findings:** N-1 CLOSED. Both lookups (RoleNameAsync, RoleAsync) now use `(company_id IS NULL OR company_id = @c)`: preset roles resolve, a foreign-company role id does not (a non-null company must equal @c). The permission query that follows is keyed by the role id already resolved by the guarded lookup, so it cannot reach another company's role. The two new tests kill the two relevant mutants. No new findings.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** hosted CI, the full PostgreSQL registry run and the rest of the batch were not rerun in this delta review (filtered class run only).
* **Verdict:** approve

## Design fidelity
no UI effect: the delta changes describer code, a test class and a registry count only; no screen, component, token or UI string. Design gate not applicable.
