# Phase 4.7: Desktop offline drafts - EXECUTION PLAN (docs only)

Status: plan, 2026-12-11. Class: **Medium**. ROADMAP 4.7: prerequisite 3.17, migration none. The Tauri/React client UI belongs to the Codex track (D-461); this plan fixes the backend contracts and sync/conflict rules. Routine choices are D-048 defaults.

## Sources (scope)
* SRS 19.6 (drafts and related documents never lost on licence expiry or loss of connection); SRS 19 rule 1 (company DB is the source of truth), rule 2 (idempotent single effect per business event), rule 5 (no approval bypass).
* ARCHITECTURE 11 / D-040: when the company network is unreachable a device client may keep SECURE LOCAL DRAFTS; validation, approval and posting are re-done on the server after reconnect; no stock or ledger write offline; no multi-master replication in Release 1.
* ROADMAP deliverables: secure local draft storage in the Tauri client, resubmission with server revalidation, no offline posting. Acceptance: no ledger or stock effect without the server. Tests: desktop adapter tests and shared interaction tests.
* CLAUDE.md shared frontend rule: one React implementation for Web and Tauri; platform adapters only for secure storage/OS integration, small and isolated; no platform feature gap. Offline drafts are therefore a desktop-only capability only because the Web has no equivalent secure store; behaviour of the draft form is shared.
Not in scope: offline posting, offline approval, offline reads of ledgers/reports, replication, mobile.

## D-048 technical defaults
* Draft eligibility: only document types that already have a server draft state and a create endpoint with an idempotency key (commercial documents per 3.13, vouchers, journal drafts where the server has a draft state). Eligibility is a server-published list, not hard-coded in the client.
* Local store: encrypted at rest with a key held in the OS credential store (Windows DPAPI/Credential Manager via the Tauri adapter); store scoped to (server identity, company, user); wiped on logout/user switch on request and when the account is disabled upon next contact; no passwords, tokens or licence data in the store.
* Resubmission: the client sends the draft with a client-generated idempotency key and the base data revisions it was edited against; the SERVER re-validates everything (periods, permissions, master data, prices, currency rules, Trial/licence limits) exactly as for an online create; the client never sends computed accounting values as authoritative.
* Conflict rules (no automatic merge of business data): (1) master data referenced by the draft was deleted/disabled/changed in an incompatible way: draft is created as server draft flagged `needs_review` or refused with field-level codes, user fixes and resubmits; (2) duplicate resubmission (same idempotency key) returns the original (replayed); (3) draft numbering: no official number offline, the number is assigned by the server at approval; (4) a draft edited both offline and on the server: server version wins; the offline copy is kept as a conflict copy the user can compare/discard; (5) expired licence/Trial limit: drafts are accepted as drafts (SRS 19.6) but cannot be approved.
* Retention: unsynced drafts are kept until the user submits or discards; a visible count of pending drafts; no silent deletion.

## Slices
| Slice | Content | Class | Migration | Starts now? |
|---|---|---|---|---|
| S0 | Contract design: eligible-type list endpoint, revision/base-version fields, idempotent draft create/update semantics, refusal and conflict codes, threat model | Medium (docs) | none | YES |
| S1 | Backend: verify and, where missing, add idempotent draft create/update for eligible types; ensure drafts never touch stock/ledger/counters (invariant tests) | Medium (accounting boundary tests) | none expected; if a revision column is missing it is a company migration, Class B, allocated in INTEGRATION-STATUS | YES for tests/audit of existing endpoints |
| S2 | Server-side revalidation endpoint/dry-run (`validate-draft`, no persistence) so the client can show conflicts before submitting | Medium | none | after S0 |
| S3 | Tauri adapter: secure store interface (`DraftStore`: put/get/list/delete, key from OS store), in-memory fake for Web/tests; Rust command surface minimal | Medium | none | Codex track; after S0 contract |
| S4 | Shared React logic: draft queue, sync state machine (pending, syncing, conflict, needs_review, done), reconnect detection, shared interaction tests AR/EN | Medium | none | Codex track, after S2/S3 |
| S5 | Evidence: invariant tests (offline draft path creates no ledger/stock row; replay safe; cross-company/user isolation), Tauri build check, parity audit, independent review | Medium | none | last |

## Dependencies
3.17 (roadmap): commercial and cash document draft states settle there; S0/S1 can start now on the types that are already merged. 4.2 for the licence-expired rule (draft accepted, approval refused) is only a test case, not a blocker. Codex coordination row in `docs/COORDINATION.md` required before S3/S4 (reserved files: `src-tauri/`, shared draft components).

## Security considerations
Local data theft (encryption at rest, key in OS store, no plaintext spill to temp/crash dumps); stale credentials (drafts do not carry tokens; resubmission requires a current authenticated session and fresh permission check); tampered local drafts (server re-validates everything; ignores client-computed totals, numbers, statuses, company ids); cross-user/company leakage on shared PCs; replay/duplicate submission; drafts must never bypass approvals, period locks, maker-checker or Trial limits; no raw SQL or DB access from the client (ARCHITECTURE: UI only).

## Completion criteria
ROADMAP: desktop adapter tests and shared interaction tests (AR RTL and EN LTR); backend tests proving offline-path drafts leave no ledger entry, stock movement or Trial count; idempotent replay; conflict codes; typecheck, production build, Tauri compilation check, whole Playwright smoke suite and `tools/verify/check-qa.js` for the UI slices; independent review (Sonnet; the adapter slice gets a security-focused review); screenshots both locales at three sizes for UI slices; exact-head CI.

## API contract for Codex (frontend)
`GET /drafts/eligible-types`; idempotent `POST/PUT` per document type with `Idempotency-Key` and `baseRevision`; `POST /drafts/validate` (dry run) returning field-level codes; conflict codes `draft_conflict`, `draft_needs_review`, `draft_license_read_only`; bilingual message keys. Codex owns UI (pending-drafts indicator, conflict resolution view, offline banner) and the adapter wiring; the Rust surface stays minimal.

## Owner questions (owner-reserved only)
* **4.7-Q1 Which document types may be drafted offline in Release 1** (business scope; default: only types whose online draft state already exists, excluding anything touching approvals by another role).
* **4.7-Q2 Retention/wipe policy for unsynced local drafts on a lost or shared device** (data-protection policy; default: kept until submitted or discarded, remote wipe not offered in Release 1).
All other items are D-048 defaults.
