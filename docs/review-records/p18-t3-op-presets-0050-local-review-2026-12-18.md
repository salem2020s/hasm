# Independent review record: P18-T3 (Cloud's system 0050 operational presets package)

* **Pull request:** none (Cloud branch `claude/preview18-operational-presets`, reviewed for integration into `local/preview18-candidate`; base cd7c48590a6da6521e44c0277cdec2db734df098)
* **Head SHA reviewed (full 40 characters):** 12d2ce2feb09b59f6a817cbf5237065f33013623 (final handover; the first pass reviewed 8aee24fcb92f5418ea0eee3b06a5452cdc35cd16, and its findings are kept below and marked as superseded where they are closed)
* **Reviewer context:** separate Local verification agent, Claude Opus 5.5 (model family Claude Opus), review branch `local/review-d-2026-12-17`, Agent 2 under D-679. The package was authored by Claude Cloud; I am not the author's context.
* **Prompt summary (lead briefs P18-T3 and P18-T3 retarget):** an independent review (security, separation of duties (SoD), migration safety) of the FULL diff cd7c4859..12d2ce2f, plus the delta 8aee24fc..12d2ce2f (commit 12d2ce2f, P18-0050-1). It covers:
  * the first-matrix finding and the required Cloud changes;
  * (a) SQL safety: trigger pairing as in 0046/0049, the guard checksum equal to the SQL hash, the generator check, id collisions (09 reserved), no assignment rows, Company Administrator not widened;
  * (b) whether the changed historical tests and the `LegacyPresets` helper still guarantee what they did (the owner asked);
  * (c) the PG pin moves, and whether the backend.yml step is protected-file only with no registry change;
  * (d) the Arabic names, including the two new exporter presets;
  * (e) the permissions.md regeneration;
  * (f) the 0051 reconciliation and Option A;
  * conformance with the reviewed matrix at 06ff735b (32 presets, 74 codes, 5 codes in no preset);
  * a unit run.
* **Scope read:**
  * Every file of cd7c4859..12d2ce2f (30 files): the SQL, the generator, `ApprovedTriggerSwitches.cs`, `PresetRoles` in `PermissionCatalog.cs`, `LegacyPresets.cs`, `OperationalPresetTests.cs`, the 16 modified unit-test files, the 3 modified PG test files, backend.yml, permissions.md, the hand-over and `0051-RECONCILIATION-vs-0050.md`.
  * The delta 8aee24fc..12d2ce2f (11 files).
  * Outside the diff:
    * the role-count pins in `AccessDatabaseTests.cs` and `AccessApiTests.cs`;
    * the shipped Arabic catalogues (`messages*.ts`) and the approved glossary (`src/frontend/apps/web/src/qa/glossary.ts`);
    * the reviewed matrix at integration 06ff735b.
* **Checks run (commands and results):**
  * **Worktree.** A read-only detached worktree at 12d2ce2feb09b59f6a817cbf5237065f33013623, which descends from 8aee24fc, which descends from cd7c4859. So the merge with the candidate is the head itself.
  * **(a) Hashes.**
    * `sha256sum` gives SQL 4628eaa84ad0528aa021ff2c5bd14e837376afc5a9025d0b8fc6098cd74b154d and generator 499dcca28c0d2ae6d430b175dddab50bbc1726e261c38d79e7e9b2a213de3bb2, equal to the stated hashes.
    * The last checksum in `ApprovedTriggerSwitches.cs`, the version-50 entry, is 4628eaa8..., equal to the SQL hash. It names the same two triggers as 0046/0049.
    * `node tools/schema/system-0050-operational-presets.cjs --check` reports a match.
  * **(a) SQL content.**
    * The SQL disables the two triggers, makes two INSERTs (32 role rows and 80 role-permission rows), and re-enables both triggers. It has no assignment rows and no UPDATE, DELETE, DROP or GRANT.
    * The ids are 0f, 10 and 12..2f. 11 (the former `cheque-controller`) is retired and asserted never reused.
    * The existing system migrations use 01-08 and 0a-0e. 09 is only the X4 plan's provisional id. Nothing outside the package uses 0f-2f, so there is no collision.
    * The Company Administrator definition is `All` minus the unchanged exclusion lists, and `OperationalPresetTests` asserts that no new code reaches it.
  * **Matrix conformance at 06ff735b.** A Python script compared the SQL roles and rows with the matrix rows of `OPERATIONAL-PRESET-MATRIX-2026-12-18.md` at 06ff735b and with my catalogue dump. The dump was built from `Hasm.Infrastructure` at cd7c4859; the package changes only presets, not the catalogue.
    * 32 presets and 80 rows, and every preset's code set equals the matrix (0 mismatches).
    * 74 distinct codes placed, with no extras.
    * The unplaced codes are exactly `backdatedposting.override`, `cheques.transition`, `commercialaccounting.recreate`, `fxclassification.configure` and `stockexpiry.correct`.
    * Every preset has one scope kind, and its privileged flag equals the matrix.
    * `OperationalPresetTests` adds the explicit all-preset test that these five codes are held by no preset, and that `cheque-controller` and id 11 are gone.
  * **(b) Historical tests.** I read every hunk.
    * `LegacyPresets.IsOperational` excludes the id range 0f..2f; id 11 is unused.
    * The historical unit tests replace `PresetRoles.Definitions` by `LegacyPresets.Definitions` wholesale, and the delta did not change them (M2 is still open).
    * `OperationalPresetTests` pins every new preset's exact code set independently.
  * **(c) Pins and workflow.**
    * The backend.yml diff (cd7c4859..12d2ce2f) adds only the generator `--check` step. The registry and its counts are unchanged.
    * The PG pins moved: `SystemDatabaseTests` 49 to 50; `CashPresetRolesMigrationTests` 45 roles, 37 added, rows +15+80; `CommercialDocumentCloserMigrationTests` 46 roles, rows +2+6+1+80.
  * **Local PG at 12d2ce2f (LOCAL EVIDENCE).**
    * Command: `scripts/test-pg/local-pg-test.sh --class` with SystemDatabaseTests, CashPresetRolesMigrationTests, CommercialDocumentCloserMigrationTests, AccessMigrationTests, RoleTests and AccessApiTests.
    * Result: exit 1, gate FAIL, 37 passed and 3 failed. Each failure says "Expected: 13 | Actual: 45":
      * `AccessMigrationTests.Migration_0004_is_applied_once_and_repeating_is_a_noop`;
      * `RoleTests.Invalid_role_input_is_rejected_without_side_effects`;
      * `AccessApiTests.Malformed_and_hostile_input_is_rejected_with_generic_errors`.
    * The migration applies on real PostgreSQL, and the moved pins pass.
    * A first attempt was refused because the cluster lock was held by another run (exit 2, nothing started). On 8aee24fc the same pattern gave 19 passed and 2 failed (13 vs 44); AccessApiTests was not run there.
  * **Unit run at 12d2ce2f.** Ran under the heavy lock (packages restored offline from the local cache for this worktree): `dotnet test tests/unit/Hasm.Infrastructure.Tests -c Release --no-restore -nodeReuse:false -p:UseSharedCompilation=false`.
    * Result: 8862 passed, 1 failed, 9 skipped (total 8872).
    * The failure was `LogRedactorTests.Structured_fields_pass_only_through_the_allow_list_and_unknown_fields_are_dropped` (a truncation length of 17 instead of 2014). It is in a file outside the diff, it passed on 8aee24fc, and a rerun of `--filter LogRedactorTests` on the same build passed 67 of 67. It looks like a load-dependent flake, not caused by the package.
    * On 8aee24fc the full run was 8862 passed, 0 failed, 9 skipped.
  * **(e) permissions.md.** `node docs/evidence/lw-batch1/lw-m15/tools/gen-permissions.js` (exit 0) left `git status` clean at 12d2ce2f, so the committed table equals the generator output.
  * **(d) Arabic terms.** A Python scan of the catalogue values and the glossary, against hand-over section 4.
  * **(f) 0051.** I read the reconciliation document, including section 7.
* **Findings at 12d2ce2f:** 2 Medium (M2, M3) and 3 Low (L1, L2, L3). No Critical or High; H1 from the first pass is closed.
  * **H1 High (first pass at 8aee24fc), SUPERSEDED / CLOSED at 12d2ce2f.**
    * At 8aee24fc, the SQL, generator, `PresetRoles` and tests encoded the first matrix (31 roles, 78 codes). They included `cheque-controller` with `cheques.transition`, and put `fxclassification.configure`, `stockexpiry.correct` and `commercialaccounting.recreate` in presets, contrary to D-677 (s2), D-677 (s4) and OQ-C5-4.
    * At 12d2ce2f the artifact equals the reviewed matrix exactly, as shown above.
  * **M2 Medium (open; unchanged by the delta): the historical tests are narrowed more than needed.** Replacing `PresetRoles.Definitions` by `LegacyPresets.Definitions` wholesale drops guarantees that do not involve any code held by an operational preset:
    * the cash approve, reverse and view single-holder assertions (`AccessModelTests` `cashApproverOnly`, and the approve and reverse assertions of `CashVoucherUnitTests` and `CashTransferUnitTests`);
    * the single holder of `CommercialClose`, `FiscalReopenApprove` and `JournalApprove`;
    * "no preset holds `company.exchangerates.*`" (now true for every code except `exchangerates.closing.approve`);
    * every no-preset list member that is not in an operational preset.

    The union is still constrained today, but only indirectly. An operational preset could gain, say, `journal.approve` together with a matching edit of the transcribed matrix, without failing the test that was written to forbid it. That weakens what the owner asked to be preserved.

    Fix (tests only, no effect on the SQL or generator hashes): keep `PresetRoles.Definitions` wherever no operational preset holds the code, and for the no-preset lists remove from the list only the codes that moved into an operational preset.
  * **M3 Medium (open): unmoved role-count pins fail on real PostgreSQL.**
    * The pins are at `AccessDatabaseTests.cs` lines 141 and 460 (classes `AccessMigrationTests` and `RoleTests`) and `AccessApiTests.cs` line 554.
    * All three still assert 13 roles; they fail with 13 vs 45, as shown above.
    * The hand-over lists the PG pins as moved and NOT RUN.

    Fix (tests only): move them to 45. Then run every PostgreSQL class that counts roles or role-permission rows, or the full suite, through the sanctioned entry before the hash request.
  * **L1 Low (open): Arabic names (hand-over section 4, DRAFT) conflict with shipped or approved terminology.**
    * Flow mode: the approved glossary term is `سياسة سير المستندات` (`nav.flow_mode`), not `نمط التدفق`.
    * Migration roles: `الترحيل` is HASM's word for posting (`عملية الترحيل`, `قيود غير مرحّلة`, `حساب فرعي قابل للترحيل`). `مشغّل الترحيل` and `معتمد الترحيل` therefore read as posting roles; name data migration explicitly (for example `نقل البيانات الافتتاحية`, subject to editorial review).
    * Stock reassignment: the catalogue term is `إعادة إسناد التتبع`, not `إعادة تخصيص المخزون`.
    * Compensation: the catalogue uses `خطة تعويض`; prefer `مُعِدّ خطط التعويض` and `معتمد خطط التعويض`.
    * Bank reconciliation: the screens use `مطابقة الحساب البنكي`, while `التسوية` also means the stock-take adjustment. Prefer `مُعِدّ المطابقة البنكية` and `مراجع المطابقة البنكية`.
    * Attachment quota: `حصة تخزين المرفقات`.
    * Purchase mapping: `الربط المحاسبي للمشتريات`.

    The two new presets are covered: `مصدّر أرصدة المخزون` and `مصدّر بيانات الترقيم` fit the catalogue. The other names fit as well. No preset label is shipped in the frontend yet, and editorial review is still required.
  * **L2 Low (open): 0051 Option A.**
    * Section 7 of `0051-RECONCILIATION-vs-0050.md` records an owner decision written by Cloud. The owner message is not in the repository, so it is NOT VERIFIED by me.
    * Option A is consistent with the loader's dense-number rule and with merge-order numbering: 0051 stays a reservation and not a file, it is retired once 0050 is integrated, and later candidates are renumbered once, at authorization time. No artifact was renumbered.
    * Fix: the lead enters the register rows in `docs/DECISIONS.md` and `docs/INTEGRATION-STATUS.md`. The lead marks the stub `RETIRED (superseded by 0050)` only after 0050 is authorized and integrated.
  * **L3 Low (open): small gaps.**
    * The `OperationalPresetTests` pair list does not check the matrix pair "holders of `exchangerates.create` / `fx-approver`". Add an assertion that no preset holds both `exchangerates.create` and `exchangerates.closing.approve`.
    * Hand-over section 6 still says `LegacyPresets` "excludes only ids 0f..2d" (now 0f..2f). It also states the rows as "+15 to +95" and "+9 to +89", which agree with the test pins (+15+80 and +2+6+1+80).
* **Blocker or High findings open:** none (H1 closed at 12d2ce2f)
* **NOT VERIFIED:** the four items below.
  * The full PostgreSQL suite at 12d2ce2f. Only 6 classes were run, and other classes that count or enumerate roles may fail like M3.
  * `Hasm.Api.Tests`, hosted CI and Windows/Tauri.
  * The owner message behind the 0051 Option A section.
  * The editorial correctness of the Arabic names (only consistency with the shipped catalogues was checked).
* **Verdict:** request changes

## Required changes before integration and the hash request
The migration artifacts are correct at 12d2ce2f: SQL 4628eaa8..., generator 499dcca2..., and the guard entry bound to the SQL. They need no regeneration. The remaining fixes are test and document changes, which do not alter those hashes:
1. **M3:** in `AccessDatabaseTests.cs` (lines 141 and 460) and `AccessApiTests.cs` (line 554), change 13 roles to 45. Then run every affected PostgreSQL class, or the full suite, through the sanctioned entry and record executed vs expected counts.
2. **M2:** restore `PresetRoles.Definitions` in the historical tests wherever no operational preset holds the code, and shrink only the no-preset lists.
3. **L3:** add the `exchangerates.create` / `exchangerates.closing.approve` check, and correct the hand-over id range.
4. **L1:** use the catalogue terms for the Arabic role labels when they are added.
5. **L2:** the lead records the register rows for 0051 Option A.

After that, a delta review on the new head, and the consolidated owner request then names the SQL, generator, `ApprovedTriggerSwitches.cs`, `PermissionCatalog.cs` and backend.yml at their exact hashes.

## Design fidelity
No UI effect: a system migration, catalogue definitions, tests and documents (the role labels are draft text, not shipped UI).
