# Q-L10 STATUS

- Work item: Q-L10 (Phase 4.7 S3/S4 remainder: offline-draft sync engine, typed transport, reconnect detector, TauriDraftStore port; non-visual TS)
- Implementation owner: Claude Local (CLI)
- Responsible agent: Q-L10 implementer agent under the Local lead
- Working branch: local/q-l10-draft-sync
- Start commit: d45d05eee1a8b66104d48b41e4f0be06dae04794 (see "Base correction" below)
- Start time UTC: 2026-12-17
- Status: DELIVERED
- Functional scope: NEW `src/frontend/apps/web/src/desktop/drafts/{syncEngine,draftTransport,reconnect,tauriDraftStore}.ts` + `*.test.ts`. No Rust, Cargo, lib.rs, UI, strings, api-client index.
- Shared-file reservations: `drafts/index.ts` re-export lines only; Q-L5 files `fakeDraftStore.ts`, `syncMachine.ts`, `types.ts` READ-ONLY.

## Base correction (finding)
The start commit d45d05eee does NOT contain the Q-L5 files or the Q-C14 corrections (its message says integrated, the tree has no `desktop/drafts`, no `draft_store.rs`). The corrected files exist on `origin/claude/q-c14-l5-fixes` @ 13a9abcf4 (Q-L5 + M-1..M-4, independently reviewed). I merged exactly that branch (not `local/q-l5-offline-drafts`). One add/add conflict in `Q-C14-NOTES.md` resolved to the integration head's version; a committed dangling `src/frontend/apps/web/node_modules` symlink of that branch was dropped from the index (not part of the work).

## Duplicate check
- `git grep -i "validate-draft\|drafts/eligible-types\|commercial-documents" -- src/frontend/apps/web/src/desktop` : nothing outside the Q-L5 files; those provide only `DraftStore` + `InMemoryDraftStore` + pure `syncMachine` (no transport, no queue loop, no reconnect, no Tauri adapter).
- Follow-ups of Q-C14-NOTES: L-4 and L-5 are inside my boundary (engine-level helpers, state machine untouched); L-6 (Rust case check without lock) is outside (Cloud request).

## Delivered files (all NEW; `index.ts` got 4 re-export lines)
`draftTransport.ts`, `reconnect.ts`, `tauriDraftStore.ts`, `syncEngine.ts` and `*.test.ts` for each, in `src/frontend/apps/web/src/desktop/drafts/`.

## Contract mapping table (status/code -> outcome -> machine state)
Source: contract doc + `OfflineDraftsEndpoints.cs` (validate, eligible) and `CommercialEndpoints.cs` + `CompanyConfigurationEndpoints.Map` (put = online create `POST /api/v1/company/commercial-documents` with the draft id as `idempotencyKey`, or update `PUT .../{documentId}` with `If-Match: "<baseRevision>"`). Also exported as `CONTRACT_MAPPING` and tested (`draftTransport.test.ts`).
| Route | HTTP / code | SyncOutcome | Resulting state (syncMachine) |
|---|---|---|---|
| put | 2xx, `replayed:false` | accepted | done |
| put | 2xx, `replayed:true` | replayed | done |
| put | 2xx unparsable | failed(invalid_response) | pending, attempts+1 |
| put | 400 `invalid_request` (+fields) / `invalid_if_match` | needs_review(code) | needs_review |
| put | 401 | auth_required (engine: interrupted, queue stops) | pending, attempts unchanged |
| put | 403 `forbidden`/`entitlement_denied` | failed(code) | pending, attempts+1, parks at 5 |
| put | 404 | needs_review(code or not_found) | needs_review |
| put | 409 `company_not_selected` | auth_required | as 401 |
| put | 409 `idempotency_key_reused` | key_reused | needs_review (payload immutable; fork or discard) |
| put | 409 `document_not_draft` / other | needs_review(code) | needs_review |
| put | 412 `revision_conflict` (+currentRevision) | conflict | conflict |
| put | 413 | needs_review(payload_too_large) | needs_review |
| put | 428 | needs_review(precondition_required) | needs_review |
| put | 408, 429, 5xx, network | failed(http_<n> / network) | pending, attempts+1, backoff |
| put | 501 | failed(code or http_501) | pending, attempts+1 |
| put | other 4xx | needs_review(http_<n>) | needs_review |
| validate | 200 `ok` / `draft_key_exists` | proceed to put | unchanged (still syncing, then put) |
| validate | 200 other body | failed(invalid_response) | pending, attempts+1 |
| validate | 400 `invalid_request` / `draft_type_not_eligible` / `draft_sources_unsupported` | needs_review(code) | needs_review |
| validate | 403 `forbidden` | failed(forbidden) | pending, attempts+1 |
| validate | 404 `draft_not_found` | needs_review | needs_review |
| validate | 404 bare (route unmapped) | proceed (dry run skipped) | put decides |
| validate | 409 `draft_conflict` (+currentRevision) | conflict | conflict |
| validate | 409 `draft_needs_review` | needs_review | needs_review |
| validate | 409 `draft_license_read_only` | license_read_only | pending, approvalBlocked, parked |
| validate | 401 / 409 `company_not_selected` | auth_required | as put |
| validate | 413, 408/429/5xx/501, network | as put | as put |
| eligible | 200 | types (engine: a docType missing from the list goes to needs_review `draft_type_not_eligible` without a request) | needs_review |
| eligible | 401 / 409 company_not_selected | auth_required | queue stops |
| eligible | other / network / unparsable | unavailable (no client filtering; dry run decides) | none |
Codes `http_<n>`, `network`, `invalid_response`, `client_error`, `payload_too_large` are client-side labels, never sent. `draft_conflict` and 412 `revision_conflict` both map to conflict (server version wins, no auto merge).

## Behaviour
Single-flight drain; draft persisted `syncing` before its request (id = idempotency key, replay never double-submits); bounded exponential backoff (default 2 s base, 60 s cap, injectable jitter) held in memory; parked (5 attempts) never auto-retried (only reconnect, `resume`, user edit); reconnect applied between passes, never to the in-flight draft; session problems stop the queue without consuming attempts; `switchScope` aborts, settles, wipes others; `logout` wipes; `dispose` leaves no timer. L-4: `fork()` reports `serverBaseDropped`; L-5: `edit()` of a rebasable conflict throws `draft_rebase_required` unless `rebaseFirst` or `forgetServerRevision`. L-6 (Rust) is Cloud request Q-L10-3.

## Executed (LOCAL EVIDENCE)
- `npm --prefix src/frontend/apps/web run test -- src/desktop/drafts`: 5 files, 111 tests passed (Q-L5 `drafts.test.ts` 15 + 96 new: transport, reconnect, tauriDraftStore, syncEngine), run 3 times, deterministic (fake timers, fake transport).
- `npm --prefix src/frontend run typecheck`: exit 0, no error lines.

## NOT RUN / NOT VERIFIED
- Playwright, check-qa.js (no UI/strings touched), Rust/cargo, any real Tauri invoke, real server (routes unmapped), real network/abort behaviour of `fetch`, Windows. The Tauri command names and payload shapes are a proposal (Cloud request Q-L10-1); `get` NotFound as `null` or the string `"NotFound"` is an assumption about the Rust wrapper.
- `switchScope` does not start a pass by itself (the caller drains); one engine per store only.
- After a 5xx or network failure a draft stays `maybeDelivered` (machine rule): editing needs `fork` until a definite answer arrives.

## Self-review findings fixed
- A bare 404 of validate (route not yet mapped) parked every draft as needs_review: now treated as route-absent, put decides (test added).
- Tests exposed enqueue followed by drain causing one extra no-op pass (benign, documented in the test).

## Lead verification (after delivery)
* Remote head 7df8ffc94755 equals the delivered HEAD; merges cleanly with the integration head d7e04ea9576c.
* Base finding confirmed by the lead: neither d45d05eee nor d7e04ea9576c contains the Q-L5 files; `claude/q-c14-l5-fixes` is not an ancestor of the integration branch (Cloud request Q-L10-5).
* Merge of the Cloud branch: the Q-C14 content on this branch (`draft_store.rs`, `lib.rs`, `types.ts`, `syncMachine.ts`, `fakeDraftStore.ts`, the Q-C14 review record) is byte-identical to `origin/claude/q-c14-l5-fixes` @ 13a9abcf4 (`git diff` empty): Local made no change to Cloud-authored files. `docs/COORDINATION.md` and `Q-C14-NOTES.md` are identical to the start commit (no edit of the central queue). Deviation noted: the authorized start-source rule speaks of merging the integration source; this Cloud branch was merged because the integration head lacked the declared prerequisite files.
