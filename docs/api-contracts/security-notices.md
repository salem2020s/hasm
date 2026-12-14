# Contract: security notices, read side (Phase 4.1 S5a; D-102, D-575 wiring gate M-1)

Status: READ side wired. The write side (the writers of notices) and MARK-READ are NOT built: mark-read needs INSERT on the receipt table and UPDATE on the notice table, which the runtime role does not hold; the exact GRANT is presented separately (D-597, V-40). No migration, no privilege change here.

Source: `src/backend/Hasm.Api/Preferences/SecurityNoticeEndpoints.cs`; service `Security/SecurityNoticeService.cs`. DI in `AddHasmPreferences`, routes mapped from `MapPreferenceEndpoints` (no extra `Program.cs` line). Any authenticated session (cookie or bearer), no company needed; responses `no-store`.

## Audience (decided server-side, never from a client claim)
The user is the session's user only (a `userId` parameter is a `400`). The caller sees (a) notices addressed to their own user id, and (b) administrator-audience notices only while the user row is ACTIVE, its integrity tag VERIFIES under the identity keys, the user is an identity administrator and not the emergency account (`UserRow.IsValid` + `TrustedEmergency`; fail closed: an unverifiable, disabled or unknown user gets an empty list). `auditEventId` is served to administrators only.

## GET /api/v1/me/security-notices?unread=true|false&take=1..200
Newest first, default 50. `200 { items: [ { id, createdAtUtc, code, textAr, textEn, forAdministrators, aboutYou, isRead, auditEventId|null } ] }`. Texts come from `SecurityNoticeCatalog` (generic, never name another user or a secret; unknown codes get a neutral text). A mistyped or unknown query parameter is refused: `400 validation_failed` with `fields[0]` = `{field, code: invalid_value|out_of_range}`.

## GET /api/v1/me/security-notices/unread-count
`200 { count, capped }` (`capped` when the count reached the page maximum 200).

## Errors
`401 unauthenticated`, `403 forbidden` (empty caller id), `400 validation_failed`.
