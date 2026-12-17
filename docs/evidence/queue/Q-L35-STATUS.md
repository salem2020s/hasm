# Q-L35 STATUS (package reconciliation, then C2 remaining READY parts, then C3 WP-C3-1)

| Field | Value |
|---|---|
| Work item | Q-L35 |
| Implementation owner | Claude Local (CLI) |
| Responsible agent | Local agent A |
| Working branch | local/q-l35-package-reconciliation |
| Start commit | 58aeb372db45 (integration head) |
| Status | DELIVERED for step 1 and the non-visual part of step 2; visual C2 parts NOT STARTED (see below) |
| Not touched (agent C set) | messages.ts, screenRegistry.tsx, AppShell, commands/**, App.tsx, api-client src/index.ts, kit/catalog.ts, lw/index.ts |

## Step 1
`q-l35/PACKAGE-RECONCILIATION.md`: every released package of C2, C3, C4, C5, C6, C9a with exact existing paths, missing parts, gates and a verdict.

## Step 2 delivered (new files only, unwired, api-client `src/lw/`)
* WP-C3-1 `entityLookup.ts` + `entityLookup.test.ts` (14 tests): `lookupScopeOf`, `createEntityLookup` (`search`, `labels`), `ENTITY_KINDS` (11, `recurringTemplate` excluded), `EntityLookupUnavailableError`.
* WP-C2-3 `matchStaging.ts` + `matchStaging.test.ts` (21 tests): selection/staging reducers (0 requests), OQ-13 defaults via `defaultMatchAmount`, sequential `runMatches` with a raw-body `MatchSender`, stop at first refusal (F10), `mapMatchRefusal` (section 12.5).

## Executed (LOCAL EVIDENCE)
* `npx vitest run src/lw/entityLookup.test.ts src/lw/matchStaging.test.ts`: 35 passed.
* Full api-client vitest: 15 files, 259 passed; `tsc -p .` in api-client exit 0; `node tools/verify/check-qa.js`: OK.
* Mutations (each killed, restored): chunk size 101 (1 failed), scope check removed (1 failed), `posted.push` before the refusal return (2 failed), up-front grammar block removed (1 failed), 403 mapping removed (1 failed), group cap off by one (1 failed).

## NOT DONE / NOT RUN
* C2 visual parts: the 409 `statement_file_already_imported` banner on Screen A (WP-C2-5 rest), Screen B shell (WP-C2-6), Matching tab (WP-C2-7): not started; they need the three texts (request Q-L35-3), then screenshots at the three sizes in both locales and the Cloud fidelity audit (G1 open). WP-C2-1's R-8 sender and WP-C2-8 are requests (Q-L35-1, -4).
* Not run: web vitest, production build, Playwright, hosted CI, real backend.
