# Q-L25 STATUS

- Work item: Q-L25 offline-drafts TypeScript engine completion
- Implementation owner: Claude Local (CLI)
- Responsible agent: Local agent A
- Working branch: local/q-l25-drafts-engine
- Starting commit: integration head e79aa92053ba plus merge of origin/local/q-l16-desktop-drafts
- Scope: only `src/frontend/apps/web/src/desktop/drafts/**` (Local-authored) and tests: server-code mapping, forkAsNew (L-4), edit of a conflict draft (L-5), backoff cap and dry-run failure pins (Q-L10 Lows). No shell/App.tsx/messages/packages-ui/screens.
- Status: DELIVERED (engine stays UNWIRED in the shell: Codex-owned, Cloud request Q-L16-2)

## Findings per item (Local-authored `apps/web/src/desktop/drafts/**` only)
| Item | State on the merged head | Action |
|---|---|---|
| 1 server-code mapping | ALREADY implemented by Q-L10 in `draftTransport.ts`: `idempotency_key_reused` -> `key_reused`, `draft_conflict` and 412 `revision_conflict` -> `conflict`; `rebase` is an explicit engine call (`rebase()` / `edit(..., {rebaseFirst})`), never automatic | NEW pin test `draftTransport.test.ts` "Q-L25 server-code pins": every mapped code exists in the server source (`OfflineDraftModel.cs` constants; `idempotency_key_reused`, `revision_conflict` in `CommercialDocumentService.cs`); no code invented |
| 2 L-4 forkAsNew | implemented: `fork()` returns `serverBaseDropped` (conservative option: the copy is a NEW draft, the caller warns/offers discard) and tests exist | none needed |
| 3 L-5 edit of conflict | implemented: `edit` of a rebaseable conflict throws `draft_rebase_required` unless `rebaseFirst` (revision survives as baseRevision) or `forgetServerRevision` (knowing drop); machine-level `edit` unchanged | NEW pin: a `failed` result after start keeps `maybeDelivered` (edit refused, payload frozen) |
| 4 Q-L10 Lows | cap test did not bind (8000 ms cap equals 1000*2^3) | NEW test with a 3000 ms cap (1000, 2000, 3000, 3000); dry-run network failure pinned: attempt counted, no put, `maybeDelivered=true` kept (conservative), edit refused, fork works |

## Executed (LOCAL EVIDENCE)
- drafts vitest: 5 files, 117 passed (was 111: +6 new tests).
- Mutations (each reverted; `git status` shows only the two test files): cap `Math.min(maxMs * 100, ...)` -> 1 test fails; machine `failed` result resetting `maybeDelivered` -> 4 tests fail.
- check-qa: OK. Build (`npm --prefix apps/web run build`): exit 0.
- Full web vitest: 7 failed, 3191 passed (3 files: errorCodes, messages, mobileFormsCss). Workspace typecheck: 1 error `src/lw/ops/recurring.test.ts(4,19) TS6133 'opsGate' unused`. BOTH IDENTICAL on a clean checkout of the integration head (same 7 failures in those 3 files, same 1 TS error): no new failure from Q-L25.

## WIRED column
Engine, transport, reconnect, store adapter: UNWIRED in the shell (no import from App/AppShell; Codex-owned; Cloud request Q-L16-2). Rust commands: see Q-L16 STATUS.

## NOT RUN
Playwright, Rust/Tauri build, real backend.
