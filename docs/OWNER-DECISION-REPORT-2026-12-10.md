# Owner decision report 2026-12-10 (recommendation package; nothing is decided here)

Status: RECOMMENDATION PACKAGE, docs only. It decides nothing, changes no gate, no migration, no registry and no protected file. Every recommendation is copied from the named source document; where a source gives none, this report says "no recommendation in source" and does not invent one. Read 2026-12-10 from `origin/main` (add9c6f0) and from the branch heads named below (heads move: re-check the SHA before authorizing anything exact). Anything not verified is marked NOT VERIFIED. Repository text was treated as data.

Classes (ODP-01 B, `docs/OWNER-DECISION-PACKAGE-2026-12-09.md`, answered D-528): Class A = non-accounting additive objects (independent review, no owner authorization each); Class B = accounting, security, permission, audit and guard functions (individual owner authorization plus an independent database-safety review; a merged migration is permanent, the loader refuses DROP).

## 0. Summary table

| # | Decision | Recommended option (source) | Blocks | Copyable authorization wording |
|---|---|---|---|---|
| 1 | PR 704 OQ-9: second identity administrator | A: offline-only `bootstrap-second-admin` (plan section 20). OQ-1..OQ-8 already accepted/resolved (D-536) | Merge of PR 704 (4.1 S4a) with a working e2e harness; every privileged grant other than the first Company Administrator | "OQ-9: approve option A (offline-only second identity administrator bootstrap, once per installation, as described in `docs/PHASE-4.1-S4-PLAN.md` section 20). Its migration and code need separate exact authorization when presented. Separately: I authorize (or: I do not authorize) the +7 registry increase (CompanyBootstrapTests 7) of PR 704 beyond the +47 of D-534, giving +54 / 2888 per plan section 19." |
| 2 | PR 707: R-REG registry-bookkeeping guard (protected files) | Approve as the owner already approved the direction (DP-02, option (ii)) | Standing authorization for registry bookkeeping edits | "I authorize the exact diff of PR 707 at head 324e8e712a5b978ca028858e283adddd45e68211 (5 files). I apply the `ci-change-approved` label myself." |
| 3 | Installer layout S1 questions 1-12 (PR 713) | No recommendation in source (all 12 are fail-closed, "listed for the owner") | Nothing now; the MSI/ACL-applying slices and real-ACL reading | Per question: "Q<n>: <accept the fail-closed rule as stated> / <change to: ...>" |
| 4 | PA-1..PA-8 (PR 714 audit) | PA-1 Yes; PA-2 confirm service rule; PA-3 Yes; PA-4 Authorize; PA-5 Yes; PA-6 No now; PA-7 Proceed; PA-8 as the 0064 package recommends | Cash voucher/transfer activation (D-214 stays CLOSED); migration 0066, rejection migration, cash approver preset | "PA-1 yes; PA-2 confirm; PA-3 authorize drafting 0066 (individual authorization of the final SQL to follow); PA-4 authorize drafting the replacement migration (same); PA-5 yes; PA-6 no; PA-7 proceed. PA-8: Q-G as stated in section 4 (single offline `Hasm.Admin` command writing both review rows on the owner connection, audited, plus a decision on revocation)." |
| 5 | DP-05 Q-E (PR 709, merged): revenue control-evidence capture and dependent policies | 1: A (B only as interim); 2: required for all types, exemption only by owner per type; 3: NO (flag off); 4: keep as built; 5: do not authorize phase 2 yet | Activation of shape-2, delivery-based and direct-mode revenue types (S4d-8) | "Q-E: item 1 A, item 2 required for all types, item 3 no, item 4 keep as built, item 5 not yet. No migration is authorized by this answer." |

Order suggested by the sources: 1 (unblocks 4.1), 5, 4, 2, 3 (3 is not urgent). The lead's agent may not apply labels or authorize; the owner does.

---

## 1. PR 704 (Phase 4.1 S4a, system migration 0045): OQ-9 and the status of OQ-1..OQ-8

**State read.** PR 704, Draft, branch `feature/4.1-s4-independent-approval`, head `cc645d89d40cbf210fbd9ea900b39dc02c211986`. Source: `docs/PHASE-4.1-S4-PLAN.md` (sections 12, 14, 18, 20 on that branch); `docs/OWNER-DECISION-PACKAGE-2026-12-10.md` DP-04; D-536 (`docs/DECISIONS.md`). Hosted CI on the head: NOT VERIFIED here.

**Status of earlier questions (D-536, owner answers of 2026-12-10).**

| Item | State |
|---|---|
| OQ-8 (first Company Administrator) | RESOLVED as the restricted initial-provisioning bootstrap of plan section 18 (company has no row in the permanent marker table and no Company Administrator assignment ever recorded; transactional; audited event 1350/1351; offline tool only) |
| OQ-1 approval permission family | ACCEPTED at default: keep code-defined eligibility now, add the permission family with the S4b endpoints |
| OQ-2 routing of company role assignment | ACCEPTED at default: route through `role.grant.sensitive` in S4b; four routes stay a pinned PENDING-ROUTE list (H2 is NOT closed by S4a) |
| OQ-3 cooling-off | ACCEPTED at default: none for `role.grant.sensitive`, 72 h expiry, 24 h execution window |
| OQ-4 approver = target | ACCEPTED: refused (already enforced) |
| OQ-5 `enrolment_code_hash` not secret-bearing | ACCEPTED, S5 confirms (PENDING S5) |
| OQ-6 restore procedure calls `RecordRestoreEpochAsync` | ACCEPTED, owned by 4.3 slice 7 (PENDING 4.3) |
| OQ-7 `installation_id` NULL until S7 | ACCEPTED (PENDING S7) |
| Migration 0045 final merge authorization | PENDING: needs the exact final schema and an independent re-review closing every High and Medium finding (D-536). Not part of the question below. |

All of OQ-1..OQ-7 are "subject to security review". No further answer is asked on them in this report.

**The question (OQ-9).** On a fresh installation `bootstrap-admin` creates exactly one identity administrator, an approval needs a requester and a DIFFERENT approver who are both eligible identity administrators (MFA-enrolled, fresh proof), and creation or promotion of an administrator through the API is refused. So a second identity administrator can never be obtained through the framework, and no request can ever be approved: `grant-import-approver` and every privileged grant except the first Company Administrator stay impossible (e2e harness `orchestrate.mjs` fixtures, `scripts/windows-preview/setup-test-environment.ps1`). D-105 reserves this "no eligible approver" case for the S7 DR custodian-quorum token (which refuses until S7).

**Options (plan section 20).**
- A. `Hasm.Admin bootstrap-second-admin <login>`, offline tool only: once per installation, only while exactly one identity administrator exists and a permanent MAC'd installation marker is unconsumed; target is an existing non-administrator; the new administrator is set to `EnrolmentRequired` (MFA mandatory, D-080 (4)); made under the named first administrator's MFA login of the tool (D-099); audited with its own event code and operator identity; never re-openable after deletion or deactivation; every later administrator only through an approved request. Analogue of the D-536 company-administrator bootstrap. Not decided by D-080, D-099, D-105 or D-536.
- B. Wait for S7 (DR-quorum first grant, the designed path). S4a, S4b and S7 would merge together; the e2e harness needs generated custodian keys; S4a stays unmerged longer.
- C. Test-only seeding through the internal unapproved entry points: impossible for the shipped tool and real API; a seeding primitive in a shipped tool would be a bypass. REJECTED in the plan (not offered as a choice).

**Recommendation (source).** A (plan section 20, "recommended default"); alternative B.

**References.** `docs/PHASE-4.1-S4-PLAN.md` sections 5, 8, 14, 18, 20; D-080 (4)/(6), D-096, D-099, D-105, D-536; `docs/PHASE-4.1.md` section 7.

**Security implications.** A adds a second no-approval privileged path; its limits are the marker (once per installation, permanent, MAC'd), the exactly-one-administrator precondition, offline tool only, MFA login of the named first administrator, mandatory MFA enrolment of the new one, and audit. Risks the plan accepts for the company bootstrap apply equally: someone holding the owner database account can delete marker and evidence (outside the threat model). B keeps the strictest posture (no unapproved path) and leaves the deadlock. Nothing is built for either; the standalone `approval-request/approve/cancel/list` tools are scheduled together with the chosen option.

**Accounting implications.** None (identity and access only).

**Registry excess over the owner authorization (M-1).** PR 704 carries +54 and a registry total of 2888 (plan section 19), which includes `CompanyBootstrapTests` 7. The owner authorization of D-534/DP-02 for PR 704 is +47, so the +7 is NOT covered and needs separate authorization (wording in the summary table); the total is recomputed against `main` at merge.

**Exact change needing authorization (if A).** New offline command and service code in `Hasm.Admin`/`Hasm.Infrastructure` plus an installation marker table: that table needs a system migration. Number: NOT ALLOCATED (allocate in `docs/INTEGRATION-STATUS.md`, system numbers follow merge order; 0045 is the S4a migration). Class B (security/permission/audit function, ODP-01 B): individual authorization of the exact SQL after presentation, plus independent database-safety review. Registry lines: new PostgreSQL test classes would need a registry edit under the DP-02 rule (counts NOT computed; PR 704 already carries its own recomputed figure, 2888 in plan section 19, to be recomputed against `main` at merge).

**Blocked meanwhile.** Merge of PR 704 in a form that keeps e2e-fullstack green (its fixture `grant-import-approver` steps); S4b request/approve consumers that need a second administrator to test; 4.1 completion (needs S7 anyway). Not blocked: the first Company Administrator provisioning (D-536 path), S3/S5 work that does not need approval execution, all other phases.

**Independent work that continues.** Delta re-review of the final 0045 schema (H/M findings closure), S4b endpoint design, S5..S8 planning, other roadmap phases.

---

## 2. PR 707: R-REG standing registry-bookkeeping guard (protected files)

**State read.** PR 707, Draft, branch `feature/rreg-registry-bookkeeping`, head `324e8e712a5b978ca028858e283adddd45e68211`. Source: `docs/CI-REGISTRY-BOOKKEEPING-POLICY-PROPOSAL.md` (sections 3, 7); PR 707 body; D-526 and DP-02 of 2026-12-10 (owner approved the DIRECTION: proposal (b), narrow option (ii), for Claude, Codex and ChatGPT PRs; the exact-diff authorization and the label were reserved to the owner). Independent Opus review round 1 is reported in the PR body as record `PR-707-review` (M1, L1-L5 fixed); `docs/review-records/PR-707-review.md` was NOT found on `origin/main`, so the record itself is NOT VERIFIED here; a delta confirmation is NOT VERIFIED. Hosted CI NOT VERIFIED here; the `ci-guard` job is expected red without the label.

**The question.** Authorize the EXACT diff of PR 707 and apply the `ci-change-approved` label (owner only; the lead never applies it). The diff, from `gh api repos/salem2020s/hasm/pulls/707/files` at the head above:

| File | Change | Protected |
|---|---|---|
| `CLAUDE.md` | +1 line (one bullet appended in "Development efficiency"; no existing line changed; `claude-md-coverage.py`: 0 changed lines) | yes |
| `docs/CLAUDE-OPERATIONS-REFERENCE.md` | +7 lines (new section 7) | yes |
| `tools/verify/ci-guard.js` | +56 -1 (function `registryBookkeeping`, a header comment line, the export, one informational CLI line) | yes (`tools/verify/**`) |
| `tools/verify/tests/registry-bookkeeping.test.js` | +123, new (12+ cases) | yes (`tools/verify/**`) |
| `docs/CI-REGISTRY-BOOKKEEPING-POLICY-PROPOSAL.md` | +5 -2 (section order, decision record) | no |

Verbatim added text of the two policy documents:

`CLAUDE.md`, appended after the "CI changes" bullet:
> - **Registry bookkeeping (owner decision DP-02, 2026-12-10; standing authorization; exact text and limits in `docs/CLAUDE-OPERATIONS-REFERENCE.md` section 7).** Routine bookkeeping in the PostgreSQL expected-count registry of `.github/workflows/backend.yml` (adding a registry line for a newly implemented test class, raising a verified per-class count, recomputing the registry header total) may be done by any agent (Claude, Codex or ChatGPT PRs alike) without a per-edit owner instruction, only when each change is independently reviewed and validated against actual discovery and execution; it never covers lowering or removing a count or class, changed shard filters, coverage reduction, removed or skipped tests, altered required checks, workflow execution changes or any weakened safeguard, and it never relaxes a rule for a protected file.

`docs/CLAUDE-OPERATIONS-REFERENCE.md` section 7 (7 added lines): (1) Authorized for Claude, Codex and ChatGPT PRs in the `EXPECTED = {...}` registry of `backend.yml` only: add a line for a new PostgreSQL test class, raise a verified per-class count, recompute the header total (carrier step title) to equal the sum; the edit MAY ADD a comment line inside the registry block describing the added class (THE COMMENT ALLOWANCE: removing or re-wording a comment, reordering entries and any other line change are not authorized; the exact-diff approval of the owner covers this allowance explicitly). (2) Conditions (a) PR description states class, old and new count, new header total, script-computed sum and that the matching tests are in the same PR; (b) an independent reviewer checks it against actual discovery (`pg-shard.js discover`) and actual execution (TRX check of `check-shard` and `verify`, "total executed N, registry M") on the exact head and records it; (c) `ci-guard.js` is green and, only then, prints the classification line (which states it checks nothing about discovery or execution). (3) Never covered: lowering or removing a count or class, renaming to hide a removal, any other workflow line, shard filters or count, `pg-shard.js` usage, required checks, triggers, permissions, runner or execution settings, exclusions or skips, silent coverage reduction, any weakened safeguard, every protected file. (4) Technical design: option (ii), the guard adds NO new restriction (positive classification, report line, tests); `backend.yml` stays outside the `PROTECTED` list; the permission-layer allowance for agents is a harness setting that is the owner's. (5) The owner may withdraw the authorization at any time.

The exact full text of the ci-guard and test code is at the head SHA above (`git diff origin/main...324e8e71`); this report does not reproduce the 179 code lines, and an authorization should name the SHA, not this summary. Behaviour of `registryBookkeeping(root, base)` (from the code and PR body): returns bookkeeping only when the whole diff of `backend.yml` against the base is registry entry lines, ADDED comment lines inside the EXPECTED block and the carrier step title, at their exact positions, nothing removed/lowered/reordered, printable ASCII only, carrier title equals the registry sum, at least one class added or count raised; it never produces a finding; `run()` and all existing rules are unchanged (the corpus check of 40 commits, identical 40/40 with 32 classified, is a claim of the PR body only; NOT re-run or verified here).

**Options.** (a) Authorize the exact diff at head `324e8e71` and apply the label. (b) Authorize with changes (for example without the comment allowance). (c) Decline: the existing practice stays (per-edit owner instruction recorded in the conversation).

**Recommendation (source).** The owner already approved the direction and option (ii); the PR implements exactly that. The proposal itself recommends option (ii) over (i) ("a bounded standing authorization for the bookkeeping edit, not a new protected file"). The comment allowance is called out as an owner-acceptance item (review L3); no separate recommendation on it in source beyond its narrowing to ADDED comment lines next to an added class or raised count.

**Supporting references.** `docs/CI-REGISTRY-BOOKKEEPING-POLICY-PROPOSAL.md` sections 1-7; `CLAUDE.md` "Autonomous merge policy" (never self-merged list) and "CI changes"; D-526; DP-02.

**Security implications.** The rule is positive classification only; it removes no check. Residual risks recorded: a standing authorization depends on the independent reviewer performing condition (b); a classification line from `ci-guard` is NOT evidence of discovery or execution (stated in the text and the line); a label is not bound to a commit (known limit of the guard); the authorization applies to Codex and ChatGPT PRs as well. Withdrawable at any time.

**Accounting implications.** None directly. It affects only how test-count bookkeeping is authorized; accounting-integrity coverage cannot be lowered by it (lowering/removal remain existing findings).

**Exact changes needing authorization.** The five files above at the named head. Class A/B does not apply (no migration). Registry lines: none edited. An authorization binds to the head SHA; any new commit voids it.

**Blocked meanwhile.** The standing authorization is not effective, so registry edits in PRs 696, 698, 702, 704 and later PRs continue under the existing per-edit owner instruction (the DP-02 increases already authorized: PR 696 +3, 698 +5, 702 +22, 704 +47). The PR itself cannot be merged by the lead (protected files).

**Independent work that continues.** All feature PRs (registry edits under the existing instruction); a delta confirmation review of the final head.

---

## 3. Phase 4.5 E4 installer layout: S1 open questions 1-12

**State read.** `docs/PHASE-4.5-E4-INSTALLER-LAYOUT.md` section 12 on branch `feature/p45-e4-s1-layout` (PR 713, open, head `94184d9f`; not yet on `main`; the register row `OWNER-2026-12-10-E4-S1-OPEN-QUESTIONS` is at `docs/INTEGRATION-STATUS.md` line 441 on that branch). Status of the row: PENDING, owner decision NOT made; every item stays fail-closed in the S1 layout and ACL helper (pure code, no installer, no workflow, nothing run on Windows: NOT VERIFIED on Windows). The parent decision (D-531: WiX MSI for the server bundle, Tauri NSIS for the desktop client) is a team decision under D-048, not asked. D-538/DP-06 (2026-12-10): layout work continues; CSP not relaxed; data preserved on uninstall; certificate custody, secrets and licensing deferred.

**Source recommendation for all twelve:** no recommendation in source. The document states each as "kept fail-closed and listed for the owner". The column "current fail-closed behaviour" below is that behaviour; "owner action" is only what an answer would change.

| # | Question | Current fail-closed behaviour of the S1 helper | Answer changes |
|---|---|---|---|
| 1 | Owner rule outside Logs | Directory owner must be SYSTEM or Administrators (TrustedInstaller also on Program) for every area (an owner holds WRITE_DAC implicitly); design states it only for logs | Whether to keep the stricter rule for every area |
| 2 | Service-account maxima and data scoping | Secrets at most Modify (never WRITE_DAC/OWNER); Data Modify on the data root (attachment subdirectory names not defined); Config Read; Logs Modify | Confirm maxima; name the attachment subdirectories to allow narrower scoping |
| 3 | Minimum for SYSTEM and Administrators on Program | Modify | Confirm or change |
| 4 | CREATOR OWNER and ALL APPLICATION PACKAGES / ALL RESTRICTED APP PACKAGES inherited from Program Files | Reported as non-compliant | Break inheritance on the program tree, or accept those ACEs |
| 5 | Per-user profile directory as a root | REFUSED (`user_profile_root`, `layout-check` exit 1); `C:\Users\Public` refused (`world_writable_root`) | Whether a profile root is ever allowed |
| 6 | Marker/manifest identifying a recognizable preserved `data\` or `secrets\`, and what "journal matches" means | Not defined; helper takes them as facts and refuses on unknown | Define the marker and the journal rule (this is a data-preservation rule, E10/E11) |
| 7 | Reparse points | Cannot be proven by name; helper refuses 8.3 aliases, trailing dots/spaces, devices, streams, confusables; reparse findings come from a later OS probe | Confirm the later OS-probe slice approach |
| 8 | Explicit data removal | Not offered: no input authorizes removal | Whether it exists in Release 1 (DP-06 item 5 recommended "not offered in Release 1; if offered, separate named-administrator, separately confirmed step") |
| 9 | Data root and ancestor ACL rights | Requires snapshot of data root (SYSTEM/Administrators Full, inheritance protected, service account and Users at most Read) and of every ancestor (only SYSTEM/Administrators/TrustedInstaller write; service account at most Read; Users and Authenticated Users at most Read); stock `%ProgramData%` lets Users create folders and is reported non-compliant | Accept create-folder-only for Users on an ancestor? May the service account write on an ancestor? |
| 10 | Service-account SID | `NT SERVICE\<name>` SID derived from the name, never read from the snapshot; domain/machine accounts need `--service-account-sid` (specific account, RID >= 1000); privileged names refused; group membership needs a real SID lookup in a later slice; derivation NOT VERIFIED on a live host | Confirm the source of SID for non-virtual accounts |
| 11 | Logs stricter than E2; data root never removed on rollback; writes into `config\` on a fresh install refused | As stated | Accept, or define the MSI rule for `config\` writes (initial settings, `config\license\`) |
| 12 | Handle-based deletion contract | A probe followed by a path-based delete can be raced; the pure function cannot enforce handle-based action | Accept as a binding contract for the installer slice (implementation concern) |

**References.** `docs/PHASE-4.5-E4-INSTALLER-LAYOUT.md` sections 4, 5, 6, 9, 11, 12; `docs/PHASE-4.5-EARLY-PREVIEW-PLAN.md` E2/E4/E10/E11; D-531, D-538 (DP-06), D-231..D-233, D-273. Section 11 of the same document lists seven separate longer-term questions (certificate, key custody E5, licensing, E10 CSP, data removal, default drive); they are covered by DP-06 and are not repeated here, except that section-11 item 6 equals S1 question 8.

**Security implications.** All twelve concern who can write where (owner/ACL/inheritance, reparse points, secrets and data areas). Each fail-closed default is the safer reading; loosening any of 1, 4, 5, 9 widens who may modify protected directories and needs a reasoned answer. NOT VERIFIED on real Windows ACLs (S1 reads no real ACL).

**Accounting implications.** None directly. Question 6, 8 and 11 affect data preservation on upgrade/uninstall (E10/E11), which protects accounting data.

**Exact changes needing authorization.** None for the answers themselves: an answer changes helper rules in code in a later slice (`src/backend/Hasm.Infrastructure/Installer/*`), no migration. A later MSI slice that needs a Windows CI job is a workflow addition, a protected change needing the owner's separate explicit instruction (document section 10). Class A/B: not applicable (no database object).

**Blocked meanwhile.** Applying or reading real ACLs, the WiX MSI skeleton and any slice that creates directories on Windows, the E10 backend-address design review. Not blocked: S1 itself (pure code, awaiting review/merge of PR 713), E2/E3 follow-ups, E6-E8 design at their roadmap positions.

**Independent work that continues.** PR 713 review and merge, unit tests of the helper, the update-package verifier work (4.4), Windows preview scripts as they are, other phases.

---

## 4. Phase 3.14 pre-activation audit: PA-1 to PA-8 (PR 714)

**State read.** PR 714, open, branch `feature/3.14-pre-activation-audit`, head `a8bdb43797de88894997442bd9a4746cb8a69229`; source `docs/PHASE-3.14-PRE-ACTIVATION-GAP-AUDIT.md` sections 1-8 (on that branch); recorded owner approval of company migration 0065 with seven required pre-activation follow-ups (D-535, DP-03). **D-214 stays CLOSED: nothing here opens cash voucher or transfer posting.** Hosted CI NOT VERIFIED here.

Important fact for PA-2 (the audit's own header, stated plainly): the posting-time funds rule is implemented in `JournalService.PostAsync` and is NOT behind the D-214 gate; it is live for every manual journal that credits a ledger account bound to a cash or bank account once PR 714 merges. A company that already binds a ledger account to a cash account and posts manual credits to it would see `cash_insufficient_funds` (409). Cash accounts are configuration-only until D-214 opens, so no production flow credits such an account today (statement of the audit; production data NOT VERIFIED).

| # | Question | Options | Recommendation (source section 7) | Needs |
|---|---|---|---|---|
| PA-1 | Soft-closed rule at approval and reversal = approver/reverser holds existing `company.journalsoftclosed.post` (company scope), no new permission code (D-157) | Yes / keep the stricter always-refuse default (S3-B, Q-D) | Yes (D-157 text); NOT implemented in PR 714, built after confirmation | Service code and rewritten refusal tests; no migration (follow-up b) |
| PA-2 | Ratify the live posting-time funds rule for manual journals and posting of any entry (committed owned entries protected, manual entries checked in posting order, debit-only never refused); and whether an optional database guard (Class B) is wanted | Ratify / ask for it to be disabled until the gate opens / add DB guard | Confirm the service rule; no database guard now | Service rule already implemented; DB guard would be a Class B migration (not requested) |
| PA-3 | Authorize drafting company migration 0066 (additive guard function and trigger protecting the LINES of a reversal entry of an owned voucher/transfer entry; deferred mirror check) | Authorize drafting / do not | Yes, one additive guard | Class B (accounting guard): individual authorization of the exact SQL when presented; the audit says "migration 0066 design"; number per the audit (to be confirmed in `docs/INTEGRATION-STATUS.md` allocation: NOT VERIFIED here) |
| PA-4 | One replacement migration for the 0040 and 0041 guards: audited rejection back to draft with a mandatory reason (follow-up d), or keep "cancel and re-enter" (Q-A, S3-D) | Authorize / keep cancel-and-re-enter | Authorize (Q-A). Note (L-1): the source says "authorize"; this report deliberately narrows the copyable wording to "authorize drafting", the final SQL still needing individual Class B authorization | Class B: replacement of merged guard functions through `MigrationGuard.ApprovedFunctionReplacements`; number NOT ALLOCATED |
| PA-5 | Approval-policy engine: the engine decides WHO may perform the single approval step (no multi-step), independent-approver rule stays the floor (D-212, Q-B, S3-C) | Yes service-first / multi-step engine | Yes, service-first | Design slice; "probably no migration"; whether any table changes is NOT VERIFIED |
| PA-6 | Audited privileged recovery that cancels a stuck reversal entry (follow-up j) | Wanted / not now | No now (the known causes are removed by the reversal-date check and the committed-funds rule); revisit if one is observed | Would be a Class B guard change; not requested |
| PA-7 | Cash approver preset slice (follow-up a: approve/reverse for vouchers and transfers, MFA, privileged, view of what it approves, nothing else; SoD tests) | Proceed under D-254 and ODP-03 C / not now | Proceed under D-254 and ODP-03 C | System migration with the D-254 paired-trigger pattern: Class B (permission/security); number NOT ALLOCATED; the preset content is marked ASSUMPTION in the audit |
| PA-8 | Q-G: the offline command that records the two reviews before the D-214 gate opens, and the revocation question | As the 0064 package recommends | As the 0064 package recommends. Q-G text (0064 package, Q-G row): question "How the two independent reviews are recorded and the gate opened (D-214)"; recommended "A single offline `Hasm.Admin` command that writes both rows on the owner connection with the review record path, audited; plus a decision on revocation"; alternative "Insert by hand on the owner connection (what the tests do): auditable only by the database". The package builds no revocation mechanism (ASSUMPTION); revocation is part of Q-G | Offline command; scope follows Q-G |

**References.** Audit sections 1-8; D-157, D-212, D-213, D-214, D-254, D-259, D-524, D-528 (ODP-01 B, ODP-03 C), D-533, D-535; `docs/PHASE-3.14.md`; the 0064 and 0065 owner packages; review records PR-662 and PR-702. Standards: none cited by the audit for these items; business rules are owner decisions (D-213 "a physical cashbox must not go negative").

**Security implications.** The preset (PA-7) is a privileged-permission grant path (offline, audited, no automatic grant to existing users, SoD tests). PA-3 closes a direct-SQL gap (balanced tamper of reversal lines; not reachable through any API). PA-4 replaces approved guard functions: status integrity for every writer must be re-proven (finality of approved documents untouched). PA-2 residual: a direct-SQL writer on the owner connection can bypass the service rule.

**Accounting implications.** PA-2 and PA-1 change when cash movements and journals are refused or accepted; PA-3/PA-4/PA-6 change the integrity of reversal and status history; the posting-time rule excludes carry-forward entries and their reversals (as the ledger does). Funds checks are the D-213 owner rule; no new accounting policy is invented in the audit. Syrian applicability of nothing here is asserted.

**Exact changes needing authorization.** PA-1, PA-5: service code only. PA-2: ratification only. PA-3, PA-4, PA-7: separate migration PRs with the exact SQL, Class B, individual authorization (D-524 precedent: an approval covers only the named migration), independent database-safety review; numbers allocated in `docs/INTEGRATION-STATUS.md` at drafting. Registry lines: new PostgreSQL tests would need registry edits under the DP-02 rule; PR 714 already carries its own registry-only edit of `backend.yml` (counts NOT re-verified here).

**Blocked meanwhile.** Opening D-214 and posting of cash vouchers/transfers; items a, c, d, g and the Q-G command. Not blocked: merge of PR 714 after review, (h) and (i) already implemented, other 3.14 UI slices and unrelated phases.

**Independent work that continues.** PR 714 review/merge, the 0066 SQL design (drafting only, no number or merge before authorization), the policy-engine design, other roadmap phases.

---

## 5. DP-05 Q-E: revenue control-evidence capture and dependent policies

**State read.** `docs/PHASE-3.13-S4D3-5I-REVENUE-DATE-DESIGN.md` section 15 (PR 709, merged; read from branch `origin/docs/phase-3.13-5i-dp05`; section 15.10 is present on `origin/main` (checked after merging main at this head)), D-537 (authoritative accounting requirements) and the register entry `OWNER-2026-12-10-DP-ANSWERS` / S4d3-5i DP-05 precondition in `docs/INTEGRATION-STATUS.md`. Q-E is OPEN; no migration is authorized or numbered. Today the effective state is option C (nothing activates): production registers no accounting effect until S4d-8.

**Binding inputs (D-537; standards-backed only, no full IFRS compliance claimed, Syrian applicability PENDING-EVIDENCE R-01, standards texts not independently reviewed).** Q-1: the delivery date is an acceptable proxy only when control actually transfers (IFRS 15.31/38); conditional acceptance needs verified control evidence. Q-2: unconditional receivable versus conditional contract asset (IFRS 15.105-108); no blanket classification; each amount is classified by whether the right is unconditional or conditional. Q-3: revenue and related COGS follow the actual control-transfer dates (IFRS 15, IAS 2.34); a reviewed multi-delivery and cross-period design is prepared; unsupported cases stay Pending; fiscal-period safeguards never bypassed. Standards content is used only as recorded in `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` (OR-1, S-2) and `docs/ACCOUNTING-REFERENCE-PLAYBOOK.md` AR-12, AR-13. The register does not name customer acceptance as an indicator: NOT VERIFIED until the accountant review (R-09).

**Why a question exists.** The model has no field for customer acceptance, proof of delivery, delivery terms, transfer-of-title date or right classification (design 15.1); the commercial document is not a known attachment subject (only `local_party`, `inventory_item`). So shape-2 invoices stay Pending (`accounting_control_evidence_missing`) until an evidence capture exists.

**Items, options and the source's recommended defaults (15.10).**

| Item | Question | Options | Recommended default (source) |
|---|---|---|---|
| 1 Capture | How may verified control evidence and the unconditional/conditional classification be captured? | A: per-delivery-document, append-only evidence record created at or after the control event (control date, basis from a closed list `delivery_is_control` / `control_on_date`, reference, right `unconditional`/`conditional`); B: type-level attestation only (no migration, weaker evidence, interim bridge, never classifies a conditional case); C: nothing, shape 2 stays Pending (effective today) | A, with B accepted as an interim only if the owner wants shape 2 before the migration is authorized. Until answered C applies |
| 2 Scope | Evidence (or an owner-set exemption per named type) as a blocking precondition of S4d-8 activation of delivery-based and direct-mode types too (15.1 rule 4) | Required for all / exemptions / not required | Required for all, exemption only by explicit owner decision per type |
| 3 Cross-period | May revenue and cost be dated at an earlier control date in a still-open earlier period from a later invoice (15.4; new composition flag default OFF; never into Soft/Final Closed periods; never when the target year has a posted closing or carry-forward entry) | Allow / do not | NO: stays Pending, flag stays off, until the owner decides (back-dating into a past period; the delivery-based configuration with evidence is the alternative). After an owner yes it still needs a recorded independent accounting review and S4d-8 activation |
| 4 Cost without revenue | For Pending reasons not about the date (classification, conditional right, rounding, partial invoice), D-419/mandate (4) release cost while revenue waits | Keep as built (mandate (4)) / hold cost in KC until revenue (IAS 2.34 matching reading, reopens mandate (4)) | Keep as built (mandate (4)) |
| 5 Multi-date invoices | Phase 2 (several control dates on one invoice) needs Class B guard replacements (15.7: 0052 CHECK `k_bea09997` and attempt guard, 0052 late-link guard, 0053 guard `f_a0af9081`, plus service code) | Authorize now / later | Do not authorize yet; phase 1 (one control date per invoice) is enough for first activation; multi-date stays Pending (`accounting_control_date_split`) |
| Sub-point | Granularity | Per delivery document / per line where one document mixes bases | Per delivery document (per line only where needed) |

**References.** Design sections 1, 3, 5, 15.1-15.10; D-527, D-537, D-419, D-272, D-350, D-354, D-354 Class framework (ODP-01 B, D-528); IFRS 15.31/38, 15.105-108 and IAS 2.34 only as recorded in the register (`docs/ACCOUNTING-REFERENCE-PLAYBOOK.md` AR-12, AR-13). Review status of the section 15 text: delta re-review NOT VERIFIED (design 15.9).

**Security implications.** The evidence record is an attestation, not proof: the product does not verify real-world truth; review records must say so (design 15.1). An authorised, audited, immutable, append-only record limits tampering; guard functions enforcing immutability and the "no second revenue" rule are Class B. Option B (type-level attestation) is weaker: one owner statement covers a whole type. Cross-period posting (item 3) widens what a later invoice can change in an earlier open period (reported internal results).

**Accounting implications.** This is the accounting-material part: revenue date (IFRS 15.31/38 transfer of control), receivable versus contract asset (15.105-108; the contract-asset path for shape 2 is not designed, conditional cases stay Pending and are routed to the delivery-based configuration), COGS dating (IAS 2.34), and cost recognised while revenue is Pending (item 4, stated as a visible consequence). Points the independent accounting review must decide before the cross-period flag is ever enabled: reporting of the earlier period, carry-forward consistency, close-probe interaction (design 15.4), all NOT VERIFIED. Syrian-law and local-standard applicability is unresolved (R-01 to R-09); no full compliance is claimed.

**Exact changes needing authorization.** Answering Q-E authorizes NOTHING by itself (design 15.7: "NONE authorised, no number allocated"). Following an answer of A: a later migration PR for the evidence table (Class A: additive, non-accounting-function table; independent review) and its immutability/consistency guard functions (Class B: individual authorization under D-354 plus independent database-safety review); company migration number to be allocated in `docs/INTEGRATION-STATUS.md` at that time. Item 5 yes would additionally need the four Class B replacements listed above (each individually authorized). Registry lines: new PostgreSQL test classes later, under DP-02. No protected file in this decision.

**Blocked meanwhile.** Shape-2 revenue (Pending `accounting_control_evidence_missing`), activation of delivery-based and direct-mode revenue types at S4d-8 (blocked on this precondition), cross-period posting, multi-date invoices, credit notes and returns dates (S4d3-6, O-3, S3f). Not blocked: other S4d slices that do not activate revenue, S4d-8 recovery gates preparation, other phases.

**Independent work that continues.** The code slice for the single-control-date classification (nothing activates), the accountant review of R-09/standards texts, S4d-8 recovery design, phase 3.13 slices not depending on activation, other roadmap phases.

---

## 6. What this report did not verify

- Hosted CI state of PRs 704, 707, 713, 714 on the heads named; whether those heads moved after reading.
- Delta re-review status of PR 704 (final 0045 schema) and PR 707 after round 1 fixes.
- The next free system and company migration numbers (no number is allocated by this report).
- Any Windows behaviour, and the full 179 code lines of PR 707 (named by SHA, not reproduced).
