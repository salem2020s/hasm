# Owner authorization package, 2026-12-13 (protected changes C-1, C-3, C-4, C-5, C-6)

Status: PREPARATION ONLY. Nothing here is applied, no protected file is changed, no label is applied by an agent. Direction of every item was approved in principle by ODR-2026-12-13-C-1..C-6 (D-588, D-590 to D-593, `docs/INTEGRATION-STATUS.md`); each item below still needs your exact authorization of the exact diff. Authorization of one item never covers another. Hashes below were recomputed with `sha256sum` on the actual patch bytes on 2026-12-13, and every patch passed `git apply --check` against `origin/main` @ 46928e10 in a clean worktree.

Patch locations (the patch files are on unmerged branches, not on `main`):
- `origin/claude/c1-generator-check-steps` @ 3a4cc28f: `docs/protected-diffs/c1-generator-check-0072-0075.patch`
- `origin/claude/protected-diffs-c3-c6` @ b177437b: `docs/protected-diffs/` (all other patches)

| Item | Patch file | SHA-256 (recomputed) | Files | Needs |
|---|---|---|---|---|
| C-1 | `c1-generator-check-0072-0075.patch` | `580ea1309f50ab2f1b8a55005e9e34c67e1cc41c5ae49bd5133820e81077bb6a` | `.github/workflows/backend.yml` (+8) | label; same PR as the 0072-0075 files |
| C-3a SA-04 | `sa04-pin-actions-to-sha.patch` | `cc76eec65bd9d5d41ba3dd1dcc00fdeefa4ef3d6ba2a95cd1b30847c3d2b9c50` | 18 workflows, 5 files in `tools/verify` | label + provenance check |
| C-3b SA-05 | `sa05-rust-audit-and-dependabot.patch` | `14d3370c2ead011f6d763d4bf751719df01e7da8d9cf2765c9b64ac35623fff7` | new `dependabot.yml`, new `rust-audit.yml` | label |
| C-4 step 1 | `c4-licensing-workflow.patch` | `a90544f034dd9c137a3b01f5944944774d990962f91d6af48a7f9221667bb49e` | new `.github/workflows/licensing.yml` | label |
| C-4 step 2 | `licensing-tests-ci-step2-required-check.patch` | `ca60a437c62784283322a52f8d969fab4b127906a332869a66a52fefe3a10e12` | `required-checks.json`, `tools/verify/check-docs.js` | label, only after green baseline |
| C-5 | `c5-v14-migration-guard.patch` | `32769cc06d6fc6931c90f337ab55aa404c7e30692cdef7d9cc75368d4ddbffd9` | 3 files (+43/-7), src and tests | instruction + Opus security/DB review |
| C-6 | none | n/a | `known-gaps.json`, `known-gaps.test.js` | cannot be prepared yet |

## C-1: generator `--check` steps for company migrations 0072-0075
1. Changes: adds 4 `node tools/schema/company-007x-*.cjs --check` steps (8 lines, additive, after the 0071 step) to job `backend-build-test` in `backend.yml`. Why: detects hand edits or drift of the generated migration SQL and C# name maps. File comparison only, no database.
2. Risk: if applied without the generator, SQL and map files of that number in the same tree, `backend-build-test` fails with `Cannot find module`. The patch must go in the SAME PR that brings migrations 0072-0075 (`origin/claude/migrations-0072-0075-integration`, which already carries these 8 lines, commit 99cb55a6; the branch's own diff of that commit has a different hash, d16b9dfa..., because it is a commit diff, not the patch file; the patch file hash above is the one to authorize). A renumbering invalidates it.
3. Scope of earlier authorization: the 0073 and 0075 lines are already covered by Patch C (docs/protected-diffs-batch3); the 0072 and 0074 lines are NEW and need your instruction naming them (they depend on the exact-SQL authorizations of 0072 rev8 and 0074 rev5, ODR-2026-12-13-A-1/A-2, already given). If you withhold 0072/0074, drop those 4 lines.
4. You say: "I authorize protected patch C-1, sha256 580ea130...bb6a, for the 0072-0075 integration PR only" and apply `ci-change-approved` to that PR.
5. Fail-closed until then: the integration PR cannot merge (protected file, no label); migrations 0072-0075 stay unactivated. NOT in scope: SQL authorization, activation, `backend-selfhosted.yml` (has no generator steps; pre-existing gap). Also note the integration branch changes the PostgreSQL registry in `backend.yml` (3180 -> 3272 on that branch; the branch diff also drops two class entries that exist on main only because the branch predates them, to be reconciled when main is merged in); that is DP-02 registry bookkeeping, not part of C-1, and is independently reviewed separately. NOT VERIFIED here: the generator checks on the integrated tree (not run in this task).

## C-3: SA-04 (pin Actions to commit SHAs) and SA-05 (Rust advisory scan, Dependabot)
1. Changes: SA-04 replaces each mutable `uses: x@vN|stable|master` by a full commit SHA with the old ref as comment (125 lines, no step added or removed; seven distinct pins) in 18 workflows, `tools/verify/ci-guard.js`, `tools/verify/golden/backend-pg-jobs.tpl` and three guard tests whose expected strings follow the pins. SA-05 adds `dependabot.yml` (github-actions, weekly, limit 5) and `rust-audit.yml` (job `rust-audit`, `cargo audit` 0.23.0 on `src/desktop/src-tauri/Cargo.lock`). Why: immutable third-party code, advisory scan.
2. Risk: a wrong or fork-only SHA would pin attacker code. UPSTREAM PROVENANCE OF THE SEVEN SHAs IS NOT VERIFIED (no GitHub API access to those repositories in the preparing session); an independent verifier must run, per pin, `gh api repos/<owner>/<repo>/commits/<sha>` and compare with the tag object (peeled). `rust-toolchain@master/@stable` are moving branches: pinning is a one-time snapshot you accept. The original SA-05 patch failed an existing test; the revised patch adds the required `HASM_RUNNER_MODE` gate line (test untouched). `cargo audit` install and toolchain 1.90.0 were never executed.
3. Dependencies: provenance check first; `rust-audit` is registered in `required-checks.json` only in a later protected PR after a green hosted run.
4. You say: "I authorize C-3 SA-04 (sha256 cc76eec6...9c50) after the provenance check is recorded, and SA-05 (sha256 14d3370c...fff7)", and apply the label to each PR.
5. Fail-closed until then: workflows keep mutable tags; no Rust advisory gate. NOT in scope: registering `rust-audit` as required, any other workflow change. Local evidence reported by the preparer (not re-run by me): tools/verify tests 234 of 235 pass, same as main.

## C-4: licensing service CI workflow and required check
1. Changes: step 1 adds `.github/workflows/licensing.yml`, job `licensing-service-tests` (hosted only, ephemeral postgres:16, exact TRX count 76). Step 2 registers the check in `.github/required-checks.json` and `tools/verify/check-docs.js`. Why: the service-side codec has no CI today (finding M1, `docs/PROTECTED-CHANGE-REQUEST-LICENSING-CI.md`).
2. Risk: the count 76 comes from `--list-tests`, NOT from an executed run (needs PostgreSQL); the first hosted run may show a different number and the patch must then be corrected raise-only. The original patch said 73 and would have failed its own check. Registering a failing check as required would block PRs.
3. Dependencies: step 2 only after a green hosted baseline on the PR and on a push run of `main`; `ci-guard` refuses a new required job in the same change as its new workflow.
4. You say: "I authorize C-4 step 1 (sha256 a90544f0...bb49e) now and step 2 (sha256 ca60a437...e12) only after the baseline is green", with the label on each PR.
5. Fail-closed: licensing activation stays blocked (this does NOT authorize activation; the compromised-signing-key allow-list blocker is separate). NOT in scope: licensing code, activation, the 4.2 design.

## C-5: MigrationGuard V-14 hardening (L-1, L-2)
1. Changes: `MigrationGuard.cs`, `ApprovedNotNullDrops.cs`, `MigrationGuardTests.cs` (+43/-7). L-1: refuses a script where the count of `NotNullDropText` matches differs from the accepted whole top-level statements (a "DROP NOT NULL" inside a block comment or string is refused). L-2: allow-list entries are bound to Set and Version in the ordered-set path. Why: V-14 security review L-1/L-2.
2. Risk: behaviour change (one existing test inverted per L-1); only new refusals, no allow-list widened. Preparer reports 305 guard/trigger-switch tests passed and mutation checks; NOT re-run by me; full backend build/PostgreSQL not run.
3. Dependencies: independent review for security and database integrity (Opus per policy) bound to the exact patch.
4. You say: "I authorize C-5, sha256 32769cc0...ffd9, after the independent review is recorded" (and the label if the PR is treated as protected).
5. Fail-closed: current name+checksum binding stays. NOT in scope: any migration, schema or data change.

## C-6: A13 known-gaps pin removal
Cannot be specified: the A13 commit does not exist; 4 of the 6 pins are target assertions (removing them drops a regression guard); required geometry and fidelity evidence is missing. No patch, no hash, nothing to authorize now. It needs the Codex batch head with A2-A4, your list of entry ids, and a green ui-geometry run. Pins stay in force.

## Suggested single message
"C-1 (580ea130...bb6a), C-3 (cc76eec6...9c50 after provenance, 14d3370c...fff7), C-4 step 1 (a90544f0...bb49e), C-5 (32769cc0...ffd9 after review): authorized as described in docs/OWNER-AUTH-PACKAGE-2026-12-13.md; C-4 step 2 and C-6 not yet." Labels are applied by you per PR.

## Item C-7 (proposal, optional): merge-gate noise on already-merged PRs
Observation (PR #785): run 49146518102 of `.github/workflows/merge-gate.yml` started 18:23:43Z, three minutes after the merge (18:20:23Z), because the `labeled` event (`ci-change-approved` applied 18:23:41Z by the owner after the merge) triggers the workflow on the closed PR; the gate then fails closed (PR closed, `main` advanced). Not a regression: the pre-merge run 49146055273 passed on the same head, and every check of the post-merge `main` commit 46928e10 is green.
Proposed change (protected file, NOT applied, needs your explicit instruction): add `if: github.event.pull_request.state == 'open'` at job level of `merge-gate` so a closed or merged PR skips the job instead of failing; no check on an open PR changes. Practical alternative with no code change: apply `ci-change-approved` before the merge, not after.

## Owner authorization recorded (2026-12-13, owner message in the session; hashes are those of the patch bytes above)
| Item | SHA-256 | Authorized | Condition |
|---|---|---|---|
| C-1 | 580ea1309f50ab2f1b8a55005e9e34c67e1cc41c5ae49bd5133820e81077bb6a | yes | for the 0072-0075 integration PR only (commit 99cb55a6 added-lines verified identical to the patch) |
| C-3a (SA-04) | cc76eec65bd9d5d41ba3dd1dcc00fdeefa4ef3d6ba2a95cd1b30847c3d2b9c50 | conditional | verified upstream provenance of the pinned SHAs (NOT YET VERIFIED) |
| C-3b (SA-05) | 14d3370c2ead011f6d763d4bf751719df01e7da8d9cf2765c9b64ac35623fff7 | conditional | successful validation (NOT YET DONE) |
| C-4 step 1 | a90544f034dd9c137a3b01f5944944774d990962f91d6af48a7f9221667bb49e | conditional | actual hosted test count |
| C-5 | 32769cc06d6fc6931c90f337ab55aa404c7e30692cdef7d9cc75368d4ddbffd9 | conditional | independent security and database review (NOT YET DONE) |
| C-4 step 2, C-6 | - | NOT authorized | - |
| C-7 | - | patch to be prepared, independently verified and presented for approval | labels requested separately |
Labels (`ci-change-approved`) are never applied by an agent; they are requested from the owner per PR.

## C-7 decision (owner, 2026-12-13): DEFERRED, NOT authorized
The owner declined the protected patch (final patch sha256 1bb796062f5bcfa5b0a53fb24e2602fcb1c25690e44f957585b33416a8271330, branch `claude/c7-merge-gate-patch`, independent verification record on `docs/review-c7` 9373f557): the cosmetic benefit does not justify the residual shared-head API consistency and race-condition risk. The existing fail-closed merge gate is preserved unchanged. The late-label failure on an already merged PR (run 49146518102) is accepted as harmless noise; the practical mitigation is to apply `ci-change-approved` before the merge. No further C-7 work unless the owner reopens it. A separate existing gap (quoted `"if"` keys not caught by the guard on `main`) is recorded as a follow-up for the owner's next protected-CI package.
