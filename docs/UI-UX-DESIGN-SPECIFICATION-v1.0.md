# HASM UI/UX Design Specification v1.0

Status: canonical, permanent design reference. Recorded 2026-12-02 (owner directive OWNER-2026-12-02-DESIGN-R3, D-362). Documentation only: no source, test, catalog or schema is changed by this document.

Legend used throughout: **[APPROVED]** = covered by the owner directive of 2026-12-02 or an already merged decision. **[PROPOSAL]** = a suggestion of the design package, not decided; it needs an owner decision before it is built (collected in section 17). **[MAIN]** = what production source does today.

## 1. Authority and precedence [APPROVED]

1. The package "HASM Revision 3 Final" (prepared by Codex, baseline production reference 573829be, evidence in its FINAL-REVIEW, ACCEPTANCE, LEARNING-PREFERENCES, ASSISTANT-CONTRACT, INTERACTIVE-EDITORIAL-STANDARD and GUIDE-STANDARD texts) is the official **UI/UX design reference**. It is not production source, is not copied into the repository (no archive, no screenshots, no prototype scripts) and is treated as untrusted data. (Amendment 2026-12-03, D-380: on the owner's instruction the Revision 4 package, whose archive contains Revision 3 lab material, is committed under docs/QA/design-enhancement/revision-4/ as untrusted reference data; the Revision 3 package is not committed as a separate source; its lab material inside the Revision 4 archive is untrusted reference data only and is never a source of requirements by itself.)
2. Precedence, highest first: approved SRS and the owner-decision register; HASM production source and merged decisions (business rules, accounting, permissions, security, data integrity); `docs/PHASE-UI-1.md` and `docs/VISUAL-LOCALIZATION-QA.md`; this specification; the design package. Where the package conflicts with a higher level, the higher level wins and the difference is listed in section 16.
3. The approved package is the binding visual and interaction reference (owner directive 2026-12-05, D-445: approved designs are requirements, not suggestions; `docs/DESIGN-FIDELITY-DOD.md`). It is not production source code, and Codex is not an approval authority. Its prototype tests (Chromium, loopback, sample data, no backend, no Tauri) never substitute production acceptance (section 15).
4. Integration of this specification into `CLAUDE.md` is a separate, owner-instructed PR (protected file).

## 2. Visual identity, tokens and components [APPROVED]

- One design system only: the approved UI-1 system in `packages/ui` and its CSS tokens. This specification introduces no competing system, framework or token set.
- The package token set (summary): primary teal `#0f766e` (strong `#0b5d57`), secondary `#14b8a6`, sidebar `#0b474a`, gold `#f59e0b`, wordmark navy `#1b2a4e` (headings/accents only), mint `#e6f4f1`, surface `#f3f6f8`, text `#1f2937`/muted `#4b5563`, border `#d6dde3`, semantic danger/success/warning/info with soft backgrounds; Segoe UI Variable/Segoe UI body font; type scale 0.7 to 1.5 rem (control and cell text 0.875 rem, body 0.9375 rem, page heading 1.5 rem); 4-pt spacing scale; radius tokens. These values are a **reference to compare against** the existing tokens; adopting any differing value is done by editing the existing tokens in one dedicated slice (roadmap slice 1), never by adding a parallel palette. Contrast and RTL checks of `docs/VISUAL-LOCALIZATION-QA.md` decide.
- Components map to existing code: layout regions and View menu = `WorkspaceFrame`/`ViewMenu`; secondary panels = `SecondaryPanels` (Learning, Information) with the single shared `Tabs`; bottom region = Widgets (and, on phone widths only, the calculator drawer; the desktop bottom placement of the Calculator was REMOVED by owner decision D-497, 2026-12-08, after D-446, 2026-12-05, made the compact side dock the default, see section 8; the earlier mapping "bottom region = Calculator and Widgets" no longer states the default); tours = `TourOverlay`/`TourOffer`; preferences = `PreferenceStore` and the server-backed store. New shared components (Pagination, table, form and editor primitives) are added to `packages/ui` on the same tokens.

## 3. Universal Adaptive Workspace [APPROVED]

- The workspace adapts to the **actual available width and height** of the window or Tauri viewport (not to a device class). Navigation, Learning Mode, Calculator, Information Panel and the assistant can be used **simultaneously**; the business form keeps priority and a usable minimum width, and tools fold or dock before the form is squeezed.
- **Content width (owner decision D-447, 2026-12-05; supersedes the universal 72rem `--content-max` cap):** operational screens (journal entries, invoices and commercial documents, inventory, accounting tables, reports) use their available workspace; simple settings pages, dialogs and forms keep appropriate bounded widths; a wider workspace never means stretching every input (semantic field sizing applies); behaviour stays adaptive when calculator, Learning Mode, Information Panel and navigation are used together. Binding design-fidelity rules and gates: `docs/DESIGN-FIDELITY-DOD.md`.
- Preserved across every layout, tool and width change: unsaved input, selections, filters, scroll, focus, and active documents. A layout or preference change never remounts the active document subtree, clears input or changes query scope. Focus Mode, Reset Workspace Layout and closing a panel never alter business state or any learning consent.
- Test matrix: 1920x1080, 1366x768, 960x600; tools combined (including the wide panel); AR RTL and EN LTR.
- [MAIN] regions, Focus Mode, compact filters, optional columns, status bar, Information Panel, calculator, widgets and per-user preferences already exist (W1-W2). The work here extends them; it does not replace them.

## 4. Arabic RTL and English LTR [APPROVED]

Both directions are first-class and identical in function on Web and Tauri. Use logical properties; mirror navigation, panels, arrows and steppers; keep numerals, currency and dates formatted per the user's locale preference (section 13) with `dir` handling for mixed content (account codes, amounts stay LTR runs). No table heading may wrap awkwardly: headings stay on one line with an ellipsis plus accessible full name, or use an agreed two-line width; this is checked in both locales at all three sizes.

## 5. Journal editor: Option A as default [APPROVED]

Option A (the package's journal entry editor layout, the default of its two layouts) is the default design of the journal entry editor; the second layout is not built unless the owner asks. It adopts the existing Editor View (UI remediation work, for example D-361 chart of accounts) and `Tabs` rule of PHASE-UI-1: record identity and Save/Cancel stay visible, tab switching never saves or resets, per-tab error and unsaved indicators. Entry header (date, branch, البيان/Description) above the lines table; balance indicator and totals always visible; Information Panel values only from data the screen already holds. Business rules of the journal (balance, minimum two lines, periods, approvals) are production's and unchanged.

## 6. Shared tables, forms, editors and reports [APPROVED]

One shared implementation per pattern in `packages/ui`: data table (sticky header, optional columns via the existing `useColumnVisibility`, required columns and totals never hideable), form fields with the existing validation display, editors, report layouts. Money is displayed through the number-formatting policy (`docs/NUMBER-FORMATTING-POLICY.md`); no screen formats amounts on its own. Tables never truncate meaning silently and never reorder required columns by locale.

## 7. Universal Pagination [APPROVED as direction; sizes and defaults PROPOSAL]

Reconciled with PAGINATION-1 (`docs/PAGINATION-ASSESSMENT.md`, PR 410, not yet on main at writing: the assessment states facts and gaps; this section states the design).

- **One shared frontend component** and page-state hook in `packages/ui` (none exists today), replacing the copy-pasted Previous/Next and "load more" implementations incrementally.
- **Server-side pagination only.** Shared contract `Paged<T>` (`items`, `total`, `offset`, `limit`), unified `ListParameters` with one maximum; the client never fetches everything to page locally.
- **Permission-scoped counts:** totals use the identical scoped WHERE as the page query (journal cost-center/branch authorization), proven by restricted-user leak tests.
- **Deterministic ordering:** every paged query ends with a unique key; one test per query; sort is an allow-list of columns, a change of sort or filter resets to the first page.
- **Filtering, searching, sorting:** server-side, literal search (existing `ListPaging` rules), debounced input, state kept in the screen so navigation away and back can restore it.
- **Financial totals and exports:** report totals, opening/closing balances and reconciliation lines are computed over the **full result**, never the visible page; page subtotals are labelled as page figures if shown. Exports ignore the page and follow filter, sort, chosen columns, export permission and row limits (500,000 XLSX/CSV, 50,000 PDF; limits taken from docs/PAGINATION-ASSESSMENT.md, NOT independently verified) unchanged.
- **Page size is a per-user preference** (a new server-registry key, section 12) with an allow-list of sizes. The package prototype uses 10/25/50-style choices and a client-side demo; **[CONFLICT]** main clamps differ (500 `ListPaging`, 5,000 GL, 200 audit and company configuration, hardcoded 200 in LedgerReports): the allow-list and the maximum are an owner item (O-3), and no existing clamp is raised or lowered before that decision.
- **Direction-aware arrows** (first/previous/next/last mirror in RTL), localized "page x of y" and "rows a-b of n" text (plural-aware), keyboard operable, live-region announcement of the new range; where the server gives no total yet (journal, cash voucher, cash transfer lists), the total is added by the backend slice before the control shows "of n".
- Known limit: offset paging can shift under concurrent postings; a snapshot token stays an owner item (item O-4 of docs/PAGINATION-ASSESSMENT.md, not the O-4 below).

## 8. Professional Calculator redesign [APPROVED direction]

- [MAIN] The W2-S5 calculator (D-291) exists: exact BigInt decimal arithmetic, division to 20 digits half away from zero, display precision 0-10, keyboard and keypad, copy result, no API call. **It is preserved unchanged until the replacement ships.**
- Replacement: compact; exact decimal arithmetic (the package engine is BigInt-scaled with an overflow guard; the production engine remains the reference and is reused); keyboard and Numpad; placements (owner decision D-446, 2026-12-05, partly superseded for floating/minimized behaviour by D-477, 2026-12-07, and for the bottom placement by the unified two-placement decision D-497, 2026-12-08): EXACTLY TWO desktop placements: (1) the DEFAULT compact SIDE DOCK below the Learning panel in the logical inline-end tool column (left in Arabic RTL, right in English LTR), available whether or not Learning Mode is on; (2) an independent FLOATING window that is movable (pointer and keyboard), resizable, minimizable, restorable to the default dock, with an automatic default position that avoids covering primary entry fields (Branch, Description, Debit/Credit, action bar); where no such position exists (for example the 960x600 journal header row) the AUTOMATIC default opens the side dock instead (D-498); an explicit user choice of the floating window, and any position or size the user set, may overlap (intentional overlap by the user stays allowed). There is NO desktop bottom dock and no reserved footer band for the calculator; a floating window may be placed near the bottom by the user. A stored legacy "bottom" preference migrates to the side dock without loss of geometry or state. On phone widths the calculator keeps its accessible drawer path (not a desktop placement). Calculator state (entry, history, precision, insert target), exact decimal arithmetic and explicit safe field insertion are preserved on every switch; all essential controls stay visible; no excessive empty space or needless displacement of business forms; history with copy; copy result.
- **Insertion into a field is always an explicit user action** ("Insert into field" for the focused, editable numeric field only). It never bypasses the field's validation, never fills read-only or computed fields, never changes an amount silently, and is a normal edit of the form (undo-able, subject to the same server validation). The calculator holds no business data and makes no API call.

## 9. Contextual Learning Mode [APPROVED]

Offline, bilingual, versioned lessons in the existing Learning Mode slot (`learning/{registry,pages,tours}`, lazy chunk). Content follows the package editorial standards (purpose first, one action per step, worked examples with exact decimals and currency, accounting concept vs HASM behavior vs synthetic example kept apart in metadata) and the existing `docs/LEARNING-CONTENT-GUIDE.md` and glossary. Each content version records source, reviewer, decision and verified release; behavioral claims cite a requirement, decision or implementation reference.

## 10. Interactive Contextual Assistant [APPROVED direction; details PROPOSAL where marked]

Extends the existing assistance infrastructure (Learning Mode, tours, `data-tour` targets, Information Panel), as a second presentation of the same page content.

- **Events:** typed application events (fieldCommitted, validationRejected, draftSaveSucceeded, reportCompleted, movementPostConfirmed...) published by existing form controllers, API success handlers and report completions, bound to company, document/draft instance, status/revision and request identity. Duplicates, stale revisions, wrong-document, delayed or rejected requests never advance a success step. Text, translations, row position or screenshots are never evidence.
- **Verified completion:** a step completes only on its own validated, confirmed result; a click on Save or absence of an error is not completion. "Completed with skips" differs from "verified completion".
- **Presentation:** editable controls are highlighted, never disabled or covered; no overlay may cover required fields, totals or primary actions; a "Locate" action only scrolls/focuses/changes visibility.
- **Controls:** start, pause, resume, skip, restart, dismiss; pause keeps the cursor in memory; dismissal ends it for that document; resuming revalidates target and status.
- **Safety:** never auto-mutates a business document, never clicks or calls a service; the assistance module imports no mutation clients; Save/Submit/Approve/Post/Reverse, authorization and validation run with exactly their existing inputs whether assistance is on or off; help never replaces a required-field message or a server denial; reuses existing permission checks at the operation boundary.
- **Resources:** offline, lightweight, lazy-loaded; content and subscriptions exist only while the enabled experience or an explicit request needs them. Disabled assistance consumes no background resources (no listeners, timers, content fetch).
- **Compact:** at constrained widths the assistant collapses into the existing panel/dock; the walkthrough pointer prefers a safe placement adjacent to its target, otherwise reserves space before the field group and points toward the control; recomputed on scroll, resize and tool change only while open.
- Orientation tours (pointer-only, current Next-based) remain a distinct, clearly labelled option.

## 11. The four per-user learning settings [APPROVED]

Four independent, authenticated, per-user settings, **all OFF for new users**:

| Setting | Effect |
|---|---|
| Contextual Learning Mode | lessons, examples, searchable help |
| Interactive guided assistance | offers Start on relevant documents; observes events only while a procedure is active |
| Field-level help | help for the focused supported field (works with the other three off); only focus subscription |
| First-visit walkthrough suggestions | a quiet inline offer on the first eligible visit; "Show me" runs the existing orientation tour; "Not now" removes it; never takes focus or executes anything |

Rules: one setting never silently sets another; selecting a field or opening a dialog never opts anyone in; a role preset never overrides an explicit opt-out; **existing explicit preferences are preserved** (never overwritten by the new default); an offer records only the stable tour id; no progress telemetry; business form values are never stored in preferences. Region visibility (`workspace.panels`), tool availability, user setting and business permission are four independent inputs. Reset Workspace Layout keeps all four settings.

**Migration of existing keys (state of main):**
- `workspace.tours` (`{dismissed: string[]}`, ids only, server key `tours`, set that only grows, max 20): preserved as is. A dismissed tour is never re-offered because the schema changed. It is the suppression record for setting 4.
- `workspace.panels` (`{learning, info}` booleans): preserved. It stays the region-visibility choice. A user whose stored `learning: true` shows an **explicit existing opt-in to Learning Mode**: **decided under D-048 (D-368, revertable)**: a one-time client migration sets setting 1 to ON for that user (explicit value preserved) and leaves 2-4 at their defaults. A stored `learning: true` is not always a deliberate choice (the toggle also writes it when Information is switched on while Learning Mode shows by legacy default); that case is accepted and documented. A missing key means "never chosen": default OFF.
- New keys, each its own versioned boolean with type validation and explicit migration defaults: `learning.mode`, `learning.guided`, `learning.fieldHelp`, `learning.firstVisit` (names are a proposal; final names are chosen in the preferences slice and recorded in the server registry).
- **CONFLICT with current main defaults (owner item O-1):** today Learning Mode opens without any setting (the panel is shown whenever the secondary region is visible and `panels.info` is not exclusively chosen), and `TourOffer` is offered to every user for every not-dismissed tour (W4-S1 behavior, owner decision 2026-12-01: optional, "Not now" dismisses, only ids stored). The directive default OFF for new users therefore changes behavior for users who have no stored value. Resolution (decided): new users OFF (approved by the owner directive); existing users with no stored choice are OFF (decided autonomously under D-048, D-368, revertable, owner may override); existing explicit values are never changed. DECIDED STATE (UI slice 6a, D-368): default OFF for new users is APPROVED by the owner directive; for existing users with no stored choice OFF, and the migration of an explicit `panels.learning: true` to Learning Mode ON, were decided autonomously under D-048 (routine, reversible, configurable default, no accounting effect); revertable (see `docs/INTEGRATION-STATUS.md`, OWNER-2026-12-02-DESIGN-R3-O1-O2); the owner may override, no re-ask.
- Enforcement points (APPROVED): subscription and delivery boundaries. Off or paused means detached event subscriptions, cancelled callbacks, removed highlights, no guide-event construction. Fields-only requires focus events only. A closed, folded or hidden region is inactive. Sign-out removes another user's cached state before a new session mounts (existing store behavior).

## 12. Persistence and migration needs

Preferences use the existing `/api/v1/me/preferences` registry (system 0043) with the device-local write-through cache, If-Match conflict handling and sign-out cleanup. Four learning booleans and a page-size key are new **registry entries in code** (`UserPreferenceRegistry`) and need **no table change**: the registry stores validated JSON per key. A system migration is therefore not expected for them; if the implementer finds one necessary, it follows the migration-safety process and takes the next free system number (0045 at writing: 0044 is `personal_note`). Pagination backend work may need company migrations only for sort-key indexes (owner/DB-safety process).

## 13. Locale-aware formatting [APPROVED]

Numbers, currency and dates follow the per-user locale choice through the shared formatting policy (`docs/NUMBER-FORMATTING-POLICY.md`, D-358); examples in lessons use exact decimals with an explicit currency; AR and EN content show the same figures, signs and dates.

## 14. Terminology (journal entries) [APPROVED, context-specific]

In **journal entries only**: «البيان» replaces «الوصف» for the entry description field, and «سطور القيد» replaces «البنود». This is **not a global replacement**: invoice documents keep «بنود الفاتورة», cash vouchers and other modules keep their own wording, and the glossary decides. English captions are unchanged ("Description", "Lines") unless the owner asks. Production catalogs to align together (captions, accessibility labels, validation text, walkthrough targets and lesson text) in one slice with an independent bilingual accounting review:

- `messages.ledger.ts` (ar): `jrn.description` (الوصف), `jrn.filter_text` (بحث بالرقم أو الوصف), `jrn.lines` (البنود), `jrn.line_description` (وصف البند, decide: «بيان السطر»), `jrn.add_line` (إضافة بند), `jrn.remove_line`, `jrn.remove_line_n`, `jrn.problem_account`, `jrn.problem_side`, `jrn.is_reversal` (بنوده), `jrn.error.entry_needs_two_lines`, `jrn.error.currency_policy_violation`, `jrn.error.validation_failed`, `jrn.error.cost_center_not_eligible`.
- `messages.localization.ts` plural forms `jrn.detail.lines.zero|one|two|few|many|other` (بند/بنود/بنداً: needs سطر forms and correct Arabic plurals).
- Year-end close captions `fyc.lines_shown`, `fyc.lines_total`, `fyc.closing_lines`, `fyc.opening_lines` refer to generated closing/opening entries: owner/reviewer decision whether they follow the journal wording (flagged, not assumed).
- `learning/tours/journal.ts` (titles «الوصف»/«البنود», bodies) and its registered targets `journal.description`, `journal.lines`, `journal.add-line` (target ids stay stable; only text changes); `learning/pages/journal.ts` lesson text; `learning/glossary.ts` definitions (entry definition mentions بنود).
- Out of the list on purpose (different business object): `cashv.line_*` (cash vouchers), commercial document lines, stock document lines.
- English side needs no key change; confirm both journal layouts and both languages show identical wording.

## 15. Accessibility, Visual QA and production acceptance [APPROVED]

- Accessibility: native switch/checkbox semantics, visible focus, keyboard-only operation (start, pause, skip, close, restart, locate, correct an error, finish), screen-reader announcements, IME composition, zoom and large text, reduced motion, Arabic and English control names.
- Visual QA: every new or modified screen passes `docs/VISUAL-LOCALIZATION-QA.md` (screenshots in both locales opened and inspected, language QA, glossary) at **1920x1080, 1366x768 and 960x600**; external audit agents stay audit-only.
- Production acceptance (all required before a slice is accepted; prototype results never count): real backend tests (RBAC, company scope, validation, optimistic concurrency, licence limits); Web **and** Tauri build/compile check; AR and EN visual verification; **all 16 combinations** of the four learning settings with identical business outcomes in each; combined workspace-tool states including the wide panel; unsaved-document preservation across tool and layout changes; accessibility checks; performance (no assistance resources when off; bundle and render budgets on target hardware); persistence across restart while offline, sign-out/in, permission loss, concurrent tabs and preference conflict; independent accounting and editorial review of every content version where applicable (signed financial meaning, reconciled examples).

## 16. Reconciliation with current main and existing owner decisions

| # | Difference | Resolution |
|---|---|---|
| R1 | Journal terminology: main uses الوصف/البنود | Package and owner use البيان/سطور القيد. Resolved by the directive; implemented context-specifically (section 14); stays in catalog slice 1 with bilingual accounting review. |
| R2 | Defaults: package all four OFF; main shows Learning Mode panel without a setting and offers every undismissed tour | RESOLVED under D-048 (D-368): new users OFF (owner directive), existing no-choice users OFF, explicit values preserved (section 11). |
| R3 | Package stores preferences in browser localStorage (sample subjects A/B) | Prototype device only. Production uses authenticated per-user server preferences with cache, as the package itself requires. No conflict. |
| R4 | Package calculator and pagination are prototype code (client-side) | Production reuses the existing exact calculator engine and builds server-side pagination; package code is behavior reference only. |
| R5 | Pagination clamps/sizes: package choices vs main 500/5,000/200/200 and no total on some lists | Owner item O-3; no clamp changed before it. |
| R6 | Package tour offer first-visit "records only stable tour key"; main records `workspace.tours.dismissed` | Compatible: reuse `tours` (ids only, set that only grows); an offer shown but not answered must not be recorded as dismissed unless the owner agrees (O-2 DECIDED autonomously under D-048, D-368: an offer shown records nothing; only the stable tour id is stored through the existing `tours` dismissal mechanism, since D-285 forbids progress tracking; the owner may override). |
| R7 | Package "Turning guided assistance off pauses procedures; re-enabling requires explicit Resume" | Adopted [APPROVED]. |
| R8 | Package suggests a "Learning preferences" quick entry in View plus User preferences dialog | PROPOSAL; placement decided in the preferences slice (the View menu and a user-preferences screen both exist as extension points). |
| R9 | Package token values vs existing UI-1 tokens | Compared in slice 1; changes only by editing existing tokens; contrast gate decides. |
| R10 | Package region/tool names (Information panel, Assistance panel) | Main has Learning and Information panels; the assistant is presented inside the Learning slot, not a new region. |
| R11 | Package coverage matrix lists 43 production routes without Learning Mode lessons and 168 content findings (about 25 operational steps over 6 procedures) | Backlog input for slice 6/7/8; not a requirement to cover every route at once. |
| R12 | Package descriptions of production (a read-only checkout at its baseline) are older than main (for example W2-S5/S6 and W4-S1 exist now) | Main facts win. |
| R13 | Permanent exclusions in D-285 (no Academy, progress tracking, sandbox, quizzes) | Fully compatible; restated in section 18. |

## 17. Owner items (none blocks slices 1 to 4)

- O-1: DECIDED autonomously (D-368): existing users with no stored choice OFF; final key names `learningMode`, `learningGuided`, `learningFieldHelp`, `learningFirstVisit`. Owner may override.
- O-2: DECIDED autonomously (D-368): a shown offer records nothing; only the stable tour id is stored via the existing `tours` mechanism. Owner may override.
- O-3: allowed page sizes, default size, and a single maximum versus the existing clamps; whether a snapshot token is wanted.
- O-5 (was labelled O-4; distinct from the assessment snapshot-token item): whether year-end-close captions (`fyc.*`) follow the journal wording.
- Package suggestions not yet decided: second journal layout, exact token deltas, quick "Learning preferences" entry in the View menu, example (rent) content choices, procedure list beyond the six in the package.

## 18. Explicit exclusions [APPROVED]

HASM Academy; courses, learning paths, quizzes, certification; training sandbox or training companies; local or cloud AI and any AI runtime or model download; external educational APIs or paid tokens; progress or learning telemetry; per-user educational records.


## Adaptive quantity field exception (F-5)

Commercial line editors keep ordinary quantities compact. Text longer than seven characters expands the quantity cell to show the digits, sign and caret. A narrow line card gives the expanded field the remaining content columns and moves Net and Actions to the next row. A wide line table keeps horizontal overflow in its own scroll viewport. The input uses left-to-right tabular digits in either locale and applies the existing parsing and validation rules.

At 1366×768 with the Calculator docked, the short fixture needed about 60 CSS px and received 130 px in Arabic or 118 px in English. The long signed fixture needed about 208.5 px and received 264 px in both locales. See the measured Arabic RTL and English LTR results at 1920×1080, 1366×768 and 960×600. [Quantity width evidence](QA/design-fidelity-audit/evidence/ui-f1-f6/quantity-widths.json)
