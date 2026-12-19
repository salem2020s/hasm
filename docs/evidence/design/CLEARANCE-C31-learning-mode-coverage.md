# CLEARANCE C31: Learning Mode / assistance content coverage for every screen added since the 17-page set (backlog C31; v1.0 Learning section; `docs/LEARNING-CONTENT-GUIDE.md`)

Status: CONDITIONAL design clearance by the Cloud design authority, 2026-12-17, REVISION 2 (delta review required; revision 1 was reviewed at `57c9779bd015`: M-1, M-2, L-1..L-5 addressed below), verified against `origin/feature/batch-1-2-cloud` @ `56a809fd7` (read-only `git show`/`grep`). Queue entry: `DESIGN-QUEUE-FULL-ROADMAP.md` row C31 @ `7ae47006cd60`, which exists only on branch `claude/design-gap-analysis` (not on this branch nor on the integration head). Documentation only; source-level verification; no browser, build, test or PostgreSQL run. Scope: which screens lack assistance content, the content specification each needs, the states, bilingual rules, review and ship gates, and releasable work packages. It adds no accounting rule, permission code, route or legal statement; the text itself is a Local implementation artefact.

Ownership (owner decision of 2026-12-17): Cloud writes no product code; Local implements from the design; Cloud reviews. This file touches only `docs/evidence/design/`, not `docs/COORDINATION.md` (tracker rows in section 11). Nothing here is an approved Codex design (labels in section 12).

Excluded by owner decision (never designed here, never to appear in content): HASM Academy, courses, quizzes, certification, training sandbox, local or cloud AI, external educational APIs, progress tracking. Content is bilingual (ar/en), bundled, offline, no network, no telemetry.

## 0. Register record (read first)
* The Learning Mode content system exists: typed data under `src/frontend/apps/web/src/learning/` (`registry.ts` `PAGES`/`FEATURES`, `glossary.ts` 37 terms, `pages/*.ts`, loader `index.ts` `ASSISTANCE`, `fieldHelp.ts`, `tours/*`), panel `LearningPanel.tsx`, preferences `settings.tsx` (four per-user switches, all OFF by default: `learningMode`, `learningGuided`, `learningFieldHelp`, `learningFirstVisit`).
* Reservation: `learning/*` is not on the reserved list of this task, but `registry.ts`, `index.ts` (the loader), `glossary.ts`, `types.ts`, `fieldHelp.ts`, `messages.learning.ts`, `components.tsx` and every screen file are EXISTING shared files: edits to them are NOT "new files only" and are HELD (section 6). This clearance reserves nothing in `lw/index.ts`, `index.ts` (api-client), `clientTransport.ts` or `components.tsx`.
* No catalogue key is claimed to exist beyond those named in 1.3 (verified). This clearance needs NO new catalogue key (content is data, not `t()` strings), so no `t()` literal question arises (section 5).

## 1. What exists today (verified; the honest basis)
### 1.1 Coverage at the integration head
* `PAGES` (`registry.ts`) holds exactly 17 pages, all `assistanceRequired: true`: `accounting.journal`, `company.chart-of-accounts`, `accounting.ledger-reports` (trial balance), `accounting.financial-statements`, `company.fiscal-calendar`, `company.currencies`, `company.exchange-rates`, `company.cost-centers`, `company.parties`, `accounting.statement-mapping`, `company.cash-accounts`, `accounting.cash-vouchers`, `accounting.cash-transfers`, `inventory.items`, `inventory.groups`, `inventory.units`, `inventory.stock-documents`. `FEATURES` holds 15 features, all `implemented: true`, editions trial and commercial.
* Tours: exactly 2 (`TOURS = [journalTour, accountsTour]`, `tours/index.ts`; comment: "only with a recorded independent accounting-content review (A29)"); `TOUR_PAGE_IDS` = journal, chart of accounts. Tour anchors: `TOUR_TARGETS` (journal 9, account 10 ids), carried as `data-tour` attributes in screens.
* Field help: `FIELD_HELP_PAGE_IDS` = `["accounting.journal"]` only; `fieldHelp.ts` content status `UNREVIEWED`, reviewer fields empty. Guided procedures: `journalProcedure.ts` (journal only).
* Review metadata: of the 17 page files, only `pages/journal.ts` carries a `review` block (`UNREVIEWED`, empty reviewer fields); the other 16 have no `review` field (`PageAssistance.review` is optional). `LearningPanel.tsx` renders no review status (no `.tsx` hit for review/UNREVIEWED); for a page without content it renders `learning.none`, and `learning.unavailable` when the page's feature is unavailable (`LearningPanel.tsx:91`).
* Human sign-off: none exists. `VERIFICATION-BACKLOG.md` V-5 (terminology review: "model-based reviews only; no human review yet") and V-6 ("NO human sign-off exists; content metadata reviewer fields are empty by design; nothing ships to production as reviewed without it"). This clearance claims none.

### 1.2 Screens without coverage (exact list, from the `ROUTES` table in `App.tsx` plus `registeredRoutes()`)
The route table has 46 routes (excluding the development-only `/dev/preview*` and the two `REDIRECTS`). 17 have a page; 29 have none. `REGISTERED_SCREENS` (`screenRegistry.tsx`) is EMPTY at this head, so no registered screen adds routes. Permission rules below are quoted from the route table (never invented).

| # | Route | Access rule in `App.tsx` | Tier (section 3) | Note |
|---|---|---|---|---|
| 1 | `/accounting/cheques` | anyScope `company.cheques.view` | T1 | write routes answer 501 `cheque_writes_not_enabled` (C35/C5): content describes only what the screen does |
| 2 | `/accounting/receivables` | anyScope `company.receivables.view` | T1 | |
| 3 | `/accounting/cash-movement` | anyScope `company.cashaccounts.view` | T1 | page also needs the ledger-report permission (route comment, Phase 3.14 S5 RR-4) |
| 4 | `/accounting/report-center` | anyScope `company.ledgerreports.view` | T1 | |
| 5 | `/inventory/stock-balances` | anyScope `company.stockbalance.view` | T1 | |
| 6 | `/inventory/stocktakes` | anyScope `company.stocktake.view` | T1 | |
| 7 | `/inventory/negative-stock` | anyScope `company.stockdocs.view` | T1 | |
| 8 | `/commercial/documents` | anyScope `company.commercialdocs.view` | T1 | purchase/sales posting gates stay closed (D-214): describe the screen, never promise posting |
| 9 | `/inventory/accounting` | `company.inventoryaccounting.view` | T2 | |
| 10 | `/company/taxes` | `company.tax.view` | T2 | tax rules: owner Q-TAX is open (C26): no tax or legal advice |
| 11 | `/company/pricing` | `company.pricing.view` | T2 | |
| 12 | `/company/fiscal-closing` | `company.fiscalclosing.view` | T2 | |
| 13 | `/company/numbering` | `company.numbering.view` | T2 | numbering example must be labelled illustrative (guide rule 5) |
| 14 | `/company/approval-policies` | `company.approvalpolicies.view` | T2 | |
| 15 | `/company/flow-mode` | `company.flowmode.view` | T2 | |
| 16 | `/company/cost-center-policies` | `company.costcenterpolicies.view` | T2 | |
| 17 | `/company/party-roles` | anyOf `company.partyroles.view`, `company.salesreps.view` | T2 | |
| 18 | `/company/details` | anyOf `company.profile.view`, `company.settings.view` | T3 | |
| 19 | `/company/details/general` | same anyOf | T3 | second path of the same screen (tabs); see section 10, R-C31-3 |
| 20 | `/company/branches` | anyScope `company.branches.view` | T3 | |
| 21 | `/company/warehouses` | anyScope `company.warehouses.view` | T3 | |
| 22 | `/company/imports` | `company.imports.view` | T3 | |
| 23 | `/company/attachment-retention` | `company.attachmentretention.view` | T3 | purge stays disabled (backlog C18): describe only implemented behaviour |
| 24 | `/company/mfa-policy` | `access.mfapolicy.view` | T3 | |
| 25 | `/company/history` | `company.config.view` | T3 | |
| 26 | `/` (Home) | none | T4 (held) | no permission rule: cannot be a `PageDef` (1.4) |
| 27 | `/account/notes` | none (every signed-in user) | T4 (held) | same |
| 28 | `/account/security` | none (every signed-in user) | T4 (held) | same |
| 29 | `/admin/party-proposals` | `centralAdmin: true` | T4 (held) | same; a central-administration screen |

NOT in the table, by design: screens that exist as source files but are NOT routed (no route, so no Learning page can exist; `content.test.ts` refuses a page whose route is missing from `App.tsx`): `pages/Lw16/*` (12 report page files in 12 folders, excluding the `kit` helpers), `pages/Lw26/*` (8 files), `pages/Lw27/cheque-due-alerts`; screens specified by clearances but not built (C11 tracking reassignment, expiry correction, min-stock; C14, C16, C19, C20 and others). They become coverable only after route registration (C1) and are tracked as T5 (section 3). Notification Center is a shell component (`App.tsx:336`), not a route.

### 1.3 Existing vocabulary reused (verified; not re-added)
`learning.none` ("لا يوجد إرشاد لهذه الشاشة بعد." / "There is no guidance for this page yet."), `learning.unavailable`, `learning.title` (`messages.learning.ts`). Glossary ids that already exist (reusable by `terms`): double-entry, debit, credit, balanced-entry, journal-entry, posting, reversal, adjusting-entry, account, group-account, postable-account, chart-of-accounts, trial-balance, opening-balance, closing-balance, base-currency, financial-statements, profit-and-loss, balance-sheet, accounting-equation, statement-classification, fiscal-year, fiscal-period, period-status, general-ledger, running-balance, exchange-rate, cost-center, party, shared-identity, item, unit-of-measure, barcode, valuation-method, stock-document, cashbox, counter-account.

### 1.4 Constraints of the content system that shape the design (verified in `types.ts`, `content.test.ts`, `LEARNING-CONTENT-GUIDE.md`)
* `PageDef.permission` is a required string that must equal the route's own rule (`permission`, `anyScope` or ONE `anyOf` entry; `anyScope` flag equal to the route's). A route with no permission rule cannot be registered (T4).
* `content.test.ts` fails when a file in `pages/` is not in `ASSISTANCE` (its "every page file is registered" test reads the folder), when a route is missing, when `ar`/`en` lists differ in length, when text exceeds `LIMITS` (what/why/when 280; items 220, max 7; detail 700, max 6; term 60; definition 240), when an example does not balance, when markup, network/dynamic-import/storage/HTML-injection or education vocabulary (`EXCLUDED_TERMS`) appears, or when a link lacks the route's full permission rule. NOT enforced by tests (reviewer's job): factual accuracy, accounting correctness, wording equal to UI labels, permission-aware link rendering.
* A new page therefore needs three coordinated edits of existing files (registry, loader, glossary when terms are new) in the SAME change as its page file. This is why content cannot ship as isolated "new files only" (section 6).
* `glossary.test.ts`/`qa/glossary.ts` apply the forbidden variants of `docs/QA/GLOSSARY.md` to the source text of the learning content; `tools/verify/check-qa.js` checks catalogues only (brand-only; not language quality).

## 2. What this clearance authorizes, and what it cannot
Authorizes: the coverage matrix (1.2), the tiers, the content specification and state model, the bilingual authoring and review rules, measurable criteria, ship gates and work packages. It cannot: write the content text (a Local artefact needing independent accounting and editorial review); add a permission code, route or accounting rule; claim any human sign-off; describe an unimplemented or gated feature as usable; add tours or field help (their anchors live in reserved screens); change `PageDef` for permission-less routes (section 6, R-C31-2).

## 3. Design
### 3.1 Tiers and order (Cloud decision, reversible; ranking rule: daily money or stock screens first, then settings with accounting effect, then administration; no owner decision needed)
* T1 operational readers and posters (rows 1-8): cheques, receivables, cash movement, Report Center, stock balances, stocktakes, negative stock, commercial documents. Reviewer model per row (CLAUDE.md model rule: Sonnet is the default, Opus only for genuinely complex accounting, security or architectural review): the accounting-bearing rows (cheques, receivables, cash movement, commercial documents because of the D-214 posting gates, stocktakes and negative stock because of valuation effect) get an independent ACCOUNTING-AWARE review by a Sonnet reviewer with the accounting checklist of 6.1 item 2, escalated to Opus if the reviewer finds the page describes posting, allocation, valuation or approval behaviour beyond a plain description of the screen; Report Center and stock balances (read-only screens) get the Sonnet accounting-aware review only. The reason for Sonnet here: T1 pages describe what the screen offers and add no rule; the rationale and any escalation are recorded in the review record.
* T2 settings that change accounting or stock behaviour (rows 9-17): independent ACCOUNTING review by an Opus-class reviewer (genuinely complex accounting review under the CLAUDE.md model rule: these screens define how postings and stock behave); each page states only what the screen offers.
* T3 and T1/T2 alike also need the independent Arabic/English editorial review (Sonnet).
* T3 administration (rows 18-25): company details, branches, warehouses, imports, attachment retention, MFA policy, history.
* T4 HELD, not designable now (rows 26-29): no permission rule; needs a `PageDef` extension request (R-C31-2).
* T5 HELD, not routed or not built (section 1.2 NOT-in-table list): reopened by the clearance that registers or builds the screen (C1, C2, C3, C5, C11, ...); each such clearance must carry its own "Learning coverage" row naming the page id (tracker, section 11).

### 3.2 Per-page content specification (what Local writes; applies to every T1-T3 page)
Each page is one `PageAssistance` in `pages/<name>.ts` with: stable `pageId` (pattern `<area>.<screen>` like the existing ids), `featureId` of a NEW `FEATURES` row `implemented: true` only because the route exists on the head being shipped, `availability: "available"`, `contentVersion: 1`, `appliesFrom` (the release that first contains the route; to be read from the repository, never guessed), `sources` (SRS section, decision id or `docs/PHASE-*.md` actually read by the author), `review: { status: "UNREVIEWED", accountingReviewer: "", editorialReviewer: "", reviewedOn: "" }` (names are never invented), `what`/`why`/`when` (opening sentences state the business meaning directly, no generic headings, per guide rule 4: «شاشة …: …»), `how` (ordered steps matching the UI labels), `example` (a `lines` example only on ledger-affecting screens; balanced decimal strings; otherwise a story only; any number or code labelled illustrative), `mistakes`, `tips`, `terms` (existing glossary ids first), `related` (existing page ids only), optional `details`.
Hard content rules (binding; each is a review checklist line):
1. Describe only behaviour the screen has today. Read the screen file and its phase document first. Where the screen's write route is gated (501) or closed by decision (D-214), the content says the action may not be available in the current setup and never describes posting, allocation or activation as working.
2. No invented accounting rule, numbering rule, tax rule, legal statement or permission code. Permission names appear only as the route's quoted rule where a related link needs it; user-facing text says "if you have the permission" and never names a code.
3. Arabic and English written natively, same number of list items, same meaning; terminology equals the UI label and `docs/QA/GLOSSARY.md`: «المواد» (never «الأصناف»), «المستودعات» (never «مخازن»), «المخزون», «مستندات حركة المخزون», «دفتر الأستاذ العام» vs «كشف حساب», «ميزان المراجعة»; product name «حسم»/HASM only.
4. A related link is a plain `pageId` of an existing registry row; the panel renders it only when the user holds the page's permission (existing behaviour; reviewer verifies), otherwise plain text.
5. No excluded educational concept (course, lesson plan, quiz, exam, certificate, sandbox, progress, academy) and no AI wording.
6. Short by default; long material goes to `details`.

### 3.3 States of Learning Mode on any screen (existing machinery; this clearance adds none and changes none)
| State | Condition | Rendering | Source |
|---|---|---|---|
| L0 off | `learningMode` off (default) | Learning slot says optional assistance is off and offers the preferences; nothing from the lesson chunk is requested | `UI-SLICE-6A` |
| L1 covered | page has `ASSISTANCE` entry, feature implemented, availability available | lesson in the panel | `getAssistance` |
| L2 uncovered | no entry (today: the 29 routes of 1.2) | `learning.none` | `LearningPanel.tsx:91` |
| L3 unavailable | feature not available in the edition/release | `learning.unavailable` | same |
| L4 link denied | related page the user cannot open | plain text, never a link | guide rule 6 |
After this clearance is implemented, L2 applies only to T4/T5 screens; the target counts are in section 7. A screen never shows a "coming soon" tease and never blocks on missing content.

### 3.4 Non-blocking behaviour (binding for every page and for the panel; D-446/D-447 workspace)
Learning content is shown inside the existing tool region of the adaptive workspace (`.workspace-region-body`); it is non-modal (no `<dialog>`, no focus trap, no focus stealing on page change: the panel scrolls itself to the top on `pageId` change, nothing else moves focus), never changes form input, selection, filters or focus of the business screen, never saves, posts, approves or deletes, and loads lazily so a covered screen costs nothing while Learning Mode is off. Content length stays within `LIMITS`; a lesson never forces the business form below the fold at 960x600 (the panel region scrolls, the screen does not).

## 4. Bilingual (AR RTL / EN LTR) content rules
* `ar` is right-to-left, `en` left-to-right; the panel inherits the document direction; mixed text (an account code, a decimal amount, `HASM`) keeps its own direction via the existing bidi handling and is never reordered by content. Numbers in examples are decimal strings with the same digits in both languages unless the existing catalogue convention differs (reviewer checks against a shipped lesson).
* Every key appears in both languages; the content check enforces presence, script sanity (Arabic in `ar`, Latin in `en`) and equal list lengths.
* Arabic style follows the shipped lessons («شاشة …: …» opening), the glossary status of each term (approved terms are never varied; "shipped" terms are not changed here), and the editorial standard of the existing lesson review records (`docs/review-records/PR-429-editorial-review-*.md`, `pr-310-w3-s1-learning-content.md`).
* No machine-pasted translation. The independent editorial reviewer reads Arabic and English side by side. No human sign-off is claimed (V-5/V-6).

## 5. Strings
No new catalogue key, no `t()` call and no `.tsx` change is required by the content work packages: lesson text is typed data in `learning/pages/*.ts`, not catalogue strings. Therefore nothing here can create a literal `t()` before catalogue registration. If OQ-C31-1 is answered "show review status", the keys needed would be drafted in a revision, held until the catalogue registration merge, and are NOT drafted now. `check-qa.js` was run on the tree with this document (result "check-qa OK"; brand-only over catalogues, it says nothing about language quality; this change adds no catalogue string); the content files are covered by the glossary forbidden-variant test, which Local runs on the real change.

## 6. Ship gate (explicit, fail-closed) and Local work packages
### 6.1 Ship gate (every content slice; failing any item blocks the merge of that slice)
1. Every statement traces to implemented behaviour (screen, API, phase doc) and to SRS/decision ids in `sources`; no invented rule (guide section "Content accuracy review").
2. An INDEPENDENT accounting-aware review (separate agent, full diff, recorded in `docs/review-records/`; reviewer model per tier as fixed in 3.1: Sonnet accounting-aware for T1 and T3 with escalation to Opus when a page goes beyond describing the screen, Opus for T2; the record names the model family and the reason) AND an independent Arabic/English editorial review are recorded. The records say "model-based, not human sign-off" unless a human review exists.
3. `review` blocks stay `UNREVIEWED` with empty reviewer names until a human review is recorded (V-6); content is never presented as reviewed by a person.
4. `content.test.ts`, glossary test, `check-qa.js`, typecheck and production build pass; counts reported (`PAGES` = 17 + added; `ASSISTANCE` equal to page files).
5. No route, permission or catalogue change hidden in the slice; a link to a page the viewer cannot open is plain text.
6. Panel evidence: the geometry test of section 7 is generic over the panel and runs for a representative sample of added pages (at least one per tier, plus the page with the longest lesson of the slice), AR RTL and EN LTR at 1920x1080, 1366x768, 960x600, Learning alone and with calculator and Information Panel; per-page evidence beyond the sample is the content-length check (`LIMITS`) of `content.test.ts`; screenshots of the sample opened and inspected (section 8).
7. Fail-closed: a page whose screen is gated or whose behaviour cannot be verified from source is NOT written (it stays L2); never "best-guess" text.

### 6.2 Work packages (paths relative to `src/frontend/apps/web/src/learning/` unless stated)
| WP | Content | Files | Status |
|---|---|---|---|
| WP-C31-1 | Coverage ratchet test: collects the full route set from BOTH sources, `readRoutes()` (`screenHarness.ts`, the literal `App.tsx` routes) AND `registeredRoutes()` (`screenRegistry.tsx`, the SP-3 mechanism through which C1 registers screens; empty at the head `56a809fd7`, so the test passes today) and asserts that the set of routes without a page (`PAGES`) equals the exact documented gap list (rows 1-29 of 1.2), so a NEW route, whether added as a literal `App.tsx` route or through a registered screen, cannot appear without either a page or a conscious update of the list. The red/green pair covers one literal route and one registered route (a fixture screen passed to `registeredRoutes(screens)`, whose parameter is injectable). It adds no content and no import of reserved files. Process note (not a test): the list is edited by each content WP and shrinks as WPs land; a test cannot assert monotonic shrinkage without history | `coverage.test.ts` (NEW) | RELEASABLE now (new file only; imports only `../screenHarness`, `../screenRegistry` and `./registry`/`./index`; no `t()` literal). Risk: a concurrent route PR must update the list: stated in the test failure message |
| WP-C31-2 | T1 content: 8 page files (cheques, receivables, cash movement, Report Center, stock balances, stocktakes, negative stock, commercial documents) plus 8 `PAGES` rows, 8 `FEATURES` rows, 8 `ASSISTANCE` entries, new glossary terms only if the SRS defines them, edit of the WP-C31-1 list | `pages/<8 new files>`; existing `registry.ts`, `index.ts`, `glossary.ts`, `coverage.test.ts` | HELD: not new-files-only (registration edits of existing shared files in the same change); ship gate 6.1 |
| WP-C31-3 | T2 content: 9 pages (rows 9-17) | as WP-C31-2 | HELD: ship gate with the Opus accounting review; each page also blocked if its screen is gated (6.1 item 7) |
| WP-C31-4 | T3 content: 8 routes, 7 pages (details and details/general share one page only if the adapter clearance of R-C31-2/R-C31-3 provides a multi-route page; until then one page and the second route stays L2) | as WP-C31-2 | HELD: ship gate; R-C31-3 |
| WP-C31-5 | Field-level help and walkthrough tours for T1-T3 pages | `fieldHelp.ts`, `tours/*`, `data-field-help`/`data-tour` attributes in screens | HELD: edits of existing shared and reserved screen files; tours need their own recorded accounting review (A29); no tour is designed here |
| WP-C31-6 | Review-status display (only if OQ-C31-1 = yes) | `AssistancePanel.tsx`/`LearningPanel.tsx`, `messages.learning.ts` | HELD: reserved/existing files, catalogue registration first, fidelity audit |
Sequencing: WP-C31-1 first (any time); content WPs each as ONE change per tier (page files plus registration, together, because `content.test.ts` fails on an unregistered page file); order T1, T2, T3. Content work never waits for the Local SDK or on backend work.

## 7. Acceptance criteria (measurable)
Released WP-C31-1: (1) the test passes at the head and FAILS when a route is added without a page or list entry, both as a literal `App.tsx` route and as a registered screen via `registeredRoutes(screens)` (a red/green pair is shown for each path); (2) the gap list in the test equals rows 1-29 of 1.2 (29 routes); (3) no import of `lw/index.ts`, `index.ts` (api-client), `clientTransport.ts`, `components.tsx`; (4) no `t()` literal.
For each content slice (counts are targets, reported by Local): (5) `PAGES.length` = 17 + pages added; every added page has `ar` and `en` for every field, equal list lengths, within `LIMITS`; (6) uncovered ROUTES after T1/T2/T3 = 29 - routes covered, where routes covered = pages added, plus 1 if a multi-route page exists for `/company/details` and `/company/details/general` (without it, 24 pages cover 24 routes and 5 routes remain: 4 T4 and `/company/details/general`; with it, 24 pages cover 25 routes and 4 T4 routes remain); T4/T5 remain; (7) every added `related` link resolves and carries the route's full permission rule (existing test); (8) examples with `lines` balance exactly; (9) glossary forbidden variants absent (existing test); (10) every added page file shows `review.status = UNREVIEWED` with empty names.
Panel (per added page; measured with `getBoundingClientRect`; AR RTL and EN LTR; 1920x1080, 1366x768, 960x600; tool states: Learning alone; Learning + calculator side-docked; Learning + calculator + Information Panel; navigation expanded and collapsed): C31-G1 (the geometry criteria C31-G1..G7 are asserted by one generic test over the panel and sampled per 6.1 item 6) panel and the business screen both fully inside the content area, no clipping, no overlap with the tool column, no unintended horizontal page scroll; C31-G2 at 960x600 the screen's primary action row and record identity remain visible (D-446/D-447) while Learning is open; C31-G3 the lesson text never truncates (no ellipsis; `scrollWidth <= clientWidth`), long text scrolls inside the panel region; C31-G4 unsaved input, selection, filters and focus of the business form are unchanged after opening and closing Learning, after switching language and after switching page inside the panel (A6; test types a value, toggles, asserts); C31-G5 focus never moves into the panel on page change, panel is non-modal (no `<dialog>`, no trap), keyboard reachable, headings in logical order, target size >= 24x24 px, contrast >= 4.5:1 (WCAG 2.2 AA); C31-G6 Web and Tauri identical (A7: same component, same data, no platform branch); C31-G7 with `learningMode` off nothing of the lesson chunk is requested (the existing lazy-chunk counters in `learningCombinations.test.tsx` and `learningPreferences.test.tsx` keep passing). Baselines are never created merely to make a test pass.

## 8. Evidence Local must attach
Requirement-to-test traceability (criterion to test name); files changed with the statement that WP-C31-1 touched only its new file; counts (executed, passed, skipped); layers separately (source, browser mock, real backend, native Windows/Tauri: NOT VERIFIED without native evidence); the geometry table of section 7 (three sizes, two locales, tool states); screenshots in both locales for the sample of 6.1 item 6 (at least one T1, one T2 and one T3 page) opened and inspected; review records (accounting and editorial) naming the diff and the reviewer's model family, stating they are not human sign-off; `content.test.ts`, glossary test, `check-qa.js` output. There is NO Codex reference screenshot specific to these pages (the Learning panel is the Revision 3 Final baseline, `A`): the comparison is against the existing panel with the lesson of a covered page, the design gate stays open and any deviation is stated, not treated as accepted.

## 9. OWNER QUESTIONS (one consolidated set; recommendation first; silence leaves the item as recommended; none authorizes SQL, activation or a gate change)
| Id | Question | Recommendation and consequence |
|---|---|---|
| OQ-C31-1 | Should the panel show to users that a lesson is "not yet reviewed by a person" (V-6 states no human sign-off exists and the data carries `UNREVIEWED`)? | Recommend NO UI change now (silence = no): the V-6 release gate controls "reviewed" claims; a visible notice is possible later as WP-C31-6 with catalogue keys. If yes, honest wording for every unreviewed lesson is required. |
| OQ-C31-2 | Who performs the human accounting and Arabic editorial review required by V-5/V-6 (owner or a named accountant), and for which release? | Recommend: record the reviewer once per content version in the `review` block; until then every lesson ships as UNREVIEWED and no release note says "reviewed". Does not block development. |
| OQ-C31-3 | Priority of tiers T1 then T2 then T3? | Recommend yes (default; silence = yes). |
No owner decision is required for the content slices themselves; the content adds no accounting rule. Tax text (Taxes screen) stays strictly descriptive of the screen because Q-TAX is open.

## 10. Requests and open items
| Id | To | Item |
|---|---|---|
| R-C31-1 | Local | Implement WP-C31-1 now (new file only); then content tiers per section 6, one change per tier. |
| R-C31-2 | Cloud / Local (shared file) | Permission-less routes (Home, `/account/notes`, `/account/security`, `/admin/party-proposals`) cannot be `PageDef`s. Request a small `types.ts`/`content.test.ts` extension (an explicit `access: "signed-in" | "central-admin"` alternative checked against the route) in an adapter clearance; no page is written before it exists. |
| R-C31-3 | Cloud / Local (shared file) | Same shared-file class as R-C31-2 and part of the SAME adapter clearance: `/company/details` and `/company/details/general` (one screen, two paths) can map to one lesson only if `PageDef` gains a multi-route form, because `content.test.ts` ("unique ids and routes") and `pageIdForRoute` (`.find` by single route) forbid an alias today and both need an edit of `types.ts`/`registry.ts`. Until then one page and the second route stays L2 (see acceptance criterion 6). Local does not decide this alone. |
| R-C31-4 | Independent reviewer | Accounting review (T2 Opus-class) and Arabic/English editorial review per slice, recorded in `docs/review-records/`. |
| R-C31-5 | Clearance authors C1, C2, C3, C5, C11 and later | Each names the Learning page id and tier of the screen it routes (T5 rows). |
NOT VERIFIED: any implementation, rendered panel at the three sizes, native Windows/Tauri, contrast, the accounting accuracy and Arabic quality of any future text, the `appliesFrom` release of each route, which phase documents exist for each T1-T3 screen (the author must read them), whether `learning.none` is the only L2 rendering at runtime, the behaviour of the panel with unreviewed content in production, and the behaviour of the WP-C31-1 test with a non-empty `REGISTERED_SCREENS` beyond the injected fixture (`readRoutes()` does NOT read `registeredRoutes()`; revision 2 makes the test iterate both).

## 11. Proposed tracker rows (text only; the lead enters them in `docs/COORDINATION.md`)
`C31-W1` WP-C31-1 coverage ratchet test (Local; releasable; new file only `learning/coverage.test.ts`); `C31-H1` WP-C31-2/3/4 content tiers T1/T2/T3 (HELD: registration edits of shared files in the same change; ship gate 6.1); `C31-H2` WP-C31-5 field help and tours (HELD); `C31-H3` WP-C31-6 review-status display (HELD; only if OQ-C31-1 = yes); `C31-R` requests R-C31-1..5; `C31-Q` OQ-C31-1..3 (consolidated in section 9). Dependent clearances to cite this one: C1, C2, C3, C5, C11, C14, C19, C20.

## 12. Design-basis labels and revision history
Labels: route list, access rules, `PAGES`/`FEATURES`/`ASSISTANCE` counts, tours, field-help scope, content-test rules, limits, existing keys, panel states: BASELINE-DERIVED / CONTRACT-DERIVED (sections 1.1-1.4, read from source at the base above). Tiers, the content specification, ship gate, work packages and acceptance numbers: `proposal` / `derived, needs fidelity review`. Nothing here is an approved Codex design; the Learning panel baseline is the Revision 3 Final package ("A") and its UI is unchanged by this clearance.
| Revision | Date | Change |
|---|---|---|
| 1 | 2026-12-17 | First issue. Coverage facts read from source at `56a809fd7`: 17 pages, 2 tours, 1 field-help page, 29 uncovered routes. |
| 2 | 2026-12-17 | Revision after the independent review of revision 1 (`docs/review-records/design-clearance-c31-review-2026-12-17.md` at `57c9779bd015`: 0 Critical, 0 High, 2 Medium, 5 Low). M-1: WP-C31-1 also iterates `registeredRoutes()`, criterion (1) and the NOT VERIFIED item corrected. M-2: reviewer model fixed per T1 row and per tier (3.1, 6.1 item 2). L-1: vacuous `assistanceRequired` clause dropped, monotonic shrinkage restated as a process note. L-2: lazy-chunk tests cited by file. L-3: R-C31-3 routed into the R-C31-2 adapter clearance, acceptance arithmetic (6) fixed. L-4: geometry evidence reconciled (generic test, sampled per tier). L-5: queue file branch named. |
| (next) | | Delta review of revision 2. |
