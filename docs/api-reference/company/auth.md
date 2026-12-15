# Authentication and identity administration (`/api/v1/auth/*`, `/api/v1/admin/users/*`)

Status: WIRED. Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). `no-store` applies to `/api/v1/auth` and `/api/v1/admin` through the global middleware. Body limit 8 KiB (`src/backend/Hasm.Api/Auth/AuthEndpoints.cs:19`). These routes use authorization POLICIES (anonymous, authenticated, fresh second factor, identity administrator), not permission codes of the company catalog, so the permission column names the policy. The anonymous routes are on the allow-list of the endpoint authorization inventory test (`tests/**/EndpointAuthorizationInventoryTests.cs`, not re-read for this file).

This file contains NO real credential, token, enrolment secret or one-time code. Request and response examples use only field names.

Client kinds: `web` (default) or `desktop`; any other value is `400 invalid_request` (`:46-51`). A completed web login sets the session token only in an HttpOnly, Secure, SameSite=Strict cookie and does not place it in the body; a desktop login returns the token in the body field `token` (`:67-82`).

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| POST | /api/v1/auth/login | anonymous | 200 completed login (`user`, `idleExpiresAtUtc`, `absoluteExpiresAtUtc`, `token` for desktop only) or `{status}` of `mfa_required`, `mfa_enrolment_required`, `mfa_recovery_required` with a `challenge` | 400 invalid_request, 401 invalid_credentials, 429 too_many_attempts with `Retry-After` | body `{login,password,client}`; one answer for every credential failure (`:88-93`, `:54-86`) |
| POST | /api/v1/auth/mfa/verify | anonymous (the challenge is the credential) | as login | 400, 401 invalid_credentials, 429 | body `{challenge,code,client}`; the client and source must match those the challenge was issued for (`:95-101`) |
| POST | /api/v1/auth/mfa/enrol/begin | anonymous; with a `challenge` the one-time enrolment code is required, without one a live session plus password re-confirmation | 200 `{otpauthUri,secret}` shown once | 400, 401 invalid_credentials, 429 | body `{challenge,enrolmentCode,password,client}`; the session client must equal `client` (`:119-131`) |
| POST | /api/v1/auth/mfa/enrol/confirm | anonymous with a `challenge`, otherwise a live session | 200 a NEW session exactly like a login (the old token is revoked) | 400, 401 invalid_credentials, 429 | body `{challenge,code,client}` (`:152-160`) |
| POST | /api/v1/auth/mfa/step-up | authenticated session | 200 `{verifiedAtUtc}` | 400 invalid_request, 401 unauthenticated or invalid_code, 409 mfa_not_enrolled, 429 | body `{code}`; re-proves the second factor on the live session (`:133-150`) |
| POST | /api/v1/auth/logout | none required (answers for any caller) | 204 | | revokes the session when one is live and deletes the cookie (`:162-169`) |
| GET | /api/v1/auth/status | none required | 200 `{authenticated:false}` or `{authenticated,user,session,mfa}` | | `mfa` = state, verified, verifiedAtUtc, required (`:171-183`) |
| POST | /api/v1/auth/change-password | authenticated session | 204 | 400 invalid_request, invalid_current_password or weak_password with `problems`, 429 | body `{currentPassword,newPassword}` (`:185-196`) |
| POST | /api/v1/admin/users | identity administrator policy plus authenticated | 201 `{id,login,displayName,state,isIdentityAdministrator}` | 400 invalid_request, invalid_login, invalid_display_name or weak_password, 403 admin_approval_required, 409 login_taken | body `{login,displayName,password,isIdentityAdministrator}`; the administrator flag is never accepted on creation (`:198-214`) |
| POST | /api/v1/admin/users/{id}/state | identity administrator policy plus a FRESH second factor | 204 | 400 invalid_request, 403 forbidden or reactivation_approval_required (with `companies`) or a relayed approval refusal code, 404 not_found, 409 cannot_change_own_state, last_company_administrator, last_identity_administrator or admin_approval_required | body `{state,approvalRequestId}`; state is `active`, `disabled` or `locked`; the approval request is consumed only when the re-activation would revive a privileged grant (`:216-250`) |

## Request fields
Read from `LoginName.cs:13-29`, `PasswordPolicy.cs:9-21`, `AuthService.cs:491-494`, `AuthEndpoints.cs:46-51,210-211`.

| Field | Rule | Codes |
|---|---|---|
| `client` | `web` (default) or `desktop` | 400 `invalid_request` |
| `login` (create user) | trimmed, NFKC-normalised, lower-cased; must match `^[a-z0-9][a-z0-9._@-]{2,63}$` (3..64 characters); input at most 256 characters | 400 `invalid_login`; 409 `login_taken` |
| `displayName` | trimmed, 1..100 characters, no control characters | 400 `invalid_display_name` |
| `password` / `newPassword` | length 12..128 (no composition rules), at least 4 distinct characters, not equal to the login (case-insensitive, trimmed); problems are returned in `problems[]` | `too_short`, `too_long`, `too_repetitive`, `same_as_login` under `weak_password` |
| `currentPassword` | must match the stored password | 400 `invalid_current_password` |
| `state` | `active`, `disabled` or `locked` | 400 `invalid_request` |
| `isIdentityAdministrator` | never accepted on creation | 403 `admin_approval_required` when requested |

Not re-verified: the format of `code` (TOTP and recovery) and `challenge`, and the login throttling numbers (configuration).

## Notes
- The relayed approval refusal codes are: `approval_not_found`, `not_approved`, `expired`, `already_executed`, `payload_mismatch`, `executor_is_approver`, `executor_is_target`, `approver_no_longer_eligible`, `requester_no_longer_eligible`, `cooling_off`, `epoch_mismatch`, `operation_mismatch`, `conflict`, `approval_payload_too_large`, `executor_required`; any other is `approval_refused` (`:246-250`).
- Identity administration is not company-scoped; it is not gated by the selected company's MFA policy (`:34-36`).
- Password rules, throttling windows and session lifetimes are configuration and `AuthService` behaviour and are NOT DESCRIBED here.

## Sources
- `src/backend/Hasm.Api/Auth/AuthEndpoints.cs:7-251`
