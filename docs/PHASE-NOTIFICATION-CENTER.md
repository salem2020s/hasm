# HASM Notification, Approval and Document Communication Center (NC)

Status: PLAN (docs only, no code, no migration). Owner approval 2026-12-11 (official Release 1 feature, efficiency directive), recorded as D-576 and register row `OWNER-2026-12-11-NOTIFICATION-CENTER` (`docs/INTEGRATION-STATUS.md`). Base: `origin/main` `fe6b18ec` plus `docs/owner-decisions-2026-12-11` `c4c7528f`.

Roadmap home: **sub-track 3.13-NC of Phase 3.13 (Commercial document framework)**, because 3.13 owns approval/re-approval and links between documents; the security-notice part is delivered by **4.1 S5** (system 0047) and only surfaced here. The 55-phase baseline (`docs/ROADMAP-BASELINE-55.md`) is unchanged: no new phase.

Owner directive (binding): a focused EXTENSION of HASM, not a messaging platform and not a new approval engine. Reuse the existing approval mechanisms, permission model, audit, security notices, database services and frontend components; PostgreSQL only; no new dependency; no external infrastructure; general-purpose chat and external messaging (e-mail, SMS, WhatsApp, webhooks) are DEFERRED; one consolidated batch; backend Claude, frontend Codex; API contracts first.

## 1. Gap analysis (read from `origin/main` on 2026-12-11)

| Area | Exists | Gap for NC |
|---|---|---|
| Company approvals (maker-checker) | Per-source submit/approve/reject routes and `company.*.approve` permissions: journal (`/decision`), commercial documents (staged plan `GET /{id}/approvals`: stage, required, approved, roleId), commercial-accounting drafts, flow-mode drafts, cash vouchers, cash transfers, stock documents, stocktake, negative-stock approvals, imports (`/decisions`), party proposals, fiscal reopen requests (`canApprove` computed server-side), attachment-retention policies/holds; approval policies (`ApprovalPolicyEndpoints`); SoD enforced in each service | No cross-source list "waiting for me"; the user must open each screen. No "my requests" outcome view |
| System approvals | `ApprovalService` over `admin_approval_request` (system 0045, Phase 4.1 S4; MAC, single-use claim, eligibility rule); used only by `Hasm.Admin` | No API listing for eligible administrators (4.1 S4b/S5 scope) |
| Security notices | system 0047 `security_notice` + per-admin read receipt: numeric code, audit-event FK, audience user or all admins, no text, read once, never deleted. Exact SQL authorized (4641a08a...0a55 at `0b1f4394`, branch `feature/4.1-s5-s6-local`); not on main | No user-facing feed until 4.1 S5 merges |
| Audit | Append-only system and company streams, `GET /api/v1/access/audit` | No per-document activity view |
| Per-user state | `UserPreferenceService` (system DB, per user, optional company scope, registry-validated keys, revision ETag, 300-row cap, not audited) | Can hold a "seen" watermark and mute settings without a migration |
| Push channel | NO SignalR server or client anywhere; the JS client would be a new npm dependency | Polling with a cheap ETag summary is the migration- and dependency-free option |
| Documents | Commercial document links, attachments (3.12), report PDF/XLSX export; print templates only on draft branch (company 0075, 3.26) | Stable in-app deep links; print/PDF of business documents waits for 3.26 |
| Operational alerts | `GET /api/v1/company/min-stock/low-stock` | Not surfaced as alerts; recurring-run failure alerts (SRS 12) wait for 3.21 (0073) |

## 2. Scope

IN: (a) approval inbox "waiting for my decision" across company sources and, after 4.1 S5, system approvals for eligible administrators; (b) "my requests" with current state and outcome; (c) in-app security notices (4.1 S5 data); (d) operational alerts derived from existing state (low stock now; later sources register when their phase merges); (e) unread indicator and per-company counts; (f) document communication inside HASM: stable deep link to a document, a read-only activity panel (approval plan and decisions, rejection notes, attachments, audit events of that document), print/PDF through 3.26 when available.

OUT (deferred): chat, mentions, free-text messages between users, comments threads; e-mail, SMS, WhatsApp, webhooks, push to mobile, any outbound channel (D-102 outbound stays unconfigured); new approval engine, new approval rules, delegation/escalation/reminder workflows; per-item dismissal history (needs SQL, optional S8 only).

## 3. Functional requirements

- **FR-NC-1** Inbox lists items in a pending-approval state of an approval source for which the caller currently holds the source's approve permission (and, for staged commercial plans, the stage's role) and is not barred by the source's SoD rule; eligibility is computed by the SOURCE's own server-side predicate, shared with its decide path (not re-implemented).
- **FR-NC-2** Each item shows only the fields the source's own list endpoint already returns to that user (type, number, date, branch, amount where the user may see it, requester, submitted time, stage), plus a deep link.
- **FR-NC-3** Decisions are taken through the EXISTING source endpoints (with their If-Match revision, MFA freshness and refusal codes); NC adds no decision route.
- **FR-NC-4** "My requests": items the caller submitted with current state (pending, approved, rejected, withdrawn/cancelled) and the source's rejection note where one is stored.
- **FR-NC-5** Summary endpoint returns counts per category for the selected company with a strong ETag; the client polls it (default 60 s while the window is visible, on focus and after any own decision); `304` when unchanged.
- **FR-NC-6** Optional cross-company summary: counts only, for companies of active membership the session may access (MFA policy per company honoured), each company bounded by a timeout; a company that fails is reported `unavailable`, never guessed.
- **FR-NC-7** Unread: a per-user, per-company "seen up to" watermark and category mute settings stored as preference keys (`notifications.seen`, `notifications.mute`); mute affects only the indicator, never the inbox list.
- **FR-NC-8** Security notices (after 4.1 S5): the caller's notices and, for identity administrators, the admin-audience notices; text rendered from the numeric code in AR and EN; mark read uses the 0047 read-once rules.
- **FR-NC-9** Operational alerts: low stock from `min-stock/low-stock` for users with that view permission; each later alert source (cheque due 3.19, due dates 3.17, recurring failures 3.21) is a registered adapter added by its own phase.
- **FR-NC-10** Document activity panel for one document: approval plan and decisions, notes, attachments list, and audit events referencing that document, each subject to the permissions of its source.
- **FR-NC-11** Deep links `/<screen>/<id>` re-run authorization on open; an inaccessible or deleted target shows a neutral "not available" message.
- **FR-NC-12** Fully bilingual (AR RTL, EN LTR), keyboard operable, shared components, Web and Tauri identical.

## 4. Security requirements

- **SR-NC-1 Company isolation:** every query runs in the selected company's database through the existing company runtime; the cross-company summary returns counts only and never item data of a non-selected company.
- **SR-NC-2 RBAC:** listing requires the source's view AND approve permission (inbox) or authorship (my requests); no NC permission grants anything a source denies; any new `company.notifications.*` code is added to no preset by default.
- **SR-NC-3 No leakage:** items, counts and notices carry no data the user could not read from the source screen; security notices carry codes and audit ids only (never secrets, codes, contact data); counts are computed after permission filtering.
- **SR-NC-4 No self-approval bypass:** NC never changes maker-checker or SoD; an item submitted by the caller is never offered as decidable; the source re-checks on decision.
- **SR-NC-5 Audit:** decisions are audited by the sources as today; reading lists and setting the watermark are presentation state and are not audited (same policy as preferences); marking a security notice read follows 0047.
- **SR-NC-6 Retention:** NC stores no new business records; derived items live as long as their source; security notices follow 0047 (never deleted) and the 4.6 audit-retention work; no legal retention period is invented.
- **SR-NC-7 Per-user visibility:** the user id always comes from the session (never a parameter); preference rows are per user.
- **SR-NC-8 Fail closed and bounded:** an adapter error excludes that source with a `source_unavailable` marker; page size and polling rate limits use the existing request limits; the emergency account is never offered system approval items (it is never a requester or approver, `ApprovalActor.IsEmergency`).

## 5. Implementation slices (one consolidated batch)

| Slice | Track | Content | SQL |
|---|---|---|---|
| S1 | Claude | `IApprovalInboxSource` adapter contract + inbox/summary/my-requests endpoints (`GET /api/v1/company/inbox`, `/inbox/summary`, `/inbox/my-requests`); adapters for the company sources on main; eligibility predicates extracted from each source's decide path and shared | migration-free |
| S2 | Claude | Preference keys `notifications.seen`, `notifications.mute` (registry entries); unread computation; cross-company counts `GET /api/v1/me/inbox/companies` | migration-free |
| S3 | Claude | Low-stock alert adapter; document activity endpoint `GET /api/v1/company/documents/{kind}/{id}/activity` over existing decisions, attachments and audit | migration-free |
| S4 | Claude (4.1 S5) | Security-notice feed and mark-read in the NC API; system approval inbox for eligible administrators | NEEDS system 0047 (already authorized, on `feature/4.1-s5-s6-local`); integrates only after 4.1 S5 merges in sequence |
| S5 | Codex | Indicator in the application shell + notification panel (shared `Tabs`: Approvals, My requests, Security, Alerts; shared `DataTable`/`Pagination`), polling with ETag | none (frontend) |
| S6 | Codex | Deep links, document activity panel in document screens, optional inline approve/reject calling the existing source endpoints | none (frontend) |
| S7 | Claude | Alert adapters for 3.17 due dates, 3.19 cheques, 3.21 recurring failures, each added in or after its phase merges | inherits that phase's authorized SQL (0069, 0071, 0073); NC adds none |
| S8 (optional, not in core) | Claude | Persisted per-item notifications/dismissal history in the company DB | NEEDS NEW SQL, separate exact-SQL authorization; only if the owner asks (A-3) |

Core = S1, S2, S3, S5, S6 (all migration-free); target one productive day for backend S1-S3 plus local validation; S4 and S7 follow their phases.

### Proposed `docs/COORDINATION.md` rows (lead registers them; this branch does not edit COORDINATION.md)
| Task | Track | State | Base | Branch | Reserved files | Depends on |
|---|---|---|---|---|---|---|
| NC-S1..S3 backend | Claude | ASSIGNED (proposed) | origin/main | `feature/3.13-nc-local` | `src/backend/Hasm.Api/Inbox/**`, `src/backend/Hasm.Infrastructure/Inbox/**`, adapter hooks in each source service, `UserPreferenceRegistry.cs` | none |
| NC-S4 | Claude | BLOCKED on 4.1 S5 read/mark-read service (0047 is on main) | | `feature/4.1-s5-s6-local` | as 4.1 S5 | 0047 integration |
| NC-S5, NC-S6 UI | Codex | ASSIGNED after contract (`api-contract` issue) | | `codex/ui-modernization` (UI-MOD E1-E3) | `src/frontend/**` per UI-MOD | S1 contract published |

## 6. Acceptance criteria and test ids

| AC | Criterion | Tests |
|---|---|---|
| AC-1 | User with approve permission sees a pending journal/commercial/cash/stock item; a user without it does not; the maker never sees own item as decidable | NC-T-01 (PG per adapter), NC-T-02 (SoD), NC-T-03 (staged plan role) |
| AC-2 | Company A user gets no item or count of company B | NC-T-04 (PG, two companies) |
| AC-3 | Inbox fields never exceed the source list fields; amounts hidden where the source hides them | NC-T-05 (contract snapshot per adapter) |
| AC-4 | Deciding from the inbox uses the source endpoint; stale revision gives the source's 412; NC has no decision route | NC-T-06 (route table pin), NC-T-07 |
| AC-5 | Summary ETag stable when nothing changes, changes after submit/decide; 304 path | NC-T-08 |
| AC-6 | Watermark and mute are per user, per company; another user's values unreadable | NC-T-09 (PG) |
| AC-7 | Cross-company counts limited to active memberships and MFA policy; failing company = `unavailable` | NC-T-10 |
| AC-8 | Security notices visible only to their audience; read once; no text in storage | NC-T-11 (with 4.1 S5 tests) |
| AC-9 | Adapter failure excludes the source and marks it, never a 500 for the whole inbox | NC-T-12 |
| AC-10 | Panel, tabs, indicator in AR RTL and EN LTR at 1920x1080, 1366x768, 960x600; keyboard; focus return | NC-UI-01..06 (Vitest + Playwright smoke, screenshots) |
| AC-11 | Deep link to an inaccessible document shows neutral message, no data | NC-T-13, NC-UI-07 |
| AC-12 | Web and Tauri identical (shared frontend, Tauri build check) | NC-UI-08 |

## 7. Dependencies

3.13 S5a approval plan (merged); source services on main; `UserPreferenceService`; 4.1 S5 for S4; 3.17/3.19/3.21 for S7; 3.26 for document print/PDF; UI-MOD batch (issue 741) for S5/S6.

## 8. Risks

- R1 Duplicated eligibility logic drifting from the decide path: mitigated by sharing the predicate (FR-NC-1) and NC-T-01/02.
- R2 Cost of polling and cross-company fan-out: ETag summary, 60 s default, bounded fan-out, counts only.
- R3 Scope creep into chat/workflow: section 2 OUT list; any new workflow goes to the owner.
- R4 Many sources activated later (codes in no preset): adapters return nothing while the source permission is unassigned; correct and expected.
- R5 SignalR expectation: not used because the client library would be a new dependency; polling meets the directive; a push channel can be reconsidered later without API change.

## 9. ASSUMPTIONS FOR OWNER CONFIRMATION
- A-1 In-app only for Release 1; e-mail/SMS/WhatsApp and chat deferred (as directed); "document communication" means deep links, the activity panel and print/PDF, not sending documents outside HASM.
- A-2 Near-real-time by polling (default 60 s) instead of SignalR, to avoid a new client dependency.
- A-3 No per-item dismissal history in Release 1 (watermark only); S8 with its own SQL only on request.
- A-4 No new escalation, reminder or delegation rules; inbox reflects existing approval policies only.

## 10. Implementation record, backend S1-S3 (branch `feature/3.13-nc-local`, migration-free)

- **Contract:** `docs/api-contracts/notification-center.md` (for Codex S5/S6). Routes (all GET, read-only, pinned by `NotificationCenterRouteTests`): `/api/v1/company/inbox`, `/inbox/summary` (strong ETag, 304), `/inbox/my-requests`, `/inbox/alerts`, `/api/v1/company/documents/{docType}/{id}/activity`, `/api/v1/me/inbox/companies`.
- **Shared predicates (FR-NC-1, R1):** `ApprovalEligibility` (Ledger) holds the pure decision rules (creator/submitter SoD, independence, submitter self-approval, open stage, stage role, one decision per approver per revision). The journal, commercial, stock document, stocktake, cash voucher, cash transfer, import (through `DocumentApprovals.RecordAsync`), fiscal reopening, flow-mode, commercial-accounting and retention-policy decide paths now call these functions (same codes, same order; behaviour unchanged), and each source's management service exposes `DecisionRefusalAsync` that runs the decide path's own authorization (same private helpers) plus these rules without writing. `CashApprovalPolicy.CheckAsync` gained a connection overload (the transaction overload delegates to it).
- **Adapters on main:** journal, commercial documents, stock documents, stocktakes, cash vouchers, cash transfers (the two cash sources offer nothing while the D-214 gate is closed), import batches, fiscal reopening requests, flow-mode policy drafts, commercial-accounting mapping drafts, attachment-retention policy drafts. Low-stock alert source. NOT yet adapted (follow-up, same pattern): negative-stock exceptions, tracking reassignments. Party proposals are identity administration (system registry, administrator policy) and go with S4 (security notices, system approvals) after Phase 4.1 S5.
- **Configurable defaults (D-576, engineering, reversible):** scan bound 200 candidates per source and list (`truncated` marker beyond), source time bound 10 s (`unavailable` marker), my-requests window 30 days for decided items, cross-company fan-out at most 50 memberships with parallelism 4, page size default 50 / max 200.
- **Preference keys:** `notificationsSeen` `{seenAtUtc, alertsDigest?}` and `notificationsMute` `{categories[]}`, company-scoped and mandatory; camelCase because the CHECK of system migration 0043 forbids a dot (the plan's `notifications.seen` / `notifications.mute`).
- **Activity attachments:** the attachment module registers only `local_party` and `inventory_item` subjects, so `attachmentsSupported` is false for every document type (reported, not guessed); adding document subject kinds is a later attachment slice.
- **Tests:** unit `NotificationCenterUnitTests` (predicates, unread/mute/digest rules, fail-closed fan-out, preference schemas); API `NotificationCenterRouteTests` (NC-T-06 route pin); PostgreSQL `NotificationCenterTests` (NC-T-01..05, 07..10, 13 over the real API) and the inbox GET routes added to the read-permission matrix's open-to-any-member list (empty result without a grant, no company data).

### 10a. Review NC-S1-S3 (2026-12-11) changes
- **M-1:** one PostgreSQL test per remaining adapter (`NotificationCenterAdapterTests.cs`: commercial, stocktake, cash voucher, cash transfer, fiscal reopen, import, flow-mode, commercial-accounting, retention). Each asserts eligible approver offered, maker never offered, `DecisionRefusalAsync` code equal to the decide path's code for the same caller, and the item fields; the cash tests assert nothing offered and `cash_posting_not_enabled` while the D-214 gate is closed. Writing them found a defect, now fixed: the cash list rows carry no approval record, so an approved voucher or transfer was listed in "my requests" as pending; the caller's own rows are now read in detail (bounded).
- **M-2 (R2 cost bounds):** the eligibility check returns the record it loaded (journal, commercial with open stage, stock document, stocktake), so there is no second detail read per candidate. Stock documents and stocktakes read at most 50 details per status for "my requests". A summary reads permissions once and runs its three categories and the preferences in parallel, so it takes about one source bound (10 s), not three. `/api/v1/me/inbox/companies` has an overall deadline of 15 s; companies not evaluated by then are reported `unavailable`. At most 2 inbox computations per user run at once in a server process; a further request gets the existing `429 too_many_attempts`. Source list pages are capped at 200 rows, so truncation is now judged from the list total. **Residual cost:** a poll still re-reads permissions and performs one permission-checked detail load per pending candidate (at most 200 per source and 13 sources) on every call. There is no cross-request cache, by design: revocations must apply on the next poll. The client must keep the 60 s poll interval and use `If-None-Match`.
- **L-1 (documented, not changed):** "my requests" scans the newest 200 rows of each relevant state for the whole company, then filters by author. In a busy company a user's older decided items can fall outside that window, and the source is then reported `truncated`. A request that moves on after approval (a journal entry approved and then posted, a commercial document approved and then cancelled) leaves "approved" because its state changed. Filtering by author in each source query is a follow-up (it changes the source list queries).
- **L-2..L-4:** the timeout timer is cancelled as soon as a source answers; every eligibility check returns `forbidden` when a refusal carries no code (fail closed); the retention kind uses the `InboxSources.RetentionPolicy` constant, and the `errorCodes.test.ts` exemption is removed.

## 11. Follow-ups record (branch `feature/nc-followups-local`, migration-free, no contract change)

- Batch-5 review Lows fixed: L-1 (`ApproveAsync` doc comments restored in `CashTransferPostingService` and `CashVoucherPostingService`), L-2 (the cash inbox `DecisionRefusalAsync` evaluates `CashApprovalPolicy` with the cash account's CURRENT branch, as `ApproveAsync` does through `RequireValidAsync`; falls back to the stored branch), L-3 (journal and commercial per-row detail reads use `CollectDetailedAsync`, 50-row bound, rejected rows pre-filtered).
- Not implemented (blocked): S4 (system 0047 IS on main with its schema constants and runtime READ privileges, but no service reads or writes security notices: no notice producer, no audience/read-receipt read service, and mark-read needs INSERT on the read-receipt table, which the runtime account does not hold until 4.1 S5; the NC adapter needs that read surface first); S5/S6 are Codex frontend; S7 alert adapters: cheques (3.19, migration 0071 is on main but no cheque list service, permission or endpoint exists to adapt), due dates (3.17) and recurring failures (3.21, 0073 not on main) need their phases' read surfaces first. Open follow-ups (same pattern, not S4/S7): negative-stock exceptions and tracking reassignments adapters.

## 12. Re-verification of S4 and S7 on main c8e69ec0 (branch `feature/nc-s4-s7-local`, documentation only, no code, no contract change)

All three slices stay BLOCKED; nothing was invented. Exact missing pieces:
- **S4 (security-notice feed):** system 0047 is on main, but the only code touching `security_notice` / `security_notice_read` is the schema constants (`SystemSchema.SecurityNotice.cs`) and the runtime privilege catalog (`SystemRuntimePrivileges.cs`, READ only for both tables). Missing: (1) a read service for audience-filtered notices and receipts, (2) the notice-code to AR/EN text catalog, (3) a permission for the admin audience, (4) mark-read, which needs INSERT on the read-receipt table for the runtime role (a privilege change owned by Phase 4.1 S5). No new SQL is needed for reading, but the privilege and service belong to 4.1 S5 (system-registry access from the company-scoped inbox is also a design decision there).
- **S7 cheques (3.19):** migration 0071 and `ChequeRegisterService` are on main, but the service offers only register, transition, `GetAsync(id)` and `TransitionsAsync(id)`: no list/due-soon query, no cheque permission keys and no endpoint. An adapter needs a bounded list-by-due-date read plus a permission, i.e. a 3.19 read slice first.
- **S7 due dates (3.17):** `OpenItemReader.ListAsync` and `AgeingReport` exist in `Hasm.Infrastructure/Receivables` but have no API endpoint, no receivables read permission and no consumer outside the commercial-accounting service; the NC alert adapter must not pick its own permission (SR-NC-3). Needs the 3.17 read permission and surface first.
- 3.21 recurring failures: migration 0073 not on main (unchanged).

## 13. Status update (Batch 8 review L-1, 2026-12-12; documentation only)
Section 12 is historical (state on main c8e69ec0). Since then branch `batch/8-local` adds: the S4 read service `SecurityNoticeService` (audience-filtered notices and receipts, SELECT only, no mark-read, NOT registered in the host); and the S7 read surfaces `ChequeReadService` (3.19, permission `company.cheques.view`, branch scoped) and `ReceivablesReadService` (3.17, permission `company.receivables.view`, inert while no receivable document type is registered), with their GET-only endpoints. Still open: the notice-code text catalog, the admin-audience permission, mark-read (INSERT privilege owned by Phase 4.1 S5), and the NC alert adapters consuming the cheque and receivables read surfaces. **Activation gate (review M-1):** before `SecurityNoticeService` is wired it must load the user through the verified `UserRow.TrustedEmergency(keys)` path (D-575), not the raw identity-administrator and emergency columns. 3.21 recurring failures: unchanged (0073 not on main).
