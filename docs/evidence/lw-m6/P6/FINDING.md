# P6 finding (V-7 scenarios: preferences and company selection)

## Server surface (read first)
- Preferences: YES. `Preferences/PreferenceEndpoints.cs` (`/api/v1/me/preferences`, list/get/put/delete/reset, If-Match revisions, key registry with schemas). Specs written: `e2e-017-preferences.spec.ts` (2 scenarios). Not duplicated: E2E-008..016 do not touch preferences.
- Company selection: partly. `POST /api/v1/session/company` exists and E2E-003 covers the refused company B and the user without membership. Written: `e2e-018-company-session.spec.ts` (no company at session start, per-session selection, idempotent re-selection, refused selection keeps the previous company).

## Not covered (blocked, nothing invented)
- Switching between TWO own companies and "no residue after switching": needs a second membership. The harness grants memberships only in company A (`approvedAccessChange` / the broker accept company A arguments only, orchestrate.mjs). Seeding an administrator membership in company B is a harness change (`harness/*` is outside the allowed paths of LW-M6). Request for Cloud/Codex: seed one user (for example a new `dualCompany` identity) as a member of A and B in `orchestrate.mjs`, then the scenario is a short addition to E2E-018.
- The assistance/learning guide: preferences `learningMode`, `learningGuided`, `learningFieldHelp`, `learningFirstVisit` and `tours` are plain per-user preference keys (covered by the generic preference scenarios); there is no separate server endpoint for the guide.

## Verification status
NOT VERIFIED: neither spec was run. In this supervised session `npm` is not on the PATH and `src/frontend/node_modules` is absent, so `npm run typecheck` and `scripts/e2e-fullstack/run.sh` could not be run (the latter is also outside the allowed command list). The assertions follow the code of the endpoints and the service exactly (status and error codes quoted from `PreferenceEndpoints.cs` and `UserPreferenceService.cs`); two assumptions to check on the first run: the profile route answers 409 `company_not_selected` without a company and 403 for a member without a role (taken from the shared `ResolveActor` behaviour and E2E-003/014).
