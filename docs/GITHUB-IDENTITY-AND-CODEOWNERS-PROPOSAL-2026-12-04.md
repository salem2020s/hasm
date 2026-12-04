# Development identity, permission boundary and protected paths: analysis and proposal (owner decision and owner-verified permissions, 2026-12-04)

Owner constraints: no second personal account, no organization, no new subscription, no new infrastructure; no change to authentication, App permissions, credentials or rulesets by agents. This document changes nothing; every step is a PROPOSAL for the owner. It SUPERSEDES the earlier version of this file, which wrongly assumed the agent identity had repository administration (it does not, see section 1).

## 1. Owner-verified permissions of the installed Claude GitHub App (owner, 2026-12-04)
Read-only: Dependabot alerts, **Administration**, Commit statuses, Merge queues, Metadata. Read and write: Actions, Checks, Code, Discussions, Issues, Pull requests, Repository creation, Repository hooks, **Workflows**. Not listed: Secrets, Environments. Repository access: selected repository `salem2020s/hasm` only.
What GitHub therefore enforces for a token issued to this App (effective permission = the owner's role INTERSECTED with the App's grants): the agent identity CANNOT change rulesets, branch protection, collaborators, deploy keys or other repository settings (Administration is read-only), cannot read or write secrets or environments, and cannot post commit statuses. The earlier `permissions.admin: true` in the API output is the owner's ROLE, not the token's effective permission.

## 2. Evidence about the session's credential (read-only probes; no secret printed)
| Probe | Result | Reading |
|---|---|---|
| `GH_TOKEN` / `GITHUB_TOKEN` | 14 characters, prefix `prox` (placeholder); `gh auth status` rejects it locally | The real credential never enters the sandbox: the Cloud proxy injects it outside the session |
| Response headers | `Github-Authentication-Token-Expiration: 2026-12-04 15:16:37 UTC`, empty `X-Oauth-Scopes` | Short-lived token (hours), not a classic personal access token |
| `GET /user` works and returns the owner's login; PRs are authored by `salem2020s` | | A user-to-server style token of the App: actions are attributed to the owner |
| `~/.config/gh`, `~/.git-credentials`, `~/.netrc`: absent; `~/.ssh` empty; no `ghp_`/`github_pat_`/`ghs_`/`ghu_` values in the environment | | No alternative GitHub credential is stored in the sandbox |
| Other credential-like environment names: `CLOUDSDK_AUTH_ACCESS_TOKEN`, `AWS_*`, `CLAUDE_SESSION_INGRESS_TOKEN_FILE` | | Non-GitHub (cloud tooling and the Claude session channel); not GitHub administration credentials |
| Proxy policy: `hooks`, `keys`, `collaborators`, `invitations`, `environments`, `actions/secrets`, `actions/permissions`, `users/...` return 403 from the proxy; ruleset read works | | A second, policy-level layer on top of the App's grants |
Conclusion (VERIFIED as far as the session can see): the session uses the App's permission boundary and holds no other GitHub credential. NOT verifiable from inside the session: that the proxy holds no other credential, and whether a ruleset WRITE would be refused by GitHub or by the proxy (not attempted). GitHub's own enforcement of Administration=read-only is documented behaviour, not tested here.

## 3. Remaining risk surface of the GRANTED write permissions
| Permission | What the agent identity can do | Mitigation / residual |
|---|---|---|
| Workflows (write) | Create and edit `.github/workflows/**`, including in a PR | A PR can weaken or replace the jobs that produce the required checks (finding H-1 of the CI-gate review). Mitigation: remove this permission (section 5), or accept as process risk |
| Checks (write) | Post check runs as the Claude App, with any name | A forged check named like a required check must NOT count: every required check must be pinned to the trusted integration (GitHub Actions, `integration_id` 15368). At the time of writing the live ruleset had `integration_id: null` on all five required checks (the forgeable state); the owner then applied the PR-480 ruleset and the API now shows all six contexts pinned to integration 15368 (verified 2026-12-04, `docs/CI-GATE-VALIDATION-2026-12-04.md`) |
| Actions (write) | Re-run, cancel, dispatch workflow runs; delete runs and logs | Cancelling `main` push runs is detected by `verify-head --main-push` (PR 480); deleting runs/logs is evidence tampering with no technical prevention: process risk |
| Repository hooks (write) | Create webhooks | Possible event exfiltration/triggering on a public repository (low data sensitivity): owner may remove this permission if unused |
| Code, Pull requests, Issues (write) | Push branches, open/merge PRs (the ruleset requires a PR, not an approval), labels | Ordinary development; the `ci-change-approved` label is settable by the agent identity (finding F-6) |
| Repository creation (write) | Create repositories | Out of scope of this repo; note only |
| Administration (read) | Read settings | No change possible |
Bypass actors: live ruleset 27403223 has `bypass_actors: []` and enforcement `active`, target `~DEFAULT_BRANCH`; the PR-480 proposed ruleset also has `bypass_actors: []`. Verified by reading both. Nothing exempts the development identity from the ruleset.

## 4. Self-approval and CODEOWNERS
GitHub does not allow a PR author to approve their own PR. All agent PRs are authored by `salem2020s`, so code-owner approval by the owner's account is impossible on agent PRs; a `require_code_owner_review` rule would block every protected-path PR (unless an administrative bypass is used, which the owner decided against). A CODEOWNERS file therefore gives NO independent control while the agent authors PRs as the owner. Proposed `.github/CODEOWNERS` (protected file; needs the owner's explicit instruction; prepared for the day PRs are authored by a distinct bot identity, e.g. if Cloud can push as the App's installation token):
```
/.github/ @salem2020s
/.github/CODEOWNERS @salem2020s
/tools/verify/ @salem2020s
/tools/roadmap/ @salem2020s
/scripts/session/ @salem2020s
/scripts/ops/ @salem2020s
/.claude/ @salem2020s
/CLAUDE.md @salem2020s
/docs/CLAUDE-OPERATIONS-REFERENCE.md @salem2020s
/docs/SRS.md @salem2020s
```
(Do not own `docs/DECISIONS.md`: almost every PR edits it.) Settings to pair with it then: `require_code_owner_review: true`, `dismiss_stale_reviews_on_push: true`, `require_last_push_approval: true` (an approval cannot survive a later push), `required_approving_review_count: 0` so ordinary PRs need no approval; whether GitHub enforces the code-owner rule at count 0 is UNVERIFIED and must be tested first on a throwaway ruleset targeting `refs/heads/ruleset-test/**`.

## 5. Simplest practical protection of sensitive workflow changes (recommendation)
1. **Pin the required checks to GitHub Actions (integration 15368)** and add the always-on `merge-gate` (PR 480): forged checks by the Claude App then do not count. Cost: none.
2. **SUPERSEDED 2026-12-04 (OWNER-2026-12-04-IDENTITY-RISK): the installed Claude GitHub App is managed by Anthropic and its permissions cannot normally be reduced by the owner, so removing Workflows or Checks write access is NOT an actionable owner step; the residual risk is accepted by the owner for internal development only and recorded as HASM 1.0 release acceptance blockers V-10 and V-11.** (Original proposal, kept for the record:) **Owner removes the App's Workflows permission** (GitHub UI: the App's installation settings, Permissions, Repository permissions, Workflows: No access). GitHub then refuses any push that creates or changes `.github/workflows/**` from the agent identity: workflow changes become rare owner-pushed changes, ordinary product PRs need no owner approval at all. This is the only GitHub-enforced path protection available without a second identity.
3. **Make the gate jobs run the BASE branch's copy of `tools/verify/**`** where feasible (PR 480 does this for `merge-gate`; extending to the `ci-guard` and `guard-selftest` jobs would need workflow edits, which the owner would push once, before step 2). Without it, a PR can edit `tools/verify/**` and weaken the jobs that run its own copy.
4. **Residual (state plainly):** `tools/verify/**`, `CLAUDE.md`, `CODEOWNERS`, `.claude/**` have no GitHub path protection against an agent acting as the owner; they rest on the `ci-guard` label (agent-settable), the independent-review rule and discipline. A same-head variant (a second PR for the same head into an attacker-controlled base branch) is only closed if the required workflows run for PRs into `main` only (`pull_request: branches: [main]`), which PR 480 is asked to do and to document as verified or unverified. Deliberate-bypass protection is NOT claimed complete until these are verified on a throwaway PR after the ruleset is applied.

## 6. Minimal safe owner bootstrap (merges stay frozen until step 7)
1. (Done by the owner already) Permission list read; no change needed for Administration.
2. Independent review of PR 480 is complete and CI is green on its exact final head (lead verifies).
3. Owner merges PR 480 (protected files; the `ci-change-approved` label is applied by the owner after reading `docs/review-records/PR-480-review.md`). Reason for merging before removing Workflows: the PR carries workflow edits.
4. Owner applies the ruleset: GitHub, `Settings` > `Rules` > `Rulesets` > `ProtectMain` > Edit: required status checks `merge-gate`, `ci-guard`, `secret-scan`, `dependency-scan`, `docs-traceability`, `guard-selftest`, each with source "GitHub Actions"; "Require branches to be up to date before merging" on; bypass list EMPTY; enforcement Active. (Exact JSON: `.github/rulesets-proposed/protect-main.json`; rollback: `protect-main.rollback-2026-12-04.json`.) The new required check `merge-gate` will report for PRs only after PR 480 is merged; applying the ruleset first would block everything.
5. **SUPERSEDED 2026-12-04 (OWNER-2026-12-04-IDENTITY-RISK): the installed Claude GitHub App is managed by Anthropic and its permissions cannot normally be reduced by the owner, so removing Workflows or Checks write access is NOT an actionable owner step; the residual risk is accepted by the owner for internal development only and recorded as HASM 1.0 release acceptance blockers V-10 and V-11.** (Original step, kept for the record:) Owner removes the App's Workflows write permission (and optionally Repository hooks): `Settings` > `Applications` > installed GitHub Apps > Claude > Configure > repository permissions. Validation (lead, no admin change): push a throwaway branch `perm-test/<date>` touching a harmless line under `.github/workflows/`, expect GitHub to reject it; confirm an ordinary push and PR still work; check whether merging `main` into a feature branch that carries workflow changes is rejected (UNVERIFIED operational impact); delete the branch.
6. Throwaway validation of the ruleset (lead, after the owner approves the test): a deliberately failing check on a throwaway PR blocks merging; a check run named like a required check posted by the Claude App does NOT satisfy the pinned required check.
7. Ordinary merges resume; after every merge run `verify-head.js --main-push <merge-commit>`.
Rollback at any step: re-apply the rollback ruleset JSON (owner); re-grant the App permission (owner).

## 7. What must NOT be claimed
Protection against DELIBERATE bypass is not complete and must not be claimed until step 6 is verified; protection of non-workflow protected paths needs an author/approver separation that does not exist (Cloud pushing as an App installation token would provide one: a question for Anthropic).
