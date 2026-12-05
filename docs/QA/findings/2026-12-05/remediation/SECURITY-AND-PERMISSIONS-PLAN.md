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

---

## PKG-SEC-03: Stock document and stocktake approval independence (F-390) - Medium, OWNER DECISION REQUIRED

**Re-verification: CONFIRMED** (code as quoted).
- `StockDocumentService.cs:382` and `:410` refuse only `cur.SubmittedBy == actor`; `StocktakeService.cs:485` and `:510` do the same.
- Neither table has a last-editor column. The event logs do record `Updated` events with the actor (`StockEventKind.Updated = 2`, `StocktakeEventKind.Updated = 2`).
- The database refuses only submitter decisions (comments in 0013 and 0018 at line 14).
- Preset facts: see OD-SoD-2. Additional context the finding did not cite: owner decision D-191 X3 already requires independence from "the creator, last editor or submitter of the plan **or of the related stock document**" for cost-replay plans. This supports treating the full rule as the intended policy for stock, but it does not decide the general case.

**Impact.** One person can control the content, the approval and the posting of a document that moves stock, provided a second person (who may be another administrator) clicks Submit. The GL effect still needs an independent journal approval; the physical stock effect does not.

**OWNER DECISION REQUIRED (OD-SoD-4).** Should stock documents and stocktakes follow the creator/last editor/submitter rule of D-066/D-158?
- Options:
  - A. Yes, full rule.
  - B. Keep "submitter only" and record it as intended.
  - C. Full rule for stock documents only. For stocktakes, the "editors" include the counters, and a small warehouse may have one counter, who is also the only approver candidate.
- **Recommendation: A.** For stocktakes, the "editor" is the last person who edited the header or entered or changed a count line (`StocktakeEventKind.Updated`). Sheet generation (`SheetGenerated`) is not an edit.
- Until the owner answers, nothing changes (current behaviour stays) and the decision is recorded in the `docs/INTEGRATION-STATUS.md` owner register. This is not fail-closed, because tightening it would block existing two-person workflows without a decision.

**Approach (after A or C).**
1. Service: at the four call sites, use `ApproverIndependence.IsIndependent(actor, cur.CreatedBy, lastEditor, cur.SubmittedBy)`. The last editor is derived from the event log as in PKG-SEC-01 phase 1. Keep the existing error code `self_approval_not_allowed`; the frontend already translates it.
2. Database: add a company migration that adds `last_edited_by` to both tables. Backfill it from the event log, maintain it in create/update/count-entry, and extend the 0013/0018 decision triggers.
3. Preset (if OD-SoD-2 B): a system migration with the D-254 paired trigger, plus a `Hasm.Admin grant-/revoke-stock-approver` command that reuses `GrantPresetApproverOfflineAsync`.

**In-flight data.** Submitted documents and stocktakes are checked at decision time, so no repair is needed. Approved or posted documents are unchanged.

**Components.**
- `Inventory/StockDocumentService.cs`
- `Inventory/StocktakeService.cs`
- the two new migrations
- `Access/PermissionCatalog.cs:449`
- `Hasm.Admin/Program.cs`

**Tests.**
- Integration:
  - `StockDoc_creator_cannot_approve_when_other_user_submitted`
  - `StockDoc_last_editor_cannot_approve`
  - `StockDoc_creator_cannot_reject`
  - `Stocktake_counter_who_last_entered_counts_cannot_approve`
  - `Stocktake_creator_cannot_approve`
  - `Stock_third_user_approves` (regression)
  - `Db_refuses_direct_decision_by_creator_or_last_editor`
- Preset: `CompanyAdministrator_preset_lacks_stock_approve_codes`. This is a deliberate assertion change (with OD-SoD-2 B only) and is never a weakening.

**Dependencies, effort, class.** Blocked on OD-SoD-4 (and OD-SoD-2 for the preset). Implement after PKG-SEC-01 (the helper). **M**, plus **S** for the preset. Class: needs an owner decision.

---

## PKG-SEC-04: Hasm.Admin privileged-command hardening (F-391, F-392, F-393) - Low

**Re-verification: CONFIRMED for all three.**
- `AccessService.cs:904`, `:906`, `:907` and `:917` define `Grant/RevokeCommercialApproverOfflineAsync` and `Grant/RevokeRetentionApproverOfflineAsync`. The Admin argument table (`Program.cs:108-110`) and the switch (`:437`ff) have no command for them.
- The offline grant and revoke audits pass a `null` actor and no operator (`AccessService.cs:838`, `:867`, `:891`). `BackupAudit.Operator()` exists (`Backup/BackupAudit.cs:18`).
- `identity-audit-report --out` writes the report with `File.WriteAllTextAsync` (`Program.cs:515`). Other outputs use `AuditFilePermissions.CreateOwnerOnlyFile` (`:1105`, `:1194`).

**Approach.**
- F-391a (no owner decision): add `grant-commercial-approver` and `revoke-commercial-approver <login> <company-id>`. These go into the argument table, the switch, the usage text and the header comments, mirroring `grant-journal-approver`. Also record the gap in the `docs/INTEGRATION-STATUS.md` register.
- F-391b (**OWNER DECISION REQUIRED, OD-ADM-1**): Retention Approver commands.
  - D-080 item 6, D-096 and `PHASE-R-attachment-retention.md:172` say this role must go through the sensitive-grant path (MFA mandatory).
  - Options:
    - A. Add the offline command now, with a precondition that the target user has MFA enrolled. Refuse otherwise with `mfa_enrolment_required`, as the cash sensitive-viewer pattern does if it has that check; verify this when implementing.
    - B. Wait for the Phase 4.1 S4 privileged-grant approval framework (PHASE-4.1.md:85).
  - **Recommendation: A with the MFA precondition.** Without it, retention policies and legal-hold releases can never be approved (fail-closed today, so no data is lost).
- F-392:
  - Change the offline grant and revoke methods to take a `string operatorTag` parameter.
  - `Program.cs` passes `BackupAudit.Operator()`.
  - The detail becomes `"...; offline {label} delegation; operator=os:<acct>"`.
  - Passing the tag as a parameter keeps the Infrastructure service from reading the process identity, which keeps it testable. The detail is length-bounded, so no schema change is needed.
- F-393:
  - Replace the write with `AuditFilePermissions.CreateOwnerOnlyFile(args[2], Encoding.UTF8.GetBytes(text))`. This also refuses to overwrite: catch the `IOException` and exit non-zero with "file exists".
  - Require `Path.IsPathFullyQualified(args[2])` in the argument check (`Program.cs:102`).

**Components.**
- `src/backend/Hasm.Admin/Program.cs`
- `src/backend/Hasm.Infrastructure/Access/AccessService.cs`
- `docs/DEVELOPMENT.md` (command list and audit wording)

**Tests.**
- `Admin_grant_commercial_approver_then_revoke_is_audited_and_idempotent`
- `Admin_parser_accepts_new_commands_and_rejects_bad_args`
- `Admin_every_public_OfflineAsync_method_has_a_command_or_documented_exemption` (reflection registry guard)
- `Offline_grant_audit_detail_names_os_operator_and_chain_verifies`
- `Operator_tag_contains_only_safe_characters`
- `Identity_audit_report_out_refuses_existing_file_and_relative_path`
- `Identity_audit_report_out_file_is_owner_only` (POSIX mode 0600; Windows ACL on the Windows job if one runs Admin tests)

**Effort, class, parallelism.** **S.** Immediate correction (F-391a, F-392, F-393). The retention part needs an owner decision. Runs in parallel with every other package.

---

## PKG-SEC-05: Existence oracle on stock documents and stocktakes by id (F-100) - Low

**Re-verification: CONFIRMED, and wider than reported.**
- `StockDocumentManagementService.cs:73-75` and `:92-95` answer 404 for an unknown id but 403 for a document the caller cannot see (the caller has view elsewhere).
- **The same pattern exists in `StocktakeService.cs:597-598` (`GetAsync`) and `:613-615` (`OnAsync`).** The finding did not cover it.
- The cash and attachment services answer uniformly.
- `NegativeStock.cs` reads under the stock-document management gate; check it during implementation.

**Approach.**
- In all four methods: if the caller can view the record, continue. Otherwise return the same result the caller gets for a missing id: 404 `document_not_found` or `stocktake_not_found` when the caller has view on any warehouse, 403 when the caller has view on none.
- For an action whose specific permission is missing but view is present, keep 403. The record is visible, so a 403 leaks nothing.
- Fix the comment at `:94`, which currently claims more than the code does.

**Tests.**
- `StockDoc_invisible_and_unknown_ids_answer_identically_for_get_update_submit_approve_reject_cancel`
- `Stocktake_invisible_and_unknown_ids_answer_identically`
- `Caller_without_any_view_gets_403_for_both`
- Regression: `Visible_document_without_action_permission_still_403`

**Effort, class.** **XS.** Immediate correction, no owner decision, no migration. Parallel with all.

---

## PKG-SEC-06: Company MFA policy not applied to a named company on personal notes and preferences (F-240) - Low

**Re-verification: CONFIRMED.**
- `MfaCompanyPolicyHandler` (`MfaPolicies.cs:30-37`) evaluates only `s.SelectedCompanyId`, and its comment says endpoints must not serve another company.
- `ResolveActor` enforces that for `/access`. The notes and preferences routes take `companyId` from the request and check only membership.

**Approach.**
1. Add a small helper `MfaEnforcement.EnsureForCompanyAsync(http, session, companyId, ICompanyMfaPolicyEvaluator, ct)`. It returns `null` (allowed) when the session carries a verified second factor, or when `RequiresMfaAsync(user, companyId)` is false. Otherwise it returns the same 403 body the default policy produces (`mfa_enrolment_required` when `MfaState == None`, `mfa_step_up_required` otherwise).
2. Call it in `PersonalNoteEndpoints` for:
   - the list with `companyId`
   - create with `body.CompanyId`
   - get/update/delete by id, when the stored row's `company_id` is not null (load the row first, then check)
3. Call it in `PreferenceEndpoints` for every route with `companyId`.
4. For the unfiltered note list, filter out rows of companies whose policy the session does not satisfy. Do this in the service, with a set of "MFA-blocked companies" computed once per request.
5. Update the doc comment at `PreferenceEndpoints.cs:32`.

**Tests.** API integration tests:
- `Notes_named_company_requiring_mfa_refused_for_password_only_session` (list, create, get by id, update, delete)
- `Preferences_named_company_requiring_mfa_refused`
- `Unfiltered_note_list_hides_rows_of_mfa_required_company`
- `Mfa_verified_session_reads_named_company_notes` (regression)
- `No_company_selected_same_refusals`

**Owner, effort, class.** No owner decision. It tightens D-167 on routes added by D-297/D-306; record it under D-048. The alternative, an explicit exemption, would need an owner decision and is not recommended. **S.** Immediate correction. Parallel with all.

---

## PKG-SEC-07: Setup `-ServiceAccount` over-grant and unreadable keys (F-200) - Medium

**Re-verification: CONFIRMED by static reading** (not executed on Windows).
- `Protect-Directory` adds `${ServiceAccount}:(OI)(CI)M` (`setup-test-environment.ps1:109`) to every directory (`:187-188`). The help text at `:59` promises a narrower grant.
- The key and credential files are written by `AuditKeys.CreateOwnerOnlyFile` with a protected, creator-only DACL (`AuditKeys.cs:212-215`), so a separate service account could not read them.

**Approach.**
1. Split the helper:
   - `Protect-Directory -ServiceRights None|Read|Modify`
   - `tls`, `secrets`, `credentials`, `audit-keys` and `enc-keys`: `(OI)(CI)RX`
   - `audit-checkpoints`, `attachments` and `imports`: `M`
   - `$WorkDir`: none or traverse only
2. Give `Hasm.Admin` an optional `HASM_SERVICE_ACCOUNT` / `--service-account <name>`, used by `CreateOwnerOnlyFile` (and `RestrictToCurrentUserWindows`), to add one explicit read ACE for that SID on created key and credential files.
3. Alternative: a post-keygen `icacls /grant <acct>:R` step in the script on the named files. This is simpler but is lost when keys rotate. **The recommendation is the Admin option** (routine; record under D-048).
4. Correct the help text and `docs/WINDOWS-UPGRADE-PREVIEW.md:127`.

**Tests.**
- Extend `scripts/windows-preview/test-setup-helpers.ps1`: `Protect-Directory` grants per directory role. The test asserts `icacls` output: RX on key dirs, M on data dirs.
- Unit: `CreateOwnerOnlyFile_with_service_account_adds_single_read_ace` (Windows-only, skipped elsewhere; a platform skip, not a weakening).
- Windows job step: setup with `-ServiceAccount <local test user>`, start the API as that user, check health and `audit-readiness`, and check that the account cannot write in `tls\`, `enc-keys\` or `audit-keys\`. This touches `windows-test-smoke.yml`, which is not on the protected list, but it is still a workflow change, so it needs its own clearly described step and review. `verification.yml` is NOT touched.

**Effort, class.** **S-M.** Immediate correction, but because it is unexecuted it **needs independent verification on Windows first** (the Windows job run is the verification). Parallel with all.

---

## PKG-SEC-08: Read-route permission matrix and stale stock exclusions (F-142) - Low

**Re-verification: CONFIRMED.**
- `EndpointPermissionMatrixTests.cs:167-172` still excludes stock posting and reversal with the reason "PR #107 in flight". Both routes exist on `main` and have their own tests.
- No GET discovery test exists. Read authorization is tested per feature.

**Approach (tests only).**
1. Remove the two `Excluded` rows and add both routes to the matrix: warehouse scope, permission `company.stockdocs.post` / `company.stockdocs.reverse`. Removing an exclusion widens coverage and is not a weakening.
2. Add `ReadEndpointPermissionMatrixTests`, which reuses the route-table discovery for `GET /api/v1/company/**`:
   - `Every_GET_company_endpoint_is_in_the_read_matrix` (fails on an unlisted route)
   - `Member_without_view_permission_gets_403_on_every_GET_and_nothing_is_written` (audit counters unchanged)
   - `Member_with_unrelated_view_permission_gets_403`
   - `Holder_of_matching_view_gets_non_403`
   Scoped reads (branch/warehouse/cost center) get one row each with an out-of-scope member.
3. About 144 GET routes need a table. This is the bulk of the effort. Start with an `Excluded` list that carries per-route reasons and a pointer to the feature test, then shrink it in follow-ups. Never present the list as coverage.
4. If the test-count pins in `backend.yml` or the PostgreSQL registry need raising, that is a normal change. Lowering them is forbidden. `tools/verify/**` and `verification.yml` are not touched.

**Effort, class.** **M.** Nonessential improvement (coverage); it also catches future read leaks. Parallel with all. Do it after PKG-SEC-05 so the matrix asserts the uniform 404/403.

---

## PKG-DOC-01 and PKG-UI-ACCESS: Access administration has no UI (F-221, V-F-221)

**Validation status.** V-F-221 confirms the facts (no UI; one client function, `listAccessRoles`). It reclassifies the finding as **Medium now** (a known, deferred gap with no owning roadmap phase: `WINDOWS-PREVIEW-2026-12-05.md` section 8.2, Revision 4 tracker R4-F14), **High at Phase 5.3** if still absent. It also finds that "SRS requires a screen" is not established (SRS section 4 names no screen). I re-checked ROADMAP: Phase 4.1 (line 418) covers MFA, AD/Kerberos, the emergency account and second approval only, and Phase 4.8 (line 491) is generic. **No roadmap phase owns the screens.** No roadmap approval is claimed here.

### PKG-DOC-01: interim documentation (XS, no owner decision, docs only)
- Add a section "Creating a second user (technical operator only, until an administration screen exists)" to `docs/WINDOWS-TEST-GUIDE.md`, and link it from `docs/WINDOWS-PREVIEW-2026-12-05.md:126`.
- Content: the V-F-221 sequence as a PowerShell snippet. The snippet sends the `X-Hasm-Request` header on every call (and the CSRF header, if the API requires one; verify against `AuthEndpoints` when writing). It contains no password literal: it uses a `Read-Host -AsSecureString` prompt.
  ```powershell
  # 1 sign in (cookie session; complete MFA verify if enrolled)
  Invoke-RestMethod -Method Post -Uri https://localhost:7241/api/v1/auth/login -SessionVariable s -Headers @{ 'X-Hasm-Request' = '1' } -ContentType application/json -Body (@{ login = '<admin>'; password = '<prompted>' } | ConvertTo-Json)
  # 2 create the user (identity administrator only)
  Invoke-RestMethod -Method Post -Uri https://localhost:7241/api/v1/admin/users -WebSession $s -Headers @{ 'X-Hasm-Request' = '1' } -ContentType application/json -Body (@{ login = 'clerk1'; displayName = 'Clerk One'; password = '<prompted, 14+ chars>'; isIdentityAdministrator = $false } | ConvertTo-Json)
  # 3 select the company, add membership, list roles, assign a role (MFA-fresh step-up may be required)
  #   POST /api/v1/session/company {companyId}; POST /api/v1/access/members {login}; GET /api/v1/access/roles; POST /api/v1/access/assignments {userId, roleId, scope, scopeId}
  ```
- Then the offline alternative for privileged presets (`Hasm.Admin grant-import-approver <login> <company-id>`, and so on), and a note that the Trial two-user limit is not enforced on this path (`DEVELOPMENT.md:582`).
- Verify each body field against `AccessEndpoints.cs:284-291` and `AuthEndpoints.cs:35-37` while writing. The snippet must not invent fields.
- Tests: none (docs). `tools/verify/check-qa.js` must pass if the guide falls under its language rules.

### PKG-UI-ACCESS: access-administration slice (L-XL, **OWNER DECISION REQUIRED, OD-UI-1**)
- **Decision needed:** add a roadmap slice (and choose its sequencing) for access-administration screens. ROADMAP phases are owner-reserved.
- Options:
  - A. A new Phase 4.1 follow-up slice before Phase 5.3 acceptance.
  - B. Fold it into Phase 4.8 "menu completeness".
  - C. Release 1 stays CLI/API-only for onboarding, recorded as an accepted limitation.
- **Recommendation: A.** Per-scope RBAC (SRS 4) is otherwise unusable by an owner, and C conflicts with the CLAUDE.md "every business function in the shared frontend" rule.
- Scope if approved (existing endpoints only, no new business rule):
  - api-client functions for `/access/permissions|roles|members|assignments|audit` and `/admin/users` (create, state), with If-Match/412/428 and 401 `mfa_step_up_required` retry
  - one shared screen with `Tabs`: Users and memberships | Roles and permissions | Assignments (scope picker: company/branch/warehouse/cost center) | Access audit
  - MfaFresh step-up handling as in the MFA policy screen
  - refusal codes `cannot_grant_permission`, `cannot_modify_self`, `preset_role_immutable`, `login_taken`, `weak_password`
  - AR RTL / EN LTR
  - Web and Tauri parity
  - screenshots at the three sizes (UI/UX spec v1.0)
- Tests:
  - api-client unit tests per endpoint
  - component tests for each refusal code in both locales
  - Playwright full stack `Admin_creates_user_grants_membership_and_branch_role_user_sees_only_permitted_menu_and_403_on_other_branch`
  - the whole smoke suite
  - Tauri build check
- It also unblocks the cost-center assignment screen (ROADMAP:595) and the preset-family question (OWNER-DECISION-PACKAGE section 1).
- Dependencies: none technically. Recommended after PKG-SEC-04, so that the preset grants and the screen agree on which roles are offline-only.

---

## Owner decisions raised (consolidated)

| ID | Question | Recommendation |
|---|---|---|
| OD-SoD-1 | Exclude only the "last editor", or any editor since creation (journals, purchase prices) | Any editor for journals and purchase prices; last editor elsewhere; implement last editor meanwhile |
| OD-SoD-2 | Company Administrator preset keeps `stockdocs.approve`/`stocktake.approve` (plus post/reverse) | Remove approve; add a Stock Approver preset and grant command; keep post/reverse |
| OD-SoD-3 | Approve the journal `last_edited_by` company migration, backfill and trigger extension (PKG-SEC-01 phase 2) | Approve |
| OD-SoD-4 | Full independence rule for stock documents and stocktakes | Yes (A); counters count as editors |
| OD-ADM-1 | Offline Retention Approver grant command now (with MFA precondition) or wait for Phase 4.1 S4 | Now, with MFA precondition |
| OD-UI-1 | Roadmap slice for access-administration screens | A Phase 4.1 follow-up before 5.3 |

## Re-verification notes for the lead
- F-100 is **wider than reported**: the same 403/404 oracle exists in `StocktakeService.cs:597-598` and `:613-615`. It is covered by PKG-SEC-05.
- F-390: owner decision D-191 X3 already states the full independence rule "of the related stock document" for cost-replay plans. The finding did not cite it. It is relevant context for OD-SoD-4.
- F-370: the DB trigger (`0009:292`) applies SoD to **year-end entries only**, so for ordinary journals the service is the sole guard. The `:371` role-stage exemption has the same blind spot.
- F-371: needs **no migration**. Setting `CDA.LastEditedBy` lets the existing 0029 trigger enforce the rule.
- No finding in scope was found to be wrong or a duplicate. F-221's severity is per V-F-221 (Medium now, High at 5.3).
