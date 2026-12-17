# Q-L36 STATUS (READY packages: C9a-1/2, C6-1..3, C5-2/4, C4-1/2; C5-1 NOT DONE)

| Field | Value |
|---|---|
| Work item | Q-L36 |
| Responsible agent | Local agent A |
| Working branch | local/q-l36-ready-packages (integration head 58aeb372db45 + merge of local/q-l35-package-reconciliation) |
| Status | DELIVERED (see commit SHA in the lead report) |
| Rules | new files only, outside agent C's set, nothing wired or registered, no new permission/route/error code |

## Package table
| Package | Verdict | New files (all under `src/frontend`) |
|---|---|---|
| C9a WP-C9a-1 | DONE (unwired) | `packages/api-client/src/access/transport.ts`, `accessAdmin.ts`, `accessAdmin.test.ts` (18 tests) |
| C9a WP-C9a-2 | DONE (no JSX) | `apps/web/src/pages/AccessAdmin/accessAdminHelpers.ts` + test (19 tests) |
| C6 WP-C6-1 | DONE (unwired) | `lw/ops/reportDesigns.ts` + test (8) |
| C6 WP-C6-2 | DONE | `lw/ops/reportDesignModel.ts` + test (14) |
| C6 WP-C6-3 | DONE (no JSX) | `lw/ops/printTemplateOutline.ts` + test (16) |
| C5 WP-C5-2 | DONE (no JSX) | `apps/web/src/pages/Lw27/cheque-write/{chequeInput,refusal,targets,idempotency,visibility}.ts` + `chequeWrite.test.ts` |
| C5 WP-C5-4 | file created, merge HELD | `apps/web/src/messages.lwb1.chequewrite.ts` (36 keys AR/EN) + test |
| C5 WP-C5-1 | DONE (unwired; separate delta commit after C5-W1 registration) | `lw/ops/chequeWrite.ts` and `chequeWrite.test.ts` (10 tests; L-11 `endorsed` fixtures, C5-G6 line-break refusal, money as strings) |
| C4 WP-C4-1 | DONE (unwired, export line held) | `lw/allocationRead.ts` + test (12) |
| C4 WP-C4-2 | DONE (no JSX) | `pages/Lw26/allocation-panel/allocationPanelLogic.ts` + test |

One edit of an existing file: `packages/api-client/src/lw/ops/clientTransport.ts` now EXPORTS `isSafePathShape(bare)` (the previous dot-segment, encoded-separator and whitespace logic, moved out of `allowed()` unchanged in behaviour) so the access path guard reuses it instead of copying; its existing tests still pass. Everything else is a new file or request rows in `CLOUD-REQUESTS.md` (Q-L36-1..8).

## Commands run (real results)
- api-client `npx vitest run` (full): 20 files, 327 tests passed (259 before this item).
- api-client `npx tsc -p .`: exit 0. web `npx tsc --noEmit -p .`: exit 0.
- web `npx vitest run` on `Lw27/cheque-write`, `Lw26`, `AccessAdmin`, `messages.lwb1.chequewrite.test.ts`, `messagesUnique`: 13 files, 127 tests passed.
- `node tools/verify/check-qa.js`: OK.
- Mutation probes (each run once, each KILLED by a test): dot-segment `.` check removed; `%2e` folding removed; `?` refusal in access path removed; If-Match removed from `newVersion`; design byte limit raised; outdent index off by one; document GUID guard removed; `partialScope` shape check removed; permission diff `removed` dropped; non-zero amount check removed; 412 key renewal removed; `endorsed` filter removed; tab visibility `allocatable` condition removed; idempotency fingerprint check removed. Two first-round survivors (limit test scaled with the constant; If-Match mutation did not match) were fixed (literal sizes in the test) and re-killed.

## NOT RUN
- No visual component exists in this item: screenshots (both locales, three sizes), G1 and G3 NOT APPLICABLE and stay open for the later mounts.
- Full web vitest suite (7 pre-existing failures on the integration head are not touched), production build, Tauri build, Playwright, hosted CI, real backend: NOT RUN.
- C5 WP-C5-1: waits for the lead to register C5-W1 (paths in request Q-L36-5).
- Nothing is wired: no registry, menu, catalogue index, export line or transport source exists for any new file (requests Q-L36-1..8).

## WP-C5-1 delta
Integration head merged in first (no rebase). api-client full vitest 21 files, 341 tests passed; tsc exit 0; check-qa OK. Mutation probes killed: toState guard, note control-character check, non-zero amount, If-Match, due-before-issue, calendar-date check, empty-text check. One survivor (`length > 40`) was redundant (the shape regex already caps at 25 characters) and the dead check was removed.
