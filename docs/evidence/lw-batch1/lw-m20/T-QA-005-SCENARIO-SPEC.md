# LW-M20 M-B (T-QA-005): V-7 real-backend scenarios, gap analysis and spec

Source: `docs/VERIFICATION-BACKLOG.md` V-7 ("journal, pagination lists, preferences and the assistance guide"), `docs/E2E-FULLSTACK.md`.

## Existing coverage found (by reading the E2E-FULLSTACK table)
| V-7 flow | Existing scenario | Note |
|---|---|---|
| journal + list pagination | E2E-013 (create/post/reverse, pagination through the real API) | listed in the table; its run status is stated there, not re-verified here |
| preferences | E2E-019 (real API: no session 401, read, ...) | "NOT VERIFIED (not run in the supervised session)" per its own row; backend side also covered by `UserPreferenceApiTests` (PostgreSQL) and `PreferenceNoStoreTests` (Api) |
| assistance guide | none | the guide content is frontend-only: no backend route named "assistance" exists in `Hasm.Api` (grep), so a real-backend scenario can only exercise the UI against a booted bundle |

## Remaining gap: assistance guide (spec only)
Playwright specs live under the frontend e2e tree, which is outside Local's allowed paths, so Local delivers the SPEC; Cloud or the frontend owner writes the spec file.

E2E-0xx (proposed id; Cloud assigns): "Assistance guide on the real bundle".
1. Sign in (admin with TOTP as in E2E-005), open the journal entry screen in Arabic RTL.
2. Toggle assistance on: the guide panel opens; content text is the AR content version in `messages`; reviewer fields are empty (V-6: no human sign-off is claimed).
3. Persist the learning setting through `PUT /api/v1/me/preferences/{key}` (If-Match "0" to create): reload and assert the panel state is restored from the API, not local storage.
4. Switch language to EN: same panel, EN text; no raw message key visible.
5. Assert the preference row belongs to the session user only (second user reads 404 for the same key).
6. Assistance off: panel absent; the 100-line journal performance check stays V-8 (not part of this scenario).
Acceptance: all steps pass on hosted `e2e-fullstack`; until run the row stays NOT VERIFIED.

## What Local did not do
No Playwright file was written (path not allowed); no test run claimed. No existing test edited.
