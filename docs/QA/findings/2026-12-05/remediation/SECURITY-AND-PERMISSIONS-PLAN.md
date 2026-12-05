# Remediation plan: security, permissions and segregation of duties (audit 2026-12-05)

- **Scope:** F-370, F-371, F-390, F-391, F-392, F-393, F-100, F-240, F-221 (+ V-F-221), F-200, F-142.
- **Status:** DOCUMENTATION-ONLY plan. The findings were written by an auditor who read the code. Except F-221 (validated by `V-F-221-validation.md`), they are NOT independently validated, and no tests were run. For this plan I re-read the cited code on the audit branch (code base `3dfb0f1`). Each section says what that re-check found.
- **Nothing here approves an owner decision.** Items marked **OWNER DECISION REQUIRED** stay open until the owner answers them. Routine technical choices fall under the standing authorization (CLAUDE.md, D-048) and must be recorded in `docs/DECISIONS.md` by the implementing PR.
- **Migration numbers:** `main` holds company migrations up to 0053 and system migrations up to 0044. WIP branch `feature/phase-3-8c-s1b` (`fc564f3`) claims company 0054. No number is reserved here. Any migration below takes the next free number at its merge (merge order, per `docs/INTEGRATION-STATUS.md`). Only one migration-carrying PR may be in flight at a time.
- **Every PR:** independent full-diff review, exact-head CI, and no test weakened.

## Package overview

| Package | Findings | Size | Migration | Owner decision | Parallel with |
|---|---|---|---|---|---|
| PKG-SEC-01 Journal last-editor independence and shared guard | F-370 (+ guard used by 02/03) | M | Phase 1 none; phase 2 company (DB guard) | Confirm phase-2 migration (schema + backfill) | 02 after the guard lands; 04-09 |
| PKG-SEC-02 Purchase price/header edits count as edits | F-371 | S | None (existing 0029 trigger already enforces) | None | 01 (rebase onto guard), 04-09 |
| PKG-SEC-03 Stock document and stocktake independence, preset | F-390 | M (+S preset) | Company (DB guard), system (preset, D-254) | **YES** (policy and preset) | blocked until decision; then after 01 |
| PKG-SEC-04 Hasm.Admin privileged-command hardening | F-391 (Commercial Approver part), F-392, F-393 | S | None | Retention Approver part only | all |
| PKG-SEC-05 Uniform 404 for invisible stock records | F-100 (+ stocktake, found here) | XS | None | None | all |
| PKG-SEC-06 Company MFA policy on named-company personal routes | F-240 | S | None | None (exemption would need one) | all |
| PKG-SEC-07 Setup `-ServiceAccount` least privilege | F-200 | S-M | None | None | all |
| PKG-SEC-08 Read-route permission matrix | F-142 | M | None | None | all (test-only) |
| PKG-DOC-01 Interim second-user procedure | V-F-221 doc gap | XS | None | None | all |
| PKG-UI-ACCESS Access administration screens | F-221 | L-XL | None | **YES** (roadmap slice) | after decision |

Recommended order: 01 (guard) -> 02. In parallel: 04, 05, 06, 08, DOC-01 (independent files). Then 07. 03 and UI-ACCESS wait for owner answers.

---

## Unified segregation-of-duties rule (cross-cutting; underpins PKG-SEC-01/02/03)

**What the code does today (re-verified).** The independence checks differ by module:

| Record | Service check | Database check |
|---|---|---|
| Journal entry | creator, submitter (`ApprovalPolicyService.cs:359` via `DocumentApprovals.RecordAsync`, called at `JournalService.cs:372`) | year-end entries only, creator and submitter (`0009_company_gl_completion.sql:292-295`, function `f_7cb412a3`; no later migration redefines it) |
| Import batch | creator, submitter (`ImportService.Approval.cs:111`, same `RecordAsync`) | 0010 (not re-read here) |
| Commercial document (incl. purchase order) | creator, last editor, submitter (`CommercialDocumentService.cs:567`, `:642`) | creator, last editor, submitter (`0029_company_commercial_approval.sql:99-102`) |
| Stock document | submitter only (`StockDocumentService.cs:382`, `:410`) | submitter only (0013 header comment line 14) |
| Stocktake | submitter only (`StocktakeService.cs:485`, `:510`) | submitter only (0018 line 14) |
| Flow mode, commercial accounting, compensation plan | creator, last editor, submitter (per D-191 X3, D-317, D-325, 0048/0049) | yes |
| Cash vouchers, transfers | submitter recorded; the approver rule belongs to "the later slice" (`CashVoucherService.cs:404`, `CashTransferService.cs:321`) | not yet |

**Recorded rule.** D-066 (commercial documents) and D-158 (Phase 3.14 cash documents, PLANNED) say "never the creator, the last editor or the submitter". D-191 X3 is an owner decision that says the same for a cost-replay plan "or of the related stock document". No decision covers ordinary stock documents, stocktakes or journals with the last-editor wording. For journals, the code covers the creator and the submitter, which is the D-066 wording minus the last editor.

**Proposed shared helper (routine technical choice, D-048; record it in DECISIONS.md).**
- New file `src/backend/Hasm.Infrastructure/Approvals/ApproverIndependence.cs`:
  ```csharp
  public static class ApproverIndependence
  {
      // true when the actor is independent of every party that authored or released the content
      public static bool IsIndependent(Guid actor, Guid creator, Guid? lastEditor, Guid? submitter, IEnumerable<Guid>? otherAuthors = null) => ...;
  }
  ```
  It holds no I/O and no error codes. Each call site keeps its existing refusal code, because the frontend translations and API tests already depend on them: `separation_of_duties` (DocumentApprovals), `approver_not_independent` (commercial and others), `self_approval_not_allowed` (stock, until PKG-SEC-03). Unifying the codes is an API contract change and stays out of these packages.
- `ApprovalDecisionRequest` (`Ledger/ApprovalModel.cs:50`) gets an optional `Guid? LastEditorId = null`. It is added as the last parameter, so the import call site compiles unchanged. `RecordAsync` calls the helper.
- A guard test, `Every_approval_entry_point_uses_ApproverIndependence`, uses reflection or a source scan. It lists the approve/decide methods (the files that contain the codes above, about 12 files today) and fails when a new approval path skips the helper. This stops the next module from drifting the way stock and journals did.

**OWNER DECISION REQUIRED (OD-SoD-1): which identities are excluded.**
- A. "Last editor" only, as recorded today (D-066/D-158). Gap: B edits the amounts, A makes a trivial later edit (A becomes the last editor), and B approves.
- B. "Any editor of the content since the document was created", read from the existing event logs (journal `JournalEventKind.Updated`, stock `StockEventKind.Updated`, stocktake `StocktakeEventKind.Updated`; commercial edits and purchase `PL.SealedBy`).
- **Recommendation: B for journals and purchase prices** (it is strictly stricter and closes the gap above), A elsewhere until revisited. Until the owner answers, implement A everywhere. A restores the rule that is already recorded and needs no new policy. B is a policy tightening, so it goes to the owner.

**OWNER DECISION REQUIRED (OD-SoD-2): Company Administrator preset.**
- Re-verified at `PermissionCatalog.cs:449`: the preset excludes `JournalApprove`, `FiscalReopenApprove`, `ImportsApprove`, `CommercialApprove`, `RetentionApprove` and others. It still holds `company.journal.post`, `company.journal.reverse`, `company.stockdocs.approve`, `company.stockdocs.post`, `company.stockdocs.reverse` and `company.stocktake.approve`. Two company administrators can therefore run a stock document end to end: create and edit, approve (with another administrator as submitter), then post.
- Options:
  - A. Keep the preset and rely on the per-document independence rule (PKG-SEC-03) to stop self-approval.
  - B. Remove `stockdocs.approve` and `stocktake.approve` from the preset and add a dedicated "Stock Approver" preset with an offline `Hasm.Admin grant-stock-approver` command (the 0036/D-254 pattern, like the journal and commercial approvers).
  - C. Also remove post and reverse.
- **Recommendation: A now plus B.** This matches the treatment of journal and commercial approval (D-066). C is not recommended: posting after an independent approval is an ordinary operator duty, and removing it would strand single-administrator installations.
- B needs a reviewed system migration with the D-254 paired trigger. Installations already using the preset would lose stock approval until the new grant command is run. This must appear in the release notes.

---

## PKG-SEC-01: Journal approval ignores the last editor (F-370) - Medium

**Re-verification: CONFIRMED.**
- `JournalService.UpdateDraftAsync` (`:267-292`) updates date, description, branch, total, revision and `updated_at`, but records no editor in the row. The actor goes only into the journal event log (`RecordAsync` -> `AddEventAsync`, kind `Updated`, `:290`) and the audit stream.
- `DecideAsync` passes only `cur.CreatedBy` and `cur.SubmittedBy` (`:372`).
- The role-stage exemption at `:371` (`actor != cur.CreatedBy && actor != cur.SubmittedBy && ...`) has the same blind spot. An editor without the stage role gets `approver_role_required` instead of the SoD refusal; this is harmless, but it should be aligned.
- The year-end re-check in `JournalManagementService.cs:203` skips decisions by the creator or submitter only.
- The DB trigger `f_7cb412a3` (`0009:292-295`) enforces SoD for year-end entries only, and only for the creator and submitter.
- The worked example in the finding holds.

**Impact.** Maker-checker on manual journals, the highest-risk ledger input, is bypassed by one user who holds `JournalUpdate` and `JournalApprove`. The preset Journal Approver is view plus approve only, so in practice this needs a custom role or two roles held together. It is still reachable, and no audit alert flags it.

**Approach: two phases.**

*Phase 1 (service only, no schema change; immediate defect correction):*
1. Add the helper and `LastEditorId` (see the unified section).
2. In `DecideAsync`, derive the last editor inside the same transaction, after `RequireAsync` has locked the row. The query is `SELECT actor FROM <journal event table> WHERE entry_id = @id AND kind IN (Created, Updated) ORDER BY id DESC LIMIT 1`. Created is included so that an entry nobody edited yields its creator. Under OD-SoD-1 option B, the query becomes `SELECT DISTINCT actor ... kind = Updated`.
3. Pass the result to `RecordAsync` and extend the `:371` exemption to the editor.
4. Apply the same exclusion in `JournalManagementService.cs:203` (the year-end validity re-check) and in `DocumentApprovals.PlanSatisfiedAsync`, if that function counts decisions without re-checking independence.

This works for every existing draft at once, because the event log already holds the editor history of every journal ever edited. It needs no backfill.

*Phase 2 (database defence in depth; needs a company migration, next free number at merge):*
- Option M1 (recommended): add `last_edited_by uuid NULL` to the journal entry table. `CreateAsync`, `CreateAutomaticAsync` and the reversal draft set it to the actor; `UpdateDraftAsync` sets it on every update.
- Backfill: one `UPDATE` from the event log (latest Created/Updated actor per entry). Rows without any event stay NULL, and the trigger treats NULL as "no editor known".
- Extend `f_7cb412a3` to refuse an approving decision whose approver equals `last_edited_by`. For SoD purposes it should also apply to all journal entries, not only year-end; today the service is the only guard for ordinary entries.
- Option M2: the trigger reads the event table directly (no new column). This is rejected: it couples the trigger to the event-log format and is slower.

**Existing in-flight drafts.**
- Phase 1 applies at decision time, so a pending entry with no decision yet is protected at once.
- A decision the editor already recorded on the current revision before the deploy stays in the table. The approval history is append-only and must not be edited. The fix in step 4 stops that decision from counting toward `PlanSatisfied` and the year-end re-check.
- Ship a read-only detection query in the PR description: pending entries, or entries approved but not yet posted, that have an approving decision by their last editor on the current revision. The operator then withdraws and re-approves.
- Posted entries are never touched (backwards compatible). Their approval stays historically valid, and the backfill only fills the new column.

**Components.**
- `Ledger/JournalService.cs`
- `Ledger/ApprovalPolicyService.cs`
- `Ledger/ApprovalModel.cs`
- `Ledger/JournalManagementService.cs`
- new `Approvals/ApproverIndependence.cs`
- phase 2: a new company migration and the PostgreSQL registry/pinned counts

**Tests.**
- Integration (PostgreSQL 5433), all named `Journal_*`:
  - `Journal_last_editor_cannot_approve` (A creates, B updates, A submits, B decides -> `separation_of_duties`, nothing written)
  - `Journal_editor_rejection_also_refused`
  - `Journal_third_user_may_approve_after_edit_by_another` (regression)
  - `Journal_editor_decision_recorded_before_fix_does_not_satisfy_plan`
  - `Journal_year_end_recheck_excludes_last_editor`
  - `Journal_editor_without_stage_role_gets_separation_of_duties`
- Concurrency: `Journal_update_and_decide_race_serialises_on_row_lock` (the edit and the decision are both on revision r, and exactly one wins).
- Phase 2:
  - `Journal_last_edited_by_backfilled_from_event_log`
  - `Db_refuses_direct_decision_insert_by_last_editor_for_ordinary_and_year_end_entries`
  - migration loader/registry count test raised (never lowered)
- E2E (Playwright full stack, optional): the journal approve button shows the refusal message in AR and EN.

**Owner approval.** Phase 1: none. It restores the recorded rule (D-066 wording); record it in DECISIONS.md under D-048. Phase 2 needs a schema change plus a backfill of existing rows. CLAUDE.md requires explicit approval for schema and production-data changes, so **OWNER DECISION REQUIRED (OD-SoD-3): approve the phase-2 migration (M1)**. Recommendation: approve. The backfill is additive and touches only the new column.

**Dependencies, effort, class.** Phase 1 is independent: **S**. Phase 2: **S-M**, waiting for the migration slot after 3.8C S1b (0054). Immediate defect correction (phase 1); owner confirmation (phase 2).

---

## PKG-SEC-02: Purchase price setter can approve (F-371) - Medium

**Re-verification: CONFIRMED.**
- `SaveHeaderAsync` (`PurchaseDocumentService.cs:191`) and `SetPricesAsync` (`:257`, `:267`) update only the purchase header (`PH.UpdatedBy`, `PH.Revision`) and the price rows (`PL.SealedBy`). Neither touches the commercial row's `CDA.LastEditedBy`.
- The commercial service sets `CDA.LastEditedBy` in all three of its own edit paths (`CommercialDocumentService.cs:351`, `:399`, `:419`), and approval compares against it (`:567`, `:642`).
- The 0029 trigger compares against the `last_edited_by` column (`0029:99-102`).

**Approach (no migration).**
1. In both methods, inside the existing transaction and after the gate locks the commercial row `FOR UPDATE` (`GateAsync`, `:118`), execute `UPDATE {CD.Table} SET {CDA.LastEditedBy} = @by, {CD.UpdatedAtUtc} = @now WHERE {CD.Id} = @id`. The row is a draft (the gate enforces it), and the 0029 trigger allows draft updates.
2. Because the column is the one the existing database guard reads, the 0029 trigger then enforces the rule too. No migration is needed.
3. Do not bump `CD.Revision` (routine choice, record it). Purchase editing uses `PH.Revision` as its If-Match. Prices are frozen at submit by the fingerprint (`0029:101-103`), so a stale approval cannot count, and a bump would break concurrent clients that hold the commercial view's ETag.
4. If the owner picks OD-SoD-1 option B, also refuse an approver found in `SELECT DISTINCT sealed_by` of the document's current price rows, or in `PH.UpdatedBy`, using the shared helper's `otherAuthors`.

**In-flight data.**
- Submitted, unapproved purchase orders whose price setter differs from `last_edited_by` keep the old exposure until approval. A read-only detection query, listed in the PR, finds them: `status = submitted AND EXISTS (price row sealed_by <> last_edited_by)`. With option B the service check covers them automatically at approval time.
- Approved purchase orders are unchanged. Today they have no stock or ledger effect.

**Components.**
- `Purchasing/PurchaseDocumentService.cs`
- `Commercial/CommercialDocumentService.cs` (only with option B)

**Tests.** Integration:
- `Purchase_price_setter_cannot_approve` (A creates, B sets prices, A submits, B approves -> `approver_not_independent`)
- `Purchase_header_editor_cannot_approve`
- `Purchase_price_setter_third_user_approves` (regression)
- `Db_refuses_approval_by_price_setter_via_last_edited_by` (direct UPDATE under the runtime role is refused by 0029)
- `Purchase_set_prices_does_not_change_commercial_revision` (contract)

**Owner, dependency, effort, class.** No owner approval. It can start immediately. It uses the PKG-SEC-01 helper if that merges first; otherwise it inlines the existing check. **XS-S**. Immediate defect correction. This should land before Phase 3.15 activates receipts and invoices from purchase orders.
