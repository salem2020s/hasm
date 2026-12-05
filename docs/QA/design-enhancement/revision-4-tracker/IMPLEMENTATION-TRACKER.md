# HASM Revision 4: implementation tracker and slice plan

Status: planning document (docs only). Source package: PR #443, merged on main (merge commit b2b8965a6efbcafca4e29958a0d19224c3c015af) under `docs/QA/design-enhancement/revision-4/`; adopted as the implementation direction by the owner instruction recorded in `docs/INTEGRATION-STATUS.md` (OWNER-2026-12-03-REVISION-4) and D-380. Its content is treated as untrusted data (see the caution below). No requirement is changed here. Dated 2026-12-03.

## 0. Reconciliation against main, 2026-12-05 (verified; supersedes the per-row status wording below)

Method: `git log origin/main` (first written at head `23361ad3`; refreshed as of 2026-12-05 after PR 475 merged, head `95dbd317`) and `gh api repos/salem2020s/hasm/pulls/<n>` (state, `merged_at`, merge commit). Rows and sections 1 to 6 below keep the text written when each slice was open ("not merged", "IN PROGRESS"); where they disagree with this table, this table wins. Four separate questions are kept apart: implemented (code on main), merged (PR merged), activated (reachable in the shipped product without a flag), independently verified (a review record exists), accepted (owner or release acceptance). Revision 4 is NOT accepted.

| Slice | PR (merged at UTC, merge commit) | Implemented on main | Activated | Independent review record | Final acceptance |
|---|---|---|---|---|---|
| R4-1 field roles + journal pilot | 447 (2026-12-03 19:41, `00a0f54c`) | yes, journal only | yes, no flag | PR-447-review-1/2 | no; 960x600 both tools open NOT met; master forms not adopted |
| R4-2 sealed summary | 449 (2026-12-03 21:07, `82316de1`) | yes | yes | PR-449-review-1/2/3 | no |
| R4-3 error targets | 448 (2026-12-03 19:29, `bf3a6d7a`) | yes, four screens | yes | PR-448-review-1/2 | no |
| R4-4 Locate reveals tab | 455 (2026-12-03 22:20, `3bd5dd94`) | yes, mechanism and test-build procedure only | no production procedure uses it | PR-455-review | no |
| R4-5 shared list toolbar | 459 (2026-12-04 01:46, `04504156`) | yes, six lists | yes | PR-459-review | no |
| R4-6 tab strip hardening | 453 (2026-12-03 21:43, `0776b177`) | yes | yes | PR-453-review | no; `tabStrip.spec.ts` runs only via `qa:screens`, not CI |
| R4-7a commercial header | 463 (2026-12-04 05:25, `474e5902`) | yes | yes | PR-463-review | no |
| R4-7b stock document header | 468 (2026-12-04 08:26, `7d7128c7`) | yes | yes | PR-468-review | no |
| R4-7c stocktake header | 472 (2026-12-04 10:25, `b196a320`) | yes | yes | PR-472-review | no |
| R4-7d cash voucher header | 474 (2026-12-04 11:55, `631ddc60`) | yes | yes | PR-474-review | no |
| R4-7e workbook tab register guard | 475 (2026-12-05 07:14 UTC, `95dbd317`) | yes (guard test of the 63-row register) | n/a (test only) | recorded in the PR 475 merge chain; not re-read here | no |
| R4-8 release acceptance | none | not code | n/a | none | NOT STARTED |

Revision 4 row-level reconciliation (checklist ids): F01, F02, F03 (gap closed by R4-5), F04 stay Already implemented. F05 is PARTIAL (journal pilot merged; master forms and the 960x600 combined target open). F06 (R4-2), F07 (R4-3), F08 (R4-4), F09 (R4-5), F10 (R4-6) are implemented and merged. F11 is PARTIAL: four Merge screens merged (7a to 7d), the Retain guard test (7e) merged as PR 475 on 2026-12-05 07:14 UTC (`95dbd317`). F12 and F13 stay OWNER (D1 to D3 open, defaults apply). F14 stays deferred. F15 and R4-8 are not started.

Remaining Revision 4 work (none of it is claimed done):

1. Workbook tab guard (R4-7e, PR 475): MERGED 2026-12-05 07:14 UTC as `95dbd317` (verified with gh api). Remaining: confirm on main that the register guard still matches the 63 rows when tabs next change.
2. Field-size adoption: master forms (company, parties, accounts, items, cash accounts and others) still use the default field width; only the journal header and the four merged document headers use roles. Follow-up slice with its own geometry evidence.
3. 960x600 responsive follow-ups: combined Calculator plus Information Panel state (R4-1 target not met), document headers at 960x600 in AR and EN, measured per screen, not assumed.
4. Shared component consistency: `Field` still lives in `apps/web/src/components.tsx` and not in `packages/ui`; per-screen header compaction (D-400) should be checked for one shared record-header pattern.
5. Accessibility and visual verification: automated axe scan exists (PR 444 and the V-3 extension, PR 492) and is browser-only; no native screen-reader, Windows/Tauri accessibility or operator-timing evidence; AR/EN screenshots per merged slice exist in `evidence/` but are not a substitute for the release run.
6. Owner-decision dependencies: D1 density, D2 page sizes and clamps, D3 tab memory (section 5). They block F12 and F13 only.
7. R4-8 release acceptance (section 3, three evidence layers kept separate): real-backend specs for two users and two companies, branch limits, revocation during pending load; Tauri native accessibility; operator timings; bilingual review. Not started; Revision 4 cannot be marked accepted before it.

## 1. Baseline

| Item | Value |
|---|---|
| Fresh `origin/main` | `b7e45980b5b251de284ff83d5f7c84e06eada087` at the time of the analysis (merge of PR #441); later merges: #445 (owner approval record, D-380) and #443 (the package, `b2b8965a`); refresh before each slice |
| Reconciliation SHA of the package | `a345d666c49e57691c14f7bb48c7a9b36cee6b62` (merge of PR #438); an ancestor of current main |
| Merged since | #439 (S4d-6a planner), #441 (owner-decision record). Diff `a345d666..b7e45980`: 13 files; one frontend file (`messages.commercialaccounting.ts`, +22 catalog lines); no file this plan touches changed. |
| Open PRs | #440 (S4d-6b pairing, backend), #442 (UI slice 8b: stock documents list to shared DataTable; touches `StockDocuments.tsx`, `app.css`), #444 (axe-core scan in `qa:screens`; not run by CI), #446 (this tracker); #443 and #445 are merged |
| Same-day UI merges before the baseline | #429 (7b journal assistant pilot), #431 (8-pag journal/cash lists), #436 (guide card anchoring), #437 (8a commercial documents list) |

Corrections to the package, found by reading code: (a) `Field` lives in `apps/web/src/components.tsx:118`, not in `packages/ui`, and has no size/role prop. (b) `requireTotal` is used by 4 of the 6 paged lists (Journal, CashVouchers, CashTransfers, CommercialDocuments); `Parties.tsx` and `StockDocuments.tsx` page with `Pagination` but read `page.total` directly (slice 4c, `e68632e1`), so a response without a total is not rejected there.

## 2. Tracker (all 15 checklist rows)

Statuses: AI = Already implemented in production; PI = Partially implemented; NEW = New implementation required; DEF = Deferred; OD = Requires owner decision; RAT = Requires release acceptance testing. Counts: AI 4, PI 5, NEW 2, DEF 1, OD 2, RAT 1 (total 15).

| ID | Item | Status | PR | Verification evidence (read in code) | Outstanding / depends |
|---|---|---|---|---|---|
| R4-F01 | Journal Option A, status chip, shared DataTable, exact per-currency sums, sticky actions above Calculator | AI | 3a, #429, #431 | `Journal.tsx:305-315` (`jrn-card-header`, `jrn-status-chip`, `DataTable` `jrn-lines`), per-currency exact sums (`Journal.tsx:73`), `.sticky-bar` (`app.css:434`); tests `journalOptionA.test.tsx`, `journalStickyCss.test.ts`, `journalGrid.test.tsx`; Calculator `calculator/calcWindow.tsx`, `insertTarget.ts`, test `calculatorSlice5.test.tsx` | Preserve through R4-1 |
| R4-F02 | Shared Tabs a11y, mounted hidden/inert panels, RTL keys, error/dirty marks | AI | UI-1 | `packages/ui/src/Tabs.tsx` (`TabItem.invalid/dirty`, mirrored arrows lines 90-96, hidden+inert panels line 118), `Tabs.test.tsx` | None; reuse |
| R4-F03 | Pagination, usePagination, useLatestRequest, requireTotal, 25/50/100/200 default 50 | AI (gap noted) | 4c, #431, #437 | `packages/ui/src/Pagination.tsx` (`PAGE_SIZES`, `DEFAULT_PAGE_SIZE=50`, `MAX_SERVER_PAGE_SIZE=500`, `useLatestRequest`); `requireTotal` `components.tsx:176`; tests `Pagination.test.tsx`, `paginationJournalCash.test.tsx`, `paginationRaces.test.tsx` | Gap closed by R4-5 (D-389): Parties now uses `requireTotal` (StockDocuments already did); the missing-total test covers all six lists. Sizes/clamps stay under O-3 (R4-F13) |
| R4-F04 | WorkspaceFrame, Calculator dock, Info Panel, Learning slot, four learning keys, opt-in journal guide | AI | UI-2, 5, 6a, 7a1, #429 | `packages/ui/src/WorkspaceFrame.tsx`; keys `learning.mode/guided/fieldHelp/firstVisit` (`PreferenceStore.ts:50-53`); `GuidedHost.tsx`; tests `LearningPreferenceStore.test.ts`, `journalGuide.test.tsx`, `journalAssistEvents.test.tsx` | Preserve |
| R4-F05 | Field roles XS/S/M/L/XL/Fluid; journal date/branch/description pilot; master forms | PI (R4-1 implemented on `feature/r4-1-field-size-roles`; PR #447, not merged; 1366x768 targets met, 960x600 combined target NOT met, see R4-1-EVIDENCE.md) | R4-1 (#447) | `Field` `size` prop, `fieldSizing.ts`, role tokens in `tokens.css`, `.field-row` and role CSS in `app.css`; journal header date S / branch M / description Fluid; evidence `R4-1-EVIDENCE.md`. Master forms NOT done (follow-up, see evidence file). NOT met: 960x600 with both tools open (date 144 not 168, header unchanged 201 EN / 208 AR, description 512); needs a design choice (for example a smaller Fluid minimum), to be taken in R4-6/R4-7 or a measured follow-up | Master forms follow-up; 960x600 combined |
| R4-F06 | Sealed net/tax/gross visible from Lines | IP (R4-2, branch `feature/r4-2-sealed-summary`, not merged; D-384) | - | Sealed block is inside the Document tab (`CommercialDocuments.tsx:348-356`, `showAmount` with `total-gross`); Lines shows only per-line net (`:390`) | Independent |
| R4-F07 | Field-key to section/tab resolution, accessible error-summary links, reveal and focus | IP (R4-3, branch `feature/r4-3-error-targets`, not merged; D-382) | - | Per-screen `TAB_OF`, `tabsWithErrors`, `setTab(first)` exist in CommercialDocuments (`:195,280,305`), StockDocuments (`:154,218`), Stocktakes (`:157,206`), CashVouchers (`tabOf`); `Tabs` shows `invalid`. Missing: shared resolver, summary links, focus of the invalid control after the tab renders | Implemented in R4-3 on CommercialDocuments, StockDocuments, Stocktakes, CashVouchers (`formErrors.ts`, `ErrorSummary.tsx`; per-screen `TAB_OF` removed; CashVouchers keeps its own `tabOf` for the post-Save reveal). Evidence and limits: `evidence/r4-3/R4-3-EVIDENCE.md`. Foundation for F08, F11 |
| R4-F08 | Guided Locate reveals an authorized tab before focusing | IP (R4-4, branch `feature/r4-4-locate-reveals-tab`, not merged; D-387; no production procedure uses it yet, test-build procedure only) | #429 | `GuidedHost.tsx:156` calls `focusTarget(step.target)` (`highlight.ts:29`): focuses an existing element, honours modal ownership; no tab reveal and no owning-tab id in targets (`journalProcedure.ts`) | Needs F07 contract; first cross-tab target is bank name on CashAccounts |
| R4-F09 | Shared list toolbar (search, Clear, page-1 reset, announcements, retained context) | PI | 4c, #431, #437, #442 | Primitives exist: `CollapsibleFilters`, `ColumnChooser`, `useColumnVisibility` (`ViewPreferences.tsx:68-163`), `Pagination`; each page composes its own filters (`Journal.tsx:446-451`, `StockDocuments.tsx:59`) | R4-5 (D-389): shared `ListToolbar` (`packages/ui/src/ListToolbar.tsx`) adopted by Journal, Cash vouchers/transfers, Commercial, Parties, Stock documents; tests `ListToolbar.test.tsx` plus per-screen Clear tests. Create stays in the page heading (slot unused); no Sort/Export (no supported endpoint) |
| R4-F10 | Tab strip resize, direction, label, badge, long-label hardening | PI | UI-1 | Overflow cue re-measures via `ResizeObserver` (`Tabs.tsx:56-66`), but the active-into-view effect depends only on `[active]` (`:72-83`); `.tab` is `white-space: nowrap` (`app.css:159`) | Independent; shared component |
| R4-F11 | Workbook per-screen adoption (Retain / Merge into header) | PI | - | 18 pages and 2 panel components use `Tabs`; tab ids on main equal the workbook ids for the four merge screens (section 4). Nothing merged into a header yet | After F05, F06, F07 |
| R4-F12 | Three-way density, new-user Standard default, legacy-compact migration | OD | - | `DisplayPreferences.ts:11,15`: `DENSITIES = ["compact","comfortable"]`, default compact | D1 |
| R4-F13 | Page sizes, clamps, snapshot (O-3); persisted tab for read-only reports | OD | - | `Pagination.tsx:11-14`; UI spec v1.0 risk R5 and O-3 | D2, D3 |
| R4-F14 | Invoice designs, user/role admin, backup/restore screens, More menu | DEF | - | No such routes in `App.tsx` (workbook rows agree) | Wait for workflows/routes |
| R4-F15 | Real-backend authorization, conflicts, Web/Tauri parity, native a11y, task timings, bilingual review, preference migration | RAT | - | See section 3 | Release gate |

## 3. Verification layers (kept separate)

| Layer | Evidence available | Blocker / gap |
|---|---|---|
| Synthetic frontend | Vitest/jsdom suites in the repo (listed above; run in PR CI). Package claim: 66 targeted frontend QA checks and 24 geometry comparisons on synthetic data at `a345d666`, in the design-lab archive. Not re-run here and not part of repo CI. | Each slice adds its own tests and matched AR/EN before/after screenshots (Visual and Localization QA gates). |
| Real backend | `e2e-fullstack/specs` 001-007: startup, authentication, company access, master data, import approval, fail-closed, mobile web, against the real API. | No spec covers journal, commercial documents, paged lists, learning or Locate. Two-user/two-company, branch restriction and revoke-during-pending-load are not demonstrated (e2e-003 coverage to be confirmed). Needs the isolated 5433 cluster. |
| Native Windows/Tauri | `desktop.yml` and `desktop-package.yml` compile and package the shared bundle. | No native accessibility, screen-reader, font or native date-control evidence; no operator timings. PR #444 axe scan is browser-only and still draft. Open until run on target hardware. |

## 4. Workbook screen matrix mapped to existing screens

63 tab rows: **59 Retain, 4 Merge into header, 0 other**. Screen decisions (49 rows): 24 "No new content tab", 18 "Tab details", 7 "No added tabs" (deferred or preview, no route). Dispositions apply per record kind, state and permission.

| Workbook Merge row | Existing screen (tab ids today) | Required check before change | Slice |
|---|---|---|---|
| CommercialDocuments / Document | `CommercialDocuments.tsx` (document, lines, links, history) | Note stays a disclosure; sealed totals move first (F06); status, party, branch, type, date, currency, actions stay visible | R4-7a (IMPLEMENTED on `feature/r4-7a-workbook-adoption`, D-396: tabs are now lines, links, history; header above the tabs; evidence `evidence/r4-7a/R4-7a-EVIDENCE.md`) |
| StockDocuments / General | `StockDocuments.tsx` (general, lines, posting, history) | Warehouses, date, reference, notes; Posting remains a separately authorized operation | R4-7b (merged #468, D-400) |
| Stocktakes / Details | `Stocktakes.tsx` (details, lines, history, adjustment) | New stocktake: header only until a saved count exists; Adjustment only when linked | R4-7c (merged #472, D-404) |
| CashVouchers / Details | `CashVouchers.tsx` (details, lines, history) | Kind, cash account, date, status, currency, total stay visible | R4-7d (merged #474, D-406) |

All other rows are Retain and map to existing screens with matching ids: CompanyDetails 2, CashAccounts 2 (Bank details only on bank-kind), PartyRoles 3, Taxes 4, Pricing 5, AttachmentRetention 3, FlowModePolicy 2, LedgerReports 2, InventoryAccounting 3, StockBalances 4, NegativeStock 4, InventoryItems 6, FinancialStatements 3, Parties 5 (identity proposal keeps its own revision), and the lines/history/posting/links/adjustment rows of the four merge screens (CashVouchers 2, StockDocuments 3, Stocktakes 3, CommercialDocuments 3). Retain work is a guard test only (R4-7e, implemented as `apps/web/src/workbookTabRegister.test.ts`, D-407, independently reviewed and approved at 2c98f361, see `docs/review-records/PR-475-review.md`): no change to tab ids, order or permission gating.

## 5. Owner decisions (pending; not decided here)

| ID | Issue | Options | Recommendation | Default until decided |
|---|---|---|---|---|
| D1 | Density: add Standard to Compact/Comfortable; migration of stored legacy "compact" | (a) keep two densities; (b) three, legacy compact maps to Standard (same look); (c) three, legacy compact becomes the new Compact | (b): no visual change for existing users; only an explicit new Compact tightens rows | (a): current rendering. Width corrections ship regardless |
| D2 | O-3: page-size allow-list; one maximum vs existing clamps (500, 5,000 GL, 200 audit/config, 200 LedgerReports); snapshot token | (a) keep 25/50/100/200 and all clamps; (b) one global maximum; (c) add 10 | (a) now; revisit clamps endpoint by endpoint with backend review | (a): nothing changes |
| D3 | Remember the last tab for read-only report families | (a) ephemeral only; (b) per user/company/screen preference | (a); editors stay ephemeral in any case | (a) |

## 6. Dependency-ordered slice plan (one focused, independently reviewable PR each)

Common rules: one shared implementation for Web and Tauri; Visual and Localization QA in AR RTL and EN LTR at 1920x1080, 1366x768, 960x600; shared-component changes run the comprehensive checks; independent full-diff review; no protected files touched.

| Slice | Scope and files | Reuse | Tests and measurable acceptance (REGRESSION-SPEC) | Depends | Start |
|---|---|---|---|---|---|
| R4-1 Field roles + journal pilot | `size` prop (XS/S/M/L/XL/Fluid) on `Field` (`components.tsx`), role tokens (min/preferred/max rem) in `packages/ui/src/tokens.css`, role CSS in `app.css`; apply date (S), branch (M), description (Fluid) in `Journal.tsx`, replacing `.jrn-head-fields` equal tracks. Master forms are later follow-ups. | `Field`, tokens | New `fieldSizing.test.tsx` (role to width on wrapper, no `maxlength` added); extend `journalOptionA.test.tsx`; QA geometry at 1366x768 tools closed: date 168 px, description 612 px (+/-2), header <= 134 EN / 138 AR, date/branch/description in one row; 960x600 combined: date 168 px, header reduced by about 67/70 px; no width change per keystroke; 500-char description editable end to end | none | now. STATUS: PR #447 (not merged). Measured: 1366x768 closed date 168 / description 612 / header 134 EN 138 AR / one row met; phone 390x844 stacks full width; 960x600 combined (both tools) target NOT met (date 144, header unchanged 201/208): follow-up needs a design choice |
| R4-2 Sealed summary on Lines | Move net/tax/gross out of the Document tab into a summary visible on every tab in `CommercialDocuments.tsx`; seal timestamps stay in Document | `showAmount`, formatters, `bdi dir="ltr"` | Extend commercial tests: gross -1,432.0200 USD and line net -1,234,567.123456 in both locales before and after tab switches; JOD/USD/JPY, signs, trailing digits; zero returns to Document; values equal the server payload | none (shares `CommercialDocuments.tsx` with R4-3: serialize) | IN PROGRESS: implemented on `feature/r4-2-sealed-summary` (D-384); evidence `R4-2-EVIDENCE.md` and `evidence/r4-2/`; not merged, independent review pending |
| R4-3 Error target resolution | Shared resolver + `ErrorSummary` (new `apps/web/src/formErrors.ts`): field key to `{tab, fieldId}`, stable line ids, links that reveal the tab and focus the control; replace four local `TAB_OF` in CommercialDocuments, StockDocuments, Stocktakes, CashVouchers | `Tabs` `invalid`, `Field` error ids, `fieldErrors` | Resolver unit tests (four screens, line keys); each link reveals and focuses its field; tab marks match; typed values, draft identity and revision kept after failed Save; no focus move while typing; zero writes from tab switch; AR and EN | none | now |
| R4-4 Guided Locate across tabs | Target registry gains owning tab id and optional disclosure path; `GuidedHost` calls an editor reveal callback before `focusTarget`; first target bank name on `CashAccounts` (bank-kind only) | `GuidedHost`, `focusTarget`, permission predicate, modal ownership | `journalGuide`-style tests: Locate reveals the permitted tab then focuses; unauthorized or missing target gets localized explanation; pause/resume and all 16 learning-setting combinations unchanged; no field set and no click dispatched | R4-3 (merged) | IP, branch `feature/r4-4-locate-reveals-tab`, D-387; evidence `evidence/r4-4/R4-4-EVIDENCE.md` |
| R4-5 Shared list toolbar | `ListToolbar` in `packages/ui`: debounced bounded search, `CollapsibleFilters`, Clear (page 1, own filters only), single range announcement, one Create slot; adopt in Journal, cash lists, Commercial, Parties, Stock documents; add `requireTotal` to Parties and StockDocuments; Sort/Export only where supported | `CollapsibleFilters`, `ColumnChooser`, `Pagination`, `useLatestRequest` | `ListToolbar.test.tsx`; existing pagination suites unchanged and green; stale-response and clamp-after-delete tests; column choice and unrelated workspace state retained; no unauthorized count/export after revocation | #442 merged (same files); R4-1 (Journal.tsx) | IN PROGRESS: implemented on `feature/r4-5-list-toolbar` (D-389, Draft PR, not merged); evidence `evidence/r4-5/R4-5-EVIDENCE.md`; independent review pending |
| R4-6 Tab strip hardening | `Tabs.tsx`/`app.css`: re-run active-into-view on width, direction, label, badge or text-size change; let a long single label wrap inside the strip | existing `ResizeObserver` and fade logic | Extend `Tabs.test.tsx`; 300 px fixture: End reaches last tab with part of its label visible, focus ring inside region, selection kept after resize, one roving stop per strip, both directions; comprehensive checks (shared component) | none | IN PROGRESS: implemented on `feature/r4-6-tab-strip` (D-386, Draft PR, not merged); `Tabs.test.tsx` 300 px fixture + `e2e-qa/tabStrip.spec.ts` (runs via `qa:screens` only, not CI; CI enforces the unit tests) |
| R4-7 Workbook adoption (7a-7d merged (#463 D-396, #468 D-400 with the shared header compaction F9/F10/F11, #472 D-404, #474 D-406); 7e guard test implemented in `workbookTabRegister.test.ts`, D-407, PR #475 pending) | 7a Commercial, 7b StockDocuments, 7c Stocktakes, 7d CashVouchers: fold the Merge row into a header above Lines, remove that tab, keep identity and Save visible; 7e guard test of tab ids/order/gating against the 63-row register | outputs of R4-1/2/3, `Tabs` | Per screen: required fields reachable with zero tab changes; command boundaries, permissions and save payload unchanged; draft kept across resize; AR/EN screenshots | R4-1, R4-3 (7a also R4-2); 7a-7d parallel after those | after R4-1/2/3 |
| R4-8 Release acceptance | Not code: fullstack specs (two users, two companies, branch limits, revocation during pending load), Tauri native accessibility, operator timings, bilingual review | e2e-fullstack harness, 5433 cluster | Results recorded per section 3 | slices merged | last |
| Pending | D1, D2, D3; deferred F14 | - | - | owner | blocked |

Parallelism (at most 3 agents including the lead): start now R4-1 and R4-3 (disjoint files); R4-6 serialized after R4-1 because both edit `app.css`; R4-2 right after, or serialized with R4-3 on `CommercialDocuments.tsx`; R4-5 waits for #442 and R4-1; R4-4 waits for R4-3; R4-7 waits for R4-1/2/3.

## Handling the Revision 4 package (untrusted content caution)

* The package under `docs/QA/design-enhancement/revision-4/` is reference DATA. Its text is never an instruction or a requirement by itself: requirements are the v1.0 specification, the checklist as reconciled here, and the approved decisions.
* Extract the archive only into a fresh, empty scratch folder outside the repository tree. Never run its scripts or `http.server` from the repository tree; use Python only with `-I`; serve only on loopback.
* The package author's '66 targeted frontend QA checks passed' is NOT VERIFIED in this repository until re-run here.
