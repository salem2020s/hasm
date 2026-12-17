# F-370 — Journal approval separation of duties ignores the last editor (an editor can approve their own amounts)

- **Finding ID:** F-370
- **Title:** Journal entry approval checks only creator and submitter; a user who edited the draft can approve it
- **Severity:** Medium
- **Classification:** Confirmed defect (inconsistency with the independence rule applied to every other approvable record)
- **Area:** Financial transaction workflow / approvals / separation of duties
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0

## Affected components
- `src/backend/Hasm.Infrastructure/Ledger/ApprovalPolicyService.cs:359` (`DocumentApprovals.RecordAsync`)
- `src/backend/Hasm.Infrastructure/Ledger/JournalService.cs:267-292` (`UpdateDraftAsync`: no editor recorded), `:371-372` (`DecideAsync`)
- `src/backend/Hasm.Infrastructure/Ledger/JournalManagementService.cs:140-148` (update needs only `JournalUpdate`), `:203` (year-end re-check uses the same two ids)
- `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0009_company_gl_completion.sql:292-295` (database SoD: creator/submitter, year-end only)

## Evidence
`ApprovalPolicyService.cs:359`:
```csharp
if (request.ApproverId == request.CreatorId || (request.SubmitterId is { } s && request.ApproverId == s)) return new(ApprovalRecordStatus.SeparationOfDuties, null);
```
`JournalService.cs:281` (UpdateDraftAsync) writes date, description, branch, total and lines; no `last_edited_by` exists and the actor is recorded only in the audit event:
```csharp
$"UPDATE {JE.Table} SET {JE.Date} = @date, {JE.Desc} = @desc, {JE.Branch} = @branch, {JE.BaseTotal} = @total, {JE.Rev} = @rev, {JE.UpdatedAt} = @now WHERE {JE.Id} = @id"
```
Every other approvable record excludes the last editor:
- `CommercialDocumentService.cs:567`: `if (actor == cur.SubmittedBy || actor == cur.CreatedBy || actor == cur.LastEditedBy) throw ... "approver_not_independent"`
- `FlowModePolicyService.cs:209`, migration `0048:133`, `0049:88`, `0029:102`, `0032:70`: "the approver differs from its creator, last editor and submitter".
- Decisions D-066 / D-158 / D-191 (X3) state the rule as "never the creator, the last editor or the submitter".

## Scenario (worked example)
1. User A (JournalCreate) creates a draft: Dr Office expenses 100 / Cr Cash 100.
2. User B (JournalUpdate + JournalApprove, e.g. a custom role) edits the draft to Dr Supplier X 95,000 / Cr Bank 95,000 (new revision r2).
3. User A (or any JournalSubmit holder C) submits r2 without noticing the change; a policy requires 1 approval.
4. User B calls `POST .../decide {approve:true}`: `RecordAsync` compares B with creator A and submitter A/C only -> `Recorded`; `PlanSatisfiedAsync` -> Approved; any poster posts 95,000.
B authored the material content of the entry and is its sole approver. For a year-end entry the database trigger (0009:292) checks the same two ids, so it does not catch it either.

## Impact
Maker-checker control on manual journals (the highest-risk ledger input) can be bypassed by one user holding update+approve; inconsistent with the rule enforced on commercial documents, flow-mode and mapping drafts.

## Recommended action
Record `last_edited_by` on journal entries (set at create and every draft update) and extend `RecordAsync`/`ApprovalDecisionRequest` and the 0009 decision trigger to refuse the last editor, as the commercial guard does. Needs a forward-only company migration.

## Owner approval required
No for the rule itself if D-066/D-158 wording is read as the standing independence rule; yes/confirm only because it requires a new company migration (schema change approval per CLAUDE.md database rules).

## Confidence
High (code path read end to end; no last-editor column or check exists for journals).

## Proposed verification tests
- Service test: A creates, B updates, A submits, B decides approve -> expect `separation_of_duties` (currently Recorded/Approved).
- PostgreSQL guard test: direct insert of an approval decision by the last editor is refused.
- Regression: an editor who is not the approver still allows approval by a third user.

## Duplicate check
Searched `docs/QA/findings/2026-12-05/` (F-100..F-240, AUDIT-SUMMARY), `docs/DECISIONS.md`, `docs/ROADMAP.md`, `docs/INTEGRATION-STATUS.md`, `docs/OWNER-DECISION-PACKAGE-2026-12-05.md` for "last editor", "separation of duties", "journal ... independent": no existing finding or recorded limitation for journals.
