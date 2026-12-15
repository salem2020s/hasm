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
- Only whitelisted keys are stored; any other key answers `unknown_key` (`UserPreferenceService.cs:56`). A scope that does not fit the key (company or screen given where not allowed, or missing where required) answers `invalid_scope` (`:57`); an empty company GUID or a `screen` not matching `^[a-z][a-z0-9._-]{0,63}$` is also `invalid_scope` (`:71-72`). A value larger than the key's byte limit answers `value_too_large`; a value failing the key's schema, or invalid text such as an unpaired surrogate, answers `invalid_value` (`:128-131`). At most 300 rows per user (`UserPreferenceRegistry.MaxRowsPerUser`; the code answered at the cap was NOT re-verified).

## Registered keys (`src/backend/Hasm.Infrastructure/Preferences/UserPreferenceRegistry.cs:27-60`)
Presentation state only: never authorization, accounting, inventory or security data, never secrets. "Identifier" is `[A-Za-z][A-Za-z0-9_.-]{0,63}`.

| Key | Company | Screen | Max bytes | Value (JSON) |
|---|---|---|---|---|
| `language` | no | no | 16 | string `ar` or `en` |
| `focusMode` | no | no | 16 | boolean |
| `statusBar` | no | no | 256 | object, `visible` (boolean) required |
| `pageSize` | no | no | 16 | string `25`, `50`, `100` or `200` |
| `learningMode`, `learningGuided`, `learningFieldHelp`, `learningFirstVisit` | no | no | 16 each | boolean (absent row = never chosen, default off) |
| `columns` | optional | REQUIRED | 16384 | object: `visible` and `order` (arrays of up to 100 unique identifiers), `widths` (map identifier to integer 24 to 2000, up to 100 entries); all optional |
| `filters` | optional | REQUIRED | 8192 | object: `values` (map identifier to a scalar of up to 64 characters, up to 32 entries), `sortBy` (identifier), `sortDir` (`asc` or `desc`); all optional |
| `tours` | no | no | 2048 | object, `dismissed` required: up to 20 unique tour identifiers |
| `notificationsSeen` | REQUIRED | no | 256 | object, `seenAtUtc` required (`YYYY-MM-DDThh:mm:ssZ`), `alertsDigest` optional (32 lowercase hex characters) |
| `notificationsMute` | REQUIRED | no | 256 | object, `categories` required: up to 3 unique of `approvals`, `myRequests`, `alerts` |
| `favorites` | optional | no | 16384 | object, `items` required: up to 100 objects `{kind (identifier of up to 32), id (1 to 64 of [A-Za-z0-9_.:-])}` |
| `widgets` | optional | no | 8192 | object, `items` required: up to 50 objects `{id (identifier), visible (boolean), order (integer 0 to 999)}` |

`favorites` and `widgets` are registered for later slices.
- `SecurityNoticeEndpoints` is mapped from the same method (`:52`); it has its own reference only if a file for it exists in this folder.

## Sources
- `src/backend/Hasm.Api/Preferences/PreferenceEndpoints.cs:12-145`
- `src/backend/Hasm.Infrastructure/Preferences/UserPreferenceRegistry.cs:16-80`, `UserPreferenceService.cs:52-58`, `:71-72`, `:128-131`
