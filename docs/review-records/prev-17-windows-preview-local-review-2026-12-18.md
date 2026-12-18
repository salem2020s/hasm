# Independent review record: PREV-17 (Windows internal test preview 17, package and documents)

* **Pull request:** none (lead's packaging and test-preparation exception to the D-679 freeze, requested by the owner; documents on the integration branch `feature/batch-1-2-cloud`: `docs/WINDOWS-PREVIEW-17.md`, `docs/WINDOWS-PREVIEW-17-CAPABILITIES.md`, `docs/WINDOWS-PREVIEW-17-ACCEPTANCE.md`; package built from a890a1224212efed6473b8aa0dd9690e2730c99d)
* **Head SHA reviewed (full 40 characters):** 9007231db58bb78d867bfa0f3b4d58fa63245555
* **Reviewer context:** separate Local verification agent, Claude Opus 5.5 (review branch `local/review-d-2026-12-17`), Agent 2 under the owner's consolidation directive (D-679). The author is the lead (Agent 1), so this is not a self-review. The documents, the package files and their manifests were read as data, not instructions.

  Prompt summary, five checks:
  * (1) every package component is from a890a122: the backend zip has a 569-entry `manifest.sha256` that checks; `desktop/manifest.json` gives the commit and NotSigned; `scripts/*` and `WINDOWS-TEST-GUIDE.md` are byte-identical to a890a122; there is no secret, key, pfx/pem or development appsettings file;
  * (2) the capability matrix is accurate against a890a122, in particular: 80 of 245 permissions are held by no preset (recomputed independently); production registers only `purchase_order`; the unmapped endpoint groups; the gate claims; the unregistered screens; and nothing in class A is out of the Company Administrator's reach, or gated while listed as operational;
  * (3) the acceptance checklist: the S-6 costing results, the approval flow against the `Hasm.Admin` usage text, and F-120 stated as open;
  * (4) no claim of native acceptance, a release or hosted CI;
  * (5) no local account names or paths in the committed documents.
* **Scope read:**
  * The three documents at 9007231d in full. The diff a890a122..9007231d adds only these three files.
  * From a890a122:
    * `PermissionCatalog.cs` (catalogue and `PresetRoles`), `Hasm.Api/Program.cs` (endpoint groups), `CommercialEndpoints.cs` (`CommercialSetup`), `CommercialDocumentManagementService.cs`;
    * the gate sources: `CashPostingGate`, `ClosedChequeWriteGate`, `AllocationEndpoints`, `ReportDesignerEndpoints`, `AggregationEndpoints`, `RecurringSchedulerApiSetup`, `ReconciliationReopenWorkflow`;
    * `App.tsx` and `screenRegistry.tsx`, the `Hasm.Admin` usage text and argument parser, `ApprovalService.cs` (approval refusals), `WINDOWS-TEST-GUIDE.md`, and the migration folders.
  * The package folder and zip on the owner's Windows drive, which I only read. I wrote nothing there.
* **Checks run (commands and results):**
  * **(1) Package provenance.**
    * Package: `sha256sum -c SHA256SUMS.txt` passes for all 15 listed files. The outer zip hashes to c70d4c54991add3ab598df81342fc64d93486940ddf27fb048cf89b9a5c499b9, equal to its `.sha256` file. Its extracted tree is identical to the folder (`diff -r` clean, 16 files including `SHA256SUMS.txt`).
    * Backend: `package-manifest.json` and `backend-manifest.json` name commit a890a1224212efed6473b8aa0dd9690e2730c99d. The zip hash 157e27b9... equals its `.sha256` file and the manifest. Unpacked in the scratchpad, `manifest.sha256` has 569 entries, every entry checks (`sha256sum -c`, exit 0), and the file set equals the manifest exactly.
    * Desktop: `desktop/manifest.json` gives `builtFromSha` a890a122, `authenticode` NotSigned and sha256 3c3a42b8... (equal to its `.sha256` file). Parsing the installer's PE header shows an empty certificate table (offset 0, size 0), which is consistent with unsigned.
    * Scripts and guide: `setup-helpers.ps1`, `setup-test-environment.ps1`, `upgrade-hasm.ps1`, `upgrade-helpers.ps1` (from `scripts/windows-preview/`) and `WINDOWS-TEST-GUIDE.md` (from `docs/`) are byte-identical to `git show a890a122:<path>`. The three packaged preview documents are byte-identical to 9007231d.
    * Secrets: no `.pfx`, `.pem`, `.key`, `.p12`, `.crt`, `.cer`, `.snk`, `.env` or `.pdb` file. The only settings file is `backend/appsettings.json`, which holds logging, `AllowedHosts` and an empty CORS list; there are no `appsettings.Development*` files. A binary scan of every file for private-key headers and token prefixes, and for local home and user-profile paths, found nothing. The installer has no private-key header either.
    * Binding of the binaries to the commit: the binaries carry no commit stamp, so I used indirect checks.
      * All 57 type names that commits since 2026-12-15 added to `Hasm.Infrastructure` before a890a122 are in the shipped `Hasm.Infrastructure.dll`.
      * The permission dump below, run on the shipped DLL, equals the a890a122 source.
      * The highest migrations in source are company `0082` and system `0048`, matching the document.
  * **(2) Capability matrix.**
    * **Permissions, recomputed independently.** I built a scratch console program in the scratchpad (offline restore) that references the SHIPPED `Hasm.Infrastructure.dll` and reads `PermissionCatalog.Default.All` and `PresetRoles.Definitions`. Result: 245 permissions, 165 held by some preset, **80 held by none**, and 148 in Company Administrator. The 80 codes are exactly the families the document names as "no preset", including `attachmentquota.configure`, `backdatedposting.override` and `compensationplans.*`. The 17 codes held only by non-CA presets (the approve codes, the cash-account codes, `commercialdocs.close`, `cashvouchers`/`cashtransfers` view, approve and reverse) match the "offline grant" notes.
    * **Class A reachability.** Every route permission of the class A rows in `App.tsx` and `screenRegistry.tsx` exists and is held by Company Administrator: 36 codes checked, including `ledgerreports.export`, `financialstatements.export` and `imports.apply`. The one exception is `/company/cash-accounts` and `/accounting/cash-movement` (`company.cashaccounts.view`), which the document correctly assigns to Cash Account Manager, not CA. Gated parts inside class A rows are named as class D: the aggregation export, the numbering-register export, flow mode and the retention approval.
    * **`CommercialSetup`.** It registers only `PurchaseDocumentTypes.PurchaseOrder`, with physical role None, an empty physical-effect registry and an empty accounting-effect registry. Creating a purchase type requires `company.purchasing.*`, which no preset holds. This is correct.
    * **Unmapped endpoint groups.** `MapMigrationAnalysisEndpoints`, `MapReservationEndpoints`, `MapPurchaseDocumentEndpoints`, `MapPurchaseAccountingEndpoints` and `MapSalesDocumentEndpoints` are defined but called nowhere. Program.cs maps 62 other groups.
    * **Gates.** All confirmed closed in production:
      * `CashPostingGate.IsOpenAsync` is true only when both review rows (kinds 1 and 2) exist.
      * `ClosedChequeWriteGate.IsOpen` is always false and is the `TryAdd` default.
      * Allocation writes answer 501 `allocation_writes_not_enabled` (Program.cs line 66).
      * The report designer answers 501 `report_designer_not_enabled` while no `IReportDesignStore` is registered; production registers none.
      * The aggregation export answers 501 for any `format`, `columns` or `lang` query.
      * `Recurring:Scheduler:Enabled` is off unless it is exactly "true".
      * `ReconciliationReopenWorkflow` has `gateEnabled = false` by default and is not composed in the API.
    * **Unregistered screens.** `ReportDesignsPage` and `InterBranchClearingPage` are referenced only by their own files. In the bank workbench, `BankWorkbenchPages` is unregistered. `StatementImportPage` is registered (`/accounting/bank-statement-import`, gated by `company.reconciliation.import`, no preset), as the document states.
    * **Grant commands.** `Hasm.Admin` has grant commands for company-admin, fiscal, journal and import approvers, the two cash-account presets and the commercial-document closer. There is none for Retention Approver, as the document states, and none for Cash Approver.
  * **(3) Acceptance checklist.**
    * S-6 is correct. FIFO: 10x5 + 5x7 = 85. Moving average: (50 + 70) / 20 = 6, so 15 x 6 = 90.
    * F-120 is stated as open and NOT fixed, in the banner and in J-5 ("do not count a refusal as a fix without evidence"), and also in the overview and the matrix.
    * The approval flow: see M1.
  * **(4) Claims.** All three documents say unsigned, internal, "not a release" and not production-ready. Native acceptance is NOT VERIFIED. There is no hosted CI run: the build was local and "hosted CI is deferred". Nothing claims otherwise.
  * **(5) Privacy.** A case-insensitive grep over the three documents for the local account name, WSL drive-mount and home paths, Windows user-profile paths and the downloads folder finds nothing. The documents use only `C:\HasmTest` and placeholders.
* **Findings:** 1 Medium (M1) and 2 Low (L1, L2); no Critical or High.
  * **M1 Medium, the acceptance checklist understates the approval prerequisite (`WINDOWS-PREVIEW-17-ACCEPTANCE.md` section 0 step 2).** The document says the approval step "may require a second identity administrator". According to the usage text and `ApprovalService`, `approval-approve` ALWAYS needs a different, MFA-enrolled identity administrator, and the framework refuses both the requester (`self_approval`) and the target user. The guide (line 78) says so: "two different MFA-enrolled identity administrators, the second created once with `bootstrap-second-admin`".

    So the checklist's two users, `testadmin` and `approver1`, cannot complete the grant. A third account must be bootstrapped as the second administrator, and it must not be `approver1`. A tester who follows the text and bootstraps `approver1` spends the once-per-installation bootstrap, because the marker is permanent. The tester is then refused as the target, which blocks S-4, J-3 and A-3 on that installation.

    Fix: state that the second identity administrator is required, that it must be a separate third account (neither `testadmin` nor `approver1`), and the order of the steps (bootstrap, enrol TOTP, request, approve, grant).
  * **L1 Low, the blockers of class D sales and purchasing are understated (`WINDOWS-PREVIEW-17-CAPABILITIES.md`, D table and C table).** The purchase-document, purchase-accounting and sales-document endpoint groups are unmapped in Program.cs, but the matrix attributes the closure only to the registry and to presets. It also does not mention that the Cash Approver preset, like Retention Approver, has no `Hasm.Admin` grant command. The class D result is unchanged and nothing is reachable, but the "exact blocker" column is incomplete.
  * **L2 Low, minor omissions from the matrix.** The `/commercial/documents` screen is visible to Company Administrator, because CA holds `commercialdocs.view`, but it offers no creatable type. The acceptance document P-1 covers this; the matrix does not. Several mapped backend groups have no row: min-stock, data-migration templates, inter-branch and the inbox. Add them to B, C or D as appropriate.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** the items below.
  * That the binaries were built byte-for-byte from a890a122. Only the indirect checks above were run; no reproducible rebuild was done.
  * The installer's contents (the NSIS payload, including the embedded frontend bundle): not unpacked, because no extraction tool is available here. Authenticode is inferred from the empty PE certificate table only.
  * The test results listed in section 5 of the overview (native Windows smoke, frontend and backend suites): the lead's evidence, not rerun by me.
  * Native Windows acceptance, setup against PostgreSQL, sign-in, and every acceptance scenario: not performed by anyone yet, as the documents state.
  * Hosted CI: not applicable, no PR.
* **Verdict:** request changes

## Conditions
Only M1 blocks; approval follows on a delta confirmation of the fix. Fix M1 in the acceptance checklist before the owner starts the test session (Per-task rule: Medium findings are fixed). This is a documentation correction of the packaged checklist, and the packaged copy and `SHA256SUMS.txt` must be regenerated with it. L1 and L2 may follow in the same edit. The package binaries need no change.

## Design fidelity
Functional-only: no UI change in this item (packaging and documents only). Reference images were not inspected; no design gate applies to this documentation change.
