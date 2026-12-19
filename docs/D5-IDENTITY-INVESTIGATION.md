# D-5 identity investigation: can a GitHub App development identity plus the owner's personal account close V-10 and V-11?

Status: INVESTIGATION (2026-12-13). Read-only. No setting, ruleset, label, App or credential was changed. Nothing here is a decision. V-10 and V-11 stay mandatory commercial-release blockers (D-599). The owner's internal-development risk acceptance (OWNER-2026-12-04-IDENTITY-RISK) is unchanged and is not production acceptance.

Sources: `docs/VERIFICATION-BACKLOG.md` (V-10, V-11), `docs/CI-GATE-HARDENING.md` sections 7-9 (line 107: "the owner rejected a second account, an organization and new infrastructure"), `docs/GITHUB-IDENTITY-AND-CODEOWNERS-PROPOSAL-2026-12-04.md`, `docs/LOCAL-SDK-BROKER-PUSH-DESIGN.md`, `docs/INTEGRATION-STATUS.md` (OWNER-2026-12-04-IDENTITY-RISK, ODR-2026-12-13-D-5), `docs/DECISIONS.md` D-598 and D-599. GitHub documentation was read from the source of docs.github.com (repository `github/docs`, branch `main`, fetched 2026-12-13 from raw.githubusercontent.com because docs.github.com itself is not reachable from this session); quotations below are from those files.

## 1. Requirements being tested
- **V-10**: an INDEPENDENT approver identity for protected changes. Today agent PRs are authored as the owner, so GitHub cannot require an approval the author cannot give; the independent-review and owner-approval rules rest on process and on the agent-settable `ci-change-approved` label (F-6). Closure: a distinct author or approver identity, verified on a throwaway PR with code-owner enforcement tested.
- **V-11**: protection of `.github/workflows/**` and `tools/verify/**` against DELIBERATE modification by the development identity. Closure: a verified boundary (reduced permissions, or an identity the PR cannot control, or equivalent) plus the throwaway validations of `docs/CI-GATE-HARDENING.md` 12.4 (forged-check test, workflow-push rejection, `--main-push` after each merge) and re-verification of the ruleset (checks pinned to GitHub Actions, strict, no bypass actors).
- **D-599** preference: a distinct machine author AND an independent owner/approver identity, with server-enforced protected-workflow and verifier boundaries; a Local SDK App alone does not resolve Cloud identity risks.

## 2. Observed repository and identity state (live GET calls, 2026-12-13)
| Probe | Result |
|---|---|
| `repos/salem2020s/hasm` | public, owner type `User` (personal account, no organization), `allow_auto_merge: false` |
| `user` | login `salem2020s`, type `User`, `plan: null` (plan not readable with this token: plan tier NOT VERIFIED; all conclusions below hold for GitHub Free on a public repository) |
| Token headers | `X-Oauth-Client-Id: Iv23li...` (a GitHub App client id), `X-Oauth-Scopes` empty, `Github-Authentication-Token-Expiration` a few hours ahead: a short-lived GitHub App USER ACCESS token acting as `salem2020s` |
| Proxy policy | `user/installations` and `users/claude` refused: "sessions are bound to their configured repositories" (the Cloud proxy restricts paths on top of GitHub) |
| Ruleset 27403223 `ProtectMain` | active (the live ruleset also carries `require_extra_approval_for_unattributed_changes: true`), target `~DEFAULT_BRANCH`, `bypass_actors: []`, `current_user_can_bypass: never`; rules: deletion, non_fast_forward, pull_request (`required_approving_review_count: 0`, `require_code_owner_review: false`, `require_last_push_approval: false`, `dismiss_stale_reviews_on_push: false`), required_status_checks (six contexts pinned to `integration_id: 15368` GitHub Actions, strict) |
| Classic branch protection on `main` | none (404 "Branch not protected"); the ruleset is the only control |
| Last 40 closed PRs | ALL authored and merged by `salem2020s` (type User), including `codex/*` PRs 744, 751, 755 |
| Commits | Claude Cloud commits: git author `Claude <noreply@anthropic.com>`, which GitHub links to user `claude` (attribution only, not the pusher). Codex commits: author `<owner name>`, unsigned |
| Check runs on PR 769 head | only `github-actions` (app id 15368) |
| `.github/CODEOWNERS` | exists, owns `/.github/`, `/tools/verify/`, `/tools/roadmap/`, `/docs/SRS.md`, `/docs/DECISIONS.md`, `/CLAUDE.md` with `@salem2020s`; NOT enforced (ruleset has `require_code_owner_review: false`) |

### 2.1 Which identity each actor uses today
- **Claude Cloud**: pushes, opens PRs, applies labels and merges AS `salem2020s`, through a user access token of the Anthropic-managed Claude GitHub App. GitHub docs: "API requests made by an app on behalf of a user will be attributed to that user" and "The success of an API request with a user access token depends on the user's permissions as well as the app's permissions". Effective rights = owner role (admin) INTERSECTED with the App grants (owner-verified 2026-12-04: Administration read; Code, Pull requests, Issues, Actions, Checks, Workflows, Repository hooks write). The credential is held by the Anthropic proxy, not by the owner and not inside the sandbox; the owner cannot reduce the App's permissions (OWNER-2026-12-04-IDENTITY-RISK).
- **Codex**: PRs and merges also appear as `salem2020s`. The exact credential (ChatGPT/Codex GitHub connector user token or other) is NOT VERIFIED; the evidence that would verify it is the `performed_via_github_app` field or the audit log of a Codex push (audit log is owner-only).
- **Owner**: `salem2020s` on the web UI.
- Consequence: today there is ONE GitHub identity for author, approver, merger and label setter. That is the root of V-10.

## 3. Verified GitHub platform capabilities (docs, `github/docs@main`)
| Capability | Verified statement | Available here (public repo, personal account, Free)? |
|---|---|---|
| Rulesets | "Rulesets are available in public repositories with GitHub Free" | YES (already in use) |
| Push rulesets / "Restrict file paths" | "Push rulesets are available for the Team plan in internal and private repositories"; "block pushes to a private or internal repository" | NO: not on a public repo, not on a personal account |
| Required workflows ("Require workflows to pass") | configured "in your organization settings" | NO (organization feature) |
| CODEOWNERS + "Require review from code owners" | code owners available "in public repositories with GitHub Free"; "any pull request that modifies content with a code owner must be approved by that code owner"; code owners "must have write permissions" | YES |
| Who can satisfy required reviews | "approving reviews from people with write permissions ... or from a designated code owner" | YES; a PR author cannot approve their own PR (GitHub behaviour, recorded in the 2026-12-04 proposal; NOT re-tested here) |
| Approval from someone other than the last pusher | "require an approval from someone other than the last person to push to a branch" | YES |
| Dismiss stale approvals | approval "dismissed as stale" when the diff changes | YES |
| Required checks pinned to an App | "you can select an app as the expected source ... If the status is set by any other person or integration, merging won't be allowed" | YES (already pinned to 15368) |
| Bypass actors | roles, teams, GitHub Apps, Dependabot; "For pull requests only" option | YES; current list is empty |
| App installation identity | "If you want to attribute app activity to the app instead of to a user, you should authenticate as an app installation"; installation token rights "only depend on the app's permissions" | YES: an owner-created App on a personal account is free and appears as `<app>[bot]` |
| Workflow file edits | Apps need the "Workflows" repository permission "to access or edit Actions files in the `.github/workflows` directory" | YES: an App WITHOUT Workflows write cannot push workflow changes |
| Environments with required reviewers | "required reviewers, are only available for public repositories" on Free/Pro/Team | YES (public repo). Protects deployment jobs only, not merges |
| Separate merge permission | none; any identity with write that satisfies the rules can merge | Merge restriction = required reviews + required checks, not a permission |
| Does an App's (bot) approval count toward required reviews or code-owner review? | Docs say reviews come from people with write permission; bot reviewer behaviour is not stated in the files read | NOT VERIFIED (irrelevant if the approver is the owner; test on a throwaway ruleset) |
| Does `require_code_owner_review` apply when `required_approving_review_count: 0`? | not stated in the files read | NOT VERIFIED (throwaway ruleset on `refs/heads/ruleset-test/**`) |

## 4. The candidate design and its single decisive condition
Candidate: an owner-created GitHub App `hasm-dev` (Contents, Pull requests, Issues, Checks-read, Actions as needed; NO Workflows, NO Administration, NO bypass entry) is the ONLY development identity of every agent (Cloud, Local SDK, Codex). The owner's personal account `salem2020s` is the sole code owner and the only approver. Ruleset additions: `require_code_owner_review: true`, `require_last_push_approval: true`, `dismiss_stale_reviews_on_push: true`, CODEOWNERS covering `/.github/` (incl. CODEOWNERS), `/tools/verify/`, `/CLAUDE.md`, `/docs/CLAUDE-OPERATIONS-REFERENCE.md`, `/scripts/session/`, `/scripts/ops/`.

**Decisive condition: NO agent may hold any credential that acts as `salem2020s`.** If the Cloud (or Codex) still has the owner's user access token, it can approve a bot-authored PR AS the code owner, set labels, edit CODEOWNERS approvals, and push workflow files (the Anthropic App holds Workflows write). Then the "independent approver" is the agent itself and V-10/V-11 are NOT closed, whatever the dev App's permissions are.

**A separate Local SDK App (D-598) alone does not resolve the Cloud identity risk.** It moves only Local SDK pushes to a bot; Cloud and Codex keep acting as the owner with Workflows write.

### 4.1 The Cloud identity
- Credential: a short-lived user access token of the Anthropic-managed Claude GitHub App for `salem2020s`, injected by the Anthropic proxy (not visible in the sandbox, not controllable by the owner beyond authorizing or revoking the Claude App).
- Can it be replaced by an installation token of an owner App? NOT VERIFIED. Unknowns: (a) whether Claude Code on the web can operate on a repository without its own GitHub App user authorization (the proxy binds sessions to "configured repositories"); (b) whether the proxy lets a session push with a different credential; (c) whether Anthropic offers an installation-token (bot) mode for the Claude App. Evidence that would verify it: written Anthropic confirmation plus a throwaway test in which a Cloud session pushes a branch and opens a PR attributed to `hasm-dev[bot]` while the owner's Claude App authorization is revoked, and a probe that `GET /user` then fails or returns the bot.
- If an owner App key were placed in the Cloud environment, the agent could mint installation tokens of THAT App only (bounded by its permissions); that is acceptable for a development identity. The owner-identity token is the problem, not the App key.
- Who holds it today: Anthropic (proxy) on the owner's authorization. The owner can REVOKE it (GitHub Settings > Applications > Authorized GitHub Apps), which ends Cloud development until a replacement exists.

## 5. Requirement mapping
| # | Requirement | Under existing constraints (no second account, no org, no new plan, Cloud as today) | Status |
|---|---|---|---|
| R1 | Author identity distinct from approver (V-10) | Only if every agent uses a bot; Cloud cannot today (4.1) | SATISFIABLE ONLY WITH CHANGES (Cloud bot mode, Codex bot or fork) |
| R2 | Approver identity independent of every agent (V-10) | The owner account is independent ONLY if no agent holds an owner token; today Cloud and Codex do | NOT SATISFIABLE while Cloud/Codex act as `salem2020s`; SATISFIABLE with R1 changes plus revoking those authorizations |
| R3 | Server-enforced owner approval of protected paths (V-10) | CODEOWNERS + code-owner review on public Free: available | SATISFIABLE ONLY WITH CHANGES (ruleset edit by owner, protected CODEOWNERS PR, R1/R2); count-0 behaviour NOT VERIFIED |
| R4 | Approval cannot survive a later push | `require_last_push_approval` + dismiss stale: available | SATISFIABLE ONLY WITH CHANGES (ruleset edit) |
| R5 | Agent cannot set the approval signal (`ci-change-approved`, F-6) | Labels need only Issues/PR write; any dev identity can set them | NOT SATISFIABLE as a label; satisfiable by replacing the label with code-owner review (R3) |
| R6 | Dev identity cannot push `.github/workflows/**` (V-11) | dev App without Workflows: enforced by GitHub; Anthropic App keeps Workflows write | SATISFIABLE ONLY WITH CHANGES (R1/R2: Anthropic App no longer used for the repo) |
| R7 | Dev identity cannot change `tools/verify/**` unreviewed (V-11) | No push-path restriction on public repos; only code-owner review at merge time | SATISFIABLE ONLY WITH CHANGES via R3 (merge-time, not push-time); push-time blocking NOT SATISFIABLE on public/personal |
| R8 | Forged checks do not count | checks pinned to 15368, strict | SATISFIED (ruleset read 2026-12-13); forged-check throwaway test (12.4) still to run on the final configuration |
| R9 | No bypass actors; dev identity not in any bypass | `bypass_actors: []` | SATISFIED (read); must be re-read on the final configuration |
| R10 | PR-head workflow changes cannot produce green required checks for themselves (H-1) | With R6 the dev identity cannot author such a change; owner-authored workflow PRs stay owner-reviewed | SATISFIABLE ONLY WITH CHANGES (R6) |
| R11 | Agents cannot merge protected changes without owner approval | No merge permission exists; enforced by R3 + R4 | SATISFIABLE ONLY WITH CHANGES (R3, R4) |
| R12 | Actions write abuse (cancel/delete runs, logs) | Detection only (`verify-head --main-push`) | NOT SATISFIABLE as prevention unless the dev App omits Actions write; impact on agent CI operations NOT VERIFIED |
| R13 | Throwaway validations of `docs/CI-GATE-HARDENING.md` 12.4 on the final configuration | Lead can run them after the owner applies the configuration | PENDING (by definition after the changes) |

Conclusion: the candidate (owner App identity + owner personal account) IS technically sufficient on the current public repository and Free plan for V-10 and for V-11 at merge time, WITHOUT a second account, organization or paid plan, BUT ONLY IF no agent keeps a credential acting as the owner. That condition is NOT satisfiable today for Claude Cloud (credential is an Anthropic-held owner user token whose replacement is unverified) and NOT VERIFIED for Codex. Push-time path blocking (push rulesets) is unavailable on a public or personal repository; merge-time code-owner review is the available server control and is acceptable for V-11 only if the final validation shows no green path around it.

## 6. Owner decision package (one recommendation)
Constraint first: every option below keeps V-10 and V-11 as commercial-release blockers until the final throwaway validations pass. Internal development continues under the existing risk acceptance.

| Option | What changes | Cost | Security effect | Operational complexity |
|---|---|---|---|---|
| **A (recommended)**: owner App `hasm-dev` for ALL agents + owner account as sole approver, conditional on Cloud bot mode | Owner creates `hasm-dev` (no Workflows/Administration); Local SDK (D-598) and Codex use it; Anthropic confirms and the lead tests Cloud pushing as `hasm-dev[bot]`; owner then revokes the Claude App user authorization and the Codex owner connection; ruleset: code-owner review, last-push approval, dismiss stale; protected CODEOWNERS PR | No money; owner time ~1-2 h + Anthropic answer | Closes R1-R7, R10, R11 server-side; no second human account; R12 remains detection | Owner approves every protected-path PR (rare); bot key custody for Local SDK on the owner machine |
| B: second personal account `hasm-bot` (machine user) as author | Cloud cannot use it either (the Cloud credential is still the owner's), so B helps only Local SDK/Codex | Free (public repo) | Same Cloud gap as A; adds a PAT to manage | Violates the preferred constraint without closing the Cloud gap: NOT recommended |
| C: separate approver account (owner keeps a second personal login as approver, agents keep `salem2020s`) | CODEOWNERS = approver account; agents remain the author `salem2020s` | Free | Closes V-10 approval separation even with Cloud as today; V-11 workflow-push from the Anthropic App with Workflows write remains, but such PRs need the approver's code-owner review before merge | Violates the preferred constraint; owner manages two logins; agents still hold admin-role-bounded owner token (cannot change rulesets: Administration read) |
| D: organization (Free) + owner as org owner | Enables teams; push rulesets still need Team plan and private repo | Free / Team $4 per user/month (price NOT VERIFIED here) | Does not by itself fix the Cloud owner-token issue | High; violates constraint |
| E: external verifier service (required status from an owner-run App that checks an owner signature) | New infrastructure | Hosting + maintenance | Possible, but duplicates code-owner review | Violates constraint; not needed |

**Recommendation: Option A, with Option C as the fallback ONLY if Anthropic cannot provide a Cloud bot mode before release.** Concretely: (1) the lead asks Anthropic, once, whether Claude Code cloud sessions can authenticate to the repository as an owner-installed App installation (or the Claude App installation) instead of the owner's user token; (2) meanwhile the Local SDK App of D-598 is built as `hasm-dev` so that the same App can later serve Cloud and Codex; (3) if (1) is confirmed, apply A and run the 12.4 validations plus: bot-authored PR touching `tools/verify/` is NOT mergeable without the owner's code-owner approval; a later bot push dismisses it; a bot push to `.github/workflows/` is rejected; Cloud `GET /user` no longer returns `salem2020s`; (4) if (1) is refused, Option C is the minimal change that closes V-10, and V-11 then rests on code-owner review at merge time (R7), which must be verified the same way. Release acceptance stays blocked until (3) or (4) is verified.

## 7. NOT VERIFIED items and the evidence that would verify them
1. Cloud bot/installation-token mode: Anthropic statement + throwaway push/PR attributed to a bot with the owner authorization revoked.
2. Codex credential type: audit log or `performed_via_github_app` of a Codex push; Codex connector settings.
3. Code-owner review enforcement with `required_approving_review_count: 0`: throwaway ruleset on `refs/heads/ruleset-test/**`.
4. Whether a bot (App) approval counts toward required or code-owner reviews: same throwaway ruleset (only matters if an App were ever an approver; the recommendation does not rely on it).
5. Account plan tier (`plan` unreadable with the session token): owner reads GitHub Settings > Billing; conclusions above assume Free and hold for Pro.
6. Whether the dev App can omit Actions write without breaking agent CI operations (re-runs): throwaway test.
7. That the Cloud proxy holds no other GitHub credential (stated limitation of 2026-12-04, unchanged).

Follow-up (2026-12-13): documented-source investigation of Claude Cloud and Codex as App installation identities, proof plan and credential matrix: `docs/D5-WEBSETUP-INVESTIGATION.md`.
