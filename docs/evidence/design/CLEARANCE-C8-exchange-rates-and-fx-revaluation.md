# CLEARANCE C8: exchange rates and FX revaluation (Part 1 shipped screen delta; Part 2 closing rates, rate sources, classification view, revaluation preview)

Status: design clearance by the Cloud design authority, 2026-12-17, REVISION 3 (revision 2 delta-reviewed: request changes; every finding fixed, section 13), on the tree of `origin/feature/batch-1-2-cloud` @ `58aeb372db45505c07d11b4b51c43c7bb13bb6cb` (branch `claude/design-clearance-c8`). Docs only; no product code. Every fact in section 1 was read from source at that SHA (file:line); nothing was built, run or tested (evidence layer: SOURCE only).

Ownership (owner transition of 2026-12-17): Cloud writes the design and audits fidelity; Local is the sole implementation owner of the former UI-MOD-BATCH-1 frontend files; Cloud and Local backend own the API contract of Part 2. Design standards, protected-file rules and owner-reserved decisions are unchanged. Gate G1 stays OPEN: no approved Codex screen-level design exists for the FX screens (`DESIGN-GAP-INVENTORY` row 10; `PAGE-PATTERNS` row 10), so every layout below is `derived, needs fidelity review` from DS-00/DS-01, PP-4, PP-11 and the shared kit.

## 0. Register record (read first)
* This clearance does not touch `docs/COORDINATION.md`; proposed tracker rows are in section 12.
* Part 1 (the shipped Exchange rates page) can be implemented now by Local: it needs no backend change and no owner decision (section 5).
* Part 2 CANNOT ship today. There is NO HTTP route and NO contract file for FX closing rates, rate sources, classification or revaluation (section 1B). The Part 2 UI is specified so that Local can build the pure files and fake-transport tests now, but the screens stay unreachable until the ship gate of section 3 is met.
* The API in section 7 is a PROPOSAL (not approved). It is a request to Cloud/Local backend (R-C8-1), not a contract of record.
* Nothing here authorizes SQL, a migration, a preset grant, FX posting or activation (D-214, D-254, D-660, D-668 unchanged). No accounting rule is invented: where an approved decision is silent the item is an OWNER QUESTION (section 11).

## 1. What exists today (verified against source)

### 1A. Exchange rates (shipped)
| Fact | Evidence | Meaning for the UI |
|---|---|---|
| Group `/api/v1/company/exchange-rates` is `.RequireAuthorization()`: `GET ""` overview, `GET /history`, `GET /resolve`, `POST ""` enter. | `Hasm.Api/Company/ExchangeRateEndpoints.cs` 20-23; mapped at `Program.cs` 192 | The four routes exist and are all the Part 1 UI may call. |
| Overview returns `direction: "base_per_foreign_unit"`, `baseCurrency`, `baseMinorUnits`, `currencies[{currencyCode,nameEn,minorUnits,latestId,latest}]`, `can.create`. | `ExchangeRateEndpoints.cs` 47; `ExchangeRateService.cs` | Only `nameEn` is served; there is no Arabic currency name (F-6). |
| "Latest" per currency is ordered `valid_from DESC, id DESC LIMIT 1`, so a future-dated rate is "latest". | `ExchangeRateService.cs` overview | The table can show a rate that is not yet effective (F-3). |
| History: `limit ?? 100`, clamped to 1..500. The api-client hard-codes `limit=200`. | `ExchangeRateEndpoints.cs` 55; `ExchangeRateService.cs` 79; `api-client/src/index.ts` 1600-1605 | The page silently shows at most 200 rows (F-2). |
| Resolve: missing `date` -> `400 invalid_date`; missing `currency` -> field `currency/required`; no rate -> `404 rate_missing`. | `ExchangeRateEndpoints.cs` 63; `ExchangeRateManagementService.cs` 29 | `resolveExchangeRate` exists in the api-client but the page never calls it (F-5). |
| Enter: body limit 4 KiB; `If-Match` required (absent -> `428 precondition_required`, malformed -> `400 invalid_if_match`); `400 currency_is_base`, `400 currency_not_enabled`, `412 revision_conflict` (latestId guard), `409 rate_unchanged` (same date and same rate); a correction at the same `valid_from` records `replaces`; success 201 with audit event `ExchangeRateEntered`. | `ExchangeRateEndpoints.cs` 15, 72; `ExchangeRateService.cs` 106-127 | Existing `fx.error.*` covers only some of these (F-7). |
| Validation: currency 3 capital letters; rate via `ExchangeRateValidator` (`required`, `must_be_positive`, `out_of_range`, `too_many_decimals`; max 9,999,999,999.9999999999; scale 10); `validFrom` 2000-01-01..2100-12-31 (`out_of_range`); note trimmed <= 200 (`too_long`); body null -> `body/required`. Map: Invalid -> 400 `{error, fields[]}`, Forbidden -> 403 `forbidden`, NotFound -> 404, Conflict -> 409. | `ExchangeRateModel.cs` | Limits for the form are exactly these. |
| Wire: rate is a 10-decimal string; `validFrom` is `yyyy-MM-dd`; `enteredBy` is a GUID in the payload. JSON reads numbers from strings. | `ExchangeRateEndpoints.cs` (`Fmt`); `Program.cs` 120 | Never show the `enteredBy` GUID; ids stay out of the UI. |
| Permissions: `company.exchangerates` {View, Create}; ordinary resource; held by the Company Administrator preset. Management is company-wide, re-read from the system database on every call. | `PermissionCatalog.cs` 112; `PrivilegedAccess.cs` 80; `ExchangeRateManagementService.cs` | Route `company.exchangerates.view`; Create controls hidden by `can.create`. |
| Page: `pages/ExchangeRates.tsx` (169 lines): `RateForm` (Currency S, Rate M `dir=ltr`, Valid-from S date, Note Fluid max 200), `RoundingSettings` card, latest table `fx-table`, history table `fx-history` with currency Combobox. Route `App.tsx` 122 (`width: "operational"`, permission `company.exchangerates.view`); nav `App.tsx` 212. `useRunner("fx.error.", onSaved)` with NO `fieldScope`. | `ExchangeRates.tsx`; `ledger.test.tsx` ~73-120 | Basis of the Part 1 delta. |
| `field.too_many_decimals` generic text says "More decimal places than this currency allows." | `messages.ledger.ts` 320 / 883 | Wrong for a rate (limit 10, not the currency's minor units) (F-1). |

### 1B. FX closing rates, revaluation (Part 2): backend reality
| Fact | Evidence | Meaning for the UI |
|---|---|---|
| NO HTTP route and NO contract file exists for closing rates, rate sources, classification or revaluation. | grep of `Hasm.Api` (no FX routes); `docs/api-contracts/` has no FX contract | Every Part 2 screen needs the section 7 proposal first. |
| NO production DI registration of `FxRateDecisionService`, `MasterFxClosingRateReadService`, `SqlFxRateSourceStore`, `FxRevaluationService`, `Master2FxPeriodEndPreflight` outside their own files. | grep | Composition is a gate item. |
| Domain contract is inert: `Fx/FxContract.cs` (kinds Spot=1, Closing=2, Estimated=3; statuses Proposed=1, Confirmed=2, Superseded=3, Rejected=4; `FxRevaluationGate` default OFF; block reasons GateOff, SeparationOfDuties, NoApprovedClassification, UnclassifiedAccount, MissingConfirmedClosingRate, InvalidBalance; presentation translation fails closed). | `Ledger/Fx/FxContract.cs` | Revaluation can produce a preview only; posting stays closed (D-214, `fx_residual_treatment_not_decided`). |
| Sourced-rate record: `FxRateRecord(Id, CompanyId, CurrencyCode, Kind, Rate, AsOf, SourceId, SourceReference, EvidenceReference, EstimateNote, EnteredBy, EnteredAtUtc, Status, DecidedBy, DecidedAtUtc, DecisionNote, SupersededBy, PostingRateLink, Revision)`. Limits: name 120, description 1000, reference 200, evidence 200, estimate note 2000, decision note 500, classification basis 500; source code `^[A-Z0-9][A-Z0-9._-]{0,29}$`; strings trimmed. | `Ledger/FxRates/FxRateSourceModel.cs` | Field caps of the Part 2 forms. |
| `ValidateProposal` checks only `Rate <= 0`; it does not call `ExchangeRateValidator`. | `FxRateSourceModel.cs` | The contract must require the central validator (D-556); the UI cannot be the only guard. |
| Decision service: propose / confirm / reject; confirming a closing rate needs `company.exchangerates.closing.approve`; decider must differ from enterer (`fx_independent_decision_required`); reject has no named permission. Supersede: old confirmed -> superseded then new proposed -> confirmed in ONE transaction. | `FxRateDecisionService`, `FxRateSupersedeService` | Maker-checker is real for rates; reject permission is an owner question (Q-C8-4). |
| FXQ-6 refusal seam: `fx_classification_approval_not_enabled`, `fx_spot_confirmation_not_enabled`, `fx_estimated_confirmation_not_enabled`; the approval-code registry is always unregistered. | `FxQ6RefusalSeam` | Spot and estimated confirmation, and classification approval, are refused today and must be shown as such. |
| Closing resolver: exact period-end date, no earlier-date fallback; codes `fx_closing_rate_missing`, `fx_multiple_rates_not_supported`, `fx_rate_invalid`, `fx_rate_not_independently_confirmed`, `fx_estimated_rate_needs_method_note`. | `FxClosingRateResolver` | A missing rate on the exact date BLOCKS the run; the UI never offers "use the previous rate". |
| Read service: `fx_currency_is_base`, `fx_base_currency_missing`, `fx_closing_rate_read_not_authorized`; the actor-authorized entry needs an `IFxClosingRateReadAuthority` adapter from Cloud wiring; estimated rates refused. | `MasterFxClosingRateReadService` | Adapter is a gate item. |
| Remeasurement: delta = target - explicit carrying value supplied by the CALLER from the ledger (D-671, Q-FX-004 option A); typed `RoundingResidual` when foreign is 0 and carrying is not 0; `AlreadyApplied` by run key `company|periodEnd|currency|account|itemOrParty` (`fx_run_key_invalid`). Preflight: max 500 positions (`fx_preflight_too_many_positions`), duplicates (`fx_preflight_duplicate_position`), per-position failure (`fx_preflight_position_failed`); the report carries NO total; posting refusal `fx_residual_treatment_not_decided`. | `MasterFxRemeasurementPreparation`, `Master2FxPeriodEndPreflight` | The preview has no totals, at most 500 positions, and a distinct residual class. |
| Unsupported-scope guard refuses: functional currency, hyperinflation, multiple rate types, OCI, hedge, foreign operation, settlement, difference, advance, presentation, year-end foreign position, s6 tolerance, net investment, unclassified (`fx_account_unclassified`), rate missing / invalid / unconfirmed. | `FxUnsupportedScopeGuard` | One refusal string per code (section 9). |
| Classification: `MasterFxClassificationService` derives from `advance_for_goods`, `receivable_payable`, `foreign_cash_bank`, `audited_attribute`, `stored_approved`; refuses `fx_classification_conflicts_with_contractual_facts`, `fx_classification_actor_is_not_the_approver`. The contractual-fact derivation and the stored approved row are the APPROVED classification basis (FXQ-5 keeps document-type rules; B2-FXS-3; `FxMonetaryClassificationDeriver.cs` 15-30; a derivation that disagrees with the stored row is refused, `MasterFxClassificationService.cs` 24-26); nothing is inferred from names or numbers (D-646 FX-2). The classification row requires BOTH proposer and approver at insert, so 0081 has NO pending-proposal state. | `MasterFxClassificationService`; `FxMonetaryClassificationDeriver`; migration `0081_company_fx_rate_sources.sql` | A two-step classification maker-checker UI is impossible without a backend addition: the classification screen is READ-ONLY in this clearance. |
| Store methods are only AddSource, GetSource, Add, Get, ListForDateAsync (exact date), Update, TryAddClassification, EffectiveAsync. There is NO ListSources, no source update or deactivate, no list or filter of rates, no list of classifications. No audit event number exists for FX decisions (plain DB transactions). | `SqlFxRateSourceStore.cs` (line 14 comment) | Lists need new read methods; decisions need audit events (gate items). |
| Runtime privileges for the four 0081 tables ARE in the catalogue: FxRateSource and FxSourcedRate and FxAccountClassification SELECT/INSERT, FxRateKind SELECT; column-level UPDATE for source and sourced-rate decision columns. | `CompanyRuntimePrivileges.cs` 262-267, 292-299 | Not a gate item by itself; production activation of 0081 is still NOT authorized (owner Decision 1). |
| Permissions: `company.exchangerates.closing` {Approve} (`PermissionCatalog.cs` 222, privileged by action, in `PermPrereqCodes` 531); `company.fxrevaluation` {Request, Approve} (229; `Cu1Codes` 530); `company.fxclassification` {Configure} (230; privileged resource, `PrivilegedAccess.cs` 47). The Company Administrator preset excludes `PermPrereqCodes` and `Cu1Codes` (line 546): NO preset holds closing.approve, fxrevaluation.* or fxclassification.configure. | `PermissionCatalog.cs`; `PrivilegedAccess.cs` | Part 2 screens are reachable by no real user until the owner grants (Sitting A, D-254). No catalogue code exists for classification approval, spot or estimated confirmation, rate rejection or rate-source maintenance. |
| No FX gain/loss account mapping exists (only the rounding account `roundingAccountId`, `JournalEndpoints.cs` 143). | grep | A journal region or posting cannot be designed (HELD). |
| Frontend transport: OpsTransport is GET/POST/PUT only; the path guard refuses `%2e` dot segments; ids are validated by `guid()`; `OPS_ROUTE_PREFIXES` in `lw/ops/clientTransport.ts` lists bank-reconciliation, print/templates, recurring. | `api-client/src/lw/ops/clientTransport.ts`, `transport.ts` | The proposed `/api/v1/company/fx/` namespace needs exactly one new prefix entry. |

### 1B-1. Terminology (L-6)
The backend and PAGE-PATTERNS row 10 say "remeasurement" (`MasterFxRemeasurementPreparation`); this clearance uses "revaluation" for the same period-end run in every USER-FACING string (AR «إعادة تقييم»). `docs/QA/GLOSSARY.md` holds neither term today (row 10 requires entries with independent review BEFORE the screens): Local/glossary owner fixes the one English term; until then G-J stays blocking and the strings below use "revaluation".

### 1C. Consequences
1. Part 1 is releasable now; Part 2 is a specification plus a backend request.
2. The Part 2 UI never invents data: lists, names and flags come from the server (section 7), never from client arithmetic or GUID display.
3. Everything that needs a decision the owner has not given is fail-closed and shown as "not available" with a visible reason, never hidden and never faked.

## 2. What this clearance authorizes and what it cannot
Authorizes: the Part 1 delta (section 5); the Part 2 UI specification (section 6); the API proposal as a request (section 7); the Local work packages of section 10.
Cannot authorize: any route as a contract of record; SQL or migration (a classification pending state, a run table, FX mapping all need owner exact-hash authorization); preset grants; FXQ-6 answers; a rate-source legal source (none is suggested); posting or activation (D-214); IAS 29 / Syrian pound handling (Q-FX-003 OPEN, unsupported, fail-closed); estimated-rate confirmation (Q-FX-006 OPEN); presentation translation (D-646 FX-5, out of scope).

## 3. Ship gate (fail-closed; Part 1 has none)
Part 2 screens and their route entries stay unregistered until every row is met on the same head. "Present state" is verified at the SHA above.
| Gate | Requirement | Present state |
|---|---|---|
| G-A | Contract of record for section 7 routes approved by Cloud/Local backend (file under `docs/api-contracts/`), with 403-before-501 ordering | ABSENT |
| G-B | Production composition: `SqlFxRateSourceStore`, decision/supersede services, `IFxClosingRateReadAuthority` adapter, approval-code holder adapters, revaluation gate | ABSENT |
| G-C | New store read methods (ListSources, ListRates with filters and paging, ListClassifications, coverage by exact date) | ABSENT |
| G-D | Audit event ids for FX decisions (propose, confirm, reject, supersede, source add) | ABSENT |
| G-E | Preset grants for closing.approve, fxrevaluation.*, fxclassification.configure (Sitting A, D-254) | NOT GRANTED |
| G-F | FXQ-6 answers, rate-source maintenance code, reject permission (Q-C8-1..4) | OPEN |
| G-G | Positions source computed server-side from the ledger with explicit carrying values (D-671) and the central rate validator on every proposal (D-556) | ABSENT |
| G-H | Activation of migration 0081 on the target database (owner Decision 1) | NOT AUTHORIZED |
| G-I | Independent Opus fidelity review of the built screens with side-by-side evidence (G1 open) | NOT STARTED |
| G-J | Catalogue merge of section 9 strings into `messages.lwb1.fx.ts`, glossary entries (section 9), one `OPS_ROUTE_PREFIXES` entry | NOT STARTED |
| HELD-1 | Revaluation approval, apply and journal region: run table (new migration), FX gain/loss account mapping (D-202 pattern), requester != approver, run-key idempotency, residual treatment (Q-FX-001), D-214 | ALL ABSENT; screens not designed to ship |
| HELD-2 | Settlement and difference reports: need PHASE-3.18 slice (d) and carrying-value store | ABSENT |

## 4. Decisions
| # | Decision | Basis |
|---|---|---|
| D-1 | One page, one route today. When Part 2 ships the page gains the single shared `Tabs` ("Exchange rates" / "Closing rates"); the tab is registered only after the gate, no placeholder tab. | UI standard; DS-00 |
| D-2 | Rate sources, classification view and revaluation preview are separate routes under the Accounting nav group, not tabs of the rates page (different permissions, different data). | DS-00 |
| D-3 | All money-entry and decision forms are NON-MODAL in-page panels (no `<dialog>`): the calculator must stay usable. | D-446, D-447, D-477; C5 D-9 |
| D-4 | Preview is not a posting: persistent "Preview only" label, no totals row, no client arithmetic, sign shown as text "gain"/"loss", never colour alone. | `Master2FxPeriodEndPreflight.cs` 16 (the report carries no total); D-646 FX-4 (no hidden balancing); the "Preview only" pattern follows PP-11 |
| D-5 | Residuals are a distinct class labelled "Rounding differences", never "exchange gain/loss". | D-671; Q-FX-001 |
| D-6 | Estimated and spot confirmation, and classification approval, are shown but `aria-disabled` with a visible reason (refusal seam), not hidden. | FXQ-6 |
| D-7 | Server-resolved names (`enteredByName`, `decidedByName`) and a `mine` boolean replace GUIDs; no raw ids are rendered. | house rule |
| D-8 | Revision concurrency: confirm, reject and supersede carry `If-Match` with the row revision (428, 412, 400 as company routes). | existing company pattern |
| D-9 | Missing exact-date closing rate blocks the run; there is no earlier-date fallback and no "use latest" control. | `FxClosingRateResolver` |
| D-10 | The classification screen is READ-ONLY: a write needs a pending state the backend lacks. | section 1B |
| D-11 | Revaluation preview carries at most 500 positions (server limit); paging via the shared `Pagination` over the served set; over 500 the server refuses (`fx_preflight_too_many_positions`) and the UI says so. | `Master2FxPeriodEndPreflight` |
| D-12 | The calculator never inserts into read-only columns; rate inputs accept the calculator's insertion with the existing field-insertion contract. | D-446 |

## 5. Part 1: Exchange rates page (shipped; delta, implementable now)
Layout stays: route `width: "operational"`, no tabs today (the content is one business group plus a settings card; a tab bar would add a control and no grouping). Shipped region order (verified `ExchangeRates.tsx` 131-149) stays UNCHANGED and nothing collapses: page header, direction banner, latest-rates table (`fx-table`), rate form (`can.create` only), rounding settings card (`company.ledgersettings.view` only), history (note, currency filter, `fx-history`). This revision changes no layout. Defects and fixes (label: BASELINE-DERIVED unless stated):
| Id | Defect (verified) | Fix | Strings |
|---|---|---|---|
| F-1 | A server `too_many_decimals` field error uses the generic currency text. The client guard `isDecimal(rate, 10)` (`ledgerCommon.tsx` 14; `ExchangeRates.tsx` 28, 55) already blocks 11 decimals in the UI with `fx.rate_invalid`, which stays unchanged; the defect is real only for a server 400 (`rate/too_many_decimals`) from a mocked response, a stale client or a non-UI client. | Pass `fieldScope="fx"` to the runner so `fieldErrors` tries `field.fx.too_many_decimals` first. The client guard and its message are NOT changed. | `field.fx.too_many_decimals` |
| F-2 | History silently capped at 200 (server allows 500, default 100). | When the served row count equals the requested limit, show a note under the table: "Showing the latest {count} entries..." and offer the existing currency filter plus `from`/`to` date inputs (the api-client already accepts them; reuse `rep.from`, `rep.to`, `cr.apply`, `cr.clear`). Do not raise the limit above 200 without a Pagination design. | `lwb1.fx.rate.historyCapped` |
| F-3 | A future-dated rate shows as "latest" with no marker. | Add a text badge "Effective in the future" in the valid-from cell when `validFrom` > today in the COMPANY time zone, plus the one-line table note. Text, never colour alone. | `lwb1.fx.rate.future`, `lwb1.fx.rate.latestNote` |
| F-4 | `today()` uses the UTC date (`new Date().toISOString().slice(0,10)`), off by one in the first local hours (Asia/Damascus UTC+3). | Derive the default valid-from and the future comparison from the company time zone (`useDisplayFormat().format.timeZone`). A null time zone (the default, and while settings load: `format.ts` 13, `useDisplayFormat.ts` 35-37) means UTC, exactly as `format.ts` treats it. The default is captured once in `useState` (`ExchangeRates.tsx` 23): recompute it when the company zone arrives, but ONLY while the user has not touched the Valid-from field (a typed value is never overwritten). | none |
| F-5 | `resolveExchangeRate` exists but is unused. | OPTIONAL "Rate effective on a date" lookup: one currency Combobox (S), one date (S), a Look up action in its own row (not in a shared filter row); result shows the rate or the `rate_missing` message. Proposal; Local may defer without blocking Part 1. | `lwb1.fx.rate.lookup.title`, `fx.error.rate_missing`, `fx.error.invalid_date` |
| F-6 | Currency shown by code and `nameEn` only. | No change possible (no Arabic name in the route); record as a backend request R-C8-2 (add `nameAr`). Do not fabricate Arabic names client-side. | none |
| F-7 | No `fx.error.*` text for `invalid_if_match`, `precondition_required`, `rate_missing`, `invalid_date`. | Add the four keys (section 9). On this page every 412 becomes `runner.conflict` and the page shows `fx.conflict` (`ledgerCommon.tsx` 78; `ExchangeRates.tsx` 58), so `revision_conflict` needs no new key here (`error.revision_conflict` is used by the Part 2 panels). `precondition_required` is unreachable from this UI (the api-client always sends `If-Match: latestId`, `index.ts` 1605): keep its key as a developer fallback only. | `fx.error.*` |
| F-8 | The latest-rates table renders the entered-at cell with `new Date(c.latest.enteredAtUtc).toLocaleString()` (`ExchangeRates.tsx` 140): browser locale and browser time zone, not the interface language, not the company zone, not the company date format; the history table already uses `formatDateTime(r.enteredAtUtc, format)` (160). Same defect class as F-4: an Arabic UI can show an English-locale timestamp that contradicts `history.time_note`. | Render `formatDateTime(c.latest.enteredAtUtc, format)` inside `bdi dir="ltr"`, exactly as the history table. | none |
| F-9 | The valid-from cells are raw `yyyy-MM-dd` strings outside `bdi` (`ExchangeRates.tsx` 139, 159), not formatted with the company date format. Do NOT use `formatDate` (`format.ts` 47-50): it parses `yyyy-MM-dd` as UTC midnight and converts into the company time zone, so west of UTC (for example America/New_York) a rate's effective date would show one day early and could disagree with the F-3 future badge. | Render `formatDateOnly(validFrom, format)` (`format.ts` 262-266: no time zone is applied, a calendar date never shifts) inside `bdi dir="ltr"` in both tables (the future badge of F-3 sits beside it, outside the `bdi`). The wire value stays `yyyy-MM-dd`. | none |
Rules that stay: Rate field M `inputMode=decimal dir=ltr`; Note Fluid `maxLength=200`; Create controls only when `can.create`; `useReportUnsaved("fx-form", ...)` unchanged; numbers and dates inside `bdi dir="ltr"` (a CLAIM that holds for rates and the history timestamp today; for valid-from and the latest timestamp it becomes true only with F-8 and F-9); `enteredBy` GUID never shown. Rate values display exactly as served (10 decimals), never re-rounded. Existing tests stay green; new tests listed in section 10.

## 6. Part 2: FX screens (specification; ship gate section 3)
Label for every layout below: `derived, needs fidelity review` (G1 open). Standard width policy `operational`; semantic sizes by role: currency S, rate M `dir=ltr`, date S, kind S, source Combobox M, reference L, evidence L, note/estimate note Fluid (multi-line forbidden where the server refuses control characters: use single-line `input`, trimmed, with the length caps of section 1B).

### 6A. Closing rates tab (route `exchange-rates`, second tab; permission `company.exchangerates.view`)
Regions, top to bottom: (1) parameter bar: "Period-end date" (S) and Apply; <= 2 rows at 1366x768. (2) Coverage table: one row per enabled currency for that exact date: currency, status text (Confirmed / Proposed / none), rate (10 dp, `dir=ltr`), source name, evidence reference, entered by (name), decided by (name), decided at; a row with no confirmed closing rate carries the visible text "No confirmed closing rate: a revaluation run is refused" (text, never colour alone). (3) A summary line with counts of covered and missing currencies (counts served by the server, not summed by the client). (4) Propose panel (non-modal, opened by a "Propose closing rate" action in the page action bar, visible only when the caller can propose): currency (S), rate (M), as-of date (S, prefilled from the parameter bar), source (Combobox M over active sources), source reference (L), evidence reference (L), kind fixed to "Closing" (read-only text; no kind selector until Q-C8-3 answers). Save is a primary action in the panel footer and stays visible from every scroll position. (5) Row actions in a per-row expand (not a shared column chooser): Confirm, Reject, Correct. Confirm and Reject open a non-modal inline panel under the row: Confirm shows a one-line summary and a Confirm button; Reject requires a reason (single line, <= 500, reuse `jrn.reject_reason`). When the row is the caller's own entry (`mine`), Confirm/Reject are `aria-disabled` with the visible reason "You entered this rate; another approver must decide" (`fx_independent_decision_required`). Correct opens the Propose panel prefilled with the old values and shows "Correction of a confirmed rate: needs independent approval"; the old rate stays Confirmed until the new one is confirmed (supersede is one server transaction).
Estimated and Spot: shown in the coverage table when served with kind text; their confirm action is `aria-disabled` with the refusal-seam reason (`fx_spot_confirmation_not_enabled`, `fx_estimated_confirmation_not_enabled`). No estimated-rate entry control exists.
States: loading (skeleton rows), empty (no currencies enabled: link text to Currencies, key `nav.currencies`), error with Retry, gated (`fx_not_enabled`: section 8), forbidden (`error.forbidden`), stale (`revision_conflict`: reload offer, input preserved), PARTIAL DATA (coverage `missing` > 0 while `covered` > 0: persistent notice "Closing rates are missing for {missing} currencies; a revaluation run for them is refused", `lwb1.fx.close.partial`; rows stay served), CLOSED PERIOD (the as-of date lies in a closed fiscal period: the server serves `periodState` = `closed` and the page shows the persistent info text `lwb1.fx.close.periodClosed`; whether proposing or confirming is refused for a closed period is a SERVER rule not decided here: the UI renders the mapped refusal and invents no rule; if the server refuses, the Propose action is `aria-disabled` with that reason). `periodState` = `unknown` (for example no fiscal year covers the date): NO string and no period notice is shown (never the closed text, and the page makes no claim that the period is open); the server remains the only authority and any refusal is rendered through its mapped text.

### 6B. Rate sources (route `fx-rate-sources`; permission: new code, Q-C8-3 recommendation; read: `company.exchangerates.view`)
List: code, name (AR and EN columns hidden behind the row expand; the current UI language name shown), description (row expand), active/inactive text. Add panel (non-modal): code (S, `^[A-Z0-9][A-Z0-9._-]{0,29}$`, `dir=ltr`), Arabic name and English name (M, <= 120), description (Fluid, <= 1000, single line). No edit and no deactivate control until the backend offers it (section 1B). No source is preset and no legal source is suggested (Q-FX-006); the empty state says so ("No rate sources yet. A source is needed before a closing rate can be proposed.").

### 6C. Monetary classification (route `fx-classification`; READ-ONLY; permission: a VIEW code is requested (Q-C8-1, R-C8-5); no code name is invented here. Until it exists the route is NOT registered: gating a read-only screen with the privileged write code `company.fxclassification.configure` would grant a configure right for reading, so that fallback is NOT accepted; the screen waits for the view code)
Table: account (server-resolved name and code), classification ("Monetary item" / "Non-monetary item" / "Not classified"), basis (one of the five derivation bases, text), proposed by, approved by. Banner (persistent): "Classification is read-only here. Accounts without an approved classification are refused by revaluation; nothing is inferred from names or numbers." The "basis" column shows which approved basis applies (stored approved row or one of the four contractual-fact derivations). There is no add, approve or change control (D-10; FXQ-6). Unclassified accounts list is a filter ("Not classified") over the same table, served by the server.

### 6D. Revaluation preview (route `fx-revaluation`; permissions `company.fxrevaluation.request` to run, `.approve` irrelevant here)
Pattern PP-11 plus PP-4. Parameter bar (<= 2 rows at 1366x768): period-end date (S), currencies (SearchPicker adding to a removable list: MultiSelectPicker does not exist), Run preview action in its OWN action row (never in a shared filter row). Persistent label "Preview only: nothing is posted" next to the page title and above the table. Tabs (single `Tabs`): "Preview" | "Not revalued" | "Rounding differences"; panels stay mounted; each tab shows a count badge as text. No Journal, Approval or History tab exists until HELD-1 is lifted (no placeholder tabs).
* Preview table columns: item (server-resolved name), monetary side (Receivable/Payable/Cash...), foreign amount (4 dp `dir=ltr`), closing rate (10 dp), target carrying (4 dp), current carrying (4 dp), result (text "Gain 12.3400" / "Loss 12.3400" / "No change" / "Already applied"; `lwb1.fx.rev.result.*`). Amounts are served exact decimal strings; the client never adds, subtracts or rounds. There is NO totals row and no net figure anywhere (the preflight report carries no total).
* Not revalued tab: each excluded position with its refusal reason text (unclassified, rate missing/unconfirmed, base currency, ...) mapped by code (section 8); a missing-rate row links to the Closing rates tab.
* Rounding differences tab: positions typed `rounding_residual` (foreign 0, carrying not 0). Banner (`lwb1.fx.rev.residualBanner`): "These are rounding differences, not exchange gains or losses. Posting of rounding differences is not enabled yet." The approved direction (Q-FX-001: a dedicated mapped rounding-residual correction, maker-checker, reason, never FX gain/loss) is NOT restated as undecided; only its activation and the guard replacement (Q-FX-011, exact-hash) are open. The code name `fx_residual_treatment_not_decided` is historical and is never shown.
* Footer note when posting would be asked: "Posting of revaluation is not enabled" (gated hint); no Approve/Apply control is rendered.
* Pagination (25/50/100/200) over the served set; over 500 positions the server refuses and the page shows the refusal text with the instruction to narrow currencies.
States: not run ("Choose a date and run the preview"), running (busy, input preserved), result, none (no positions), refused (banner with mapped text; the first refusal code drives the banner, per-position refusals are rows), gated, forbidden, stale, error with Retry, PARTIAL DATA (some currencies or positions excluded while others are served: persistent notice `lwb1.fx.rev.partial` with the server counts; the "Not revalued" tab shows every excluded position; the preview is never presented as complete), CLOSED PERIOD (period-end date in a closed fiscal period: the server serves `periodState`; persistent info text `lwb1.fx.rev.periodClosed`; the preview itself writes nothing, so the page renders whatever the server returns or refuses and invents no rule about closed periods), READ-ONLY AFTER APPROVAL (not applicable: no approval exists until HELD-1; recorded so the pattern row is not silently dropped), GATED UNTIL ACTIVATION (the `fx_not_enabled` banner). `periodState` = `closed` shows `lwb1.fx.rev.periodClosed`; `unknown` shows no period text and no string (no assumption that the period is open; refusals stay server-mapped).

### 6E. Held (designed as outline only)
Approval and apply of a revaluation run, the journal region, and the settlement/difference reports (columns would follow PHASE-3.18 row 10(c)/F3: settlement document, pair of rates, released carrying, difference) are HELD-1 and HELD-2. No layout, string or acceptance criterion is authorized for them here.

## 7. API CONTRACT PROPOSAL (PROPOSAL, not approved; a request to Cloud/Local backend, R-C8-1)
Base `/api/v1/company/fx`. All routes `.RequireAuthorization()`; order of checks: 403 `forbidden` (no code) BEFORE 501 `fx_not_enabled` (composition absent) BEFORE body/format validation. Amounts and rates are exact decimal strings (rates 10 dp, amounts 4 dp like ledger routes); dates `yyyy-MM-dd`; ids are GUIDs in paths and bodies only, never rendered; names are resolved server-side. Mutations carry `If-Match` (revision) with 428/412/400 as the company routes. Every rate proposal runs the central `ExchangeRateValidator` (D-556; error code `invalid_exchange_rate` where the existing code applies). Every decision writes an audit event (new ids, G-D).
| Route | Permission | Request | Response | Refusals |
|---|---|---|---|---|
| `GET /rates?asOf=&currency=&kind=&status=&limit=&offset=` | `company.exchangerates.view` | query | `{items:[{id,currencyCode,currencyNameEn,kind,rate,asOf,sourceId,sourceName,sourceReference,evidenceReference,status,enteredByName,decidedByName,decidedAt,decisionNote,mine,revision}],total,limit}`; limit 1..200 | 400 `invalid_date`, 403, 501 |
| `GET /closing-rates/coverage?asOf=` | view | exact date | `{asOf,periodState:"open|closed|unknown",items:[{currencyCode,currencyNameEn,rateId|null,status|null,...},],covered,missing}` (server counts) | 400 `invalid_date`, 409 `base_currency_not_selected` |
| `POST /rates` | propose: `company.exchangerates.create` | `{currencyCode,kind:"closing",rate,asOf,sourceId,sourceReference,evidenceReference}`; body <= 4 KiB | 201 row | 400 `fields[]`, 400 `fx_currency_is_base`, 404 `fx_source_not_found`, 400 `fx_evidence_invalid`, 400 `fx_observed_rate_needs_source_and_evidence`, 409 `fx_confirmed_rate_exists`, 501 `fx_not_enabled` |
| `POST /rates/{id}/confirm` | `company.exchangerates.closing.approve` | `If-Match`, `{decisionNote?}` | row | 403, 404 `fx_rate_not_found`, 409 `fx_rate_not_proposed`, 403 `fx_independent_decision_required`, 403 `fx_spot_confirmation_not_enabled`, `fx_estimated_confirmation_not_enabled`, 412 `revision_conflict`, 428, 400 `invalid_if_match` |
| `POST /rates/{id}/reject` | Q-C8-4 (recommend `closing.approve`) | `If-Match`, `{decisionNote}` required <= 500 | row | `fx_rejection_note_required`, plus confirm refusals |
| `POST /rates/{id}/supersede` | closing.approve | `If-Match`, new proposal body | new confirmed-pending row | atomic old confirmed -> superseded; refusals as confirm |
| `GET /rate-sources` | view | none | `{items:[{id,code,nameAr,nameEn,description,isActive,revision}]}` | 403, 501 |
| `POST /rate-sources` | new code, Q-C8-3 | `{code,nameAr,nameEn,description}` | 201 row | `fx_source_code_invalid`, `fx_source_name_invalid`, `fx_source_description_invalid`, `fx_source_code_duplicate` |
| `GET /classification?filter=unclassified` | VIEW code to be created (Q-C8-1; no code invented here) | paging | `{items:[{accountId,accountCode,accountName,class,basis,proposedByName,approvedByName}]}` | 403, 501 |
| `POST /revaluation/preview` | `company.fxrevaluation.request` | `{periodEnd,currencyCodes?:[]}` | `{periodEnd,periodState:"open|closed|unknown",items:[{itemName,side,currencyCode,foreignAmount,closingRate,targetCarrying,currentCarrying,delta,result:"gain|loss|none|applied|residual"}],excluded:[{itemName,reason}],residuals:[...]}`; NO totals; <= 500 positions; writes nothing | `fx_closing_rate_missing`, `fx_rate_not_independently_confirmed`, `fx_account_unclassified`, `fx_preflight_too_many_positions`, `fx_residual_treatment_not_decided` (posting only), unsupported-scope codes |
Requirements on the backend (all gate items): positions computed server-side from the ledger with explicit carrying values (D-671); gate default OFF returns 501 `fx_not_enabled` only after the 403 check; no route accepts a client-supplied carrying value; `mine` computed server-side. Rejected-by-design: any route that writes a revaluation journal, any client-computed delta, any rate fallback to an earlier date.
Frontend seam (Local): one new prefix `/api/v1/company/fx` in `OPS_ROUTE_PREFIXES`; adapters in `lw/ops/fx*.ts` use `OpsTransport` GET/POST only, `guid()` for path ids, never string-concatenated user input.

## 8. States, refusal map, accessibility, acceptance criteria

### 8A. Refusal map
Mapped codes use `lwb1.fx.error.<code>` (section 9); a code with no key falls back to `error.generic`. Developer-only codes with deliberately NO user string (cannot be triggered from any designed control): `fx_preflight_position_company_mismatch`, `fx_preflight_position_period_end_mismatch`, `fx_posting_rate_link_rule`. The other source codes quoted in 1B now carry a drafted string (section 9): `fx_classification_actor_is_not_the_approver`, `fx_estimated_rate_needs_note_and_evidence`, `fx_currency_invalid`, `fx_rate_kind_invalid`, `fx_rate_cannot_supersede_itself`, `fx_supersede_invalid`, `fx_classification_invalid`. Existing company codes keep their existing keys (`error.forbidden`, `error.revision_conflict`, `fx.error.*`). `501 fx_not_enabled` renders the gated banner ("This feature is not available yet", `lwb1.fx.gated`) with its hint; the page chrome (title, tabs) stays. A refusal never discards entered input.

### 8B. Accessibility (WCAG 2.2 AA)
* Status and gain/loss always carry text; colour is never the only signal.
* `aria-disabled="true"` plus a visible reason (the reason is the button's `aria-describedby`); never a native `disabled` button for a refusal-seam action.
* Focus not obscured (2.4.11): the sticky action row and open tool column never cover the focused control; opening a panel moves focus to its first field; closing returns focus to the opening action.
* Target size (2.5.8): all row actions and badges that act are >= 24x24 px.
* Tabs: roving tabindex, arrow keys, panel association via the shared `Tabs`; error/unsaved indicators per tab as text.
* Tables: `<caption>` or `aria-label`, column headers scoped, numeric columns end-aligned in LTR and mirrored logically in RTL, numbers and dates in `bdi dir="ltr"`.
* Busy and result announcements via the existing live region; the preview "Preview only" label is part of the heading's accessible name.

### 8C. Acceptance criteria (measurable; each at 1920x1080, 1366x768, 960x600; AR RTL and EN LTR; tool states `closed`, `calc`, `calc+learning+info`; navigation expanded and collapsed)
Part 1:
* A1 Form: Currency, Rate, Valid-from and Note fit one row at 1920 and 1366 in all tool states where the editor width allows (DS-00 editor widths 1738/1412 at 1920 closed/open, 1184/858 at 1366, 778/578 at 960); at 960 the form wraps to at most 2 rows with no horizontal scroll of the page.
* A2 Fixture: 12 enabled foreign currencies, each with a latest rate. The page structure is unchanged (header, banner, latest table, form, settings, history; nothing collapses). At 1366x768 the latest table exposes its rows through its own `TableViewport` and the page header, banner and the first >= 6 table rows are visible without page scroll; at 960x600 the first >= 3 table rows are visible; at every size the table's own horizontal scroll is absent in AR and EN and the Save action is reachable by keyboard and visible after scrolling to the form (record identity and Save stay visible per the UI standard). With fewer than 6 currencies the criterion is the count served, never padded.
* A3 With a fixed clock 2026-12-17T22:30Z and company zone Asia/Damascus the default valid-from is 2026-12-18 (F-4); with zone UTC it is 2026-12-17; with a null zone (settings not yet loaded) it is 2026-12-17 (UTC), and when the zone arrives the default becomes 2026-12-18 only if the field was untouched, while a typed value is kept.
* A4 A rate with `validFrom` later than the company-zone today shows the "Effective in the future" text badge (F-3), in both locales.
* A5 With 200 rows returned and limit 200 the history note appears; with fewer it does not (F-2).
* A6 A server 400 with field `rate` / code `too_many_decimals` (mocked transport) renders `field.fx.too_many_decimals` ("at most 10 decimal places"), not the currency text (F-1); typing 11 decimals in the UI still shows the unchanged client message `fx.rate_invalid` and disables Save; `invalid_if_match` shows its own key; `precondition_required` is verified at the mapper level only (unreachable from the UI).
* A7 No GUID or `enteredBy` value appears in the DOM text; no clipping or unintended scroll in either locale; calculator insertion works into Rate and not into read-only cells.
* A8 Entered-at in the latest table and the history uses the interface locale and company zone: with AR UI and a fixed clock the latest and history timestamps are identical in format and zone and match `history.time_note`; no browser-locale string appears (F-8); valid-from cells follow the company date format via `formatDateOnly` inside `bdi dir="ltr"` (F-9); with a west-of-UTC company zone (America/New_York) a `validFrom` of 2026-12-18 still shows 2026-12-18 in every date format (never 2026-12-17).
Part 2 (after the ship gate):
* B1 Coverage table >= 8 rows at 1366x768 and >= 3 rows plus the Propose action at 960x600; parameter bar <= 2 rows at 1366x768 and collapses to a one-line summary at 960x600.
* B2 The Propose and decision panels are non-modal: the calculator and Learning Mode remain operable while open; state preserved when switching tabs or tool placement.
* B3 Preview table >= 8 rows at 1366x768, >= 3 rows and the Run action at 960x600; the "Preview only" label is visible in every state; no totals row exists in the DOM.
* B4 Own-entry rows show Confirm/Reject `aria-disabled` with the visible reason; Spot/Estimated confirm likewise.
* B5 Residual rows never contain the words "gain" or "loss" (EN) or «ربح»/«خسارة» (AR) in their result cell.
* B6 Gated (`fx_not_enabled`) and forbidden states render without layout shift of the page chrome; refusal text is mapped in both locales.
* B7 AR and EN screenshots at the three sizes and three tool states are opened and inspected (`docs/VISUAL-LOCALIZATION-QA.md`).
* B8 PARTIAL DATA and CLOSED PERIOD states render for coverage and preview with the persistent text of section 6, in both locales, with no layout shift of the page chrome, and the preview is never shown as complete when positions are excluded.

## 9. Strings (DRAFT; Arabic is NOT human-reviewed; starred terms need glossary entries and editorial review)
Catalog file for Local: `messages.lwb1.fx.ts` (148 keys; `lwb1.fx.*`, `fx.error.*` additions, `field.fx.too_many_decimals`). Reuse (existing keys, verified present in AR and EN, NOT new keys): `rep.from`, `rep.to`, `jrn.date`, `jrn.account`, `jrn.difference`, `jrn.reject`, `jrn.reject_reason`, `nav.currencies`, `nav.exchange_rates`, `form.confirm`, `branches.name_ar`, `branches.name_en`, `commdoc.approved_by`, `commdoc.reason`, `cash.active`, `cash.inactive`, `fx.title`, `fx.currency`, `fx.rate`, `fx.valid_from`, `fx.entered`, `fx.note`, `fx.history`, `fx.filter_currency`, `fx.missing`, `fx.latest`, `fx.save`, `common.all`, `common.status`, `common.actions`, `common.close`, `retry`, `cancel`, `cr.apply`, `cr.clear`, `picker.showing`, `picker.refine`, `picker.search`, `error.forbidden`, `error.generic`, `error.load_failed`, `error.revision_conflict`, `error.company_not_selected`, `field.required`, `field.invalid`, `field.too_long`, `field.must_be_positive`, `field.out_of_range`, `accounts.type.asset`, `accounts.type.liability`, `history.time_note`, `list.separator`. Do not reuse unmerged `lwb1.*` keys of other clearances.
Starred Arabic terms needing glossary entries (propose to Local; Cloud may not edit `docs/QA/GLOSSARY.md`): closing rate «سعر الإقفال», FX revaluation «إعادة تقييم العملات الأجنبية», monetary / non-monetary item «بند نقدي» / «بند غير نقدي», rounding differences «فروق التقريب», evidence reference «مرجع الإثبات», rate source «مصدر السعر», confirmed / proposed / superseded «مؤكَّد» / «مقترح» / «مُستبدَل», gain / loss «ربح» / «خسارة». Checks run on a scratch catalog (removed afterwards): `node tools/verify/check-qa.js` -> `check-qa OK`; forbidden-variant scan against the glossary (19 terms, 3 regex): 0 hits; key-collision scan against all real `messages*.ts`: none; placeholder parity AR/EN: equal. NOT run: vitest suites, any build or browser.

| key | AR | EN |
|---|---|---|
| `fx.error.invalid_if_match` | رقم نسخة السعر غير صالح؛ أعد تحميل الصفحة. | The rate revision is not valid; reload the page. |
| `fx.error.precondition_required` | رقم نسخة السعر غير محدد؛ أعد تحميل الصفحة. | The rate revision is missing; reload the page. |
| `fx.error.invalid_date` | التاريخ غير صالح. | The date is not valid. |
| `fx.error.rate_missing` | لا يوجد سعر ساري في هذا التاريخ. | No rate is effective on that date. |
| `field.fx.too_many_decimals` | للسعر 10 منازل عشرية كحد أقصى. | A rate allows at most 10 decimal places. |
| `lwb1.fx.rate.future` | ساري مستقبلاً | Effective in the future |
| `lwb1.fx.rate.latestNote` | يُعرض آخر سعر مُدخل لكل عملة بحسب تاريخ السريان، وقد يكون تاريخه بعد اليوم. | The latest entered rate per currency by effective date; its date may be after today. |
| `lwb1.fx.rate.historyCapped` | تُعرض أحدث {count} من الإدخالات. ضيّق التصفية بالعملة أو بالتاريخ لرؤية غيرها. | Showing the latest {count} entries. Narrow the filter by currency or date to see others. |
| `lwb1.fx.rate.lookup.title` | السعر الساري في تاريخ معيّن | Rate effective on a date |
| `lwb1.fx.asof` | تاريخ نهاية الفترة | Period-end date |
| `lwb1.fx.gated` | هذه الميزة غير متاحة بعد. | This feature is not available yet. |
| `lwb1.fx.gatedHint` | لم تُفعَّل لهذه الشركة بعد؛ لم يتغير شيء في بياناتك. | It has not been enabled for this company yet; nothing in your data has changed. |
| `lwb1.fx.kind` | نوع السعر | Rate kind |
| `lwb1.fx.kind.closing` | إقفال | Closing |
| `lwb1.fx.kind.spot` | فوري | Spot |
| `lwb1.fx.kind.estimated` | تقديري | Estimated |
| `lwb1.fx.status.proposed` | مقترح | Proposed |
| `lwb1.fx.status.confirmed` | مؤكَّد | Confirmed |
| `lwb1.fx.status.superseded` | مُستبدَل | Superseded |
| `lwb1.fx.status.rejected` | مرفوض | Rejected |
| `lwb1.fx.loadMore` | يوجد المزيد من النتائج؛ ضيّق التصفية. | There are more results; narrow the filter. |
| `lwb1.fx.tab.closing` | أسعار الإقفال | Closing rates |
| `lwb1.fx.close.intro` | سعر الإقفال هو سعر الصرف في آخر يوم من الفترة، ويُستخدم في إعادة تقييم الأرصدة بالعملة الأجنبية. يقترحه مستخدم ويؤكده مستخدم آخر. | The closing rate is the exchange rate on the last day of the period; it is used to revalue foreign-currency balances. One user proposes it and another user confirms it. |
| `lwb1.fx.close.coverage` | تغطية أسعار الإقفال | Closing-rate coverage |
| `lwb1.fx.close.coverageOk` | سعر إقفال مؤكَّد | Confirmed closing rate |
| `lwb1.fx.close.coverageMissing` | لا يوجد سعر إقفال مؤكَّد: يُرفض التشغيل. | No confirmed closing rate: the run is refused. |
| `lwb1.fx.close.propose` | اقتراح سعر إقفال | Propose a closing rate |
| `lwb1.fx.close.proposeSave` | اقتراح السعر | Propose rate |
| `lwb1.fx.close.proposed` | اقتُرح السعر وهو بانتظار التأكيد من مستخدم آخر. | The rate was proposed and awaits confirmation by another user. |
| `lwb1.fx.close.source` | مصدر السعر | Rate source |
| `lwb1.fx.close.sourceRef` | مرجع المصدر | Source reference |
| `lwb1.fx.close.evidence` | مرجع الإثبات | Evidence reference |
| `lwb1.fx.close.rejectSave` | تأكيد الرفض | Confirm rejection |
| `lwb1.fx.close.correct` | اقتراح تصحيح | Propose a correction |
| `lwb1.fx.close.confirmed` | أُكِّد السعر. | The rate was confirmed. |
| `lwb1.fx.close.rejected` | رُفض السعر. | The rate was rejected. |
| `lwb1.fx.close.corrected` | أُكِّد التصحيح وبقي السعر السابق في السجل. | The correction was confirmed and the earlier rate stays in the history. |
| `lwb1.fx.close.ownEntry` | لا يمكنك تأكيد سعر أدخلته بنفسك؛ يؤكده مستخدم آخر. | You cannot confirm a rate you entered yourself; another user confirms it. |
| `lwb1.fx.close.correctionNote` | يوجد سعر مؤكَّد لهذا التاريخ؛ هذا الاقتراح تصحيح له ويبقى السعر السابق في السجل. | A confirmed rate exists for this date; this proposal is a correction and the earlier rate stays in the history. |
| `lwb1.fx.close.estimatedNote` | الأسعار التقديرية لا تُؤكَّد ولا تُستخدم في إعادة التقييم في هذه المرحلة. | Estimated rates cannot be confirmed or used for revaluation at this stage. |
| `lwb1.fx.close.enteredBy` | أدخله | Entered by |
| `lwb1.fx.close.decidedBy` | القرار بواسطة | Decided by |
| `lwb1.fx.close.decidedAt` | تاريخ القرار | Decision date |
| `lwb1.fx.close.empty` | لا توجد أسعار مطابقة. | No matching rates. |
| `lwb1.fx.src.title` | مصادر الأسعار | Rate sources |
| `lwb1.fx.src.hint` | لا يوجد مصدر مُعدّ مسبقاً؛ تُعرّف الشركة المصادر التي تعتمد عليها أسعارها، ولا يقترح النظام مصدراً قانونياً. | No source is preconfigured; the company defines the sources its rates come from, and the system does not suggest a legal source. |
| `lwb1.fx.src.code` | رمز المصدر | Source code |
| `lwb1.fx.src.description` | الوصف | Description |
| `lwb1.fx.src.add` | إضافة مصدر | Add a source |
| `lwb1.fx.src.added` | أُضيف المصدر. | The source was added. |
| `lwb1.fx.src.empty` | لم يُعرَّف أي مصدر بعد. | No source has been defined yet. |
| `lwb1.fx.cls.title` | تصنيف الحسابات: نقدي أو غير نقدي | Account classification: monetary or non-monetary |
| `lwb1.fx.cls.heldNote` | تعيين التصنيف غير متاح بعد؛ تُعرض هنا التصنيفات المعتمدة فقط. | Setting a classification is not available yet; only approved classifications are shown here. |
| `lwb1.fx.cls.unclassifiedNote` | الحساب غير المصنَّف يُرفض في إعادة التقييم، ولا يُستنتج تصنيفه من اسمه. | An unclassified account is refused by revaluation; its class is never inferred from its name. |
| `lwb1.fx.cls.class` | التصنيف النقدي | Monetary class |
| `lwb1.fx.cls.monetary` | بند نقدي | Monetary item |
| `lwb1.fx.cls.nonMonetary` | بند غير نقدي | Non-monetary item |
| `lwb1.fx.cls.none` | غير مصنَّف | Not classified |
| `lwb1.fx.cls.basis` | الأساس | Basis |
| `lwb1.fx.cls.basis.stored_approved` | تصنيف معتمد | Approved classification |
| `lwb1.fx.cls.basis.advance_for_goods` | دفعة مقدّمة لبضائع أو خدمات | Advance for goods or services |
| `lwb1.fx.cls.basis.receivable_payable` | ذمم مدينة أو دائنة | Receivables or payables |
| `lwb1.fx.cls.basis.foreign_cash_bank` | نقد أو بنك بعملة أجنبية | Foreign-currency cash or bank |
| `lwb1.fx.cls.basis.audited_attribute` | سمة مدقّقة لحساب قيود يدوية | Audited attribute of a manual-journal account |
| `lwb1.fx.cls.proposedBy` | اقترحه | Proposed by |
| `lwb1.fx.rev.title` | إعادة تقييم العملات الأجنبية | Foreign-currency revaluation |
| `lwb1.fx.rev.previewOnly` | معاينة فقط: لا يُرحَّل أي قيد. | Preview only: nothing is posted. |
| `lwb1.fx.rev.run` | تشغيل المعاينة | Run preview |
| `lwb1.fx.rev.summary` | {accepted} مقبول، {refused} مرفوض، {applied} سبق تطبيقه، {residual} فرق تقريب | {accepted} accepted, {refused} refused, {applied} already applied, {residual} rounding differences |
| `lwb1.fx.rev.noTotal` | لا يُعرض مجموع: يحتفظ كل مركز بنتيجته منفصلة. | No total is shown: each position keeps its own result. |
| `lwb1.fx.rev.postingHeld` | ترحيل التشغيل غير متاح بعد: هذه الشاشة معاينة فقط. | Posting a run is not available yet: this screen is a preview only. |
| `lwb1.fx.rev.residualBanner` | هذه فروق تقريب وليست أرباحاً أو خسائر صرف. ترحيل فروق التقريب غير مفعّل بعد. | These are rounding differences, not exchange gains or losses. Posting of rounding differences is not enabled yet. |
| `lwb1.fx.rev.none` | لا توجد مراكز للمعاينة. | There are no positions to preview. |
| `lwb1.fx.rev.notRun` | اختر تاريخ نهاية الفترة ثم شغّل المعاينة. | Choose the period-end date, then run the preview. |
| `lwb1.fx.rev.tab.preview` | المعاينة | Preview |
| `lwb1.fx.rev.tab.excluded` | غير المُعاد تقييمه | Not revalued |
| `lwb1.fx.rev.tab.residuals` | فروق التقريب | Rounding differences |
| `lwb1.fx.rev.col.item` | البند أو الطرف | Item or party |
| `lwb1.fx.rev.col.side` | الجانب | Side |
| `lwb1.fx.rev.col.foreign` | الرصيد بالعملة الأجنبية | Foreign balance |
| `lwb1.fx.rev.col.closing` | سعر الإقفال | Closing rate |
| `lwb1.fx.rev.col.target` | المبلغ المستهدف | Target amount |
| `lwb1.fx.rev.col.carrying` | القيمة الدفترية الحالية | Current carrying value |
| `lwb1.fx.rev.col.result` | النتيجة | Result |
| `lwb1.fx.rev.result.gain` | ربح | Gain |
| `lwb1.fx.rev.result.loss` | خسارة | Loss |
| `lwb1.fx.rev.result.none` | لا تغيير | No change |
| `lwb1.fx.rev.result.applied` | سبق تطبيقه | Already applied |
| `lwb1.fx.rev.result.residual` | فرق تقريب | Rounding difference |
| `lwb1.fx.error.fx_not_enabled` | هذه الميزة غير مفعّلة لهذه الشركة بعد. | This feature is not enabled for this company yet. |
| `lwb1.fx.error.fx_functional_currency_not_supported` | العملة الوظيفية المختلفة عن الأساسية غير مدعومة. | A functional currency different from the base currency is not supported. |
| `lwb1.fx.error.fx_hyperinflation_not_supported` | العملات ذات التضخم المفرط غير مدعومة. | Hyperinflationary currencies are not supported. |
| `lwb1.fx.error.fx_multiple_rate_types_not_supported` | أكثر من نوع سعر للعملة الواحدة غير مدعوم. | More than one rate type per currency is not supported. |
| `lwb1.fx.error.fx_oci_not_supported` | البنود المسجَّلة في الدخل الشامل الآخر غير مدعومة. | Items recognised in other comprehensive income are not supported. |
| `lwb1.fx.error.fx_hedge_not_supported` | التحوّط غير مدعوم. | Hedging is not supported. |
| `lwb1.fx.error.fx_foreign_operation_not_supported` | العمليات الأجنبية غير مدعومة. | Foreign operations are not supported. |
| `lwb1.fx.error.fx_settlement_not_supported` | التسوية بين عملتين مختلفتين غير مدعومة. | Settlement between different currencies is not supported. |
| `lwb1.fx.error.fx_difference_not_supported` | التسوية بالعملة نفسها بسعرين مختلفين غير مدعومة. | Settlement in the same currency at unequal rates is not supported. |
| `lwb1.fx.error.fx_advance_not_supported` | الدفعات المقدّمة بعملة أجنبية غير مدعومة بعد. | Foreign-currency advances are not supported yet. |
| `lwb1.fx.error.fx_presentation_currency_not_supported` | عملة العرض المختلفة غير مدعومة. | A different presentation currency is not supported. |
| `lwb1.fx.error.fx_year_end_foreign_position_not_supported` | مراكز العملة الأجنبية في نهاية السنة غير مدعومة بعد. | Year-end foreign-currency positions are not supported yet. |
| `lwb1.fx.error.fx_s6_rounding_tolerance_not_supported` | هامش التقريب الآلي غير مدعوم. | An automatic rounding tolerance is not supported. |
| `lwb1.fx.error.fx_net_investment_not_supported` | صافي الاستثمار في عملية أجنبية غير مدعوم. | Net investment in a foreign operation is not supported. |
| `lwb1.fx.error.fx_account_unclassified` | الحساب غير مصنَّف نقدياً أو غير نقدي. | The account is not classified as monetary or non-monetary. |
| `lwb1.fx.error.fx_classification_conflicts_with_contractual_facts` | التصنيف المعتمد يتعارض مع طبيعة البند. | The approved classification conflicts with the nature of the item. |
| `lwb1.fx.error.fx_closing_rate_missing` | لا يوجد سعر إقفال مؤكَّد في هذا التاريخ. | There is no confirmed closing rate on this date. |
| `lwb1.fx.error.fx_multiple_rates_not_supported` | يوجد أكثر من سعر مؤكَّد لهذا التاريخ. | More than one confirmed rate exists for this date. |
| `lwb1.fx.error.fx_rate_invalid` | السعر غير صالح. | The rate is not valid. |
| `lwb1.fx.error.fx_rate_not_independently_confirmed` | لم يؤكد السعر مستخدم مستقل. | The rate was not confirmed by an independent user. |
| `lwb1.fx.error.fx_estimated_rate_needs_method_note` | السعر التقديري يحتاج إلى ملاحظة عن الطريقة. | An estimated rate needs a note on the method. |
| `lwb1.fx.error.fx_currency_is_base` | العملة الأساسية لا سعر لها. | The base currency has no rate. |
| `lwb1.fx.error.fx_base_currency_missing` | لم تُحدَّد العملة الأساسية. | The base currency is not selected. |
| `lwb1.fx.error.fx_closing_rate_read_not_authorized` | ليست لديك صلاحية قراءة أسعار الإقفال. | You are not allowed to read closing rates. |
| `lwb1.fx.error.fx_run_key_invalid` | بيانات المركز ناقصة. | The position data is incomplete. |
| `lwb1.fx.error.fx_settlement_input_invalid` | أرصدة المركز غير صالحة. | The position balances are not valid. |
| `lwb1.fx.error.fx_preflight_duplicate_position` | المركز مكرر في الطلب. | The position is duplicated in the request. |
| `lwb1.fx.error.fx_preflight_position_failed` | تعذّر تحضير هذا المركز. | This position could not be prepared. |
| `lwb1.fx.error.fx_preflight_too_many_positions` | عدد المراكز أكبر من 500؛ ضيّق العملات. | There are more than 500 positions; narrow the currencies. |
| `lwb1.fx.error.fx_residual_treatment_not_decided` | ترحيل فروق التقريب غير مفعّل بعد. | Posting of rounding differences is not enabled yet. |
| `lwb1.fx.error.fx_estimated_confirmation_not_enabled` | تأكيد الأسعار التقديرية غير مفعّل. | Confirming estimated rates is not enabled. |
| `lwb1.fx.error.fx_spot_confirmation_not_enabled` | تأكيد الأسعار الفورية غير مفعّل. | Confirming spot rates is not enabled. |
| `lwb1.fx.error.fx_classification_approval_not_enabled` | اعتماد التصنيف غير مفعّل. | Approving a classification is not enabled. |
| `lwb1.fx.error.fx_rate_not_found` | السعر غير موجود. | The rate was not found. |
| `lwb1.fx.error.fx_source_not_found` | مصدر السعر غير موجود أو غير فعّال. | The rate source does not exist or is not active. |
| `lwb1.fx.error.fx_evidence_invalid` | المصدر أو مرجع الإثبات غير صالح: حتى 200 حرف دون مسافات في الطرفين. | The source or evidence reference is not valid: up to 200 characters with no leading or trailing spaces. |
| `lwb1.fx.error.fx_observed_rate_needs_source_and_evidence` | السعر المرصود يحتاج إلى مصدر ومرجع إثبات. | An observed rate needs a source and an evidence reference. |
| `lwb1.fx.error.fx_rate_not_proposed` | السعر ليس في حالة اقتراح. | The rate is not in the proposed state. |
| `lwb1.fx.error.fx_independent_decision_required` | يجب أن يقرّر مستخدم آخر غير من أدخل السعر. | A user other than the one who entered the rate must decide. |
| `lwb1.fx.error.fx_decision_not_permitted` | ليست لديك صلاحية هذا القرار. | You do not have permission for this decision. |
| `lwb1.fx.error.fx_confirmed_rate_exists` | يوجد سعر مؤكَّد لهذا التاريخ؛ اقترح تصحيحاً له. | A confirmed rate exists for this date; propose a correction instead. |
| `lwb1.fx.error.fx_rejection_note_required` | سبب الرفض مطلوب. | A reason for the rejection is required. |
| `lwb1.fx.error.fx_source_code_invalid` | رمز المصدر غير صالح: أحرف إنجليزية كبيرة وأرقام ونقطة وشرطتان فقط، حتى 30 حرفاً. | The source code is not valid: capital English letters, digits, dot, hyphen and underscore only, up to 30 characters. |
| `lwb1.fx.error.fx_source_name_invalid` | اسم المصدر غير صالح: من 1 إلى 120 حرفاً دون مسافات في الطرفين. | The source name is not valid: 1 to 120 characters with no leading or trailing spaces. |
| `lwb1.fx.error.fx_source_description_invalid` | وصف المصدر غير صالح: من 1 إلى 1000 حرف. | The source description is not valid: 1 to 1000 characters. |
| `lwb1.fx.error.fx_source_code_duplicate` | رمز المصدر مستخدم من قبل. | The source code is already used. |
| `lwb1.fx.error.fx_classification_exists` | يوجد تصنيف لهذا الحساب بالتاريخ نفسه. | A classification already exists for this account on the same date. |
| `lwb1.fx.close.partial` | أسعار الإقفال ناقصة لـ {missing} من العملات؛ يُرفض تشغيل إعادة التقييم لها. | Closing rates are missing for {missing} currencies; a revaluation run for them is refused. |
| `lwb1.fx.close.periodClosed` | تاريخ نهاية الفترة يقع في فترة مالية مقفلة. | The period-end date falls in a closed fiscal period. |
| `lwb1.fx.rev.partial` | نتيجة جزئية: استُبعد {excluded} من المراكز وعُرض {shown}. راجع تبويب «غير المُعاد تقييمه». | Partial result: {excluded} positions were excluded and {shown} are shown. See the "Not revalued" tab. |
| `lwb1.fx.rev.periodClosed` | تاريخ نهاية الفترة يقع في فترة مالية مقفلة؛ المعاينة لا ترحّل شيئاً. | The period-end date falls in a closed fiscal period; the preview posts nothing. |
| `lwb1.fx.error.fx_currency_invalid` | رمز العملة غير صالح. | The currency code is not valid. |
| `lwb1.fx.error.fx_rate_kind_invalid` | نوع السعر غير صالح. | The rate kind is not valid. |
| `lwb1.fx.error.fx_estimated_rate_needs_note_and_evidence` | السعر التقديري يحتاج إلى ملاحظة عن الطريقة ومرجع إثبات. | An estimated rate needs a method note and an evidence reference. |
| `lwb1.fx.error.fx_rate_cannot_supersede_itself` | لا يحل السعر محل نفسه. | A rate cannot replace itself. |
| `lwb1.fx.error.fx_supersede_invalid` | لا يمكن استبدال هذا السعر بالسعر المقترح. | This rate cannot be replaced by the proposed rate. |
| `lwb1.fx.error.fx_classification_invalid` | بيانات التصنيف غير صالحة. | The classification data is not valid. |
| `lwb1.fx.error.fx_classification_actor_is_not_the_approver` | المعتمِد المسجَّل للتصنيف ليس المستخدم الحالي. | The recorded approver of the classification is not the current user. |
| `lwb1.fx.error.fx_classification_self_approval` | لا يجوز أن يعتمد التصنيف من اقترحه. | The proposer of a classification cannot approve it. |


## 10. Local work packages and evidence
Ownership note: Local owns the former reserved frontend files, so "held" below means held by a backend or owner gate, not by a reservation.
| WP | Content | Status |
|---|---|---|
| WP-C8-1 | Part 1 fixes F-1, F-3, F-4 (with null zone and late-zone default), F-7, F-8, F-9 and the history note F-2 in `ExchangeRates.tsx`, `messages.lwb1.fx.ts` (Part 1 keys only), tests: fixed-clock company-zone test, future badge, scoped decimals message, history note, no-GUID DOM assertion, AR/EN parity; brief must bind criteria A2, A6 (server-mocked), A8 (incl. the America/New_York `formatDateOnly` case) and findings M-3, M-4, M-5, L-1..L-3 and N-1 of the reviews | RELEASED now with that brief |
| WP-C8-2 | Optional F-5 "rate on a date" lookup using `resolveExchangeRate` | RELEASED now (optional) |
| WP-C8-3 | NEW files only, no `OPS_ROUTE_PREFIXES` entry, no export from `index.ts`, no route: pure files under `packages/api-client/src/lw/ops/` (`fx*.ts`): adapters against the section 7 proposal with FAKE-transport tests (path guard, `guid()`, GET/POST only), types for rates, coverage, sources, classification, preview | RELEASABLE as new files only; NOT wired into any route; the `OPS_ROUTE_PREFIXES` entry waits for G-A |
| WP-C8-4 | Pure helpers (NEW files): company-zone date-time helpers (null zone = UTC) and a calendar-date helper that never shifts a `yyyy-MM-dd` value (wraps `formatDateOnly`, with a west-of-UTC test), refusal-code to key mapper, exact-decimal string formatters (no arithmetic) with tests | RELEASED now |
| WP-C8-5 | Part 2 screens (6A..6D), route registration, tab registration | HELD by G-A..G-J |
| WP-C8-6 | Revaluation approval/apply, journal region, settlement/difference reports | HELD by HELD-1/HELD-2 |
Evidence to attach to each UI PR: requirement-to-implementation traceability checklist against sections 5-8; reference (this document) versus actual screenshots at 3 sizes x AR/EN x tool states; shared component and interaction tests; typecheck, production build, `tools/verify/check-qa.js`, whole Playwright smoke suite; Tauri compile check; backend and integration evidence reported separately by layer (source / browser mock / real backend / native; native NOT VERIFIED unless run).

## 11. OWNER QUESTIONS (one consolidated set; recommendation first; none authorizes SQL, activation or a preset; questions already answered by an approved decision are NOT re-asked, see the closing list)
| # | Question | Recommendation |
|---|---|---|
| Q-C8-1 | Sitting A (D-254): which presets hold `closing.approve`, `fxrevaluation.request/approve`, `fxclassification.configure`? Today none does, so no real user can reach Part 2. Also: create a read-only VIEW code for the classification list (today only the privileged write code `company.fxclassification.configure` exists; a read-only screen must not require a configure right). Backend request R-C8-5; no code name is invented here. | Grant to a dedicated accountant/approver role only; keep requester != approver; add a separate view code. |
| Q-C8-2 | FXQ-6: create catalogue codes for classification approval, spot confirmation and estimated confirmation? | Keep refused (fail closed) until Q-FX-006 and Q-FX-003 are answered; the UI shows them disabled with the reason. |
| Q-C8-3 | Who defines and maintains rate sources, and under which code? | A new catalogue-only privileged code (for example `company.exchangerates.sources.configure`); no legal source is preset (Q-FX-006). |
| Q-C8-4 | Which permission rejects a proposed rate (none is named)? | Reuse `company.exchangerates.closing.approve`. |
| Q-C8-5 | Classification maker-checker needs a pending-proposal store (new migration). Authorize a migration request? | Yes, as a separate exact-hash request; until then classification stays read-only. |
| Q-C8-6 | NARROWED. The classification itself is NOT in question: the approved basis stays (FXQ-5 keeps document-type rules; B2-FXS-3 contractual-fact derivation: advance for goods = non-monetary, receivable/payable and foreign cash/bank = monetary, audited attribute; plus the stored approved row; conflict refused: `FxMonetaryClassificationDeriver.cs` 15-30, `MasterFxClassificationService.cs` 24-26). The only open point: for GL accounts that NO contractual fact covers, does Q-FX-005 answer A (\"explicit attribute defaulted by chart account type\", e.g. inventory and prepayments) apply, or D-646 FX-2 (no row = unclassified = refused)? | Keep the contractual-fact derivation plus explicit approved rows; NO default by account type for uncovered accounts (D-646 FX-2); reconcile Q-FX-005 text accordingly. Conflicting records for the owner: D-637 (final resolution adopting the Q-FX-005 answer A, attribute defaulted by chart account type, as the implementation answer) versus D-646 FX-2 (explicit approved configuration, fail-closed when ambiguous) and D-649 (alternatives rejected: inferring classification from account type, not FX-2). Compatible reading, if the owner prefers: a type-based default only as a PREFILLED PROPOSAL that still needs explicit independent approval and is never applied unapproved. |
| Q-C8-7 | FX gain/loss account mapping (D-202 versioned company mapping pattern). Q-FX-001 is APPROVED (direction: dedicated mapped rounding-residual correction, maker-checker, never gain/loss) and is NOT re-asked; only the gain/loss mapping, the activation and the guard replacement (Q-FX-011, exact-hash) remain. Needed only before HELD-1. | Mapping as versioned company setting. |
| Q-C8-8 | Still unresolved and fail-closed: Q-FX-003 (IAS 29 / Syrian pound), Q-FX-006 (rate sources and estimated rates), Q-FX-011 (guard replacement; register status PROPOSED, OWNER-AUTHORIZATION, exact owner authorization pending), D-214 (posting activation). | No action requested now; recorded once. |
Already answered, deliberately NOT asked: Q-FX-001 (APPROVED direction), Q-FX-008 (ACCEPTED-RECOMMENDED; Answer field is the implementation answer, D-637/D-048; the later implementation gate is tracked separately), FXQ-5 classification basis, D-671 carrying-value method.

## 12. Requests and proposed tracker rows (text only; `docs/COORDINATION.md` is not edited here)
* R-C8-1 to Cloud/Local backend: contract of record for section 7 (G-A), composition (G-B), read methods (G-C), audit events (G-D), server-side positions and central validator (G-G).
* R-C8-2 to backend: `nameAr` on the exchange-rate overview `currencies[]` (F-6).
* R-C8-4 to backend: serve `periodState` (open/closed/unknown) on coverage and preview (states of PAGE-PATTERNS row 10; UI: `closed` has strings, `open` and `unknown` show no period text); the closed-period rule itself stays a server rule.
* R-C8-5 to backend/owner: a read-only view permission code for the classification list (Q-C8-1).
* R-C8-3 to Local: catalogue merge and glossary entries (G-J); WP-C8-1..4.
* Tracker rows: `UI-C8-P1` Exchange rates delta, RELEASED to Local (WP-C8-1, WP-C8-2, WP-C8-4); `UI-C8-P2` FX closing rates, sources, classification view, revaluation preview, BLOCKED on G-A..G-J (no HTTP route today); pre-work WP-C8-3 (new fx adapter files, fake-transport tests) RELEASED but unwired; `UI-C8-HELD` revaluation approval/apply, difference reports, BLOCKED on HELD-1/HELD-2, D-214, Q-C8-7.

## 13. Design-basis labels and revision history
Labels: CONTRACT-DERIVED = read from source routes and codes (sections 1, 7 limits); BASELINE-DERIVED = existing production page and shared kit (section 5); `derived, needs fidelity review` = layouts of section 6 (G1 open); `proposal` = section 7 and section 11 recommendations.
| Rev | Date | Change |
|---|---|---|
| 1 | 2026-12-17 | Initial clearance on `58aeb372d`. Source-verified; check-qa OK on a scratch catalog; no builds, tests or browser runs; Arabic not human-reviewed; no accounting rule, source or rounding invented. |
| 2 | 2026-12-17 | Fixes of the independent review (`design-clearance-c8-review-2026-12-17.md`, 1 High, 5 Medium, 8 Low), each re-verified against source and decisions before adoption: **H-1** Q-C8-6 narrowed to the single open point (Q-FX-005 defaulted-by-account-type versus D-646 FX-2 for accounts no contractual fact covers); the approved FXQ-5/B2-FXS-3 derivation is stated as approved in 1B and 6C. **M-1** Q-FX-008 (ACCEPTED-RECOMMENDED) dropped from the open list, Q-FX-001 (APPROVED) no longer re-asked, residual banner and refusal text reworded to "posting is not enabled yet"; closing list of answered questions added. **M-2** closed-period and partial-data states added to 6A and 6D with strings, `periodState` proposal (R-C8-4) and criterion B8; read-only-after-approval recorded as not applicable. **M-3** F-8 (`ExchangeRates.tsx` 140 `toLocaleString`) with fix, criterion A8, WP-C8-1. **M-4** page region order corrected from source, A2 rewritten with a 12-currency fixture and no collapse claim. **M-5** F-1 and A6 restated: client guard unchanged, defect real for a server `too_many_decimals`. **L-1** F-7: 412 maps to `fx.conflict` on this page; `precondition_required` developer-only. **L-2** F-4: null zone = UTC, late zone arrival, untouched-field rule, A3 extended. **L-3** F-9 valid-from formatting and `bdi`. **L-4** ten source codes: 7 drafted, 3 listed as developer-only. **L-5** gated, "No change", «رقم نسخة», Arabic count phrase. **L-6** one UI term "revaluation", glossary gap recorded (1B-1). **L-7** D-4 basis corrected. **L-8** classification screen no longer gated by the configure code; view code requested (Q-C8-1, R-C8-5). Release: WP-C8-2, WP-C8-3, WP-C8-4 releasable; WP-C8-1 releasable with the stated brief. No builds, tests or browser runs; Arabic not human-reviewed. |
| 3 | 2026-12-17 | Fixes of the delta review (`design-clearance-c8-delta-review-2026-12-17.md`, 1 Medium, 5 Low), each re-verified against source and decisions: **N-1** (Medium) F-9 and A8 now require `formatDateOnly` (`format.ts` 262-266, no time zone) instead of `formatDate` (47-50, converts through the company zone, west-of-UTC day shift), with a New York test case in A8; WP-C8-4 date helper bound to the same rule. **N-2** key count corrected to 148 (recounted: 137 + 11). **N-3** criteria reordered A7 before A8, B7 before B8. **N-4** `periodState` `unknown` specified in 6A/6D/R-C8-4: no string, no period text, no open assumption. **N-5** Q-C8-6 cites D-637, D-646 FX-2 and D-649 with the compatible reading; Q-C8-8 states Q-FX-011 as PROPOSED, exact owner authorization pending (register and D-637 verified). **N-6** WP-C8-3 added to tracker row UI-C8-P2. Scratch catalog of all drafted strings passes `tools/verify/check-qa.js`. No builds, tests or browser runs; Arabic not human-reviewed. |
