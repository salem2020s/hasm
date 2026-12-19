# LW-M18 M-A: enumeration of the remaining 3.13 sub-slices (T-CDF-005 step 1)

Source of the aggregate: `docs/roadmap-evidence.json:1283-1302` (id `remaining-subslices`, count 28, class NOT_IMPLEMENTED, blocker "OQ-A, D-471, ODP-10 (D-529), V-12, D-576"); its title names: S4d3-5k (and the S4d3-3..5k chain), 5i/5j after D-527, S4d-8 activation, NC S4-S8, the S7 cheque adapter, "others". Slice definitions: `docs/PHASE-3.13-S4D3-5-IMPLEMENTATION-PLAN.md` section 3 (lines 26-80) and `docs/PHASE-3.13-5K-PREREQUISITE-CHECK.md`.

Method: for each slice the plan's content was compared with files present on this base (`ls`, `find`, `grep` only; nothing compiled or run for this table). "Present" means a file implementing the named content exists, NOT that the slice is complete or reviewed; the roadmap evidence stamp (`152851e2`) predates this base, so every status is UNVERIFIED against the tracker until Cloud confirms.

| # | Sub-slice | Plan reference | Migration | Evidence found on this base | Observed status |
|---|---|---|---|---|---|
| 1 | S4d3-5a issue-clearing selector, `ClearingEnabled` false pin | plan:45-48 | none | `CommercialAccounting/IssueClearingSelector.cs`, `CommercialClearingOptions.cs` (flag false: 5K-PREREQUISITE-CHECK.md:50) | present |
| 2 | S4d3-5b issue-counter override in StockPosting | plan:50-51 | none | `Inventory/StockPosting.cs` mentions `IssueCounterOverride` (grep) | present |
| 3 | S4d3-5c KC column and K-class guard | plan:53-56 | company | `tools/schema/company-0050-commercial-issue-counter.cjs` | present |
| 4 | S4d3-5d KC configuration service, API, screen field | plan:58-59 | none | `Inventory/InventoryAccounting.cs` and `InventoryAccountingEndpoints.cs` mention the flag; UI part not checked | partly present, UI NOT VERIFIED |
| 5 | S4d3-5e per-issued-line record, writer and reader | plan:61-63 | company | `company-0051-issue-line-record.cjs`, `IssueLineRecordWriter.cs`, `IssueLineRecordReader.cs` | present |
| 6 | S4d3-5g accounting event record, late-link guard | plan:65-67 | company | `company-0052-accounting-event-record.cjs`, `CogsReclassProtection.cs` | present (late-link trigger content NOT VERIFIED) |
| 7 | S4d3-5h shape 1 reclass effect | plan:69-70 | none | `CommercialCogsReclassEffect.cs` | present, registered in test composition only (per plan) |
| 8 | S4d3-5i shape 2 effect, revenue and reclass date | plan:72-73; D-527 | none | `Shape2CogsHoldClassifier.cs`, `company-0053-revenue-recognition-record.cjs`; 5K-PREREQUISITE-CHECK.md:50 says "slice i merged does not hold" | NOT COMPLETE (blocked on D-527 reading) |
| 9 | S4d3-5j invariant enforcement and re-creation | plan:75-76 | none | `CogsReclassRecreateService.cs`, `CogsClearingEffectJudge.cs` | present |
| 10 | S4d3-5k lift of the COGS refusals | plan:78-80 | company (MIGRATION 4) | no migration after 0059 touches the 0049 guard (`ls tools/schema`) | NOT STARTED; prerequisites in 5K-PREREQUISITE-CHECK.md |
| 11 | S4d3-3 remaining judgments | plan:42 | none | `CommercialEffectJudge.cs`, `CogsClearingEffectJudge.cs` | NOT DETERMINABLE FROM CODE (no slice marker) |
| 12 | S4d3-4 S4b derivation extension | plan:43 | none | `CommercialReconciliationPlanner.cs` mentions the flag | NOT DETERMINABLE FROM CODE |
| 13 | S4d-8 activation (D-214 gate, composition) | `PHASE-3.13-S4D-8-RECOVERY-DESIGN.md`, `S4D8-R1-PLAN.md` | none | `RecoveryRecheck.cs`, `RecoveryClassifier.cs` exist; production registers only `purchase_order` (roadmap-evidence note) | activation NOT DONE (Cloud/owner gate, D-214) |
| 14-18 | Notification Center S4, S5, S6, S7, S8 | `docs/PHASE-NOTIFICATION-CENTER.md` | none | Inbox sources for cheque due and low stock exist (`Inbox/ChequeDueAlertSource.cs`, `LowStockAlertSource.cs`); S1-S7 stated merged in the LW-BATCH1 assignment (M17 text) | S4..S7 apparently merged, S8 waits for the owner's NC scope; per-slice mapping NOT VERIFIED |
| 19-28 | "others" (10) | none named | - | the aggregate names no further slice | NOT DETERMINABLE FROM CODE: ten slices cannot be enumerated from the repository; Cloud must supply the tracker rows |

## Result
- 18 of the 28 are named or derivable: 10 slices of the S4d3-5 chain, S4d3-3, S4d3-4, S4d-8 and five NC slices. Of the chain, present files indicate 5a, 5b, 5c, 5e, 5g, 5h, 5j; 5d partly; 5i incomplete; 5k not started.
- The tracker count "28 NOT_IMPLEMENTED" is therefore stale for at least 8 rows if the "present" findings are confirmed (D-576 and `152851e2` stamp). The correction to `docs/PHASE-3.13.md` and `roadmap-evidence.json` is a Cloud item (CLOUD-REQUESTS C-1).
- Rows 19-28 are recorded in NEEDS N-6.
- Next sub-tasks of T-CDF-005 (contracts, catalog notes, sealed-document batches) for the NOT-complete rows 8 and 10 are gated by OQ-A, D-471, D-529 and the 5k prerequisites; no code is started for them.
