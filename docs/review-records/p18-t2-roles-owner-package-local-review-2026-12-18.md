# Independent review record: P18-T2 (operational preset matrix and the consolidated owner authorization package, 2026-12-18)

* **Pull request:** none (two documents on integration `feature/batch-1-2-cloud`, commits 91c41456 and 2f5b4bac; reviewed as of the integration head below)
* **Head SHA reviewed (full 40 characters):** 7dda10d2d1590aa28ebe5e7e56763ec44f143055 (delta confirmation; the first round reviewed 2f5b4bac7331781e2ceae5a6c3dc22623a026a9d, and the findings and checks below are from that round unless the delta section says otherwise)
* **Reviewer context:** separate Local verification agent, Claude Opus 5.5 (model family Claude Opus), review branch `local/review-d-2026-12-17`, Agent 2 under D-679. Both documents were written by the lead (Agent 1), so I am not the author's context.
* **Prompt summary:** the lead's brief P18-T2 asked for an independent review (security, separation of duties (SoD), accounting) of two documents.
  * `docs/strategy/c0/OPERATIONAL-PRESET-MATRIX-2026-12-18.md`. Check it against:
    * the live catalogue (`PermissionCatalog.cs`, `PrivilegedAccess.cs`, `PresetRoles`);
    * D-677 (s2) and (s4);
    * Q-ADM-001 and D-254.
    
    Look for:
    * SoD violations;
    * privileged-classification errors;
    * mixed scope kinds;
    * missing or wrong codes;
    * whether one scope kind per preset is sound under `AccessService` scoped evaluation;
    * any widening of Company Administrator or activation of a gated feature.
  * `docs/owner-requests/OWNER-AUTHORIZATION-PACKAGE-2026-12-18.md`. Check:
    * the factual accuracy of every claim, including the gate table, the `CashPostingGate` and 501 claims, and the D-668 supersession;
    * the 22-file hash table against P18-T1;
    * recommendation C (cash voucher and transfer `update` as ordinary) against D-677 and D-096, and its safety;
    * that nothing re-asks a decided item or claims a non-existent authorization.
* **Scope read:**
  * The two documents in full.
  * At cd7c4859 (the TAIL candidate the matrix is based on; `src/` is otherwise unchanged from integration 9dd981ce):
    * `PermissionCatalog.cs`: the catalogue, the no-preset comments and `EffectivePermissions.Has`/`CanGrant`;
    * `PrivilegedAccess.cs`;
    * the scope handling of `AccessService.cs`;
    * the update, submit and approval rules of `CashVoucherService.cs` and `CashVoucherPostingService.cs`, including `CashPostingGate`;
    * the 501 paths of `ChequeWriteEndpoints.cs`, `LocalWork/AllocationEndpoints.cs`, `AllocationReadEndpoints.cs`, `AggregationEndpoints.cs` and `ReportDesignerEndpoints.cs`;
    * `RecurringSchedulerApiSetup.cs`;
    * `ReconciliationReopenWorkflow.cs`.
  * At 2f5b4bac:
    * D-339, D-668 and D-677 in `docs/DECISIONS.md`;
    * `docs/PHASE-3.14.md` (the update classification);
    * the Q1 row of `docs/PHASE-3.12-QUOTA-SCAN.md`;
    * the Q-C13 row of `docs/COORDINATION.md`.
* **Checks run (commands and results):**
  * **Catalogue dump.** I built `Hasm.Infrastructure` at cd7c4859 offline and in Release, under the heavy lock (exit 0). A scratch console tool referencing that DLL printed, for every code: preset membership, `Resource.Scope` and `PrivilegedAccess.IsPrivilegedPermission`. It reported 245 codes, 79 of them held by no preset. This matches the matrix basis.
  * **Mechanical matrix check.** A Python script parsed the 31 rows and compared every code with the dump.
    * Every code exists, and none is already held by a preset.
    * Every code of a preset has the preset's scope kind; scope kinds are never mixed.
    * The "Privileged (MFA)" column equals "some code is privileged" for all 31 rows.
    * 78 distinct no-preset codes are placed. The only unplaced code is `company.backdatedposting.override`, as stated.
    * The codes placed twice are seven view codes, one per preparer/approver pair, which is harmless.
    * Six presets name companion view codes of another scope kind (parties, items or pricing at Company scope under Branch presets; `cashaccounts.view` at Branch scope under the Company reconciliation presets). The matrix keeps these deliberately outside the presets, as an open point.
  * **Same-preset SoD.** No preset holds a preparer code together with its approve code.
  * **Scope semantics.** In `EffectivePermissions.Has`, a Company-scope assignment covers every target, while a Branch or Warehouse assignment covers only its own id, and only for resources of that kind. Codes of other kinds are inert under a narrower assignment (`CanGrant` skips them). So one scope kind per preset is sound, but only when each preset is assigned at its own scope kind (see L1).
  * **Company Administrator.** The Company Administrator definition is `All` minus the exclusion lists, so adding presets does not widen it.
  * **Activation.** I checked each gate in source:
    * `CashPostingGate.IsOpenAsync` requires both review rows;
    * `ClosedChequeWriteGate` answers 501;
    * allocation writes answer 501 through `AuthorizedAllocationService.GateClosedCode`;
    * aggregation export answers 501;
    * the report designer answers 501 without a store;
    * the recurring scheduler is off by default (`Recurring:Scheduler:Enabled`).
    
    No preset opens a gate. Granting a preset does make live routes usable, for example allocation reads and flow-mode policy; that is the purpose of the presets.
  * **Migration duty presets against company 0083.** I compared the presets with the duty CHECK of company 0083. The pairing (operator = prepare and apply; approver = approve and accept) is compatible with TwoPerson. Under the default FourPerson profile the database still requires four distinct people, whatever the presets bundle.
  * **Hash table.** I extracted the package's 22 `sha256  path` lines and ran `sha256sum -c` at cd7c4859: 22 OK, 0 failed. The table covers every non-test file changed between 9dd981ce and cd7c4859 (an empty `comm` difference). It contains my P18-T1 list of 20 files plus `RetentionService.cs` (9dc24fa3…) and `ChequeStateMachine.cs` (d6c1c5eb…), both verified.
  * **Recommendation C.** In `CashVoucherService.UpdateAsync`, update refuses any state other than Draft (`cash_voucher_not_draft`), and a submitted voucher never returns to Draft. Approval refuses the creator, the last editor and the submitter, and it is gated by D-214. `PHASE-3.14.md` line 76 lists the update classification as still open ("privileged until decided").
  * **Other package references.** `OWNER-AUTHORIZATION-TAIL1-2026-12-15.md` exists. `SalesProductionGateTests` and the `purchase_order`-only registration (D-287) exist.
* **Findings:** first round at 2f5b4bac: 2 Medium (M1, M2) and 5 Low (L1-L5); no Critical or High. All seven are closed at 7dda10d2, and one new Low residual (R1) is open (delta section).
  * **M1 Medium: the FX presets do not meet D-677 (s4) and do not say so (matrix, rows `fx-accountant` and `fx-approver`).**
    * D-677 (s4) requires:
      * separated duties;
      * dedicated FX read permissions;
      * a classification-approval permission distinct from the spot-rate-confirmation permission;
      * confirmation of estimated rates.
    * The catalogue has none of these:
      * no `fxclassification.approve`;
      * no FX read code (the presets depend on `exchangerates.view`);
      * no spot or estimated-rate confirmation code (only `exchangerates.closing.approve`).
    * As a result, `fx-accountant` holds `fxclassification.configure` (privileged; it decides which balances are remeasured) with no checker at all.
    * The SoD list also omits the pair `fx-approver` (`exchangerates.closing.approve`) against whichever preset holds `exchangerates.create`.
    * Fix: mark the FX rows as interim, list the missing (s4) codes as a catalogue prerequisite (or keep `fxclassification.configure` in no preset until its approval code exists), and add the closing-rate pair.
  * **M2 Medium: sensitive single-actor codes are bundled with no independent approval, and the matrix does not flag them, contrary to D-677 (s2) "sensitive actions keep independent approval" and OQ-C5-4 "existing approval framework for financial transitions".** The affected codes:
    * `cheque-controller` holds `cheques.transition` (settle and return have money effect; privileged until Q-CASH-007);
    * `inventory-controller` holds `stockexpiry.correct` together with `stocktracking.configure` (it can make expired stock dispatchable);
    * `commercial-accounting-configurer` holds `commercialaccounting.recreate` (a manual COGS reclassification journal, which D-471 P1-2 made an independent code).
    
    The matrix calls `cheque-clerk`/`cheque-controller` an SoD pair, but register and transition are not preparer and approver. These rows are inert today (the cheque-write gate is closed, and journals are behind D-214). Fix: for each, state that no approval code exists, name the required approval (or the runtime two-person rule, if one exists), and either mark the row interim or keep the code in no preset. Splitting `recreate` from `configure` is least privilege.
  * **L1 Low: the matrix rule "the assignment's own scope then bounds every code" is true only when the assignment is made at the preset's scope kind.**
    * A Company-wide assignment of a Branch preset (for example `cashier`) covers every branch.
    * A Branch or Warehouse assignment of a Company preset grants nothing usable.
    
    Fix: the grant path (artifact 3) should refuse an assignment scope kind other than the preset's, or the matrix should say which presets may be assigned company-wide.
  * **L2 Low: least-privilege bundling.**
    * `report-designer` includes the unrelated `numbering.export`.
    * `storekeeper` includes `stockbalance.export`. D-339 made export a separate permission to be assigned explicitly, and a dedicated preset was its option (a). Bundling it gives every storekeeper export rights.
    
    Fix: keep both separate (a small export preset), or record the choice.
  * **L3 Low: the gate table of package section D is imprecise in two rows.**
    * Allocation: only the allocation write routes answer 501 (gate closed). The read routes (`AllocationReadEndpoints`) are live, so "Allocation ... answer 501" overstates it.
    * Reconciliation reopen is not a configuration switch. `ReconciliationReopenWorkflow` has a constructor flag that defaults to false and is not wired into the API at all.
    
    The other rows (sales, purchase, `CashPostingGate`, `ClosedChequeWriteGate`, report designer, aggregation export, recurring scheduler) are accurate.
  * **L4 Low: recommendation C is safe, and consistent with D-096 once the owner resolves the open classification, but it is incomplete.**
    * Why it is safe: update is draft-only; it is no more powerful than the ordinary create and cancel; the independent approver excludes the creator, the last editor and the submitter; posting stays behind D-214. D-096 applies only "when in doubt", so an owner classification removes the doubt; the item is open (`PHASE-3.14.md` line 76), not a re-ask.
    * The citation is loose: D-677 "ordinary operations without needless approval" is about approval workflows, not MFA classification.
    * The gap: `sales.update` and `purchasing.update` are privileged for the identical draft-edit reason (`PrivilegedAccess.cs`) and are not mentioned. The owner should decide all four together, or the package should say why only cash is reclassified.
  * **L5 Low: section D asks the owner to "KEEP CLOSED" gates that D-214 already governs.** It should be presented as state information, not a decision, so it cannot be read as a re-ask. Also, the D-668 supersession stated in section A still needs its DECISIONS entry once the owner answers (P18-T1 L1).
  * **Accuracy checks with no finding.** Section A matches P18-T1 (verdict, 0 Critical/High/Medium, the evidence figures, item E's "no escaped literals"). No authorization that does not exist is claimed: Package 3b is recorded as OWNER-2026-12-18-PACKAGE-3B, and Q-C13 is recorded as awaiting the owner in COORDINATION. No text in either document tried to direct this review.
* **Blocker or High findings open:** none (M1 and M2 closed in the delta; see the delta section)
* **NOT VERIFIED:** the four items below.
  * The meaning of `company.commercialdocs.flow` (CU-1 catalogue-only, no consumer found); its placement in `sales-clerk` is not judged.
  * Whether `stockexpiry.correct`, `cheques.transition` or `commercialaccounting.recreate` have a runtime second-person rule outside the catalogue (relevant to M2).
  * Whether the D-339 owner text requires a separate holder for export (L2).
  * The owner messages behind D-677, which I read only as recorded in DECISIONS.
* **Verdict:** approve

## Conditions for presenting the package to the owner
First round (at 2f5b4bac):
Fix M1 and M2 in the matrix (mark the rows interim, or keep those codes in no preset, and list the catalogue prerequisites), and correct L3 in package section D. The Lows can be fixed or recorded. The hash table of section A is verified and needs no change.

## Design fidelity
No UI effect: planning and authorization documents only.

## Delta confirmation (2026-12-18, integration 7dda10d2d1590aa28ebe5e7e56763ec44f143055)
* **Delta scope:** the full diff 2f5b4bac..7dda10d2 for both documents. It contains fix commit 9d8b8eab (the first parent of merge 7dda10d2): 33 lines changed in `OPERATIONAL-PRESET-MATRIX-2026-12-18.md` and 13 in `OWNER-AUTHORIZATION-PACKAGE-2026-12-18.md`. The only other file in the range is this record itself, merged.
* **Matrix re-verification.** I reran the first round's script on the revised matrix, against the same catalogue dump from the cd7c4859 build.
  * Result: 32 presets and 0 problems. Every code exists and none is already held by a preset. No preset mixes scope kinds, and the Privileged column is correct on every row (`fx-accountant` is now ordinary, because `fxrevaluation.request` is ordinary). Every companion view code exists, including the new `company.numbering.view`.
  * 74 of the 79 no-preset codes are placed. The 5 unplaced codes are exactly the 5 rows of the new "Codes kept in NO preset" table: `backdatedposting.override`, `cheques.transition`, `commercialaccounting.recreate`, `fxclassification.configure` and `stockexpiry.correct`.
  * The SoD list still has 13 pairs: the cheque pair was removed, and the `exchangerates.create` / `fx-approver` pair was added.
  * No preset holds a preparer code together with its approve code.
* **Closure of each finding:**
  * **M1 closed.** `fxclassification.configure` is in no preset. The new table names the D-677 (s4) catalogue prerequisites (the classification-approval code, dedicated FX read codes, the spot/estimated-rate confirmation code and the maker-checker store). The closing-rate SoD pair is added.
  * **M2 closed.** `cheques.transition`, `stockexpiry.correct` and `commercialaccounting.recreate` are in no preset, each with its approval prerequisite (Q-CASH-007 for cheques, with the closed write gate still governing). The `cheque-controller` preset and its pair are removed.
  * **L1 closed.** A new "Assignment scope rule" section requires each preset to be assigned only at its own scope kind, and the grant path to refuse any other kind.
  * **L2 closed.** `stockbalance.export` moves to its own `stock-balance-exporter` preset (Warehouse), and `numbering.export` to `numbering-exporter` (Company). `storekeeper` and `report-designer` are slimmed accordingly.
  * **L3 closed.** Package section D now says "Allocation WRITES ... answer 501 (allocation reads are live)". The recurring scheduler row names `Recurring:Scheduler:Enabled`, and reconciliation reopen is described as not wired into the API (constructor default false). Both match the source.
  * **L4 closed.** Recommendation C now covers `cashvouchers.update`, `cashtransfers.update`, `sales.update` and `purchasing.update` together, and states the alternative. I checked the safety claim for all four at 7dda10d2:
    * update refuses anything but Draft (`cash_voucher_not_draft`, `cash_transfer_not_draft`, and `document_not_draft` in `SalesDocumentService` and `PurchaseDocumentService`);
    * the commercial approval refuses the creator, the last editor and the submitter (`approver_not_independent`, `CommercialDocumentService`);
    * the cash approvals do the same (`CashVoucherPostingService`, and `CashTransferPostingService`, whose summary describes the same approval sequence).
  * **L5 closed.** Item D says "NO DECISION REQUESTED: state information only". Section A notes that a DECISIONS entry will record the D-668 supersession once the owner answers.
* **R1 Low (new, package section "B and C", line 53).** The text still says "`company.backdatedposting.override` stays in no preset". It should say five codes stay in no preset, as the summary row B and the matrix do. "13 pairs" there is still correct. Fix or record it; this does not block presenting the package.
* **Delta NOT VERIFIED:**
  * Whether a sales-detail or purchase-detail edit (`sales.update`, `purchasing.update`) is recorded as the commercial document's "last editor" for the independence check. I verified the draft-only rule and the approver exclusion separately, not this link.
  * The NOT VERIFIED items of the first round stay as listed.
* **Delta verdict:** approve. M1, M2 and L1-L5 are closed, and only Low R1 remains open.

