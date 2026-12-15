# Personal notes (`/api/v1/me/notes`)

Status: WIRED. Shared behaviour: [CONVENTIONS](../CONVENTIONS.md). Personal notes (decision D-296 P2, design D-306). The owner is ALWAYS the authenticated session's user (never a parameter, header or body field); another user's note and an unknown id are the SAME 404. Authenticated with the default policy. Every response is `no-store` (the whole `/api/v1/me` prefix). Per-note concurrency: the revision is the strong ETag; PUT and DELETE require `If-Match`. Notes are not accounting records: NO permission code, NO audit event, nothing posted; the text is never logged (`src/backend/Hasm.Api/Notes/PersonalNoteEndpoints.cs:32-36`). Body limit 64 KiB (`:39`). The note limits (`Hasm:Notes:MaxNotesPerUser`, `Hasm:Notes:MaxBodyChars`) come from configuration (`:25-27`); their values are NOT LISTED here.

## Routes
| METHOD | Path | Permission and scope | Success | Errors | Notes |
|---|---|---|---|---|---|
| GET | /api/v1/me/notes | authenticated session (own notes) | 200 `{notes[]}` summaries | 400 invalid_scope, 401, MFA refusal for a named company | query `companyId`, `global` only (`:90-96`, `:76-88`) |
| POST | /api/v1/me/notes | authenticated session | 201 note + ETag + Location | 400 invalid_body or a service code, 401, MFA refusal | body `{title,body,companyId}` (`:10`, `:104-115`) |
| GET | /api/v1/me/notes/{id} | authenticated session | 200 note + ETag | 401, 404 note_not_found | `:98-102` |
| PUT | /api/v1/me/notes/{id} | authenticated session | 200 note + ETag | 400 invalid_body or invalid_if_match, 401, 404, 412 revision_conflict, 428 | body `{title,body}` (`:11`, `:117-123`) |
| DELETE | /api/v1/me/notes/{id} | authenticated session | 204 | 400 invalid_if_match, 401, 404, 412, 428 | `:125-130` |

## Notes
- Summary fields: `id,title,companyId,bodyLength,revision,createdAtUtc,updatedAtUtc`; full note adds `body` (`:65-66`).
- Request fields (`CreateNoteRequest(Title, Body, CompanyId)`, `UpdateNoteRequest(Title, Body)`, `PersonalNoteEndpoints.cs:10-11`; checks in `PersonalNoteService.CheckText`, `:84-93`). The service answers ONE failure code, not a field list, in this order:

| Field | Create | Update | Rule and code |
|---|---|---|---|
| `title` | required | required | trimmed; empty gives `title_required`; more than 200 characters `title_too_long` |
| `body` | required (may be an empty string) | required | `null` gives `invalid_body`; more than the configured limit (default and hard maximum 15000 characters) `body_too_long` |
| title and body text | | | control, format, line or paragraph separator, private-use, unassigned or surrogate characters give `invalid_text` (the title also refuses line breaks: `CleanText(cleanTitle, false)`; the body allows them: `true`) |
| `companyId` | optional GUID; absent means a GLOBAL note | not accepted (the scope never changes) | an empty GUID gives `invalid_scope` (`:146`) |

  Per-user note count: default 500, hard maximum 5000 (`MaxNotesPerUser`, clamped `:28-31`); the code answered when the cap is reached was NOT re-verified. Listing: `companyId` and `global` together, or an empty `companyId`, give `invalid_scope` (`:103`).
- Do not put real personal data in notes used as examples; the examples of this repository use none.

## Sources
- `src/backend/Hasm.Api/Notes/PersonalNoteEndpoints.cs:10-131`
