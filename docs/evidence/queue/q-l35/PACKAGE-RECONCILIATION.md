# Q-L35 package reconciliation (released design work packages vs the actual integration tree)

Base: integration head `58aeb372db45` (plus the Q-L35 claim commit). Method: the WP tables of `docs/evidence/design/CLEARANCE-C1..C6, C9a` read in full, each file/route/key they name looked up with `git ls-files` / `grep` on this tree, and the delivery status files of Q-L19, Q-L23, Q-L26, Q-L28, Q-L29. Source-level only: nothing here is a runtime or visual result. Verdicts: DONE, PARTIAL (missing list), READY (nothing in the tree, no open gate that stops a new file), BLOCKED (reason). Agent C (`local/q-l34-c1-shell`) owns C1, the catalogue merge and the transport wiring; Q-L35 touches none of `messages.ts`, `screenRegistry.tsx`, AppShell, `commands/**`, `App.tsx`, api-client `src/index.ts`, `kit/catalog.ts`.

Integration state used: Q-L19 (`matchBody.ts`, `snapshot.ts`, `messages.lwb1.recon.ts` 168 keys, `StatementFormatGuide.tsx`), Q-L23 (backend R-1, R-2, R-4, R-9), Q-L28 (client types and fail-closed parsers for those fields, `lw/errors.ts` `parseConflictRef`), Q-L29 (`.5` refusal, magnitude fixtures, AbortError pin) are ancestors of the head. Q-L31 (review Lows of Q-L23/Q-L28, `478756b5`) is NOT merged. Q-L26 mapped nothing new (routes already mapped). `postStatementCsv` is in api-client `src/index.ts` (line 1158); `lookupEntities` / `lookupEntityLabels` are in `src/index.ts` (1722, 1733).

## C2 bank reconciliation (CLEARANCE-C2 section 14)
| WP | Asks for | Exists (path, commit) | Missing | Gates | Verdict |
|---|---|---|---|---|---|
| WP-C2-1 | `buildMatchBody`, amount grammar, section 12 fixtures; raw-body option on the shared client (R-8) | `packages/api-client/src/lw/matchBody.ts` + `.test.ts` (Q-L19; `matchAmountFromTyped`, leading-digit refusal Q-L29); `apps/web/src/matchAmountText.test.ts` | the raw-body option on `createApiClient` (R-8) in `src/index.ts`: nothing can SEND the body yet | `index.ts` is agent C's file: request to the lead | PARTIAL (R-8 sender missing; builder DONE) |
| WP-C2-2 | snapshot reader, pairing, string-only model, route allow-list | `lw/snapshot.ts` + test (Q-L19, extended Q-L28: `remainingAmount`, R-2 match-line fields, conflict refs) | nothing for the reader itself; Q-L31 Lows (real-date check, consumed-body detection) on an unmerged branch | none | DONE (Q-L31 pending integration) |
| WP-C2-3 | staging state machine: selection with 0 requests, pair default rule (OQ-13), sequential Match with stop at first refusal (F10), refusal mapping table (section 12.5), no UI | `defaultMatchAmount` only (the default rule); `lw/ops/bankReconciliation.ts` has the `match` adapter and `RECONCILIATION_REFUSAL_CODES` | the staging machine, sequential runner, refusal mapping table, tests F10 | WP-C2-1 builder is in; sending needs R-8 or the existing adapter (adapter posts through `OpsTransport`, JSON body: see note) | READY |
| WP-C2-4 | `messages.lwb1.recon.ts`, missing `error.*` codes, tests F7; the ONE index line in `kit/catalog.ts` | `messages.lwb1.recon.ts` (168 keys incl. 7 `error.*`) + `messages.lwb1.recon.test.ts` (Q-L19) | the `kit/catalog.ts` 18th-file index line (without it the keys are not in the shell catalog; `kit/catalog.ts` has no `recon`); texts for the R-1 open-session link, R-4 original-import reference, R-9 remaining-amount header (Q-L28 added none) | index line is part of agent C's catalogue merge; new texts need Arabic editorial review | PARTIAL (index line + 3 texts missing) |
| WP-C2-5 | Screen A: format region, 409 banner reuse (R-4 reference), F11 | `StatementFormatGuide.tsx` + test, 2-line mount in `StatementImportPage.tsx` (Q-L19); `parseConflictRef` for the 409 body (Q-L28) | the 409 `statement_file_already_imported` banner showing the original import (id/time) using `ConflictRef`; F11 | needs the new text keys above | PARTIAL (format region DONE; 409 banner missing) |
| WP-C2-6 | Screen B shell: header, identity strip, Tabs, sticky bar, Difference and Flags tabs reusing `BankWorkbenchPages` | `BankWorkbenchPages.tsx` exports `UnmatchedLinesPage`, `DifferencePage`, `FlagsPage` and their specs only; no session workbench page | the page shell and its host-less component | after WP-C2-2 (DONE) and WP-C2-4 keys; visual: G1 open, Cloud fidelity audit with screenshots | READY |
| WP-C2-7 | Matching tab: parameter strip, two tables, staging table, suggestions, matched list, Review/Void/Acknowledge dialogs | nothing | all | after WP-C2-3 and WP-C2-6; G1 stays OPEN (no approved reference); sending needs R-8 | BLOCKED on WP-C2-3/6 (sequencing), then READY |
| WP-C2-8 | registration row `commandOrder` 1019 via the C1 route host, geometry evidence, real-backend smoke | nothing | row and host | agent C's `screenRegistry.tsx`; after WP-C2-7 and WP-C1-3 | BLOCKED (C1 registry host, agent C); a request row is prepared in step 2 |
Backend contract requests of C2: R-1, R-2, R-4, R-9 DONE (Q-L23, PG-tested LOCAL EVIDENCE); R-3 (size rule of the unpaged report) documented only; R-8 (raw-body client option) open. Owner/design questions: OQ-13 resolved by the clearance; `.5` decided by the lead (Q-L29).

## C3 entity pickers (CLEARANCE-C3 section 10)
| WP | Asks for | Exists | Missing | Gates | Verdict |
|---|---|---|---|---|---|
| WP-C3-1 | NEW `lw/entityLookup.ts` + test: `lookupScopeOf`, `createEntityLookup({client,scope,lang})` with `search`/`labels`, unsupported kind to unavailable, chunking | typed client methods `lookupEntities`, `lookupEntityLabels` in api-client `src/index.ts`; backend routes mapped (N-4b); no `entityLookup.ts` anywhere | the adapter and its test | none (new files only; no `lw/index.ts` edit) | READY |
| WP-C3-2 | patch `b71e91af5` to `kit/*` and the Lw16/Lw26 pages with corrections | nothing applied (`b71e91af5` not an ancestor) | whole package | needs WP-C3-4 first; touches `kit/**` (Local-owned after the release, outside agent C's set) | BLOCKED on WP-C3-4 and WP-C3-1 (sequencing only) |
| WP-C3-3 | C1 route hosts build the transport with `lookup`/`lookupScope` | nothing | all | agent C's hosts | BLOCKED (agent C, WP-C1-3) |
| WP-C3-4 | 6 existing + 2 new keys in `messages.lwb1.common.ts` | none of the `lwb1.entity.*` keys on the head | all 8 keys | single owner of that file (C1 WP-C1-1 rule): agent C | BLOCKED (agent C owns the file) |
| WP-C3-5 | screenshots, geometry, evidence | nothing | all | after WP-C3-3 | BLOCKED |
Contract requests R-C3-1 (recurring template store/kind), R-C3-2 (`SearchPicker.hasMore`, optional; fallback specified), R-C3-3/4 open.

## C4 allocation panel host (CLEARANCE-C4 section 6)
| WP | Exists | Missing | Verdict |
|---|---|---|---|
| WP-C4-1 `lw/allocationRead.ts` + test | backend routes (`AllocationReadEndpoints.cs`); a free-id `AllocationPanelPage.tsx` using `ReportSpec` over the report transport (earlier slice); no `allocationRead.ts` | the typed adapters (`documentAllocations`, `allocationDetail`), state mapping | READY (export line stays HELD with agent C) |
| WP-C4-2 pure helpers in `Lw26/allocation-panel/` | none (only `AllocationPanelPage.tsx` and its test) | `counterpartOf`, reducers, `canShowAllocationsTab` | READY |
| WP-C4-3 visual `AllocationPanel` | none | all | BLOCKED: G-F recorded independent fidelity review |
| WP-C4-4 catalogue | `messages.lwb1.alloc.ts` exists (earlier slice) | the section 5 key set review/merge | BLOCKED: shared catalogue merge (agent C, with C3-4) |
| WP-C4-5 host mount in `CommercialDocuments.tsx` | none | all | BLOCKED: ship gates G-A..G-F, OQ-1 (allocatable document types: accounting decision) |

## C5 cheques (CLEARANCE-C5 section 6)
| WP | Exists | Missing | Verdict |
|---|---|---|---|
| WP-C5-1 `lw/ops/chequeWrite.ts` + test | backend `ChequeWriteEndpoints.cs`, `ChequeWriteSeamTests`; the ops transport + fake transport; no adapter | adapter, guards, gate codes | READY (the C5-W1 register row is a COORDINATION row written by the lead/Local; the `OPS_ROUTE_PREFIXES` entry and `ops` source stay with agent C: request R-C5-3) |
| WP-C5-2 pure helpers under `Lw27/cheque-write/` | `Lw27/` has only `cheque-due-alerts`; no `cheque-write/` | all five helper files | READY |
| WP-C5-3 visual forms | none | all | BLOCKED: G-G independent delta review, R-C5-5 (shared scrolling body + fixed action bar) |
| WP-C5-4 `messages.lwb1.chequewrite.ts` | none | the file (creation RELEASED; index merge HELD) | READY (file only; index line = agent C) |
| WP-C5-5 host mount in `Cheques.tsx` | none | all | BLOCKED: gates G-A..G-K, OQ-C5-1..4 (permissions, states, approval step), R-C5-5/N-1/N-2 |

## C6 report and print template designers (CLEARANCE-C6 section 11)
| WP | Exists | Missing | Verdict |
|---|---|---|---|
| WP-C6-1 `lw/ops/reportDesigns.ts` + test | backend designer service/store; `ReportDesignsPage.tsx` read-only list; `lw/ops/printTemplates.ts` (the mirror source) | the designer adapter (8 JSON routes + export descriptor) | READY |
| WP-C6-2 `lw/ops/reportDesignModel.ts` + test | none | all | READY |
| WP-C6-3 `lw/ops/printTemplateOutline.ts` + test | none | all | READY |
| WP-C6-4 visual report designer | none | all | BLOCKED: G-F fidelity review |
| WP-C6-5 catalogue | none | all | BLOCKED: after the C1 WP-C1-1 merge and C3-4 (agent C) |
| WP-C6-6 visual print designer + PRINT dialog | none | all | BLOCKED: G-F, direction decision, R-C6-7 |
| WP-C6-7 registration/hosts | none | all | BLOCKED: ship gates D-1/D-2, owner OQ-C6-1/2/4 |

## C9a role and permission administration (CLEARANCE-C9a section 7)
| WP | Exists | Missing | Verdict |
|---|---|---|---|
| WP-C9a-1 `access/accessAdmin.ts` + `access/transport.ts` + test | backend access routes; no `packages/api-client/src/access/` | adapters, injected `AccessTransport`, path guard (GUID ids, approvalRequestId, refuse `%2e%2e` and `?`, one negative test each: delta review D-M1) | READY |
| WP-C9a-2 `pages/AccessAdmin/` pure helpers | no `AccessAdmin` directory | all helpers | READY |
| WP-C9a-3 visual `AccessAdminPage` | none | all | BLOCKED: independent re-review and fidelity review; CT-2-UI relation to be recorded in COORDINATION |
| WP-C9a-4..6 catalogue `messages.acl.ts` (237 rows), shell registration, `MfaPolicy` Policy tab | none | all | BLOCKED/HELD: catalogue merge and registry (agent C), `MfaPolicy.tsx`/`components.tsx`/`packages/ui` fidelity guardrails |

## C1 (agent C, listed for completeness, not reconciled here)
C1 WP-C1-1 (catalogue merge), -2 (`postStatementCsv`: ALREADY on the head, Q-C2), -3/-4 (registry hosts and rows) are on `local/q-l34-c1-shell`; every package above marked "agent C" waits for them.

## Summary of what Q-L35 step 2 implements (no overlap with agent C's set)
1. C2: WP-C2-3 (staging machine, pure), the missing parts of WP-C2-5 (409 banner using `ConflictRef`; needs three new text keys: requested as a catalogue row), WP-C2-6 (Screen B shell, standalone, unmounted), WP-C2-7 after those. WP-C2-1's R-8 sender and WP-C2-8 registration are requests to the lead.
2. C3: WP-C3-1 `lw/entityLookup.ts`.
Other READY packages (WP-C4-1/2, WP-C5-1/2/4, WP-C6-1..3, WP-C9a-1/2) are not started by Q-L35 and are available for assignment.
