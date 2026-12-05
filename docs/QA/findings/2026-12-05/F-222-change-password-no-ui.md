# F-222 `POST /auth/change-password` exists but no screen or api-client function can change a password

- **Finding ID:** F-222
- **Severity:** Medium
- **Classification:** Confirmed defect
- **Area:** 4 - features implemented technically but not reachable/usable by end users
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0

## Affected components
- `src/backend/Hasm.Api/Auth/AuthEndpoints.cs:31` and `:184-195` (`/api/v1/auth/change-password`, returns 204 / `invalid_current_password` / `weak_password`)
- `src/frontend/packages/api-client/src/index.ts` (no change-password function)
- `src/frontend/apps/web/src/pages/Security.tsx` (only authenticator enrolment; the "password" field at lines 70-128 is the enrolment confirmation)

## Evidence
`auth.MapPost("/change-password", ChangePassword).RequireAuthorization(AuthDefaults.AuthenticatedPolicy)` is registered, and `AuthService.ChangePasswordAsync` enforces `PasswordPolicy.Validate` (`AuthService.cs:400`). `grep -rn -i "currentPassword\|newPassword\|change.password\|changePassword" src/frontend/apps src/frontend/packages --include=*.ts --include=*.tsx` (excluding node_modules) returns no non-test match. The account menu exposes only Notes and Security (`App.tsx:309-310`), and the Security page only handles two-step verification.

## Impact
Passwords are set by the administrator at user creation (`POST /admin/users` with `Password`, `AuthEndpoints.cs:13`). End users cannot change an initial or compromised password from the product, which is a baseline expectation of an authenticated accounting application and weakens the personal-security story (the Security screen exists but omits it). The endpoint is unreachable except by hand-made HTTP calls.

## Recommended action
Add a "Change password" section (current password, new password, confirmation; server password-policy problems shown inline; session behaviour per server) to the Security screen using the shared components, with a new api-client function; same on Web and Tauri.

## Owner approval required
No (routine UI over an existing, reviewed endpoint; no accounting effect). Any change of session-revocation behaviour on password change would need security review.

## Confidence
High.

## Proposed verification tests
- api-client test: 204, 400 `invalid_current_password`, 400 `weak_password` with problems, 429.
- Component test (AR RTL / EN LTR): field errors, password cleared from state after submit (as the enrolment form does), unsaved-changes interplay.
- Playwright: administrator-created user changes password and signs in again with the new one.

## Duplicate check
Grepped OWNER-DECISION-PACKAGE-2026-12-05.md, INTEGRATION-STATUS.md, DECISIONS.md, ROADMAP.md, RESTART-HANDOFF.md, PHASE-4.1.md, WINDOWS-PREVIEW-2026-12-05.md for `change-password|change password|password change`: only restore-effect notes (D-106) mention password changes; no record of a missing UI. Not in other findings.
