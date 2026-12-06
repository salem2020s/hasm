# HASM - Workspace and contextual assistance plan (W1-W4)

Status: **PLAN (initial report) for the owner-approved direction of 2026-11-30** (register `OWNER-2026-11-30-WORKSPACE-LEARNING`; decision D-285). Nothing here is implemented. It adds no accounting rule, valuation or reporting policy, and it does not renumber any roadmap phase. Read against `origin/main` = `10c884ea` (merge of #307) on 2026-11-30; open PRs at the time: #308 (QA-09/10/11, D-284), #301 (3.15 S1, company 0046), #288 (Windows smoke).

Labels W1-W4 and slice ids `W1-S1`... are organisational labels for this workstream only. Always write them with the `W<n>-S<m>` form or the word "Workspace", because bare `W1`/`W2` already appear in the repository as review-finding ids (PR 223 records) and warehouse names in costing examples.

## 0. Excluded scope (permanent, owner decision)
Excluded and never planned: HASM Academy, courses, curricula, lessons as a separate product, exams or quizzes, learner progress tracking, student or instructor management, certifications, a Training Sandbox, training companies, simulations, separate educational databases, and any learning-management functionality. There are **no W5 or W6 phases**. Verified on `origin/main`: no mention of W5/W6, Academy, Sandbox (as a product), Learning Mode or walkthroughs in `docs/ROADMAP.md`, `docs/INTEGRATION-STATUS.md`, `docs/DECISIONS.md` or any other doc (the only hits for `W1`/`W2` are review-finding ids and warehouse examples; "sandbox" appears only as the agent execution environment). No task, table, migration, route, permission or phase may be created for the excluded items; a request that drifts into them is refused as out of scope.

## 1. Reusable existing components (on `main` unless stated)
| Component | Where | Reuse in W1-W4 |
|---|---|---|
| `AppShell` (direction-aware grid, inline-start sidebar, narrow off-canvas drawer with focus trap/inert, `NARROW_QUERY` 48rem) | `packages/ui/src/AppShell.tsx` | Extended into the workspace layout (new optional regions); keep the drawer and RTL logic unchanged |
| `CascadingMenu` (vertical; groups expand on hover for mouse users, a destination opens only by click or Enter, keyboard and touch open by click/arrow, as required by D-027, SRS 13 and `docs/PHASE-UI-1.md`; PR 308 renders it as an inline accordion that keeps hover expansion) | `packages/ui/src/CascadingMenu.tsx` | Primary navigation, unchanged by W1 (hover expansion kept); View menu entries reuse its menu item semantics; favorites reuse the route/permission model |
| `Tabs` (shared; switching never saves/discards) | `packages/ui/src/Tabs.tsx` | Secondary region tabs (Learning / Information) |
| `Combobox` (windowed, debounced, normalized AR/EN search), `SearchPicker` (paged server search), `searchNormalize` | `packages/ui/src` | Searchable selection everywhere (QA-08 rollout list in `docs/QA-08-COMBOBOX.md`), glossary/feature search, favorites picker |
| `reportComponents` (`ReportShell`, `ReportHeader`, `CollapsibleFilters`, `HideEmptyToggle`, `ReportTable`, `Amount`, `AmountCell`, `ReportFormatProvider`) | `apps/web/src/reportComponents.tsx` | Base for compact/collapsible filters and optional columns on journal, GL, TB, statements |
| `components.tsx` (`PageHeader`, `Card`, `Banner`, `Field`, `ConfirmDialog`, `errorText`) and UI-1 visual components (`ResponsiveTable`, `MetricCard`, `DashboardCard`, `QuickActionCard`, `EmptyState`) | `apps/web/src` | Information Panel sections, widgets, status messages |
| `useDisplayFormat` / `format.ts` (company date format, numerals, time zone; cached) | `apps/web/src` | Status bar, panels, widgets, calculator display |
| Exact decimal helpers (`isDecimal`, `addDecimal`, `compareDecimal`, `toLatinDigits`; BigInt, never float) and `amountInput.ts`/`numberInput.ts` (QA-03 locale-aware input) | `apps/web/src/ledgerCommon.tsx` etc. | Calculator (exact), journal panel totals of the open draft only |
| i18n: `I18nProvider`, `useI18n` (`t`, `tp` CLDR plurals), catalogs `messages*.ts` (about 25 module files) | `packages/ui/src/i18n.tsx`, `apps/web/src/messages*.ts` | All new UI strings; Learning content uses its OWN structured content files (section 2.4), not the UI catalog |
| `auth.tsx` (`can`, `canAny`, `canOnBranch`, roles; company name; permissions from `/api/v1/access/me`) | `apps/web/src/auth.tsx` | Permission-aware panels, links, widgets, favorites; presets never touch it |
| Route table with permission gating (`ROUTES` in `App.tsx`; paths are stable) and hash router with navigation blocker | `apps/web/src/App.tsx`, `router.ts` | Stable page ids (route path -> page id), favorites/recents, Learning keying |
| Unsaved-changes safeguard (`UnsavedProvider`, `useReportUnsaved`; survives language switch and re-authentication) | `apps/web/src/unsaved.tsx` | Layout changes, Focus Mode and panel toggles must never unmount the main page content |
| `platform.ts` (`isTauri`); Tauri 2 shell (`src/desktop/src-tauri`, min width 960 px) | | No platform-specific workspace code expected; both clients run the same build |
| Backend reads already available: `/api/v1/health` (version), `/api/v1/health/ready` (anonymous, cached, single-flight; PR 299), `/api/v1/company/entitlements` (edition), `/api/v1/access/me` (grants), company settings and currencies, fiscal years/periods, journal list/get, `/company/reports/{trial-balance,general-ledger,reconciliation,period}`, `/company/statements/*`, inventory items/units/groups, stock balances, commercial documents and approvals | `src/backend/Hasm.Api` | Status bar, Information Panel, widgets: only through these authorized services |

**User-preference situation (precise).** There is **no server-side user-preference store** today: no table in `Hasm_System` or in company databases, no `/me/preferences` API. The users table (system migration 0003) has identity columns only. The interface language is stored only in the browser/WebView `localStorage` key `hasm.locale` (`packages/ui/src/i18n.tsx`; `auth.tsx` states it is the only value written to browser storage, and `e2e/parity.spec.ts` asserts no token/sensitive value in storage). The company default language is a company setting (`Settings.DefaultLanguage`, company configuration API, audited), which by design does not change any user's interface language. `docs/PROPOSAL-DEFAULT-COMPANY.md` already concluded that a per-user server table is needed (its Option B, a system-database table) and is still awaiting owner approval. The owner's 2026-11-30 decision (OWNER-2026-11-30-MANUAL-QA) requires a per-user language, which the device-local key does not fully satisfy (not per user, not across devices or Web vs Desktop). So the "existing secure user-preference architecture" does not exist; section 2.2 proposes it.

## 2. Required architectural changes
### 2.1 Workspace layout (frontend, `packages/ui`)
* `WorkspaceLayout` regions: main content (always present), primary navigation sidebar (existing, inline-start), **secondary contextual sidebar at inline-end** (left in RTL, right in LTR; pure CSS logical placement like `AppShell`), optional bottom panel, optional status bar, optional widget area (dashboard and bottom panel). Each optional region: show/hide, collapse, resize (keyboard-operable splitter, `role="separator"`, arrow keys, min/max clamps), reorder (widgets only), enable/disable, reset.
* Main content is never unmounted by a layout change (unsaved input survives, as for language switches). Below 48rem the secondary sidebar becomes a drawer/sheet (same modal pattern as the navigation drawer); status bar compacts.
* **Focus Mode**: hides optional regions and collapses navigation, saves the previous layout and restores it exactly; it never hides validation messages, totals, approval state, security notices, unsaved indicators or Save/Cancel.
* **View menu (عرض)** in the top bar: lists only implemented controls (an entry appears in the slice that implements it): Learning Mode, Information Panel, Bottom Panel, Status Bar, Favorites, Calculator, Personal Notes, Customize Workspace, Focus Mode, Reset Workspace Layout. Keyboard shortcuts are recorded per slice.
* Layout state lives in one versioned, schema-validated `WorkspacePrefs` object read through a `PreferenceStore` interface (2.2). Unknown/invalid stored values fall back to defaults (never crash, never trust stored data).
### 2.2 Per-user preference store (needs a migration: owner item P1 in section 11)
| Option | Storage | Per user | Across devices / Web vs Desktop | Shared-PC privacy | Migration | Assessment |
|---|---|---|---|---|---|---|
| A | Browser/WebView storage only (like `hasm.locale`) | no (per device profile) | no | weak (next user on the PC sees layout; notes/favorites would leak) | none | Acceptable ONLY as the interim adapter for non-sensitive layout flags; never for notes, favorites or recents |
| **B (recommended)** | `Hasm_System`: one table `user_preference` (user_id FK, scope_company_id uuid NOT NULL, where the all-zero GUID means the global scope and any other value is a company registry id checked by the service because a sentinel cannot carry a foreign key, namespace, JSON document, revision, updated_at; PRIMARY KEY (user_id, scope_company_id, namespace)); opaque physical names via `SystemSchema` | yes | yes | strong (server, session-bound) | **system 0043** (next free) | One migration covers language, workspace layout, favorites/recents, presets, and (if approved) Default Company. Company-scoped rows hold UI state and page ids only, never business data or balances; validity re-derived from membership at read time (no stale authorization) |
| C | A table in every company database | yes | yes | strong | company 0047+ in all company DBs | Cannot hold pre-company-selection preferences (language at login); multiplies migration risk; competes with the 3.15 critical-path company migrations. Not recommended for preferences |

API (B): `GET /api/v1/me/preferences/{namespace}[?company=current]`, `PUT` same with `If-Match` revision (412 on conflict); user id only from the session; namespace allow-list; server-side JSON schema validation and size cap (for example 16 KB per document, configurable); same CSRF/body-limit/bearer handling as other mutating endpoints; authenticated-session policy, no business permission needed, grants nothing. Recorded as technical log, not in the business audit trail (preferences are not business records); proposed default, recorded in DECISIONS when the slice lands.
* **Key design.** A primary key cannot include a nullable column in PostgreSQL, hence the NOT NULL sentinel scope. The alternative, a nullable `company_id` with `UNIQUE NULLS NOT DISTINCT`, needs PostgreSQL 15 or later; CI uses 16 and the owner's test VM 18, so it would work, but the sentinel avoids any minimum-version dependency and is preferred.
* **Lifecycle and licensing.** Preferences are not business transactions: they never count toward the Trial limit of 100 posted business transactions, need no licence check and are available in Trial and paid editions. Users are never deleted: a deactivated user's rows stay and cannot be read (the user cannot sign in); a reactivated user finds them again. Company-scoped rows are applied only while the user holds an active membership in a `Ready` company (re-checked at every read), so a company that is deactivated, removed or not `Ready` makes them inert. They live only in `Hasm_System`, so a company backup neither carries nor overwrites them; after a company restore, stored page ids that no longer exist are ignored and every permission is re-checked. Removing inert rows is a later maintenance task, never a silent deletion.

**Personal notes** are user-authored free text that may mention company matters, so their location (system DB with B, or the company DB so they travel with company backup/restore), retention, export and whether administrators may ever read them are an owner decision (P2). Until decided, Personal Notes are not built.
### 2.2a Language rules (owner, OWNER-2026-11-30-MANUAL-QA; implemented by W1-S6)
* The installer language sets only the **initial** default; it is never a lasting override.
* The company has its own default language (existing company setting, audited); it never changes any user's interface language directly.
* Each user has a personal preferred interface language (server-side after W1-S6, so it follows the user across devices and between Web and Desktop).
* **Precedence (W1-S6):** the user's saved preference, then the company default language, then the installer's initial default. On the first sign-in after W1-S6, the existing device key `hasm.locale` is imported once as the user's preference if the user has none yet; before sign-in, the device key or the installer default chooses the login-screen language.
* The language can be switched during normal operation without a restart, without a reload and without losing unsaved input (existing `I18nProvider` behaviour, kept).
* Reports and exports may have an independent output language chosen per report; it does not change the interface language.
* User-entered business data (account, item, party and branch names, descriptions, notes) is never translated automatically. Bilingual master data keeps its separate Arabic and English fields as the existing requirements define them; the display picks the field for the current language with the existing fallback.
* Contextual assistance (Learning Mode, walkthroughs, panel labels) follows the interface language.
* Changing the language never modifies accounting or any other business data; it is a presentation preference only.

### 2.3 Contextual Information Panel and widgets (W2)
* Provider registry keyed by page id: each provider declares the permissions it needs; a provider whose permission is not held is not rendered and makes no request. Company/branch context from the session and the page's own selected record.
* Values come only from (a) data the page already loaded from the server, or (b) existing authorized read endpoints. **No UI-side authoritative computation**: the panel may sum the lines of the entry being edited (display only, exact decimal, labelled as draft), never a balance or statement figure. A value that no service provides is not shown (no placeholder, no fabricated value).
* Widgets: each declares its data endpoint and permission. Availability on `main` today: recent transactions (journal list), pending approvals (approval endpoints), P&L summary (statements), calendar (fiscal years/periods), favorites, calculator, notes (after P2). **Not available without new backend reads or decisions:** cash/bank balances (no balance read on the cash-accounts API; needs a small authorized read endpoint, M), outstanding receivable/payable balances (Phase 3.17 not built), low stock (no reorder/minimum level exists in the SRS or schema: owner item P3), notifications (no notification service exists), backup status (needs an authorized admin read from the 4.3 backup module). Those widgets are not shown until their source exists.
* Status bar: connection/readiness from `/api/v1/health/ready` on start, on window focus/visibility change and after a network error (minimum interval 60 s, no continuous polling); company, base currency, edition (entitlements), version (`/api/v1/health` plus the frontend build version), current fiscal period (only with fiscal read permission), branch only where the page has a branch context (the session has no "current branch"; nothing is invented).
* Presets (accountant, warehouse operator, sales employee, company manager): named layout documents (regions, widgets, favorites seed). Presentation only; applying one never grants, requests or reveals a permission; items the user cannot access are dropped at render.
* Favorites and recents: page ids (routes) only in the first slice; filtered by `can()` at render; record-level recents (a specific journal entry) are a later option because they would store company record ids outside the company database.
### 2.4 Learning Mode content architecture (W3, frontend only, no migration)
* Content lives in the repository, version-controlled, separate from rendering: `apps/web/src/learning/` with `pages/<pageId>.{ar,en}.json` (or typed TS modules), `glossary.{ar,en}.json`, `features.json` (feature id -> implemented flag, minimum release version, edition availability, required permissions, page ids).
* Standard entry structure: what / why / when / how in HASM / example / common mistakes / precautions / terminology (glossary refs) / related links (page ids). Each entry carries `contentVersion`, `appliesFrom` release version and `sources` (SRS section or D-id) for reviewers.
* Stable page ids map from route paths (`/journal` -> `accounting.journal`) so route renames do not orphan content. The panel follows the current route automatically.
* Rendering: lazy-loaded chunk (no bundle growth for users who never open it), plain structured text (no HTML injection; no `dangerouslySetInnerHTML`), links rendered only when the target page exists AND `can()` allows it, otherwise plain text.
* Availability: Trial and commercial editions; features not available in the current edition are described as such (no instructions for disabled Trial features as if available).
* **Fully offline**: no external AI, no network fetch, no telemetry.
* Automated checks (vitest, run in the existing frontend job): every content page id exists in the route map; every entry has AR and EN with all mandatory sections; every glossary and link reference resolves; no feature marked available that is not implemented; numeric examples balance (debits = credits) where an entry example is given.
### 2.5 Walkthroughs (W4)
Step overlays anchored to stable `data-tour` ids, keyboard and screen-reader accessible, RTL aware, dismissible at every step; they may focus or highlight a control but **never click, submit, post, approve or delete**; content in the same W3 content store.

## 3. Implementation order and dependencies
One migration-carrying PR at a time across the whole team. Next free numbers at the time of writing (read from every remote branch): **system 0043, company 0047** (0046 is taken by #301, 3.15 S1). 3.15 S2/S3 will need company numbers; the only W migration proposed is system-side.

| Slice | Content | Size | Depends on | Migration |
|---|---|---|---|---|
| W1-S1 | `WorkspaceLayout` regions (secondary inline-end sidebar, bottom panel, status-bar slot), collapse/resize/reset in memory, narrow-width sheet, RTL/LTR tests | S | PR 308 merged (touches `AppShell`, `CascadingMenu` and tokens); navigation keeps hover expansion per D-027 | none |
| W1-S2 | `PreferenceStore` interface + interim device-local adapter (layout flags only, schema-validated, try/catch), Focus Mode, View menu (Focus Mode, Customize Workspace, Reset Workspace Layout) | S | W1-S1 | none |
| W1-S3 | Compact/collapsible filters and optional columns (presentation only; required columns, totals and reconciliation lines cannot be hidden) on journal list, GL, TB, financial statements | M | W1-S2; QA-19 components | none |
| W1-S4 | Same on chart of accounts, classification, inventory screens, commercial documents | M | W1-S3 | none |
| W1-S5 | Typography and design-token consolidation (QA-09 remainder) | S | PR 308 (tokens) | none |
| W1-S6 | Server per-user preference store (Option B) + API + adapter switch + per-user language with the precedence of 2.2a (OWNER-2026-11-30-MANUAL-QA) + one-time import of device-local values | M | owner P1; no other migration PR open | **system 0043** |
| W3-S1 | Learning content model, page-id registry, feature map, loader, automated content checks | S | none (parallel with W1-S1) | none |
| W3-S2 | Learning panel in the secondary region (graduation-cap icon, auto-follow route, collapsible/resizable/scroll, permission-aware links; Tabs only once a second tab exists, no placeholder tab); View menu "Learning Mode" | M | W1-S1, W3-S1 | none |
| W3-S3 | Content: journal entries (500,000 SYP rent example), chart of accounts (5/52/5217 illustrative), trial balance, financial statements, fiscal calendar; independent accounting-content review | M | W3-S2 | none |
| W3-S4 | Content for other implemented screens (currencies, exchange rates, cost centers, parties, inventory master data and stock documents only where implemented, cash accounts/vouchers/transfers as implemented); glossary completion | M | W3-S3 | none |
| W2-S1 | Status bar (readiness on focus/visibility, company, base currency, edition, version, fiscal period) | S | W1-S1 | none |
| W2-S2 | Information Panel framework + providers: journal (totals of open entry, status, period, currency, approval), chart of accounts (selected account) | M | W3-S2 (shares the region via Tabs) | none |
| W2-S3 | Providers: reports (period, filters, currency, classification version, totals, reconciliation from the server response), inventory item, parties, commercial documents | M | W2-S2 | none |
| W2-S4 | Favorites and recents (page ids), permission-filtered | S | W1-S6 | none (uses 0043) |
| W2-S5 | Calculator (exact BigInt decimal, configurable display precision, copy only, never creates a transaction) | S | W1-S2 | none |
| W2-S6 | Bottom panel + widget framework; widgets available today (recent transactions, pending approvals, P&L summary, calendar) | M | W1-S6, W2-S1 | none |
| W2-S7 | Role presets (presentation only) | S | W2-S6 | none |
| W2-S8 | Personal notes | S/M | owner P2 | system 0044 or company number per P2 |
| W2-S9 | Further widgets as their sources exist (cash/bank balance read endpoint M; outstanding balances after 3.17; backup status after 4.3 admin read; low stock after P3) | M each | sources | P3 only |
| W4-S1 | Walkthrough engine (overlay, keyboard, RTL, never executes) | M | W3 stable (W3-S4 merged) | none |
| W4-S2 | Walkthroughs: create and post a journal entry; add an account | S | W4-S1 | none |

## 4. Integration with the current roadmap
* Add a section "Workspace and contextual assistance (W1-W4)" to `docs/ROADMAP.md` (the roadmap is generated: the section is emitted by `tools/roadmap/generate.js` from `tools/roadmap/workspace.md`, never edited by hand), outside the numbered phase table; no phase is renumbered or reordered. Prerequisite: UI-1 (merged). It does not block or depend on 3.15-3.27 or 4.x.
* Overlap: Phase 4.8 (Localization and UX completion) keeps its translation/parity audit; W work must pass the same checks and does not consume 4.8. QA-08/09/10/11/19 are referenced, not duplicated (W1-S3/S4/S5 close the remaining QA-09/10/11 parts after PR 308).
* Critical path untouched: 3.15 S1 (in review) -> S2 -> S3; 3.14 S2b/S3b stay behind the D-214 gate. W slices are frontend-only except W1-S6 (system 0043) and W2-S8, which are scheduled only when no critical-path migration PR is open, and after each merge they are updated by merging `main` in (never rebasing published work) with the registry and pinned migration counts re-reconciled.

## 5. Release 1 scope
| Workstream | Release 1 | Note |
|---|---|---|
| W1 workspace and design-system foundation | **In** (owner) | W1-S1..S6 |
| W3 Learning Mode | **In** (owner) | W3-S1..S4; content limited to implemented modules at release time |
| W2 utilities | **Progressive** | S1-S7 targeted; S8/S9 when owner items and data sources exist; nothing shown without a real source |
| W4 walkthroughs | After W3 is stable; Release 1 only if capacity allows without delaying the critical path | |
| Academy and the rest of section 0 | **Never** | |

## 6. Parallel workstream allocation (max 3 agents including the lead)
| Agent | Model | Work |
|---|---|---|
| Lead | session model | Coordination, merges, registry/migration allocation, owner package, review records |
| Critical path | Sonnet (Opus for accounting/security reviews) | 3.15 S1 -> S2 -> S3 and other ROADMAP phases (priority) |
| Workspace | Sonnet | W1/W3 slices in order (frontend only first) |
Independent reviews need a third context: when a review agent runs, the workspace agent pauses (critical path keeps priority), or the lead takes the review turn of a small frontend slice to a separate agent while the workspace agent is idle. Critical-path reviews always win the slot. W3-S3/S4 content gets an accounting-content reviewer (Sonnet by default; Opus only if the review is genuinely complex, D-466) once per content slice.

## 7. Complexity estimates
W1 overall M-L (S1 S, S2 S, S3 M, S4 M, S5 S, S6 M). W2 overall L (mostly S/M slices; cash balance read M). W3 overall M (S1 S, S2 M, S3 M, S4 M). W4 overall M (S1 M, S2 S).

## 8. Risks and mitigations
| Risk | Mitigation |
|---|---|
| Accounting integrity of widgets/panels (stale or UI-computed figures shown as authoritative) | Server-provided values only; as-of time shown; draft sums labelled; reconciliation figures copied from server responses; tests that panel totals equal the API values |
| Permission leakage in contextual panels/favorites/presets | Provider-level permission declarations; no request without permission; server re-checks every read; tests with reduced-permission users and branch-scoped grants; presets never grant |
| Cross-company leakage of preferences | Company-scoped rows keyed by company id and re-validated by membership; cache cleared on company change and sign-out; no record ids or values stored |
| Performance/polling | No intervals; readiness on focus/visibility with 60 s floor; panel requests only when open; lazy content chunk; bundle-size check in the build |
| RTL layout (inline-end secondary sidebar, splitter direction, overlays) | Logical properties only; Playwright AR/EN screenshots at 1280/960/412 px; keyboard resize tests in both directions |
| Content correctness (Learning text teaching a wrong rule) | Content cites SRS/D-ids; independent accounting review per content slice; numeric examples machine-checked for balance; content never states a rule not in the SRS/decisions |
| Content drift after feature changes | Feature map with implemented flag and release version; CI check fails when content references a missing route/feature |
| Interim device-local layout prefs on shared PCs | Layout flags only (non-sensitive); replaced by W1-S6; parity test keeps asserting nothing sensitive in storage |
| Migration contention with 3.15 | One migration PR at a time; W1-S6 uses the system DB; scheduled between critical-path migration PRs |
| Scope creep into education | Section 0 exclusions in ROADMAP and DECISIONS; reviewers reject any progress/quiz/course entity |
| Navigation regression (hover expansion is required by D-027, SRS 13 and `docs/PHASE-UI-1.md`) | W1 never changes menu behaviour; workspace and drawer tests keep asserting that hover expands a group and only click or Enter navigates, in RTL and LTR |

## 9. Documentation and backlog updates
`docs/ROADMAP.md` (new section through `tools/roadmap/workspace.md` and the generator, no renumbering); `docs/DECISIONS.md` (D-285); `docs/INTEGRATION-STATUS.md` (register row, migration allocation note for system 0043 once approved, next task); `docs/AUTONOMOUS-PROGRESS.md` and `AUTONOMOUS-STATE.json` (backlog entries W1-S1..W4-S2); `docs/PHASE-UI-1.md` (workspace regions added to the permanent UI standard when W1-S1 lands); `docs/MANUAL-QA-2026-11-29.md` (QA-09/10/11 rows point to W1-S3..S5); `docs/PROPOSAL-DEFAULT-COMPANY.md` (cross-reference to W1-S6 if P1 includes it); `docs/RELEASE1-ACCEPTANCE.md` / `RELEASE1-TRACEABILITY.md` (W1/W3 acceptance rows); a phase document `docs/PHASE-WORKSPACE.md` per slice group as work starts.

## 10. First actionable tasks (ready now, no owner input needed)
1. **W3-S1** (S, frontend only, independent of PR 308): content model, page-id registry, feature map, content checks. Ready immediately.
2. **W1-S1** (S): workspace regions, after PR 308 merges (or stacked on it, stated in the PR).
3. **W1-S2** (S): preference interface + interim adapter, Focus Mode, View menu.
4. **W2-S1** (S): status bar (all sources exist).
5. **W3-S2** (M): Learning panel.
Then W1-S3, W3-S3 (content with accounting review), W2-S5 (calculator). W1-S6 waits for owner P1 and a free migration slot.

## 11. Items for the owner (one consolidated package)
* **P1 Per-user preference store (schema change).** Recommend Option B: one system-database table `user_preference` (system migration 0043) plus `/api/v1/me/preferences` as in 2.2, holding language, workspace layout, favorites/recents (page ids), presets; optionally also the pending Default Company proposal. Implication: a permanent migration; no business data stored; grants nothing. Until approved: interim device-local layout flags only; favorites, recents and server-side per-user language wait.
* **P2 Personal notes location and privacy.** Recommend per user and per company in the system database with a size cap, never readable by other users or administrators through the API, excluded from business audit payloads, not part of company backup; alternative: company database (travels with company backup). Until decided: not built.
* **P3 Low-stock widget threshold.** No minimum/reorder level exists in the SRS or schema. Recommend an optional per item x warehouse minimum quantity in the base unit, display-only alert, no automatic action (company migration). Until decided: no low-stock widget.

## 12. Acceptance / QA matrix
Covers the acceptance and QA items of the owner direction (section 24 of the owner message). Rows are copied to `docs/RELEASE1-ACCEPTANCE.md` (through the roadmap generator) as their slices land.

| # | Criterion | Slice | Automated evidence | Manual (final validation milestone) |
|---|---|---|---|---|
| A1 | Secondary sidebar at inline-end: left in Arabic, right in English; switching language mirrors without losing input | W1-S1 | vitest + Playwright AR/EN | Web + Tauri |
| A2 | Every optional region can be shown, hidden, collapsed, resized (mouse and keyboard), reset; main content never unmounts | W1-S1/S2 | interaction tests incl. unsaved-input survival | |
| A3 | Focus Mode restores the exact previous layout; neither Focus Mode nor ANY optional panel, sidebar, bottom panel, widget or collapsed filter ever hides or covers mandatory validation messages, totals, approval state, security notices, unsaved indicators or Save/Cancel | W1-S2 and every later slice | tests on journal and a report with each region open, collapsed and resized | |
| A4 | View menu lists only implemented controls | each slice | test: menu entries == implemented registry | |
| A5 | Preferences persist per user; another user on the same device does not see them; Web and Tauri share them (after W1-S6) | W1-S6 | API integration tests (5433), e2e two users | Web + Tauri |
| A6 | Filters collapse to a summary; optional columns are presentation only; totals/required columns cannot be hidden; exports unaffected | W1-S3/S4 | tests incl. totals equality | |
| A7 | Searchable selection on all listed selectors | QA-08 | e2e combobox | |
| A8 | Information Panel shows only server-provided or page-loaded values; no request and no section without permission; branch-scoped users see only their branch | W2-S2/S3 | tests with reduced and branch grants; value equality with API | |
| A9 | Status bar readiness without continuous polling; shows company, base currency, edition, version, fiscal period (if permitted) | W2-S1 | fake-timer test: no request without focus/visibility/error | |
| A10 | Widgets only from authorized services; unavailable widgets not offered | W2-S6/S9 | registry test | |
| A11 | Presets never change permissions | W2-S7 | test: grants identical before/after preset | |
| A12 | Calculator exact (for example 0.1 + 0.2 = 0.3; large values), never creates a record | W2-S5 | unit tests; no API call | |
| A13 | Personal notes private to the user and clearly labelled as not company records | W2-S8 | API tests (other user and admin refused) | |
| A14 | Learning panel follows the page, collapsible, resizable, scrolls independently, shares the region via Tabs | W3-S2 | interaction tests | Web + Tauri |
| A15 | Content complete in AR and EN, references valid, examples balanced, links permission-aware; offline (no network request) | W3-S1..S4 | content-check tests; network-free test | |
| A16 | Available in Trial and commercial editions; Trial-disabled features described as unavailable | W3 | test with Trial entitlements | |
| A17 | Walkthroughs never execute a sensitive operation | W4 | test: no mutating request during a tour | |
| A18 | Excluded scope absent (no Academy/course/quiz/progress/sandbox entity, route or table) | all | review checklist item | |
| A19 | Accounting regression: scenario of `docs/MANUAL-QA-2026-11-29.md` unchanged (balance sheet and P&L figures) | all | existing tests stay green | owner re-test |
| A20 | Frontend typecheck, production build, Tauri build check, mobile emulation suites green; no platform gap | all | CI | |
| A21 | Inventory regression: implemented inventory screens (items, units, groups, stock documents, balances, stocktakes, inventory accounting) show unchanged quantities, costs and statuses; no inert inventory or commercial flow is activated | all | existing inventory tests stay green | owner re-test |
| A22 | Multiple screen resolutions and Windows display scaling (100/125/150/175 %), minimum Tauri window 960 px: no clipped controls, no page-level horizontal scroll | W1-S1..S4 | Playwright at 960/1280/1920 px with device scale factors 1, 1.25, 1.5 | real Windows desktop |
| A23 | Responsive resizing: regions reflow while the window is resized; below 48rem the secondary sidebar becomes a sheet; splitter widths clamp | W1-S1 | Playwright viewport changes, mobile emulation suites | |
| A24 | Instant language switching: interface, panels, status bar and Learning content switch without restart, reload or lost input; user data is not translated; precedence of 2.2a | W1-S6, W3-S2 | vitest + Playwright AR/EN switch with unsaved input | Web + Tauri |
| A25 | Widget customization: add, remove, reorder (mouse and keyboard), resize where allowed, reset to default or preset; persisted per user | W2-S6/S7 | interaction tests | |
| A26 | Keyboard navigation and accessibility: every region, splitter, tab, View menu entry, widget and walkthrough step reachable and operable by keyboard; focus order and focus return; ARIA roles and names; visible focus; reduced motion | all | axe checks + keyboard tests | screen reader spot check |
| A27 | Company isolation when the company changes: panels, widgets, favorites, recents, caches and company-scoped preferences of the previous company are cleared and never shown or requested for the new one | W1-S6, W2 | tests switching companies; no request carries the old company | |
| A28 | Performance: no continuous polling; panel requests only while open; Learning content lazy-loaded; production bundle growth recorded per slice against the UI-1 table; no measurable render regression on journal and reports | all | build-size check, request-count tests | |
| A29 | Assistance content accuracy: every content slice has a recorded independent accounting-content review (`docs/review-records/`) and cites SRS sections or decision ids; content checks pass | W3-S3/S4, W4-S2 | review record + content tests | |
| A30 | Server-side enforcement: Learning links, favorites, recents, presets and walkthrough targets open only pages the server authorizes; a hidden or crafted link to a forbidden page is refused by the API | W2, W3, W4 | API/e2e tests with reduced grants | |
| A31 | Representative real Windows desktop testing (Tauri release build on Windows 10/11, Arabic and English, typical and minimum window sizes) | final validation milestone | Windows smoke and package CI | owner VM |
| A32 | Web vs Desktop parity: identical behaviour, layout, preferences and content in the browser and the Tauri app; only approved platform adapters differ | all | parity e2e, Tauri build check | Web + Tauri |
