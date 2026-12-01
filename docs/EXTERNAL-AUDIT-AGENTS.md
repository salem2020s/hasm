# External audit agent (OpenAI Codex Cloud): audit-only (owner directive 2026-12-01)

Temporary-setup status: the Visual QA environment and these instructions are a one-time infrastructure task. The permanent policies are in `docs/VISUAL-LOCALIZATION-QA.md` (design system, language QA, gates) and bind every future development session. The initial and only external reviewer is OpenAI Codex Cloud (owner decision 2026-12-01); Google Jules/Gemini is DEFERRED until further notice and gets no configuration or integration work. The QA environment and rules stay provider-independent so another reviewer can be added later without changes. The agent is configured and launched by the owner; nothing here assumes it is connected. Claude remains responsible for development, remediation, independent reviews and merges.

## Authority (initial mode: AUDIT ONLY)
| Allowed | Forbidden (without a new explicit owner approval) |
|---|---|
| Read the repository; run the QA environment; capture and inspect screenshots; write findings; open a PR from `audit/<agent>-<yyyymmdd>` that ADDS files only under `docs/QA/findings/` | Push to `main` or any other branch; merge, approve or close any PR; edit `.github/**`, `tools/verify/**`, `CLAUDE.md`, `docs/DECISIONS.md`, source, tests, migrations; acquire, alter or read-modify the session lock (`scripts/session/**`, branch `feature/session-coordination`); touch, comment on or review PRs/branches of the Claude development program; change repository settings, secrets or branch protection |

Findings never change approved requirements; the Claude lead triages them into the remediation backlog. Required checks, reviews and the merge gates are unchanged; an audit PR is documentation only and is merged (or not) by the Claude lead under the normal gates.

## Documented instructions versus technical enforcement (verified facts, 2026-12-01)
The authority table above is a DOCUMENTED rule: an instruction file is not a control, and an agent that ignores it is stopped by nothing but the settings below. What GitHub actually enforces today (ruleset `ProtectMain`, read 2026-12-01):
* On `main`: no deletion, no force-push, a pull request is required, and the required status checks are `ci-guard`, `secret-scan`, `dependency-scan`, `docs-traceability`, `guard-selftest`. **Required approving reviews: 0. Code-owner review: not required** (CODEOWNERS states that it takes effect only once a ruleset enforces code-owner review). `ci-guard` refuses changes to protected paths without the owner's approval label, but it does not cover other paths.
* Nothing restricts which branches a writer may push to, and GitHub has no separate "merge permission": any identity with write access can merge a pull request to `main` whose required checks pass. Granting an external agent write access therefore grants the ability to merge (and to push to `feature/*` and the lock branch), whatever this document says.
* Consequently the audit-only mode is technically enforced ONLY if the external agent has **read-only** repository access (or works in a fork). Recommended initial setup: Codex gets read access to a fork or to the repository without write permission, and delivers its findings file in its session output or as a pull request from its own fork; the lead (or owner) adds the file under `docs/QA/findings/`.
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
`npm run qa:screens` is provided by the QA-infrastructure slice (see docs/QA/SETUP.md for the exact command once merged). Artifacts: `qa-artifacts/<locale>/<viewport>/<screen>--<state>.png` plus `manifest.json` (screen, state, locale, viewport, route, permissions used). Locales: `ar` (RTL) and `en` (LTR). Viewports: 1920x1080 and 1366x768. States: default, dialog open, validation error, empty, loading, long text/many rows where relevant.

## What to audit
Visual consistency against `docs/PHASE-UI-1.md` and the design-system audit; layout (alignment, spacing, clipping, overflow, RTL mirroring); typography and colour; component consistency; navigation clarity; form and table usability; Arabic quality (spelling, terminology against `docs/QA/GLOSSARY.md`, mixed-language elements, untranslated strings, the product name must be «حسم» in Arabic and HASM in English).

## Report format
`docs/QA/FINDING-FORMAT.md`. One finding = one entry with id, severity (Critical/High/Medium/Low), screen, locale, viewport, state, screenshot path, observation, expected behaviour or term, proposed correction, confidence. Open the screenshot and look at it; do not report from source or DOM alone.

## Owner configuration (done by the owner; exact steps)
**OpenAI Codex Cloud:** connect the GitHub repository `salem2020s/hasm` to Codex with access to this repository only; create an environment (read-only access to the repository; see the enforcement section) with the setup script `cd src/frontend && npm ci && npx playwright install --with-deps chromium`, internet access limited to package registries during setup and OFF while the agent runs, no secrets and no environment variables; use branch `main` as the base; give the task prompt "Follow AGENTS.md and docs/EXTERNAL-AUDIT-AGENTS.md. Audit-only. Run npm run qa:screens, inspect the screenshots, write findings per docs/QA/FINDING-FORMAT.md as a new file under docs/QA/findings/, and open a PR from audit/codex-<date>." Do NOT grant write access (GitHub has no separate merge permission: write access can merge); keep the ruleset on.
Google Jules/Gemini: deferred, intentionally not documented here.
