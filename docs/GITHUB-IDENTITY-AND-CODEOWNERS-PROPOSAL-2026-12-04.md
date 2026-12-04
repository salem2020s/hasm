# Development identity, protected paths and bootstrap: analysis and proposal (owner decision 2026-12-04)

Owner constraints: no second personal account, no organization transfer, no new subscription, no new infrastructure; no credential is exposed, created, revoked or replaced without explicit approval; prefer separating owner privileges from development privileges; keep the personal account as the administrative and protected-code approval identity if Claude works through a genuinely separate development identity. This document changes nothing; all steps are PROPOSALS for the owner.

## 1. What was verified (read-only probes, 2026-12-04; secrets never printed)
| Fact | Evidence | Meaning |
|---|---|---|
| The session credential is a short-lived placeholder: `GH_TOKEN`/`GITHUB_TOKEN` are 14-character values starting `prox`; GitHub reports `Github-Authentication-Token-Expiration: 2026-12-04 15:16 UTC` | env length/prefix only; response header | The real GitHub credential never enters the sandbox: it is injected by the Claude Cloud proxy outside the session and is rotated about every 1-2 h. Nothing for an agent to leak or reuse later |
| `GET /user` returns the owner's login (`salem2020s`); `GET .../installation` fails (JWT required); response header `X-Oauth-Scopes` is empty | API responses | The credential acts AS THE OWNER (a GitHub App user-to-server style token). An installation token could not call `/user` |
| PRs are authored by `salem2020s` (type User); commits are authored by "Claude" | `pulls/480.user`, commit author | All agent PRs carry the owner's identity |
| Reported repository permission is `admin` | `repos/...permissions`, `collaborators/salem2020s/permission` | This is the owner's ROLE. For an App user-to-server token the effective permission is the INTERSECTION of the owner's role and the permissions granted to the App installation. The App's granted set is NOT readable from the session |
| Proxy policy: `hooks`, `keys`, `collaborators`, `invitations`, `environments`, `actions/secrets`, `actions/permissions` and `users/...` return 403 "not permitted through this proxy"; `rulesets` GET works | live probes | The session proxy denies admin-type read paths. Whether it also denies WRITES to `rulesets` was deliberately NOT tested (that would attempt an administrative change). The proxy and the auto-mode classifier are a policy layer, not a GitHub permission boundary |
| Ruleset `ProtectMain`: `pull_request` rule with `require_code_owner_review: false`, `required_approving_review_count: 0`, `dismiss_stale_reviews_on_push: false`, `require_last_push_approval: false`, `require_extra_approval_for_unattributed_changes: true` | `rulesets/27403223` | No review is currently required; stale approvals are not dismissed |

## 2. Consequences
1. **Self-approval is impossible.** GitHub does not let a pull request author approve their own PR. Because every agent PR is authored by `salem2020s`, a code-owner rule naming `salem2020s` would make every protected-path PR unmergeable (or force an administrative bypass). The owner's personal account CANNOT serve as the approver of agent-authored PRs unless the PRs are authored by a different principal.
2. **The permission boundary that can exist today is the App installation's permission set**, enforced by GitHub for the user-to-server token (not by the proxy): the effective permission is the owner's role AND the App's grants. If the Claude App installation has no `Administration`, no `Environments`, no `Secrets` and no `Workflows` permission, then GitHub itself refuses ruleset/branch-protection/settings changes and refuses any push that creates or modifies `.github/workflows/**`. That is a real, free, owner-controlled separation of development privileges from owner privileges without a new identity.
3. **A distinct bot AUTHOR identity** (PRs authored by an App bot rather than by the owner) would be required for owner approval to be meaningful. Whether Claude Code Cloud can be configured to use the App's installation token (author `claude[bot]`) for pushes and PRs is NOT documented in the sources found (user-filed issue reports describe App/OAuth installation states but not authorship); it must be asked of Anthropic/checked in the Claude Code settings. Fine-grained personal tokens do not help: they are still the owner's identity.

## 3. Proposal A: reduce the development identity's privileges (no new identity, no new cost)
Owner actions, in the GitHub web UI (nothing is done by agents):
1. Open `https://github.com/settings/installations` (or the organization/application page for the Claude GitHub App), open **Configure** for `salem2020s/hasm` and copy the list under **Permissions**. Report it (read-only step 0).
2. Required for development: Contents (read and write), Pull requests (read and write), Issues (read and write; labels and comments), Metadata (read), Actions (read), Checks/Commit statuses (read). Everything else should be absent, in particular: **Administration, Environments, Secrets, Workflows, Repository security, Webhooks, Pages**.
3. Removing **Workflows** means agents can no longer push changes to `.github/workflows/**` (GitHub rejects them). The CI-gate PR 480 already contains its workflow edits; later workflow changes then need the owner to push them or to re-grant the permission temporarily. This is the hard boundary for the most security-critical file class.
4. Validation (safe, no administrative change): after the owner changes the permissions, ask the lead to (a) push a throwaway branch `perm-test/<date>` that touches a harmless line under `.github/workflows/` and confirm GitHub rejects the push (expected message mentions workflow scope/permission), (b) confirm a normal push and PR still work, then delete the throwaway branch. Do NOT test ruleset or settings writes.
Residual risk: paths other than workflows (`tools/verify/**`, `CLAUDE.md`, `.github/CODEOWNERS`, `.claude/**`, `scripts/session/**`) have no path-based App permission. They stay protected by the `ci-guard` label gate, the independent-review rule and discipline (finding F-6 of the CI-gate audit) until an author/approver separation exists.

## 4. Proposal B: CODEOWNERS (prepared; enable ONLY with a separate author identity)
Proposed `.github/CODEOWNERS` (protected file: needs the owner's explicit instruction to change; owner = the existing personal account):
```
# Security-sensitive paths: owner approval (effective only when PR author != owner, see docs/GITHUB-IDENTITY-AND-CODEOWNERS-PROPOSAL-2026-12-04.md)
/.github/                              @salem2020s
/.github/CODEOWNERS                    @salem2020s
/tools/verify/                         @salem2020s
/tools/roadmap/                        @salem2020s
/scripts/session/                      @salem2020s
/scripts/ops/                          @salem2020s
/.claude/                              @salem2020s
/CLAUDE.md                             @salem2020s
/docs/CLAUDE-OPERATIONS-REFERENCE.md   @salem2020s
/docs/SRS.md                           @salem2020s
/docs/DECISIONS.md                     @salem2020s
/docs/review-records/TEMPLATE.md       @salem2020s
```
(`.github/rulesets-proposed/**` is covered by `/.github/`.) Ruleset settings to pair with it: `require_code_owner_review: true`; `dismiss_stale_reviews_on_push: true` and `require_last_push_approval: true` so an approval cannot survive a later push; `required_approving_review_count` stays 0 so ordinary PRs need no approval. Whether GitHub enforces the code-owner requirement when the required count is 0 is UNVERIFIED; GitHub documents that it applies only to PRs modifying owned files, so ordinary PRs should be unaffected. Note `docs/DECISIONS.md` is edited by almost every PR: owning it would put an approval on every PR; the audit finds it is CODEOWNER-listed today only because of the ruleset not enforcing review. Recommendation: do NOT own `DECISIONS.md` unless the owner wants to review every PR.
Safe validation BEFORE touching `main` (owner, web UI): create a second ruleset `CodeOwnerTest` targeting branches `refs/heads/ruleset-test/**` only, with the proposed rules; open two throwaway PRs into a `ruleset-test/base` branch (one touching an owned path, one not); observe that the first is blocked pending code-owner review and the second is mergeable with count 0; delete the ruleset and branches. This changes nothing on `main`.
Enabling it on `main` before a separate author identity exists would block every protected-path PR (the owner cannot approve own-authored PRs), which is also a safe-fail but stops all CI/tool maintenance.

## 5. Proposal C: minimum safe bootstrap sequence (for the owner's approval; merges stay frozen until step 6)
1. Finish the independent review of PR 480 and the two documentation PRs (in progress).
2. Owner step 0 above: report the Claude App permission list (read-only).
3. Owner merges PR 480 (it modifies protected files: owner's explicit instruction, `ci-change-approved` label applied by the owner after reading the review record). Reason for doing this BEFORE removing the Workflows permission: the PR carries workflow edits.
4. Owner applies `.github/rulesets-proposed/protect-main.json` (required checks pinned to the Actions app, strict up-to-date) via the web UI or API; the rollback file `protect-main.rollback-2026-12-04.json` stays available.
5. Owner reduces the App permissions (Proposal A); validation procedure A.4.
6. Verification on a throwaway PR (checks appear, merge-gate required, a deliberately red check blocks); then ordinary merges resume under the new protection, using `verify-head.js --main-push` after each merge.
7. Later, if a distinct bot author identity becomes available (question for Anthropic: can Cloud push/open PRs as an App installation instead of as the user?), enable Proposal B.

## 6. What must NOT be claimed
Protection against DELIBERATE bypass by anyone able to change workflow definitions in a PR is not complete until the permission boundary of step 5 is verified, and protection of non-workflow protected paths needs an author/approver separation that does not exist yet. The `merge-gate` guards accidents and ordinary feature PRs only.
