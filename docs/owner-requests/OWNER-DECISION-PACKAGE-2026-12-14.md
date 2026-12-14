# Owner decision package 2026-12-14 (consolidated; NOTHING here is decided, authorized, applied or merged)

Status: DRAFT for the owner, documentation only. Prepared on `origin/main` `e8f3a807` (merge of PR #816). Every "Recommended" entry is a PROPOSAL of the preparing agent taken from the cited source; it is not an approval (D-619: no blanket authorization; exact bytes only). Claude Cloud remains the lead; the lead decides the allocation table of section 5.

Labels: VERIFIED = read in a named file on the named ref. ESTIMATE = taken from `docs/PROGRESS-AUDIT-2026-12-14.md` (v2, ref `origin/docs/progress-audit-2026-12-14-v2`), unit "agent-hours of content" (section 8 items B-nn) or slices (T = 350). UNVERIFIED = could not be confirmed here. Source refs: `main` = this tree; `pkg-purch` = `origin/claude/pkg-purch`; `pkg-backup` = `origin/claude/pkg-backup`; `pkg-lic` = `origin/claude/pkg-lic`; `batch-int-2` = `origin/claude/batch-int-2`; `lw-inst` = `origin/claude/lw-m12-installer`.

How to answer: reply per id, for example `DP-01 A; DP-04 C; DP-17 authorize`, or "accept all recommendations except ...". For every exact-SQL or exact-diff item use the wording template in section 2 of that item. Any byte change or renumbering voids an authorization. The default when no answer is given is the status quo: the item stays disabled or fail-closed.

## 1. Executive table

Audit ids: OD-n = `docs/PROGRESS-AUDIT-2026-12-14.md` section 15. "Path" = Critical (on a chain that moves Alpha or Beta, audit section 10) or Deferrable. Effort = audit ESTIMATE of the work that starts or becomes activatable after the answer (not additive).

| ID | Decision (short) | Blocks | Unblocks (ESTIMATE) | Path | Recommended | Sitting |
|---|---|---|---|---|---|---|
| DP-01 | Export/view codes for LW-M14 (V-86: documentreports, reconciliation, stocktracking, numbering exports; allocations.view; flow; print families) | wiring of 8 LW-M14 route groups (V-85) | LW-M14 wiring (8 service registrations, 8 maps, 14 matrix rows) | Critical (Alpha usability) | Dedicated codes, none in an existing preset, privileged where the source says privileged | A |
| DP-02 | LW-M12 presets (8 codes in no preset) and open N-items (N-326 printing, N-320 reconciliation, N-321/AR-34 recurring) | M-A/M-B operational use; recurring, reconciliation close/decide | LW-M12 wiring and activation parts | Critical (Alpha usability) | Dedicated presets (D-254); privileged for mutating/recurring/publish/retire; answer N-items per section | A |
| DP-03 | LW-M6 report-designer codes `company.reportdesigner.{design,run,share}` and LW-M6 export codes | designer endpoints (answer 501 today), LW-M6 catalog change | 3.25 designer (4 slices, in 3.23/3.25 totals) | Critical (Alpha usability) | Three codes, in NO preset | A |
| DP-04 | M2b OQ-1: control account an opening receivable line must name | 3.27 receivable opening lines | B-09 about 14 h code (start now, fail-closed) | Critical (Beta) | C (both equal) | B |
| DP-05 | M2b OQ-2: preset of `company.migration.analyze` | 3.27 SQL bytes and hash | with DP-04 and DP-15 | Critical (Beta) | (a) dedicated privileged preset | B |
| DP-06 | CP-4a Q-CP4a-1..7 (partial invoice difference, E-5 link, kind 2 journal, GRNI equality, late landed cost, tax source, exact derivation) | 3.15 S6 SQL, S7 to S12, E-7/V-47 activation | B-07 about 40 h; B-11 about 37 h after it | Critical (purchasing chain) | Per item below; Q-CP4a-4 and -7 accept, others keep fail-closed until evidence | B |
| DP-07 | AR-35 / P11: inter-branch clearing mapping and approver | 3.22 mapping, posting, settlements | B-25 about 14 h; LW-M13 M-E mapping drafts | Beta (deferrable for Alpha) | AR-35 reading (mapping per company, maker-checker, no preset code) | B |
| DP-08 | 3.8C OQ-1: shape of the expiry-disposal account mapping (OQ-5 is a lead decision) | 3.8C S3c, S6 | B-26 about 14 h | Deferrable | Option recommended in the plan (see section) | B |
| DP-09 | 3.8D REVALUATION-CONTRACT RQ-1..16 and Q4 guard modification | 3.8D contracts | B-27 about 29 h | Deferrable until after Alpha | Answer RQs; decide guard diff by exact diff | B |
| DP-10 | D-595 wiring questions B8 and W-2/W-3/W-4 (licensing over-limit selection, scope) | L4b wiring | part of B-14 about 28 h | Critical (Beta) | Fail closed until a selection exists; free re-selection | B |
| DP-11 | D-214 posting gates: one staged activation instruction (order and evidence) | every posting activation 3.13 to 3.22 | B-19 about 112 h | Critical (Beta) | Staged consolidated instruction, each gate bound to its exact head | B |
| DP-12 | 4.1 S5 session revoke reason: schema change (widen CHECK to 0..3) plus MigrationGuard `DROP CONSTRAINT` allow path | P-IDENT recovery, S8, NC-S4 | B-13 about 24 h | Critical (Beta, identity) | Option A | C |
| DP-13 | Licensing SQL: `status_token` column set (L4a system 0049 draft), Trial counter (company 0076 draft), L4b selection tables, local floor, service schema | licensing activation, N1 persistence column | B-06/B-14 (60 h + 28 h) | Critical (Beta) | Authorize only after generators and the independent security re-review | C |
| DP-14 | M2b system migration 0049 exact hash (permission seed) | M2b permission | with DP-04/05 | Critical (Beta) | Authorize after DP-05, generator and number | C |
| DP-15 | S6 rev6 register SQL exact hash (company) | 3.15 S6 persistence, S12 | B-07 | Critical (purchasing) | Authorize only after generator, delta review, cluster run | C |
| DP-16 | Backup R1 (restore cutover persistence, system) and R2 (4.1 operations/authorization rows) | 4.3 slice 7, 8d-3 | B-29 about 14 h | Deferrable (Beta) | Authorize R1 exact SQL when presented; R2 needs a number first | C |
| DP-17 | LW-M12 recurring template migration and LW-M6 report-designer migration (company; Cloud drafts, no bytes yet) | recurring management; report designer persistence | part of LW-M12/M6 completion | Alpha-Beta | Decide N-321-1/2 and AR-34 first; drafts later | C |
| DP-18 | Installer exemption patch `PlanExecutionDisabledTests.cs` exact hash | 4.5 installer PR | B-16 about 32 h, B-17 about 90 h | Critical (Windows) | Authorize (merge only after Windows run) | D |
| DP-19 | Licensing CI: new workflow patch and step-2 required-check patch | licensing service tests in hosted CI | licensing activation precondition | Critical (Beta) | Authorize patch 1 now, patch 2 after first green main run | D |
| DP-20 | Protected diffs C-1 (generator `--check` steps), C-3 (SA-04/SA-05), C-5, C-6, LW-M12 stage 3 node tests (the DF-03 pin was authorized and merged in #808, no longer asked); `ci-change-approved` label | CI gates, 0072-0075 batch, geometry pin | B-15 about 30 h | Critical (Beta) | One consolidated authorization of exact diffs | D |
| DP-21 | Hosting of the central licensing service, key custody, code-signing certificate (OD-7) | 4.2 L5, 4.4, 4.5 E9 | B-14, B-36 | Critical (Beta) | Decide hosting option and signing approach once | E |
| DP-22 | Qualified Syrian accounting specialist and authoritative sources (V-13, V-48, D-609) | Production acceptance, R-01 | B-08 about 24 h prep | Critical for Production; long lead | Engage now for staged review | E |
| DP-23 | 4.5 E4-S1 installer layout questions (items 1 to 12) | 4.5 E5-E11 | B-16 | Critical (Windows) | Per D-544 secure fail-closed defaults | E |
| DP-24 | Linux server scope (B-18) and 5.1 reference environment | Linux tasks T-LNX-001..006 start (not LW-M15, strategy C-13); 5.1 | B-18 about 70 h; B-33 about 5 h plus environment | Deferrable (5.1); Linux scope needed to start | Confirm Linux scope now; environment by RC | E |
| DP-25 | Activation instructions 4.3-ACT, CUTOVER-ACT, REL-ACC; retention legal basis D-600; V-10/V-11 approver mechanism; V-12 | Beta/RC activations | none now | Deferrable | Defer, stay fail-closed | E |

## 2. Decision sections

### DP-01 LW-M14 view/export permission codes (audit OD-9; `docs/VERIFICATION-BACKLOG.md` V-85, V-86 on `batch-int-2`)
Issue. LW-M14 delivered report endpoints that are NOT wired. They currently fall back to existing view permissions as a TEMPORARY export boundary. V-86 asks the owner to decide each new code. Nothing is granted and `PermissionCatalog.cs` is unchanged.
Options per code (V-86): `company.documentreports.export` (branch scope; today commercialdocs.view plus sales/purchasing view); `company.reconciliation.export`; `company.stocktracking.export` (privileged, warehouse scope); `company.numbering.export`; `company.allocations.view` (today `company.receivables.view`); optional `company.commercialdocs.flow`; optional per-family print codes (today `company.printtemplates.print` plus family view). For each: new dedicated code, keep the existing rule, or none.
Recommended (PROPOSAL, D-254 practice; D-096 when in doubt privileged): create the four export codes, `company.allocations.view` and `company.commercialdocs.flow` as dedicated codes in NO preset, `stocktracking.export` privileged; keep the per-family print codes OPTIONAL and out for now (existing rule stays, fewer codes). Reasoning: no widening of Company Administrator since D-254; exports leak more data than views.
Risks. More codes means more preset/translation/pin churn; keeping the temporary boundary means anyone with the view code can export.
Answer needed: per code `new` / `keep existing rule` / `drop`, and for each new code privileged yes/no.
After: a PermissionCatalog and migration PR follows ONLY for granted codes (V-86); then wiring of the eight registrations and eight maps (V-85), endpoint-matrix rows, PostgreSQL facts via `cloud-validate.sh`. A preset migration, if any, is its own exact-hash authorization (section DP-17 style).
If deferred: all eight LW-M14 route groups stay unmapped.
Note: LW-M13 permission requests: no separate LW-M13 owner-request document was found on main or `batch-int-2`; V-68 (`MigrationTemplateEndpoints` gated by `company.imports.upload`, a D-048 default) asks Cloud/owner to confirm that default. UNVERIFIED whether further LW-M13 code requests exist (M-D/M-E purchase endpoints are unwired, V-67).

### DP-02 LW-M12 presets and N-items (`docs/owner-requests/LW-M12-OWNER-REQUESTS.md` section 3)
Issue. Eight new codes are in no preset (`company.printtemplates.*`, `company.reconciliation.{import,match,review,acknowledge}`, `company.recurring.{view,retry}`); nobody holds them. Recurring, reconciliation and publish/retire are privileged candidates.
Options. A dedicated preset per family; B add to existing roles (contrary to D-254); C leave unassigned (current).
Recommended: A, mutating/recurring/publish/retire privileged; the preset migration is its own exact-hash request (not drafted).
Open N-items (each keeps behaviour disabled): N-326-1/3/7/8 print vocabulary, paper sizes, barcode set, final-only printing; N-326-9/10 account label (account ids printed until a label provider exists); N-320-2..5, V-37, 0074 reconciliation close/decide and the statement source store (import answers 501); N-321-1/2 and AR-34 recurring auto-approval and retry (manual retry answers 501); TR-4.6-BUNDLE-AUDIT-APPROVAL (support bundle may read the system database); OD-PERF (stage 3 thresholds are proposals, no reference-hardware run). Recommended answer for each: UNVERIFIED (the source gives no recommendation; the lead should attach the independent-review text before presenting).
Answer needed: preset choice A/B/C; each N-item answer or "keep disabled".
After: Cloud drafts the preset migration and, after N-321-1/2 and AR-34, the recurring template migration (DP-17).
If deferred: LW-M12 printing, reconciliation and recurring stay unusable by anyone.

### DP-03 LW-M6 report designer codes (`docs/owner-requests/LW-M6-CATALOG-REQUEST.md`)
Issue. Constants exist; `PermissionCatalog.cs` must match: `company.reportdesigner.design` (save, version, unshare, disable own), `.run` (list/read/run/export), `.share` (share with the company); company scope.
Options: three codes in no preset (requested); or fold into an existing preset.
Recommended: as requested, no preset, Company Administrator not widened. Running additionally needs the base report's own permission (enforced by producers).
Answer: confirm the three codes and "no preset". Also decide whether the LW-M6 export codes follow DP-01's rule (UNVERIFIED which export codes LW-M6 itself added).
After: Cloud edits the catalog, pin tests, AR/EN permission translations; production `AccessDesignerAccess` replaces the test double. The designer still answers 501 until DP-17 (report designer persistence migration, `docs/owner-requests/LW-M6-MIGRATION-REQUEST-1.md`) exists.
If deferred: designer endpoints stay 501 and un-testable with real roles.

### DP-04 M2b OQ-1: control account of an opening receivable line (`docs/PHASE-3.27-M2B-DESIGN.md` section 10, decision 1)
Issue. Invoices debit only the commercial-mapping receivable account; the customer role `ControlAccountId` is posted to by nothing and only guards cash vouchers; an opening item has no document type.
Options: A customer role account; B mapping account; C both equal and equal for every receivable-creating document type.
Recommended: C (already the drafted default; strictest, fails closed). Implication: a company whose customer role account differs from the mapping receivable account cannot accept receivable opening lines until aligned; payables, inventory and other lines are unaffected.
Risks: A can mismatch later receipts and allocations; B leaves the cash-voucher guard unprotected for that account.
Answer: `OQ-1 = A | B | C` (no professional sign-off is claimed by any option).
After: M2b code (B-09, about 14 h) proceeds; activation of receivable opening lines follows the answer.
If deferred: code can start with option C as fail-closed default; receivable opening lines refused.

### DP-05 M2b OQ-2: preset of `company.migration.analyze` (same section, decision 2; `docs/owner-requests/3.27-M2B-PERMISSION-SQL-REQUEST.md` section 4)
Options: (a) dedicated preset `migration-analyst` (role id `5c1b0f6e-0000-4a00-8000-00000000000e`), PRIVILEGED (mandatory MFA), assigned to nobody; (a2) same preset not privileged; (b) add to Company Administrator (different SQL and hash; widens an existing role).
Recommended: (a). Reasoning: D-254 (existing roles not widened), D-096 (when in doubt privileged), D-578 (M4 duty separation needs dedicated codes); the analysis receives opening financial files and chart/party/item configuration. Implication: adds resource `company.migration` to `PrivilegedResources` (`Access/PrivilegedAccess.cs`).
Answer: `OQ-2 = (a) | (a2) | (b)`. Any answer other than (a) changes the SQL and the hash.
After: DP-14 (exact hash) after generator and number.
If deferred: no analysis permission can be seeded; M2b stays fail-closed.

### DP-06 CP-4a Q-CP4a-1..7 (`docs/PHASE-3.15-CP4A-S6-REV6-AND-OWNER-REQUESTS.md` section 7 on `pkg-purch`)
Issue and interim (all fail-closed today):
1. Partial supplier invoice whose net differs from the proportional receipt share: what is posted (variance account, valuation adjustment, refusal)? E-7 forbids write-off but states no posting rule. Interim: refused `value_differs_from_receipt_valuation`. Recommended: keep refusal until the accounting specialist (DP-22) rules; UNVERIFIED that a better option exists.
2. E-5: which fact is the receipt recognition journal's effective date and how it links to a receipt line (journal entry date, or a sealed link row). Interim refused `receipt_recognition_unknown`. Recommended: a sealed link row (needed because no sealed receipt-line to recognition link exists, finding (d) of the audit section) UNVERIFIED as owner preference.
3. S8-2/V-43: kind 2 rows: who posts the uninvoiced-return journal (purchasing or stock engine), source key/event, binding like kind 1, what proves an ambiguous lineage. Interim kind 2 refused.
4. R6-2: accept NET debit equality on the declared GRNI account as the E-3 component reconciliation (alternative: debit-side equality). Recommended: accept (design choice, review requested).
5. V-45: late landed cost replay/adjustment policy (D-258) and linked documents of E-3. Interim `late_charge_not_supported`.
6. E-2/E-9: authoritative tax source, effective-dated rules, rounding, recoverable split. Interim everything taxed refused (D-602 PENDING-EVIDENCE).
7. Switch share arithmetic to `ExactReceiptValuationDerivation` (equals SQL on every vector). Recommended: yes.
Answer: per question, accept the recommendation, give a rule, or "keep fail-closed".
After: Cloud presents the S6 design revision and exact generated SQL (DP-15); S7-S12 backend (B-07 about 40 h) proceeds; 3.16 sales (B-11 about 37 h) follows.
If deferred: purchasing chain stays inert; no SQL hash can be requested.

### DP-07 AR-35 / P11 clearing mapping and approver (`docs/OWNER-DECISIONS-FINAL-2026-12-10.md` P11)
Issue. SOURCES CONFLICT: P11 says "none authoritative (AR-35 is a playbook ENG proposal)" and "3.22 waits"; `docs/INTEGRATION-STATUS.md` (2026-12-14, CLEARING-BALANCE-MOVEMENT) says the mapping and approver are still open; `docs/OWNER-DECISION-REPORT-2026-12-13.md` lists "3.22 clearing mapping (2026-12-11 P11)" as decided. Treated here as OPEN.
Options: mapping per company with maker-checker (AR-35); other.
Recommended: AR-35 reading (mapping per company, maker-checker, no preset code).
Answer: confirm AR-35 reading and name the approver rule, or state that P11 is already decided and where.
After: 3.22 mapping, posting, settlements (B-25 about 14 h) and LW-M13 M-E purchase accounting mapping drafts.
If deferred: 3.22 posting waits; Alpha unaffected.
Note: the 2026-12-14 clearing-balance MOVEMENT semantics are DECIDED and not re-asked (section 4).

### DP-08 3.8C OQ-1 expiry-disposal account mapping (`docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md` line 180; D-256 CQ-16)
Issue. The owner chose a dedicated company-configured expiry-disposal account mapping with refusal until it and its tests exist; the shape is unsettled. Options listed in the plan (a) onward (text truncated in this read: UNVERIFIED beyond (a) "an extra optional counteraccount pe..."). Recommended: take the plan's recommendation (UNVERIFIED which letter; read `docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md` lines 180-184 when presenting). OQ-5 (S6 sequencing) is a lead decision, not asked.
After: S3c and S6 (B-26 about 14 h). If deferred: expired-stock disposal exit stays unbuilt.

### DP-09 3.8D REVALUATION-CONTRACT RQ-1..16 and Q4 guard (register REVALUATION-CONTRACT, 3.8D-Q1..Q5; D-199, D-255)
Issue. Contract PROPOSED (RQ-1..16 open; RQ-9 proposes a lineage-preserving outflow/inflow approach); revaluation execution CLOSED; Q4 guard modification direction exists but is not an authorization for an unrestricted guard change.
Options: answer RQs (and later authorize the exact guard diff); or explicitly defer scope (owner's alone; changes Release 1 scope).
Recommended: answer; present the guard diff as an exact diff in DP-20-style request. Per-RQ recommendations: UNVERIFIED here.
After: B-27 about 29 h (Opus review). If deferred: 3.8D remains closed.

### DP-10 Licensing D-595 wiring questions (`docs/PHASE-4.2-D569-BLOCKER-AUDIT.md` on `pkg-lic`, B8 and W-2..W-4; D-595 option A is DECIDED)
Issue. (B8) behaviour of option A before any company selection exists (currently fail closed, none writable); free re-selection versus cooldown. (W-2) CreateBranch/CreateWarehouse are company-scoped; (W-3) CreateOrEnableUser company-scoped, system-level user needs the call site to decide; (W-4) RestoreOwnBackup stays always allowed and unscoped (design reading L10), so a non-selected company's own backup can be restored.
Recommended: fail closed until a selection exists (the safest present behaviour); free re-selection with audit; confirm W-2 company-scoped; W-3 and W-4 UNVERIFIED (confirm against D-595 at wiring).
After: L4b wiring slice (part of B-14). If deferred: licensing wiring stays blocked (it is also blocked by D-569, DP-13).

### DP-11 D-214 posting-gate opening (audit OD-1; `docs/DECISIONS.md` D-214, D-259)
Issue. Posting stays closed until recorded independent accounting and security reviews; each activation PR needs an explicit owner instruction.
Options: A one consolidated activation instruction with a staged order (3.14 vouchers/transfers, 3.13 effects, purchase, sales, receipts/payments, cheques, clearing), each gate only after its review record is bound to the exact head; B an instruction per gate; C keep closed until V-13 professional validation.
Recommended (audit): A with the evidence discipline of B; C only as a Production condition.
After: B-19 about 112 h staged. If deferred: nothing posts; Beta impossible.

### DP-12 4.1 S5 session-revoke reason (`docs/owner-requests/4.1-S5-MFA-RECOVERY-REQUEST.md`, merged on main)
Issue. Spec `docs/PHASE-4.1.md` section 6 item 3 requires a NEW revocation reason `MfaRecovery`; check `k_47a2a2e9` on the session table refuses reasons above 2, and `MigrationGuard` has no `DROP CONSTRAINT` allow path (`SystemDatabase/MigrationGuard.cs:44-56, 137, 154`), so even an authorized widening cannot load.
Options: A widen CHECK to 0..3 by a system migration (+ protected guard change allowing ONE named `DROP CONSTRAINT`, D-485 shape); B reuse `Administrative` (1) with the cause only in audit (deviates from spec; needs a recorded deviation); C hard-delete session rows (not recommended); D do nothing.
Recommended: A. Draft SQL (placeholder names, hand-written, NOT final): sha256 of the two-line draft `1a5cb987fe1721ac56775e1b0ceb2ae56d2bed7395fdfa1560fd013bace6ba8a` (identifies the draft only; the generated file has an opaque constraint name and a new hash). If the owner prefers no guard change: B with a recorded deviation.
Answer: `S5 = A | B | C | D`; and for A: instruct the protected MigrationGuard change by exact diff when presented (DP-20 batch), then the exact SQL hash (sitting C).
After: P-IDENT package (offline recovery, B-13 about 24 h) starts; S8 and NC S4 follow.
If deferred: lost-authenticator recovery stays unbuilt.
Also open (D-3, D-597): form of runtime INSERT on the read-receipt table for NC mark-read: no recommendation, evidence missing (`docs/OWNER-DECISION-REPORT-2026-12-13.md`).

### DP-13 Licensing SQL (`pkg-lic`: `docs/PHASE-4.2-D569-BLOCKER-AUDIT.md` B3, B5, B6)
Issue. Persistence needs owner exact-SQL: system 0049 draft `docs/drafts/0049_system_licence_state.sql.draft` (rev3 design-stage sha256 `4f6aa31c549947d09041a06d661bc25b062302341665ff3a054c8324d874f221`, with `status_token` and `status_token_issued_at`, the persistence column for the N1 fix); company 0076 Trial counter draft (rev3 design-stage sha256 `0417e8097bcea25524f9735de5aa3cdb4d6cd4adeaba65e575b6ae8da218cb5b`); L4b registry/selection tables and local floor file (`docs/evidence/lw-m2/phase-4.2/MIGRATION-REQUEST-1.md`); licensing service schema 0001; int32 serial versus 64-bit (B6). These hashes are NOT final and are NOT requests (index `docs/MIGRATION-AUTHORIZATION-INDEX-2026-12-11.md` line 107: "no authorization requested"). The D-569 activation blocker stays until B1 (independent exact-head security re-review incl. L4b/L4c) is recorded; the Opus review found N1/N2 Mediums, fixed on `pkg-lic` in code.
Recommended: do NOT authorize now; authorize only after (1) generators with `--check`, (2) opaque-name generated files and grants (runtime role must not own tables), (3) independent exact-head re-review of the final head (the head `f6cdd271` has no review record that was readable: UNVERIFIED). Which tables are system versus company for L4b is UNVERIFIED.
Answer needed now: none beyond "agreed sequence"; later per file the template of section 3.
After: B-06 (60 h) completion, then B-14 (28 h). If deferred: licensing stays inert and OFF.

### DP-14 M2b system migration 0049 (`docs/owner-requests/3.27-M2B-PERMISSION-SQL-REQUEST.md`)
File `docs/owner-requests/3.27-M2B-0049_system_migration_analysis_access.sql.draft`, 2008 bytes, sha256 `80c9023720924c67c2a84f4faf69d53ed1e298c2d03b3c8096e627432c2dee36` (re-computed in this package: match). One role row and one permission row, no GRANT, no DROP, forward-only; plus a separate `ApprovedTriggerSwitches` entry (a safeguard change needing its own security review).
Valid only if: DP-05 = (a); system number allocated (section 5); a deterministic generator `tools/schema/system-0049-*.cjs` with `--check` exists (this CHANGES the header bytes and the hash, which is then re-issued) or the owner explicitly waives the generator and authorizes the hand-written text; third independent accounting review of revision 3 exists. The hash above is therefore NOT presentable for authorization yet.
Template (use only once the preconditions hold and the hash is re-issued): "I authorize exact bytes sha256 `<re-issued hash>` of system migration `<final number>_system_migration_analysis_access.sql`, with the matching ApprovedTriggerSwitches entry." Any byte change or renumbering voids it.
After: code for `PermissionAction.Analyze`, catalog resource, `PresetRoles.MigrationAnalystId` and parity test. If deferred: M2b analysis permission cannot exist.

### DP-15 3.15 S6 revision 6 register SQL (`docs/PHASE-3.15-CP4A-S6-REV6-AND-OWNER-REQUESTS.md` section 2, `pkg-purch`)
File `docs/drafts/company-supplier-invoice-clearing-register-rev6.sql.draft` (353 lines, 45598 bytes), sha256 `861463f4953688e5358b5e5db265bd9f2cee72627ddfeeaaab88780e58472abf` (recomputed from `pkg-purch`: match). It is a LOGICAL-name draft: after the owner authorizes the DESIGN, a generator writes the real numbered file and a NEW hash is presented for the exact-SQL authorization (ODP-01 B). Superseded and never to be authorized: rev5 `ca307d1892c3fdfc6b034ae7e5082fd2749977259822bc707e739c3c61c400fa`; earlier rev6 hashes `11d4569a...18b1` and `2c91b112e6a5c8ed5ac1e1a99fa6b4889b77bc10fe4237b04f659c4fe508d6ba`.
Gates before the exact-SQL request: generator, independent delta review, execution of rev5's 77 cases and 9 mutants plus the new cases C31..C40 on a real cluster (NOT VERIFIED today: no cluster run was made), C#-versus-SQL parity of new columns. Also depends on DP-06 answers (Q-CP4a-3/-4).
Template (design stage, now possible): "I approve the S6 revision 6 DESIGN of `docs/drafts/company-supplier-invoice-clearing-register-rev6.sql.draft` (sha256 861463f4953688e5358b5e5db265bd9f2cee72627ddfeeaaab88780e58472abf) as the basis for the generated migration; this is NOT an SQL authorization." Template (exact stage, later): "I authorize exact bytes sha256 `<generated hash>` of `<number>_company_supplier_invoice_clearing_register.sql`."
After: S6 persistence, S12 facts, S7-S10 wiring (E-7 stays fail-closed). If deferred: S6 stays inert.

### DP-16 Backup R1 and R2 (`docs/owner-requests/CP-9A-BACKUP-OWNER-REQUESTS.md` on `pkg-backup`)
R1: one SYSTEM migration (additive): table `restore_cutover` (append-only, guarded transitions, UNIQUE on approval request id), company registry state check gains `Restoring`, `backup_retention_pin` kind check gains kind 3 `lost_tail_evidence`. No SQL bytes exist yet; the lead allocates the number, Cloud drafts, the owner authorizes exact SQL. R2: operations `backup.destination.retire|attest|confirm_independence` need entries in the closed `ApprovalOperation` enumeration and rows in the S4 authorization table (PRIVILEGED, no preset, D-096); if a data row is needed a number is required first. R3: accounting review of the lost-tail table (`KnownNonAccountingTypes` is empty, every lost event refuses); "advance and void" numbering and "re-apply live closures" not built. R4/R5: activation gates unchanged (DP-25); registry raise `BackupRetentionTests` 12 to 13 is routine DP-02 bookkeeping needing lead validation.
Recommended: authorize R1 exact SQL once drafted and generated; R2 after allocation. Answer now: none; this is the pre-announcement of two future hashes.
After: slice 7 persistence (B-29 about 14 h). If deferred: `RestoreSafeguards.CutoverAvailable` stays false.

### DP-17 Company migrations without bytes yet: LW-M12 recurring template and LW-M6 report designer
LW-M12 (`docs/owner-requests/LW-M12-OWNER-REQUESTS.md` section 1): durable `recurring_template`, `skipped` run status, `paused_at/by`; Cloud drafts the SQL only after N-321-1/2 and AR-34 (DP-02). LW-M6 (`docs/owner-requests/LW-M6-MIGRATION-REQUEST-1.md`): `ReportDesign` (mutable header, guard) and `ReportDesignVersion` (insert-only, sha256 guard), runtime grants SELECT/INSERT/UPDATE with no DELETE, audit event ids 1114..1119 to allocate; Class A candidate (new tables only). Local never authors migrations. Nothing to authorize now; the owner will receive exact hashes later. Answer needed now: only the DP-02 N-321/AR-34 answers and the DP-03 codes.
If deferred: recurring management and report designer persistence stay absent.

### DP-18 Installer exemption patch (`docs/owner-requests/PLAN-EXECUTION-INSTALLER-EXEMPTION-PROTECTED-CHANGES.patch` on `lw-inst`; request `PLAN-EXECUTION-INSTALLER-EXEMPTION-REQUEST.md` there)
NOTE: the patch file is NOT on `main`; it lives on `origin/claude/lw-m12-installer`. sha256 recomputed from that ref: `fb900110a3b8d13368cc4007a365467e92c0a0e636bbb50bdaee88d50d1ee86e` (match, revision 3). Protected test change to `tests/integration/Hasm.Database.IntegrationTests/PlanExecutionDisabledTests.cs`: exact-type exemption of `Hasm.Infrastructure.Installer.Execution.InstallExecutor` and `Hasm.Infrastructure.Installer.Uninstall.UninstallExecutor`, a transitive callee pin, a new fifth `[PostgresFact]`. Review: `docs/review-records/installer-exemption-patch-review.md` (round 3 after revisions 1 `02d940ad...` and 2 `db27a3e4...` were returned). Sequencing: test patch, the DP-02 registry commit (`PlanExecutionDisabledTests` 4 to 5, header 3397 to 3398) and the installer types land TOGETHER in the installer PR; never alone on main. NOT VERIFIED: execution of the new test on PostgreSQL. Merge condition (PRE-MERGE-TARGET-VALIDATION): the Windows adapters do not exist yet, so the installer PR cannot merge until a passing Windows run is recorded.
Recommended: authorize (it only enables the installer PR; merge is separately gated).
Template: "I authorize exact bytes sha256 fb900110a3b8d13368cc4007a365467e92c0a0e636bbb50bdaee88d50d1ee86e (PLAN-EXECUTION-INSTALLER-EXEMPTION-PROTECTED-CHANGES.patch, revision 3) to be applied in the installer PR."
After: installer PR can be assembled (B-16 about 32 h); Windows validation (B-17 about 90 h) needs the owner VM. If deferred: installer stays unmerged.

### DP-19 Licensing CI (`docs/PROTECTED-CHANGE-REQUEST-LICENSING-CI.md` on `pkg-lic`)
Two protected diffs: (1) `docs/protected-diffs/licensing-tests-ci.patch` adds `.github/workflows/licensing.yml` with job `licensing-service-tests` (73 tests at that commit; the licensing service suite and the service side of the golden vectors run in NO hosted check today, review finding M1); (2) follow-up `licensing-tests-ci-step2-required-check.patch` after patch 1 has run green on main (adds the required-check manifest entry and the `check-docs.js` mapping). Verified by the author: `git apply --check` of both and `check-docs.js` pass; NOT run: `ci-guard.js`, the workflow itself. The hashes of both patches are not printed in the source (UNVERIFIED); the lead must compute them from the exact head when presenting.
Recommended: authorize patch 1, then patch 2 after the first green run. Template: "I authorize exact bytes sha256 `<hash>` of `docs/protected-diffs/licensing-tests-ci.patch`" (and later the same for the step-2 patch); the owner applies the `ci-change-approved` label.
After: licensing service tests gate hosted CI (precondition for any activation). If deferred: licensing wiring/activation stays forbidden.

### DP-20 Consolidated protected diffs and the label (D-590; `docs/OWNER-DECISION-REPORT-2026-12-13.md`, `docs/OWNER-DIRECTIVE-RECORD-2026-12-13.md`)
Items, each approved IN PRINCIPLE, exact diff presented separately (V-38): C-1 generator `--check` steps for 0072-0075 in `backend.yml` (2 of 4 already authorized; `docs/protected-diffs/generator-check-steps-batch3-8.patch` exists on `pkg-lic`, hash UNVERIFIED); C-3 SA-04 (pin Actions to SHA) and SA-05 (Rust audit plus Dependabot) patches; C-5 V-14 MigrationGuard L-1/L-2 hardening (include in the next guard change, i.e. together with DP-12 A); C-6 A13 pin-removal commit label; DF-03 pin `content.w` 1680 to 1738 (owner-authorized 2026-12-14, PR #799, to be folded into `claude/ui-f1-f6-integration`, label by the owner only); LW-M12 stage 3 node tests in `backend.yml` (`tools/loadtest/tests/stage3-{foundation,writes,mixed,contention,step,bulkseed}.test.js`, 97 tests). The `ci-change-approved` label is applied by the owner, never by an agent. C-4 (V-52) and C-7 are not in this batch (C-7 deferred until LS-001).
Recommended: one sitting in which the lead presents every exact diff with its sha256 (not yet computed in this package: UNVERIFIED) and the owner replies per diff.
Template: "I authorize exact bytes sha256 `<hash>` of `<patch path>`" per diff.
After: 0072-0075 integration batch, geometry pin, supply-chain gates (B-15 about 30 h). If deferred: those PRs stay unmerged.

### DP-21 Licensing hosting, key custody, signing (audit OD-7; `docs/LICENSING-AZURE-OPTIONS.md` status PROPOSAL; D-569; `docs/PHASE-4.5-EARLY-PREVIEW-PLAN.md` E9)
Issue. Hosting of the central service and key custody (Azure options are a PROPOSAL, nothing deployed); production key generation; customer issuance; the signed allow-list distribution (L4); code-signing certificate for installers and updates ("an owner matter", E9).
Options: adopt or modify the options document; procurement route for the certificate.
Recommended: decide the hosting option and the signing approach once; D-569 remains the technical gate. Which Azure option: UNVERIFIED (not read in full).
After: 4.2 L5 onward (6 slices), 4.4 signing, E9 (B-14 about 28 h, B-36 about 14 h). If deferred: no activation, no signed packages; Beta blocked.

### DP-22 Accounting specialist engagement (audit OD-2; V-13, V-48, R-01/D-550, D-609, D-472)
Issue. Professional validation by a qualified Syrian accounting specialist and the authoritative sources; no external source is readable from the environment. Options: A engage now for staged review; B engage at RC; C drop (contradicts D-472, not offered).
Recommended: A (preparation of the consolidated package about 24 agent-h; calendar lead time weeks, B-08). Also covers D-600 retention legal basis, V-12 rounding reconciliation mechanism and E-9.
Answer: engage yes/no, date, sources supplied.
If deferred: Production acceptance impossible; Alpha unaffected.

### DP-23 4.5 E4-S1 installer layout questions (register OWNER-2026-12-10-E4-S1-OPEN-QUESTIONS; `docs/PHASE-4.5-E4-INSTALLER-LAYOUT.md` section 12 items 1 to 12)
Twelve questions: owner SYSTEM/Administrators rule on every area; service-account maxima and attachment subdirectory scoping; minimum Modify for SYSTEM/Administrators on the Program tree; CREATOR OWNER and ALL APPLICATION PACKAGES inheritance; per-user profile roots (refused); preserved data-set marker; reparse-point probing; explicit data removal never offered; data-root ancestor ACL rights; service-account SID source; Logs stricter than E2; handle-based deletion. Owner decision D-544 (2026-12-10: secure fail-closed defaults, preserve all customer data, no user-profile roots, no data removal in Release 1, least-privilege ACLs, verify SID and reparse points on real Windows, handle-based deletion) already answers the direction; concrete solutions for Q4, Q6, Q9, Q11 are implemented. Which recommendation applies to each remaining item: UNVERIFIED (the source document has it; this package does not restate it).
Recommended: "accept the recommendations of section 12 consistent with D-544", item by item.
After: E5-E11 (B-16). If deferred: installer stays at the fail-closed helper.

### DP-24 Linux server scope and reference environment (audit OD-14; `docs/RELEASE-FORECAST-2026-12-04.md`, ARCHITECTURE.md line 39)
Issue. B-18 Linux server and operations package (the audit called it LW-M15; the prepared LW-M15 package is the API/CLI reference, see docs/strategy/RECONCILIATION-LOG.md C-13) (about 70 h, Local) needs scope confirmation; 5.1 needs a reference environment (8 vCPU, 32 GB, 500 GB SSD) and reference data. Recommended: confirm Linux scope now (it unblocks the Linux tasks T-LNX-001..006); provide the environment by RC. Deferred: 5.1 real run (B-33) and the Linux tasks.

### DP-25 Activations and release-time items (audit OD-12, OD-13, OD-15)
4.3-ACT automatic backup deletion (D-137), CUTOVER-ACT (D-081, D-144), REL-ACC (D-088: encrypted backups tested), V-10/V-11 independent approver identity and workflow-file protection (D-599 release blockers; a second account and an organization were rejected on 2026-12-04, so the mechanism is undefined), D-600 retention legal basis (PENDING-EVIDENCE), V-12. Recommended: defer all, keep fail-closed; the owner defines the V-10/V-11 mechanism once before RC. Nothing starts or stops because of this item now.

## 3. Sittings (ordered by unblock value; at most five)

| Sitting | Contents | Needs | Unblocks |
|---|---|---|---|
| A (about 20 minutes): permission/preset/export codes | DP-01, DP-02, DP-03 | answers only; no SQL, no protected file | wiring of 8 LW-M14 route groups and LW-M12/M6 permission catalogs; operational use of the wired APIs (Alpha usability) |
| B (about 30 minutes): accounting policy | DP-04, DP-05, DP-06, DP-07, DP-08, DP-09, DP-10, DP-11 (and the 3.8C/AR-35 items) | answers; professional validation is NOT claimed by any answer | M2b code and later activation, purchasing chain S6-S12 and 3.16 (about 77 h), 3.22 (14 h), 3.8C S3c, 3.8D, licensing wiring, staged D-214 activation |
| C (about 15 minutes, only the items whose gates already hold): SQL authorizations | DP-12 (decision), DP-14, DP-15, DP-13, DP-16, DP-17 | exact-hash templates below; ONLY after each item's stated preconditions (generator, independent review, number) | identity recovery (24 h), M2b, S6, backup slice 7, licensing persistence |
| D (about 20 minutes): protected files and CI | DP-18, DP-19, DP-20 | exact-diff hashes presented by the lead; the owner applies the `ci-change-approved` label | installer PR, 0072-0075 batch, geometry pin, supply-chain gates, licensing CI |
| E (owner calendar items): platform and release | DP-21 to DP-25 | procurement/engagement decisions, owner VM | Windows readiness (B-16/B-17 about 122 h), licensing activation, signed packages, Production acceptance |

Suggested order by value: A, B, D, C, E (A and B need no hashes and unblock the most wiring; D and C should be held until the lead has the generators, hashes and review records ready; E has long lead times and should be started in parallel as calendar items, not as a sitting).

Section 3 template wording for exact-SQL or exact-diff items: "I authorize exact bytes sha256 `<hash>` of `<path>` (`<commit or ref>`)." One line per file. The owner never authorizes by number alone; the agent recomputes the sha256 of the bytes on the named commit and records the match before acting.

## 4. Already closed (do NOT ask again; sources: `docs/INTEGRATION-STATUS.md` register, `docs/OWNER-DIRECTIVE-RECORD-2026-12-13.md`)
- A-1/A-2 exact authorization: 0072 rev8 (D-586, sha256 prefix `0c14d690...c3d94c`) and 0074 rev5 (D-587, `73003859...479c5b`); sequence 0072, 0073, 0074, 0075 (all on main); Q3 = B (V-35); V-36 conditions accepted.
- D-1 = A (D-595 option A licensed over-limit); D-2 M-1 = B, M-2 = A, M-3 = B (D-596); D-4 push design (D-598); D-5 V-10/V-11 stay release blockers (D-599); D-3 mark-read approved in principle (exact GRANT separate, DP-12 note); D-6 retention PENDING-EVIDENCE (D-600).
- E-1 Q-S6-1 = B (D-601); E-3 Q-S6-7 = C (D-603); E-4 Q-S6-3..6 (D-604); E-5 (D-605); E-6 (D-606); E-7 partial-invoice policy wanted (D-607); E-8 = A (D-608); E-2 and E-9 PENDING-EVIDENCE (D-602, D-609).
- F-1 to F-6 (D-610 to D-615), 2026-12-14 F-3 dynamic Information Panel height, F-4 cash-voucher reference baseline; DF-03 pin authorization; native Windows/Tauri acceptance deferred to RC1 (D-626).
- B-1..B-4 (NC assumptions D-616, Codex baseline D-617, activation gates closed D-618, no blanket authorization D-619); G-1..G-7 (Local SDK actions, `local_workers_enabled` false, D-620 to D-625).
- C-2 CLAUDE.md agent-count edit (MERGED #771); C-7 deferred until LS-001 (D-594); PRE-MERGE-TARGET-VALIDATION applied (#803, patch sha256 `f11f561d00162a2a8195e27f43442c953bedd9daaedda122bf69058d5c47b8d7`); Broker DISCONTINUED (2026-12-14); binary-file policy (staged); installer split (2026-12-14); clearing-balance MOVEMENT semantics (2026-12-14).
- 0047 and 0048 exact bytes authorized (OWNER-2026-12-11-MIGRATIONS-BATCH3); data-migration package answers (D-392) not reopened; O-3/O-5 answered per register.
- Items in the register tool's "needs_review" list that are historical remarks (e.g. OWNER-2026-11-*, 2026-12-02..07 rows) were not read in full here and are NOT re-asked (UNVERIFIED that none still carries a live question; the audit read the ones named above only). The S3e zero-amount receipt question (register S3E-ZERO-AMOUNT-2026-12-04, D-422) shows as OPEN in `hasm-query owner-open`; whether later decisions (D-528 and related) answered it was NOT checked: lead to confirm before presenting.

## 5. Migration number allocation (PROPOSAL, LEAD TO DECIDE; nothing allocated by this document)
Main holds system 0001-0048 (0048 = `0048_emergency_flag.sql`) and company 0001-0075 (0075 = `0075_company_print_templates.sql`), VERIFIED by directory listing. Numbers follow merge order and a renumbering voids any hash that contains the number, so the final allocation must be recorded in `docs/INTEGRATION-STATUS.md` (row `ALLOC-SYSTEM-0049-M2B-2026-12-14` is PROPOSED) BEFORE any hash is presented.

| Number | Candidate | Source | Status / conflict | Proposal |
|---|---|---|---|---|
| system 0049 | 3.27 M2b `migration-analyst` preset (draft sha256 80c90237...2dee36) | `docs/owner-requests/3.27-M2B-PERMISSION-SQL-REQUEST.md` | CONFLICT with L4a licence state draft (`docs/drafts/0049_system_licence_state.sql.draft`) | allocate 0049 to M2b (smaller, nearer authorization; L4a already marks its number PROVISIONAL) |
| system 0050 | 4.2 L4a licence state (status_token) | `docs/drafts/0049_system_licence_state.sql.draft` | renumbered; later than D-569 gate | 0050, final only after DP-13 gates |
| system 0051 | 4.1 S5 session revoke reason widening | DP-12 A | needs the guard change first | 0051 |
| system 0052 | 4.3 slice 7 cutover persistence R1 | `pkg-backup` request | no bytes yet | 0052 |
| system NNNN | R2 authorization rows (only if a data row is needed); L4b system tables (if any); licensing service schema is a separate service database | R2, DP-13 | UNVERIFIED whether system or company | reserve when drafted |
| company 0076 | 4.2 L4a Trial counter | `docs/drafts/0076_company_trial_counter.sql.draft` | no conflict with M2b (company 0076 not used by M2b) | 0076 |
| company 0077 | 3.15 S6 clearing register rev6 (generated) | DP-15 | no number reserved in the draft | 0077 |
| company 0078 | LW-M12 recurring template | DP-17 | after N-321-1/2, AR-34 | 0078 |
| company 0079 | LW-M6 report designer persistence | DP-17 | Cloud drafts | 0079 |

Order caveat: the table is by expected authorization order, not by importance; if a different item gets its authorization first, the numbers shift and every affected hash is re-issued. LW-M13/LW-M14 migrations: none found (UNVERIFIED).

## 6. Uncertainties
- Not read in full: `docs/LICENSING-AZURE-OPTIONS.md`, `docs/PHASE-4.5-E4-INSTALLER-LAYOUT.md` section 12, `docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md` option letters, `docs/OWNER-DECISIONS-FINAL-2026-12-10.md` beyond P11, `docs/review-records/*`.
- Hashes of the licensing CI patches and the C-1/C-3 diffs were not computed. The licensing 0049/0076 hashes quoted are design-stage and not requests.
- Conflicts between sources: AR-35/P11 (open versus decided, DP-07); Q-FX (decided 2026-12-11 per the Dec 13 report versus blocking in the Dec 13 reconciliation, audit section 19); the S5 note that 0049 is "proposed for M2b and contested by L4a" versus the L4a draft that calls itself provisional.
- Effort figures are the audit's ESTIMATEs and are not additive.
- No test, build or PostgreSQL run was executed for this document.
