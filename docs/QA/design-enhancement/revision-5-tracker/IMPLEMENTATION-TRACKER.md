# HASM Revision 5: implementation tracker, reconciliation and slice plan

Status: planning document (docs only, no code change). Source package: PR #457, merged on main (merge commit `9c36e5cd70a5936f35b30f174fe3264554a5d767`) under `docs/QA/design-enhancement/revision-5/`; adopted as the implementation direction by the owner instruction of 2026-12-03 (register entry OWNER-2026-12-03-REVISION-5 in `docs/INTEGRATION-STATUS.md`; D-390). The package is treated as untrusted reference data and design reference, never as production source; HASM source, the approved SRS and the decision register stay authoritative (D-362, D-380). No requirement is changed here. Dated 2026-12-03.

Revision 5 is NOT implemented and NOT production-ready. Nothing below may be reported as done unless the evidence column says so; every release-acceptance line stays open (section 6).

Vendor neutrality (owner mandatory): this document, and every Revision 5 slice, uses neutral terms ("spreadsheet (XLSX)", "tabbed command band", "supported source format"); no competing accounting product, trademark or logo is named in new text or product UI. The package's archived bytes (ZIP, PDF, workbook, verification copies) are evidence and stay unchanged (review record PR-457, L-1 and L-2).

## 0. Reconciliation against main, 2026-12-05 (verified; supersedes per-row "Draft PR, NOT merged" wording below)

Method: `git log origin/main` (first written at head `23361ad3`; refreshed as of 2026-12-05 at head `95dbd317`) and `gh api repos/salem2020s/hasm/pulls/<n>`. Sections 1 to 9 keep the text written when each slice was open; where they disagree with this section, this section wins. Implemented, merged, activated, independently verified and accepted are different facts. Revision 5 is NOT accepted and is NOT complete; release acceptance (section 6) is untouched.

| Slice | PR (merged at UTC, merge commit) | State on main | Activated in the product | Independent review record | Accepted |
|---|---|---|---|---|---|
| R5-1a Compact Hybrid header | 461 (2026-12-04 01:55, `2d5679cf`) | merged | yes: user menu, one header row | PR-461-review | no |
| R5-1b menu bar (Go, View, Help) | 466 (2026-12-04 07:25, `85b4685e`) | merged | yes | PR-466-review | no |
| R5-2a pure command registry | 467 (2026-12-04 05:37, `1da80272`) | merged | consumed by File menu and palette; no other surface | PR-467-review | no |
| R5-2b follow-ups (partial) | 473 (2026-12-04 11:25, `df00cd52`) | merged; full snapshot contract and refresh command NOT done | partly | PR-473-review | no |
| R5-B1 contextual import actions | 462 (2026-12-04 03:18, `380108e5`) | merged, five adapters | yes | PR-462-review | live five-adapter fixture acceptance NOT done |
| R5-B1-W neutral spreadsheet wording | 464 (2026-12-04 04:55, `93fbe4d4`) | merged | yes | PR-464-review | no |
| R5-B2 File > Import | 469 (2026-12-04 09:53, `784b1524`) | merged; Export entry NOT started | yes | PR-469-review | no |
| R5-B3 Imports kind filter | 476 (2026-12-05 06:53, `23361ad3`) | merged; owner and reviewer-queue filters NOT started | yes | PR-476-review | no |
| R5-5a Command Palette | 486 (2026-12-04 21:15, `4533707a`) | merged; opened from View > Find commands, no global shortcut | yes | PR-486-review | no |
| R5-C2 migration wizard design | 477 (2026-12-04 15:18, `fd79ca35`) | merged, docs only | n/a (no code) | PR-477-review | owner decisions T6 and T8 open |

Not started on main (verified by file search): contextual command bindings for screens (R5-3b), File Export, Tools and Window menus (R5-3a, not safely startable per D-408), mutation bindings (R5-2c), Quick Access Toolbar (R5-4a), authenticated toolbar preferences (R5-4b, backend registry key), shortcuts (R5-5b, only after section 8 evidence), Workspace Tabs and unsaved-document handling (R5-6a to 6c), Data Import Center hub, Routine Import Wizard (R5-B4), mapping and template improvements (R5-B5, R5-B7), history and error-report views (R5-B6), read-only migration pilot (R5-C3), R5-S8 acceptance. The Authorized-now list is unchanged: NO financial migration adapters, opening-balance posting, historical replay or cutover (R5-S7, R5-C4 DEFERRED).

Owner decisions still OPEN (unchanged by this reconciliation): R5-OD3 (migration scope and policy, topics 1 to 12), R5-OD4 (authorization, separation of duties, retention, evidence access, backup ownership), R5-OD5 (per-format approval; overwrite and automatic posting stay unauthorized); plus R4 D1 to D3. R5-OD1 is answered in part and R5-OD2 is answered (section 3.2).

Dependency-ready next slices (frontend, no owner decision needed; each is its own PR with its own review):

1. R5-B7 mapping UI (sample preview of source values, duplicate-target highlighting, reading-rule display) and R5-B4 Routine Import Wizard over the same endpoints. Prerequisite honesty: the slice plan (section 9) lists mapping UI improvements under R5-B5 with R5-B4 as the prerequisite, and R5-B4 is NOT started. R5-B7 is being built as a UI-only increment on the merged Imports page (presentation only: no new endpoint, same mapping payload, warnings never block); this is defensible because it uses only existing endpoints and changes no lifecycle, but it deviates from the listed order and the reviewer should confirm. No backend change; new strings in their own catalog module.
2. R5-3b contextual command registration (register existing Refresh and Create actions of the R4-5 `ListToolbar` screens): R4-5 and the registry are both merged.
3. R5-4a Quick Access Toolbar UI, device-local (Find commands, Calculator, Information Panel defaults): needs R5-2a and R5-1a, both merged; R5-4b (server key) follows with a backend review.
4. R5-2b remainder (snapshot contract, read-only refresh command), then R5-2c (first mutation binding, payload parity proof) and R5-6a to 6c (Workspace Tabs; section 7.2 cases 1 to 3 and 6 to 9 gate any merge).
5. R5-B6 history and error-report views over the existing events; R5-B3 reviewer-queue filter needs a small backend slice first.
6. Shortcuts (R5-5b): only after the section 8 conflict evidence is recorded per check.

## 1. Baseline

| Item | Value |
|---|---|
| Reconciled against `origin/main` | `9c36e5cd70a5936f35b30f174fe3264554a5d767` (merge of PR #457), read in `src/frontend` and `src/backend` at that commit |
| Package reference commit | `910786593bef769d851e012b60e104d5bd6250bb` (the package describes #456 as the only open PR; #456 has since merged as `4639ef62`) |
| Open PRs at reconciliation | #458 (S4d-6c, company migration 0053; backend, no shell or import UI overlap) and #459 (R4-5, draft). `feature/r4-5-list-toolbar` exists on the remote (R4-5 shared list toolbar, merged-with-main `ffcf6bfb`) and is now open as draft PR #459 (R4-5); it owns the list toolbar and is a coordination point for Workstream A (section 5) |
| Revision 4 merged on main | #442, #444, #447 (R4-1), #448 (R4-3), #449 (R4-2), #453 (R4-6), #455 (R4-4); open R4 owners: R4-5 list toolbar, R4-7 per-form tab adoption, R4-8 release checks (see `docs/QA/design-enhancement/revision-4-tracker/IMPLEMENTATION-TRACKER.md`) |
| Decision ids | D-390 (adoption, this tracker, policies), D-391 (temporary agent cap record), D-392 (migration owner-decision package, pilot-only authorization). D-389 is used by both open PRs #458 (`feature/phase-3-13-s4d-6c`) and #459 (`feature/r4-5-list-toolbar`) and is deliberately skipped here; whichever of those two merges SECOND must renumber its D-389 to the next free id after the then-current maximum (D-393 or later if this PR merges first) |

Corrections to the package, found by reading code at the baseline:

1. The package says the shell "has no command palette, QAT or workspace tabs": confirmed (a grep for quick access, command palette, command registry and workspace tab finds only the Home dashboard card titled "Quick access", `pages/Home.tsx:121`, catalog key `dash.quick_access`, which is not a toolbar; R5-4a must use a distinct label and catalog key to avoid this naming clash).
2. The package proposes a persisted `quickAccessV1` value. The server preference registry (`src/backend/Hasm.Infrastructure/Preferences/UserPreferenceRegistry.cs`) is a CLOSED registry (keys such as `language`, `focusMode`, `statusBar`, `learningMode`, `columns`, `filters`, `favorites`, `widgets`); there is no quick-access key, and keys outside it stay device-local (D-301 c). Authenticated per-user pins therefore need a backend registry change (code in the registry plus tests; the table and API exist). This is a routine technical slice with its own backend review, not a schema migration, unless the review finds otherwise (R5-4b).
3. The package describes "downloadable blank templates" for contextual import. The frontend and `ImportEndpoints.cs` offer saved MAPPING templates (list, history, save, apply, retire) but no blank source-file template download endpoint. A blank file template is therefore NEW and needs a backend decision (R5-B5).
4. Contextual import actions exist only on the three inventory screens (`InventoryItems.tsx:122`, `InventoryUnits.tsx:67`, `InventoryGroups.tsx:69`, each shown only with `company.imports.upload` plus the matching create permission, each guarded by `guard(() => navigate("/company/imports"))`). Parties and Chart of accounts have no contextual import action (no `company/imports` reference in either page).
5. The Imports list on main filters by status only (`listImports({status, limit: 100})`, `Imports.tsx:83`); the backend list endpoint already accepts `status`, `adapter`, `limit` and `offset` (`ImportEndpoints.cs:78`, `ImportListFilter`), so an adapter filter in the UI needs no backend change; an owner ("mine") or reviewer-queue filter is not in that endpoint and is NOT VERIFIED as available.

## 2. Status vocabulary

DONE = implemented on main with the evidence cited; PARTIAL = part exists, the gap is named; NOT STARTED = nothing on main; DEFERRED = owner or package defers it; OWNER = needs an owner decision first; BLOCKED = depends on an unresolved item. "Evidence" is file evidence read at the baseline commit (existence of code); it is not a claim that any hosted or manual test was run for Revision 5.

## 3. Tracker

Workstreams: A = application shell and commands; B = existing data-import experience (routine, existing five adapters); C = migration wizard pilot and Phase 3.27 boundaries (design refinement and an isolated read-only pilot only).

### 3.1 Findings and priorities (from `specification/PRIORITIZED-FINDINGS.md` and the Design section E)

| ID | Item | WS | Status | PR / commit | Verification evidence | Depends |
|---|---|---|---|---|---|---|
| R5-F001 | Wrapped account actions consume an extra header row at 960x600 (Medium; journal combined state, EN and AR) | A | PARTIAL: corrected by slice R5-1a (PR 461, D-393; its merge state is recorded in `docs/review-records/PR-461-review.md` and `docs/AUTONOMOUS-PROGRESS.md`, not here) | package only (`before-` captures in the archive); R5-1a branch `feature/r5-1a-compact-hybrid-shell` | Header today holds, in `App.tsx:264-281`: company name, Change company, user name, personal notes, account security, `FavoritesControl`, `HelpMenu`, `AppViewMenu`, `LanguageSwitcher`, Sign out, all in one `header-tools` row of `AppShell` (`packages/ui/src/AppShell.tsx:154-161`). MEASURED by R5-1a at origin/main `9c36e5cd` (production bundle, mock fixture, journal screen, `.app-topbar` height): 1920x1080 and 1366x768 69 px; 960x600 97 px (two header rows) in AR and EN, tools closed and combined. After R5-1a: 69 px at every size and state (one row; notes, security and sign out in one user menu; language stays one click). The 93/136/170 px figures are lab-only | R5-1a is the correction; baseline measurement is its first step |
| R5-S1 | P0, shared menu and context binding: five safe navigation and View commands, shell chrome <= 100 px at 960x600 | A | PARTIAL: Go menu (five routes) and menu bar in Draft PR R5-1b (D-398); registry and Find commands NOT STARTED | - | `CascadingMenu` (`packages/ui/src/CascadingMenu.tsx`, vertical sidebar use only), `ViewMenu` (`packages/ui/src/ViewMenu.tsx`) and `AppViewMenu.tsx` exist and are reusable primitives; no menu bar | R5-1a, R5-1b |
| R5-S2 | P0, command registry and editor pilot | A | NOT STARTED | - | No registry. Routes carry `permission` in the `App.tsx` route table (`:91-111`) and the sidebar `menu` (`:165-168`), the nearest existing "route registry" | R5-2a..2c |
| R5-S3 | P1, quick access toolbar and Command Palette | A | PARTIAL: PALETTE (R5-5a) DONE in branch `feature/r5-5a-command-palette` (Draft PR; NOT merged; independently reviewed, approved at 40a91232/8892ef7f; D-410); QAT and shortcuts NOT STARTED | - | `PreferenceStore`/`ServerPreferenceStore` and the closed registry exist (point 2 above); no QAT, no palette, no `quickAccess` key | R5-S2, R5-4a/4b, R5-5a |
| R5-S4 | P1, workspace tabs | A | NOT STARTED | - | Shared `Tabs` (`packages/ui/src/Tabs.tsx`) is form-level only (18 pages). Guard exists: `UnsavedProvider`/`useUnsaved().guard`, `setNavigationBlocker` (`unsaved.tsx`, `router.ts:14-16`), Change company and Sign out guarded (`App.tsx:268,279`), Tauri close request (`desktopClose.test.tsx`), D-236 session-lock behaviour | R5-6a..6c; unsaved-state and identity-teardown coverage first |
| R5-S5 | P1, routine-import UX and Data Import Center | B | PARTIAL | `Imports.tsx` (last changed in `69878c05`, UI remediation slice 7); `ImportTemplateService.cs` (last on main in the merge `1c908372`) | `pages/Imports.tsx` (697 lines): upload card, status filter, list, batch panel with STEPS upload/read/map/validate/approve/apply (`:18`), mapping suggest/save, mapping templates (`:359-463`), dry run, approve/reject/withdraw (`:588-611`), apply and retry of a failed batch (`:236`), cancel (`:200,256`), renew (`:255`), purge date (`:221`), retention note (`:95`); route `/company/imports` (`App.tsx:103`, `company.imports.view`); tests `imports.test.tsx`, `importTemplates.test.tsx`, `inventoryImport.test.tsx`; real-backend `e2e-fullstack/specs/e2e-005-import-approval.spec.ts` | R5-B1..B6 |
| R5-S6 | P2, onboarding and migration wizard | C | OWNER | - | Phase 3.27 is "Opening balances and legacy migration", Critical, prerequisites 3.17, 3.8B, 3.9C (`docs/ROADMAP.md:395`); no code. Decision package: `docs/OWNER-DECISION-PACKAGE-DATA-MIGRATION-2026-12-03.md` | owner answers (section 7); only the read-only pilot is authorized now |
| R5-S7 | P2, opening and effective-history adapters | C | DEFERRED | - | The registry holds exactly five adapters (verified: `ImportSetup.cs:23-28` registers chart-of-accounts, inventory-units, inventory-groups, inventory-items, parties; `AdapterCode` constants in `ChartOfAccountsImportAdapter.cs:27`, `InventoryImportAdapters.cs:74,142,318`, `PartyImportAdapter.cs:25`). No financial adapter exists and none is authorized | owner decisions, Phase 3.27 scope, independent accounting and tax review |
| R5-S8 | Gate, release acceptance | A, B, C | NOT STARTED | - | Section 6 | all |

### 3.2 Owner decisions listed by the package (Design section "Owner decisions")

| ID | Item | Status | Resolution |
|---|---|---|---|
| R5-OD1 | Hybrid rollout, keyboard candidate, R4 density and paging stay pending their own decisions | ANSWERED in part | Owner 2026-12-03: Compact Hybrid and Revision 5 approved as direction; shortcuts are chosen autonomously after conflict verification (section 8); R4 density and page-size questions (R4-F12, R4-F13) remain OPEN with their own defaults |
| R5-OD2 | Fiscal context: navigation filter or workspace boundary; remember workspaces; closed or inaccessible years | ANSWERED | Owner principles of 2026-12-03, interpreted in section 7; persistent restoration of workspace tabs DEFERRED |
| R5-OD3 | Migration scope, cutoff and timezone, historical modes, opening vs control balances, FX tolerance, references, trial semantics, post-cutover adjustment | OPEN (owner) | Consolidated package, topics 1 to 12 |
| R5-OD4 | Authorization, separation of duties, retention and legal hold, evidence access, backup and restore ownership | OPEN (owner) | Consolidated package, topics 9 to 11 |
| R5-OD5 | Per-format approval after independent compatibility review; defer update, merge, overwrite and automatic posting | OPEN (owner), with deferral confirmed | Package topic 1; overwrite and automatic posting stay unauthorized |

### 3.3 Handoff order (owner instruction) with reconciled status

| ID | Step | WS | Status | Evidence on main / gap | Depends |
|---|---|---|---|---|---|
| R5-O1 | Compact Hybrid shell and a safe read-only command pilot | A | PARTIAL: header consolidation done by R5-1a (PR 461, D-393); menu bar skeleton (R5-1b) implemented in a Draft PR (D-398), registry (R5-2a) NOT STARTED | Gap: the menu bar. Header consolidation: `packages/ui/src/ActionMenu.tsx`, `App.tsx` user group (PR 461). Primitives: `AppShell`, `CascadingMenu`, `ViewMenu`, `FavoritesControl` (`favorites/Favorites.tsx`), `HelpMenu` (`tours/HelpMenu.tsx`), `LanguageSwitcher` | none |
| R5-O2 | Shared command registry and existing screen-controller bindings | A | NOT STARTED | No registry; screens own their actions (Journal sticky bar `app.css`, per-page `actions`) | R5-O1 |
| R5-O3 | Global menus and contextual commands | A | PARTIAL: menu bar with Go and View/Help hosted (R5-1b, D-398, Draft PR); File, Tools, Window menus NOT STARTED | View menu exists (learning, information panel, status bar, calculator, widgets, two preference entries: `AppViewMenu.tsx:14-22`); File, Go, Tools, Window menus do not | R5-O2; R4-5 for list toolbars |
| R5-O4 | QAT customization and authenticated preferences | A | NOT STARTED | Closed registry has no key (correction 2) | R5-O3, backend registry slice |
| R5-O5 | Keyboard shortcuts and Command Palette | A | PARTIAL: Command Palette DONE in branch `feature/r5-5a-command-palette` (Draft PR; NOT merged; independently reviewed, approved at 40a91232/8892ef7f; D-410, opened from View > Find commands, no global shortcut); shortcuts NOT STARTED | No global shortcuts exist. Calculator keys (`calculator/Calculator.tsx:129`, `calcWindow.tsx`) are scoped to the calculator element; the only document-level key listener is `tours/TourOverlay.tsx:83` (plus the drawer-scoped handler in `AppShell.tsx:108`) | R5-O2, R5-O3; conflict verification (section 8) |
| R5-O6 | Workspace navigation and document tabs | A | NOT STARTED | Guards exist, no workspace model | R5-O2; R5-6 prerequisites in section 7 |
| R5-O7 | Progressive adoption across screens | A | NOT STARTED | After the above; follows the Revision 4 adoption pattern (R4-7) | all above |

### 3.5 Design fidelity gaps (added 2026-12-05; OPEN; source `docs/QA/design-fidelity-audit/TRACEABILITY-MATRIX.md`)

The R5 reference places Calculator, Information Panel and Learning Mode in a side tool column (REQ-CALC-5). These gaps are OPEN requirements, not new design revisions (D-445). Gates: `docs/DESIGN-FIDELITY-DOD.md`.

| ID | Item | WS | Status | PR / commit | Verification evidence | Depends |
|---|---|---|---|---|---|---|
| DF-01 | Calculator only in a full-width bottom region; no side dock (default must be the compact side dock, bottom/float optional) | A | OPEN | none | owner decision D-446; matrix row DF-01; severity High; measured evidence required per gate | `docs/QA/design-fidelity-audit/REMEDIATION-BACKLOG.md`
| DF-02 | Floating calculator effectively unavailable below about 1672 px (float preserved and usable at 1366 and 960) | A | OPEN | none | owner decision D-446; matrix row DF-02; severity Medium; measured evidence required per gate | `docs/QA/design-fidelity-audit/REMEDIATION-BACKLOG.md`
| DF-03 | Global 72rem content cap on operational screens (use available workspace; bounded widths only for simple settings, dialogs, forms) | A | OPEN | none | owner decision D-447; matrix row DF-03; severity High; measured evidence required per gate | `docs/QA/design-fidelity-audit/REMEDIATION-BACKLOG.md`
| DF-04 | Bottom region consumes height; no journal line visible at 960x600 in the combined state (R4-1 acceptance NOT MET, open not done) | A | OPEN | none | owner decision D-446, D-447; matrix row DF-04; severity High; measured evidence required per gate | `docs/QA/design-fidelity-audit/REMEDIATION-BACKLOG.md`
| DF-05 | Semantic field sizing only partly adopted (71 of 379 Field openings; master forms) | A | OPEN | none | owner decision D-445; matrix row DF-05; severity Medium; measured evidence required per gate | `docs/QA/design-fidelity-audit/REMEDIATION-BACKLOG.md`
| DF-06 | Journal lines table never reflows (fixed 52rem minimum width, horizontal scroll) | A | OPEN | none | owner decision D-447; matrix row DF-06; severity Medium; measured evidence required per gate | `docs/QA/design-fidelity-audit/REMEDIATION-BACKLOG.md`
| DF-07 | Table body height cap 65vh/40rem (measure with realistic rows, then keep or change) | A | OPEN | none | owner decision D-445; matrix row DF-07; severity Low; measured evidence required per gate | `docs/QA/design-fidelity-audit/REMEDIATION-BACKLOG.md`
| DF-08 | No CI gate for geometry or visual fidelity (needs gates G2 to G7 in GitHub Actions through change control) | A | OPEN | none | owner decision D-445; OWNER-2026-12-05-DESIGN-FIDELITY; matrix row DF-08; severity High; measured evidence required per gate | `docs/QA/design-fidelity-audit/REMEDIATION-BACKLOG.md`
| DF-09 | Untracked reference-vs-production layout differences (these rows close it once DF-01..DF-08 are corrected and verified) | A | OPEN | none | owner decision D-445; matrix row DF-09; severity Medium; measured evidence required per gate | `docs/QA/design-fidelity-audit/REMEDIATION-BACKLOG.md`

### 3.4 Command inventory (workbook sheets "Proposed menu and commands", "Scoped lifecycle commands", "Keyboard shortcuts")

Status of the underlying capability on main, and of the command surface (registry/menu/palette: NOT STARTED for all rows).

| Command id (workbook) | Menu | Underlying capability on main | Surface status |
|---|---|---|---|
| new (New journal draft) | File | Journal editor exists (`pages/Journal.tsx`); screen-owned | PARTIAL: capability DONE, no global surface |
| save (Save draft) | File | Per-screen save actions; draft-only semantics | PARTIAL: capability DONE, no global surface; mutation parity proof required per screen |
| print | File | Per-report print/export controls exist in the report screens (`reportComponents.tsx`, `ReportCenter.tsx`, `LedgerReports.tsx`; availability varies by report, not audited per report here) | PARTIAL |
| import | File | `/company/imports` route and upload (`Imports.tsx` `UploadCard`) | PARTIAL (entry point only) |
| migrate | File | none | OWNER (disabled until approved capability) |
| export | File | Per-report export; availability varies | PARTIAL |
| company (change company) | File | `auth.changeCompany` guarded (`App.tsx:268`); fiscal context switch: no global selector | PARTIAL: company DONE, fiscal context NOT STARTED |
| calc, info, learn, status, prefs | View | `AppViewMenu.tsx` (calculator, Information Panel, Learning Mode, status bar, widgets, preferences dialog) | DONE as a header menu; to be re-hosted by the menu bar |
| nav (Navigation pane) | View | Sidebar folds to rail/drawer by width and Focus Mode hides it (`AppShell.tsx:52-81`); no toggle command | PARTIAL |
| palette | Go | none | NOT STARTED |
| dashboard, journal, accounts, items, report | Go | Routes exist (`App.tsx:91-111`; Home `pages/Home.tsx`) | DONE as routes; menu surface NOT STARTED |
| center, history, templates, approvals, errors | Tools | One Imports page with a status filter and mapping templates inside the batch panel; no hub, no "pending approvals" or "error reports" view | PARTIAL: capability exists in pieces; hub NOT STARTED |
| refresh | Tools | Per-screen reload | PARTIAL |
| customize (quick access) | Tools | none | NOT STARTED |
| close, others, back (workspace tabs) | Window | none | NOT STARTED |
| guide (help for this screen) | Help | `HelpMenu`, per-screen guidance (`tours/`, `learning/`) | DONE as header menu |
| document.save, submit, approve, post, reverse, cancel, deleteDraft | scoped lifecycle | Existing per-document commands inside each owning screen and service | capability DONE per screen; every surface binding NOT STARTED; payload, authorization, scope, revision, confirmation and audit parity must be proved per command before it is enabled |
| import.apply | scoped lifecycle | `Imports.tsx:236` with `company.imports.apply` plus adapter create permission | capability DONE; binding NOT STARTED |
| Ctrl+K, Ctrl+Alt+K, other shortcuts | - | none | NOT STARTED; section 8 |

## 4. Workstream B: existing import experience, reconciled (reuses the five registered adapters; no parallel import engine)

| ID | Package item | Status | Evidence / gap |
|---|---|---|---|
| R5-B1 | Contextual import actions (preselect adapter, safe deep link) | DONE in branch `feature/r5-b1-import-experience` (Draft PR; NOT merged, NOT independently reviewed; D-395) | Verified on `main` before the slice: inventory items, units, groups navigated to `/company/imports` with no preselection; Parties and Chart of accounts had no action. Now all five adapters have a contextual action (`importLinks.ts`), the route accepts `?adapter=`, the upload card preselects only a server-allowed adapter. Tests `importDeepLinks.test.tsx` (mutation-checked), `e2e-qa/importDeepLinks.spec.ts`. The live five-adapter fixture acceptance of the Workstream B table is NOT part of this frontend slice (real backend, later) |
| R5-B1-W | Vendor-neutral spreadsheet wording (follow-up L-3 of PR 462) | DONE in branch `feature/neutral-spreadsheet-wording` (Draft PR; NOT merged, NOT independently reviewed; D-397) | Every user-visible "Excel" in the AR/EN catalogs, the XLSX export note and the Windows test guide now reads "spreadsheet (XLSX)" / "جدول بيانات (XLSX)"; `neutralWording.test.ts` scans both catalogs for banned third-party names (list kept in the test only). Real extensions, MIME types, parser and error codes untouched. |
| R5-B2 | File-menu Import/Export entry points | IMPORT ENTRY DONE in branch `feature/r5-b2-import-experience` (Draft PR; NOT merged, NOT independently reviewed; D-401); EXPORT entry NOT STARTED (blocked on R5-3b) | Registry gains the `file` menu and `file.import` (plain navigation to `/company/imports`, `company.imports.view`); `FileMenu` presenter over `listCommands`/`executeCommand` in the merged menu bar (first menu): permission-filtered, guarded, stale-refusing with a localized banner. Tests `fileMenu.test.tsx`, `fileMenuWiring.test.tsx` (mutation-checked), `e2e/file-menu.spec.ts`; `e2e/mobile-header.spec.ts` now measures the bar with File present at 360/390/412/600 px against main's header (review F1: File alone added one row at 360 and 600 px; fixed below 48rem by dropping header-menu carets and tightening header button padding, `min-inline-size` 24 px; measured equal to main, D-401 item 3); `fileMenuGuard.test.tsx` pins the guard (F2) Export: reports own their export with screen-specific filters and permissions; a File > Export entry needs screens to advertise a capability and handler (R5-3b), so none is registered |
| R5-B3 | Data Import Center (hub, history, pending approvals, error reports) | PARTIAL | One page with status filter and (slice R5-B3, branch `feature/r5-b3-import-filters`, Draft PR, D-408; NOT merged; independently reviewed and approved at 7ad1bc0c, see `docs/review-records/PR-476-review.md`) a Kind (adapter) filter, clear button, no-match and cut-at-100 notes; owner and reviewer-queue filters NOT STARTED; uses the same `listImports` API (the backend already filters by adapter and pages with offset; owner and reviewer-queue filters are not in the endpoint) |
| R5-B4 | Routine Import Wizard (shorter guided flow) | PARTIAL | The STEPS indicator and batch panel already stage upload, read, map, validate, approve, apply; a shorter wizard over the same endpoints is NOT STARTED |
| R5-B5 | Reusable templates | PARTIAL | Saved mapping templates DONE (`ImportTemplateService.cs`, `ImportEndpoints.cs:24-27`, `Imports.tsx:359-463`, `importTemplates.test.tsx`); blank source-file template download NOT STARTED (needs a backend design and permission review) |
| R5-B6 | History/status, validation and error reporting, existing approvals, retry and recovery | DONE as services and one screen | Approve/reject/withdraw, independent approver, apply, failed-batch re-apply, cancel, renew, purge date, events (`ImportEndpoints.cs:20-45`, `Imports.tsx:588-611`); proven end to end by `e2e-005`; history failure and retry presentation in review (#612), separate error-report presentation open |
| R5-B7 | Mapping UI improvements | PARTIAL | Suggest, manual override, required/optional fields exist (`Imports.tsx:354-410`); raw sample values (opt-in), reading rule, duplicate-target and missing-field warnings DONE in PR 506 (D-425, Draft, not merged); before/after transformation preview and rejected or ambiguous transformation display NOT STARTED, so the row stays PARTIAL |
| R5-B4/B7 follow-up | Routine import mapping and wizard layout (PR #744 M3) | DEFERRED TO R5-B4/B7 | Apply the routine lab's source-column-first mapping, optional sample display, transformation preview and seven-stage Back/Continue layout to the existing permission-checked import flow. Keep mapping defaults, reading rules, authorized templates, saved batches and independent approval. Compare both locales with routine step 3 of 7. Derive transformation previews from an agreed authoritative representation and coordinate with Claude if the current read and dry-run payloads cannot provide it. See the [review comparisons](../../design-fidelity-audit/evidence/ui-modernization/review-744/README.md). |
| R5-B8 | Preserved controls | DONE (must stay) | Parser limits (`ImportOptions`), encrypted evidence, retention, permissions, idempotency key on upload (`Imports.tsx:154`), control totals, audit events: every Workstream B slice delegates to the same `ImportManagementService`/`ImportService` and moves no lifecycle check into the UI |

Adapter registry verified (five, no more): chart-of-accounts (`company.accounts.create/view`), parties (`company.parties.create/view`), inventory-units, inventory-groups, inventory-items (`company.units/itemgroups/items.create/view`), matching the workbook sheet "Registered adapters".

## 5. Workstream C: migration wizard pilot and Phase 3.27 boundaries

Authorized now: design refinement and an isolated, read-only pilot. NOT authorized: new financial adapters, opening-balance posting, effective historical imports, replay, migration inventory movements, automatic posting, overwriting, production cutover.

| ID | Item | Status | Note |
|---|---|---|---|
| R5-C1 | Owner-decision package (12 topics) | PREPARED (this PR) | `docs/OWNER-DECISION-PACKAGE-DATA-MIGRATION-2026-12-03.md`; answers are owner-only |
| R5-C2 | Design refinement of the wizard and reconciliation presentation | DESIGN DRAFTED in branch `docs/migration-wizard-design-pilot` (Draft PR; NOT merged; independent review `docs/review-records/PR-477-review.md` requested changes, fixed in the branch, re-check pending) | `docs/DATA-MIGRATION-WIZARD-DESIGN-PILOT.md`; docs only; T6 and T8 not decided; its section 4 (P1 stateless only, P2 disabled) supersedes the R5-C3 "reuse staged-upload evidence rules" proposal |
| R5-C3 | Isolated read-only pilot (structure analysis of a supplied file, source-format fingerprint, dependency and gap report, no destination write) | NOT STARTED | Its own implementation plan before code (CLAUDE.md); PROPOSAL (persistence boundary: design doc section 4): reuse the existing bounded readers, add no adapter, no table and no posting path; any schema change needs explicit approval |
| R5-C4 | Opening-balance adapters, AR/AP and stock opening, effective history, cutover reconciliation | DEFERRED | Phase 3.27 scope; gated on package answers, individual adapter authorization, source reconciliation, tested recovery and an independent reviewer |
| R5-C5 | Workstream A independent of migration | DONE as a rule | Workstream A slices must not import or reference migration code; the File > Migrate command stays disabled and unlisted from search until a capability is approved |

## 6. Outstanding release acceptance (separate evidence lines; none may substitute for another)

| Line | State at this baseline | What closes it |
|---|---|---|
| Synthetic frontend (jsdom, mock API, Chromium QA) | The package reports 214 `qa:screens` checks (372 captures), 18 lab journeys, 30 axe scans and lab chrome 93 / 136 / 170 px. These are SYNTHETIC package figures on `910786593b`, recomputed from the committed JSON by the PR 457 review but NOT re-executed in this repository; the lab is a design artifact, not production | Each slice's own unit/interaction tests and `npm run qa:screens` run, with before/after screenshots |
| Real backend (full stack) | `e2e-fullstack/specs` 001 to 007 exist; none covers menus, commands, workspace tabs or the Imports hub beyond e2e-005 | New specs per slice against the real API on the isolated cluster |
| PostgreSQL integrity | Not applicable to shell slices; REQUIRED for the quick-access registry change and any import or migration backend change | PostgreSQL integration tests on the isolated 5433 cluster, with exact counts |
| Windows/Tauri native | `desktop.yml` / `desktop-package.yml` compile and package the shared bundle (`npx tauri build --debug --no-bundle`); no native keyboard, IME, window-control or file-dialog evidence | Run on target hardware, results recorded separately |
| Manual screen reader | Not executed (NVDA on Windows Tauri and Web required by the package) | Manual run, recorded; no sign-off may be claimed unless it exists (`docs/VERIFICATION-BACKLOG.md`) |
| Accounting and jurisdiction tax acceptance | Open; independent bilingual accounting and tax review is distinct from software tests | Individually signed acceptance; relevant to Workstream C only |

Measured target (package acceptance): default shell chrome at 960x600 <= 100 px outside lab controls, first usable business row and contextual actions reachable, with Calculator, Information Panel and Learning Mode both closed and combined. The 93 px figure is a lab value; the production number must be measured on the real candidate (matched fixture) before and after R5-1a.

## 7. Fiscal context and workspace policy: exact technical interpretation and regression coverage

Source: owner principles of 2026-12-03 (register OWNER-2026-12-03-REVISION-5). This section is the technical reading; it is not an accounting rule and changes none. Accounting authority stays with the services.

### 7.1 Interpretation

1. Filters are navigation and query scope only. A company, fiscal-year or date filter in the shell chooses what lists, reports and search show. It never authorizes, posts, dates or re-scopes a write.
2. An active document keeps the company, document date, fiscal period and revision with which it was opened or saved. These come from the document and the server, never from the current shell filter.
3. A global filter change never silently changes the document date, fiscal period, revision or posting scope of any open document. If a filter change would make an open document ambiguous, the document stays as it is and the shell says so.
4. No silent discard: switching filter, tab, company or screen never discards unsaved input without an explicit decision.
5. Existing save / discard / stay guards are the only mechanism (`useUnsaved().guard`, `setNavigationBlocker`, Tauri close request, D-236 lock). Workspace tabs call them; they do not replace them.
6. A failed save aborts the transition (tab close, close others, company switch, sign-out); the dirty documents stay open and the failure is shown.
7. Closed fiscal periods keep their existing restrictions. A shell filter that selects a closed period gives read access only according to existing permissions; it does not unlock, reopen or bypass any restriction, and the server re-checks on every write.
8. Company switch keeps isolation and identity teardown exactly as today (`auth.changeCompany` behind the guard): every company-scoped store, mounted editor and in-flight request is disposed; nothing is carried to the next company.
9. A workspace never holds mixed-company contexts. Tab identity is keyed by company, screen or entity kind and document or draft id; switching company closes (after the guard) the whole workspace set of the previous company.
10. Persistent restoration of workspace tabs across sessions is DEFERRED. Tabs are in memory only; closing the application, signing out or locking the session ends them under the existing D-236 behaviour. A future persistence feature needs its own owner decision (per user and company, what is stored, how inaccessible or closed years are handled).
11. Revision 4 form tabs are unchanged and distinct from workspace tabs; switching either never saves, discards or resets input (UI standard).

### 7.2 Regression coverage required before R5-6 (and, where noted, earlier)

| # | Case | Layer | Slice |
|---|---|---|---|
| 1 | Two or more dirty drafts: Close other tabs shows ONE grouped decision naming every dirty document (names only, never field values) | component test, AR and EN | R5-6b |
| 2 | Save in the group fails for one document (412 stale revision, validation, 403): the transition aborts, all documents stay open, error shown, no data lost | component test with a failing save, plus real-backend spec | R5-6b |
| 3 | Cancel in the decision keeps everything; Discard discards only the documents the user chose | component test | R5-6b |
| 4 | Change of the global filter with an open document: document date, period, revision and company unchanged; save payload byte-equal to the pre-change payload | component test and request-contract test | R5-3 / R5-6 |
| 5 | Selecting a closed period in a filter: no write enabled that was not enabled before; server refusal still shown on attempt | component test, real-backend spec | R5-3 |
| 6 | Company switch with dirty tabs: grouped decision, then teardown of all stores and requests; no content of company A visible under company B (two companies, two users) | component test, real-backend spec (e2e-003-style) | R5-6c |
| 7 | Session lock (D-236) with dirty tabs: shell inert, content preserved in memory, no extra dialog on the sign-in-again dialog, restored after re-authentication; identity switch clears the stores | component test (existing lock tests extended) | R5-6c |
| 8 | Browser Back/Forward and indirect navigation (links, hash change) go through the same guard; Back never silently drops a dirty tab | component test (router blocker) | R5-6a |
| 9 | Tab switch preserves typed input, last valid focus and scroll of the previous tab; form tabs inside a document keep their state | component test, AR and EN | R5-6a |
| 10 | Cap on mounted editors: opening beyond the cap refuses or asks, never evicts a dirty tab | component test | R5-6a |
| 11 | Window close (Tauri) and reload (browser) with dirty tabs use the existing native confirmation | existing `desktopClose.test.tsx` extended; manual Windows check | R5-6c |
| 12 | Revoked permission during a pending dialog: the server rejects the write, the shell shows the failure, nothing is half-applied | real-backend spec | R5-6b |

Cases 1 to 3 and 6 to 9 are gating for any merge of workspace tabs (R5-O6).

## 8. Shortcut policy and conflict-verification plan

Policy (owner: shortcuts are chosen autonomously after conflict verification):

- Ctrl+Alt+K is only a CANDIDATE for "Find commands"; nothing is shipped on it until the checks below pass. Ctrl+K is rejected as default (browser location/search conflict; workbook row "Evaluated; unassigned").
- A visible "Find commands" entry point exists regardless of any shortcut (menu Go > Find commands and a visible control); no function is reachable only by keyboard.
- Shortcuts never bypass confirmation, validation, permissions, lifecycle or accounting controls; they invoke the same registry binding as the menu, pin and palette (same eligibility, same server checks).
- No generic Edit menu, no global Undo, no global Delete, until a safe application-wide contract exists. Text-editing keys (Ctrl+C/V/X/Z/A, Delete, Backspace, arrows, Home/End, Enter in text fields) always stay with the focused editable control. Ctrl+S, Ctrl+P, Ctrl+W, Ctrl+Tab and Alt+F4 stay browser- or platform-owned and are not mapped to lifecycle, print or tab commands (workbook).
- Shortcuts are inactive inside editable controls unless they are modified chords that cannot be typed text, inactive during IME composition, inactive under a modal that captures keys, and never dispatch from a stale or inert surface (locked session).

Conflict checks to perform before any shortcut ships (each recorded as separate evidence, not inferred from another):

| Check | Method |
|---|---|
| Browsers | Chromium, Firefox and a WebKit-based browser: chord not consumed by browser UI, extensions or accessibility features; `preventDefault` effective |
| Windows / Tauri | In the WebView host: chord reaches the page, does not collide with OS or window-manager shortcuts or the Tauri window layer; native close/minimize/maximize stay platform-owned |
| Accessibility | Screen readers (NVDA on Windows, Web and Tauri) and Windows Sticky Keys/Filter Keys: chord not captured by the assistive technology; command search also reachable without any chord; WCAG 2.1.4 (character key shortcuts) satisfied because only modified chords are used |
| Keyboard layouts | US English, Arabic (standard layout), at least one more regional layout; check `event.key` versus `event.code`, AltGr (Ctrl+Alt) producing characters on layouts where AltGr is Ctrl+Alt (the chord can type a letter there: a strong reason to treat Ctrl+Alt+K as a candidate only) |
| IME | Arabic and Latin input methods and composition (`isComposing`, keyCode 229): no activation during composition |
| Focus and context | Inside text inputs, selects, the Calculator, dialogs, the guided overlay, the palette itself; RTL and LTR |

Result of the checks decides the shortcut or its removal; a recorded failure removes it without affecting the visible entry point.

## 9. Slice plan (small, dependency-ready PRs, one focused PR each)

Common rules: one shared implementation for Web and Tauri; no per-platform feature gap; reuse the Revision 3/4 design system and tokens (no parallel design system); R4 form tabs untouched (R4-F14 "More menu for tab strips" stays deferred: the Hybrid "More" overflow is a different surface); Visual and Localization QA in AR RTL and EN LTR at 1920x1080, 1366x768, 960x600 with before/after screenshots; typecheck, production build, `check-qa.js`, whole Playwright smoke suite, Tauri build check; shared component changes run the comprehensive checks; independent full-diff review; no protected files touched; the three evidence lines of section 6 reported separately; Revision 5 never declared implemented while verification is open.

### Workstream A

| Slice | Scope | Reuse | Acceptance / measurement | Depends |
|---|---|---|---|---|
| R5-1a | Baseline measurement, then header consolidation: personal notes, account security, language and sign-out move into one user group (menu); company context stays visible; no command change. Moving the language switcher into the group is a TEAM PROPOSAL (finding F-R5-001 names notes, security and sign-out and asks only to verify language access); one-step language access is an acceptance criterion either way | `ViewMenu`/`CascadingMenu` popup, `LanguageSwitcher`, existing guards (Change company and Sign out keep `guard`) | Measured shell height at 960x600, tools closed and combined, AR and EN, before and after; target <= 100 px with first journal row and sticky actions reachable (record the real number, not the lab's 93); keyboard reach, focus return, language access; no behaviour change | none. STATUS: implemented by PR 461 (D-393); merge state lives in the PR record, not in this row. Measured before and after in R5-F001; the measured 'content top' is the top of `#content` on the journal list (the first row and the editor's sticky bar are covered only by the unchanged `journalEditor.spec.ts`, not re-measured). Decided: the language switcher is NOT moved (one click kept); `ActionMenu` is a new small shared component (not `ViewMenu`, which is workspace-bound) that reuses the View/Help popup styling and keyboard contract. Header popups (user, View, Favorites, Help) are kept inside the window by `useKeepInViewport` (review F1/F2). Open follow-ups: extract the duplicated open/close/keyboard logic of `ActionMenu` and `ViewMenu` when R5-1b builds the menu bar (review F5); the shared `ConfirmDialog` does not return focus to its opener after Stay (pre-existing). Not measured: Windows/Tauri WebView, large text, long names. |
| R5-1b | Menu bar skeleton with read-only entries: Go (five navigation routes from the route table), View (existing items re-hosted), Help (existing); no mutating command | route table with `permission`, `AppViewMenu` items, `HelpMenu` | Same commands and outcomes as today; hidden when the permission is absent; arrows/Home/End/Escape and focus return; AR RTL mirroring; shell target kept | R5-1a. STATUS: implemented in branch `feature/r5-1b-command-registry` (Draft PR; NOT merged, NOT independently reviewed; D-398). Scope read from this row: the menu bar skeleton, NOT the registry (that is R5-2a). `MenuBar` (role toolbar, class `app-menu-bar`: View, Go, Help in the existing header row), Go via `ActionMenu` with the five routes (labels = sidebar labels), availability from the permission-filtered sidebar leaves and re-read at choosing (stale choice: localized banner, nothing opens), `useMenuPopup` extracted from `ActionMenu`/`ViewMenu` (PR 461 review F5). Not done: shortcuts, palette, QAT, File/Tools/Window menus. |
| R5-2a | Pure command registry: stable ids, localization keys, aliases, capability predicate; navigation and View commands only; no UI | `useAuth().can`, route table | Unit tests: registry gate agrees across surfaces; unauthorized commands absent (no name leak); AR/EN catalog parity (`messagesUnique.test.ts`, `noHardcodedText.test.ts`) | R5-1b (dependency satisfied by data compatibility, not by merge order: R5-2a is file-independent of PR 466 and uses the same five routes and sidebar labels, so the Go menu can adopt `PILOT_COMMANDS` later). STATUS: implemented in branch `feature/r5-2a-command-registry` (Draft PR; NOT merged, NOT independently reviewed; D-399). Pure module `apps/web/src/commands/` (types, registry, context builder, pilot data) plus `messages.commands.ts`; no component, no hook, no UI. Pilot: five Go commands (same five routes and sidebar labels as the R5-1b Go menu) and five View commands (existing View surfaces). Not done: any presenter, shortcuts, palette, QAT, File/Tools/Window/Help commands, refresh, mutation commands, the R5-2b snapshot contract. |
| R5-2b | Context-snapshot contract (company, fiscal scope, branch, resource, revision, request id, session epoch) and fail-closed stale-callback handling; read-only commands (refresh) only | unsaved guard, session bridge | Tests: snapshot at invocation, re-validate after confirmation, stale or locked refuses with localized feedback, no cross-company dispatch | R5-2a. STATUS: PARTIAL, follow-ups only (D-405, branch `feature/r5-2b-command-registry-followups`, Draft PR; NOT merged, review requested changes, see `docs/review-records/PR-473-review.md`): `presentedFor` defaults to the invocation context, a throwing `recheck` becomes a `context-changed` refusal, File menu reads the session from a `Gate`-level ref (PR 469 F3), phone header menus show a small triangle drawn under the label, inline glyph still hidden, forced-colors safe (F6), `mobile-header.spec.ts` keeps the `addStyleTag` handle (F7). Still NOT done: the full snapshot contract (request id, revision, branch, resource), refresh command. |
| R5-2c | First mutation binding (candidate: journal Save draft) with payload, authorization, scope, revision, confirmation and audit parity proof | existing Journal save | Same request body and server result from screen button and command; zero unauthorized dispatch; real-backend spec | R5-2b; owner-independent |
| R5-3a | File, Tools, Window menus (read-only and navigation entries; Import/Export entries delegate, Migrate disabled/hidden) | registry | AR/EN, 3 sizes; File > Import goes to the existing Imports route | R5-2a; B2. R5-3a re-checked 2026-12-04 against main: NOT safely startable (Window has no content before R5-6, Tools none before the hub/R5-3b/R5-4; a Tools > Import entry would duplicate File > Import); NOT STARTED, see D-408 |
| R5-3b | Contextual command registration for screens, coordinated with R4-5 `ListToolbar` (register existing Refresh/Create actions; no toolbar redesign) | R4-5 output | Same outcome from menu and local action; local labels and permissions preserved | R4-5 (or its interface), R5-2b Related, NOT this slice: R5-3c (D-430, PR 516, merged as 31dd211a, independently reviewed: approved at c255f765) adds 35 navigation commands so the palette finds every sidebar screen; contextual Create bindings stay NOT STARTED. STATUS: PARTIAL, first increment (Refresh only, D-432, PR 517, merged as ff20d867, independently reviewed: approved at 6eb8c6f2): Parties, Cash vouchers and Cash transfers register their own reload as "Refresh this list" in the Command Palette; Create and other bindings NOT STARTED. Second batch (D-434, PR 518, merged as 5173b710, independently reviewed: approved at 72e08974 after a Medium tracker finding was fixed): the Journal, Stock documents, Commercial documents and Stocktakes lists also register "Refresh this list" while the list (not an editor or entry) is shown. Third batch (D-437, PR 524, independently reviewed: approved at 88b31cb1; merged state: see GitHub): Branches, Warehouses, Inventory groups and Inventory units lists also register "Refresh this list". Fourth batch (D-439, branch `feature/r5-refresh-binding-4`, NOT merged when this row was written): Chart of accounts, Cost centers and Inventory items also register "Refresh this list". |
| R5-4a | Quick Access Toolbar UI with default pins (Find commands, Calculator, Information Panel), overflow, customize dialog; device-local until 4b | `PreferenceStore` local adapter, `Tabs`-style roving | At most six pins, stable order, explicit empty list, reset; reachable at 960 via overflow | R5-2a, R5-1a. STATUS: PARTIAL, a reduced increment (pinned commands in the Command Palette, device-local, no shortcut, no server storage) is in branch `feature/r5-qat` (D-428; NOT merged, NOT independently reviewed). The toolbar strip, overflow, Calculator and Information Panel pins and reordering are NOT done. |
| R5-4b | Authenticated per-user pins: add a bounded versioned registry key and frontend sync; merge on 412; backend review | `ServerPreferenceStore`, D-301 pattern | Backend and PostgreSQL tests (registry limits, ownership, isolation), user-isolation test, conflict test | R5-4a; backend review |
| R5-5a | Local non-AI Command Palette with a visible entry point; Arabic and English search (diacritic/tatweel normalization for search only); results filtered by authorization without leaking forbidden names or counts | `searchNormalize.ts`, `Combobox`/`SearchPicker` patterns | Keyboard operation, focus return, AR/EN search, no external service | R5-2a (DONE in branch, D-410: `CommandPalette.tsx`, `commands/paletteSearch.ts`, tests `commandPalette.test.tsx`, `e2e-qa/commandPalette.spec.ts`) |
| R5-5b | Keyboard shortcuts after the section 8 checks (recorded per check); otherwise none ship | registry | Only verified chords; text keys untouched | R5-5a; section 8 evidence |
| R5-6a | Workspace tab model: in-memory, single company, identity keyed by company/kind/id, MRU, cap, Back/Forward through the existing router blocker; form tabs untouched | `unsaved.tsx`, `router.ts`, `Tabs` interaction patterns | Section 7.2 cases 8 to 10 | R5-2b |
| R5-6b | Close, Close others, grouped dirty decision, failed save aborts | existing guard dialog | Section 7.2 cases 1 to 3, 12 | R5-6a |
| R5-6c | Company switch, session lock, native close integration | D-236, `auth.changeCompany`, Tauri close handler | Section 7.2 cases 6, 7, 11 | R5-6b |
| R5-7a.. | Progressive adoption per screen when next revised; shared interaction tests | R4-7 adoption pattern | Per-screen guard tests | all above |

### Workstream B (independent of Workstream A; ship as separate UI slices)

| Slice | Scope | Acceptance | Depends |
|---|---|---|---|
| R5-B1 (frontend part DONE in branch, D-395; live-fixture acceptance pending) | Route presets and safe deep links (adapter preselection by query on `/company/imports`) and contextual import actions on Parties and Chart of accounts (inventory screens adopt the preset) | Permission-gated exactly like the inventory buttons; same upload service; no new endpoint. Slice acceptance for Workstream B as a whole (REGRESSION-SPEC): live authorized fixtures for ALL FIVE adapters with CSV and spreadsheet (XLSX) input (locale encodings, malformed or oversized input, spreadsheet formulas, duplicate fields and records, prior mapping versions, permission changes) and two-company isolation, on the real backend | none |
| R5-B2 | File > Import/Export entry points | Delegate to the same page and the active screen's existing export; unavailable where the format or entitlement is missing | R5-1b, R5-3a (Import entry delivered, D-401; Export waits for R5-3b) |
| R5-B3 | Data Import Center filters and queues over the existing list (adapter, status, pending approval for reviewers) | Adapter and status filters need no backend change (frontend part IN Draft PR, D-408, independently reviewed and approved at 7ad1bc0c, see `docs/review-records/PR-476-review.md`); a reviewer-queue or owner filter would be a small backend slice with its own review; no lifecycle check in the UI | none |
| R5-B4 | Routine Import Wizard (shorter guided flow over the same endpoints) | Dry run writes nothing at destination (assert), approval by an independent user, safe retry shows the stored outcome; real-backend spec | R5-B3 |
| R5-B5 | Mapping UI improvements; blank source-file template download (needs backend decision) | Mapping versions and stale-template handling preserved; formula-safe text; no sample rows by default | R5-B4 |
| R5-B6 | History, status and error-report views over existing events and reports | Authorized access only; AR/EN; localized error codes | R5-B3 |

### Workstream C

| Slice | Scope | Depends |
|---|---|---|
| R5-C1 | Owner-decision package (this PR) | none |
| R5-C2 | Wizard and reconciliation presentation design (docs) | package answers inform it |
| R5-C3 | Isolated read-only pilot (own implementation plan first) | R5-C2; independent of Workstream A |

## 10. Owner decisions and records

| ID | Status | Where |
|---|---|---|
| OWNER-2026-12-03-REVISION-5 | RECORDED | `docs/INTEGRATION-STATUS.md`, D-390 |
| OWNER-2026-12-03-TEMPORARY-AGENT-CAP | RECORDED (4 concurrent agents including the lead until Revision 5 is done, then 3; CLAUDE.md protected and not edited) | `docs/INTEGRATION-STATUS.md`, D-391 |
| Data migration policy package (12 topics) | OPEN (owner) | `docs/OWNER-DECISION-PACKAGE-DATA-MIGRATION-2026-12-03.md`, D-392 |
| R4-F12 density, R4-F13 page sizes and tab memory | OPEN (owner, Revision 4) | Revision 4 tracker section 5 |

## 11. Verification of this document (docs-only PR)

`node tools/verify/check-docs.js` and `node tools/verify/check-qa.js` are run on this change; results are in the PR description. No application test, build or Tauri check was run because no application file changed. The code facts above were read at `9c36e5cd` (grep and file reads); none was exercised.
