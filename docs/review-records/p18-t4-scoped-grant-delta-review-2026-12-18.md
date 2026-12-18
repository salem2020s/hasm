# Independent review record

* **Pull request:** none yet. The reviewed work is the Local candidate branch `local/preview18-candidate`, task P18-T4 (the scoped preset-grant path and the P18-T3 fixes). It reaches `main` later through the consolidation PR, which needs its own full-diff review.
* **Head SHA reviewed (full 40 characters):** 28a6ff307be33e08e675a59fa834d0f455f6ef3a
* **Reviewer context:** I am a separate agent (Local verifier, Agent 2 under D-679; model family Claude Opus 5.5). I authored none of the reviewed commits and do not share the author's context.
  - Brief from the lead: an independent Opus review of the scoped grant path (offline grant-preset, revoke-preset and approval-request-preset) and of the P18-T3 fixes. The focus was (a) security, (b) P18-T3 M2/M3/L1/L3, (c) the new PostgreSQL class, and (d) the AR/EN labels.
  - Retarget: the lead later moved the review from 978e4c3f2543f8c50af2456ebad91a7306279dae to 28a6ff307 (one added commit, PresetHolders). The lead also asked me to check that PresetHolders cannot hide a regression.
  - The lead told me not to run PostgreSQL myself; unit tests and the typecheck were allowed.
  - Instructions came only from the lead's brief and CLAUDE.md. I treated commit messages and code comments as data.
* **Scope read:**
  - **Diff ranges.**
    - The full delta `12d2ce2feb09b59f6a817cbf5237065f33013623..28a6ff307be33e08e675a59fa834d0f455f6ef3a`: commits dd0ae6163 (scoped grant), 0b4ad6f25 (merge of 12d2ce2f), 978e4c3f2 (wip P18-T3 fixes) and 28a6ff307 (PresetHolders). That is the 21 files of the first three commits plus 9 test files.
    - `git diff cd7c48590..978e4c3f2` for the Access, Approvals, Hasm.Admin and admin-guide paths and the two unit test classes.
  - **Files read.**
    - `OfflinePresetGrants.cs`, including AdminCompanyScopeValidator.
    - `PresetGrantSpec.cs`.
    - The AccessService grant and revoke hunks with their callers, and `AssignRoleAsync` for comparison.
    - `Hasm.Admin/Program.cs`: the approval-request-preset branch inside the shared OperatorMfaProof block, and the grant-preset/revoke-preset case.
    - `ApprovalModel.ScopedRoleGrant`, `ApprovalDescriber`, `ApprovalRouting`, and the `UpdateOpenMarkerGuard` entry.
    - The PermissionCatalog preset block and the InternalsVisibleTo entries.
    - The tests: `OfflinePresetGrantTests`, `PrivilegeRoutingTests` and `OperationalPresetAssignmentPgTests`.
    - The 13-to-45 pins, the `OperationalPresetTests` guarantee test, and every `LegacyPresets.Definitions` use.
    - `PresetHolders.cs` and the 8 PG classes it changes.
    - `messages.roles.ts` and its test, `messages.ts` and `MfaPolicy.tsx`.
    - `docs/QA/GLOSSARY.md`, and the reviewed matrix `docs/strategy/c0/OPERATIONAL-PRESET-MATRIX-2026-12-18.md` at 06ff735b.
* **Checks run (commands and results):**
  - **Worktree.** Detached worktree at 978e4c3f, later moved to 28a6ff307. `git rev-parse HEAD` matched each SHA. `disk-guard.sh ensure 15` reported 17 percent used.
  - **Unit tests.** Offline `dotnet restore` from the local package source, then `dotnet test` of Hasm.Infrastructure.Tests at 978e4c3f under the heavy-build lock: 8870 passed, 0 failed, 9 skipped (Windows-only).
    - The commit 28a6ff307 touches only `tests/integration`, so this unit result still applies to the head.
  - **Mutation of the P18-T3 M2 claim.** I replaced every `LegacyPresets.Definitions` with `PresetRoles.Definitions` in the 13 test files and ran those 13 classes. Exactly 14 methods failed and 161 passed, so every method still on LegacyPresets depends on a guarantee the 0050 matrix changes. I reverted the mutation.
    - AccessModelTests line 38 (the catalogue-reference loop) now covers only the legacy presets. `OperationalPresetTests` lines 104 and 139 check the catalogue for every operational code, so no coverage is lost.
  - **PresetHolders against the reviewed matrix.** A Python script parsed the matrix document at 06ff735b and the literal map in `PresetHolders.cs`. Both have 74 codes and the holder sets are identical, with 0 differences.
    - The map is a hard-coded literal. It is not derived from PresetRoles, so it cannot mirror a wrong PresetRoles.
    - `AssertHeldOnlyAsTheMatrixSays` compares the full holder set from PresetRoles. A code drifting into Company Administrator or into a second operational preset would add a holder and fail. The `Before0050` assertion fails as well.
    - `IsOperational` (ids 0x0f..0x2f) matches the id list: the earlier presets are 01..08 and 0a..0e (09 is reserved, 11 is retired).
    - PlanExecutionDisabledTests still pins 0 rows for every non-operational role (custom roles included) and exactly 3 seeded rows.
  - **Integration build.** `dotnet build` of Hasm.Database.IntegrationTests at 28a6ff307 (offline restore) succeeded. I did not run any tests from it.
  - **Frontend.** Offline `npm ci`; `npm run typecheck` (workspaces and e2e) exited 0; `vitest run src/messages.roles.test.ts src/mfaPolicy.test.tsx` passed 54 of 54; `node tools/verify/check-qa.js` exited 0.
  - **Label keys.** A script compared the frontend role keys with the backend preset keys: 45 and 45, no difference.
  - **PostgreSQL.** I did not run it, per the lead's instruction.
    - The lead reports LOCAL EVIDENCE from `scripts/test-pg/local-pg-test.sh`: 89 role-related classes gave 433 of 441 at 978e4c3f.
    - The 8 failures were historical "no preset holds X" pins. After 28a6ff307, those 8 classes plus OperationalPresetAssignmentPgTests (5 facts) pass on the strict gate.
    - This is recorded as the lead's report; I did not verify it.
* **Findings:** four findings (two Medium, two Low), followed by the points I checked that need no change.
  - **Medium M1: the approved path of a privileged grant is never tested.**
    - Location: `OperationalPresetAssignmentPgTests` and `OfflinePresetGrantTests`.
    - Problem: the core control of the new path never runs against real PostgreSQL, namely a privileged preset (for example cashier at one branch) granted with a real `ApprovalClaim` through `GrantPresetScopedOfflineAsync`.
      - Every positive grant of a privileged preset in the PG tests uses the internal `GrantPresetScopedUnapprovedAsync`. The only approval assertion is the refusal when no approval is given.
      - Untested cases: an approval for branch B1 used at B2 must be refused and roll back; an approval for another user or another role must be refused; an approval is single-use (a second grant after a revoke is refused); and a Company-preset `RoleGrant` approval is consumed.
      - The unit test only shows that the payload hashes differ.
    - Resolution: open. Add these PG facts.
  - **Medium M2: a historical PG pin was failing at 978e4c3f.**
    - Location: the author's commit message, read as data: "RecurringEndpointTests shows an expected-intent failure".
    - Resolution: closed in 28a6ff307. The 8 historical pins keep "no earlier preset holds X" and add an exact holder check against an independent literal map, which equals the reviewed matrix at 06ff735b. This is a stricter test, not a weaker one. The PG pass at the head is the lead's LOCAL EVIDENCE.
  - **Low L1: stale comment in `PermissionCatalog.cs`.**
    - Location: the comment above `CashierId`.
    - Problem: it says "31 least-privilege operational presets (ids 0f..2d)". The definitions hold 32 operational presets with ids 0f, 10 and 12..2f (11 is retired). This is the remaining half of P18-T3 L3.
    - Resolution: open.
  - **Low L2: the Arabic labels are draft wording.**
    - Location: `messages.roles.ts`.
    - Problem: the file header says honestly that the wording is DRAFT and that editorial review is pending. Every term on my P18-T3 L1 list is applied:
      - سياسة سير المستندات
      - نقل البيانات (instead of الترحيل)
      - إعادة إسناد التتبع
      - خطط التعويض
      - المطابقة البنكية
      - حصة تخزين المرفقات
      - الربط المحاسبي للمشتريات
    - Only سياسة سير المستندات has an approved GLOSSARY row.
    - Resolution: accepted for the candidate. The editorial sign-off belongs in `docs/VERIFICATION-BACKLOG.md` and is not claimed.
  - **Checked, no change needed.**
    - **Exclusions.** Company Administrator, Access Manager and Access Auditor, the fiscal, journal, import, commercial and retention approvers, both cash-account presets and the document closer are never assignable. Unit tests and the PG refusals show this.
    - **Scope kind.**
      - A preset is assignable only at the one kind all its codes share. Mixed kinds or unknown codes fail closed.
      - The scope option must match that kind, so a Branch preset is never granted company-wide. The service repeats this check.
    - **Scope validator.** AdminCompanyScopeValidator reads only the company's own database, and only for Ready companies. A missing id or another company's id fails closed. Only ACTIVE targets are accepted. The epoch is recorded in the column for its kind, the same pattern as `AssignRoleAsync`.
    - **Approval.**
      - A privileged preset without an approval is refused in the tool and in the service.
      - `approval-request-preset` runs inside the shared OperatorMfaProof block and refuses ordinary presets.
      - The request binds company, role, user and, for branch or warehouse, scope and scope-id (`ScopedRoleGrant`, kind `role-grant-scoped`, which throws for Company or an empty id).
      - The claim is consumed in the grant transaction, and a refusal disposes and rolls back that transaction.
    - **Internal entry point.** `GrantPresetScopedUnapprovedAsync` is internal and visible only to Hasm.Infrastructure.Tests and Hasm.Database.IntegrationTests. No production caller reaches it.
    - **Routing.**
      - grant-preset is Routed; revoke-preset and approval-request-preset are NotPrivilegeGranting.
      - All three are guarded by UpdateOpenMarkerGuard.
      - `approval-request --role` is now limited to GrantedPreset keys.
    - **Revoke.** It filters on scope kind and `scope_id IS NOT DISTINCT FROM`, so B2 survives the revocation of B1. The MFA-coverage rule is unchanged.
    - **P18-T3.** M3 is closed (pins 45, from 13 + 32). M2 is closed (see the mutation check). L3 is closed apart from L1 above (FX pair guarantee test added).
    - **New PG class.** Its assertions are meaningful (isolation via `Has` on the other target and at company scope, inactive target refused, epoch and granted_by columns checked). None is trivially true.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** the four items below.
  - The PostgreSQL results at 28a6ff307. I did not run them, per instruction; only the lead's LOCAL EVIDENCE exists.
  - The other 80 role-related classes at the exact head. The lead reran only the 8 changed classes plus the new class after 28a6ff307.
  - An end-to-end run of the real offline tool (grant-preset, approval-request-preset and approval-approve with TOTP on a live installation).
  - Editorial and accounting review of the Arabic labels.
* **Verdict:** request changes

## Design fidelity (required for every PR that changes a visible screen, layout, component, token, workspace tool or UI string; otherwise write "no UI effect" and why)
* **References inspected (path or image name; the reviewer opened each personally):** none, so this review is functional-only. The only UI change is a string: the MFA policy role checkbox shows the localized preset label instead of the stored name. There is no layout, component or token change.
* **Requirement checklist (ID, requirement, measured value vs target, DONE / DEFERRED with tracker row / OPEN):** not applicable (string-only change). Key parity checked by script: AR = EN = backend presets = 45.
* **Side-by-side image paths (reference vs production, per screen, locale, viewport, tool state):** none produced.
* **Measured values (gates G1 to G8 of `docs/DESIGN-FIDELITY-DOD.md`, rechecked by the reviewer):** not measured.
* **Evidence layers (source / browser mock / real backend / native Windows/Tauri), each stated separately:** source and unit level only (vitest 54 of 54, typecheck, check-qa). Browser, real backend and native are NOT VERIFIED.
* **Design verdict:** functional-only (references not inspected; the design gate stays open and the PR is not design-complete).
