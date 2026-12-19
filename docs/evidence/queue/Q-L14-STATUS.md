# Q-L14 STATUS (with the Q-L11 production-transport wiring and the Q-L12 cli-reference follow-up)

| Field | Value |
|---|---|
| Work item | Q-L14 lwb1 catalogue wording + its registration in messages.ts; Q-L11 production OpsTransport behind the authenticated client; Q-L12-1/2 cli-reference.md corrections |
| Implementation owner | Claude Local (CLI) |
| Responsible | Local lead |
| Working branch | local/q-l14-frontend-completion |
| Starting commit | 8778874d35058b5f9800add1edc2dea014574cee (origin/feature/batch-1-2-cloud) |
| Functional scope | correct the lwb1 catalogue texts so the shared language QA passes, then register them in `apps/web/src/messages.ts` (registration lines only); add the production `OpsTransport` over the authenticated api-client request and export the lw ops adapters; correct `docs/admin-guide/cli-reference.md` exit codes / options against source |
| Shared-file reservations | lwb1 `messages.lwb1.*.ts`, `apps/web/src/messages.ts` (registration lines only), `packages/api-client/src/index.ts`, `packages/api-client/src/lw/**`, `docs/admin-guide/cli-reference.md` |
| Start time (UTC) | 2026-12-17T09:03:12Z |
| Status | ACTIVE |

## Delivery (2026-12-17T09:17:27Z)
Status: DELIVERED (head: this commit; see `git log origin/local/q-l14-frontend-completion`).

| Part | Commit | What | Implemented / wired / validated |
|---|---|---|---|
| Q-L14 | fix(web) lwb1 wording | glossary terms in 7 `messages.lwb1.*.ts` (المستودع/المستودعات for warehouse, المادة/مجموعة المواد for item, مستند مخزني, spreadsheet (XLSX) instead of a product name, depth and paper labels that are no longer English-identical); lwb1 registration re-applied in `apps/web/src/messages.ts` (the 4 lines Cloud reverted in f75d44858) | implemented, wired (catalog), validated by the full web vitest |
| Q-L11 wiring | feat(api-client) | `createApiClient(...).ops` + `createOpsTransport` (3 route families only); adapters exported via `lw/index.ts`; unused import fixed in `recurring.test.ts` | implemented, wired at the client layer; NO screen consumes the adapters yet (screens are Codex/design-controlled: Cloud design clearance needed) |
| Q-L12-1/2 | docs(admin-guide) | `cli-reference.md`: `identity-tag` synopsis with `--operator`, exit 0/1/2; `backup-retention-apply` exit 3; the eight closed workflows exit 3 | corrected against `src/backend/Hasm.Admin/Program.cs` (`:95` constants, `:150`, `:541-548`, `:1060-1095`, `:1145-1150`, `:2161-2177`) |

### Tests (executed, WSL, this branch)
- Web vitest full suite: 3192 tests, 3186 passed, 6 failed. The 6 (`errorCodes.test.ts` x5: D-310 untranslated service codes; `mobileFormsCss.test.ts` x1: two rules outside a media query in `app.css`, a Codex-owned file) fail identically on the integration head 8778874d without this branch (measured: integration head 7 failures, this branch 6; `messages.test` "defines every literal translation key" is fixed by the registration). Before the wording fix the registration added 7 failures (glossary, languageQa, neutralWording, branding/messages.migration/messagesUnique, numberPolicy property test); all are gone.
- api-client vitest: 183/183 (9 new in `lw/ops/clientTransport.test.ts`, both transports web and desktop). Mutation check: prefix guard without the '/' boundary -> 1 failure; method guard removed from `ops` -> 1 failure.
- `npm run typecheck` (workspace): exit 0 (it exited 1 on the integration head: TS6133 in `recurring.test.ts`).
- `npm run build`: exit 0. `node tools/verify/check-qa.js`: OK.
- NOT RUN: Playwright smoke, screenshots (no screen changed visually except the texts of the Lw16 report filters/labels, which render on screens that are already registered; visual QA of those texts: Cloud), Tauri build.

### Open
- Q-L18 (queued, Local): D-310 translations of the untranslated service codes (`errorCodes.test.ts`), after Q-L17 lands (its wiring changes which areas Hasm.Api references).
- Cloud request: `app.css` rules outside a media query (`mobileFormsCss.test.ts`): Codex-owned file.
- Arabic editorial review of the corrected lwb1 terms (Cloud language QA).

## Correction (2026-12-17T09:48:14Z): reservation conflict, held parts split out
The register row `UI-MOD-BATCH-1` (COORDINATION.md section (k)) reserves `messages*.ts` and the shared frontend hot files for the Codex batch. Cloud's clearance note of 2026-12-17 explicitly HOLDS the `messages.ts` merge and the api-client `index.ts` edits until that conflict is resolved (one consolidated owner question, by Cloud). TRANSITION-2026-12-17 section 2 item 2 said Local "may now make that one-line registration". The two records conflict, and the stricter one applies. So:
- **Released and kept on this branch:** the lwb1 wording correction (`messages.lwb1.*.ts`, Local-owned, WP-C1-1 wording part); `lw/ops/clientTransport.ts` (`createOpsTransport` with the route guard), the re-exports in `lw/index.ts` and `lw/ops/index.ts`, the unused-import typecheck fix in `lw/ops/recurring.test.ts` (all Local-owned Q-L11 files); `cli-reference.md`.
- **HELD (removed from this branch):** the four registration lines in `apps/web/src/messages.ts` and the `ops` method in `packages/api-client/src/index.ts`, together with their web/desktop client tests. They are preserved complete on `local/q-l14-held-ui-mod` @ 6e08d8c45293 (= the earlier delivered head). They become one integration once the reservation is resolved.
- Consequence: the Q-L11 adapters still have no production source (WIRED: no), and `messages.test` ("defines every literal translation key") keeps failing, as on the integration head.
- Tests after the split: api-client 177/177; workspace typecheck exit 0; `messages.test` 1 failure, identical to the integration head.
Status: DELIVERED (released part); HELD part waits for the owner/Cloud resolution of UI-MOD-BATCH-1.
