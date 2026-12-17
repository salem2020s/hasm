# Independent review record: ct2-lows merge delta

* **Pull request:** claude/ct2-lows (branch, delta review of the merge of origin/main 3c2edbfe into the previously approved head 7dd12ecf)
* **Head SHA reviewed (full 40 characters):** 6a1f9cfa97570202371abe9438811e53412820ed
* **Reviewer context:** separate Sonnet 5.5 agent, fresh worktree, not the author's context; prompt summary: independent delta review of the merge commit (Program.cs resolution, raise-only registry, H-1 test fix, targeted builds and checks); no code edited.
* **Scope read:** full diff origin/main...6a1f9cfa (13 files, +310/-41): backend.yml, Hasm.Admin/Program.cs, AccessService and approval classes, ApprovalAdminToolTests, AccessPolicyApprovalDatabaseTests, AccessPolicyD596Tests, docs. Program.cs routing for update-apply, update-approval-request, update-status, update-rollback and the revoke-* options.
* **Checks run (commands and results):** merge-base check: origin/main is an ancestor of the head (OK). `node tools/verify/ci-guard.js --base origin/main`: no weakening found. `dotnet build src/backend/Hasm.Admin`: 0 errors. `dotnet test tests/unit/Hasm.Infrastructure.Tests --filter AccessPolicyD596|ApprovalDescriber|UpdateApply`: 82 passed, 0 failed. `node tools/verify/check-qa.js`: OK. `check-docs.js`: passed. `scan-secrets.js`: passed. Source count of [PostgresFact]: ApprovalAdminToolTests 7, AccessPolicyApprovalDatabaseTests 27. No conflict markers in Program.cs. bin/obj removed afterwards.
* **Findings:** none Critical/High/Medium. (1) Program.cs: both sides' routing intact (update-approval-request validation and case at lines 172/665; update-status/apply/rollback validation at 173 and UpdateApplyReadiness gate at 221-226 unchanged; revoke-* accept `--approval <guid>`; usage text lists both sets, mfa-coverage-offline-removal included). Offline revocation: new ApprovalRequired case prints refusal and returns exit 9 with "nothing was changed"; ApprovalRefused also exit 9; the test asserts exit 9, unchanged role count, and payload_mismatch leaves the request Approved. (2) Registry diff is exactly three raise-only lines (ApprovalAdminToolTests 5->7, AccessPolicyApprovalDatabaseTests 24->27, header 3397->3402 = +2 +3); counts match source; nothing else in the workflow changed. (3) The old assertion "a revocation takes no approval" (exit 2 with a random guid) was replaced by a not-a-guid exit-2 assertion plus new positive and negative cases; coverage grew, nothing weakened. Low (informational): the new registry counts are source counts, not executed (NOT YET EXECUTED comment already says so).
* **Blocker or High findings open:** none
* **NOT VERIFIED:** PostgreSQL tests (not run, by instruction); hosted CI on the exact head; execution of the 5 added PostgresFacts.
* **Verdict:** approve

## Design fidelity
* **References inspected:** none; no UI effect (backend admin tool, access service and a workflow registry only).
* **Requirement checklist:** not applicable, no UI effect.
* **Side-by-side image paths:** none, no UI effect.
* **Measured values:** none, no UI effect.
* **Evidence layers:** source and unit only; browser, real-backend and native not applicable or NOT VERIFIED.
* **Design verdict:** no UI effect, design gate not applicable.
