# User preferences (`/api/v1/me/preferences`)

Status: WIRED. Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Per-user preferences (decision D-297). The user is ALWAYS the authenticated session's user (never a parameter, header or body field), so a user can only read or change their own rows. Authenticated with the default policy (MFA proof where MFA applies and the selected company's MFA policy), for cookie (Web) and bearer (desktop) sessions alike. NO company needs to be selected; the optional `companyId` names the preference's scope and a company with unmet MFA policy is refused (`MfaEnforcement.RefuseNamedCompanyAsync`). Per-row concurrency: the revision is the strong ETag; PUT and DELETE require `If-Match` (`0` = create). Body limit 20 KiB (`src/backend/Hasm.Api/Preferences/PreferenceEndpoints.cs:34-42`). There is no permission code: the rows belong to the caller.

Scope query parameters (all routes): `companyId` (guid), `screen` (non-empty), `global` (true/false); an unknown or repeated parameter, a malformed value, or `global` on a single-key route is `400 invalid_scope` (`:79-100`).

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/me/preferences | authenticated session (own rows) | 200 `{preferences[]}` | 400 invalid_scope, 401 unauthenticated, MFA refusal for a named company | filter by `companyId`, `screen`, `global`; rows of companies hidden by MFA policy are excluded (`:102-109`) |
| DELETE | /api/v1/me/preferences | authenticated session | 200 `{deleted:n}` | 400 invalid_scope, 401 | resets (deletes) the caller's rows matching the same filter (`:138-144`) |
| GET | /api/v1/me/preferences/{key} | authenticated session | 200 preference + ETag | 400 invalid_scope, 401, 404 | `:111-117` |
| PUT | /api/v1/me/preferences/{key} | authenticated session | 200 preference + ETag | 400 invalid_scope, invalid_value or invalid_if_match, 401, 412 revision_conflict, 428 | body `{value}` (any JSON value; the service validates the key and size, NOT RE-VERIFIED); `If-Match: "0"` creates (`:12`, `:119-127`) |
| DELETE | /api/v1/me/preferences/{key} | authenticated session | 204 | 400 invalid_scope or invalid_if_match, 401, 404, 412, 428 | `:129-136` |

## Notes
- Preference body: `key,companyId,screen (null when empty),value,revision,updatedAtUtc` (`:68`).
- The notification seen watermark and mute settings are stored under the keys `notificationsSeen` and `notificationsMute` (see [inbox](inbox.md)).
- The set of valid keys and the value size limits are in `UserPreferenceService` and are NOT LISTED here.
- `SecurityNoticeEndpoints` is mapped from the same method (`:52`); it has its own reference only if a file for it exists in this folder.

## Sources
- `src/backend/Hasm.Api/Preferences/PreferenceEndpoints.cs:12-145`
