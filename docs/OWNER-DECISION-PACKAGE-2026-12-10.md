# Consolidated owner decision package, 2026-12-10

Status: PRESENTATION ONLY (docs only). Nothing in this file is decided. No migration is allocated, no code, test, workflow or protected file is changed. Prepared by a Claude agent for the lead from `origin/main` at `a9197632` (PR 700), verified on 2026-12-10 against GitHub (open PRs, check-runs, labels, issue 558), the independent review records (`origin/docs/review-pr692`, `-696`, `-698`, `-702`, `-704`) and `docs/INTEGRATION-STATUS.md`. Every "Recommended" entry is a proposal. Once you answer, the lead records the answer once in `docs/DECISIONS.md` and the register of `docs/INTEGRATION-STATUS.md`; until then the affected behaviour stays fail-closed.

Not re-asked (answered 2026-12-09): D-524 (company migration 0064), D-527 to D-530 (ODP answers), D-531 (installer technology, routine), PR 672 not merged, the ODP-19 direction (see DP-07).

Evidence limits: review-record statements are the reviewers' claims; hosted CI results below were read on 2026-12-10 and change with every push. Items I could not verify are marked NOT VERIFIED.

## 1. Index

| DP | Decision | Needs from you | Blocks |
|---|---|---|---|
| 01 | PR 692 (RM-7c-6): apply label `ci-change-approved` | one label | PR 692 merge |
| 02 | Registry bookkeeping in `backend.yml` (PRs 696, 698, 702, 704) | per-PR authorization OR one approval of the standing proposal; strict vs narrow R-REG (no weights instruction needed) | merge of 696, 698, 702, 704 |
| 03 | Company migration 0065 (PR 702, cash transfer S3b) and S3-A..S3-H | approve or refuse the exact schema | PR 702 |
| 04 | System migration 0045 (PR 704, 4.1 S4a) and OQ-8 (first Company Administrator) | approve migration; answer OQ-8 (and OQ-1..OQ-7 defaults) | PR 704, provisioning |
| 05 | Revenue-date design questions Q-1, Q-2, Q-3 | three answers (defaults exist) | Phase 3.13 5i activation scope |
| 06 | Phase 4.5 E4 installer owner-reserved items | seven items (mostly later) | installer slices that need them |
| 07 | Retention boundary kinds (ODP-19) | nothing open now | none |
| 08 | ODP direction-only items: exact protected changes | status only; authorization per exact change when presented | 07, 09, 10, 11, 15 slices |
| 09 | Still-pending items of the 2026-12-09 package | status only | per item |
| 10 | UI items (CashMovementReport, Low follow-ups) | confirm release of a reservation; informational | RM-7c-2 |

Recommended order: 01 (one click), 02, 04 (OQ-8 first, it gates the rest of 4.1), 03, 05, then the rest.

---

## 2. The decisions

### DP-01. PR 692 (RM-7c-6, commercial documents semantic fields): apply the label `ci-change-approved`

- **State (verified 2026-12-10).** Non-draft PR, branch `codex/rm-7c-commercial-documents`, head `f63600db`, labels: none, `mergeable_state` behind (main moved). Independent review (Claude Sonnet 5.5, record `origin/docs/review-pr692`): round 1 High (nested size role on the party search field) closed; round 2 at head `29ea0345` verdict **approve**, no Critical or High open; design fidelity gate closed for the PR scope. The review required, before merge, the separate protected pin commit; it is on the branch (`a44a39c0`, DF-05 commercial `unroledFields` 3 to 0 plus `roledFields` 3, under your explicit 2026-12-09 authorization given in the lead conversation and now recorded as OWNER-2026-12-09-DF05-PIN-PR692 in `docs/INTEGRATION-STATUS.md`; the changed files are `src/frontend/e2e-geometry/known-gaps.json` and `tools/verify/tests/known-gaps.test.js`).
- **Why it is yours.** The pin commit changes `tools/verify/tests/known-gaps.test.js` (protected). The `ci-guard` check fails on it until YOU apply the label (agents never apply it). The authorization itself is already given; the ONLY remaining owner act is applying the label. On the read of head `f63600db`: `ci-guard` failure, `merge-gate` failure, the other checks skipped as a consequence.
- **Recommended.** Apply the label on the final head. Then the lead merges `main` into the PR (it is behind, which changes the SHA), repeats every exact-head gate and `verify-head`, and merges. The review approval covers `29ea0345` only; the later commits are the pin and main merges, and the lead obtains a delta confirmation.
- **Consequences.** Without the label the PR cannot merge; nothing else is affected. Applying it authorizes only the pin change you already authorized in words.
- **Not verified.** Native Windows rendering and real backend (review states browser-mock only).

### DP-02. Registry bookkeeping edits in `.github/workflows/backend.yml`

- **Context.** Four PRs add PostgreSQL test classes and their per-class registry lines are NOT on their branches, so `pg-shard` and `merge-gate` fail until the edit lands. Per the register, the edit needs your authorization (the direction D-526 is approved; the standing rule is not effective). Current `main` registry (script over the `EXPECTED` map, comments ignored): **484 classes, sum 2812**, matching the header "2812 tests".
- **Edits per PR (as stated in the PR bodies and review records).** The header total is cumulative: each edit must be RECOMPUTED at merge time as the then-current `main` sum plus that PR's delta, because the PRs merge one after another. Never paste the numbers below blindly.

| PR | Registry change (delta) | Sum if applied alone on today's main | Source |
|---|---|---|---|
| 696 | add `PurchaseLinkEntryPointTests: 3` | 2812 + 3 = 2815 | PR body; review 696 (approve at head `1459f54b`; current head is `eb2970a6`, which adds a fix commit after the review, so a delta confirmation is required) |
| 698 | `SystemRuntimeLeastPrivilegeTests` 16 to 19, `CompanyAdminToolRoleTests` 2 to 4 (+5) | 2817 | PR body; review 698 (47 tests in the five classes ran green) |
| 702 | add six classes: `CashTransferPostingGateTests` 3, `...LifecycleTests` 11, `...FundsTests` 3, `...GuardTests` 2, `...AccessTests` 2, `...RuntimeRoleTests` 1 (+22) | 2834 | PR body; review 702 L-8 |
| 704 | add `ApprovalFrameworkTests` 40, `ApprovalAdminToolTests` 5, `ApprovalRuntimeRoleTests` 2 (+47) | 2859 | plan section 17 of the PR branch (the PR body and plan section 15 still say 2856: older figures, superseded by section 17) |

  If all four merge, the final sum is 2812 + 3 + 5 + 22 + 47 = **2889**, in whatever order they land (verify by script at each merge). Note: PR 702 states its full local suite ran 2890 tests (2812 registered plus its own); I did not reconcile that figure.
- **Open choice A, per PR or standing.** (a) Authorize each of the four edits separately (as for PR 662 and 689). (b) Approve once the standing proposal `docs/CI-REGISTRY-BOOKKEEPING-POLICY-PROPOSAL.md`.
- **Open choice B (only if you take (b)): option (i) strict vs (ii) narrow R-REG.** The proposal adds a `ci-guard.js` rule R-REG limiting un-flagged `backend.yml` changes to registry lines. (i) accept that in effect ALL of `backend.yml` then needs the owner flag for any non-registry edit (strictest, simple). (ii) narrow R-REG to a positive allow-rule for registry hunks and leave other edits as today (the rule adds no new restriction; it documents and tests the routine edit). The proposal recommends **(ii)**. It also asks whether agents may edit `backend.yml` through the harness permission layer, and recommends including ChatGPT-authored PRs.
- **Finding: `backend.yml` is NOT in the `PROTECTED` list of `ci-guard.js`** (proposal section 2): editing it has never needed the label; the block agents met comes from the agent permission layer, and the golden template already pins the pg jobs except the registry block and the carrier title.
- **Weights file (corrected).** `tools/verify/pg-shard-weights.json` is optional: `weightsFor` in `tools/verify/pg-shard.js` gives every class missing from the file a default weight (n times the 75th-percentile per-test weight), so weights only balance shards. No instruction for the file is requested; new classes need none.
- **What approval of the proposal does NOT cover.** Its implementation PR changes protected files (`tools/verify/ci-guard.js`, new tests in `tools/verify/tests/`, `CLAUDE.md`, `docs/CLAUDE-OPERATIONS-REFERENCE.md`) and needs your separate explicit instruction and the label.
- **Recommended.** (b) with option (ii), and meanwhile authorize the 696 and 698 edits individually (small, reviewed, code approved) so they do not wait for the guard PR. This is a recommendation; (a) alone is also safe, only slower.
- **Consequence of no answer.** Those four PRs stay red on `pg-shard`/`merge-gate`; nothing else.

### DP-03. Company migration 0065 (PR 702, Phase 3.14 S3b cash transfer approval, INERT behind D-214)

- **State.** Draft, head `93106ed7`, REST `mergeable=false`, `mergeable_state` dirty (conflict with main; the lead is having main merged in); `postgres-integration` (registry, DP-02) and `merge-gate` red on that head. Independent Opus review (round 2): no Critical, High or Medium open; code approved; migration SQL byte-identical to the owner package, no defect seen as database-safety input. The review says explicitly this is NOT an approval of 0065: under ODP-01 B Class B the migration needs your separate approval of the exact schema (`docs/PHASE-3.14-S3B-MIGRATION-0065-OWNER-PACKAGE.md` on branch `feature/a5-cash-transfer-s3b`, verbatim SQL, guarantees, irreversibility). Additive: two append-only tables (`CashTransferApproval`, `CashTransferVoid`), journal entry and line guards for key `cashtransfer:<id>`, a finality trigger on the transfer row; no DROP, no function replaced, no allowlist entry, no system migration. Footprint per the review: 7 functions, 9 triggers, 3 unique indexes, and extra indexed probes on every journal entry and line write and on every transfer UPDATE. Posting stays inert (D-214 not bypassed). A merged migration is permanent.
- **Question.** Approve (or refuse) company migration 0065 exactly as in that package, merge only after main is merged in and exact-head gates are green.
- **Recommended.** Approve exactly as documented (same pattern as the approved 0064).
- **Sub-questions S3-A to S3-H** (the package's recommended answers equal the fail-closed defaults, so silence changes nothing):

| ID | Question | Recommended = default if unanswered |
|---|---|---|
| S3-A | Cash Approver preset and grant path for `company.cashtransfers.approve`/`.reverse` | None now: nobody can obtain the codes; one preset slice for vouchers and transfers later |
| S3-B | Soft Closed period at approval | Refused always (like vouchers); soft-closed posting rule later for both |
| S3-C | Approval-policy engine coverage of transfers | Independent-approver rule only; extend with vouchers and stock before the gate opens |
| S3-D | Rejection of a submitted transfer back to draft | No rejection: cancel and re-enter (a guard replacement with Q-A of 0064 would be needed) |
| S3-E | Posting-time and manual-journal funds checks, overdraft | Approval and reversal only (as Q-E, Q-F of 0064) |
| S3-F | Post at approval or leave a pending draft entry | Pending draft entry (plan default) |
| S3-G | Prefix and register `cash_transfer` (CT) in numbering | Keep CT (a code list; changeable like any numbering rule) |
| S3-H | Deactivation of a cash account with transfer history | Unchanged (any non-cancelled transfer blocks) |
- **Open Lows of the review (no decision needed).** L-5 reversal-entry lines not protected by PostgreSQL (next guard migration), L-9 no test of the 40P01/40001 mapping, L-10 main moved (merge and repeat gates). The same period-gate gap exists for vouchers (merged S2b code): follow-up.
- **Consequences.** Approval alone changes nothing visible (inert). Refusal keeps PR 702 draft and number 0065 reserved. Registry edit: DP-02.

### DP-04. System migration 0045 (PR 704, Phase 4.1 S4a independent-approval framework) and OQ-8

- **State.** Draft, head `7f91bb82` (three `wip` commits of review fixes after the reviewed head `e76af72c`), mergeable per REST. Independent Opus security review at `e76af72c`: **request changes**, 2 High, 3 Medium, 5 Low. The fix commits claim M-1, M-2, M-3 and L-1 to L-4 are addressed (plan section 17); no re-review exists: NOT VERIFIED, a delta confirmation is required. Hosted on the current head `7f91bb82` (read 2026-12-10): `e2e-fullstack` and `merge-gate` red (the harness provisioning breaks, H-1); `pg-shard` 1 to 4 in progress when read and expected red until the registry edit (DP-02).
- **H-1 (the owner-relevant one).** Merged alone, S4a leaves a fresh single-administrator installation unable to grant ANY privileged company role, including the first Company Administrator (`grant-company-admin` exits 9; the e2e harness `orchestrate.mjs` and `scripts/windows-preview/setup-test-environment.ps1` break). An approval needs two different MFA-enrolled identity administrators; a fresh install has one (`bootstrap-admin`). The review's position: S4a merges only together with the bootstrap decision (OQ-8) or after S4b/S7.
- **Decision 4a: OQ-8.** Is the FIRST Company Administrator of a company (no active Company Administrator exists for it) a bootstrap case like `bootstrap-admin` (allowed without approval, re-checked inside the transaction, audited with the operator identity), or does it wait for S7 (DR quorum token verifier)?
  - Recommended (plan section 14): Bootstrap class limited to "the company has no active Company Administrator"; every later privileged grant stays routed through approval. Changes no accounting rule, removes the deadlock; it is a security-policy choice, so not implemented until you answer.
  - Alternative: wait for S7; the e2e harness and Windows preview setup then need another provisioning path (also yours to approve) and S4a stays unmerged longer.
- **Decision 4b: approve system migration 0045 exactly as in the PR** (ODP-01 B Class B; D-524 covered only company 0064). Additive: two new tables (`admin_approval_request` with MAC columns, state-machine trigger, no delete; append-only `admin_restore_epoch`) and two functions; no DROP/ALTER/DISABLE. Recommended: approve after the delta re-review and with OQ-8 answered. The review found the migration additive and the MAC, restore-epoch and single-use design sound.
- **Defaults to confirm or ignore (plan section 12; fail-closed meanwhile).** OQ-1 keep code-defined eligibility now, add the approval permission family with S4b endpoints. OQ-2 route company role assignment through `role.grant.sensitive` in S4b (until then four routes stay a pinned PENDING-ROUTE list: H2 is NOT closed by S4a). OQ-3 no cooling-off for `role.grant.sensitive`, 72 h expiry with 24 h execution window. OQ-4 refuse approver = target (already enforced). OQ-5 `enrolment_code_hash` not secret-bearing (S5 confirms). OQ-6 the 4.3 restore procedure calls `RecordRestoreEpochAsync`. OQ-7 `installation_id` NULL until S7.
- **Registry.** DP-02 (+47; no weights instruction needed).
- **Consequences.** Until OQ-8 is answered S4a cannot merge safely. A yes on OQ-8 reduces your involvement in routine provisioning; the first grant is still audited and limited to companies without an administrator.

### DP-05. Revenue-date design (merged `docs/PHASE-3.13-S4D3-5I-REVENUE-DATE-DESIGN.md`): Q-1, Q-2, Q-3

Context: ODP-02 was answered (D-527: revenue at transfer of control, IFRS 15.31/38, COGS per IAS 2.34). These are the three questions the design left open. Standards status as in the 2026-12-09 package: texts read but not independently reviewed; applicability to a Syrian entity unresolved (F-1).
- **Q-1.** Is the delivery document date the accepted proxy for the date control passes, or is a separate recorded control (acceptance) date needed for some customers? Default until answered: delivery document date; sales with acceptance conditions are outside Release 1 (Pending). Recommended: keep the default. Syrian practice evidence still pending (R-01, R-09).
- **Q-2.** Between control and an unconditional right to payment (IFRS 15.105-108): receivable or contract asset for shape 2? Default: the mapped receivable account of the type, as in direct mode; a contract-asset account needs your chart policy. Recommended: keep the default; no approved account is renamed.
- **Q-3.** One invoice over several delivery dates or periods: commission a reviewed design (one journal and event key per control date) later, or keep the delivery-based configuration for businesses with lagging invoices? Default: Pending (nothing posts, approval continues). Recommended: keep Pending now; decide when a real customer needs it.
- **Consequences of keeping defaults.** Fail-closed for the cases named; no migration; no accounting rule invented.

### DP-06. Phase 4.5 E4 installer layout: owner-reserved items (merged `docs/PHASE-4.5-E4-INSTALLER-LAYOUT.md`, section 11)

None blocks the layout, directories, ACL helper, service registration and uninstall-preservation slices; those create no key material and no workflow. Each item below is yours only when its slice is reached. Recommendations are proposals.

| # | Item | Needed when | Recommendation |
|---|---|---|---|
| 1 | Authenticode certificate: acquisition, custody, timestamping (E9; separate from the update-signing key D-231) | before any signed installer for distribution | Decide acquisition and custody holder; until then unsigned preview builds only |
| 2 | Key custody E5, decision points 1 to 7 of section 9 (where key ring and DB credentials live: DPAPI scope, certificate store, ACL-only file, vault; who generates first secrets; backup of key material; rotation; host migration; TLS certificate custody; whether the installer may do first-admin and MFA setup) | before any installer slice creates key material (Phase 4.1 owner and a named security operator) | No default; answer with the 4.1 security operator; installer limited to layout meanwhile |
| 3 | Licensing and Trial details: online/offline activation, perpetual vs subscription, behaviour at Trial end (Phase 4.2; D-273 requires the wizard to support licensing) | Phase 4.2 | Only placement (`secrets\`, `config\license\`) is fixed now |
| 4 | E10 desktop backend address: owner decision only if the design would relax CSP `connect-src` | E10 | The recommended design (Rust-side validated address, allow-list) does not relax it: no decision unless it is changed |
| 5 | Explicit data-removal step: wording, who may authorize, whether offered in Release 1 | uninstall slice | Not offered in Release 1; if offered, a separate, named-administrator, separately confirmed step, never a silent switch |
| 6 | Default install and data drive policy | installer slice | Keep `%ProgramFiles%` and `%ProgramData%`, configurable; answer only to change |
| 7 | (Informational, not owner-reserved) WiX dependency: a routine D-531/D-048 decision under the dependency gate | first MSI slice | Proceeds as recommended; mention an objection only if you have one |

The first slice that needs a Windows CI job also needs your explicit instruction (workflows are protected).

### DP-07. Retention boundary kinds for `local_party` and `inventory_item` (OWNER-2026-12-09-RETENTION-BOUNDARY-KINDS)

- **Verified status.** ANSWERED 2026-12-09 by ODP-19 = A (D-530): preserve until a verified applicable legal retention basis exists; both kinds stay unclassified (`Unknown`), so nothing becomes eligible; purge execution (R2) stays unbuilt; no migration. **Nothing is open for you.**
- **Only future trigger.** A per-kind boundary is introduced when a verified legal basis is supplied (professional validation, V-13). Not a question now.

### DP-08. ODP direction-only items: exact protected changes still to be presented (D-529)

You approved the direction; the EXACT protected change of each needs separate authorization when presented. Nothing below is authorized.

| ODP | Item | Built / presented (verified in repo) | Missing |
|---|---|---|---|
| 07 | Third parent for tracking entries (OQ-8 of 3.8C; migration plus two allowlist changes) | Presentation package `docs/OWNER-PACKAGE-OQ-8.md` (merged); no branch with the migration found | Exact migration text and allowlist diff to authorize; F9-b to be verified; merge only on your explicit instruction. Note: this "OQ-8" is not the 4.1 OQ-8 of DP-04 |
| 09 | S4d-7 tax migration and second replacement of guard `f_8b49ace7`; tax on deliveries (Q-5b-5) | Design intent only (`docs/OWNER-DECISION-REPORT-3.13-2026-12-08.md` OR-10); no branch found | Exact migration and guard text, after slice 5k |
| 10 | Slice 5k guard replacement (`f_8b49ace7`): build and review, do not merge | Prerequisite check `docs/PHASE-3.13-5K-PREREQUISITE-CHECK.md` (merged, read-only note); no 5k branch found | The 5k branch with the replacement, review, then your authorization to merge |
| 11 | Additive tax categories (CHECK 1..4 of 0022; relates to OPEN-2026-12-08-P1-9-CATEGORIES, D-520, backlog A-2b) | Nothing migration-wise (P1-9 built without a migration as NotApplicable rules) | Exact CHECK replacement and posting-matrix change |
| 15 | Class B guard migration for the 0055/0058 gap (reversal rows inserted in status 5 or 6) | Gap described in OR-15; no migration branch found | Exact guard migration text |

"No branch found" means no open PR or remote branch matching those names on 2026-12-10; the work may exist under another name (NOT VERIFIED).

### DP-09. Items of the 2026-12-09 package that stay pending (no new content)

ODP-22 (twelve-topic data migration and opening-balances package; not a direction, still pending), ODP-18 Q-R7 (separate reviewed design), ODP-17 IFRS 9 expected-credit-loss and IAS 32 gaps, ODP-24 (professional validation, V-13, mandatory before commercial release; no human sign-off is claimed to exist), ODP-23 V-10/V-11 retained. Nothing in the register changed since; no answer is requested in this package.

### DP-10. UI items

- **CashMovementReport, three fields (RM-7c-2).** The reservation `codex/rm-7c-cash-movement-fields` has been registered since 2026-12-07; the ChatGPT track states on issue 558 (2026-12-09) that it has no live work on it and asked the lead to verify and reassign; the branch is NOT found on GitHub (REST 404 on 2026-12-10). A final ChatGPT confirmation on issue 558 is pending (I found none). Ask: confirm the closeout direction, that the lead may release the reservation and implement the three fields itself if ChatGPT does not confirm, so the UI track can close (no discretionary new design). Recommended: yes. This is a coordination matter, not an accounting or security decision.
- **Follow-ups from the PR 692 review (informational; recorded as tracker rows, no owner decision).** Medium G4 for a sealed existing commercial document at 960x600 (first line row not visible without scrolling; pre-existing on main; tracker row `RM-7c-6-G4` ready to paste); Low: Arabic 960x600 list, first data row ends at y=601 in a 600 px window; Low: English 960x600 Unit select truncated ("Selec"). Recommended: schedule a bounded follow-up slice after the UI closeout, or accept for Release 1 preview.

---

## 3. One-page answer sheet

Fill in and return. Anything unanswered stays fail-closed as described.

| DP | Question | Your answer (tick) |
|---|---|---|
| 01 | Apply label `ci-change-approved` to PR 692 on its final head (authorization already recorded) | [ ] done   [ ] not now |
| 02a | Registry edits: [ ] per PR (696, 698, 702, 704)   [ ] approve standing proposal (b)   [ ] authorize 696 and 698 now, standing proposal for the rest | |
| 02b | If standing proposal: R-REG [ ] (i) strict   [ ] (ii) narrow (recommended); include ChatGPT PRs [ ] yes [ ] no; agents may edit `backend.yml` via permission layer [ ] yes [ ] no | |
| 02c | Weights file `tools/verify/pg-shard-weights.json` | not needed (defaults apply); no answer |
| 03 | Approve company migration 0065 exactly as in the owner package | [ ] approve   [ ] refuse   [ ] later; S3-A..H: [ ] as recommended   [ ] changes: |
| 04a | OQ-8 first Company Administrator | [ ] bootstrap class (recommended)   [ ] wait for S7 |
| 04b | Approve system migration 0045 (after delta re-review) | [ ] approve   [ ] refuse   [ ] later; OQ-1..7: [ ] defaults   [ ] changes: |
| 05 | Q-1 / Q-2 / Q-3 | [ ] defaults for all   [ ] changes: |
| 06 | Installer items 1 to 7 | [ ] none needed now   [ ] answers: |
| 07 | Retention boundary kinds | nothing open |
| 08 | Exact protected changes ODP-07, 09, 10, 11, 15 | authorized when each exact diff is presented |
| 09 | Pending items | no answer requested |
| 10 | CashMovementReport reservation released and implemented by the lead if ChatGPT does not confirm | [ ] yes   [ ] no |
