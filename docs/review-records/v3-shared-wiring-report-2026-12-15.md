# V3 shared wiring report (2026-12-15)

Branch claude/v3-shared-wiring (base origin/feature/batch-1-2-cloud c26a30b9b). No screens change: no screenshots.

## Done: @hasm/api-client getJson / download
- `client.getJson<T>(path)` and `client.download(path, accept?)` are public, built on the existing `request` / file-local `download` (cookie on web, bearer on desktop, 401 hook, ApiError with the server's code). Paths are restricted to `/api/v1/company/` and `/api/v1/me/` (no scheme/host, dot segments, `%2e`, backslash); a refusal is `ApiError(400, "path_not_allowed")` before any request.
- Adapter for Local's `ReportTransport` (`reportSpec.ts`: `getJson<T>(path)`, optional `download(path)`, optional `lookup`, `lookupScope`): `{ getJson: client.getJson, download: (p) => client.download(p), lookup: { search: ... } }`; `lookup.search(entity, text)` maps to the existing `client.lookupEntities` (N-4), left as is. Errors are already `ApiError`.
- 3 new tests in `packages/api-client/src/index.test.ts`. api-client vitest: 122 passed.

## NOT done: merge of messages.lwb1.* into messages.ts (blocked by Local content, evidence)
Merging all 15 `messages.lwb1.*` modules (imports straight from the files; `pages/Lw16/kit/catalog.ts` is not on this base) makes the web suite fail 6 more tests; I reverted it rather than weaken tests or edit the Local-reserved files. Baseline on this base (no merge): only `errorCodes.test.ts` 2 failures in the affected files. With the merge (whole web suite: 8 failed / 3003 passed of 3011, 7 files):
- No key collisions: `messagesUnique` duplicate check passes (existing guard); AR/EN parity holds.
- Glossary: `lwb1.mov.itemId` AR uses "الصنف"; `lwb1.sv.groupId` uses "الأصناف" (forbidden; correct term المادة). Fails branding, messages.migration, messagesUnique (same shared glossary test) and `qa/glossary`.
- Glossary: "مخازن/المخازن" in `lwb1.daily.warehouseId`, `lwb1.mov.warehouseId`, `lwb1.trk.partial`.
- languageQa "untranslated duplicate of English": `lwb1.flow.depth.0..8`, `lwb1.plib.paper.a4/a5` (AR equals EN).
- neutralWording: `lwb1.export.xlsx` (AR and EN) names Excel.
- errorCodes: 2 failures also exist on the base (not Local's: `backup_root_invalid` etc. in the 20-code list); with the merge the lists grow (57 codes incl. `allocation_not_posted`): Local's pages need `...error.<code>` keys or listed exceptions.
Handoff to Local: fix those keys in the `messages.lwb1.*.ts` files (Local-reserved), then Cloud adds the 15 imports plus `Object.assign(catalog.ar|en, ...)` pairs after the `lwm14` lines (patch is trivial; regenerate).

## Handoff: routes / menu / commands (not added)
`REGISTERED_SCREENS` stays empty: Local has not supplied, per page, path (under /company|/accounting|/inventory|/commercial|/reports), permission, width, label key, `commandOrder` (>=1000, unique), optional launcher reportId.

## Gates (real counts, nice)
- `npm run typecheck` (all workspaces + e2e): 0 errors. `npm run build`: OK. `node tools/verify/check-qa.js`: OK.
- Web vitest on the final tree (messages.ts reverted): affected files re-run on base = only the 2 pre-existing errorCodes failures; the full web run above was WITH the merge (8 failed / 3011). The lead's note says 3 pre-existing failures: the other one was not reproduced in my affected-file subset; full-suite on the final tree was NOT re-run (CPU load from the PG validation run).
- errorcodes-parity (`errorCodes.test.ts`): 2 failures on the base, unchanged by this branch. Not fixed.
- src/errorCodes.ts untouched; protected and V3-reserved files untouched.
