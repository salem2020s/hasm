# Independent delta review: Cloud design clearance C17 (data migration wizard, analysis only), revision 2 (documentation only, no PR)

* **Pull request:** none (design delta review of one document on branch `claude/design-clearance-c17b`; reviewer branch `claude/c17-delta-review`, created from the revision 2 head)
* **Head SHA reviewed (full 40 characters):** a13c44acd66f1ff99feebb0088b70c58f73e806e
* **Reviewer context:** a separate Claude subagent (Opus 5.5 family; accounting, migration and security reviewer). It is not the author's context: the clearance records its author as Sonnet 5.5. The brief came from the Cloud lead session `session_01JFrf3ZBnAJiwKhccGDcYgQ`. Prompt summary: a docs-only delta review of C17 revision 2 against the prior review `claude/c17-review` @ d7988e1c0245 (H-1 High; M-1..M-3; L-1..L-6). The checks the brief named were these. First, the H-1 resolution: the section 0a reconciliation against the approved C9c (`claude/design-clearance-c9bcb` @ 1fbd8f764db3), the claim that G-MW1 is stale, the retired packages and keys, the absence of any duplicate, the single entry with its two constants, `migrationWizardSteps`, and the residual OQ-C9c-1(a). Second, M-1..M-3 and L-1..L-6, against `origin/feature/batch-1-2-cloud` @ 56a809fd7 (read-only) and C35 revision 4 (`claude/design-clearance-c35d` @ de53be5c5fe4). Third, that no accounting rule is invented, no apply or approve control exists, «ترحيل» is avoided, no unmerged key is claimed and no releasable package edits a reserved file. Fourth, the stale documents C17 lists, to be reported as findings for Local. No builds and no tests were to be run, and `docs/COORDINATION.md` and `feature/batch-1-2-cloud` were not to be touched. Type: specification delta review. No implementation and no production screenshot exist.
* **Scope read:** the full diff `origin/claude/c17-review...a13c44acd` covers one file, the clearance (113 insertions, 78 deletions), and the subject file was read in full (284 lines). Also read:
  * the prior review record, in full;
  * C9c revision 2, in full (175 lines);
  * C35 revision 4: rows G6, G11, G12, G14 and G16 of section 4.1, the mapping order, 4.2, 4.2a and R-C35-7;
  * the C35 revision 4 delta review `origin/claude/c35-rev4-review` @ c086e82a5, verdict line only.

  Files read at `origin/feature/batch-1-2-cloud`:
  * `MigrationAnalysisEndpoints.cs:50-60`, `MigrationAnalysisRunner.cs:30-52`, `MigrationAnalysisSetup.cs:10-27`;
  * `wizardDialog.tsx:1-80`, `aggregation.test.tsx:1-9`, `lw/routes.test.ts:8-10`, `lw/errors.ts:26`, `lw/index.ts:8`, `lw/uploadTransport.ts:31`, `messages.imports.ts:54-59,366-371`;
  * `docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md:30-52`;
  * in `docs/DECISIONS.md`: D-392, D-577 (whole row), D-578 (whole row), D-639, D-640, D-646;
  * a `git grep` for R5-OD3..OD5 and Q-MIG-004 over `docs/`.

  From the Revision 5 lab: `HASM-Revision-5.zip`, extracted to scratch, with `Lab/lab.js:96-99` and the image `Evidence/mapping-en.png` opened personally.
* **Checks run (commands and results):**
  * Setup.
    * `git fetch origin` gave these heads: c17b a13c44acd66f..., c17-review d7988e1c0245..., c9bcb 1fbd8f764db3..., c35d de53be5c5fe4..., batch 56a809fd7....
    * `git worktree add -b claude/c17-delta-review /home/user/wt-c17-delta origin/claude/design-clearance-c17b` was run, and `git rev-parse HEAD` printed the SHA above.
    * `scripts/session/disk-guard.sh ensure 15` reported 76 percent used and 16 GB free.
    * `git diff --stat origin/claude/c17-review...HEAD` showed one file.
  * Source line checks with `git show` and `sed`.
    * `MigrationAnalysisEndpoints.cs:56` is `runner.RunAsync(actor.CompanyId, cutover.Value, null, files, ...)`, so `timeZoneId` is null. CONFIRMED.
    * `MigrationAnalysisRunner.cs:50` returns `TimeZoneMismatch` only when `timeZoneId is not null`. CONFIRMED.
    * The runner has four constants at line 34. CONFIRMED.
    * `MigrationAnalysisSetup.cs:24` reads `enabled: false`. CONFIRMED.
    * `aggregation.test.tsx:6-7` imports `packages/api-client/src/lw/reportTransport` and `lw/routes` by relative path. CONFIRMED.
    * `errorFromResponse` is exported from `lw/errors.ts:26`. CONFIRMED.
    * `LW_ROUTES` is pinned to R1..R22 plus AGG. CONFIRMED.
    * The four `imp.stage.*` keys exist in AR and EN. CONFIRMED.
    * The WizardDialog progressbar has `aria-valuemax={steps.length}`. CONFIRMED.
    * `WizardConfig` carries `steps`, `stepKey`, `labelKey`, `progressKey`, `positionKey`, `stagePrefix` and `testId`. This was used for finding N-M1.
  * Catalogue and frontend file checks with `git grep`.
    * `git grep '"migw\.'` over `messages*.ts` found no hit.
    * `git grep '"dmt\.'` over the web app found no hit.
    * No file `migrationTemplates`, `DataMigration/`, `migrationAnalysisTransport` or `messages.(dmt|migwizard|migcodes)` exists on the batch head.
  * Wording checks.
    * `git grep -n "ترحيل"` on the clearance found 5 hits, and all 5 are prohibitions.
    * The 5.2 table has no form of «رحل» or «رحّل» (count 0).
  * Decision register checks.
    * `OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md`: line 37 is topic 1, line 48 is topic 12 and line 49 is the 3.27 scope. CONFIRMED.
    * D-578 is the topic-9 follow-up. D-577 Q-4 is quoted correctly in OQ-C17-2.
    * Q-MIG-004 is recorded as "ACCEPTED-APPROVED (D-578)" (`docs/local-worker/ASSIGNMENT-LW-BATCH1.md:191`).
    * `OWNER-DECISION-PACKAGE-2026-12-05.md:101-103` equates R5-OD3..OD5 with the twelve topics.
    * Independent corroboration that the C17 author did not cite: `docs/OWNER-DECISION-REPORT-2026-12-13.md:205` lists "3.27 topics 1-12, ODP-22, R5-OD3..OD5 (2026-12-11, D-578)" as already decided.
    * The R5-OD grep also found further stale "OPEN" texts, recorded as N-L4.
  * Lab and other clearances.
    * `lab.js:98` is the Import Center toolbar `action('template-download', 'Download import template')`. CONFIRMED.
    * `mapping-en.png` shows the modal "Migrate from Another System", "5 / 10 · Field mapping", the tool column dimmed behind the modal, and the footer clipped at 960x600. CONFIRMED.
    * `git branch -r` lists `origin/claude/c35-rev4-review` (c086e82a5). Its verdict is approve, reviewed head de53be5c5fe4.
  * No build, test, browser, PostgreSQL or `check-qa.js` run, as the brief asked.
* **Findings:** prior findings first, then new findings (N-*). Summary: H-1 CLOSED in substance, with one residual folded into N-M1; M-1, M-2 and M-3 CLOSED; L-1 to L-6 CLOSED; NEW: 1 Medium (N-M1), 5 Low (N-L1 to N-L5).
  * **H-1 (High): CLOSED in substance, with a residual recorded as N-M1.**
    * Section 0a records every C9c decision (D-1..D-10), the 3.1 departures, G-MW1..5, P-1..P-3, WP-C9c-1..6, R-C9c-1..3 and OQ-C9c-1(a)/(b) as kept, adopted, superseded or retired, each with a reason. I checked every row against the C9c text.
    * The duplicate template adapter is withdrawn: the former WP-C17-1 and the GET half of WP-C17-2 are retired, and WP-C9c-1 `dataMigration/templates.ts` is the only adapter.
    * The second helper directory for templates is withdrawn: `pages/MigrationTemplates/` stays C9c's, and `pages/DataMigration/` holds only analysis code.
    * The `migw.tpl.*`/`migw.col.*` rows are deleted (5.2 has none, and WP-C17-5 tests their absence).
    * WP-C9c-6 is retired and replaced by WP-C17-2..10.
    * The entry is single: C9c's toolbar button, with no second button, sidebar item, palette item or File-menu item. There are two constants in C9c's one constants file, `MIGRATION_TEMPLATES_ENTRY_ENABLED` (C9c's, unchanged) and `MIGRATION_ANALYSIS_ENABLED`. Both are false, and the second is only allowed true when the first is.
    * `migrationWizardSteps(analysisEnabled)` returns one step or six steps.
    * The supersession of G-MW1 is JUSTIFIED, as checked in the register:
      * R5-OD3 covers topics 1-12, R5-OD4 topics 9-11, and R5-OD5 the per-format approval and the deferral of overwrite and automatic posting. Topic 1 B and the 3.27 scope line cover the last of these.
      * All of them were decided on 2026-12-11 (consolidated lines 37-49; Q-MIG-004 ACCEPTED-APPROVED; D-578).
      * The 2026-12-13 decision report line 205 lists R5-OD3..OD5 as already decided.
      * The supersession is limited correctly to the policy premise. G-MW2/G-MW3 are adopted into G-0049, G-MW4 (`File > Migrate` stays unlisted) and G-MW5 are kept, and C9c's OPEN CONFLICT row (DS-14 "financial categories not available in this pilot") stays as part of the kept 3.1 table.
    * OQ-C9c-1(b) is answered by source: `company.imports.upload`, as C9c recommended.
    * The residual of OQ-C9c-1(a) is left undecided, and honestly so. One wording point remains, N-L2.
    * The H-1 check "no duplicate adapter, key, file or package remains" FAILS on two narrow points, the host and the step-heading key (N-M1).
  * **M-1 (Medium): CLOSED.** The fail-closed switch is restored (D-A1, `MIGRATION_ANALYSIS_ENABLED = false`). The label and placement of the toolbar are a listed DEPARTURE in 3.1a, citing `Lab/lab.js:98` (verified). `File > Migrate` is not used. The permanently disabled Run is stated (D-A1, 3.3). WP-C17-8 is HELD behind G-0049 or explicit owner approval.
  * **M-2 (Medium): CLOSED.** The scan in A-2 is scoped to ACTION CONTROLS: `button`, `a[href]`, `input[type=submit|button]`, and role button, link or menuitem. It matches whole verbs (apply, approve, execute, commit, post, import now, run import, cutover now), checks accessible names and `data-testid`, and explicitly does not inspect labels, hints, headings or messages. The date field `migw-cutover-date` with the label "Cutover date" is allowed. WP-C17-4 states the same scope. C9c A9 stays the stricter rule in templates-only mode.
  * **M-3 (Medium): CLOSED.**
    * The template GETs use the shared `getJson`/`download` through C9c's adapter (section 4 and WP-C17-2).
    * The only new transport is the multipart POST, in `packages/api-client/src/lw/migrationAnalysisTransport.ts`. It has a one-path allow-list, no hand-set `Content-Type`, and uses `errorFromResponse` (exists at `lw/errors.ts:26`).
    * The file is not exported from `lw/index.ts` (untouched), and consumers import it by path. The precedent `aggregation.test.tsx:6-7` is verified; lines 6-7 are the `lw/*` imports, and line 5 is a messages import.
    * The former "package export route NOT VERIFIED" hold is withdrawn correctly.
  * **L-1 (Low): CLOSED.** The time-zone code is stated as unreachable: endpoint line 56 passes null, and runner line 50 is the non-null check. It is covered only by a mapping unit test (3.3, A-7).
  * **L-2 (Low): CLOSED.** F7 and A-7 name FOUR runner 409 codes. `company_not_selected` is assigned to the shell (C35 G14, "never rendered by the panel", verified in C35 4.1).
  * **L-3 (Low): CLOSED.** G6 uses the INLINE variant per C35 4.2a and R-C35-7, which allows the screen to force inline in a dialog region. The fallback clause is present. The wording for G12 (only `TypeError`/503 `company_unavailable`), for other 5xx (the fallback, with Retry) and for "G11 not used" follows C35 4.1 and 4.3. Two stale or implicit points remain: N-L1.
  * **L-4 (Low): CLOSED.** Continue in steps 2 and 3 is `aria-disabled`, with a visible reason linked by `aria-describedby`. The keys are `migw.reason.cutover` and `migw.reason.files` (3.3 and 5.2), and WP-C17-4 returns the reason key.
  * **L-5 (Low): CLOSED.** OQ-C17-2 quotes D-577 Q-4 accurately (Trial-limit mode and licence read-only mode blocking "imports"; checked against DECISIONS.md line 569). It keeps the classification "is the analysis an import" as an owner question.
  * **L-6 (Low): CLOSED.** OQ-C17-3 is removed and recorded as D-A11, a decision derived from the baseline. I verified the dimmed tool column in `mapping-en.png` myself. G-0049 now has four parts: (i) the 0049 exact-hash authorization (D-254), (ii) a privileged grant of `company.migration.analyze`, (iii) the runner flip at `MigrationAnalysisSetup.cs:24` (verified), and (iv) the mapping of `MapMigrationAnalysisEndpoints`. WP-C17-9 is not released on any subset.
  * **N-M1 (Medium, NEW; residual of H-1): the "one host" claim does not hold, and the template step is renamed and gets a second heading key.**
    * Locations: 0a rows D-2 and WP-C9c-4, D-A3, 3.2 step 1, 5.2 `migw.step.templates`, WP-C17-4 and WP-C17-7.
    * C9c D-1/D-2 fixes the step id as `template` (`steps: ["template"]`) and the host as `MigrationTemplatesDialog` (WP-C9c-4). Its heading uses `dmt.step.template` "File template" / «قالب الملف». C9c D-9, which 0a marks KEPT, requires the words "file template" wherever the screen could be confused with the saved mapping templates of the Import Center.
    * C17 does the following:
      * (a) It returns `["templates"]` from `migrationWizardSteps`, the releasable WP-C17-4, and says the C9c host "takes" its config from that function. `WizardConfig` also carries `stepKey`, `labelKey`, `progressKey`, `stagePrefix` and `testId` (`wizardDialog.tsx:9-25`), so the step id changes the stage id `<prefix>templates` and the step-key mapping of the approved C9c package.
      * (b) It adds a second heading key for the same step, `migw.step.templates`, worded "Templates" / «القوالب». This duplicates `dmt.step.template` under another prefix, which `messagesUnique.test.ts` cannot catch, and it drops "file", against D-9. `migw.files.template_hint` ("Go back to the Templates step") has the same problem.
      * (c) WP-C17-7 creates `MigrationWizard.tsx` as a WizardDialog host with its own `stagePrefix "migration-step-"` and `testId "migration-wizard"`, and says that in templates-only mode "the host is C9c's one-step dialog". That makes two hosts, `MigrationTemplatesDialog` and `MigrationWizard`, which contradicts 0a "one function, one host, no second dialog".
      * (d) Step 1 is called "UNCHANGED", and A-3 says "no other change of its behaviour". Yet in analysis mode its banner is replaced, against C9c D-4(a) and A9 "the Banner is always rendered", and Continue is added. C9c D-4(f) places the two download buttons in the dialog FOOTER, and C17 does not say where they go when the analysis footer (Back, Continue, Cancel) takes that slot. So `MigrationTemplateStep` needs a mode prop or a slot change, and C17 does not list it as a change to the C9c component API.
    * Fix:
      * Keep the step id `template` and the heading key `dmt.step.template`, and delete `migw.step.templates`.
      * Reword `migw.files.template_hint` with "file template".
      * Name exactly ONE host. Either WP-C17-7's `MigrationWizard` supersedes C9c's `MigrationTemplatesDialog`, with a templates-only config byte-identical to C9c's (labelKey `dmt.title`, `dmt.progress`, `dmt.step.template`, the test ids and stage ids unchanged), or the C9c host gains the six-step config. Record that in 0a.
      * Specify the analysis-mode variant of `MigrationTemplateStep` (banner suppressed in favour of `migw.banner`, and where the download buttons sit) as a listed, additive change of the C9c step API, with C9c's templates-only tests unchanged.
    * Severity: Medium, not High. WP-C17-7/8 are HELD, and the only releasable code affected is the one-line return value of WP-C17-4. The defect is still the H-1 defect class (two designs for the same approved element), so it must be fixed before release under the Per-task rule.
  * **N-L1 (Low, NEW): the C35 dependency is stale, and the C35 context is implicit.**
    * In 3.3 "forbidden" and in the revision 2 history, C35 revision 4 is called "pending its delta review", with a fallback if R-C35-7 is not accepted. Revision 4 is APPROVED (`claude/c35-rev4-review` @ c086e82a5, verdict approve, head de53be5c5fe4), so the fallback clause can be dropped.
    * C17 does not state the `ctx` it passes to `gateStateFor` for the analysis POST. C35 4.2a returns the page G6 for `!ctx.isWrite`, and 4.1 row G11 applies to `isWrite && requestSent`. C17's choices are consistent only with `ctx = { isWrite: false, requestSent: true, idempotent: true }` plus an explicitly forced `variant="inline"` (the dialog-region rule of 4.2a): no G11, G12 with Retry, and G6 inline.
    * Fix: state that `ctx` and the forced variant in 3.3.
  * **N-L2 (Low, NEW): the residual of OQ-C9c-1(a) is called "the lead's/owner's flag decision", and WP-C17-8 does not name it.**
    * C9c section 10 labels OQ-C9c-1 owner-reserved. Turning on a visible templates-only entry before G-0049 is therefore the OWNER's decision, presented by the lead, not a lead flag decision under D-048. This reviewer confirms, as 0a asks, that the residual cannot be decided in a delta review.
    * D-A1 lets `MIGRATION_ANALYSIS_ENABLED` be true only when `MIGRATION_TEMPLATES_ENTRY_ENABLED` is true, so WP-C17-8 in practice also needs that residual. Its gate lists only "G-0049 or the owner's explicit approval".
    * Fix: say "owner-reserved (OQ-C9c-1 residual)" in 0a and section 12, and add "templates constant true (OQ-C9c-1 residual)" to the WP-C17-8 gate.
  * **N-L3 (Low, NEW): leftovers from revision 1 numbering.**
    * Section 10, row "One cutover at an open period start", points at "step 1 hint". The date hint is in step 2 (`context`).
    * Section 12, Labels, still says "five-step reduction", although there are six analysis-mode steps (D-A3, 3.1a).
    * Fix: correct both.
  * **N-L4 (Low, NEW; for Local and the lead, not edited here): documents that are stale on R5-OD3..OD5, ODP-22 and P1-15.**
    * Listed by C17 and verified:
      * `docs/PHASES-3.16-3.27-EXECUTION-PLAN.md:22` ("ODP-22 (= R5-OD3..OD5 = P1-15, OPEN), T6, T8") and `:108` ("ONE OPEN owner question"; T6 and T8 open);
      * `docs/OWNER-DECISION-PACKAGE-CONSOLIDATED-2026-12-10.md:22` (A8, "ODP-22 ... blocks 3.27").
    * Further stale texts that C17 does not list (found by `git grep`):
      * `docs/QA/design-enhancement/revision-5-tracker/IMPLEMENTATION-TRACKER.md:28,85-87` (R5-OD3/4/5 "OPEN (owner)");
      * `docs/BATCH-PLAN.md:14` ("3.27 ... blocked: R5-OD3..OD5");
      * `docs/ACCOUNTING-REFERENCE-PLAYBOOK.md:175` ("R5-OD3..OD5 remain owner decisions");
      * `docs/OWNER-DECISION-PACKAGE-LATEST.md:50` (P1-15 "3.27 blocked").
    * All of these predate the 2026-12-11 decisions, and `docs/OWNER-DECISION-REPORT-2026-12-13.md:205` already records the topics as decided.
    * Action for the lead or Local, through a documentation PR: reconcile these texts. The accounting-review items OR-22 and P1-15/V-13 (professional validation) stay open where they are separate from the policy decision. Do not mark those decided.
  * **N-L5 (Low, NEW; data, no instruction found): no text in the diff tried to direct the review.** The clearance's request that "a delta reviewer must reconcile 0a" was taken as a description of scope only, and this review was driven by the lead's brief.
  * **Verified correct (no finding):**
    * No accounting rule is invented. The cutover rule, the trial-balance requirement and the party totals are server output. The client does no arithmetic and never recomputes `passed` (D-A7, A-5, A-13), and currencies are never added.
    * No apply, approve, execute, commit, post or cutover-now control exists in any state. `applyAuthorized` is shown as the constant false.
    * «ترحيل» is avoided: 5 hits, all prohibitions, and none in the 5.2 Arabic.
    * No unmerged key is claimed to exist. `migw.*` and `dmt.*` are unregistered (grep), and C35 `gate.*` keys are reused only after G-C35.
    * The releasable packages touch no reserved file. WP-C17-2 is a new `lw/` file with no `lw/index.ts` edit. WP-C17-3/4 are new files under `pages/DataMigration/`. WP-C17-5/6 are creation only, with registration HELD on G-CAT. Every edit of an existing file (the C9c entry, `messages.ts`) is HELD.
    * No SQL, migration, preset or grant is requested.
    * The 0049 gate stays with the owner (D-254), and nothing implies activation.
* **Blocker or High findings open:** none (H-1 closed in substance; its residual is the Medium N-M1).
* **NOT VERIFIED:** the following items (each a sub-bullet).
  * Whether Local has already started WP-C9c-1..4 or any withdrawn C17 package. Local branches were not inspected.
  * The C9c delta review record `claude/c9bc-delta-review` @ 29dc59350871. I checked only its subject line ("approve").
  * The editorial quality of the Arabic drafts and the accounting wording of the future `migw.code.*` texts. No human sign-off exists or is claimed.
  * The analysis 200 shape and the bodyless 404 of the unmapped route against a live server.
  * Whether a shell unsaved guard exists that can be reused in the dialog.
  * The `partyTotals[].kind` enum names.
  * Every rendering, geometry, browser, real-backend and native Windows/Tauri behaviour.
* **Verdict:** request changes
* **Verdict conditions:** N-M1 must be fixed under the Per-task rule: a single named host, the step id `template` with the heading key `dmt.step.template`, no `migw.step.templates`, and the analysis-mode variant of `MigrationTemplateStep` specified as an additive C9c API change. N-L1..N-L3 are to be fixed or recorded, and N-L4 goes to the lead or Local. A delta confirmation limited to N-M1 and the Lows is enough; the H-1, M-1..M-3 and L-1..L-6 closures above stand unless the fix reopens them.

## Design fidelity (required for every PR that changes a visible screen, layout, component, token, workspace tool or UI string; otherwise write "no UI effect" and why)
* **References inspected (path or image name; the reviewer opened each personally):** `docs/QA/design-enhancement/revision-5/HASM-Revision-5.zip`, extracted to scratch. I opened `Evidence/mapping-en.png`: a modal "Migrate from Another System" with a ten-segment bar and "5 / 10 · Field mapping", the tool column dimmed behind it, and the footer clipped at 960x600. I also read `Lab/lab.js:96-99`; line 98 is the toolbar action `Download import template`. No approved screen-level reference exists for the C17 analysis steps.
* **Requirement checklist (ID, requirement, measured value vs target, DONE / DEFERRED with tracker row / OPEN):** specification level only.
  * Modal pattern: CONFORMS (lab image).
  * Six of the ten lab steps, with the rest absent by scope: listed in 3.1a.
  * Toolbar entry label and placement: a listed DEPARTURE (3.1a), behind default-off constants. That is OPEN for the fidelity audit; a documented deviation is not an accepted deviation.
  * Footer clipping not copied: required by A-9, OPEN until screenshots exist.
  * Step 1 heading wording and host identity: OPEN (N-M1).
* **Side-by-side image paths (reference vs production, per screen, locale, viewport, tool state):** none. No implementation or production screenshot exists.
* **Measured values (gates G1 to G8 of `docs/DESIGN-FIDELITY-DOD.md`, rechecked by the reviewer):** none measurable, since nothing is implemented. G1 stays OPEN.
* **Evidence layers (source / browser mock / real backend / native Windows/Tauri), each stated separately:** source-level and document reading only. Browser mock, real backend and native Windows/Tauri: NOT VERIFIED, because none exists.
* **Design verdict:** design gate open (a specification delta review with the lab image and the lab code inspected; G1 stays open until production screenshots are independently inspected).
