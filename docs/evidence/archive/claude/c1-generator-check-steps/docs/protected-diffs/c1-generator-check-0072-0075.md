# Protected diff C-1: generator `--check` steps for company migrations 0072-0075

Status: PREPARED ONLY (owner directive C-1, 2026-12-13). Not applied to `main`, no PR touches `.github/**`. Base: `origin/main` @ 1e3dc3bb.

- Patch: `docs/protected-diffs/c1-generator-check-0072-0075.patch`
- SHA-256 of the patch file: `580ea1309f50ab2f1b8a55005e9e34c67e1cc41c5ae49bd5133820e81077bb6a`
- Verified: `git apply --check` succeeds on current `origin/main`. Purely additive: 8 added lines, 0 removed, in `.github/workflows/backend.yml` job `backend-build-test`, inserted right after the existing 0071 step (the run of earlier generator steps is unchanged, every existing check is preserved).

## Added YAML (exact)

```yaml
      - name: Verify the company 0072 (attachment scan state and stored quota limits, Phase 3.12 remainder) generated schema is current
        run: node tools/schema/company-0072-attachment-scan-quota.cjs --check
      - name: Verify the company 0073 (recurring run ledger, Phase 3.20-3.26) generated schema is current
        run: node tools/schema/company-0073-recurring-run-ledger.cjs --check
      - name: Verify the company 0074 (bank reconciliation, Phase 3.20-3.26) generated schema is current
        run: node tools/schema/company-0074-bank-reconciliation.cjs --check
      - name: Verify the company 0075 (print templates, Phase 3.20-3.26) generated schema is current
        run: node tools/schema/company-0075-print-templates.cjs --check
```

## Authorization status per step

| Step | Status | Evidence |
|---|---|---|
| 0072 | NEW (not authorized) | `docs/MIGRATION-AUTHORIZATION-INDEX-2026-12-11.md` (line ~101): 0072 and 0074 were revised under new policies, new hashes, separate authorization pending; the numbers stay reserved. |
| 0073 | ALREADY authorized | Patch C (10 additive steps) at `docs/protected-diffs-batch3` @961b8a21 (`generator-check-steps-backend.patch` carries the exact 0073 and 0075 lines); Batch 3 applied only its reduced 8, "the 0073/0075 steps go with their own batch" (index line ~101; `docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md` Protected patches row). Step text above is identical to the authorized text. |
| 0074 | NEW (not authorized) | Same as 0072. |
| 0075 | ALREADY authorized | Same as 0073 (text identical). |

Note: the authorized scope (Patch C) is exactly the 0073 and 0075 lines; 0072 and 0074 (and the already-applied-by-batch-3 steps) need a new owner instruction naming them. If that is withheld, drop the 0072 and 0074 lines (4 lines) and the remaining patch is within the authorization. Owner-only `ci-change-approved` label is still required for either variant.

## What each step verifies

Each generator (`--check`) regenerates, deterministically from its SQL template (single source, opaque physical names derived as prefix + SHA-256(seed + token)), the migration SQL and the C# name map, and fails if the committed files differ. It catches hand edits, drift and a changed seed. They are file-comparison only (no database). 0072: `company-0072-attachment-scan-quota.cjs` (scan state, quarantine release, quota limits; Phase 3.12 remainder, D-223, D-412). 0073: recurring run ledger (3.21a). 0074: bank reconciliation tables and guards (3.20a). 0075: print template data model (3.26a). They do NOT verify the SQL's behaviour (PostgreSQL integration tests do) nor that it is authorized.

## Ordering and gating problem

Where the files live today: 0072 generator + `0072_company_attachment_scan_quota.sql` on `feature/3.12-remainder-local`; 0073 and 0074 on `feature/b6-drafts-local` (also on `docs/review-3.20-0074-rev*` branches); 0075 generator on `docs/review-3.20-0074-rev2..5` (b6 line). None is on `main`. A step whose generator file is absent fails immediately (`Cannot find module`), so on `main` (and on any PR whose tree lacks the files) `backend-build-test` goes red.

Sequencing rule: a generator step and its generator, SQL, and C# map must arrive in the SAME PR (the integration/batch PR that brings migrations 0072-0075 in). Never merge the patch alone, and never add a step for a number whose files are not in the PR tree. Plan:
1. The batch PR first integrates the migration files in contiguous number order (loader refuses gaps; 0067-0071 are already on `main` so 0072 is next; allocation in `docs/INTEGRATION-STATUS.md`). A number renumbered at merge changes the generator filename and seed-independent output, so regenerate and rebuild this patch against the final filenames before applying.
2. Apply the patch (`git apply docs/protected-diffs/c1-generator-check-0072-0075.patch`) in that same PR, only for the numbers actually included (0072 and 0074 only once their separate SQL authorization exists; otherwise the numbers stay reserved and 0073/0075 cannot load either because of the gap, so in practice 0073-0075 SQL and steps wait for 0072, or the owner decides to reorder/renumber and the patch is regenerated).
3. Dry run locally before the PR: for each step run the command from the repo root on the integrated tree; also `scripts/ops/local-ci.sh` where it covers backend generator checks.

## Which hosted jobs run it / gating

- `backend.yml` triggers on pull_request with paths `src/backend/**`, `tests/**`, `.github/workflows/backend.yml` and `backend-selfhosted.yml`, and on push to `main`. A PR touching `backend.yml` runs `backend-build-test` (the job holding these steps; the PostgreSQL shards run in the same workflow). A batch PR touching `src/backend/**` triggers it anyway. `backend-selfhosted.yml` has no generator steps today (0 matches), so self-hosted mode does not run them (pre-existing gap, not changed here).
- `verification.yml` (and `verification-selfhosted.yml`) job "Guard against weakened verification" runs the BASE copy of `tools/verify/ci-guard.js` on PRs and reads `CI_CHANGE_APPROVED` = the PR has the label `ci-change-approved`. A protected workflow change fails that guard without the label; additive steps are expected to be judged non-weakening but the label is still required by policy (`CLAUDE.md` Autonomous merge policy; the label is applied by the owner only, never by an agent). `merge-gate.yml` and `verify-head` then check the exact head.
- Flow: owner instruction naming exactly this patch (and the 0072/0074 authorizations) -> batch PR containing files + steps -> owner applies `ci-change-approved` -> hosted checks on exact head -> independent full-diff review -> merge via `gh pr merge --merge --match-head-commit`. A PR changing protected files is never self-merged without the recorded owner instruction covering exactly it.

## Independent review needed

A separate agent (not the author) reviews the full diff against `origin/main`: confirm the patch is additive only, every existing step and trigger intact, step names/commands match the files actually in the PR, each generator `--check` passes locally on the integrated tree, number/filename allocation matches `docs/INTEGRATION-STATUS.md`, and the 0072/0074 steps are present only if separately authorized. Record per `docs/review-records/TEMPLATE.md`.

## Risks

- Red `main`/PR CI if applied before the files are present or after a renumber (mitigation: same-PR rule, regenerate the patch).
- Applying 0072/0074 steps without their own authorization exceeds Patch C (mitigation: split variant above).
- The self-hosted runner mode does not run these checks (pre-existing).
- Generator `--check` proves reproducibility, not correctness of the SQL; migration authorization and PostgreSQL tests remain separate.
- Patch applies to the `backend.yml` of 1e3dc3bb; if `main` moves in that region, re-run `git apply --check` and regenerate.
