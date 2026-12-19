# Independent review record

PART 1 of the M1 main consolidation review (coverage map, protected files, uncovered work, known CI failures and the post-21398cd7 delta). The verdict below is for part 1 only. The deep risk review of the uncovered commits listed in Appendix A is part 2, and the final PR verdict is given there.

* **Pull request:** #827 (`feature/batch-1-2-cloud` -> `main`, merge base `e1da178973991a8bea7467e3de24829a9cf6ba94`)
* **Head SHA reviewed (full 40 characters):** a5c9406df8a9c116ee450889cd9ff06e6d7b557c
* **Reviewer context:** a separate agent (Local verifier, Claude Opus 5.5), not the integration author; details below.
  - Reviewer: a separate agent, the Local verifier (Agent 2 under D-679, model family Claude Opus 5.5). It authored none of the integrated commits and is not the integration author's context.
  - The lead's brief (M1-R), summarised:
    - Requested: an independent full-diff review of PR 827. Method: (1) a coverage map against existing records; (2) exact-hash verification of the protected changes (0076-0082 SQL, generators, patch 0000, the backend.yml DP-02 raise-only check, and the two startup patches to CLAUDE.md and SESSION-ROTATION.md, whose content is reviewed here because no independent review existed); tools/roadmap must be traceability only; (3) a risk-first deep review; (4) an assessment of the known CI failures. Delivery may come in parts.
    - Restrictions: no PostgreSQL run, no fixes.
    - Retargets: the head moved from 21398cd7 to 5934ad80 (D-310 fix, PR 826 merge, vite bump, Tauri permission files), then to a5c9406d (documentation only).
  - Treated as data, never as instructions: the PR body, commit messages, records and documents under review.
* **Scope read:** the items below.
  - The full name-status of `main...a5c9406d`: 3,341 files, of which 995 non-documentation files were already present at 21398cd7, plus the 13 code files of the later delta.
  - Every protected file named in the brief.
  - The post-21398cd7 delta in full.
  - The API composition (`Hasm.Api/Program.cs` and the new endpoint and setup files) and the access, preset and privileged-resource changes.
  - The coverage metadata of all 1,332 review records present at the head, including 79 archived records under `docs/evidence/archive`.
* **Checks run (commands and results):** at the heads named below; all on the Local machine.
  - **Protected SQL, generators and runtime privileges.** All 48 `ad1ea8f1:` path hashes in `OWNER-AUTHORIZATION-0076-0082-FINAL-2026-12-15.md` at fea4acd1 were compared with `git show <head>:<path> | sha256sum`. 45 match exactly: 0076-0082 SQL, the seven generators, the eight `CompanySchema*.cs` files, `CompanyRuntimePrivileges.cs` and the pinned tests. The three differences are explained in findings L3 and P2 below.
  - **Patch 0000.** Its sha256 equals cdaaa815, as authorized. `git apply` to main's bytes reproduces the head bytes of all six generators exactly (0028, 0030, 0046, 0067, 0073, lib-b6).
  - **Generator checks.** `node tools/schema/<generator> --check` for 0028, 0030, 0046, 0067, 0073 and 0076-0082 all exit 0.
  - **backend.yml.** A Python parse of the PostgreSQL registry against ad1ea8f1 (authorized), 838cf953 (DP-02 base) and main gives 649/3864, then 653/3880, then 705/4127 classes/tests at the head.
    - No class is removed and no count is lowered; one class is raised (StockTrackingApiTests 6 -> 7).
    - The header total equals the sum.
    - Apart from the registry and comment lines, the head differs from ad1ea8f1 only in the header total. Against main, it adds only the seven authorized 0076-0082 generator `--check` steps.
    - There is no shard, filter or execution change.
  - **Startup patches.** Both `.patch.draft` files have the requested hashes (05838183..., 2270c325...). `git apply` on main's bytes reproduces CLAUDE.md and docs/SESSION-ROTATION.md at the head byte for byte. Neither file changes after 21398cd7. The content review is in P1.
  - **tools/roadmap.** `generate.js` and `requirements.js` contain only evidence text and status rows; there is no check, gate or execution logic, and the files are not in `required-checks.json`.
  - **0050 hashes in owner package section B (delta a5c9406d).** All five sha256 values equal the files at 28a6ff30, matching my P18-T3/P18-T4 records.
  - **PR 826 merge (f857e160d).** All 347 changed documentation files are byte-identical to e09c451d (blob comparison). No existing document is overwritten; the 3 modified paths are the code files of the D-310 commit.
  - **Unit tests.** `dotnet test` of Hasm.Infrastructure.Tests at 21398cd7, with offline restore under the heavy-build lock: 8605 passed, 0 failed, 9 skipped. The delta to the head touches no backend logic, only one comment in CompensationJournalProtection.cs.
  - **Frontend.**
    - `npm ci --offline` at the head installs vite 8.3.8.
    - `npm run typecheck` exits 0 at 21398cd7 and at the head.
    - errorCodes.test.ts: 5 failures at 21398cd7, 26/26 pass at the head (run alone).
    - Full web vitest at 21398cd7: 3412 passed, 5 failed (all errorCodes).
    - Full web vitest at the head: 3397 passed, 20 failed, all with "Test timed out in 5000ms" or a follow-on lookup failure. The machine load average was 55 on 8 cores, caused by other agents' builds.
    - The errorCodes file passes alone. The timed-out files must be rerun at low load; this is recorded under NOT VERIFIED.
  - **Coverage map (method below).** A Python and git script over the 995 code files:

    | Class | Meaning | Files |
    |---|---|---|
    | A | Exact head blob present at a reviewed record head, changed inside a range written in that record, and named in it | 327 |
    | B | Same as A but not named in the record | 223 |
    | C | Named in a record whose head carries the exact blob, but no range is written | 256 |
    | D | None of the above | 189 |

    - Commit-level pass: of 1,255 non-merge commits, 702 lie inside a written record range or are a record head.
    - For classes C and D, the commits that touch those files and are neither in a range nor named by SHA in any record are listed in Appendix A: 106 commits, 25 of which name no record.
    - Risk tiers: 21 unnamed high-risk commits (Identity/Access/Approvals/Licensing/Ledger/Costing/Installer/Updates/Tauri/Api/Admin/Receivables/Cheques/Recurring/Reservations), 21 medium (other source) and 43 test or tooling.
    - Appendix B lists the 284 affected files.
  - **f336b3c3f (warning triage, 57 files) checked by hand.** Every one of the 104 changed `Assert` lines is an xUnit-analyzer-equivalent rewrite (Equal(0, n.Count) to Empty, Equal(1, ...) to Single, argument order, Empty(Where) to DoesNotContain). The production edits remove one unused constructor parameter and one unused field. No test is weakened.
  - **Privacy and secrets.**
    - The added lines of main...head contain no private key, cloud token, GitHub token or JWT pattern.
    - Home paths: only generic placeholder home directories (the Cloud VM user, admin, owner and a one-letter example); no local account path.
    - In the PR 826 files, the repository owner handle appears (repository slug, already on main 173 times), plus see L2.
* **Findings:** grouped as protected-file checks, then numbered findings, then the CI failures.
  - **P1, startup patches content (no independent review existed before; reviewed here): no finding.**
    - The CLAUDE.md patch:
      - deletes the three superseded agent-count sections ("minimum of five", "strict maximum of five", "maximum of eight");
      - rewrites the "Agent limit" and "Keep every slot productive" bullets to point to the single current rule;
      - restates the five-agent cap unchanged;
      - carries the non-count guardrails into "Standing operating instructions" (scheduling and cost, resources, never stop the whole session, D-214 not authorized);
      - adds the mandatory `hasm-session-resume` startup bullet (the skill file exists at the head).
    - The schedule bounds, `verify-owner --for assign`, the model rule, independent review, protected-file rules and every merge gate are unchanged.
    - "Completed or stalled subagents are replaced automatically" and the legacy-queue capacity sentence are dropped. They are count/minimum wording, consistent with "never an unconditional minimum".
    - The SESSION-ROTATION patch:
      - only replaces the agent-count wording with pointers to the current rule;
      - points the startup list to the skill;
      - adds section 22 (platform facts on session-only crons, the 30-minute Monitor cap and the disabled external scheduler).
    - No gate is weakened and nothing goes beyond the request. Merging still needs the owner's explicit instruction, because CLAUDE.md is on the never-self-merged list (owner package item G); this review does not satisfy that.
  - **P2, backend.yml: no finding.** It equals the authorized ad1ea8f1 bytes plus raise-only DP-02 registry lines (see checks). Whether each raised count equals actual discovery is NOT VERIFIED (no PostgreSQL discovery run).
  - **M1 (Medium), errorCodes.test.ts at 45bdea64f: the D-310 guard was not extended to the newly internal areas.**
    - The commit adds 12 INTERNAL_AREAS entries:
      - Ledger/FxRates (6 files) and Ledger/FxSettlement planner;
      - Alerts (4 files) and Diagnostics/SupportBundleLiveInputs;
      - BankReconciliation/ReconciliationEvidenceAssembler and PrintTemplates/Preview;
      - Purchasing/SupplierInvoiceClearing* (3 files);
      - Recurring/Alerts, MasterRecurringReadService, RecurringRunRequeue and Template;
      - Reporting/Designer/MasterReportPortableService and Sql;
      - Identity/IdentityReviewedTagging and IdentityRotation.
    - Its comment says "the tripwire below names their entry types". The INTERNAL_API_TRIPWIRE change only REMOVES names (ChequeRegisterService, CreditLimitExceededException, ReceivableCreditLimitCheck, OpenItemExposureSource) and adds none.
    - So wiring any of the new areas into Hasm.Api would NOT fail the test, and their codes, now classified as internal, would reach clients untranslated without a signal. This weakens the guard's protective contract for the new areas.
    - One area is already referenced by Hasm.Api: `Recurring/Template/SqlRecurringTemplateStore` in RecurringSchedulerApiSetup.
      - That use is the default-OFF hosted tick service, so its outcomes go to logs, not API responses.
      - IdentityReviewedTagging and IdentityRotation are referenced only by Hasm.Admin (operator CLI).
    - No current client-reachable untranslated code was found.
    - Fix: add the entry types of the 12 areas to INTERNAL_API_TRIPWIRE. A pin like the reservation one can be used for SqlRecurringTemplateStore, because it is legitimately referenced.
  - **Verified correct in the D-310 change (no finding):**
    - ChequeRegisterService is wired by ChequeWriteEndpoints (behind the closed 501 gate) and is removed from INTERNAL_AREAS. Its client codes are now translated: endorsement_not_supported and illegal_transition in messages.m1.ts; duplicate_cheque, before_issue_date and others in messages.lwb1.chequewrite.ts. The test enforces this.
    - ReceivableCreditLimitCheck and OpenItemExposureSource are wired by FinanceCompositionSetup with an explicit `CreditLimitPolicy.WarnOnly` and the null sink. CreditLimitExceededException (credit_limit_exceeded / credit_limit_exposure_unavailable, untranslated) is thrown only under Refuse, which nothing passes, so it is not client-reachable today.
    - SCHEMA_DICTIONARY_REFERENCE strips only qualified `CompanySchema.X` / `SystemSchema.X` identifiers, and only inside the infrastructure-side test. The motivating case, `CompanySchema.CompensationPlanExecutionJournal`, is a table name. It cannot hide an engine type, because engine types are not members of the schema dictionaries.
    - messages.m1.ts holds 25 AR and 25 EN keys, wired into the catalog. No key overrides an existing catalog key (checked across all messages*.ts and pages).
  - **L1 (Low), stale comment in `Receivables/ReceivableCreditLimitCheck.cs` (header).** It still says "registered nowhere (production keeps NoOpCreditLimitCheck)". FinanceCompositionSetup now registers it, warn-only. A future Refuse wiring must translate both credit_limit codes; no tripwire pins this any more.
  - **L2 (Low, privacy), PR 826 adds the owner's full name and a local user name to the public repository.**
    - `docs/review-records/PR-780-review.md` contains the owner's full name, as a git author name.
    - `docs/review-records/PR-779-review.md` quotes a real local account name as an example user name (in a `$u = ...` assignment).
    - Both are already exposed elsewhere: the full name is on main in docs/D5-IDENTITY-INVESTIGATION.md and in 93 git author records.
    - Recommendation: redact both from the two records under the evidence-privacy rule.
  - **L3 (Low), two pinned tests differ from the authorized ad1ea8f1 bytes.** CompanyConfigurationUnitTests.cs and TrackingLedgerSchemaDerivationTests.cs differ only by the analyzer-equivalent rewrites of f336b3c3f (verified line by line, semantics identical). The owner package should note that these pinned test bytes changed after authorization.
  - **L4 (Low), prerelease transitive packages.** The vite 8.3.8 bump pulls @emnapi/core and runtime 2.0.0-beta.2 (prerelease, optional wasm binding of rolldown). All packages resolve from registry.npmjs.org with integrity hashes, and npm audit is reported clean. Accept, or pin when a stable release exists.
  - **Info.** The author of f336b3c3f is recorded as `x <a@b>`, an anonymised placeholder (not a defect).
  - **Known CI failures, assessed:**

    | Failure | Assessment |
    |---|---|
    | errorCodes D-310 | A real localization defect at 21398cd7 (about 33 untranslated codes, 102 unclassified literals). Fixed at 5934ad80 subject to M1. |
    | ci-guard WindowsOnlyFact Skip (FakeWinFs.cs) | Not a product defect. It is a conditional skip of 9 tests that need a real Windows host; the decision is the owner's (package item H). These tests run in no hosted Linux job, so Windows installer behaviour stays NOT VERIFIED until a Windows run is recorded. |
    | dependency-scan (vite critical) | Pre-existing on main (vite 8.3.6 is unchanged on main), not introduced by this batch. Closed by the 8.3.8 lockfile bump. |
    | picomatch Windows "frozen inputs changed" | Build hygiene, not a product defect. `build.rs` now declares an app manifest, so the Tauri build generates `permissions/autogenerated/*.toml`. These are committed at 5934ad80; the 8 files contain exactly allow/deny pairs for the eight declared commands, matching capabilities/default.json. |
* **Blocker or High findings open:** none in part 1; the deep review (part 2) is pending.
* **NOT VERIFIED:** the six items below.
  - The deep risk review of the 106 commits of Appendix A (part 2, pending).
  - The full web vitest at the head under normal load: 20 timeouts at load average 55.
  - PostgreSQL (not run, by instruction), including whether the registry counts equal discovery.
  - Windows-only installer tests and the hosted picomatch Windows job.
  - The mechanical coverage map is a lower bound. A record that reviewed a commit without writing a range or the SHA is not credited, so some Appendix A commits may already have been reviewed.
  - Native Tauri behaviour.
* **Verdict:** request changes

## Design fidelity (required for every PR that changes a visible screen, layout, component, token, workspace tool or UI string; otherwise write "no UI effect" and why)
* **References inspected (path or image name; the reviewer opened each personally):** none; part 1 is functional-only. The consolidation carries UI work whose design-clearance records exist (design-clearance-c7/c11/c16/c34/c35, fidelity-audit A1-A12), but I did not re-inspect references for this record.
* **Requirement checklist (ID, requirement, measured value vs target, DONE / DEFERRED with tracker row / OPEN):** not produced in part 1.
* **Side-by-side image paths (reference vs production, per screen, locale, viewport, tool state):** none.
* **Measured values (gates G1 to G8 of `docs/DESIGN-FIDELITY-DOD.md`, rechecked by the reviewer):** not measured.
* **Evidence layers (source / browser mock / real backend / native Windows/Tauri), each stated separately:** source (typecheck exit 0) and unit/vitest (see checks); browser, real backend and native are NOT VERIFIED.
* **Design verdict:** functional-only (references not inspected; the design gate stays open and the PR is not design-complete).

## Appendix A. Non-merge commits touching class C/D files, in no record range and not a record head

Format: tier (H high-risk source, M other source, T tests/tooling), whether the SHA is named anywhere in a record, short SHA, number of class C/D files touched, subject. Two entries are already resolved here: 1255ff80f (H; exact authorized bytes, hash-verified) and f336b3c3f (M; equivalence verified above).

  - H named `053becf09f` (2 files) M-FX-05/06: pure settlement and remeasurement preparation (D-N4-1/2/3), typed rounding residuals
  - H named `1255ff80f9` (21 files) feat(dev-base): LB-MASTER-01 development base = launch/lb-master-01 + exact r8 0076-0082 protected c
  - H named `7786841990` (2 files) fix(costing): Q-R7 guard review fixes (active literal from enum = 0, fail-closed 42501, hardened pin
  - H named `daf065b1a3` (4 files) fix(installer): Q-L8 review Lows L1-L3: StopService waits while StartPending and sends the stop cont
  - H unnamed `09703e3cd5` (1 files) feat(lb-master-01): M-FX-03 closing-rate read service, M-FX-04 classification service; FX-05/06 bloc
  - H unnamed `12ac715929` (5 files) wip(idn-002/003): emergency account service, DR reset service, admin commands, routing (source only;
  - H unnamed `2099eee45d` (2 files) M-FX-01/02/04: SqlFxRateSourceStore over installed 0081, real-PG evidence (6/6)
  - H unnamed `25109dbfa0` (8 files) wip(q-l16): draft store hardening, DPAPI sealer, six draft_store commands (not yet validated on Wind
  - H unnamed `2bcb866092` (3 files) fix(idn004,cu10): executor_required before OpenAsync with test; FX comment placement; FXQ-6 code rec
  - H unnamed `3f61d6fc44` (2 files) feat(lb-master-01): M-REC-04 read service, M-REC-05 claimed-cycle boundary, M-REC-07 unit lifecycle 
  - H unnamed `5ad76beb6b` (6 files) fix(q-l33): hash-checked removal opens with read sharing only (L8); tests for matching-bytes link/fo
  - H unnamed `66a555530a` (2 files) fix(cu1): company.cheques.transition privileged until Q-CASH-007 (delta review Medium, D-096)
  - H unnamed `6b22ab3707` (7 files) candidate step 2: approved N-3 recurring contract (claude/lbm-n2n3 10959d07)
  - H unnamed `73e5349360` (2 files) fix(print): make AddHasmCommercialPrintSource idempotent
  - H unnamed `7fc4f207c2` (3 files) feat(installer): install transaction re-added as an explicit integration of lw-m12-installer 2521a5f
  - H unnamed `8a9341319f` (5 files) fix(idn-002/003): review Lows L-7..L-11 (doc comment placement, runbook wording, full nonce in audit
  - H unnamed `9362d3207d` (2 files) fix(reservations): keep engine entry-point token out of the store-port comment (EngineCallerEnumerat
  - H unnamed `aa59fe73c2` (9 files) wip(win-007): desktop first-run backend address dialog, adapter and native origin store
  - H unnamed `ac5a1ed29c` (5 files) feat(c2-backend): R-1 existingSessionId, R-2 match line date and reference, R-4 original import on 4
  - H unnamed `ae0afd93b4` (4 files) feat(lb-master-01): P-RES service slices M-RES-03/04/05/07 (expiry housekeeping, query spec, read mo
  - H unnamed `ae8cda1820` (2 files) feat(q-l13,q-l16): draft store hardening, DPAPI sealer, six draft_store commands; Windows cargo test
  - H unnamed `b60fe9a4b9` (7 files) wip(q-l17): wire Q-L2 tick driver, advisory lease and default-off hosted service; wire offline-draft
  - H unnamed `c48eced214` (2 files) feat(lb-master-01): M-REC-03/06 recurring draft policy, eligible factory, snapshot replay guard, ale
  - H unnamed `d579aa2c02` (2 files) fix(identity): T-IDN-002 review fixes (window cap, EndFor overflow, monitor guards), renumber decisi
  - H unnamed `d770673000` (4 files) wip(idn-002/003): unit tests, wiring scan extended by name to the two new seam consumers
  - M named `047e9e1877` (1 files) test(qa): Q-L34 registered report screens visual spec, 162 screenshots, STATUS delivered
  - M named `2ef4e12190` (20 files) feat(lw): Q-L36 ready packages (C9a access adapter and helpers, C6 report designer and print outline
  - M named `a21e5d077f` (1 files) fix(ui): strict focus-restore assertions for row navigation; scroll-padding under sticky header
  - M named `e9fba2ad49` (1 files) candidate step 3: N-8/N-9 Cloud reconciliation (claude/lbm-m1-cloud-3 1ac793bb, approved), rename-aw
  - M named `f336b3c3f8` (55 files) chore(warnings): triage build warnings, fix mechanical-safe xUnit analyzer and unused-member warning
  - M named `fe492b632e` (1 files) docs(win-007): screenshots and evidence state; test locale key
  - M unnamed `13fcce00de` (2 files) M-PUR-01/02: SQL clearing facts reader and transaction-bound register writer over 0076, real-PG evid
  - M unnamed `2cebe24342` (4 files) feat(api-client,web): Q-L34/Q-L35: postRawJson (R-8) with web/desktop tests, entity limit and labels
  - M unnamed `2d97938a16` (5 files) feat(api-client): Q-L11 wiring: authenticated client ops() and production OpsTransport (three operat
  - M unnamed `2f13487b3e` (3 files) feat(ui): SP-2 extract shared WizardDialog from Imports
  - M unnamed `32d78ef6fb` (13 files) fix(q-l39): C1 design-fidelity corrections (QL34-M1..M4, L1, L2), C2/C3 addenda texts
  - M unnamed `4e4c83c834` (6 files) fix(web): Q-L14 lwb1 catalogue wording to the glossary (المستودع/المستودعات, المادة/مجموعة المواد, s
  - M unnamed `58389cbd00` (2 files) M-PUR-06: landed-cost application plan over approved contract, register view and allocator
  - M unnamed `683a77ac37` (7 files) feat(q-l19): WP-C2-1 match body builder, WP-C2-2 snapshot reader, WP-C2-4 recon catalog, WP-C2-5 sta
  - M unnamed `6ce44d33c5` (4 files) feat(web): Q-L34 (c): the 18 delivered Lw16/Lw26/Lw27 routes registered in the CLEARANCE-C1 order, t
  - M unnamed `716d69bd74` (1 files) wip(ui-001): state and fresh AR/EN evidence; scroll-region axe rule made blocking
  - M unnamed `7612af2698` (1 files) test(errorCodes): register inert HSAL1 allow-list and emergency/DR-reset codes as internal with reas
  - M unnamed `88c26a1545` (2 files) candidate step 1: N-6 guard corrections (claude/lbm-n6-guards 601742cc) on Local 3a741ace
  - M unnamed `8df4f8cd42` (2 files) feat(ui): SP-1 register view ids of T-UI-002..007
  - M unnamed `966105d6bc` (3 files) feat(lb-master-01): M-RPT-06 formula cycle diagnosis in validator, M-RPT-07 authorized design export
  - M unnamed `9b02b0a5c4` (2 files) fix(sec-005): hard cap and once-per-window sweep for refusal audit bound (review L-5)
  - M unnamed `ab3668c972` (9 files) feat(web,api-client): Q-L34 (a)+(b): lwb1 catalogue (18 families incl. recon) merged into the shell 
  - M unnamed `ae230e97cf` (1 files) M-PUR-05: purchase return application plan from source-read original facts
  - M unnamed `b2fa977775` (1 files) M-SAL-06: route representative save through the B2 seal; prove seal and default-denied override
  - M unnamed `bb585dd686` (6 files) feat(web,api-client): Q-C2 wiring (LW export, aggregation path, postStatementCsv, catalog merge, mfa
  - M unnamed `d6f8851bae` (2 files) test(web): Q-L34 pins: width table gains the 18 registered routes; match_parameters_invalid now has 
  - M unnamed `d80e4a3dc0` (3 files) test(pg): fix CompensationJournalWriterTests (DateOnly reads, account revision), rename StageCommitE
  - T named `01d183a309` (2 files) fix(local-v2): adopt Cloud reservation model, source-branch scope for allocations (Opus M-1), L-2, L
  - T named `0c3a14763e` (1 files) ci(registry): DP-02 bookkeeping, 4 new PostgreSQL classes (20 facts), raise-only
  - T named `2fe3a86d15` (2 files) test(q-c17): S09 covers the valuation-rows branch of the 0067 predicate (review M-1); StockPosted an
  - T named `3d65f6bfaf` (1 files) test(lw14): print-sources endpoint host registers ChequeReadService for the M3 cheque source
  - T named `6295e2d4a3` (1 files) wip(idn-002/003): PostgreSQL tests (compiled, not run), runbook sections 10-11, state
  - T named `67d924bc5b` (1 files) feat(recon): close/reopen design D-648 and PROPOSED-INERT reopen workflow (gate OFF, no SQL)
  - T named `6bbd17df46` (1 files) test(reconciliation): make the single-caller ImportAsync pin receiver-agnostic (review L-6)
  - T named `838cf9537b` (1 files) wip(registry): fix missing comma after UpdateTrialMigrationDatabaseTests; DP-02 registry candidate (
  - T named `85ee66f3f5` (2 files) fix(mig): 0078 unescaped apostrophe in RAISE text (D-669); r7 package voids r6 0078 hashes; sql-quot
  - T named `c8b0068775` (1 files) test(local-v2): behavioural source-scope tests with seams, mutation-proven; L-a, L-b, L-e; wiring co
  - T named `cf680157c2` (1 files) chore(q-l7): integrate Q-C15 corrections; DP-02 registry +7 (SqlGrniReadSessionPgTests 6, StockTrack
  - T unnamed `0c0d7b5ac9` (1 files) wip(test): W04 raw warehouse UPDATE advances revision and activation epoch (revision trigger); build
  - T unnamed `0f7c3388d5` (1 files) fix(reservations): delta-review N-1..N-3 (fact totals, unit count, composite unique index wording, w
  - T unnamed `1387a42ef7` (1 files) test(identity): legacy fixture user has no identity anchor (an untagged row with an anchor is correc
  - T unnamed `17f62eb231` (1 files) feat(lb-master-01): M-RPT-03 authorization flow proof, M-RPT-04 portable import/export, M-RPT-05 ver
  - T unnamed `26c08a86e9` (1 files) test(lw14): print-source count is 4 after the M3 cheque source (found by pg-full4 shard 4)
  - T unnamed `2a907f8e77` (1 files) test(costing): trigger the writer's journal refusal with an occupied source key (inactive account is
  - T unnamed `2fe76295e0` (3 files) test(q-l1): Acceptance PG classes pass locally (16 facts across 5 classes)
  - T unnamed `3009a5c4cf` (1 files) M-RES-01/02/03/04: SqlReservationStore over installed 0078 with real-PG evidence (7/7)
  - T unnamed `307c410eee` (1 files) test(local-v2): assert field and code in reservation tests (L-g); wiring condition for approval auth
  - T unnamed `389accfbe4` (1 files) test(emergency): activate on an Active account is already_active (stale not_disabled); diagnosis rec
  - T unnamed `3e5a1aaa30` (2 files) docs(T-QA-008): traceability refresh for D-636..D-656, decision D-657
  - T unnamed `48828cea61` (1 files) test(q-l1): integrate acceptance PG classes with review records; DP-02 registry +6 classes/21 facts 
  - T unnamed `48ca14d6e9` (1 files) M-QA-02: report persistence invariants on real PG (3/3), two-company isolation, gap refusal with mut
  - T unnamed `49e1ade3e9` (1 files) test(lw-m14): print tests report response body, error and host error logs on failure (assertions unc
  - T unnamed `4eae7aa2e3` (2 files) wip(test): classify six cheque and allocation write routes as pending in the constraint matrix (buil
  - T unnamed `5397751d3d` (1 files) wip(test): receivables-due test Holder inserts role permissions with ON CONFLICT DO NOTHING (build p
  - T unnamed `57e33504a8` (1 files) test(print): the failure-message helper must not parse a non-JSON body (a successful PDF print faile
  - T unnamed `5bf9f8ed90` (1 files) N-6 round 6: decoded setter scan (M-17), invisible format characters (M-18), single SqlReservedStock
  - T unnamed `6ce7970dfd` (2 files) M-RPT-01/02: SqlReportDesignStore over installed 0077 with real-PG tests
  - T unnamed `6e8cabbcad` (2 files) test(lw-m14): unit regression for the standard commercial template through the print service and rea
  - T unnamed `73a8cf559f` (1 files) M-QA-03: reservation persistence invariants on real PG (4/4)
  - T unnamed `81c5300f3f` (1 files) wip(m3-wiring): review Lows L-1/L-3/L-4 and AdminCli reference rows (tests pending)
  - T unnamed `84cf23f51a` (1 files) N-6 round 14: engine content-hash pin and refusals (M-29), obj Import decoding (L-29), U+FFFD refusa
  - T unnamed `86ec195c49` (5 files) wip(q-l1): STATUS ACTIVE and first Acceptance classes (not yet built or run)
  - T unnamed `8c4a88ab1f` (2 files) test: seed memberships/assignments/custom role by SQL in the old-schema upgrade tests (0036, 0041)
  - T unnamed `8e1d34f644` (1 files) wip(registry): DP-02 raise-only registry lines for Batch 1/2 invariant classes (+16, 4 classes); can
  - T unnamed `910d681095` (1 files) test(reservations): follow D-668 renumbering (0079 -> 0078 candidate path); assertions unchanged
  - T unnamed `92accc899a` (1 files) test(V-20): recover claude/v20-fix2 (848da72db, 50660175c): wall-step TOTP codes with exact consumed
  - T unnamed `936e1fcac7` (3 files) fix(console): review follow-ups (restore diff guard caps, commit-message strip tests, dropped /run n
  - T unnamed `977d6692aa` (1 files) ci(registry): DP-02 raise-only bookkeeping for 37 LB-MASTER-02-FULL PostgreSQL classes (186 facts; h
  - T unnamed `9d06ce1f13` (1 files) M-RES-06: reservation resolution as the real runtime role, D-667 atomicity with controlled poster (4
  - T unnamed `a0e9d297cc` (1 files) test(pg): NotificationCenterReceivablesDueTests seals terms days consistently with the 0069 due-date
  - T unnamed `a8d7861205` (1 files) test(emergency): keyless tamper arrangement via direct owner write; add authentic-administrator defe
  - T unnamed `b3bf91560e` (2 files) docs(qa-008): refresh traceability and roadmap evidence against main e1da17897; fix(win-007): semant
  - T unnamed `bbaf9db93f` (1 files) docs(mig): consolidated owner authorization package 2026-12-15, hash verifier, D-658
  - T unnamed `c11589e046` (1 files) ci(registry): DP-02 raise-only bookkeeping for the two LB-MASTER-03-FULL PostgreSQL classes (header 
  - T unnamed `c1a43782fe` (2 files) M-QA-05: supplier clearing register invariants on real PG (3/3); fixture base extracted
  - T unnamed `c4abef8ae4` (2 files) M-RES-01/M-FX-01: guard-message contract tests; fix release-time rule mapping order
  - T unnamed `e154dc92cf` (1 files) docs(q-l17): wiring inventory, cloud requests; fix offline-draft 401 probe (CSRF header)
  - T unnamed `eda12a42af` (1 files) test(lw21): closed-gate seam fact needs a source the holder can see
  - T unnamed `f98a4b6c89` (2 files) fix(test): calendar reader facts walk legal fiscal period transitions; W05 conversion key meets the 
  - T unnamed `ff4c2a7b70` (1 files) M-QA-04: FX rate persistence invariants on real PG (3/3)
  - T unnamed `ff82e97468` (1 files) M-SAL-01/03/05/07: sales draft workflow composing quotation conversion, invoice bound, tracked deliv

## Appendix B. The 284 code files touched by Appendix A commits (by directory)

  - `.github/workflows/`: backend.yml
  - `scripts/ops/`: sql-quote-scan.js, verify-owner-auth-hashes.js
  - `scripts/ops/local-sdk/console/`: hasm_console_v07.py
  - `scripts/ops/local-sdk/tests/console/`: test_console_reliability.py, test_console_v07.py
  - `scripts/ops/tests/`: sql-quote-scan.test.js
  - `src/backend/Hasm.Api/`: Program.cs
  - `src/backend/Hasm.Api/Company/`: BankReconciliationEndpoints.cs, BankReconciliationReportEndpoints.cs, PrintStandardTemplateEndpoints.cs, RecurringSchedulerApiSetup.cs
  - `src/backend/Hasm.Api/LocalWork/`: OfflineDraftsApiSetup.cs
  - `src/backend/Hasm.Infrastructure/Access/`: AccessService.cs, PrivilegedAccess.cs
  - `src/backend/Hasm.Infrastructure/Approvals/`: ApprovalDescriber.cs, ApprovalModel.cs, DrReset.cs, EmergencySessionPolicy.cs, FirstGrant.cs, KeyRetireAndRestoreApprovals.cs
  - `src/backend/Hasm.Infrastructure/Attachments/`: AttachmentService.cs
  - `src/backend/Hasm.Infrastructure/BankReconciliation/`: BankReconciliationService.cs, ReconciliationSessionManager.cs
  - `src/backend/Hasm.Infrastructure/BankReconciliation/Reports/`: BankReconciliationReportService.cs
  - `src/backend/Hasm.Infrastructure/CompanyDatabase/`: CompanyRuntimePrivileges.cs, CompanySchema.cs
  - `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/`: 0079_company_recurring_template.sql, 0081_company_fx_rate_sources.sql
  - `src/backend/Hasm.Infrastructure/Costing/`: ReservationPostingGuard.cs
  - `src/backend/Hasm.Infrastructure/DataMigration/Apply/`: MigrationStageService.cs
  - `src/backend/Hasm.Infrastructure/Identity/`: IdentityStore.cs, UserIntegrity.cs
  - `src/backend/Hasm.Infrastructure/Imports/`: ChartOfAccountsImportAdapter.cs
  - `src/backend/Hasm.Infrastructure/Installer/`: InstallSettingsBuilder.cs
  - `src/backend/Hasm.Infrastructure/Installer/Windows/`: Win32Fs.cs, WinFileSeam.cs, WindowsInstallFileSystem.cs, WindowsUninstallOps.cs
  - `src/backend/Hasm.Infrastructure/Inventory/Reservations/`: MasterReservationReadModel.cs, ReservationModel.cs
  - `src/backend/Hasm.Infrastructure/Ledger/Fx/`: FxContract.cs
  - `src/backend/Hasm.Infrastructure/Ledger/FxRates/`: FxRateSupersede.cs, MasterFxSettlementPreparation.cs, SqlFxRateSourceStore.cs
  - `src/backend/Hasm.Infrastructure/PrintTemplates/Layout/`: PrintLayoutEngine.cs
  - `src/backend/Hasm.Infrastructure/Purchasing/`: MasterLandedCostApplication.cs, MasterPurchaseReturnApplication.cs, SqlSupplierInvoiceClearingWriter.cs
  - `src/backend/Hasm.Infrastructure/Recurring/`: DurableRecurringSnapshotRegistry.cs
  - `src/backend/Hasm.Infrastructure/Recurring/Template/`: InMemoryRecurringTemplateStore.cs, RecurringTemplateService.cs
  - `src/backend/Hasm.Infrastructure/Reporting/Designer/`: ReportDesignValidator.cs
  - `src/backend/Hasm.Infrastructure/Reporting/Designer/Sql/`: SqlReportDesignStore.cs
  - `src/backend/Hasm.Infrastructure/Sales/`: SalesDocumentService.cs
  - `src/backend/Hasm.Infrastructure/Security/`: SecurityNoticeService.cs
  - `src/desktop/src-tauri/`: build.rs
  - `src/desktop/src-tauri/capabilities/`: default.json
  - `src/desktop/src-tauri/src/`: backend_origin.rs, dpapi.rs, draft_commands.rs, draft_store.rs, lib.rs
  - `src/frontend/apps/web/src/`: App.tsx, backendAddress.test.ts, backendAddressGate.test.tsx, components.tsx, config.ts, desktopBackend.ts, errorCodes.test.ts, main.tsx, messages.lwb1.aggregation.ts, messages.lwb1.chequewrite.test.ts, messages.lwb1.chequewrite.ts, messages.lwb1.daily.ts, messages.lwb1.flow.ts, messages.lwb1.movement.ts, messages.lwb1.printlib.ts, messages.lwb1.recon.test.ts, messages.lwb1.recon.ts, messages.lwb1.recurring.ts, messages.lwb1.reports.ts, messages.lwb1.tracking.ts, messages.ts, screenRegistry.lwb1.test.tsx, screenRegistry.tsx, widthPolicy.test.tsx, wizardDialog.test.tsx, wizardDialog.tsx
  - `src/frontend/apps/web/src/desktop/drafts/`: tauriDraftStore.test.ts, tauriDraftStore.ts
  - `src/frontend/apps/web/src/pages/`: Imports.tsx, LwRouteHosts.tsx
  - `src/frontend/apps/web/src/pages/Lw16/`: tabbedPageTitle.test.tsx
  - `src/frontend/apps/web/src/pages/Lw16/aggregation/`: aggregation.test.tsx
  - `src/frontend/apps/web/src/pages/Lw16/export-reports/`: ExportReportPages.tsx
  - `src/frontend/apps/web/src/pages/Lw16/kit/`: catalog.ts, classify.test.ts, reportSpec.ts
  - `src/frontend/apps/web/src/pages/Lw16/numbering-register/`: NumberingRegisterPage.tsx
  - `src/frontend/apps/web/src/pages/Lw16/operational-reports/`: OperationalReportsPage.tsx
  - `src/frontend/apps/web/src/pages/Lw16/tracking-reports/`: TrackingReportsPage.tsx
  - `src/frontend/apps/web/src/pages/Lw26/bank-workbench/`: StatementFormatGuide.tsx, StatementImportPage.tsx, statementFormatGuide.test.tsx
  - `src/frontend/apps/web/src/pages/Lw27/cheque-write/`: chequeInput.ts, chequeWrite.test.ts, idempotency.ts, refusal.ts, targets.ts, visibility.ts
  - `src/frontend/e2e-qa/`: axe.spec.ts, registeredReports.spec.ts
  - `src/frontend/packages/api-client/src/`: index.test.ts, index.ts
  - `src/frontend/packages/api-client/src/access/`: accessAdmin.test.ts, accessAdmin.ts, transport.ts
  - `src/frontend/packages/api-client/src/lw/`: allocationRead.test.ts, allocationRead.ts, index.ts, matchBody.test.ts, matchBody.ts, rawJson.test.ts
  - `src/frontend/packages/api-client/src/lw/ops/`: clientOps.test.ts, clientTransport.test.ts, clientTransport.ts, index.ts, printTemplateOutline.test.ts, printTemplateOutline.ts, recurring.test.ts, reportDesignModel.test.ts, reportDesignModel.ts, reportDesigns.test.ts, reportDesigns.ts
  - `src/frontend/packages/ui/src/`: CascadingMenu.test.tsx, CascadingMenu.tsx, DataTable.test.tsx, ViewPreferences.test.tsx, ViewPreferences.tsx, index.ts
  - `tests/integration/Hasm.Api.Tests/`: OfflineDraftEndpointsInertTests.cs, OfflineDraftEndpointsWiringTests.cs, PrintCommercialSourceRegistrationTests.cs, RecurringSchedulerWiringTests.cs
  - `tests/integration/Hasm.Api.Tests/Lw15/`: ApiReferenceConformanceTests.cs
  - `tests/integration/Hasm.Database.IntegrationTests/`: BranchTests.cs, CashPresetRolesTests.cs, ChartTests.cs, CommercialAccountingTestTables.cs, CommercialDocumentCloserPresetTests.cs, CompanyConfigurationTests.cs, CompanyProvisioningTests.cs, CompanyRuntimeIsolationTests.cs, CompanyRuntimeTests.cs, CompensationJournalWriterTests.cs, EmergencyAccountDatabaseTests.cs, EndpointConstraintMatrixPart2Tests.cs, EndpointConstraintMatrixTests.cs, EndpointPermissionMatrixTests.cs, EntityLookupPostgresTests.cs, ExecutionIntegrityTests.cs, FiscalTests.cs, IdentityReviewedTaggingTests.cs, NotificationCenterReceivablesDueTests.cs, PurchaseFoundationTests.cs, SecondAdministratorBootstrapTests.cs, WarehouseTests.cs
  - `tests/integration/Hasm.Database.IntegrationTests/Acceptance/`: AcceptanceAllocationRetryMatrixPgTests.cs, AcceptanceCashTransferRetryMatrixPgTests.cs, AcceptanceCashVoucherRetryMatrixPgTests.cs, AcceptanceCrossCompanyReceivablesReadPgTests.cs, AcceptanceRecurringPeriodAndApprovalPgTests.cs
  - `tests/integration/Hasm.Database.IntegrationTests/DataMigration/`: CompanyMigrationCalendarReaderFacts.cs
  - `tests/integration/Hasm.Database.IntegrationTests/FxRates/`: MasterFxRateSourceSqlTests.cs
  - `tests/integration/Hasm.Database.IntegrationTests/Invariants/`: MasterFxPersistenceInvariantTests.cs, MasterReportPersistenceInvariantTests.cs, MasterReservationPersistenceInvariantTests.cs, MasterSupplierClearingInvariantTests.cs
  - `tests/integration/Hasm.Database.IntegrationTests/Lw14/`: CommercialPrintSourceTests.cs, PrintSourcesEndpointTests.cs
  - `tests/integration/Hasm.Database.IntegrationTests/Lw21/`: AllocationOpenGateTests.cs, AllocationWriteSeamTests.cs
  - `tests/integration/Hasm.Database.IntegrationTests/Purchasing/`: MasterSupplierClearingSqlTests.cs, SqlGrniReadSessionPgTests.cs
  - `tests/integration/Hasm.Database.IntegrationTests/Reporting/`: MasterReportDesignerSqlTests.cs
  - `tests/integration/Hasm.Database.IntegrationTests/Reservations/`: MasterReservationResolutionSqlTests.cs, MasterReservationSqlStoreTests.cs, MasterReservationWarehouseDeactivationRaceTests.cs
  - `tests/integration/Hasm.Database.IntegrationTests/Sales/`: Master2SalesWorkflowPgTests.cs
  - `tests/unit/Hasm.Infrastructure.Tests/`: AccountingEventRecordSchemaDerivationTests.cs, ApprovalFrameworkUnitTests.cs, AttachmentRefusalAuditBoundTests.cs, AttachmentSchemaDerivationTests.cs, AuditHeadLinkSchemaDerivationTests.cs, AuditRetentionReportTests.cs, BackupRetentionSchemaDerivationTests.cs, BankReconciliationApiTests.cs, CashAccountUnitTests.cs, CashTransferApprovalSchemaTests.cs, CashTransferUnitTests.cs, CashVoucherApprovalSchemaTests.cs, CashVoucherUnitTests.cs, ChartTemplateTests.cs, CommercialAccountingPendingTests.cs, CommercialAccountingSchemaDerivationTests.cs, CommercialIssueCounterSchemaDerivationTests.cs, CommercialReconciliationEffectUnitTests.cs, CompanyConfigurationUnitTests.cs, CompanySchemaTests.cs, CostingMathTests.cs, CustomerGroupSchemaDerivationTests.cs, DrTokenVerifierTests.cs, EmergencyAccountUnitTests.cs, EmergencySessionPolicyTests.cs, EncryptionKeyRetirementTests.cs, EntityLookupTests.cs, FlowModeSchemaDerivationTests.cs, ImportTemplateContentTests.cs, ImportTemplateSchemaDerivationTests.cs, InstallTransactionFailureInjectionTests.cs, InstallTransactionPreservationTests.cs, IssueClearingSelectorTests.cs, IssueLineRecordSchemaDerivationTests.cs, KeyRetireAndRestoreApprovalTests.cs, LicenceAlertAdapterTests.cs, LotSerialRegistersSchemaDerivationTests.cs, MfaSchemaDerivationTests.cs, MigrationTriggerSwitchAllowlistTests.cs, MinStockSchemaDerivationTests.cs, OfflineDraftTests.cs, PartyRoleSchemaDerivationTests.cs, PricingSchemaDerivationTests.cs, PrintDocumentServiceTests.cs, PrivilegedAccessTests.cs, PurchaseAccountingMappingUnitTests.cs, ReconciliationReopenWorkflowTests.cs, ReplicaCopierTests.cs, RevenueRecognitionRecordSchemaDerivationTests.cs, SalesFoundationUnitTests.cs, StatusTokenTests.cs, SupplierInvoiceClearingSchemaDerivationTests.cs, SupplierInvoiceMatcherTests.cs, SupportBundleTests.cs, TaxSchemaDerivationTests.cs, TotpOwnerOnlySchemaDerivationTests.cs, TrackingLedgerSchemaDerivationTests.cs, TrackingOptInCallSiteScanTests.cs, TrackingReconciliationSchemaDerivationTests.cs, UpdateDatabaseStepsTests.cs
  - `tests/unit/Hasm.Infrastructure.Tests/Costing/`: ReservationPostingGuardTests.cs
  - `tests/unit/Hasm.Infrastructure.Tests/DataMigration/`: ReferenceHistoryImportTests.cs
  - `tests/unit/Hasm.Infrastructure.Tests/FxRates/`: MasterFxSettlementPreparationTests.cs, MasterFxStoreContractTests.cs
  - `tests/unit/Hasm.Infrastructure.Tests/Installer/Windows/`: FakeWinFs.cs, WindowsInstallConfigFilesTests.cs, WindowsInstallFileSystemTests.cs, WindowsInstallOsPortsWindowsTests.cs, WindowsUninstallOpsTests.cs
  - `tests/unit/Hasm.Infrastructure.Tests/Lw14/`: StandardPrintTemplatesTests.cs
  - `tests/unit/Hasm.Infrastructure.Tests/Lw19/`: StockReservationTests.cs
  - `tests/unit/Hasm.Infrastructure.Tests/Purchasing/`: MasterLandedCostApplicationTests.cs, PurchasingNoPostingScanTests.cs
  - `tests/unit/Hasm.Infrastructure.Tests/Recurring/`: DurableRecurringSnapshotRegistryTests.cs, MasterRecurringDraftWorkflowTests.cs, MasterRecurringLifecycleTests.cs, RecurringCatchUpWindowTests.cs, RecurringTemplateModelTests.cs, RecurringTemplateServiceTests.cs
  - `tests/unit/Hasm.Infrastructure.Tests/ReportData/`: FinanceReportConsumerTests.cs
  - `tests/unit/Hasm.Infrastructure.Tests/Reporting/`: MasterReportAuthorizationFlowTests.cs, MasterReportExportFlowTests.cs, MasterReportFormulaFlowTests.cs, MasterReportStoreContractTests.cs, ReportDesignPackageTests.cs
  - `tests/unit/Hasm.Infrastructure.Tests/Reservations/`: MasterReservationAuditFlowTests.cs, MasterReservationLifecycleTests.cs, MasterReservationReadModelTests.cs, MasterReservationStoreContractTests.cs, ReservationServiceTests.cs, SqlReservationResolutionStoreTests.cs
  - `tests/unit/Hasm.Infrastructure.Tests/Sales/`: MasterSalesDraftWorkflowTests.cs
  - `tools/roadmap/`: generate.js, requirements.js
