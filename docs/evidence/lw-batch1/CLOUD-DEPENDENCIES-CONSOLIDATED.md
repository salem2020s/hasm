# LW-BATCH1: consolidated Cloud dependency requests for the next base refresh

Status: prepared by Local from the repository state of branch `local/LW-BATCH1`. This file consolidates, it does not replace, the per-milestone request files listed under each heading. Nothing here is a claim of delivery of any Class B, accounting or production-gate item. Everything Local ran is LOCAL EVIDENCE only.

## A. Defects in Cloud-owned files (not blocking Local)
| id | artifact | exact defect | evidence |
|---|---|---|---|
| A-1 (N-27) | `tests/integration/Hasm.Database.IntegrationTests/Lw14/CommercialPrintSourceTests.cs` lines 44 and 173 | `Why(...)` reads `r.Error` (JSON parse) while building an eager assertion message for a successful `%PDF` response, so 1 of 5 tests fails. Make `Why` tolerate a non-JSON body or build the message lazily. Product code is not implicated | VALIDATION-RESUMED-2026-12-15.md; NEEDS N-27 |
| A-2 (DF-04) | geometry spec, `geometry en 960x600 journal` | `jrnLinesAboveBar` expected 1, got 0 (23 of 24 geometry cases pass). Assigned to Cloud by management | owner-run `npm --prefix src/frontend run test:geometry` |

## B. Registration and wiring that only Cloud may do (files outside Local's write paths)
Per-milestone detail is in the files named; the items below are the ones needed for the screens and services Local delivered.

| id | what Cloud registers | where it is described |
|---|---|---|
| B-1 | `Object.assign(catalog.ar, lwb1Ar)` and the `en` twin (merge of `pages/Lw16/kit/catalog.ts`, which now also carries the print library, standard templates, recurring runs, report designs and bank workbench catalogs: keys `lwb1.plib.*`, `lwb1.rec.*`, `lwb1.dsg.*`, `lwb1.rwb.*`) | lw-m16/CLOUD-REQUESTS.md; lw-m26/CLOUD-REQUESTS.md |
| B-2 | shell routes, navigation entries and a transport adapter (an authenticated `ReportTransport`: `getJson`, optional `download`) for every Local page: `PrintLibraryPage`, `StandardTemplatesPage`, `RecurringRunsPage`, `ReportDesignsPage`, `UnmatchedLinesPage`, `DifferencePage`, `FlagsPage`, `DocumentMovementPage` and the earlier Lw16/26/27 pages (`App.tsx`, shared ui and api-client are outside Local's paths) | lw-m26/CLOUD-REQUESTS.md; lw-m27/CLOUD-REQUESTS.md (N-19, N-20) |
| B-3 | LW-M21 allocation writes: service registration, endpoint mapping, endpoint-matrix rows, and a REAL `IAllocationApprovalAuthority` (the production default `UnavailableAllocationApprovalAuthority` denies everyone, so approval is fail-closed; D-637: `company.allocations.allocate` only prepares and requests) | lw-m21/WIRING-REQUEST.md item 6; lw-m21/ENDPOINT-MATRIX-REQUEST.md; docs/api-contracts/lw-allocation-writes.md |
| B-4 | LW-M23 cheque write seam, credit-limit check registration (evaluator, check and tests already exist; only registration remains), allocation-posting coordinator registration is NOT requested while its gate and journal mapping are undecided | lw-m23/WIRING-REQUEST.md |
| B-5 | LW-M25 scheduler sweep and DB lease hosting (hosted service is Cloud's) | lw-m25/WIRING-REQUEST.md |
| B-6 | LW-M17 and LW-M19 wiring, error-code registrations and PG class registry entries | lw-m17/WIRING-REQUEST.md; lw-m19/WIRING-REQUEST.md, ERRORCODES-REQUEST.md, PG-REGISTRY-REQUEST.md |
| B-7 | LW-M21 PG registry: the flat-namespace classes `AllocationWriteSeamTests`, `AllocationOpenGateTests` and LW-M28 `CashPostingD214QaTests` are run by the one-shot wrapper by class name; the wrapper refuses folder-derived namespaces, so the registry must list them under `Hasm.Database.IntegrationTests` | lw-m21/PG-REGISTRY-REQUEST.md |
| B-8 | print permissions registration (4 print template codes) so the print routes stop answering 501 `print_not_enabled`; production registration of print sources needs the P-20 security review first | N-26; PrintTemplateEndpoints.cs |
| B-9 | report-designer: `IReportDesignStore` and `IReportDesignAudit` real registrations; until then every designer route answers 501 `report_designer_not_enabled` (the Local list screen shows the gated state) | ReportDesignerEndpoints.cs header |
| B-10 | `CompanyMigrationContextReader` (Cloud-owned) and the production `IMigrationContextProvider` (the runner answers `migration_context_not_available` until it exists), permission `company.migration.analyze`, production `IAllocatableDocumentTypes` | N-8; lw-m19 |

## C. Schema and migration authorizations (Local may not write SQL)
| id | needed artifact | blocks | source |
|---|---|---|---|
| C-1 | company migration 0077 `supplier_invoice_clearing` table (absent from `CompanySchema`; search finds no constant) | LW-M22 M-A persistence and the PostgreSQL facts of M-C/D/F/G | NEEDS N-15, N-25 |
| C-2 | link storage between a cheque and invoices/receivables (the cheque has `PartyId` only) | LW-M23 M-B | NEEDS N-25 |
| C-3 | template table 0078 (no schedule template source) | LW-M25 M-A remainder | NEEDS N-16 |
| C-4 | report design tables 0079 (the in-memory store exists; a PostgreSQL store needs a table) | LW-M25 M-B, report designs screen leaving the gated state | NEEDS N-24 |
| C-5 | stage persistence, reference-history SQL (M7 is "exact-SQL authorization"), inventory-movement SQL, encrypted originals schema | LW-M24 M-A..M-E | NEEDS N-23; docs/PHASE-3.27-DATA-MIGRATION-DESIGN.md |
| C-6 | MIGRATION-REQUEST-1 and -2 (Class B) | LW-M19 M-B/M-C production adapters | lw-m19/MIGRATION-REQUEST-1.md, -2.md |

## D. Decisions, reviews and gates (not code)
| id | needed | blocks |
|---|---|---|
| D-1 | independent review of Q-ACC-010/011 and the lead's confirmation | LW-M23 M-F inter-branch |
| D-2 | T-TAX-001 | LW-M22 M-B |
| D-3 | the receivable control-account mapping (DP-04 OQ-1, DP-07) | any journal shape for allocation posting or sales return reversal; Local has NOT invented one (the posting coordinator's mapping port stays `Unavailable` in production) |
| D-4 | V-37 / D-646 reconciliation close design (P-07) | LW-M25 M-C |
| D-5 | T-FX rates, T-RPT-005, P-22 | LW-M25 M-D mixed-currency aggregation |
| D-6 | independent reviews, the owner's per-gate instruction, the T-ACC chain and the PA-3 guard; and a lead instruction naming each task for LW-M29 | any claim of LW-M28/M29 DELIVERY (Local runs the supported D-214 test composition and records results as LOCAL EVIDENCE only; reversal paths are avoided because the PA-3 guard is not given; `InvoiceRoundingTolerance.Enabled` has no test opening) |
| D-7 | Linux confirmation Q-LNX-001/002, directory reservation P-21, lead start for LW-M20 M-C, P-12 for M-D | LW-M20 M-C..M-G |
| D-8 | Q-UI-001/002 human Arabic review | no human Arabic sign-off is claimed for any Local text |
| D-9 | the sealed-document and 3.13 sub-slice enumeration (OQ-A, D-471, D-529, 5k prerequisites) | LW-M18 M-A rows 8 and 10 |

## E. Contract text gaps found while reading source
- `docs/api-contracts/document-movement-report.md` omits the `groups[]` fields; the endpoint source states them (docType, currency, key, documents, lines, quantity, mixedUnits, net, tax, gross).
- `docs/api-reference` groups still marked "NOT re-verified" are listed in STATE.md; the R-3 request-field tables are generated from validators and services, not from contract text.

## G. Per-milestone blocker table (final, HEAD d7797bc9c)
"Remaining" is what Local has NOT delivered; "artifact" is the exact missing item; ids refer to sections B-D and to NEEDS.md.

| milestone | delivered (see V2-HANDOVER.md) | remaining | exact missing artifact | NEEDS | section |
|---|---|---|---|---|---|
| LW-M15 | reference set, R-1, R-2, R-3 39/39 | none executable | Q-UI-001/002 human Arabic review (not a code item) | N-1 resolved | D-8 |
| LW-M16 | 12 of 12 report screens | shell routes, transport, catalog merge, `statement` gate | `App.tsx` routes, authenticated `ReportTransport`, catalog merge; DF-04 triage | N-18 resolved, N-19 | B-1, B-2, A-2 |
| LW-M17 | export service, alert source (inert) | wiring | registrations, error codes, PG registry | N-2, N-4, N-5 | B-6 |
| LW-M18 | M-A enumeration, M-B matrix, M-C drills | M-A rows 8 and 10 | sealed-document and 3.13 sub-slice enumeration decisions | N-7 resolved | D-9 |
| LW-M19 | readers, runner, closing-rate source, reservations model | production adapters | MIGRATION-REQUEST-1/2, `CompanyMigrationContextReader`, `company.migration.analyze` | N-8, N-10 | B-10, C-6 |
| LW-M20 | M-A..C evidence, M-E/F deploy files | M-D..G | Q-LNX-001/002, P-21, P-12, real Linux host | N-9 | D-7 |
| LW-M21 | M-D seam, D-637 fix, open-gate scenario | M-A; production approval authority | endpoint wiring, matrix rows, real `IAllocationApprovalAuthority`, print review P-20 | N-26 | B-3, B-8 |
| LW-M22 | M-D return eligibility, M-F tracked rule | M-A persistence, M-B tax | table 0077; T-TAX-001; receivable control mapping | N-15, N-25 | C-1, D-2, D-3 |
| LW-M23 | M-C cheque seam, M-D coordinator, M-E planner | M-B links, M-F inter-branch | cheque-to-invoice link storage; Q-ACC-010/011 review; journal mapping | N-25 | C-2, D-1, D-3 |
| LW-M24 | none | all | stage persistence, reference-history and movement SQL, originals schema | N-23 | C-5 |
| LW-M25 | M-A sweep plus in-memory lease | M-B..D | 0078, 0079, V-37/D-646, T-RPT-005, T-FX, P-22; hosted service | N-16, N-24 | C-3, C-4, D-4, D-5, B-5 |
| LW-M26 | six read-only screens (allocation panel, print library, standard templates, recurring runs, report designs, bank workbench) | print/designer writes, template body editor and preview, bank workbench writes | print permission codes (B-8); design store (B-9, C-4); data dictionary and shell route; bank-session write permissions and decisions | N-20 | B-2, B-8, B-9 |
| LW-M27 | cheque-due alert view | shell remainder | `App.tsx` and shared packages | N-19 | B-2 |
| LW-M28 | M-A derivation; M-B scenarios as LOCAL EVIDENCE | delivery claim | independent reviews, owner per-gate instruction, T-ACC chain, PA-3 guard; no `InvoiceRoundingTolerance` opening | N-21 | D-6 |
| LW-M29 | none | all | a lead instruction naming each task, plus the same D-6 items | N-21 | D-6 |

## F. What Local will NOT do without the item above
No SQL, migration or schema change; no edit of the permission catalog, presets, Program.cs, endpoint matrix, `errorCodes.test.ts`, `messages.ts`, shared packages or `App.tsx`; no reference to the D-214 test helper from `src/`; no production gate opening; no invented journal shape.
