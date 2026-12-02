# Independent review record

* **Pull request:** #370 (Visual QA infrastructure, `feature/visual-qa-infra`), which stacks #367 (policy docs, AGENTS.md section, branding test, `claude/quirky-thompson-ft4dp5`). The review covers both PRs: the full diff of #370 against `origin/main` contains every file of #367, and those files are byte-identical to #367's head (`git diff origin/claude/quirky-thompson-ft4dp5 origin/feature/visual-qa-infra` on the 7 stacked files is empty).
* **Head SHA reviewed (full 40 characters):** #370 `c972dcf6c99647bd5615568a5f08c452405a0fe5`; #367 `9c11806687f9e90b5d2f08905c170c62892565c5`; base `origin/main` `2ea3e0d5c039606a1aafd75436bbed16c64bbda3`.
* **Reviewer context:** a separate agent (Claude Code subagent, model family Claude Opus), started by the lead with a fresh context. It is not the author's context and it only read and ran the code (scratch worktree, no push, no merge). Prompt summary: "Independent adversarial review of PR 370 (stacks 367), full diff against origin/main, read-only. Check: (1) governance: audit-only rules do not conflict with CLAUDE.md or weaken a gate, the documented-vs-enforced distinction is honest, Codex only and no Gemini config, no protected file touched, no secrets, qa-artifacts git-ignored, no baseline approved, no merge or write authority beyond audit/* docs PRs, session lock untouched; (2) run the infrastructure for real from the documented commands: manifest SHA and dirty flag, determinism, mock extensions additive with no business rules, existing e2e unchanged, typecheck/build/tests; (3) look at 10 or more PNGs in both locales and both viewports, judge whether the captures are representative, check the author's defects and list new ones; (4) glossary: every term sourced, nothing invented, open terms really open, branding rules sound, tests not vacuous (mutate them); (5) FINDING-FORMAT completeness. Classify Critical/High/Medium/Low and write the record per TEMPLATE.md."
* **Scope read:** `git diff origin/main...origin/feature/visual-qa-infra` in full (20 files: .gitignore, AGENTS.md, docs/EXTERNAL-AUDIT-AGENTS.md, docs/QA/{FINDING-FORMAT,GLOSSARY,SETUP}.md, docs/VISUAL-LOCALIZATION-QA.md, branding.test.ts, messages.learning.ts, qa/{brandRules,glossary,glossary.test}.ts, e2e-qa/{capture,global-setup,global-teardown,screens.spec}.ts, e2e/mockApi.ts, package.json, playwright.qa.config.ts, tsconfig.e2e.json). Context files: CLAUDE.md, AGENTS.md (full), .agents/skills/hasm-pr and hasm-resume, .github/CODEOWNERS, .github/required-checks.json, the ruleset `ProtectMain` via the GitHub REST API, docs/SRS.md (targeted greps), messages.base.ts (nav.settings / nav.system_settings), App.tsx (sidebar entries), src/desktop/src-tauri/tauri.conf.json.
* **Checks run (commands and results):** all commands ran in a scratch worktree detached at c972dcf6.
  * `cd src/frontend && npm ci` worked. `QA_CHROMIUM_PATH=/opt/pw-browsers/chromium-1243/chrome-linux64/chrome npm run qa:screens`: **32 passed**, 84 screenshots, 58.6 s wall time. `manifest.json` had `commit` = c972dcf6…, `workingTreeDirty: false` and `count: 84`. `git status` stayed clean, so `qa-artifacts/` is ignored. The fonts available were DejaVu Sans, FreeSerif and Unifont.
  * Determinism: a second run gave 4 of 84 PNGs with a different md5, which matches the documented "about 5 of 84".
  * Dirty-flag probe: I appended a line to `docs/QA/SETUP.md` (outside src/frontend) and re-ran. The manifest still reported `workingTreeDirty: false` (see L1). I reverted the change afterwards.
  * `npm run typecheck`: exit 0. This includes `typecheck:e2e`, which now covers e2e-qa and transitively e2e/mockApi.ts.
  * Existing Playwright e2e: the default config cannot find chromium-1194. I ran it with a temporary untracked config that only sets `launchOptions.executablePath` to chromium-1243 (deleted afterwards): **161 passed, 0 failed**. The mock change does not break existing e2e behaviour.
  * `npm test` (all workspaces): apps/web 86 files / **1713 passed**; other workspaces 107 and 221 passed. `npm run build` succeeded inside qa:screens.
  * Glossary and branding mutations: each one was applied to the source, then reverted. Every mutation turned the targeted test red.
    * Changing glossary wording (debit → «مدينة») failed the catalog-equality test.
    * Adding «الايرادات» to a catalog string failed the forbidden-variant test.
    * Adding «هسم» to an AR catalog string failed the brand and forbidden tests.
    * Adding "Hasm" or "H.A.S.M" to an EN catalog string failed the brand and forbidden tests.
    * A duplicate glossary id failed the duplicates test.
    * An open-term id equal to an approved id failed the open-terms test.
    * Baseline without mutations: 13/13 passed.
  * I opened and looked at 16 screenshots: ar/1920 dashboard, sign-in error, walkthrough, journal many-rows; ar/1366 chart many-rows, journal-new-entry validation, new-account validation, trial-balance with-data, learning panel, view menu; en/1366 journal many-rows, company settings, chart error; en/1920 journal-new-entry validation, trial-balance with-data, chart many-rows.
  * GitHub (REST): ruleset `ProtectMain` on the default branch has these rules: deletion, non_fast_forward, pull_request with `required_approving_review_count: 0` and `require_code_owner_review: false`, and required_status_checks [ci-guard, secret-scan, dependency-scan, docs-traceability, guard-selftest]. The branch-protection endpoint returns 404.
  * Check runs on c972dcf6: `frontend-build-test` and `picomatch-policy-validation` **failed**. Both fail in `src/errorCodes.test.ts` (superset test, `commercial_accounting_pending` has no text). This comes from `main` moving, not from this diff. The same test passes locally both on c972dcf6 merged with the current origin/main (2ea3e0d) and on origin/main alone, so it needs a re-run or a merge of `main` before merging. The other checks passed or were skipped.
  * Scans of the diff: no Gemini/Jules configuration (only "deferred" statements). Nothing under `.github/**`, `tools/verify/**`, `CLAUDE.md` or `scripts/session/**` is touched. No secrets, credentials or real data (the mock's demo password is pre-existing). No screenshot or baseline is committed.

## Findings

### High

**H1 (PR #367 and #370): `docs/EXTERNAL-AUDIT-AGENTS.md` overstates the technical enforcement that exists today.**
Location: section "Documented instructions versus technical enforcement".

The doc says three things that are wrong or misleading:
* It says that branch protection / ruleset on `main` is "already in place; keep required checks and required reviews". The live ruleset requires **0** approving reviews and **no** code-owner review. There are no required reviews to "keep".
* It says "CODEOWNERS and ci-guard already refuse changes to protected files". CODEOWNERS enforces nothing, because the ruleset does not require code-owner review, and `.github/CODEOWNERS` says so itself ("effective once a ruleset enforces code-owner review"). Only `ci-guard`, a required status check, is a real control, and it is limited to protected paths.
* The owner steps say "Do not grant merge ... permissions". GitHub has no separate merge permission: an app or account with `contents: write` (which Codex needs to push `audit/*` and open PRs) can merge any PR to `main` whose required checks are green, including PRs that change source code. Nothing restricts pushes to `feature/*`.

So today nothing technical stops an external agent with write access from merging a green PR or pushing to development branches. The document exists to separate documented rules from enforced ones and to guide the owner's permission choices, so this misstatement is security-relevant.

Correction:
* State the actual ruleset contents.
* Say plainly that today only the documented rule and ci-guard (protected paths only) stand in the way.
* List the concrete GitHub settings that would enforce the audit-only scope, as owner decisions: a ruleset restricting updates on `main`/`feature/**` with a bypass list, push restriction to `audit/**` for the app, and optionally required review. Note their interaction with the autonomous merge policy.
* Remove "keep ... required reviews".

### Medium

**M1 (#367): AGENTS.md precedence and authority for external agents is ambiguous.**
AGENTS.md is the "HASM Codex entry point". It directs Codex to `CLAUDE.md` and the skills `hasm-pr` and `hasm-resume`, which carry push, PR and autonomous-merge authority. The audit-only section is appended last, and the agent identifies itself as external with no check ("If you are an external agent"). The section also says "Governance in `CLAUDE.md` ... applies to you", and CLAUDE.md contains standing authorizations: pushes, PR creation and autonomous merge.

Correction: put the audit section first, or add a line at the top of the file. It should say that an audit-only run, recognised by the audit task prompt or an `audit/*` branch:
* overrides the rest of the file;
* must not use the `hasm-pr` or `hasm-resume` skills;
* receives none of CLAUDE.md's authorizations, only its restrictions.

**M2 (#370): several captures do not show the state they are named after, because all captures are viewport-only (`fullPage: false`).**
* `journal-new-entry--validation` at 1366x768 (ar, and en by the same layout): the hint "Choose an account for every line" and the disabled Save button are below the fold. The image shows only the filled amounts.
* `chart-of-accounts--long-text-many-rows` at 1366 shows 3 table rows.
* `journal--long-text-many-rows` at 1366 shows only the header and one cut-off row.

The spec asserts the state but not that its evidence is visible. An auditor would report from images that lack the evidence.

Correction: scroll the evidence into view before the shot (as the trial-balance capture already does), or add a full-page variant for list and form states. Assert that the evidence element is in the viewport.

**M3 (#370): the open term `company-settings-label` rests on a misreading.**
The sidebar «الإعدادات»/Settings is `nav.system_settings`, a `soon(...)` placeholder in App.tsx. It is not `nav.settings`. Company settings appear as «بيانات وإعدادات الشركة» / "Company Details & Settings". `nav.settings` («إعدادات الشركة») is not used anywhere in the code (dead key). As written, the question would put a false premise to the owner.

Correction: rewrite the term (for example "is `nav.settings` obsolete?") or drop it.

**M4 (#370): the glossary presents shipped catalog wording as approved terminology.**
`glossary.ts` says "the wording is then approved by being shipped". GLOSSARY.md calls itself the "Source of truth for wording". FINDING-FORMAT uses "Expected: approved wording from docs/QA/GLOSSARY.md". Catalog strings were written by agents, not approved by the owner, so the seed would turn current wording into "approved" wording and discourage auditors from reporting terminology problems on these 31 terms. CLAUDE.md requires approved requirements to be kept distinct from proposals. Example of an unflagged variant: the SRS uses both «مخازن» and «المستودعات» for warehouses.

Nothing is invented: all 31 entries equal the catalog, which the test verifies. The issue is only the approval status.

Correction: label the table "current shipped wording (seed; pending owner confirmation)". Allow terminology findings against it. Add warehouse wording (مخازن/مستودعات) to the open terms.

### Low

* **L1 (#370):** `workingTreeDirty` runs `git status -- .` from `src/frontend`, so changes elsewhere are not detected (verified with a docs change). SETUP.md says it means "not on a clean checkout". Either document the scope ("uncommitted changes under src/frontend") or check the whole repository.
* **L2 (#370):** SETUP.md and the spec comment describe `journal-new-entry` validation as "unbalanced lines, Save disabled". The image shows Save is disabled because no account is chosen, and the screen itself says a draft "can be saved unbalanced". This is a misleading description of business behaviour.
* **L3 (#367):** a comment in `brandRules.ts` says the rules apply to "the Tauri window title". `branding.test.ts` checks only the catalogs and index.html. The current `tauri.conf.json` title "HASM — حسم" is correct but untested. Either add the check or fix the comment.
* **L4 (#367/#370):** the FINDING-FORMAT `State` enum (default, dialog, validation, empty, loading, long-content) does not match the manifest states (error, menu-open, with-data, step-1, long-text-many-rows).
* **L5 (#367):** the owner setup script in EXTERNAL-AUDIT-AGENTS.md omits the font install that SETUP.md calls REQUIRED. Playwright's `--with-deps` happens to bring FreeSerif, so the preflight passes. The sentence "once merged" is stale after #370.
* **L6 (#370):** SETUP.md says Amal Co has "full permissions", but the company-settings capture is view-only ("You have view-only access") because `FULL` lacks a settings-update permission. The editable state is never captured.
* **L7 (#370):** the captured viewports (1920x1080, 1366x768) differ from the policy's 1280x800, narrow and 960x600. Only the narrow and 960x600 gaps are acknowledged.
* **L8 (#370):** the long-description journal seed is English in both locales. No long Arabic description is ever captured.

## Mock layer
The mock change is additive. New members are `extraPermissions` (default `[]`), the replace/seed helpers, `trialBalanceRows` and `grantedPermissions`. `access/me` and `can()` only add the empty extra list. Two endpoints are new: report definitions and the trial-balance GET (permission-gated, canned and internally consistent: totals 1500/1500, closing 0). No posting, validation, balance or costing rule is implemented. The existing e2e suite stays green (161/161). The only observable change for existing tests: these two endpoints no longer return 404 / appear in `unhandled`, and no existing test depended on that.

## Visual review (application defects seen in the captures; for the UI-A1 backlog, not defects of this PR)
1. AR chart of accounts (1366): the kind pill «فرعي (قابل للترحيل)» wraps onto two lines inside the badge.
2. RTL comboboxes: the dropdown arrow is drawn over the placeholder text (journal line «اختر الحساب», parent account «…ب على المستوى الأعلى»).
3. AR trial balance: no hierarchy indentation (1101 aligns with group 1), whereas EN indents it. The indent is probably physical (left) rather than logical (inline-start).
4. Journal list (both locales, also at 1920):
   * dates wrap («2026-03-|10»);
   * "125.5000 JOD" wraps on some rows and not others;
   * the Type and Status cells run together ("Normal Draft", «عادي مسودة»);
   * the "Status Total (base)" headers are crowded;
   * the table has no header band, unlike the chart-of-accounts table (component inconsistency).
5. Inconsistent amount formatting: the journal shows 4 decimals with no thousands separator ("125.5000"), the trial balance shows 3 decimals with separators ("1,500.000"), both in JOD.
6. EN sidebar label truncated: "Company Managem…" (both viewports).
7. Report tabs (Trial balance / General ledger) look like plain buttons with no visible selected state, unlike the Company Details tabs. Tabs are inconsistent.
8. Error state (HTTP 500): the page title and description disappear and only a generic alert remains, with no retry action.
9. AR walkthrough (1920): the step popover is anchored in the bottom-left corner, far from its highlighted target (the «حساب جديد» button).
10. Journal entry lines: a "BRANCH" column header with no control in its cells.
11. At 1920 the content is limited to about 1120 px, leaving about 540 px empty on the end side. Top-bar items are irregularly spaced.
12. Arabic UI date inputs show mm/dd/yyyy (documented as a browser-locale artifact). The company date format is yyyy-MM-dd, so it is worth confirming on Windows.

What the author reported: the determinism claim is confirmed (4/84 differ). The Linux font fallback caveat is valid. The "Settings vs Company settings" observation is a misreading (M3).

## FINDING-FORMAT coverage
It covers all the requested elements:
* tested commit SHA;
* screenshot path;
* screen;
* language;
* viewport;
* state;
* severity with definitions;
* reproduction steps;
* recommended correction;
* confidence;
* mandatory checks: spelling, terminology, RTL/icon mirroring, typography, spacing, clipping/overflow, component consistency, branding;
* mock-layer limits;
* the rule that no baseline is approved before independent visual inspection.

The one gap is L4.

* **Blocker or High findings open:** H1 (applies to #367 and to #370 through the stack).
* **NOT VERIFIED:**
  * Codex Cloud behaviour and the GitHub app permissions it will actually receive.
  * The "owner directive 2026-12-01" claims in the policy docs (no owner record available to this reviewer).
  * The Tauri compile check (no desktop change in this diff).
  * The qa:screens run from a truly fresh container with `npx playwright install --with-deps` (I used a preinstalled Chromium 1243 through `QA_CHROMIUM_PATH`).
  * Whether CI `frontend-build-test` goes green on a re-run or after a merge of main. It failed on c972dcf6 because of an errorCodes superset test unrelated to this diff, and that test passes locally on the current main merge.
* **Verdict:** request changes. Fix H1; fix M1–M4, as the Per-task rule requires Medium findings to be fixed. The Low findings can be fixed or recorded. The required check `frontend-build-test` must also be green on the exact head before any merge.

---

## Re-review of e5c618da (PR #367 head e5c618da79ec35dbadd8da52af9b3b2487827e9f)

* **Reviewer:** separate Claude Code subagent, model family Claude Opus, fresh context, read-only (no push, no merge, no PR comments).
* **Scope:** full `git diff origin/main...origin/claude/quirky-thompson-ft4dp5` (8 files: AGENTS.md, docs/EXTERNAL-AUDIT-AGENTS.md, docs/QA/FINDING-FORMAT.md, docs/VISUAL-LOCALIZATION-QA.md, docs/review-records/PR-367-review-1.md, branding.test.ts, messages.learning.ts, qa/brandRules.ts).
* **Live GitHub facts (REST, 2026-12-01):**
  * One ruleset, `ProtectMain` (id 27403223), active, target `~DEFAULT_BRANCH` only, `bypass_actors: []`.
  * Its rules are deletion, non_fast_forward, and pull_request with `required_approving_review_count: 0`, `require_code_owner_review: false`, `require_last_push_approval: false` and `require_extra_approval_for_unattributed_changes: true`.
  * Its required_status_checks are [ci-guard, secret-scan, dependency-scan, docs-traceability, guard-selftest], with strict=false.
  * Classic branch protection returns 404 (none).
  * CODEOWNERS on main says "effective once a ruleset enforces code-owner review".
  * The ci-guard approval flag comes from `contains(labels, 'ci-change-approved')`. tools/verify/ci-guard.js protects only the files in PROTECTED (required-checks.json, secret-scan-allow.json, verification.yml, CODEOWNERS), `tools/verify/**` and `*-selfhosted.yml`. It also says "label approval is not bound to a commit".
  * **Repository visibility is `public`** (`gh api repos/salem2020s/hasm --jq .visibility`).

### Resolution of previous findings
* **H1:** RESOLVED. These claims are now true against the live ruleset: 0 approvals, no code-owner review, PR required, the 5 required checks, no deletion or force-push on main, no push restriction on other branches, and the fact that write access can merge a green PR. The recommendation is sound: read-only or fork, with the stronger settings listed only as owner decisions. The doc also correctly flags that a required review would affect the Claude program's own merges.
* **M1:** RESOLVED. A banner at the top of AGENTS.md points to the section, and the section says it overrides the rest of the file and CLAUDE.md for audit runs. It says the agent receives NONE of the push, merge, PR-creation, auto-merge or standing authorizations, and none of the `hasm-pr`/`hasm-resume` authority, while CLAUDE.md's restrictions still bind. Merge, approve, the lock branch, `scripts/session/**`, `session-lock.sh`, `.github/**`, `tools/verify/**`, CLAUDE.md, source and tests are explicitly forbidden. It cannot reasonably be read as granting merge or lock authority. The only grant is a findings-only PR from an `audit/*` branch.
* **L3:** fixed (the brandRules comment no longer claims a Tauri test).
* **L4:** fixed (the State list now matches the manifest).
* **L5:** still stale ("once merged" depends on #370). Remains Low.

### New findings
**Medium**
* **N-M1: the owner configuration steps cannot be followed as written and contradict the read-only recommendation.**
  * The steps say "connect the GitHub repository `salem2020s/hasm` to Codex". In Codex Cloud that means installing OpenAI's GitHub connector app on the canonical repository. To my knowledge that app requests contents and pull-request write; NOT VERIFIED here, and the owner should check it on the install screen.
  * The steps then say "create an environment (read-only access to the repository …)". I know of no such Codex environment setting. The environment controls are the setup script, env vars/secrets and agent internet access.
  * The task prompt then says "open a PR from audit/codex-<date>". The AGENTS.md section and the Authority table grant the same, which needs write access to the canonical repository.
  * Together, an owner following these steps would likely grant write access while believing the environment makes it read-only. That is the same harm class as H1, reduced only by the explicit "Do NOT grant write access".
  * **Correction:**
    * Make the fork route the concrete procedure: a fork owned by the owner, with the Codex app installed on the fork only, never on `salem2020s/hasm`.
    * Alternatively, if the owner decides to connect the canonical repository, document that this is a write grant (an owner decision per the enforcement section).
    * Change the task prompt, AGENTS.md and the Authority table to say "open a PR from your fork's `audit/codex-<date>` branch, or return the findings file in session output".
    * Drop "read-only access" as an environment setting.
* **N-M2: `ci-guard` is described as refusing protected-path changes "without the owner's approval label", but the label is not owner-bound.**
  * The flag is the presence of the `ci-change-approved` label. Any identity with triage or write access can apply it, and ci-guard.js itself says the label is not bound to a commit.
  * So an external agent with write access can satisfy ci-guard on its own. This overstates enforcement in exactly the section meant to list real controls.
  * The covered paths are also narrower than the doc's own protected list: CLAUDE.md, docs/DECISIONS.md and tools/roadmap are not covered by ci-guard.
  * **Correction:** write "refuses changes to the verification files (required-checks.json, secret-scan allow-list, verification.yml, CODEOWNERS, tools/verify/**) unless the PR carries the `ci-change-approved` label, which any writer can apply; it is not an owner-only control".

**Low**
* **N-L1:** the doc omits the live `require_extra_approval_for_unattributed_changes: true` parameter. Its exact effect is NOT VERIFIED; it does not make any approval generally required. Mention it, or state that "Required approving reviews: 0" is the general rule.
* **N-L2:** "internet access limited to package registries during setup": Codex setup scripts have their own internet access; I am not aware of a domain allowlist that applies to the setup phase (NOT VERIFIED). Prefer "internet access as needed for the setup script; agent internet access OFF".
* **N-L3:** the AGENTS.md audit trigger is "external agent (not the Claude development program)". AGENTS.md is also the Codex entry point for any Codex development use. Add a positive trigger, for example "a run whose task prompt says Audit-only or whose branch is `audit/*`", so a non-Claude development session is not accidentally put into audit mode, or the reverse.
* **N-L4 (carry-over of L7):** the viewports differ between docs. VISUAL-LOCALIZATION-QA §2 says 1280x800, the narrow breakpoint and 960x600. EXTERNAL-AUDIT-AGENTS and FINDING-FORMAT say 1920x1080 and 1366x768. Reconcile them or state that the audit layer uses a different set.
* **N-L5 (informational, outside the diff, owner-relevant):** the repository is PUBLIC. CLAUDE.md describes it as "the private GitHub repository". That makes "read access" universal, and anyone can fork. It does not invalidate the recommendation, but the owner should know, and the doc's enforcement facts could state it.

### Other checks
* No protected file is touched (.github/**, tools/verify/**, CLAUDE.md and scripts/session/** are not in the diff).
* There are no secrets or tokens. Gemini/Jules appears only as "DEFERRED … no configuration" and "deferred, intentionally not documented".
* No gate is weakened. VISUAL-LOCALIZATION-QA §5 tightens the CLAUDE.md "visual review may wait" allowance for new or modified screens, which is stricter and therefore allowed. The CLAUDE.md amendment is only proposed and needs the owner's instruction.
* The branding test and rules were not changed since the previous review, which mutation-tested them. The messages.learning.ts fix «هاسم»→«حسم» is correct.
* PR #367 is draft, mergeable=true, mergeable_state=unstable. On e5c618da the required checks ci-guard, secret-scan, dependency-scan, docs-traceability and guard-selftest are success. frontend-build-test, e2e-smoke, e2e-fullstack, desktop-build and picomatch-* were still **in_progress** at review time. NOT VERIFIED green.

### NOT VERIFIED
* Codex Cloud connector permissions and environment options (from my product knowledge only).
* The semantics of `require_extra_approval_for_unattributed_changes`.
* The owner-directive dates.
* The CI jobs still in progress.

### Verdict on e5c618da
H1 and M1 are resolved. **No Critical or High findings are open.** Two new Medium findings (N-M1 owner steps vs the read-only recommendation; N-M2 the ci-guard label overstated as an owner control) must be fixed under the Per-task rule before merge. The Lows can be fixed or recorded. Do not merge until N-M1 and N-M2 are fixed, the fix is delta-confirmed and all checks are green on the new exact head.

---

## Confirmation of 0ad1522c (PR #367 head 0ad1522c4e7fca4ccb76f306c23cd197521a616d)

* **Reviewer:** separate Claude Code subagent, model family Claude Opus, fresh context, read-only (no push, no merge, no PR comments).
* **Scope:** the full `git diff origin/main...origin/claude/quirky-thompson-ft4dp5`, 8 files, the same set as the previous round.
* **Live facts re-read (REST, 2026-12-01):**
  * There is one ruleset, `ProtectMain` (27403223). It is active, targets `~DEFAULT_BRANCH`, and has no bypass actors.
  * Its rules are deletion, non_fast_forward, and pull_request with 0 approvals, code-owner review false and `require_extra_approval_for_unattributed_changes` true.
  * It requires 5 status checks: ci-guard, secret-scan, dependency-scan, docs-traceability and guard-selftest, with strict=false.
  * The repository is `public`.
  * ci-guard.js PROTECTED = required-checks.json, secret-scan-allow.json, verification.yml and CODEOWNERS. It also covers `tools/verify/**` and `*-selfhosted.yml`.
  * The approval flag is `contains(labels,'ci-change-approved')`, and the guard says "label approval is not bound to a commit".
  * CODEOWNERS on main says "effective once a ruleset enforces code-owner review".

### Round-2 fixes
* **N-M1: RESOLVED.**
  * The owner procedure is now fork-based. It says to fork, install or authorize the Codex GitHub connector on the fork only (never `salem2020s/hasm`), and add no secrets or env vars.
  * Findings go on a fork branch or in the session output. The owner or lead copies the single file upstream, and the lead checks that the PR adds only that file.
  * No step grants write access to `salem2020s/hasm`. The "read-only environment" wording is gone.
  * Claims about the Codex UI are hedged ("may request write access … read the permission list on that screen", "Option names in the Codex UI may differ: record what you chose"). Nothing unverified is stated as fact. The GitHub-side claims (fork, Sync fork) are standard.
  * The initial prompt forbids modifying anything other than the findings file, approving baselines, touching the lock branch, merging and approving. Its field list matches FINDING-FORMAT.md.
* **N-M2: RESOLVED.**
  * The text now says "unless the label `ci-change-approved` is present; that label is NOT owner-only … not tied to a commit". It also lists exactly the verification files, plus `tools/verify/**`, and says CLAUDE.md, DECISIONS.md and tools/roadmap are not covered.
  * This matches ci-guard.js and verification.yml. Omitting `*-selfhosted.yml` and the inventory-decrease check understates coverage rather than overstating it, so it is acceptable.
* **N-L3: RESOLVED.** AGENTS.md has a top banner with a positive trigger: the prompt starts with "AUDIT-ONLY RUN", the repository is a fork, or the branch is `audit/*`. The initial prompt begins with "AUDIT-ONLY RUN", so the two are coherent.
* **N-L4: RESOLVED.** VISUAL-LOCALIZATION-QA §2 now uses 1920x1080 and 1366x768, plus the narrow breakpoint and 960x600 for responsive screens. That agrees with EXTERNAL-AUDIT-AGENTS, FINDING-FORMAT and the prompt.
* **N-L1 / N-L2:** recorded by the author as accepted Lows. The doc no longer claims a setup-phase domain allowlist.
* **N-L5:** the public visibility is now stated in the doc ("The repository is public …"). CLAUDE.md still says "private". That is outside the diff, is a protected file, and has been reported to the owner.

### Consistency and gates
* AGENTS.md, EXTERNAL-AUDIT-AGENTS.md (Authority table, enforcement section, owner steps, prompt), VISUAL-LOCALIZATION-QA.md and FINDING-FORMAT.md agree on these points:
  * audit-only scope;
  * the forbidden paths;
  * write access only as a later owner decision;
  * the severity scale;
  * the manifest states;
  * the viewports;
  * the mock-layer limits;
  * no baseline approval by a findings report.
* No document contradicts the verified GitHub facts.
* No protected file is in the diff (.github/**, tools/verify/**, CLAUDE.md, scripts/session/**). No gate is weakened. VISUAL-LOCALIZATION-QA §5 is stricter than the CLAUDE.md allowance, and the CLAUDE.md amendment is only proposed.
* Gemini/Jules appears only as "DEFERRED … no configuration or integration work" and "deferred, intentionally not documented here".
* No secrets.

### New findings (Low only; no Critical, High or Medium)
* **C-L1: the doc contradicts itself on agent-phase network access.**
  * The doc says "the agent phase needs none [internet]".
  * The prompt's step 1 re-runs `npm ci` in the agent phase, and `npm ci` deletes node_modules first. Whether it then reinstalls offline from the npm cache filled during setup is NOT VERIFIED.
  * Suggest that step 1 uses only `npm run qa:screens`, since setup already ran `npm ci`.
* **C-L2: delivery and branch naming are loose.**
  * AGENTS.md restricts pushes to `audit/<agent>-<date>`, but the prompt and owner step 5 say only "a branch of the FORK". Codex picks its own branch name unless told. Suggest naming `audit/codex-<yyyymmdd>` in the prompt.
  * The enforcement bullet still says "read access … to the repository without write permission … or as a pull request from its own fork". Owner step 5 has the owner or lead copy the file instead, and a fork-to-upstream PR by Codex would need the connector on upstream. The wording is harmless (step 5 governs), but it could be aligned.
* **C-L3: FINDING-FORMAT.md allows images where the delivery rules allow one file.**
  * FINDING-FORMAT.md says the screenshot is "attached in the PR under docs/QA/findings/img/ when small".
  * The "ONE findings file / adds only that file" rule says otherwise. Allow `docs/QA/findings/img/` explicitly, or cite the qa-artifacts path only.
* **L5 (carry-over):** `npm run qa:screens` and docs/QA/SETUP.md do not exist on this branch; they come from #370. The procedure cannot be run until #370 merges. The doc says so.

### CI and mergeability on 0ad1522c (at review time)
* The PR is draft, mergeable=true, mergeable_state=blocked.
* Completed with success: ci-guard, secret-scan, docs-traceability and guard-selftest.
* **In progress:** dependency-scan (a REQUIRED check), frontend-build-test, e2e-smoke, e2e-fullstack, desktop-build and picomatch-*.
* NOT VERIFIED green. The exact-head gate (`verify-head.js --expect-sha 0ad1522c…`) must be run once these finish.

### NOT VERIFIED
* The Codex connector permissions and network option names (left hedged in the doc, which is correct).
* Whether `npm ci` succeeds offline.
* The semantics of `require_extra_approval_for_unattributed_changes`.
* The CI jobs still in progress.

### Verdict on 0ad1522c
N-M1, N-M2, N-L3 and N-L4 are fixed, and the fixes are accurate against the live GitHub facts and ci-guard. **No Critical, High or Medium findings are open.** Three new Lows (C-L1..C-L3) and L5 can be fixed or recorded. From a review standpoint the PR is mergeable, subject to every required and mandatory check being green on the exact head 0ad1522c (dependency-scan and the frontend/e2e/desktop jobs were still running) and the verify-head gate.

---

## Final review of c62ae3a8 (PR #370 head c62ae3a88e63eeca6ffd3e9dd54a9797706335ef)

* **Reviewer:** separate Claude Code subagent, model family Claude Opus, fresh context, read-only (scratch worktree detached at c62ae3a8; no push, no merge, no PR comments).
* **Scope:** the full `git diff origin/main...origin/feature/visual-qa-infra` (14 files). origin/main (cde94482) is an ancestor of the head, so the head contains the latest main. Context read: App.tsx and messages.base.ts (settings keys), docs/SRS.md (warehouse wording), and AGENTS.md, docs/EXTERNAL-AUDIT-AGENTS.md, docs/QA/FINDING-FORMAT.md and docs/VISUAL-LOCALIZATION-QA.md on main.

### Checks run
* `npm ci`; then `QA_CHROMIUM_PATH=/opt/pw-browsers/chromium-1243/chrome-linux64/chrome npm run qa:screens`: **32 passed** in 59 s with 84 screenshots. The manifest reports commit c62ae3a8…, `workingTreeDirty: false` and count 84. `git status` stayed clean.
* `npm run typecheck` exited 0. `npm test` passed: apps/web 86 files / **1714**, then 107 and 221. `npm run build` exited 0.
* Full-page captures are confirmed by the PNG heights:
  * chart many-rows: ar 4228 px, en 4224 px;
  * journal many-rows: ar 3273 px, en about 3030 px;
  * journal-new-entry validation at 1366: ar 924 px, en 909 px.
* **14 PNGs opened (Read):**
  * ar/1366: journal-new-entry validation, new-account validation, journal many-rows, chart many-rows, chart error;
  * en/1366: journal-new-entry validation, journal many-rows, new-account validation, company-settings;
  * en/1920: chart many-rows, journal-new-entry validation, chart loading;
  * ar/1920: trial-balance with-data, sign-in error.
  * Every capture shows the state it is named after. Validation captures show «اختر حساباً لكل بند.» / "Choose an account for every line." with Save draft disabled, both amounts entered and no account chosen. Chart many-rows shows all 62 rows (1101, 4101, 7000–7059) with long bilingual names. Journal many-rows shows 46 rows, and in ar the descriptions are long Arabic text (L8 fixed). Company settings shows "You have view-only access" (as SETUP.md states).
* **Glossary mutations** (each one reverted afterwards). Baseline 7/7 passed, and every mutation turned exactly the targeted test red:
  * debit wording changed;
  * «ايرادات» added to a catalog string;
  * a duplicate id;
  * an open-term id equal to an approved id;
  * "Hasm" added to an EN catalog string.
* GLOSSARY.md and glossary.ts are in sync: a script comparison found the same 32 ids with identical ar/en, and the same open-term ids in the same order.
* **Capture mutations** (each one reverted afterwards):
  * Seeding 30 accounts made the run fail on the evidence `7059` not visible.
  * Seeding 37 accounts with the evidence moved to 7036 made the run fail on `table tbody tr >= 40`.
  * Replacing the journal validation evidence with a non-existent text made the run fail with "evidence of journal-new-entry--validation must be visible".
  * So the assertions are not vacuous. Note: an attempt that only changed the case ("EVERY line") still passed, because Playwright `getByText(string)` is a case-insensitive substring match (see F-L3).
* **L1 probe:** I appended a line to docs/QA/GLOSSARY.md (outside src/frontend) and ran one capture. The manifest showed `workingTreeDirty: true` and the console printed "working tree has uncommitted changes". The probe was reverted.
* Scans:
  * no file under `.github/**`, `tools/verify/**`, `CLAUDE.md` or `scripts/session/**` is touched;
  * no PNG or baseline is committed (`qa-artifacts/` is git-ignored);
  * no secrets;
  * the mock changes are additive, as in round 1.
* **GitHub (REST) on c62ae3a8:** draft, mergeable=true, mergeable_state=unstable. These are success: ci-guard, secret-scan, dependency-scan, docs-traceability, guard-selftest, frontend-build-test, e2e-smoke, desktop-build, picomatch-artifact-inspection and picomatch-policy-validation. **e2e-fullstack was in_progress, NOT VERIFIED.**

### Resolution of the PR #370 items
* **M2:** RESOLVED.
  * `shot()` asserts each evidence element visible and, for a viewport capture, scrolls it into view and asserts it is in the viewport.
  * journal-new-entry--validation, journal--long-text-many-rows and chart-of-accounts--long-text-many-rows are full-page captures with evidence, and both lists assert at least 40 rows.
  * The images confirm the result.
* **M3:** RESOLVED.
  * In App.tsx:214 the sidebar entry is `soon("settings", t("nav.system_settings"))`: «الإعدادات»/Settings, a placeholder.
  * `nav.settings` («إعدادات الشركة»/Company settings) appears only in messages.base.ts and in the glossary question, so it is unused.
  * The company screen is `nav.details`/`details.title`: «بيانات وإعدادات الشركة»/"Company Details & Settings".
  * The open term now states exactly these facts.
* **M4:** RESOLVED for this diff.
  * glossary.ts, the GLOSSARY.md intro and the table headers say "shipped wording, awaiting owner confirmation" and invite auditors to report terminology problems.
  * The `warehouse-wording` open term is accurate. The SRS uses «مخازن» (e.g. «فروع ومخازن متعددة», «ومخازنها») and «المستودعات», and the catalog uses «المستودعات».
  * The leftover "approved" wording sits in files on main (F-L2).
* **L1:** RESOLVED. `workingTreeDirty` covers the whole repository (verified by the probe above), and SETUP.md documents the scope.
* **L2:** RESOLVED. SETUP.md and the spec say Save is disabled because no account is chosen and that a draft may be saved unbalanced, and the image matches.
* **L5 (SETUP part), L6, L7, L8:** RESOLVED.
  * L5: fonts plus `fc-cache` and the `fc-list :lang=ar` check.
  * L6: view-only company settings is stated.
  * L7: 1280x800, narrow and 960x600 are declared NOT COVERED.
  * L8: Arabic long descriptions are captured.
* **Consistency with the merged AGENTS.md and EXTERNAL-AUDIT-AGENTS.md:** consistent.
  * The fork-based procedure tells Codex to run only `npm run qa:screens`, since setup is installed by the environment script. SETUP.md separates the once-only and every-run commands.
  * The output path, locales, viewports and manifest match.
  * Delivery is `docs/QA/findings/<yyyymmdd>-codex.md` on the fork's `audit/codex-<date>`.
  * SETUP's reviewer rules (open the images, include the manifest commit, open terms are owner questions, approve no baseline, change no source) agree with AGENTS.md.

### New findings
**Critical / High / Medium:** none.

**Low**
* **F-L1 (#370):** SETUP.md's evidence rule says every capture whose name promises a state "(validation, many rows) asserts that the evidence element is visible". `chart-of-accounts-new-account--validation` passes no `evidence`, and it is a viewport capture.
  * The images do show the field errors at both viewports, because the browser scrolls to the first invalid field. The page title is then off-screen.
  * The rule is still unenforced for this capture.
  * Fix: add an evidence locator, e.g. the account-type error text, or narrow the sentence.
* **F-L2 (main, from #367; follow-up docs PR):** wording on main still contradicts the M4 status of the glossary.
  * docs/QA/FINDING-FORMAT.md says "Expected: approved wording from docs/QA/GLOSSARY.md".
  * docs/VISUAL-LOCALIZATION-QA.md calls the glossary "one approved Arabic and English term for every … concept". This contradicts the "awaiting owner confirmation" status.
  * The FINDING-FORMAT State enum lacks the manifest states `menu-open` and `step-1`.
  * docs/EXTERNAL-AUDIT-AGENTS.md:31 "once merged" becomes stale when #370 merges.
  * GLOSSARY.md itself is explicit, so an auditor is not misled about these 32 terms. Hence Low.
* **F-L3 (#370):** evidence locators use `getByText(string)`, a case-insensitive substring match. A near-identical string would still satisfy the assertion. Consider `{ exact: true }`.
* **F-L4 (#370, informational):** the GLOSSARY.md intro says the twin is "checked by glossary.test.ts (… every catalog key quoted here …)". The test checks glossary.ts, not the markdown, and nothing tests that the two files stay in sync. They agree today (verified). Reword the sentence or add a sync test.

### NOT VERIFIED
* e2e-fullstack on c62ae3a8 (in progress).
* `verify-head.js` was not run by this reviewer.
* A run from a truly fresh container with `npx playwright install --with-deps` (I used the preinstalled Chromium 1243).
* Codex Cloud behaviour.
* The Tauri compile check (no desktop change; desktop-build is green in CI).

### Verdict on c62ae3a8
Every PR #370 item from round 1 (M2, M3, M4, L1, L2, L5–L8) is fixed and verified. **No Critical, High or Medium findings are open**, only four Lows (F-L1..F-L4) to fix or record. From a review standpoint the PR is mergeable once every mandatory check is green on exactly c62ae3a8 (e2e-fullstack was still running) and `verify-head.js` passes. A new commit (for example a fix for F-L1) needs the exact-head gates repeated.

## Final author response (lead)
Approved at c62ae3a8 (no open Critical/High/Medium). F-L1 (SETUP.md exception for the new-account validation capture), F-L2 (docs wording: glossary 'awaiting owner confirmation', FINDING-FORMAT state list, stale 'once merged') fixed in the head that follows c62ae3a8. F-L3 (`getByText` exact matching) and F-L4 (GLOSSARY.md vs glossary.ts sync not machine-checked; they agree today) recorded as follow-ups for the next QA slice.
