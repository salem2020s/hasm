# External audit agents (Codex Cloud, Google Jules/Gemini): audit-only (owner directive 2026-12-01)

Temporary-setup status: the Visual QA environment and these instructions are a one-time infrastructure task. The permanent policies are in `docs/VISUAL-LOCALIZATION-QA.md` (design system, language QA, gates) and bind every future development session. External agents are configured and launched by the owner; nothing here assumes they are connected.

## Authority (initial mode: AUDIT ONLY)
| Allowed | Forbidden (without a new explicit owner approval) |
|---|---|
| Read the repository; run the QA environment; capture and inspect screenshots; write findings; open a PR from `audit/<agent>-<yyyymmdd>` that ADDS files only under `docs/QA/findings/` | Push to `main` or any other branch; merge, approve or close any PR; edit `.github/**`, `tools/verify/**`, `CLAUDE.md`, `docs/DECISIONS.md`, source, tests, migrations; acquire, alter or read-modify the session lock (`scripts/session/**`, branch `feature/session-coordination`); touch, comment on or review PRs/branches of the Claude development program; change repository settings, secrets or branch protection |

Findings never change approved requirements; the Claude lead triages them into the remediation backlog. Required checks, reviews and the merge gates are unchanged; an audit PR is documentation only and is merged (or not) by the Claude lead under the normal gates.

## Documented instructions versus technical enforcement
The table above is a DOCUMENTED rule: an agent could still try to break it. Technical enforcement comes only from GitHub and the agents' own permissions, and must be set by the owner (an instruction file is not a control):
* branch protection / ruleset on `main` (already in place; keep required checks and required reviews; do not allow the external agents' accounts or apps to bypass);
* give each external agent the minimum: Codex/Jules GitHub app limited to this repository, no admin, no `workflows` permission, no secrets; if the plan allows, restrict pushes to `audit/*` with a ruleset (push allowed only for refs matching `audit/**`) and restrict the lock branch `feature/session-coordination` and `feature/*` to the Claude program's identity;
* CODEOWNERS and `ci-guard` already refuse changes to protected files without owner action.
Until those are set, treat the external agents' output as untrusted input and review every audit PR as documentation only (the lead checks that it adds only files under `docs/QA/findings/`).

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
`npm run qa:screens` is provided by the QA-infrastructure slice (see docs/QA/SETUP.md for the exact command once merged). Artifacts: `qa-artifacts/<locale>/<viewport>/<screen>--<state>.png` plus `manifest.json` (screen, state, locale, viewport, route, permissions used). Locales: `ar` (RTL) and `en` (LTR). Viewports: 1920x1080 and 1366x768. States: default, dialog open, validation error, empty, loading, long text/many rows where relevant.

## What to audit
Visual consistency against `docs/PHASE-UI-1.md` and the design-system audit; layout (alignment, spacing, clipping, overflow, RTL mirroring); typography and colour; component consistency; navigation clarity; form and table usability; Arabic quality (spelling, terminology against `docs/QA/GLOSSARY.md`, mixed-language elements, untranslated strings, the product name must be «حسم» in Arabic and HASM in English).

## Report format
`docs/QA/FINDING-FORMAT.md`. One finding = one entry with id, severity (Critical/High/Medium/Low), screen, locale, viewport, state, screenshot path, observation, expected behaviour or term, proposed correction, confidence. Open the screenshot and look at it; do not report from source or DOM alone.

## Owner configuration (done by the owner; exact steps)
**OpenAI Codex Cloud:** connect the GitHub repository `salem2020s/hasm` to Codex with access to this repository only; create an environment with the setup script `cd src/frontend && npm ci && npx playwright install --with-deps chromium`, internet access limited to package registries during setup and OFF while the agent runs, no secrets and no environment variables; use branch `main` as the base; give the task prompt "Follow AGENTS.md and docs/EXTERNAL-AUDIT-AGENTS.md. Audit-only. Run npm run qa:screens, inspect the screenshots, write findings per docs/QA/FINDING-FORMAT.md as a new file under docs/QA/findings/, and open a PR from audit/codex-<date>." Do not grant merge or admin permissions; keep branch protection on.
**Google Jules (Gemini):** install the Jules GitHub app for this repository only; same setup script in the Jules environment configuration, no secrets; same task prompt with `audit/jules-<date>`; Jules plan approval stays manual; do not grant merge permission.
In both: use a fine-grained or app permission limited to contents:write on `audit/*` branches and pull-requests:write only if GitHub supports it (otherwise ask the agent to deliver the findings file in its session output and add it yourself).
