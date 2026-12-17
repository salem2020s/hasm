# CLEARANCE C4: allocation read panel host in the receivable document editor (DS-17; backlog rank 4)

Status: design clearance by the Cloud design authority, 2026-12-17, REVISION 1, on `feature/batch-1-2-cloud` @ `e79aa9205` (branch `claude/design-clearance-4`). Documentation only; source-level verification (file reads, `grep`); no browser, build, test or PostgreSQL run. Base design: `docs/strategy/design/specs/DS-17-ALLOCATION-PANEL-HOST.md` (independently reviewed, `docs/review-records/ds17-allocation-panel-host-review-2026-12-15.md`, final verdict approve as a functional/documentation review, NOT a design-fidelity approval). This clearance does not redesign DS-17: it (1) re-verifies every fact DS-17 relies on against today's tree, (2) resolves the open questions that Cloud can resolve and names the ones it cannot, (3) fixes exactly what Local may start now and what stays blocked and why. Labels per `DS-00` section 7: CONTRACT-DERIVED for fields and states; BASELINE-DERIVED for tab placement and sizes (the existing `Tabs`, `DataTable`, `RecordHead` pattern of `CommercialDocuments.tsx`); everything layout-specific stays `derived, needs fidelity review` because NO approved Codex screen-level design exists for an allocation panel (`DESIGN-GAP-INVENTORY.md` section 1; DS-17 header). G1 stays OPEN. `proposal` items are Cloud choices, never approvals.

Ownership (owner transition of 2026-12-17): Cloud writes no code; Local implements from the design; Cloud reviews and verifies fidelity.

## 0. Register record (read first)
* `docs/COORDINATION.md` row `UI-MOD-BATCH-1` reserves `src/frontend/**`, `packages/ui/**`, `messages*.ts`, `App.tsx` and shared hot files to `codex/ui-modernization`; rows `RM-7c-6` (PR #692, semantic field roles of `CommercialDocuments.tsx`, state OPEN, unmerged as of the register text read) and `RM-7c-7` (G4 first-row visibility at 960x600) reserve `CommercialDocuments.tsx`. A clearance cannot override a reservation. Therefore the host mount (an edit of `CommercialDocuments.tsx`) is HELD twice over: by those rows and, independently, by the ship gate of section 3 (decision D-1).
* RELEASED to Local now (new Local-owned files only): section 6 WP-C4-1 and WP-C4-2 (new files under `packages/api-client/src/lw/**` and `pages/Lw26/allocation-panel/**`; no existing reserved file edited). Edits of existing files, the catalog merge and everything in section 6 WP-C4-4/5 are HELD.
* This clearance does not touch `docs/COORDINATION.md`; proposed tracker rows are in `DESIGN-CLEARANCE-BACKLOG.md` section F.

## 1. What data exists today (verified; the honest basis of this clearance)
| Fact | Evidence | Meaning for the panel |
|---|---|---|
| The three read routes are MAPPED: `GET /api/v1/company/receivables/documents/{documentId}/allocations`, `.../allocations/{id}`, `.../allocation-suggestion`. | `AllocationReadEndpoints.cs` lines 34-36; `allocation-read.md` status line (`Program.cs:204`) | A request can be made. |
| Production composes `NoAllocatableDocumentTypes` (empty allow-list); the suggestion answers `allocatableTypes: "none"`. | `AllocationService.cs` 51-62; `AllocationReadEndpoints.cs:12-18`; `AllocationReadManagementService.cs:90` | No document type is allocatable. |
| NO allocation write route is mapped; the contract is "UNMAPPED, gate CLOSED"; the gate answers `501 allocation_writes_not_enabled`; approval is denied to everyone in production (`403 allocation_approval_not_authorized`). | `docs/api-contracts/lw-allocation-writes.md` | No allocation record can be created in production. |
| Therefore the list route can only return `allocations: []` for any readable document. The panel is DATA-LESS: today it can render only loading, empty, denied, error and gated states, never a row. | consequence of the three rows above | A mounted tab would be permanently empty. |
| The read permission is `company.receivables.view` (BRANCH, in NO preset role). The route does not use `company.allocations.view`, which exists in the catalog only (BRANCH, PRIVILEGED until the owner reconciles Q-AR-002, in no preset, used by no route). | `AllocationReadManagementService.cs:40,43`; `PermissionCatalog.cs` 212-216, line 435 | Few or no users could even open the tab. A permission swap is a backend/owner matter and changes no UI (the server decides). |
| The unrouted page exists: `pages/Lw26/allocation-panel/AllocationPanelPage.tsx` (a `ReportScreen` with a free `documentId` filter; columns createdAt, direction, sourceKind, source, target, amount, remaining, reason; notice `lwb1.alloc.partial`). It is not registered by C1 (C1 row 20: deliberately NOT registered; DS-17 decision 1). | C1 table row 20; `screenRegistry.tsx` empty | It stays unrouted; nothing to retire. |
| The editor tabs today are `lines`, `links`, `history` (`commdoc.tab.*`), `history` uses `DocumentActivity ... active={tab === "history"}`, the lazy-activation precedent DS-17 cites. | `CommercialDocuments.tsx` 366, 406, 410, 413 | DS-17 order `lines, links, allocations, history` is implementable by one array entry (later, HELD). |
| Catalog: `messages.lwb1.alloc.ts` has title, description, documentId, createdAtUtc, direction (+ receivable/payable), sourceKind (+ values), source, target, amount, remaining, reason, partial. It has NO key for the tab, count, refresh, empty, not-available, gated, record `kind` values, `state` values or detail. | file read | Section 5 drafts the missing keys. |
| Counterpart, party and actor are ids in the contract. The N-4 lookup (C3) resolves commercial `document` ids and `party` ids to labels; it has no kind for cash vouchers or users. | `entity-lookup.md`; C3 F-3 | Partial resolution of DS-17 OQ-5, section 3 D-6. |

## 2. What this clearance authorizes, and what it cannot
CAN authorize (and does, section 6): the non-visual layer (typed adapters for the two reads, the pure helpers and reducers, the bilingual catalog drafts) as Local-startable work; the design conditions under which the tab may later be mounted; the resolved decisions D-1..D-8 below; the acceptance criteria and evidence.
CANNOT authorize, by its own terms:
* Mounting the tab (edit of `CommercialDocuments.tsx`, route, menu, registry): HELD by the register (section 0) and by the ship gate (D-1). No later reading of this document mounts it.
* The visual `AllocationPanel` component as a finished, review-ready screen. DS-17 section 9 conditions even the standalone, unmounted component on "a recorded fidelity approval of this spec"; a spec author (this document) cannot approve its own spec, and DS-17's own review is functional-only. The condition stays: ONE independent Opus fidelity review of DS-17 plus this clearance, recorded in `docs/review-records/`, requested by the lead. Until it exists the visual component is not started (WP-C4-3 is blocked on it).
* Any allocation write, suggestion block, approve/un-allocate control, or Apply (D-214, DS-17 decision 6, acceptance H8).
* Any change of accounting meaning: which document types are receivable (OQ-1) is an approved-basis classification (`AllocationService.cs` 47-51: registrable "only once they exist (3.16 S1, 3.15 S6) and their recognition policy is approved"). It is not a design decision and not Cloud's.
* Closing G1: that needs production screenshots and the independent review of DS-00 section 7.
There is no new owner decision introduced by this clearance. The activations it depends on (D-214 allocation write gates, the allocatable-type registration with its approved basis, the receivables view grant in a preset) are already owner-reserved and tracked; this document only states the order.

## 3. Decisions (each open question of DS-17 section 7 answered or explicitly left open)
| Id | DS-17 item | Decision | Basis |
|---|---|---|---|
| D-1 | OQ-9 (ship a data-less tab?) | NO. The tab is not mounted until ALL ship-gate conditions hold: G-A the allocatable document types are registered with an approved basis (OQ-1 answered by the owner/accounting authority); G-B an allocation write path exists and is enabled (so records can exist); G-C a role or grant that carries `company.receivables.view` (or its approved successor) exists in a preset or is granted by an administrator for real users; G-D the server can tell the client whether a saved document is allocatable (D-4); G-E the register reservations of `CommercialDocuments.tsx` are released; G-F the independent fidelity review of section 2 exists. Cloud records the gate state in the backlog; when all hold, an addendum to this clearance releases WP-C4-5. | Mounting earlier gives permission-holders an always-empty tab with no explanation (DS-17 OQ-9, review M3); the tab visibility rule of DS-17 decision 3 needs G-D. |
| D-2 | OQ-B1 / decision 1 host | Keep DS-17's proposal: a tab of the commercial document editor, order `lines`, `links`, `allocations`, `history`, only for a saved document (`doc` loaded, not `mode: "new"`); no interim standalone route. Still a PROPOSAL until G-A answers which editor families host it; if the answer includes a document family not edited in `CommercialDocuments.tsx`, this clearance is amended, not silently extended. | DS-17 decision 1; PAGE-PATTERNS PP-9a row 6a |
| D-3 | OQ-1 fallback ("show for every saved document the caller may read") | REJECTED as a shipping rule. It would put an Allocations tab on documents that can never be allocated (orders, deliveries, notes). The fallback is allowed only inside a development-only test composition, never shipped. | accounting: classification is not Cloud's to widen; `AllocationService.cs` 47-51 |
| D-4 | OQ-6 | CONTRACT REQUEST R-C4-1 (Cloud backend; none invented): the document-scoped read (or the document's own read model) states whether the document is allocatable (a boolean or `allocatableTypes`-style field), so the client never infers it from the document type name. The tab is shown only when it says true (visibility rule of DS-17 decision 3). Until served the tab is not mounted (consistent with D-1). | no source lists the types; hidden-by-type rule needs a server answer |
| D-5 | OQ-2, OQ-4 (wording) | OQ-4: REUSE the existing key `lwb1.alloc.partial` ("Partial scope: only allocations of branches you may view are shown." / «النطاق جزئي: تظهر فقط التخصيصات الخاصة بالفروع التي تملك صلاحية عرضها.») for the banner; the contract gives no hidden count and none is shown. OQ-2: the value vocabularies are drafted in section 5 as `proposal`; each new Arabic term is added to `docs/QA/GLOSSARY.md` with its source, and an independent editorial review is required before merge (CLAUDE.md: educational/assistance wording needs independent review; no human sign-off is claimed). | `lwb1.alloc.*` existing keys; GLOSSARY rule "add a term only with its source" |
| D-6 | OQ-5 (ids) | Counterpart: for a counterpart that is a COMMERCIAL document, resolve the label with the C3 labels route (kind `document`, one call per rendered page, at most 100 ids); a cash voucher counterpart (`voucherId`) has no lookup kind: shown as the id in `bdi dir="ltr"`; actor (`actorId`): no user lookup kind exists: id in `bdi dir="ltr"` (CONTRACT REQUEST R-C4-2: a user/actor label, optional). A hidden or unknown document id renders `lwb1.entity.unresolved` (hidden equals unknown), never the id. This is the only place where an id stays visible: both kinds are unsupported by the lookup, per C3 rule R-3. | `entity-lookup.md`; C3 section 4 and 5.4 |
| D-7 | OQ-10 (state in list) | Accept the detail-only state (DS-17 section 3) now; adding `state` to the list records is an OPTIONAL contract request R-C4-3 (Cloud backend). The panel renders no state column and issues exactly one detail call per opened row (H7). | `allocation-read.md` list record has no state |
| D-8 | OQ-3, OQ-7, OQ-8 | Unchanged and OPEN: the suggestion block needs an unverified caller input `sourceOpenAmount` (no UI supplies it; not designed); the cash-voucher host is not designed; the permission swap to `company.allocations.view` is a Cloud/owner matter and changes no UI. | DS-17 section 7 |
D-1 is the Cloud decision DS-17 left open ("Cloud/owner decide WHEN"). It does not require the owner because it only orders already-owner-reserved activations; the owner is involved in G-A, G-B and G-C themselves, as before.

## 4. Layout, states and interaction
Unchanged from DS-17 and not restated: section 1 decisions 2 to 6 (order, visibility rule when shipped, lazy loading with `active` pattern, no dirty/invalid, no write), section 2 (status line, `partialScope` Banner, `DataTable` compact with `responsiveRows`, row detail inline, columns, server order, `Pagination` over the fetched array only above 25 rows), section 3 (inline detail from the single `GET .../allocations/{id}`), section 4 (states: loading, empty, partialScope, 401/400/404/409/5xx, denied, stale, gated; the gated text is shown if the route ever answers 501), section 5 (accessibility, RTL/LTR, one implementation). Sizes: the tab body uses the editor width of `DS-00` section 1 (1738 / 1412 px at 1920, 1184 / 858 at 1366, 778 / 578 at 960); width policy is the editor's, no new rule; first allocation row and the sticky bar visible at 960x600 (`minEditorHeight` 440 px); the scrolling region is named and `tabindex="0"`. Tabs rule: the panel adds one `Tabs` panel to an editor that already has tabs; no nested tabs; record identity (`RecordHead`) and the sticky Save/Cancel bar stay visible; switching to the tab never saves, discards or resets input (DS-17 H3).
Additions of this clearance (only where DS-17 left a gap, all `proposal`): (a) the counterpart cell uses D-6; (b) the money in `amount`, `remaining` is shown from the server string with no parsing or summing (DS-00 section 3); (c) amounts sit in `bdi dir="ltr"` with the currency code, end-aligned; (d) while the data-less condition holds, the empty text is the generic `lwb1.alloc.empty`; no "this document can never be allocated" message is invented (D-4 would supply it).

## 5. Strings (bilingual DRAFT; AR drafted against `docs/QA/GLOSSARY.md` and the existing `lwb1.alloc.*` vocabulary: «مدينون/دائنون» for receivable/payable, «التخصيصات»; `check-qa.js` has NOT been run on these; Local runs it and `messagesUnique.test`; the NEW Arabic terms marked * need a glossary entry with source and an independent editorial review before merge)
Existing and reused unchanged: `lwb1.alloc.title|description|documentId|createdAtUtc|direction|direction.*|sourceKind|sourceKind.*|source|target|amount|remaining|reason|partial`, `lwb1.entity.unresolved` (C3 key; exists only on `local/LW-V3` until C3 WP-C3-4 lands: sequence C3 WP-C3-4 before any use).
New (family `lwb1.alloc.*`, in `messages.lwb1.alloc.ts`, Local-owned file; HELD edit if existing, see section 0):
| key | AR | EN |
|---|---|---|
| `lwb1.alloc.tab` | التخصيصات | Allocations |
| `lwb1.alloc.count` | عدد التخصيصات النشطة: {n} | Active allocations: {n} |
| `lwb1.alloc.refresh` | تحديث | Refresh |
| `lwb1.alloc.empty` | لا توجد تخصيصات نشطة لهذا المستند. | No active allocations for this document. |
| `lwb1.alloc.notAvailable` | التخصيص غير متاح. | Allocation not available. |
| `lwb1.alloc.gated` | عرض التخصيصات غير متاح حالياً. | Allocation view is not available. |
| `lwb1.alloc.counterpart` | المقابل | Counterpart |
| `lwb1.alloc.actor` | المستخدم المنفِّذ* | Actor |
| `lwb1.alloc.kind` | نوع السجل | Record kind |
| `lwb1.alloc.kind.request` | طلب تخصيص* | Allocation request |
| `lwb1.alloc.kind.approval` | اعتماد تخصيص* | Allocation approval |
| `lwb1.alloc.kind.unallocation_request` | طلب إلغاء تخصيص* | Un-allocation request |
| `lwb1.alloc.kind.unallocation_approval` | اعتماد إلغاء تخصيص* | Un-allocation approval |
| `lwb1.alloc.detail.title` | تفاصيل التخصيص {id} | Allocation details {id} |
| `lwb1.alloc.detail.close` | إغلاق | Close |
| `lwb1.alloc.detail.state` | الحالة | State |
| `lwb1.alloc.state.requested` | مطلوب* | Requested |
| `lwb1.alloc.state.active` | نشط* | Active |
| `lwb1.alloc.state.partially_unallocated` | أُلغي تخصيصه جزئياً* | Partially un-allocated |
| `lwb1.alloc.state.unallocated` | أُلغي تخصيصه* | Un-allocated |
| `lwb1.alloc.error.not_found` | غير متاح. | Not available. |
| `lwb1.alloc.error.forbidden` | ليست لديك صلاحية لعرض التخصيصات. | You do not have permission to view allocations. |
| `lwb1.alloc.error.validation_failed` | طلب غير صالح. | The request is not valid. |
| `lwb1.alloc.error.allocation_voucher_party_missing` | السند النقدي بلا طرف مرتبط؛ تعذّر عرض التخصيص. | The cash voucher has no linked party; the allocation cannot be shown. |
| `lwb1.alloc.stale` | تغيّر المستند؛ حدّث لعرض أحدث التخصيصات. | The document changed; refresh to see the latest allocations. |
Forbidden by DS-17 acceptance H8: any label or accessible name equal to or meaning allocate, request, approve, un-allocate, apply; the key names above that mention "request/approval" label RECORD KINDS in a read-only table cell, never a control.

## 6. Local work packages (ordered; Local implements, Cloud reviews)
| WP | Content | State | Starts |
|---|---|---|---|
| WP-C4-1 | api-client: typed adapters for the two reads (`documentAllocations(documentId)`, `allocationDetail(id)`) in a NEW file `packages/api-client/src/lw/allocationRead.ts` (+ test, export through `lw/index.ts`): amounts stay strings; `partialScope`, 400/403/404/409 mapped to the DS-17 states; the `allocation-suggestion` route is NOT wrapped (OQ-3) | RELEASED | NOW |
| WP-C4-2 | New files in `pages/Lw26/allocation-panel/`: pure helpers with unit tests: `counterpartOf(record, documentId)` (DS-17 section 2 rule), the state/visibility reducers (H1, H5, H6, H8 as logic tests), `canShowAllocationsTab({ saved, allocatable, canView })`; no JSX | RELEASED | NOW |
| WP-C4-3 | The visual `AllocationPanel({ documentId, active, transport, can })` component (standalone, unmounted, mock transport, AR and EN) | BLOCKED: needs the recorded independent fidelity review of section 2 (G-F) | after G-F |
| WP-C4-4 | Catalog: the keys of section 5 in `messages.lwb1.alloc.ts`, glossary entries with sources, editorial review; sequenced AFTER C3 WP-C3-4 and with the C1 WP-C1-1 catalog merge so the shell catalog contains them before any mounted use | HELD (existing file, shared catalog merge) | with WP-C1-1 |
| WP-C4-5 | Host mount: tab `allocations` in `CommercialDocuments.tsx`, geometry and visual tests, screenshots | HELD: ship gate G-A..G-F (D-1) and register reservations | only after an addendum to this clearance |
Cloud actions (no code): record the gate state in the backlog; request the G-F fidelity review; deliver R-C4-1 when the server side is scheduled; keep `Lw26/allocation-panel` free-id page unrouted.

## 7. Acceptance criteria (measurable; plus `DS-00` A1-A11 and DS-17 H1-H10)
Not yet applicable to a screen (nothing is mounted). For the released packages: (1) adapters: exact-decimal strings round-trip unchanged (fixtures `0.1`, `0.2`, `0.123456`; a test fails if a `Number` conversion occurs), 400/403/404/409/5xx mapped to the section 4 states, no write method and no `POST|PUT|DELETE` in the file (grep test), the suggestion route is not wrapped; (2) helpers: `counterpartOf` for target-equals-open-document and source cases, the visibility function returns false for an unsaved document, a non-allocatable document and a caller without the permission, and true only when all three hold; (3) no file outside the released set is changed (diff test or review statement); (4) `check-qa.js`, typecheck, existing tests green, no expected count lowered. For the later mount (WP-C4-3/5) DS-17 section 8 H1-H10 apply unchanged, plus: G1 the ship gate function is covered by a test (tab absent for every combination except all-true); G2 at 960x600 the editor's own first line row and sticky bar visibility (RM-7c-7) is not worsened (the tab adds no height outside its own region); G3 screenshots in both locales at 1920x1080, 1366x768, 960x600, tool states `closed` and `calc+learning+info`, side by side with the nearest analogue (`commercial-lines` History/Links tab production evidence), opened and inspected.

## 8. Evidence Local must attach
Traceability (requirement/criterion to test name), the list of files changed with a statement that only released files were touched, counts (executed/passed/skipped), layers reported separately (source, browser mock, real backend, native Windows/Tauri: NOT VERIFIED without native evidence), a real-backend smoke showing the empty answer `allocations: []` for a readable document and the `403` for a caller without the permission (NOT RUN is reported as NOT RUN), and any deviation as a deviation (a documented deviation is not an accepted deviation).

## 9. Requests and open items
| Id | To | Item |
|---|---|---|
| R-C4-1 | Cloud backend | Server-stated allocatability of a document (D-4), needed by G-D |
| R-C4-2 | Cloud backend (optional) | Actor/user label (no lookup kind exists) |
| R-C4-3 | Cloud backend (optional) | `state` in the list records (OQ-10) |
| G-A, G-B, G-C | existing owner-reserved activations | allocatable-type registration with approved basis; allocation write path (D-214 gates); preset or grant for the receivables view |
| G-F | lead | one independent Opus fidelity review of DS-17 and this clearance |
No NEW owner decision. NOT VERIFIED: the state of PR #692 beyond the register text, any implementation, screenshots, geometry, native Windows/Tauri, the editorial quality of the Arabic drafts (starred terms), the exact set of editor families G-A will name.

## 10. Design-basis labels per element
Tab placement, order and the saved-document rule: PROPOSAL pending G-A (DS-17 decision 1). Columns, states and refusal codes: CONTRACT-DERIVED. Sizes and `responsiveRows`: BASELINE-DERIVED. Inline detail, 25-row pagination threshold, counterpart label rule (D-6), ship gate (D-1) and every draft string: `proposal` / `derived, needs fidelity review`.
