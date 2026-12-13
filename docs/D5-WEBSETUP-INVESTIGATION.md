# D-5 follow-up: can Claude Cloud / Codex run as a restricted GitHub App INSTALLATION identity?

Status: INVESTIGATION (2026-12-13). Read-only (documentation fetches and GET only; no GitHub change, no token printed). Extends `docs/D5-IDENTITY-INVESTIGATION.md`. Owner direction recorded in the lead conversation on 2026-12-13 (not yet in the owner-decision register; to be entered at the next register update): Option A (distinct least-privilege App development identity + owner personal account as independent approver) is approved in principle as TARGET architecture; nothing here changes V-10/V-11 status (still commercial-release blockers, D-599) or the internal risk acceptance.

Sources (documented only): code.claude.com/docs/en/{claude-code-on-the-web, web-quickstart, web-scheduled-tasks (routines), cloud-environments, self-hosted-environments, self-hosted-environments-deploy (first 100k of 140k chars read)}; github/docs@main via raw.githubusercontent.com; a web search for Codex (community/third-party pages only, NOT official: developers.openai.com is not reachable from this session, it must be added to the network allow-list to read Codex docs). Anything not in those is NOT VERIFIED.

## 1. Verified: Claude Cloud GitHub authentication
| Fact (quoted or closely paraphrased) | Source |
|---|---|
| Two ways to grant access: the Claude GitHub App (browser onboarding) or `/web-setup` | claude-code-on-the-web, "GitHub authentication options" |
| `/web-setup`: Claude Code "reads the token that `gh auth token` prints, asks you to confirm, and sends the token to Anthropic. Anthropic stores it encrypted with your claude.ai account, and your cloud sessions use it ... until you remove it." Sessions can access "any repository that token can access, with no Claude GitHub App installation." | web-quickstart |
| `/web-setup` replaces a browser-App connection for cloud sessions | web-quickstart |
| In Anthropic-hosted environments "your GitHub credentials stay encrypted on Anthropic's servers and never enter a session's VM"; a GitHub proxy attaches them; `GH_TOKEN`/`GITHUB_TOKEN` read as the placeholder `proxy-injected` | claude-code-on-the-web; cloud-environments |
| A token you set yourself as an environment variable is "an ordinary environment variable", readable by anyone using the environment (the proxy path is preferred) | cloud-environments |
| Proxy: rejects branch deletion and non-branch pushes (tags); "does not limit which branches a push can update": use branch protection/rulesets; GitHub applies rules to "the GitHub access you connected, so a rule that access can bypass doesn't block" a push | cloud-environments; web-scheduled-tasks |
| GitHub GraphQL is blocked through the proxy (403), so `gh pr`/`gh issue` fail; REST `gh api` works | cloud-environments |
| `/web-setup` warns if the `gh` token lacks the `workflow` scope; without it "GitHub can reject ... pushes that change GitHub Actions workflow files" | web-quickstart |
| Scheduled tasks (routines): belong to the individual claude.ai account; "Anything a scheduled task does through your connected GitHub identity ... appears as you. Commits and pull requests carry your GitHub user" | web-scheduled-tasks |
| Routines push to `claude/*` branches unless the prompt says otherwise | web-scheduled-tasks |
| Missing or expired GitHub connection: scheduled runs are skipped for up to 72 h, then the task turns off | web-scheduled-tasks |
| Auto-fix and GitHub-event triggers need the Claude GitHub App installed; `/web-setup` does NOT install it or enable webhooks | claude-code-on-the-web; web-scheduled-tasks |
| Self-hosted environments (runners on own infrastructure): Team/Enterprise only, public beta; git credentials are supplied by the deployment: per-session minted short-lived token via wrapper script, or image-level deploy key/credential helper; "Anthropic git proxy" for github.com uses the user's stored OAuth token for user sessions and "your organization's GitHub App installation token" for bot/agent sessions | self-hosted-environments(-deploy) |

### 1.1 Answers
1. **What /web-setup does**: uploads the owner's local `gh` token (whatever `gh auth token` prints: OAuth token, classic PAT or, if gh accepts it, a fine-grained PAT) to Anthropic, which stores it encrypted and attaches it server-side. Holder: Anthropic; owner can delete it (disconnect at claude.ai/customize/connectors) and revoke it on GitHub. It is a USER credential: the effective actor is the token's user. Supplying an own GitHub App is NOT offered in the documented flow; a PAT of a DIFFERENT (machine) user is technically possible by running `gh auth login` as that user (NOT VERIFIED; second account rejected by the owner, CI-GATE-HARDENING 107). Installation tokens (`ghs_...`) via `GH_TOKEN` + `gh auth token` or `/web-setup`: NOT VERIFIED and undocumented; GitHub installation tokens expire after about one hour (GitHub documented behaviour, not re-fetched here), and `/web-setup` is a one-shot upload with no refresh, so it cannot work for unattended or multi-hour use even if accepted.
2. **Expiry/renewal and scheduled sessions**: the session credential is held and refreshed by Anthropic when it is the Claude App user token (observed 2026-12-13: short-lived App user access token); a stored `gh` OAuth/PAT token lives until revoked or expired and is not renewed by Anthropic (renewal of expiring fine-grained PATs NOT VERIFIED). Unattended routines use the same stored connection, so any replacement must not expire sooner than the routine cadence; the 72 h skip/turn-off rule applies when it lapses.
3. **Documented path to an installation identity**: only (a) Anthropic's own bot/agent sessions via git proxy (organisation GitHub App installation; applies to Claude Tag/agent sessions, not documented for routines or personal sessions), and (b) a self-hosted environment (Team/Enterprise) where a wrapper script mints a per-session installation token of an OWNER-created App. Neither is available on the owner's current plan as far as known (plan tier NOT VERIFIED; Team plan, price and eligibility NOT VERIFIED here).
4. **Conclusion for Claude Cloud**: not supported as documented on an individual (Pro/Max) account. Self-hosted runner + own App minting is the only documented route to a bot identity, with real cost (runner host, Team/Enterprise plan, ops).

## 2. Codex (OpenAI)
Official OpenAI docs were unreachable. Third-party/community evidence only (NOT official): Codex cloud uses the "ChatGPT Codex Connector" GitHub App installed per repository owner and acts through the connecting user's authorization; users report the app holding contents/PR/workflows write; the local `gh` session is not used by Codex cloud. Fine-grained PAT or own-App support: no evidence found; NOT VERIFIED. Verification: read developers.openai.com/codex (allow the host), then a throwaway repo test where Codex opens a PR and the PR/audit-log actor is inspected (`performed_via_github_app`). Codex CLI run locally can use any `gh`/git credential (own bot App token, PAT) because the executor is the owner's machine; that is the likely route to a separate Codex credential. Codex has no merge authority by policy (D-461) and its PR author today is `salem2020s`.

## 3. Protected-path enforcement on GitHub Free, public repository (docs, github/docs@main)
- Available: rulesets; CODEOWNERS with required code-owner review; last-push approval; dismiss stale approvals; required checks pinned to an App id (15368 = GitHub Actions); empty bypass list; an App without the Workflows permission cannot push `.github/workflows/**`; an App without Administration cannot edit rulesets.
- NOT available: push rulesets (restrict file paths): Team plan + private/internal; required workflows (organisation); no separate merge permission.
- The design works ONLY if no agent holds a credential acting as the owner (code owner). With `/web-setup`-style or Claude-App user tokens, Cloud acts as the owner (admin role intersected with the App grants) and can approve its own PR as code owner. A fine-grained PAT of the owner is also an owner identity. Hence the identity of the Cloud credential is the decisive point, not the ruleset.
- A PR author cannot approve their own PR; the owner as sole approver is independent only if the author is a different principal (bot App or machine user).
- Interaction detail worth testing: `require_code_owner_review` with `required_approving_review_count: 0` (NOT VERIFIED), bot approvals (irrelevant if the owner approves).

## 4. Future PRIVATE repository
- Push rulesets (path restriction at push time, so a bot push touching `.github/workflows/**`, `tools/verify/**`, CODEOWNERS is rejected before any PR) require the Team plan (docs: "available for the Team plan in internal and private repositories"). Price per user per month NOT VERIFIED here (previously noted as about $4, unverified).
- On a private repo, Claude cloud sessions require the Claude GitHub App installed on it (browser path) while `/web-setup` reaches any repo the `gh` token can access (web-quickstart). Environments' required reviewers and further features: plan-dependent (NOT VERIFIED beyond the docs read in D5-IDENTITY-INVESTIGATION).
- GitHub Apps: free to create on a personal account, installable on private repos; fine-grained PATs for outside collaborators have limits (github/docs: "do not support every feature").
- Moving to an organisation (Team) also enables teams as code owners and org-level rulesets, at cost; owner has rejected an org so far.

## 5. Proof plan (throwaway repo; later; owner approves any production migration afterwards)
Do NOT: revoke any integration, change repo visibility, edit production rulesets, switch the production credential, or touch `salem2020s/hasm`. Use a new public throwaway repo `salem2020s/hasm-d5-proof` with a copy of the ruleset (code-owner review, last-push approval, dismiss stale, checks pinned to 15368, no bypass) and a CODEOWNERS covering `/.github/` and `/tools/verify/`.
| Step | Owner action | Expected observation | Pass criterion |
|---|---|---|---|
| P1 | Create App `hasm-dev-proof` (Contents/Pull requests/Issues write, Checks read; NO Workflows, NO Administration), install on the throwaway repo only | App bot actor appears | `GET /app/installations` shows only that repo |
| P2 | Mint an installation token locally; push a branch and open a PR via REST | PR author `hasm-dev-proof[bot]`, not `salem2020s` | PR `user.type == Bot` |
| P3 | Same bot pushes a file under `.github/workflows/` | push rejected (missing workflows permission) | rejection message; no ref update |
| P4 | Bot PR edits `tools/verify/x` and CODEOWNERS | merge blocked until owner approves | `mergeable_state` blocked; owner approval unblocks; later bot push dismisses the approval |
| P5 | Bot tries to approve its own PR and to set labels | self-approval impossible; label settable (as expected) | confirms labels are not a control |
| P6 | Forged check (status via a different App/token) | not accepted for the pinned context | merge blocked |
| P7 | Count-0 test: `required_approving_review_count: 0` + code-owner review | records whether code-owner review still blocks | outcome recorded |
| P8 | Claude Cloud: with the Claude App authorization UNTOUCHED, run a throwaway-repo `/web-setup` test only with a DISPOSABLE `gh` identity: (a) fine-grained PAT of a disposable machine user, (b) `GH_TOKEN` = installation token | records whether Cloud accepts (a)/(b), actor shown on push, behaviour after 1 h | (b) expected to fail or expire; document it |
| P9 | Routine on the throwaway repo, hourly for 3 h with the credential of P8 | detects expiry/renewal and the 72 h rule | run continues or skips as documented |
| P10 | Codex cloud on the throwaway repo (after reading official docs) | PR actor and permissions seen | actor and credential type recorded |
Pass for adopting Option A: P2-P6 pass AND at least one agent path (Cloud or CLI) demonstrably runs as the bot with no owner-identity credential left in that executor.

## 6. Per-executor least-privilege credential matrix (target)
| Executor | Credential (target) | Minimum permissions | Must NOT have |
|---|---|---|---|
| Claude Cloud | bot installation identity if achievable (self-hosted minted token, or Anthropic bot sessions); today: Claude App user token as `salem2020s` (accepted risk) | Contents write, Pull requests write, Issues write, Checks read, Metadata read; branch prefix `claude/*` | Workflows, Administration, owner user token, merge bypass |
| Codex | Codex CLI with its own bot App token (separate App `hasm-codex`), or cloud connector as today (accepted risk) | Contents, Pull requests write on `codex/*` | Workflows, Administration, owner identity |
| Local SDK pusher | its own App `hasm-local` (D-598), key custody on the owner machine, push only `local/*` | Contents write, Pull requests write | Workflows, Administration, other branches |
| Owner approver | `salem2020s` with 2FA, web UI only, never on a machine an agent can read | Admin (needed for rulesets), sole code owner | agents holding any token of this account |
| CI | GitHub Actions `GITHUB_TOKEN`, per-job least privilege; checks pinned to app id 15368 | `contents: read` default | write to protected paths |
One App per executor keeps credentials separable and individually revocable; permissions of an App can be reduced by its owner (the Anthropic Claude App cannot be reduced by the owner).

## 7. Minimum viable alternatives if Cloud cannot be a bot
| Alt | Change | Cost | Security effect | Complexity |
|---|---|---|---|---|
| M1 Option C: second personal login as approver and CODEOWNER | Agents keep `salem2020s` as author | free | closes the approver-separation part of V-10; V-11 only at merge time; the owner account is still agent-held | low (two logins) |
| M2 Self-hosted environment with minted installation tokens | Cloud sessions run on an owner runner, wrapper mints App tokens | Team/Enterprise plan + runner host | achieves bot identity for Cloud, no owner token | high |
| M3 Cloud for Claude through a bot-only machine user PAT via `/web-setup` | disposable second account as author | free | rejected by owner earlier; PAT expiry management | medium |
| M4 Keep status quo (accepted internal risk) and enforce V-10/V-11 only at release by private repo + Team + push rulesets + owner approval | none now | Team plan at release | full server-side path blocking after release | low until release |
Recommendation: keep Option A as target; build `hasm-local`/`hasm-codex` Apps now (no dependency on Anthropic); run proof steps P1-P7 on a throwaway repo; for Cloud adopt M4 until Anthropic confirms a documented installation-identity route (ask once), with M1 as the fallback if an earlier closure is wanted.

## 8. NOT VERIFIED and the test that verifies it
Installation-token acceptance and expiry via `/web-setup` (P8); fine-grained PAT acceptance and renewal (P8/P9); Anthropic bot-session availability for routines on a personal plan (ask Anthropic, P8); Codex credential type and own-App support (official docs, P10); count-0 code-owner behaviour (P7); owner plan tier (Settings > Billing); Team price.
