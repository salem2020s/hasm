# LB-MASTER-02-FULL blockers and dependencies (Cloud preparation, 2026-12-16)

Nothing here authorizes a migration, SQL activation, posting, permission code or protected change. Migration needs are REQUESTS, never slices.

## 1. What blocks which slice
| slice | blocker / open item | effect | owner | state |
|---|---|---|---|---|
| M2-REC-01a/01b | R-M2-01: the meaning of `PayloadRef` (opaque string) and the actor identity of scheduled drafts are undecided | seams stay fail-closed (`recurring_payload_source_not_registered`, `recurring_draft_actor_not_registered`); the adapter and its tests are still deliverable; M2-REC-05 uses test-only seams declared in the test file | Cloud / Owner | fail-closed by design |
| M2-REC-06, M2-QA-03 | N-2: no durable cycle-snapshot persistence (needs a migration, not authorized) | tests assert the fail-closed refusal of an unprovable replay, never a durable guarantee | Owner (migration) | OPEN, not claimed |
| M2-REC-04R | N-10a: Inbox source key and durable once-per-key delivery are Cloud/Codex (D-673) | projection delivers only alerts derivable from durable ledger facts; transient and awaiting-approval alerts reported `not_derivable` | Cloud / Codex | partial by decision |
| M2-PUR-01a | pending purchase accounting entries: no authoritative read known while D-214 gates are closed; GRNI account identity from `PurchasePostingAccounts` | the pending-entry fact refuses `grni_pending_entries_unknown` and writes ONE NEEDS row unless the lead supplies the source | Cloud (accounting) | to be confirmed at launch |
| M2-PUR-01a/01b | GRNI all-suppliers permission code (OPEN) | not touched: `IGrniAllSuppliersAuthority` is the Cloud adapter already on the base | Owner | out of scope |
| M2-PUR-09, M2-PUR-08 | M2-PUR-05: no read-only engine issue-cost capability (costing engine is Cloud) | `ReadEngineIssueCost` answers null; the application refuses `cost_unprovable`; the test asserts the refusal | Cloud | BLOCKED, fail-closed |
| M2-SAL-08 | M2-SAL-05 remainder: no sales-document-to-stock-posting lineage while D-214 is closed; amounts of earlier returns stored nowhere; expired-return policy is an owner question; foreign-currency originals and overridden prices answer null (N8 open items 1-3) | first-return facts only; the rest asserted as refusals | Cloud / Owner | BLOCKED, narrowed |
| M2-FXS-05 | M2-FXS-01/06: no per-open-item carried rate and base, OA-23 undecided, T-FX-002 | positions are test values; no ledger-derived positions | Owner | BLOCKED, narrowed |
| M2-RPT-05, M2-QA-07 | designer audit event ids 1114..1117 unallocated; `IReportDesignAudit` has no production implementer | audit rows of design changes are not asserted; request N-14 | Cloud | request |
| every PG slice | NuGet packages and the isolated cluster through `scripts/test-pg/local-pg-test.sh` only (offline `--no-restore`) | a missing package is a NEEDS row for the owner prefetch | Owner | environment |
| all production files | protected scan tests (Purchasing, Sales, designer, engine callers, reservations) | file content rules in assignment section 1 | Cloud | rules documented |
| expected-count registry | each new PostgreSQL class needs a registry line (R-M2-03) | Local writes the request; the lead applies it under DP-02 | Cloud | request |

## 2. Owner decisions that stay OPEN and OUT of the package
D-214 posting gates, D-569, 0074 activation, FIN-05/07/08/09, DATA-04, the GRNI all-suppliers permission code, OA-23 (dated allocation), T-FX-002, expired-return policy (CQ-13), N-2 persistence migration, N-10a durable sink. No slice depends on a decision being made; every one stays fail-closed.

## 3. Cloud-owned contracts that must be in place first
| item | state on the provisional base (3647f4ae7) |
|---|---|
| approved N-3 recurring contract (`ReplaceAsync`, Edit/Claim modes, fail-closed snapshot registry) | present |
| `SqlRecurringTemplateStore` (Local A1) and run ledger 0073 | present |
| N-8 Cloud adapters (`SalesReturnFactsSource` + loader + mapper, `SalesFulfilmentReaderAdapter`, `SqlSalesTrackingFactsReader`, `MasterReadAuthorityAdapters`) | present, read-only |
| N-9 `createDisabled` flag in the designer store and `SqlReportDesignStore` | present, read-only |
| `SqlReservationStore`, `SqlFxRateSourceStore`, `SqlSupplierInvoiceClearingReader/Writer` | present |
| N-6 guard allow-lists | merged lineage present; `claude/lbm-n6-guards` round 10 has open requests (M-23, M-24): the launch base must contain the REVIEWED head |
| Part B (RES-01, RES-03, FXS-03) | present at 3647f4ae7 (the `edit_existing` contingent paths require it) |

## 4. Isolated development versus final integration
- Isolated Local development needs only the launch base (compiling tree, migrations 0076-0082 installed on the isolated cluster) and the input documents. All 32 slices are deliverable in isolation; blocked parts are expressed as refusals plus NEEDS rows.
- Final integration (Cloud, after Local): DI registration and per-company construction of the adapters, route call sites (warehouse deactivation guard, recurring factory, report export, GRNI and return adapters), the permission/authority mapping, the registry lines, the allow-list lines of the protected guard tests if a new rule was unavoidable, payload/actor decisions, designer audit ids, independent review (accounting and security by Opus) and PostgreSQL validation through `scripts/test-pg/cloud-validate.sh`.

## 5. Why only 12 production slices (report of the search for more)
Searched: `hasm-query.js ready` (3.8C, 3.8D, 3.12, 3.13, 4.0, 4.1 are outside the six admitted module prefixes or behind D-214/owner decisions), `docs/ROADMAP.md`, `docs/COORDINATION.md` sections (g) and (l), the older MASTER-02 inventory and a port-by-port search for interfaces without a production implementer inside the six prefixes. Result:
- Genuine and eligible (included): IRecurringDraftPort, IGrniReadSource, IPurchaseReturnFactsSource, ISalesDraftPort, IQuotationReader (the five ports without any implementer), the derived recurring alert projection (D-673, replaces the blocked REC-04), and the three loaders of the return snapshot.
- Found but NOT eligible: `IAtomicReversalPort` (costing engine, Cloud; a guard test forbids a production implementer), `IRecurringAlertSink` (needs the Inbox/durable sink, Cloud/Codex), `IReportDesignAudit` (event ids unallocated), a period-end FX position source (OA-23 undecided, no per-open-item carried base), the read-only engine issue-cost (costing engine), the sales tracked-return remainder (D-214 lineage), additional designer producers for further report families (the approved scope is nine producers; the definition catalogue lives outside `Reporting/Designer/`, and the family export permission codes are undecided, DP-01), wiring of any adapter (Cloud).
- Consequence: P-RPT, P-RES and P-FXS have NO planned production slice. They stay admissible only through defect-contingent edit paths of Local-authored files (Master report import, the two Part B reservation adapters, the Part B FX preflight), which the PostgreSQL classes of the phase may legitimately need to correct. If the lead prefers not to reserve contingent paths, the alternative is a Cloud decision on one of the not-eligible items above; the seven-phase admission requirement is not weakened and no filler was invented.
