# Q-L28 STATUS: client side of the C2 contract requests (Q-L23)
- Status: DELIVERED (WIRED: no; registration held by UI-MOD-BATCH-1). Branch `local/q-l28-c2-client` = integration head 056470aee + merges of local/q-l19-c2-recon and local/q-l23-c2-backend + this work.
- Scope kept: `packages/api-client/src/lw/{snapshot,errors,index}.ts` and tests only. No index.ts (api-client root), messages.ts or screen files.
- Typed and fail-closed: `remainingAmount` (exact decimal string regex, number/empty/exponent/.5/Arabic-Indic refused: SnapshotShapeError), R-2 four match line fields (dates `yyyy-MM-dd` or null, references string or null), `parseConflictRef` / `conflictRefFromResponse` for the 409 bodies of R-4 (`importId` GUID + `importedAtUtc` ISO, both null if either malformed) and R-1 (`existingSessionId` GUID or null); the Response is read on a clone so `errorFromResponse` still works.
- Catalogue keys: NONE added. CLEARANCE-C2 names no text for the open-session link, the original-import reference or a remaining-amount column header (only `session.alreadyOpen`, which exists). Texts needed by the screen are a Cloud/design request.
## Executed
- api-client vitest `src/lw`: 8 files, 90 tests passed (new: 5 conflict-ref, 3 C2 field tests).
- Mutation check: loosened DECIMAL, date check, GUID check, ISO check: 4 tests failed (all killed); restored.
- build OK; `check-qa` OK; web vitest (`npm run test -w @hasm/web`): 7 failed / 3219 passed, the same 7 as the baseline (errorCodes 5, messages 1, mobileFormsCss 1), no new failure.
- typecheck: 1 error `src/lw/ops/recurring.test.ts(4,19) TS6133 'opsGate' unused`, in a file identical to the integration head (pre-existing, not mine, not touched).
## NOT RUN
- Hosted CI; e2e/Playwright; screen wiring.

> Update (Q-L39): the catalogue keys named above as existing (`session.alreadyOpen`) and the two retired column and notice keys were replaced by the C2 addendum 1 keys; see `Q-L39-STATUS.md`.
