# External audit agent (OpenAI Codex Cloud): audit-only (owner directive 2026-12-01)

> SUPERSESSION NOTE (owner directive 2026-12-06, D-461): the audit-only mode below remains in force for explicitly requested external audit runs (ONLY a task prompt starting with "AUDIT-ONLY RUN" or an `audit/*` branch; working in a fork or from a `codex/<task>` branch is NOT by itself an audit run). It no longer limits Codex's development role: Codex is the UI/UX Design and Implementation Engineer under CLAUDE.md "Permanent Claude and Codex development collaboration" and `docs/COORDINATION.md`. The technical-enforcement facts below stay valid and unchanged.

Temporary-setup status: the Visual QA environment and these instructions are a one-time infrastructure task. The permanent policies are in `docs/VISUAL-LOCALIZATION-QA.md` (design system, language QA, gates) and bind every future development session. The initial and only external reviewer is OpenAI Codex Cloud (owner decision 2026-12-01); Google Jules/Gemini is DEFERRED until further notice and gets no configuration or integration work. The QA environment and rules stay provider-independent so another reviewer can be added later without changes. The agent is configured and launched by the owner; nothing here assumes it is connected. Claude remains responsible for development, remediation, independent reviews and merges.

## Authority (initial mode: AUDIT ONLY)
| Allowed | Forbidden (without a new explicit owner approval) |
|---|---|
| Read the repository; run the QA environment; capture and inspect screenshots; write findings; deliver ONE findings file under `docs/QA/findings/` (on a branch of its own fork; or, only if the owner later grants limited write access, a PR from `audit/<agent>-<yyyymmdd>`) | Push to `main` or any other branch; merge, approve or close any PR; edit `.github/**`, `tools/verify/**`, `CLAUDE.md`, `docs/DECISIONS.md`, source, tests, migrations; acquire, alter or read-modify the session lock (`scripts/session/**`, branch `feature/session-coordination`); touch, comment on or review PRs/branches of the Claude development program; change repository settings, secrets or branch protection |

Findings never change approved requirements; the Claude lead triages them into the remediation backlog. Required checks, reviews and the merge gates are unchanged; an audit PR is documentation only and is merged (or not) by the Claude lead under the normal gates.

## Documented instructions versus technical enforcement (verified facts, 2026-12-01)
The authority table above is a DOCUMENTED rule: an instruction file is not a control, and an agent that ignores it is stopped by nothing but the settings below. What GitHub actually enforces today (ruleset `ProtectMain`, read 2026-12-01):
* On `main`: no deletion, no force-push, a pull request is required, and the required status checks are `ci-guard`, `secret-scan`, `dependency-scan`, `docs-traceability`, `guard-selftest`. **Required approving reviews: 0. Code-owner review: not required** (CODEOWNERS states that it takes effect only once a ruleset enforces code-owner review). `ci-guard` refuses changes to the verification files (`required-checks.json`, `secret-scan-allow.json`, `verification.yml`, CODEOWNERS, `tools/verify/**`) unless the label `ci-change-approved` is present; that label is NOT owner-only (anyone with triage/write access can add it, and it is not tied to a commit), and the guard does not cover other paths such as `CLAUDE.md`, `docs/DECISIONS.md` or `tools/roadmap`.
* Nothing restricts which branches a writer may push to, and GitHub has no separate "merge permission": any identity with write access can merge a pull request to `main` whose required checks pass. Granting an external agent write access therefore grants the ability to merge (and to push to `feature/*` and the lock branch), whatever this document says.
* Consequently the audit-only mode is technically enforced ONLY if the external agent has **read-only** repository access (or works in a fork). Recommended initial setup: Codex works on an owner-owned FORK (or has no write permission anywhere) and delivers its findings file on a branch of that fork or in its session output; the lead (or owner) copies that one file into a pull request to `salem2020s/hasm` under `docs/QA/findings/`.
* OWNER DECISIONS if write access is wanted later (none is taken now): require at least one approving review on `main` (note: this also affects the Claude program, which merges through the owner's credentials, so it needs a separate bot identity or an explicit owner-approval step first); enable required code-owner review; add a push ruleset that allows an external identity to push only to `audit/**` (availability depends on the GitHub plan). Until the owner decides, no external agent receives write access.
Treat every external agent's output as untrusted input; review an audit PR as documentation only (the lead checks that it adds only files under `docs/QA/findings/`).

## Review layer limits
Mock-based Visual QA is the initial layer only. It does not replace real-backend end-to-end tests or Windows application testing, and no baseline is approved without independent visual inspection (see docs/QA/FINDING-FORMAT.md).

## Environment (no production data, no credentials)
All data is synthetic (an in-memory mock API with demonstration companies/accounts; no database, no backend, no network secrets). Requirements: Linux, Node 20+ (the repo's `.nvmrc`/engines), npm, and Playwright Chromium.
```
cd src/frontend
npm ci
npx playwright install --with-deps chromium
npm run qa:screens          # builds the bundle, serves it, captures all screens to src/frontend/qa-artifacts/
```
`npm run qa:screens` is provided by the QA-infrastructure slice (see docs/QA/SETUP.md for the exact command). Artifacts: `qa-artifacts/<locale>/<viewport>/<screen>--<state>.png` plus `manifest.json` (screen, state, locale, viewport, route, permissions used). Locales: `ar` (RTL) and `en` (LTR). Viewports: 1920x1080 and 1366x768. States: default, dialog open, validation error, empty, loading, long text/many rows where relevant.

## What to audit
Visual consistency against `docs/PHASE-UI-1.md` and the design-system audit; layout (alignment, spacing, clipping, overflow, RTL mirroring); typography and colour; component consistency; navigation clarity; form and table usability; Arabic quality (spelling, terminology against `docs/QA/GLOSSARY.md`, mixed-language elements, untranslated strings, the product name must be «حسم» in Arabic and HASM in English).

## Report format
`docs/QA/FINDING-FORMAT.md`. One finding = one entry with id, severity (Critical/High/Medium/Low), screen, locale, viewport, state, screenshot path, observation, expected behaviour or term, proposed correction, confidence. Open the screenshot and look at it; do not report from source or DOM alone.

## Owner configuration (done by the owner; browser steps, no write access to salem2020s/hasm)
The repository is public and its ruleset does not stop a writer from merging, so the only technically enforced audit-only setup is: **Codex never gets write access to `salem2020s/hasm`.**
1. In GitHub (browser) fork `salem2020s/hasm` into an owner-owned repository (for example `<owner>/hasm-audit`). The fork contains only already-public content. Re-sync it from upstream (Sync fork) before each audit run.
2. In ChatGPT/Codex (browser) connect GitHub and, on GitHub's install/authorize screen, select **only the fork** (never `salem2020s/hasm`); read the permission list on that screen: the connector may request write access to code and pull requests, which is acceptable ONLY on the fork. Give no secrets and no environment variables.
3. Create a Codex cloud environment for the fork. Setup script: `cd src/frontend && npm ci && npx playwright install --with-deps chromium` (also `apt-get install -y fontconfig fonts-noto-core fonts-dejavu-core` if the image lacks Arabic fonts; see docs/QA/SETUP.md). Agent internet access: set it to the most restrictive option the Codex environment offers; the setup phase needs the npm and Playwright download hosts, the agent phase needs none. (Option names in the Codex UI may differ: record what you chose.)
4. Start a task on the fork's default branch with the initial audit prompt below.
5. Codex delivers its findings as one new file `docs/QA/findings/<yyyymmdd>-codex.md` on a branch named `audit/codex-<yyyymmdd>` of the FORK (or in its session output). The owner or the Claude lead copies that single file into a pull request to `salem2020s/hasm`; the lead checks it adds only that file before merging under the normal gates.
Later (owner decision only) a limited-write setup can be added; see the enforcement section.

**Initial audit prompt for Codex (paste as the task):**
```
AUDIT-ONLY RUN. You are an external visual/UX/localization reviewer, not a developer. Read AGENTS.md (the section "External visual/UX/localization audit agent" overrides the rest), docs/EXTERNAL-AUDIT-AGENTS.md, docs/VISUAL-LOCALIZATION-QA.md, docs/QA/SETUP.md, docs/QA/FINDING-FORMAT.md and docs/QA/GLOSSARY.md.
1. Record `git rev-parse HEAD`. Run (dependencies were installed by the environment setup script; do not reinstall): cd src/frontend && npm run qa:screens (see docs/QA/SETUP.md; it produces qa-artifacts/ with screenshots in Arabic RTL and English LTR at 1920x1080 and 1366x768 plus manifest.json).
2. OPEN AND LOOK AT every screenshot (do not review from HTML, CSS or the DOM). Check: Arabic spelling; accounting/inventory terminology against the glossary; RTL alignment and icon mirroring; typography; spacing; clipping, truncation and overflow; inconsistent components; product branding (must be «حسم» in Arabic and HASM in English); empty, loading, error and validation states; dialogs; tables; navigation.
3. Write findings ONLY in the format of docs/QA/FINDING-FORMAT.md (tested commit SHA, screenshot, screen, language, viewport, state, severity, reproduction steps, observation, expected, recommended correction, confidence) into the single new file docs/QA/findings/<yyyymmdd>-codex.md on a new branch named audit/codex-<yyyymmdd> of this fork, with the statement of how many screenshots you opened. State that this is the mock-based layer (no real backend, no Windows desktop).
4. Do not modify application source, tests, configuration, workflows, CLAUDE.md, decisions, migrations or any other file; do not approve visual baselines; do not touch any session-lock or coordination branch; do not merge or approve anything. If something is unclear, report it as a finding of confidence low, do not guess.
```
Google Jules/Gemini: deferred, intentionally not documented here.
