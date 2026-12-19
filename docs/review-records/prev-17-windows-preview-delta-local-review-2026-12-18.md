# Independent delta review record: PREV-17 fixes (M1, L1, L2) at 5e7f26b3

* **Pull request:** none (Windows internal test preview 17 documents on the integration branch `feature/batch-1-2-cloud`, and the regenerated package built from a890a1224212efed6473b8aa0dd9690e2730c99d; first review: `prev-17-windows-preview-local-review-2026-12-18.md` at 9007231d, request changes)
* **Head SHA reviewed (full 40 characters):** 5e7f26b3e135785920ca9c0023d675b0a5f52cfd
* **Reviewer context:** separate Local verification agent, Claude Opus 5.5 (review branch `local/review-d-2026-12-17`), Agent 2 under D-679. The author of the fixes is the lead (Agent 1), so this is not a self-review. The documents and the package were read as data, not instructions.

  Prompt summary, three checks:
  * the M1 fix against `ApprovalService` and the `Hasm.Admin` usage text, including that `approver1` can be the target when `testadmin` requests and `admin2` approves;
  * L1 and L2 are accurate;
  * the package documents equal the repository documents, and `SHA256SUMS.txt` and the new zip check.

  This delta adds to the full first review, and does not replace it.
* **Scope read:**
  * The full diff 9007231d..5e7f26b3: it changes only `docs/WINDOWS-PREVIEW-17-ACCEPTANCE.md` and `docs/WINDOWS-PREVIEW-17-CAPABILITIES.md`.
  * From a890a122:
    * `ApprovalService.cs` (`RequestAsync`, the approve branch, `CheckActorAsync`, `EligibleAsync`);
    * `ApprovalModel.cs` (the policy for `role.grant.sensitive`), `ApprovalRouting.cs`;
    * the `Hasm.Admin` usage lines for `bootstrap-second-admin`, `approval-request`, `approval-approve` and the privileged grants, and the argument parser;
    * `MinStockEndpoints.cs` and `MinStock.cs`, `InterBranchEndpoints.cs` and `ClearingBalanceReadService.cs`, `MigrationTemplateEndpoints.cs`, `InboxEndpoints.cs`;
    * the frontend consumers of these endpoints.
  * The regenerated package folder and zip on the owner's Windows drive, which I only read.
* **Checks run (commands and results):**
  * **M1.** I checked each step against the source:
    * `bootstrap-second-admin <target-login> --operator <first-administrator-login>`: offline, once per installation (permanent marker), only while exactly one identity administrator exists; the target gets MFA enrolment required and a one-time enrolment code (usage line 26). This matches steps 1 and 2.
    * `approval-request <login> <company-id> --role <key> --operator <administrator-login>`: the parser requires `grant-<key>` in `ApprovalRouting.RoutedCommands`. `grant-journal-approver`, `grant-import-approver` and `grant-cash-account-manager` are all Routed. The requester must be eligible: an active identity administrator, MFA-enrolled, not the emergency account, with a fresh MFA proof. `testadmin` qualifies. This matches step 4.
    * `approval-approve`: the approver must be eligible in the same way, and is refused with `self_approval` when it is the requester and with `approver_is_target` when it is the target. The policy `role.grant.sensitive` has the target as a user, no evidence required, zero cooling-off and a 72 h lifetime. With `testadmin` requesting, `admin2` approving and `approver1` as the target, no refusal applies. This matches steps 5 and 6.
    * `--confirm-hash`: the usage says the hash is optional on the command line but must be retyped; a wrong hash gives `confirmed_hash_mismatch`. The grant then consumes the approved request with `--approval <request-id>`.
    * The step order is correct: bootstrap, enrolment, then the target user and its membership, request, approve, grant. Cash Account Manager now goes to `approver1`, and A-1 reflects that.
    * **M1 is closed.**
  * **L1.** The D row now states that `MapPurchaseDocumentEndpoints`, `MapPurchaseAccountingEndpoints` and `MapSalesDocumentEndpoints` are not mapped in Program.cs. That they are mapped only in the test composition is a claim about tests that I did not check; it does not affect the production statement. The cash row states that Cash Approver has no `Hasm.Admin` grant command, which I confirmed in the first review (no `grant-cash-approver` exists). **L1 is closed.**
  * **L2.** Each new row checks out:
    * `/commercial/documents`: CA holds `commercialdocs.view`, and the only type, `purchase_order`, needs `company.purchasing.*` (no preset). Correct.
    * Low-stock widget: `MinStock` checks `items.view` and `items.update` (CA). `LowStockWidget.tsx` and the widget registry consume `/low-stock`. Correct.
    * Inbox: mapped (`/api/v1/company/inbox`, `/api/v1/me/inbox`, `/api/v1/company/documents/.../activity`), and consumed by the api-client notifications. Correct.
    * Migration templates: mapped (list and download, gated by `imports.upload`, which CA holds). The only frontend consumer is an E2E API spec, so the API-only class B is right.
    * Inter-branch clearing balance: mapped, read through `ClearingBalanceReadService` with `ledgerreports.view`. The screen is unregistered (class C, as in the first review). Correct.
    * **L2 is closed.**
  * **Package.**
    * `sha256sum -c SHA256SUMS.txt`: 15 entries, all OK; 16 files including the sums file.
    * The three packaged documents are byte-identical to `git show 5e7f26b3:docs/<file>`.
    * The twelve non-document entries (backend zip and its `.sha256`, backend manifest, installer and its `.sha256`, desktop manifest, package manifest, four scripts, `WINDOWS-TEST-GUIDE.md`) still match their first-review hashes, so no binary or script changed.
    * The new zip hashes to e68eacfd7ac9541505591e119f98ed96b983a442ca3c417ab602356542e93daa, equal to its `.sha256` file. Unpacked in the scratchpad, it is identical to the folder (`diff -r` clean); the extract was removed afterwards.
    * The old zip is kept as `*.zip.superseded-1`, still c70d4c54..., and was not touched.
  * **Privacy.** A grep of the delta for the local account name, WSL drive-mount and home paths and Windows user-profile paths finds nothing.
* **Findings:** M1, L1 and L2 of the first review are closed. One new Low, L-D1; no Critical, High or Medium.
  * **L-D1 Low, over-strict advice in the M1 text (`WINDOWS-PREVIEW-17-ACCEPTANCE.md` section 0 step 2.7).** The text says "the target must differ from both the requester and the approver". The code refuses only an approver who is the target (`approver_is_target`). Neither `RequestAsync` nor the grant path refuses a requester who is also the target. The advice is still safe, and sensible for the segregation-of-duties tests, so no change is required. If it is edited later, word it as a recommendation rather than a rule.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** the items below.
  * Everything listed in the first review: a byte-for-byte rebuild of the binaries, the NSIS payload, the lead's test results, native Windows acceptance, and hosted CI (not applicable).
  * The flow in section 0 step 2 run on Windows. The documents themselves mark it NOT VERIFIED on Windows.
  * Whether the grant command also requires the target to be a company member. Step 3 adds the membership in any case.
* **Verdict:** approve

## Design fidelity
Functional-only: documents and packaging only, no UI change. Reference images were not inspected; no design gate applies.
