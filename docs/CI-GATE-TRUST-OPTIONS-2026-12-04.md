# CI gate trust boundary: options, verified facts and recommendation (2026-12-04)

> UPDATE 2026-12-04: the owner did NOT approve a second GitHub account, an organization transfer, a new subscription or new infrastructure. Recommendation C below is therefore superseded; the current analysis and proposal is `docs/GITHUB-IDENTITY-AND-CODEOWNERS-PROPOSAL-2026-12-04.md`. Sections 2 and 5 remain valid evidence; the conclusion of section 1 (token with admin, boundary only the proxy) is CORRECTED by the identity document: the App's Administration permission is read-only (owner-verified).

Context: independent review of PR 480 (H-1) showed that a `pull_request`-triggered gate is defined by the PR itself, so a PR that edits workflow files can fake every required check, and a retarget trick can reuse results. A real fix needs a verification identity that ordinary development PRs and the credentials used by Claude Code cannot control. Nothing below was changed, purchased, created or deployed.

## 1. Verified repository facts (read-only API calls, 2026-12-04)
- `salem2020s/hasm` is a PUBLIC repository owned by a USER account (not an organization), default branch `main`, auto-merge disabled.
- The session token has `permissions.admin: true` on the repository (ruleset read works; the session proxy blocks the `environments`, `actions/secrets` and `actions/permissions` paths and the `users/...` path; the auto-mode classifier blocked an attempted merge). So the boundary against admin changes today is the proxy and the classifier, not GitHub permissions.
- Ruleset `ProtectMain` (27403223) is active, no bypass actors, rules: `deletion`, `non_fast_forward`, `pull_request`, `required_status_checks`. No `workflows` rule is present.
- Not verified (not readable from here): the owner's GitHub plan, whether the Claude GitHub App token is a user-to-server token or an installation token, and its granted permission set.

## 2. Options
| Option | What it is | Cost / complexity | Independent of PRs? | Independent of Claude's credentials? |
|---|---|---|---|---|
| A. Dedicated GitHub App | App created by the owner in the browser (free); its private key held ONLY as a secret of a GitHub Environment restricted to the `main` branch; a `workflow_run`/`push` workflow on `main` (workflow_run always executes the default-branch definition) posts the required check as the App; the ruleset pins the check to the App's `integration_id` | Free for a public repo, but needs: App creation, key custody, Environment + branch policy, a new workflow to maintain, token minting code | YES for PR-supplied workflows (PR code cannot reach an environment secret limited to `main`) | NO while the Claude token is repo-admin: it could edit the ruleset/environment through GitHub itself (today only the proxy/classifier prevent it) |
| B. Organization "required workflows" ruleset rule | Org-level ruleset that forces a workflow from a protected repo to pass | Needs an ORGANIZATION (this repo is user-owned: would mean creating an org and transferring the repo, which you excluded) and the rule's plan availability is not confirmed for our plan | Yes | Only if the Claude token lacks org admin |
| C. Second account as the only code owner (GitHub-native) | A free second GitHub account (a human-controlled "machine/reviewer" account) invited as collaborator, set as the sole owner in `.github/CODEOWNERS` of the protected paths (`.github/`, `tools/verify/`, `tools/roadmap/`, `CLAUDE.md`, the reference doc, `scripts/session/`, `.claude/`); ruleset `pull_request` rule with `require_code_owner_review: true` | Free; no infrastructure; the owner approves only PRs that touch protected paths (rare) | YES: a PR that edits a workflow/tool necessarily touches a protected path, so it cannot merge without the second account's approval; the retarget trick also fails because the PR's diff against `main` contains the protected change | YES for approval: the agents push as the owner's account and cannot approve as the second account (GitHub also blocks self-approval). Residual: admin token could still edit the ruleset itself |

## 3. Recommendation
1. **Adopt C** (second-account code ownership of protected paths) as the independent trust boundary: no cost, no infrastructure, no new code, and it closes the exact bypasses of H-1 and F-6 (independent review and owner-only approval of protected changes).
2. Keep the PR-480 `merge-gate` as the completeness/accident guard it is (it stops premature and accidental merges; it is NOT a defence against a deliberate editor of workflows). Do not build A unless an automated attestation is wanted later; A adds machinery but, with an admin token on the agent side, no stronger independence than C.
3. Close the remaining admin-token gap by owner action when convenient: give the Claude GitHub integration a permission set WITHOUT repository Administration (so it cannot edit rulesets, environments or secrets). Until then the proxy and classifier are the barrier; state this as a residual risk.

## 4. Minimum owner actions for C (nothing is done yet)
1. Create (or designate) a second GitHub account and add it as a collaborator with Write access.
2. Authorize the CODEOWNERS change that names that account as owner of the protected paths (CODEOWNERS is a protected file: needs your explicit instruction; the PR is then reviewed and approved by the second account).
3. Authorize the ruleset change: `pull_request` rule with `require_code_owner_review: true` (and decide whether `required_approving_review_count` stays 0 so that ordinary PRs are unaffected; whether code-owner review is enforced when the count is 0 must be tested on a throwaway PR, it is UNVERIFIED here), plus the proposed required checks and `strict_required_status_checks_policy: true` already prepared in `.github/rulesets-proposed/` (PR 480).
4. Sequence: PR 480 (merged by the second account's approval, the first protected-file PR under the new regime) -> ruleset transition per `docs/CI-GATE-HARDENING.md` section 8 -> verification on a throwaway PR -> ordinary merges resume.

## 5. `concurrency: queue: max` versus per-run groups (main-branch CI)
Documented facts (GitHub changelog 2026-05-07 and the concurrency docs): `queue: max` lets a concurrency group hold up to 100 pending runs/jobs instead of one, requires `cancel-in-progress: false` or unset, processes them first-in-first-out per group (older Server docs disagree on ordering guarantees: re-check the current page before relying on order); the default keeps one running plus ONE pending, and a newer pending run cancels the older pending one (the cause of the cancelled `main` push runs).
| Criterion | Per-run group (`github.run_id`, current PR 480 fix) | `queue: max` on one group per workflow |
|---|---|---|
| Cancellation prevention | Complete: no run shares a group | Complete up to 100 queued; beyond 100 behaviour must be tested (risk of drop) |
| Throughput / latency | Merge commits verify in parallel; latency = one run (about 20 min Backend) | Serial: a burst of N merges makes the last wait about N x 20 min |
| Hosted runner use | Same total minutes, higher peak concurrency (bounded by the account's concurrent-job limit; excess is queued by GitHub) | Same total minutes, lowest peak |
| Reliability | Simple, no ordering assumptions, each run independent (our runs mutate nothing shared) | Depends on newer feature semantics and the 100 cap |
| PRs | Unchanged: per-ref group with cancel-in-progress for superseded heads | Unchanged |
Recommendation: keep per-run groups for push events (already implemented and guarded by `ci-guard`); revisit `queue: max` only if peak concurrent jobs hit the account limit. Verification of every merge commit does not need serialization.
