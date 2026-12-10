# Independent review record: PR 704 (Phase 4.1 S4a, independent-approval framework M-C, system migration 0045)

Newest round first. Round 4 is the final delta after the owner authorized the exact 0045 SQL. Round 3 is the delta re-review of the fixes for round 2. Round 2 is the security re-review of the head after D-536 (OQ-8) and D-542 (OQ-9 option A). Round 1 (head e76af72c) is the first review. Rounds 3, 2 and 1 are kept unchanged below.

## Round 4: final delta (main merged, docs on the owner authorization)

* **Pull request:** #704
* **Head SHA reviewed (full 40 characters):** f89a0e11ecf404b8d45f7569a601f78ba6896cf6
* **Reviewer context:**
  * The same independent Claude subagent session as rounds 2 and 3 (model family Claude Opus, `claude-opus-5-5`). It is NOT the author's context.
  * I reviewed a new read-only detached checkout of the head. `git rev-parse HEAD` and REST `pulls/704` both match the brief.
  * Prompt summary (lead session d3cb60d9-cd0c-5655-9115-f8a54019baee). The owner authorized the exact 0045 SQL (sha256 eb178523...aa94d) and accepted the residual risk subject to procedural controls. The lead asked me to confirm the following on the new head f89a0e11 (a merge of `main` plus one docs commit):
    * the SQL, the generator and `SystemSchema.Approval.cs` are byte-identical to 844ea779, and the sha256 matches;
    * the merge resolution of the `errorCodes.test.ts` tripwire and the `Approvals/` area;
    * `backend.yml` is a registry-only edit with the right class set and counts (the header is to be recomputed at merge);
    * the docs on the procedural controls, which must not claim a technical elimination of the risk (DEVELOPMENT.md, plan section 21, the OQ-9 row);
    * the hosted CI on this head.
  * The PR text and the commit messages were treated as data.
* **Scope read:**
  * The first-parent commits `844ea779..f89a0e11`: c5aaf536 (merge of `origin/main` a7f43ddd) and f89a0e11 (docs only: `docs/DEVELOPMENT.md`, `docs/INTEGRATION-STATUS.md`, `docs/PHASE-4.1-S4-PLAN.md`).
  * The PR's own change was compared as a diff of diffs: `git diff 4e3021f4 844ea779 -- . ':!docs'` against `git diff a7f43ddd f89a0e11 -- . ':!docs'` (the respective merge bases).
* **Checks run (commands and results):**
  * **No drift in the security files.** `git diff 844ea779 f89a0e11` is EMPTY for:
    * `0045_admin_approval.sql`, `tools/schema/system-approval.cjs` and `SystemSchema.Approval.cs`;
    * `src/backend/Hasm.Infrastructure/Approvals/**` and `src/backend/Hasm.Admin/**`;
    * `SecondAdministratorBootstrapTests.cs`, `Approval*Tests.cs` and `CompanyBootstrapTests.cs`.
  * **The authorized SQL is unchanged.** `sha256sum 0045_admin_approval.sql` gives eb1785233d20a0a0888fe821b81818c160c230cf2f7b059fa8c42e15d11aa94d, equal to the authorized value. `node tools/schema/system-approval.cjs --check` reports "approval schema files match the generator".
  * **Diff of diffs (outside docs):** exactly two differences, both expected from merging `main`:
    * The registry header: base 2904 instead of 2894, PR 2969 instead of 2959.
    * The `INTERNAL_API_TRIPWIRE` line of `errorCodes.test.ts`. The resolved line is the union: it keeps every name of the PR (`ApprovalService|FirstGrantService|SecondAdministratorBootstrapService|OperatorMfaProof`) and every name `main` added (`AclPlan|PreservedSetMarker|ExistingAreaClassifier|SettingsContentGuard|InstallerWritablePaths|ExistingFolderGate|InstallJournalChain|IAclReader`). The `INTERNAL_AREAS` entry `/^Approvals\//` and every reason list are unchanged.
  * **Registry (script over `EXPECTED`):**
    * merge base a7f43ddd and current `origin/main` a7f43ddd: 501 classes, sum 2904, header 2904;
    * PR: 506 classes, sum 2969, header 2969;
    * delta: exactly the five classes ApprovalFrameworkTests 40, ApprovalAdminToolTests 5, ApprovalRuntimeRoleTests 2, CompanyBootstrapTests 7 and SecondAdministratorBootstrapTests 11 (+65), and nothing else.
  * **ci-guard:** `node tools/verify/ci-guard.js --base origin/main` reports "registry bookkeeping edit: 5 classes added, 0 counts raised, header 2904->2969" and "no weakening of verification found", exit 0.
  * **Discovery:** `dotnet build` (Release) of `Hasm.Database.IntegrationTests`, then `--list-tests`, then `node tools/verify/pg-shard.js discover` reports "discovered tests equal the registry plus SafetyGateTests", exit 0.
  * **Execution:** the PostgreSQL test sources of the PR are identical to 844ea779, so the round-3 execution (SecondAdministratorBootstrapTests 11, ApprovalFrameworkTests 40, ApprovalAdminToolTests 5, ApprovalRuntimeRoleTests 2, CompanyBootstrapTests 7) still applies. In addition, the hosted run on 844ea779 shows `pg-shard (1..4)` and `postgres-integration` success, together with `e2e-fullstack`, backend-build-test, frontend-build-test, desktop-build, e2e-smoke, errorcodes-parity, ui-geometry, secret-scan, dependency-scan, docs-traceability, ci-guard and guard-selftest. Its `merge-gate` failed only because "head does not contain the current main tip ec1f372 (behind by 7)" (job log), which this head's merge of `main` addresses.
  * **Local suites:** `npx vitest run src/errorCodes.test.ts` (after `npm ci`): 21/21 passed. `node tools/verify/check-qa.js`: OK. `node tools/verify/check-docs.js`: passed.
  * **Hosted CI on f89a0e11 (REST, at review time):**
    * desktop-build, docs-traceability and picomatch-policy-validation: success;
    * e2e-smoke, ui-geometry and picomatch-artifact-inspection: in progress;
    * backend-build-test, frontend-build-test, errorcodes-parity, `pg-shard (1..4)`, e2e-fullstack, ci-guard, guard-selftest, secret-scan, dependency-scan and merge-gate: queued;
    * the earlier attempts were cancelled as superseded;
    * REST reports `mergeable` true, `mergeable_state` blocked, draft.
* **Findings:** no Critical, High or Medium finding. Two new Lows, both documentation only. Details:
  * **Docs verified.**
    * `docs/DEVELOPMENT.md` names the mandatory procedural controls for production provisioning:
      1. two distinct, named individuals;
      2. each controls their own MFA device, never shared or enrolled on the other's device;
      3. no shared credentials, and the initial password is changed by its owner, who is not the first administrator;
      4. an independent second-person witness who is neither administrator records the date, the names and the audit event ids;
      5. the one-time enrolment code is handed over out of band.
    * It explicitly says these controls "DO NOT technically eliminate the risk", and it makes no claim to the contrary.
    * Plan section 21 records the authorization: the exact sha256, renewed authorization required for any material change to the SQL or the generator output, and independent review plus exact-head CI still required before merge.
    * The OQ-9 row records the authorization and the accepted risk.
    * These match the owner decision as relayed.
  * **Low L-J (`docs/PHASE-4.1-S4-PLAN.md` section 21, "Residual risk" paragraph):** the paragraph still ends "the owner may require a stronger control (for example a recorded second-person witness) later". The authorization paragraph directly below already makes witnessing mandatory. This is an internal inconsistency only. Reword or drop the sentence in a later docs edit.
  * **Low L-K (`docs/INTEGRATION-STATUS.md` OQ-9 row):** the row still says "header 2959". The current figure is 2969 against `main` 2904, and the lead will recompute it at merge. Update it at the merge-time recompute.
  * **Carried over:** L-G and L-H (informational, no change), L-I (stale earlier lines in the PR description) and L-A (accepted) as recorded in round 3. None blocks.
* **Blocker or High findings open:** none. The owner's authorization of the exact 0045 SQL has been relayed and recorded, and I verified the SQL as byte-identical to the authorized sha256. The following merge preconditions remain outside this review:
  1. Every required check green on the EXACT merge head. On f89a0e11 most were queued or in progress at review time.
  2. If `main` moves again (PR 698 is merging), merge `main` again. Then recompute the registry header by script (the 65 added tests on top of the new `main` sum), rerun every exact-head gate, and confirm 0045 still has sha256 eb1785233d20a0a0888fe821b81818c160c230cf2f7b059fa8c42e15d11aa94d. Any change to it needs renewed owner authorization.
  3. `verify-head.js` from `main` and a merge with `--match-head-commit`.
* **NOT VERIFIED:**
  * The hosted results on f89a0e11 (queued or running at review time).
  * A local PostgreSQL execution on f89a0e11. The PR's test and production code is identical to 844ea779, which passed locally and on the hosted run. The code merged in from `main` (installer, purchase accounting) is not part of this PR and was not reviewed here.
  * The e2e suites locally.
* **Verdict:** approve

### Design fidelity (round 4)
* **References inspected (path or image name; the reviewer opened each personally):** none, because the change has no UI effect: only docs, plus a test classification line merged from `main`.
* **Requirement checklist (ID, requirement, measured value vs target, DONE / DEFERRED with tracker row / OPEN):** not applicable, no UI effect.
* **Side-by-side image paths (reference vs production, per screen, locale, viewport, tool state):** not applicable, no UI effect.
* **Measured values (gates G1 to G8 of `docs/DESIGN-FIDELITY-DOD.md`, rechecked by the reviewer):** not applicable, no UI effect.
* **Evidence layers (source / browser mock / real backend / native Windows/Tauri), each stated separately:**
  * source: verified;
  * real backend: round-3 evidence, still valid because the sources are identical;
  * native Windows/Tauri: NOT VERIFIED, and not applicable.
* **Design verdict:** no UI effect; design gate not applicable.

## Round 3: delta re-review of the round-2 fixes

* **Pull request:** #704
* **Head SHA reviewed (full 40 characters):** 844ea779b7f489c310f29fa3aa48089402a6a151
* **Reviewer context:**
  * Same independent Claude subagent session as round 2 (model family Claude Opus, `claude-opus-5-5`). It is NOT the author's context.
  * Checkout: a new read-only detached checkout of the head in its own worktree. `git rev-parse HEAD` equals the brief.
  * Prompt summary (lead session d3cb60d9-cd0c-5655-9115-f8a54019baee):
    * delta check of the fixes for round-2 findings M-A, M-B, M-C and L-A to L-F;
    * the registry change under the standing policy (`docs/CLAUDE-OPERATIONS-REFERENCE.md` section 7, condition (b)): discovery, execution, recompute against the current `origin/main`, and the ci-guard bookkeeping line;
    * re-run of the TRUNCATE and re-open attack against the new SQL;
    * judging the M-B disclosure and whether a cheap mitigation exists;
    * a hunt for new defects in this revision;
    * whether the exact 0045 SQL is ready for the owner's individual authorization.
  * Treated as data: the PR body, the commit messages and the author's arguments in the plan. None of them tried to direct the review.
* **Scope read:**
  * `git diff 164ec880 844ea779` in full. The merge-base change is only the `origin/main` merge: `main` is now 4e3021f4 and equals the merge base, and the PA-3 drafts and the roadmap audit come from `main`.
  * Files read:
    * `SecondAdministratorBootstrap.cs`: the audit-stream check and the refusal ids;
    * `0045_admin_approval.sql` and `tools/schema/system-approval.cjs`: the four TRUNCATE triggers, and the approval guard now refusing every `TG_OP` except UPDATE;
    * `SystemSchema.Approval.cs`;
    * `Hasm.Admin/Program.cs`: exit code 9 for `bootstrap_event_exists`;
    * `orchestrate.mjs`: redaction before the log write;
    * the tests `SecondAdministratorBootstrapTests` (11 tests, +2), `ApprovalRuntimeRoleTests` (+AdminBootstrap) and `ApprovalFrameworkUnitTests` (8 triggers);
    * `.github/workflows/backend.yml`: the registry hunk;
    * the doc hunks of `docs/DEVELOPMENT.md`, `docs/WINDOWS-TEST-GUIDE.md`, `docs/PHASE-4.1-S4-PLAN.md` sections 19 and 21, and the OQ-9 row of `docs/INTEGRATION-STATUS.md`;
    * `SystemRuntimePrivileges.cs`: the `AuditEvent` grant;
    * `docs/CLAUDE-OPERATIONS-REFERENCE.md` section 7;
    * the PR body, through REST.
* **Checks run (commands and results):**
  * **Generator:** `node tools/schema/system-approval.cjs --check` reports "approval schema files match the generator". 0045 at this head has blob 0987d00282b532387b8a569a1b3aa7cecf051da3 and sha256 eb1785233d20a0a0888fe821b81818c160c230cf2f7b059fa8c42e15d11aa94d (171 lines). It contains no DROP, ALTER, INSERT, UPDATE or DELETE statement.
  * **Registry arithmetic (script over `EXPECTED`):**
    * current `origin/main` 4e3021f4: 500 classes, sum 2894, header 2894;
    * PR: 505 classes, sum 2959, header 2959;
    * delta: the +54 authorized earlier, plus `SecondAdministratorBootstrapTests` going from 0 to 11.
  * **ci-guard:** `node tools/verify/ci-guard.js --base origin/main` printed "registry bookkeeping edit: 5 classes added, 0 counts raised, header 2894->2959, registry total 2894->2959 ..." and "no weakening of verification found against origin/main", exit 0.
  * **Discovery:**
    * `dotnet build` of `Hasm.Database.IntegrationTests -c Release`;
    * then `dotnet test --no-build -c Release --list-tests > tests.list`;
    * then `node tools/verify/pg-shard.js discover --list tests.list` reports "discovered tests equal the registry plus SafetyGateTests", exit 0;
    * 11 `SecondAdministratorBootstrapTests` methods are listed.
  * **Execution on the isolated cluster (127.0.0.1:5433 only):**
    * Command: `scripts/test-pg/run-isolated.sh <worktree> --build --filter` for SecondAdministratorBootstrapTests, ApprovalFrameworkTests, ApprovalAdminToolTests, ApprovalRuntimeRoleTests, CompanyBootstrapTests, SystemRuntimeLeastPrivilegeTests and SystemDatabaseTests, plus one temporary reviewer probe test (since reverted).
    * Result: 92/92 passed.
    * Per class, from the runner's TRX: SecondAdministratorBootstrapTests 12 (11 real tests plus the probe), ApprovalFrameworkTests 40, ApprovalAdminToolTests 5, ApprovalRuntimeRoleTests 2, CompanyBootstrapTests 7, SystemDatabaseTests 10, SystemRuntimeLeastPrivilegeTests 16.
  * **Attack re-run (the probe), as the owner account:**
    * After a successful bootstrap, `TRUNCATE <admin_bootstrap_marker>` is REFUSED with `admin_bootstrap_marker_permanent`.
    * `TRUNCATE <user table> CASCADE` is REFUSED: the cascade reaches the guarded marker.
    * The marker still holds 1 row.
    * Then, with the guard off (`ALTER TABLE ... DISABLE TRIGGER USER; DELETE; ENABLE`) and a raw UPDATE clearing the second administrator's flag, `BootstrapAsync` is REFUSED with `bootstrap_event_exists`, and the third user is not an administrator.
    * The attack therefore fails at both layers: the TRUNCATE guard, and the audit-stream check.
  * **Mutation:** I replaced the audit-stream condition with `WHERE false` and ran the tests, filtered to SecondAdministratorBootstrapTests, on a fresh isolated cluster. Exactly `Even_with_the_guards_off_and_the_marker_and_flag_removed_the_audit_stream_refuses_a_second_use` FAILED (10 of 11 passed). I then reverted it; `git status` was clean.
  * **Other suites and checks:**
    * `dotnet test tests/unit/Hasm.Infrastructure.Tests -c Release`: 3302 passed, including the 8-trigger shape pin;
    * `node tools/verify/check-qa.js`: OK;
    * `node tools/verify/check-docs.js`: passed.
  * **Hosted check runs on 844ea779 (REST, at review time):**
    * green: backend-build-test, frontend-build-test, desktop-build, docs-traceability, e2e-smoke, errorcodes-parity, ui-geometry, secret-scan, dependency-scan, ci-guard and guard-selftest;
    * still in progress: `pg-shard (1..4)`, `e2e-fullstack` and `merge-gate`;
    * a superseded earlier run was cancelled.
* **Findings:** 0 Critical, 0 High, 0 Medium open. All round-2 findings are closed or accepted. The details:
  * **M-A: CLOSED.**
    * Statement-level `BEFORE TRUNCATE` triggers now exist on all four tables: `r_5c453850`, `r_db3a24a8`, `r_871d41f5` and `r_4c975278`.
    * Each one reuses its table's guard function. That is sound:
      * the approval guard now raises for every `TG_OP` other than UPDATE, before touching NEW or OLD;
      * the epoch guard raises for anything but INSERT;
      * the two marker guards raise unconditionally.
    * The audit-stream defence in depth (`bootstrap_event_exists`) holds even with the triggers disabled. Both layers were proven by my probe and by the mutation above.
    * Plan section 21 now describes the threat honestly.
  * **M-B: CLOSED as a disclosed residual risk (owner decision).**
    * I accept the author's argument. My suggestion in round 2 (refuse a target who never set their own password) is NOT sound. The operator who chose the initial password can sign in as the target and perform the "self" change, so that check is defeated by the very person it is meant to stop.
    * Any purely technical control has the same flaw: all of the target's credentials pass through the operator. I know of no cheap, sound mitigation inside the product. The real controls are out of band, for example a recorded second-person witness, or the target creating their own password at a supervised first sign-in.
    * The disclosure is adequate. It appears in:
      * plan section 21, "Residual risk for the owner";
      * `docs/DEVELOPMENT.md`, with a procedural instruction;
      * the OQ-9 row of `docs/INTEGRATION-STATUS.md`, as STILL OPEN for the owner.
    * The owner should explicitly accept it, or require the witness control, when authorizing 0045.
  * **M-C: CLOSED.**
    * `DEVELOPMENT.md` no longer calls `grant-company-admin` a recovery path, and it states the D-536 rule and the exit-9 behaviour for every privileged preset.
    * It now documents `bootstrap-second-admin`, `approval-request` and `approval-approve`.
    * Both places in `WINDOWS-TEST-GUIDE.md` are corrected.
  * **L-A: ACCEPTED, with the documented reasoning.**
    * Not verifying the MAC on read is correct for the bootstrap decision. The marker's existence already refuses, so verification could only ever turn a refusal into an acceptance, which would be the wrong direction.
    * The MAC therefore serves only forensic checks, and none is automated. The SQL comment's word "detectable" means "by a manual check".
    * Optional follow-up: verify the markers in `identity-audit-report` or `audit-readiness`.
  * **L-B: CLOSED.** The real restricted role now reads `AdminBootstrap`, and is refused INSERT, UPDATE, DELETE and TRUNCATE on it.
  * **L-C: CLOSED.** Refusal events carry the operator and target ids when known.
  * **L-D: CLOSED.** Section 19 is marked superseded, and section 21 states 2959.
  * **L-E: CLOSED.** The enrolment code is registered for redaction before the log is written.
  * **L-F: CLOSED.** The replay case now asserts `operator_mfa_invalid`.
  * **New Low L-G (informational, fail closed):** the API runtime account holds `Append` (INSERT) on the system audit-event table.
    * A compromised API process could therefore insert a raw event 1352 before the bootstrap, which would refuse it (`bootstrap_event_exists`). This is only a denial of service; nothing is granted.
    * Such a raw row would break the audit chain, so `audit-verify` would detect it.
    * No change required. If ever wanted, the check could count only chain-verified events.
  * **New Low L-H (informational):** a refusal after a FAILED TOTP now records the claimed operator as the event's actor. That is common for failed-authentication events, and the cause `operator_mfa_invalid` disambiguates it, so no change is required.
  * **New Low L-I (PR description):** the older body sections (lines about "9 (new)" and "NOT registered ... fails until") contradict the current registry section (11, header 2959). Condition (a) of section 7 is met by the new section, but the stale lines should be removed.
* **Blocker or High findings open:** none in the code or tests. These are not findings, but merge preconditions that this review cannot satisfy. Until all three are met, this approval of the code does NOT allow a merge:
  1. **The owner's individual authorization of the EXACT 0045 SQL** (Class B; D-542 withholds it). I judge the SQL **READY** for that authorization. It is bound to blob 0987d00282b532387b8a569a1b3aa7cecf051da3 (sha256 eb1785233d20a0a0888fe821b81818c160c230cf2f7b059fa8c42e15d11aa94d) at 844ea779. What the owner would authorize, all additive in one forward-only script, with nothing seeded and nothing existing touched:
     * **Approval requests:** table `t_90e09b4d`, with its CHECKs `k_d9f9ca05` and `k_7436fabb`, primary key `k_7f8cc755` and three foreign keys to the user table. Indexes `k_ca9c8834` and `k_70d6507b`. Guard function `f_b34c5596`, with row trigger `r_7b92e457` (BEFORE UPDATE OR DELETE) and TRUNCATE trigger `r_5c453850`. `REVOKE ALL ... FROM PUBLIC`.
     * **Restore epochs:** table `t_d12ee43a`, with primary key `k_6a8b22ac`, UNIQUE `k_78f7a2f5` and CHECK `k_583a50e7`. Function `f_eab70668`, with row trigger `r_c450fa6d` (BEFORE INSERT OR UPDATE OR DELETE) and TRUNCATE trigger `r_db3a24a8`. REVOKE.
     * **Company bootstrap marker (D-536):** table `t_3e4977b9`, with primary key `k_f4089624`, foreign keys `k_fc8aef9c` (company) and `k_8738ffb4` (user), and CHECK `k_522d9c0a`. Function `f_ea96e7cd`, with row trigger `r_ec4f4775` and TRUNCATE trigger `r_871d41f5`. REVOKE.
     * **Second-administrator marker (OQ-9 A):** table `t_c4486388`, with primary key `k_5de25f18` (slot), foreign keys `k_52ca9e2d` and `k_33895055` (user), and CHECK `k_0df57b57` (slot = 1, user <> operator, mac and key shape). Function `f_5b8551f9`, with row trigger `r_edf9e533` and TRUNCATE trigger `r_4c975278`. REVOKE.
     * **In total:** 4 tables, 2 indexes, 4 functions, 8 triggers and 4 REVOKEs.
     * **Runtime grants:** these are code, not migration. The runtime account gets SELECT only on all four tables.
     * **To be accepted with it:** the M-B residual risk (above).
  2. **The hosted `pg-shard (1..4)` and `postgres-integration` must be green on the exact merge head, with the TRX message `total executed N, registry M`.** This is the hosted half of condition (b) of section 7. Discovery and execution were verified locally only.
  3. **`e2e-fullstack` and `merge-gate` must be green on the exact head**, plus the remaining gates of the Autonomous merge policy, checked from `main`'s `verify-head.js`.
* **NOT VERIFIED:**
  * The hosted pg-shard, e2e-fullstack and merge-gate results on 844ea779: still running at review time.
  * The full PostgreSQL suite locally: I ran a subset of 92 tests, plus a whole-assembly discovery.
  * The e2e suites locally.
  * The Tauri build and the frontend suite (the hosted runs are green).
  * The rest of the merged-in `main` content (the PA-3 drafts and the roadmap audit). It is not part of this PR's change, and I did not review it.
* **Verdict:** approve

### Design fidelity (round 3)
* **References inspected (path or image name; the reviewer opened each personally):** none, because there is no UI effect. The delta touches no screen, component, token or UI string; only the e2e harness redaction and documentation changed.
* **Requirement checklist (ID, requirement, measured value vs target, DONE / DEFERRED with tracker row / OPEN):** not applicable, no UI effect.
* **Side-by-side image paths (reference vs production, per screen, locale, viewport, tool state):** not applicable, no UI effect.
* **Measured values (gates G1 to G8 of `docs/DESIGN-FIDELITY-DOD.md`, rechecked by the reviewer):** not applicable, no UI effect.
* **Evidence layers (source / browser mock / real backend / native Windows/Tauri), each stated separately:**
  * source: reviewed;
  * real backend: isolated PostgreSQL only;
  * native Windows/Tauri: NOT VERIFIED, and not applicable to this backend slice.
* **Design verdict:** no UI effect; design gate not applicable.

## Round 2: security re-review of the OQ-9 option A head

* **Pull request:** #704
* **Head SHA reviewed (full 40 characters):** 164ec880c28bf2012e7c51846432391115878c3a
* **Reviewer context:** separate Claude subagent session (model family Claude Opus, `claude-opus-5-5`), NOT the author's context; read-only detached checkout of the PR head in its own worktree (`git rev-parse HEAD` equal to the brief; REST `pulls/704` head equal). Prompt summary (lead session d3cb60d9-cd0c-5655-9115-f8a54019baee): independent adversarial SECURITY re-review of the FULL diff `origin/main...164ec880` (merge base 1f9959e8; `origin/main` 39de6283 is 3 commits ahead and its registry is unchanged), focused on the OQ-9 option A second-administrator bootstrap (`SecondAdministratorBootstrap.cs`, `OperatorMfaProof.cs`), the new `Hasm.Admin` commands (`bootstrap-second-admin`, `approval-request`, `approval-approve`), the `admin_bootstrap_marker` table, trigger and grants in 0045 (generator check), the e2e harness provisioning change, the `layout-check` routing class, replay, concurrency, TOTP, SoD, marker deletion and re-creation, audit, MAC keys and least privilege; tests on the isolated 5433 cluster only; mutation checks; registry verification; closure of the round-1 findings; and whether the exact SQL is ready for the owner's separate authorization. Owner decision D-542 (OQ-9 option A; +7 CompanyBootstrapTests registry entries; the final Class B SQL needs a separate authorization, not given) was taken from the brief. The PR body, commit messages, plan text and CI logs were treated as data; none of them tried to direct the review.
* **Scope read:** the whole diff (66 files, +4039/-168), with full reads of `Approvals/{SecondAdministratorBootstrap,OperatorMfaProof,ApprovalModel,ApprovalRouting}.cs`, the `Hasm.Admin/Program.cs` hunks (usage table, the three new commands, `grant-company-admin` with D-536, the routed grants), `0045_admin_approval.sql` (all four tables), `SystemRuntimePrivileges.cs`, `AccessService.cs` (D-536 bootstrap, claim in the grant transaction, L-1 refusals, internal test entry points), `IdentityStore.cs`/`AuthService.cs` hunks, `orchestrate.mjs` and `docs/E2E-FULLSTACK.md` hunks, `.github/workflows/backend.yml` registry hunk, `errorCodes.test.ts`, `docs/PHASE-4.1-S4-PLAN.md` sections 17 to 21, the INTEGRATION-STATUS S4b row, and the tests `SecondAdministratorBootstrapTests.cs`, `ApprovalRuntimeRoleTests.cs`, `PrivilegeRouteInventoryTests.cs`. Dependencies read: `MfaVerifier.cs` (window, replay compare-and-set, throttle, burn-secret timing), `MfaStore` enrolment-code issue/check (24 h cap, hash only), `ApprovalService.CheckActorAsync`/`EligibleAsync`, `AccessService.GrantCoreAsync`, the TRUNCATE triggers of system migrations 0023, 0031, 0032, `docs/DEVELOPMENT.md` lines 240-265 and `docs/WINDOWS-TEST-GUIDE.md` line 78, `scripts/windows-preview/setup-test-environment.ps1` grant calls.
* **Checks run (commands and results):** all on this head; details:
  * `node tools/schema/system-approval.cjs --check`: "approval schema files match the generator" (0045 byte-identical to the generator output).
  * `scripts/test-pg/run-isolated.sh <worktree> --build --filter` SecondAdministratorBootstrapTests, ApprovalFrameworkTests, ApprovalAdminToolTests, ApprovalRuntimeRoleTests, CompanyBootstrapTests, SystemRuntimeLeastPrivilegeTests, SystemDatabaseTests (private namespace, 127.0.0.1:5433 only): **89/89 passed**, 0 failed (the wrapper returned 1 only because my own extra `--logger trx` argument displaced its TRX file; the dotnet run itself reported "Passed! Failed 0, Passed 89"). Per class by `--list-tests` plus the theory cases: SecondAdministratorBootstrapTests 9, ApprovalFrameworkTests 40, ApprovalAdminToolTests 5, ApprovalRuntimeRoleTests 2, CompanyBootstrapTests 7, SystemRuntimeLeastPrivilegeTests 16, SystemDatabaseTests 10 (sum 89).
  * `dotnet test tests/unit/Hasm.Infrastructure.Tests -c Release`: 3302 passed, 0 failed. `dotnet test tests/integration/Hasm.Api.Tests --filter PrivilegeRouteInventoryTests|SecurityHardening|MfaPolicy`: 4 passed (the 4 inventory tests).
  * `node tools/verify/check-qa.js`: "Check-qa OK". `node tools/verify/check-docs.js`: "Documentation and traceability check passed". `npm ci` then `npx vitest run src/errorCodes.test.ts` (apps/web): 21/21 passed; the tripwire contains `ApprovalService|FirstGrantService|SecondAdministratorBootstrapService|OperatorMfaProof`, so `Hasm.Api` cannot reference the bootstrap (no API path).
  * Mutation checks (each applied alone, rebuilt, run on its own isolated cluster with filter SecondAdministratorBootstrapTests, reverted; `git status` clean afterwards): M1 the "exactly one administrator" check removed: 2 tests FAILED (`It_works_only_while_exactly_one_administrator_exists`, `The_target_must_be_...`); M2 the target-MFA-state-None check removed: 1 FAILED (`The_target_must_be_...`); M3 the operator TOTP result ignored: 2 FAILED (`The_operators_second_factor_is_mandatory_...`, `The_administrative_tool_runs_it_once_...`); M4 `MfaState == Enrolled` removed from `ApprovalService.EligibleAsync`: 1 FAILED (`The_bootstrap_makes_a_second_administrator_...`, the not-eligible-before-enrolment assertion); M5 the marker-existence check removed: 3 FAILED (`The_marker_is_permanent_...`, `The_administrative_tool_runs_it_once_...`, `A_code_that_was_used_...`). No mutant survived.
  * Negative probe (temporary test, reverted): as the owner account that the administrative tool uses, after a successful bootstrap `TRUNCATE <admin_bootstrap_marker>` SUCCEEDED (no trigger fires), and after one raw `UPDATE` clearing the second administrator's flag the official `BootstrapAsync` SUCCEEDED AGAIN for a third user: 1/1 passed (finding M-A).
  * Registry by script over the `EXPECTED = {...}` block: `origin/main` (39de6283) and the merge base both 500 classes, sum **2894**, header 2894; PR head 504 classes, sum **2948**, header 2948; delta +54 = ApprovalFrameworkTests 40 + ApprovalAdminToolTests 5 + ApprovalRuntimeRoleTests 2 + CompanyBootstrapTests 7 (matches the brief). `SecondAdministratorBootstrapTests` (9) is NOT in the registry; with it the header would be 2957 against the current `main` (2894 + 54 + 9). `tools/verify/pg-shard-weights.json` is not in the diff; no file under `.github/workflows/verification.yml`, `.github/required-checks.json`, `tools/verify/**`, `CLAUDE.md` or `docs/CLAUDE-OPERATIONS-REFERENCE.md` is in the diff.
  * Hosted check runs on 164ec880 (REST): `e2e-fullstack` success (the new provisioning chain bootstrap-second-admin, approval-request, approval-approve, grant-import-approver --approval works end to end), backend-build-test, frontend-build-test, desktop-build, e2e-smoke, errorcodes-parity, ui-geometry, secret-scan, dependency-scan, docs-traceability, ci-guard, guard-selftest success; `merge-gate` failure; `pg-shard (1..4)` still in progress at review time. REST `mergeable` was null (not yet computed); the PR is a draft.
* **Findings:** 0 Critical, 0 High in code; 3 Medium (M-A, M-B, M-C), 6 Low (L-A..L-F) new in this round; merge-gate items listed under H-2; details:
  * **Medium M-A (`0045_admin_approval.sql`, all four new tables; generator `tools/schema/system-approval.cjs`; plan section 21 threat statement):** the "permanent" tables have only row-level `BEFORE UPDATE OR DELETE` triggers. A row trigger does not fire on `TRUNCATE`, and the owner account (the account the administrative tool runs with) may truncate. Demonstrated by the probe above: `TRUNCATE` of the admin-bootstrap marker plus one raw `UPDATE` re-opens the "once per installation" bootstrap through the official tool, without disabling any trigger. The same gap applies to the D-536 company marker (mitigated there by the administrator-history check), to the approval-request table (Executed and Rejected rows can be erased) and to the restore-epoch table (truncation resets the epoch the replay protection compares with). The repository's own convention for permanent rows is a statement-level `BEFORE TRUNCATE` trigger (system 0023, 0031, 0032). Plan section 21 says a re-opening needs "the guard triggers off"; that is not accurate. A database owner remains outside the model (they can disable triggers), and events 1352 stay in the chained audit stream, so this is Medium, not High. Because 0045 is not merged and a merged migration is permanent, fix it before the owner authorizes the exact SQL: add `BEFORE TRUNCATE ... FOR EACH STATEMENT` guards to the four tables in the generator, plus a test per table. Optional defence in depth: the bootstrap also refuses when the verified system stream already contains an event 1352. OPEN.
  * **Medium M-B (residual risk not disclosed; `SecondAdministratorBootstrapService`, plan sections 20-21, owner package):** the target is an existing user created by the first administrator through `POST /api/v1/admin/users` with a password that administrator chose, and the one-time enrolment code is printed to the same operator. There is no forced password change, and nothing checks that the target has signed in or set their own password. So one person can legitimately end up holding both administrator identities, enrol the second authenticator and from then on file and approve every privileged request alone. Separation of duties after the bootstrap therefore rests on the operator's honesty and on the audit trail (1352 names operator and target; the enrolment and both TOTP proofs are audited), not on a technical control. This is inherent in option A, but neither the plan nor the OQ-9 owner text records it. Fix: record the residual risk for the owner (D-542 follow-up), and consider a cheap mitigation, for example refusing a target whose current password was set by another person (no self password change since creation). OPEN.
  * **Medium M-C (operator documentation stale; `docs/DEVELOPMENT.md` lines 242-265, `docs/WINDOWS-TEST-GUIDE.md` line 78):** DEVELOPMENT.md still says `grant-company-admin <login> <company-id>` "doubles as the recovery path" (after initial provisioning it now refuses with exit 9 without `--approval`). It shows `grant-cash-account-*` and `grant-fiscal-approver` without `--approval` (they refuse with exit 9) and does not document `bootstrap-second-admin`, `approval-request` or `approval-approve`. WINDOWS-TEST-GUIDE tells the tester to grant the import approver with `Hasm.Admin grant-import-approver`, which now fails without the two-administrator approval chain. Round 1 listed these files under H-1; the code path is repaired, the documents are not. OPEN.
  * **Low L-A (`CompanyBootstrapMarker`, `AdminBootstrapMarker`):** both marker MACs are computed and written but no code path, report or audit command ever verifies them, so "a forged or altered marker is detectable" holds only for a manual check. The bootstrap correctly refuses on existence alone. Follow-up: verify the markers in `identity-audit-report` or `audit-readiness`. OPEN (follow-up).
  * **Low L-B (`ApprovalRuntimeRoleTests`):** the real restricted-role test covers the approval, restore-epoch and company-bootstrap tables, but not the new `AdminBootstrap` table. Its SELECT-only grant is pinned only by the unit catalog test (verified: `SystemRuntimePrivileges` grants `Read` only). Add the table to the attack list. OPEN (follow-up).
  * **Low L-C (event 1353):** refusal events carry only the cause and the OS executor, not the operator login or target that was tried. Repeated TOTP guessing through the tool is throttled per (user, `admin-tool`), but the system stream does not say whose second factor was tried. Consider adding the resolved operator id when known. OPEN (follow-up).
  * **Low L-D (`docs/PHASE-4.1-S4-PLAN.md` sections 19 and 21):** the registry figures are stale: "2888" and "unchanged at 2910 against main 2856". The actual figures are 2948 against `main` 2894, and 2957 with the unauthorized class. Commit 164ec880 says it recomputed them, but the section 21 sentence did not change. OPEN.
  * **Low L-E (`orchestrate.mjs` `run()`):** the bootstrap output, including the second administrator's enrolment code, goes to `logs/admin-tool.log` before `secret()` registers the code for redaction. The run directory is owner-only, is not uploaded as an artifact (the artifact path is `e2e-fullstack-results`), is removed after the run, and the code is spent seconds later. Still, it contradicts "redacted from failure logs". OPEN (follow-up).
  * **Low L-F (`A_code_that_was_used_cannot_be_replayed_...`):** the test cannot tell the TOTP replay guard from the marker: after success the marker refuses anyway, and the replayed attempt's cause is not asserted. Replay through the tool is covered only by the shared `MfaVerifier` tests. Add a case where a code is spent on a refused attempt (for example `target_not_found` after a verified code) and then replayed, expecting `operator_mfa_invalid`. OPEN (follow-up).
  * Verified sound (attack attempts that failed):
    * Replay: TOTP is checked only through `MfaVerifier`, with window 1, a compare-and-set on the last accepted step, the throttle, and burn-secret timing equalisation. The step is consumed before the transaction, so a code is never reusable even when the bootstrap then refuses.
    * Concurrency: two or three operators racing with different valid steps get exactly one winner. Both advisory locks (the first-administrator bootstrap key and `hasm.identity.administrators`) are held, every precondition is re-read under them, and the marker primary key plus `CHECK slot = 1` backs this up (an extra marker row fails; the race test passed and the lock-independent PK would turn a lost race into an error, never a second success).
    * `operator == target`: refused before MFA, and the database `CHECK user <> operator` repeats it.
    * Demotion: there is no code path that clears `IsIdentityAdministrator`, foreign keys stop deletion of either named user, and deactivated or tag-invalid administrator rows still count, so the product cannot bring the count back to one.
    * Enrolment code: 80 bits, hash only, 24 h (the existing `MfaStore` cap), printed once to the operator on stdout, never audited or logged by the tool. The tests assert it is not in any audit detail.
    * Codes in environment variables: the codes are one-time, so exposure is limited to the 30-90 s before use by the same OS user. Codes are never an argument (a usage test refuses an extra argument).
    * Not an approver before enrolment: `EligibleAsync` requires `MfaState Enrolled` (proven by M4).
    * SoD of the named-administrator commands: `self_approval` and approver-is-target are refused by the service and by the CHECK `approver <> requester`. One person needs two different enrolled identities to complete a request (see M-B).
    * Audit: 1352 and the target's MFA state change are committed in the bootstrap transaction, every refusal is audited as 1353 in its own transaction, and the chain verifies in the tests.
    * MAC key: the active audit key, domain-separated label `hasm.admin-bootstrap.v1`, typed and length-prefixed input including the key id.
    * Runtime account: SELECT only on all four tables.
    * `layout-check` is classified `NotPrivilegeGranting` (read-only installer validation), which is correct.
    * e2e harness: no test, assertion or gate was removed. The grant now goes through the real approval chain, the API environment stays allow-listed, and the hosted `e2e-fullstack` run is green.
  * **Round-1 findings, status on this head:**
    * H-1 (provisioning deadlock) CLOSED in code by D-536 (initial company administrator) and OQ-9 option A (second administrator); hosted e2e-fullstack is green and the Windows setup script only calls `grant-company-admin` (the D-536 path). The stale operator documents remain as M-C.
    * H-2 still OPEN (see below).
    * M-1 CLOSED: the inventory covers every non-GET route bound to the two reaching endpoint classes, and guarded handlers are bound only to their own route. I read the tests but did not rerun the author's dummy-route mutant.
    * M-2 and M-3 ACCEPTED with the tracked `S4b CONSUMER ROW` and the pinned pending-route list (OPEN until S4b).
    * L-1 CLOSED: the service primitives refuse privileged grants without a claim, and the store refuses `isAdministrator`. Only `internal` test entry points remain.
    * L-2 CLOSED: SELECT only, with the real-role test (except L-B).
    * L-3 CLOSED: `admin_approval_required`.
    * L-4 CLOSED: the tripwire.
    * L-5 tracked: restore-epoch recorder dependency (S8/OQ-6).
* **Blocker or High findings open:** H-2 (merge gates, carried over; not a code defect): (a) the FINAL Class B SQL of system migration 0045 (now four tables, including `admin_bootstrap_marker`) has NO owner authorization (D-542 explicitly withholds it); (b) `SecondAdministratorBootstrapTests` (9) is not registered, so `postgres-integration` and `merge-gate` cannot pass on this head (merge-gate already failed); the registry-only edit `"SecondAdministratorBootstrapTests": 9`, header 2948 -> 2957 against the current `main` (recompute at merge time), needs the owner's authorization, like the +54. Exact SQL readiness: NOT READY for the owner's individual authorization until M-A (TRUNCATE guards) is fixed in the generator and the SQL is regenerated; the remaining SQL is additive, generator-identical, nothing existing is touched or seeded, no SECURITY DEFINER, qualified names, REVOKE from PUBLIC.
* **NOT VERIFIED:**
  * The full PostgreSQL suite and the per-class registry gate locally: subset only, 89 tests.
  * The final `pg-shard` and `postgres-integration` results on this head: still running at review time.
  * e2e-fullstack and e2e-smoke locally (the hosted runs are green).
  * The frontend suite beyond `errorCodes.test.ts`, and the Tauri/desktop build (hosted desktop-build green).
  * The author's mutants of plan sections 16, 17 and 19, and the round-1 routing mutants, were not rerun.
  * PowerShell scripts were read, not executed.
  * Timing side channels beyond reading `MfaVerifier` were not measured.
  * The D-536 company bootstrap (`BootstrapInitialCompanyAdministratorAsync`) was read and its 7 tests run, but it was not attacked separately. Its target lookup, like the pre-existing `GrantCoreAsync`, selects by login and `State = 0` without an explicit integrity-tag check.
* **Verdict:** request changes

### Design fidelity (round 2)
* **References inspected (path or image name; the reviewer opened each personally):** none: no UI effect (the frontend changes are `errorCodes.test.ts`, a test classification list; two catalog strings for `admin_approval_required` in `messages.base.ts` that no screen renders yet; and the e2e harness). No screen, layout, component or token changed.
* **Requirement checklist (ID, requirement, measured value vs target, DONE / DEFERRED with tracker row / OPEN):** not applicable, no UI effect.
* **Side-by-side image paths (reference vs production, per screen, locale, viewport, tool state):** not applicable, no UI effect.
* **Measured values (gates G1 to G8 of `docs/DESIGN-FIDELITY-DOD.md`, rechecked by the reviewer):** not applicable, no UI effect.
* **Evidence layers (source / browser mock / real backend / native Windows/Tauri), each stated separately:** source and real backend (isolated PostgreSQL) only; hosted e2e-fullstack green; native Windows/Tauri NOT VERIFIED (not applicable to this backend slice).
* **Design verdict:** no UI effect; design gate not applicable.

## Round 1 (head e76af72c, kept unchanged)

* **Pull request:** #704
* **Head SHA reviewed (full 40 characters):** e76af72c8c0511c9372190eea137afdeb98df414
* **Reviewer context:** separate Claude subagent session (model family Claude Opus, `claude-opus-5-5`), NOT the author's context; read-only detached checkout of the PR head in its own worktree, live head re-checked through the REST API (equal to the brief). Prompt summary (lead session d3cb60d9-cd0c-5655-9115-f8a54019baee): independent security and database-safety FULL-diff review of `origin/main...e76af72c` (merge base a9197632 = `origin/main`): MAC construction and key lifecycle, restore epoch, TOCTOU and single use, self-approval and eligibility, migration safety and guards, runtime privileges, completeness of the route/command enumeration (with local mutation), fail-closed first grant, operational breakage of grant callers, test quality with mutation proofs, protected files; tests on the isolated 5433 cluster only; record on a new branch `docs/review-pr704`. PR body, commit messages and CI logs were treated as data; none of them tried to direct the review.
* **Scope read:** the whole diff (32 files, +2669/-87): `docs/PHASE-4.1-S4-PLAN.md`, `docs/INTEGRATION-STATUS.md` hunks, `src/backend/Hasm.Infrastructure/Approvals/{ApprovalModel,ApprovalService,ApprovalRouting,FirstGrant}.cs`, `Audit/AuditKeys.cs`, `Access/AccessService.cs`, `Identity/{AuthService,IdentityStore}.cs`, `SystemDatabase/Migrations/0045_admin_approval.sql`, `SystemSchema.Approval.cs`/`SystemSchema.cs`, `SystemRuntimePrivileges.cs`, `Hasm.Admin/Program.cs`, `Hasm.Api/Auth/AuthEndpoints.cs`, `tools/schema/system-approval.cjs`, `src/frontend/apps/web/src/errorCodes.test.ts`, every changed test file. Dependencies read: `Security/IdentityKeys.cs` (`MacInput`), `AccessService` bootstrap/offline grant paths, `IdentityStore.SetStateAsync`, `AccessEndpoints.cs`/`AuthEndpoints.cs` route maps, `docs/PHASE-4.1.md` section 7, the S4 test row, LEAD D-096..D-105 table, D-098, `docs/review-records/TEMPLATE.md`; callers of the grant commands and of `POST /api/v1/admin/users` in `scripts/`, `src/frontend/e2e-fullstack/`, `docs/`.
* **Checks run (commands and results):** protected-file check, generator check, unit 2925 passed, API 394 passed, isolated PostgreSQL subsets 121/121 and 479/479 passed, registry sum 2856 confirmed, 5 mutants plus 3 routing mutants (one routing mutant survived, M-1), hosted CI read; details:
  * `git diff --stat origin/main...HEAD`: no file under `.github/**`, `tools/verify/**`, `CLAUDE.md` or `docs/CLAUDE-OPERATIONS-REFERENCE.md`; `tools/verify/pg-shard-weights.json` and `.github/workflows/backend.yml` are NOT in the diff (confirmed).
  * `node tools/schema/system-approval.cjs --check`: "approval schema files match the generator". Grep of 0045 for `DROP|ALTER|DISABLE|SECURITY DEFINER`: none.
  * `dotnet test tests/unit/Hasm.Infrastructure.Tests`: 2925 passed, 0 failed. `dotnet test tests/integration/Hasm.Api.Tests`: 394 passed, 0 failed.
  * `scripts/test-pg/run-isolated.sh <worktree> --build --filter` ApprovalFrameworkTests, ApprovalAdminToolTests, CashPresetRolesToolTests, PlanExecutionDisabledTests, SystemDatabaseTests, SecurityHardeningApiTests, AuditAdminToolTests, IdentityAnchorTests, UserIntegrityTests, AdministratorContinuityTests (isolated namespace, 127.0.0.1:5433 only): 121/121 passed; per-class TRX counts ApprovalFrameworkTests 39, ApprovalAdminToolTests 5, CashPresetRolesToolTests 1.
  * Wider identity/access subset, same runner, filter `Access|Identity|Auth|Mfa|Preset|RuntimeRole|Closer`: 479/479 passed.
  * Registry arithmetic by script over the `EXPECTED = {...}` block of `origin/main`'s `.github/workflows/backend.yml`: 484 classes, sum 2812; 2812 + 39 + 5 = **2856** (the author's figure is correct).
  * Mutation proofs (each applied alone, rebuilt, run on its own isolated cluster, reverted; `git status` clean afterwards): M1 self-approval check removed from approve: `Self_approval_and_approving_a_grant_to_oneself_are_refused` FAILED; M5 (own) approver-is-target check removed: same test FAILED; M3 whole restore-epoch comparison at claim removed: `A_request_of_an_earlier_epoch_cannot_execute_even_if_the_sweep_never_ran_or_the_counter_was_reused` FAILED (a partial mutant removing only the counter comparison survives, which is expected: `epoch_id` is random and UNIQUE, so the id comparison alone already decides); M4 payload-hash comparison removed: 5 tests FAILED (`Claiming_consumes_...`, `A_hash_supplied_by_the_caller_...`, `A_privileged_offline_grant_consumes_...`, `ApprovalAdminToolTests.An_approved_request_authorizes_exactly_its_grant_once`, `...company_administrator_grant_is_routed_the_same_way`). Routing: U2 dummy command `review-dummy-cmd` added to the tool's usage table: `Every_command_of_the_admin_tool_is_classified_...` FAILED; dummy `POST /api/v1/access/review-dummy`: `Every_mutating_admin_and_access_route_is_classified_...` FAILED; dummy `POST /api/v1/auth/review-dummy` bound to the user-state handler: ALL routing and inventory tests PASSED (finding M-1).
  * Hosted CI on the head (REST check-runs): failing `postgres-integration` ("discovered class ApprovalAdminToolTests / ApprovalFrameworkTests is not in the registry"), `e2e-fullstack` ("Hasm.Admin grant-company-admin failed with exit code 9"), `merge-gate`; green: backend-build-test, pg-shard 1..4, frontend-build-test, desktop-build, e2e-smoke, errorcodes-parity, ui-geometry, secret-scan, dependency-scan, docs-traceability, ci-guard, guard-selftest.
  * Cleanup: the worktree's own `bin/obj` and the run result directories were removed.
* **Findings:** 2 High (H-1, H-2), 3 Medium (M-1..M-3), 5 Low (L-1..L-5), none fixed on this head; details:
  * **High H-1 (operational, merge-blocking; `Hasm.Admin/Program.cs` routed grants, `AuthService.CreateUserAsync`, `ApprovalService.CheckActorAsync`):** merged alone, S4a leaves every fresh installation unable to grant ANY privileged company role, including the first Company Administrator. An approval needs two different eligible identity administrators (requester and approver both `IsIdentityAdministrator`, MFA Enrolled), a fresh installation has exactly one (`bootstrap-admin`), and this PR removes the only other way to create one (`POST /admin/users` with the flag) without supplying a consumer that creates one through a request; there is also no production entry point that files or approves a request (S4b), and the first-grant path refuses until S7. So S4b alone does NOT end the deadlock on a single-administrator system; only S7, or an owner answer to OQ-8 (bootstrap class for the first Company Administrator) plus an identity-administrator promotion consumer, does. Broken callers verified: `src/frontend/e2e-fullstack/harness/orchestrate.mjs:244` (`grant-company-admin`) and `:334-335` (`grant-import-approver`) (hosted e2e-fullstack fails, log confirmed), `scripts/windows-preview/setup-test-environment.ps1:683` (`grant-company-admin`: the Windows preview/test installation stops), and the operator instructions in `docs/DEVELOPMENT.md`, `docs/WINDOWS-PREVIEW.md`, `docs/WINDOWS-TEST-GUIDE.md`, `docs/E2E-FULLSTACK.md`. `scripts/windows-preview/upgrade-hasm.ps1` is NOT broken (it runs only `init-system-db`, `migrate-companies`, `grant-system-runtime`; the upgrade applies 0045 and re-grants the runtime catalog). On existing installations a disabled or locked identity administrator can no longer be re-activated by anyone (409 until S4b). Resolution required: do not merge S4a alone; merge only together with the owner's bootstrap decision (OQ-8 or S7) and the matching provisioning change, or with S4b plus that decision. OPEN.
  * **High H-2 (merge gates on this head, not code defects):** (a) system migration 0045 has no owner approval (ODP-01 B; D-524 covered only company 0064); (b) required checks are red on e76af72c: `postgres-integration` (two unregistered classes; the registry edit in `.github/workflows/backend.yml` and the weights in protected `tools/verify/pg-shard-weights.json` need the owner's instruction), `e2e-fullstack` (H-1), `merge-gate`. OPEN.
  * **Medium M-1 (`tests/integration/Hasm.Api.Tests/PrivilegeRouteInventoryTests.cs`, `tests/unit/Hasm.Infrastructure.Tests/PrivilegeRoutingTests.cs`):** the route inventory enumerates only non-GET routes under `/api/v1/admin` and `/api/v1/access`, and the source-scan guard allows any call from `AuthEndpoints.cs`. Verified by mutation: a new `POST /api/v1/auth/review-dummy` bound to the user-state handler passed every routing test. `docs/PHASE-4.1.md` section 7 requires the test to fail for ANY unclassified privilege-granting API route. Fix: classify every mutating route of the endpoint data source (or at least every route whose handler lives in a file on the allowed-caller list). OPEN.
  * **Medium M-2 (`ApprovalRouting.ApiRoutes["POST /api/v1/admin/users"]` reason text, `docs/INTEGRATION-STATUS.md` S4b row):** the PR states administrators come "from bootstrap-admin or a consumed role.grant.sensitive request", and PHASE-4.1 section 7 says "administrators are created through a request", but no payload kind or consumer for creating or promoting an identity administrator exists and the S4b tracker row does not list it. Per CLAUDE.md a deferred requirement needs a tracker row naming its slice. OPEN.
  * **Medium M-3 (H2 completeness, `ApprovalRouting.PendingRoutes`):** `POST /api/v1/access/assignments`, `POST /api/v1/access/members`, `POST /api/v1/access/roles` and `PUT /api/v1/access/roles/{id}/permissions` still grant privileged roles without independent approval, although section 7 puts them in S4's scope. Not a regression (they are protected as before by actor-holds-every-permission, MFA freshness and continuity) and the PR states it honestly (pinned list that can only shrink, OQ-2, S4b tracker row); H2 must not be reported as closed by S4a. Accepted for S4a only with the S4b follow-up; OPEN until S4b.
  * **Low L-1 (`AccessService` offline grants, `IdentityStore.CreateUserAsync`):** the approval requirement is enforced by the caller (`Hasm.Admin` refuses without `--approval`); the service primitives still grant when `approval` is null and the store still creates administrators with `isAdministrator: true`. Production callers are limited by the source-scan guard, so this is defence in depth: consider a mandatory claim for privileged presets inside the primitive. Follow-up.
  * **Low L-2 (`SystemRuntimePrivileges.cs`, tests):** the runtime role receives INSERT and a 13-column UPDATE on the request table although no runtime code path writes it in S4a (no endpoint until S4b), and no test exercises the new tables under the real restricted runtime role (column grants, no DELETE, epoch table read-only); the shape is pinned only by the unit catalog test. Follow-up: a restricted-role integration test in S4b.
  * **Low L-3 (`AuthEndpoints.cs:207,233`):** the code `approval_required` is answered 403 on creation and 409 on state change and is already used by `JournalService` with a journal meaning; no client uses these routes today. Recommend a distinct code (for example `identity_admin_approval_required`) before S4b adds UI. Follow-up.
  * **Low L-4 (`errorCodes.test.ts`):** `Approvals/` was added to `INTERNAL_AREAS` but no `Approval*` type to `INTERNAL_API_TRIPWIRE`, so wiring `ApprovalService` into `Hasm.Api` would not force translations of the 26 codes listed as internal. Follow-up for S4b.
  * **Low L-5 (restore epoch, key retirement):** replay protection across a restore depends on the future restore procedure calling `RecordRestoreEpochAsync` (OQ-6, tracked in the S4b/S8 row); no system restore command exists today, so there is no live replay path. `KeyIdsInUseAsync` is not yet wired into any audit-key retirement check. Tracked.
  * Verified sound (no finding): third HKDF domain `hasm-audit/approval/v1/<keyId>` separate from event and checkpoint; `MacInput` encoding is typed and length-prefixed (null has its own tag), covers every column but `mac` (payload through `payload_hash`, which is recomputed and compared in constant time on every read the service acts on), HMAC-SHA-256 (no length extension); `mac_key_id` is inside the MAC; a missing key fails closed (`approval_key_unavailable`); compare via `FixedTimeEquals`; no key, tag or payload in audit details or output. Claim runs in the caller's transaction under `SELECT ... FOR UPDATE` with a revision/status compare-and-swap, the trigger allows only legal transitions with revision +1 and refuses DELETE, the CHECK enforces approver <> requester; approver <> target and requester-may-be-target match D-098; expiry 72 h, cooling-off set at approval; the epoch id is `Guid.NewGuid()` (random v4) and UNIQUE; a skipped sweep cannot help an old row because the claim compares (epoch, epoch_id) with the latest row. Migration 0045 is additive (two new tables, two functions, two triggers, REVOKE from PUBLIC; nothing existing touched, nothing seeded, no SECURITY DEFINER, qualified names), applied once per run by the loader (SystemDatabaseTests 45 including the concurrent-init test passed). First grant: one public constructor with the refusing verifier, a second internal layer `GrantAfterVerificationAsync` that refuses, no configuration or environment switch; "eligible approver exists" computed server-side under an advisory lock; a database owner can of course bypass everything by direct SQL (outside the model, as for the audit stream).
* **Blocker or High findings open:** H-1 (merged alone, S4a breaks provisioning: no privileged grant, including the first Company Administrator, is possible on a single-administrator installation; e2e harness and Windows preview setup fail); H-2 (migration 0045 lacks owner approval; postgres-integration, e2e-fullstack and merge-gate red; registry edits need the owner's instruction for the protected weights file).
* **NOT VERIFIED:** the full PostgreSQL suite and per-class registry check locally (subsets only: 121 and 479 tests); the e2e-fullstack and e2e-smoke suites locally; the frontend vitest suite locally (hosted errorcodes-parity and frontend-build-test are green); Tauri/desktop build (hosted desktop-build green); the author's mutants M2, M6, M7, M8, U1, U3, U4 (not rerun; M1, M3, M4 and an own M5 plus two routing mutants were); the new tables' privileges under a real restricted runtime role; Windows PowerShell scripts were read, not executed; concurrency beyond the author's 16-way and approve-vs-cancel tests.
* **Verdict:** request changes

## Design fidelity (required for every PR that changes a visible screen, layout, component, token, workspace tool or UI string; otherwise write "no UI effect" and why)
* **References inspected (path or image name; the reviewer opened each personally):** none: no UI effect (the only frontend file is `errorCodes.test.ts`, a test classification list; no screen, layout, component, token or UI string changes).
* **Requirement checklist (ID, requirement, measured value vs target, DONE / DEFERRED with tracker row / OPEN):** not applicable, no UI effect.
* **Side-by-side image paths (reference vs production, per screen, locale, viewport, tool state):** not applicable, no UI effect.
* **Measured values (gates G1 to G8 of `docs/DESIGN-FIDELITY-DOD.md`, rechecked by the reviewer):** not applicable, no UI effect.
* **Evidence layers (source / browser mock / real backend / native Windows/Tauri), each stated separately:** source and real-backend (isolated PostgreSQL) only; no UI evidence needed; native Windows/Tauri NOT VERIFIED (not applicable to this backend slice).
* **Design verdict:** no UI effect; design gate not applicable.
