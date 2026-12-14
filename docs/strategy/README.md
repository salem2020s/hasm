# Strategy set for the remaining HASM work: ENTRY POINT

Status: documentation only (prepared and reconciled 2026-12-14). Nothing in `docs/strategy/` is an owner decision, an authorization, an activation, a protected-file change, a migration or a professional sign-off. It is the planning input for the next Claude Cloud session and for Claude Local. Basis: `origin/main` `a5952f7c4082c922d1cab8924831bfa9f80760cd` (PR #818 merged). The set was assembled from three preparation branches (`docs/strategy-batch0-questions`, `docs/strategy-batches`, `docs/owner-decision-package-2026-12-14`); contradictions found while merging them are recorded once in [RECONCILIATION-LOG.md](RECONCILIATION-LOG.md).

## Current state (updated 2026-12-14 after the Batch 0 reconciliation; documentation only)

- `origin/main` = `edfe38896` (PR #821 merge; no strategy-relevant code change since the first set). Strategy work continues on `docs/batch0-consolidation` (Batch 0 reconciliation R1-R3 with independent reviews integrated into the register) and its sub-branches `docs/batch0-docsA/docsB/design1/designfix/localpkg`; none is merged and no PR is open for them (deferred hosted CI policy).
- DONE in this set: reconciliation of all 223 questions (R1 77, R2 70, R3 76, reviewed); plans recomputed (this update); design specs DS-00..DS-16 prepared (derived, `NEEDS FIDELITY REVIEW`, owner-owned edits by the lead); CI-and-push policy re-verified. NOT done: owner decisions (112 need the owner), implementation of any task, hosted CI of any batch, native validation, professional validation.
- Totals after the update: 143 tasks (BATCH-1 80, BATCH-2 63), about 2,347 h human-equivalent realistic (ESTIMATE); five tasks added (T-SAL-004, T-RPT-007, T-CASH-008, T-UI-008, T-UI-009). Allocation v2 (`ALLOCATION-V2.md`) supersedes the Local/Cloud numbers of `ASSIGNMENT-RECOMMENDATION.md`: Local about 35 percent including T-UI-002..006, with the design owned by Cloud on reusable page patterns. Codex is not a dependency of any task.
- Terms used throughout: implemented = merged code; wired = referenced by a route or command; active/operational = enabled for a named role or company by an owner act; validated = evidence bound to the exact head. Today most merged work is implemented but not wired, and nothing in this folder is validated.

## 1. Where to begin reading (in this order)

1. This file, then [HANDOVER.md](HANDOVER.md) (state of main, PRs, branches, blockers; final state recorded after the merge of PR #819, main `7df6acaa`).
2. `CLAUDE.md` (binding rules) and `docs/DECISIONS.md` plus `docs/INTEGRATION-STATUS.md` (approved decisions and the owner-decision register).
3. [RECONCILIATION-LOG.md](RECONCILIATION-LOG.md): what the three source branches contradicted and how it was resolved or what needs the owner.
4. [batch0/README.md](batch0/README.md), then [batch0/OWNER-DECISIONS-OUTSTANDING.md](batch0/OWNER-DECISIONS-OUTSTANDING.md) (what only the owner can decide) and the register [batch0/QUESTION-REGISTER.md](batch0/QUESTION-REGISTER.md).
5. [ASSIGNMENT-RECOMMENDATION.md](ASSIGNMENT-RECOMMENDATION.md), then your batch plan: [BATCH-1-PLAN.md](BATCH-1-PLAN.md) (proposed Local) or [BATCH-2-PLAN.md](BATCH-2-PLAN.md) (proposed Cloud).
6. [CROSS-BATCH-DEPENDENCIES.md](CROSS-BATCH-DEPENDENCIES.md), [DEPENDENCY-MAP.md](DEPENDENCY-MAP.md), [REMAINING-WORK-INVENTORY.md](REMAINING-WORK-INVENTORY.md) (task ids, evidence, definitions of completion), [VALIDATION-AND-RELEASE-REMAINING.md](VALIDATION-AND-RELEASE-REMAINING.md).
7. [CI-AND-PUSH-ASSESSMENT.md](CI-AND-PUSH-ASSESSMENT.md) (how pushes and the single PR behave under the current CI).

## 2. Which documents are authoritative

- **Authoritative for requirements and decisions:** `docs/SRS.md`, `docs/DECISIONS.md`, `docs/INTEGRATION-STATUS.md` (owner-decision register), `docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md`, `docs/ROADMAP.md`, `CLAUDE.md`, `docs/COORDINATION.md`.
- **Authoritative for the plan (proposals until the lead and owner accept them):** the files of this folder, in particular the task ids `T-<AREA>-<NNN>` of REMAINING-WORK-INVENTORY.md and the question ids `Q-<AREA>-<NNN>` of the register. Questions and answers live ONLY in the register; ANSWER-REGISTER.md is an index.
- **Superseded or historical (read for evidence, do not follow where they differ):** `docs/PROGRESS-AUDIT-2026-12-14.md` (its sections 14.4/20.4 list branches as unmerged that are merged, "LW-M15" means Linux there, several owner items are shown open that were decided; see the log), `docs/OWNER-DECISION-PACKAGE-2026-12-13.md` and `docs/OWNER-DECISION-REPORT-2026-12-13.md` (superseded by the 2026-12-14 package where they differ), the task-id-free earlier registers. Where a tracker contradicts a decision, the decision wins (D-619: never reopened).
- **The 2026-12-14 owner decision package** is [docs/owner-requests/OWNER-DECISION-PACKAGE-2026-12-14.md](../owner-requests/OWNER-DECISION-PACKAGE-2026-12-14.md) (DP-01..DP-25); every DP id is absorbed by at least one register question (batch0/OWNER-DECISIONS-OUTSTANDING.md section 4).

## 3. What is approved, what is not

- Approved: whatever is in `docs/DECISIONS.md` and the owner-decision register. The register of this folder cites those answers for its **54 APPROVED questions** (not reopened).
- Not approved: the **144 PROPOSED** questions (a recommended answer exists, nobody decided) and the **25 OPEN** ones (no responsible proposal possible without evidence or an owner act). **112 questions need the Product Owner** (PO approval Y; none of them APPROVED). Counts are per [batch0/ANSWER-REGISTER.md](batch0/ANSWER-REGISTER.md): 223 questions; BATCH-1 150, BATCH-2 67, both 6.
- The research the owner or ChatGPT must supply (accounting specialist, IFRS and tax sources, exchange-rate source): [batch0/RESEARCH-PLAN.md](batch0/RESEARCH-PLAN.md).

## 4. The two batches

- **BATCH-1 (plan: BATCH-1-PLAN.md): 80 tasks, about 1,165 h realistic (first draft 77 / 1,125 h); Local-executed share about 511 h plus Cloud slices.** The financial, commercial and inventory core with its reporting, print and operations surface (3.8C/D/E, 3.12 attachments, 3.13 to 3.27, the D-214 activation program, LW-M14 wiring, LW-M15 API/CLI reference, scenario and invariant tests). Rationale: these tasks are the ones the existing Local packages (LW-M6, M12, M13, M14) already delivered and are dependency-closed behind interfaces, tests and request files; about 505 h (45 percent) is Local-capable, the Cloud-owned rest (migration SQL and generators, permission catalog and presets, Program.cs wiring, registry, protected files, accounting policy, Opus reviews, activation, owner interface) is executed by Cloud inside the batch.
- **BATCH-2 (plan: BATCH-2-PLAN.md): 63 tasks, about 1,182 h realistic (first draft 61 / 1,142 h); Cloud-owned except T-UI-002..006, T-LNX-002/004/005 and test/document parts of QA tasks (Local, ALLOCATION-V2).** Platform, security, licensing, backup/update/installer, Linux, desktop offline drafts, performance validation, all UI/UX and design-fidelity work, release validation and documentation. Rationale: dominated by items Local may never touch (security, licensing, protected files, the installer on real Windows, owner-supplied VM evidence, UI fidelity governance); design continuity is Cloud-owned on reusable page patterns and no plan depends on Codex.
- **Assignment rule and cross-batch cut:** ASSIGNMENT-RECOMMENDATION.md; 32 of 174 task edges cross the cut (CROSS-BATCH-DEPENDENCIES.md). The cut and the allocation are APPROVED by the Product Owner (D-634, 2026-12-14).
- **Already completed (no re-implementation):** T-ADM-007 (PR #818, merged `a5952f7c`); T-ADM-008 (Local-environment tooling, complete but unmerged and closed, needs Q-ADM-011); T-WIN-008 (installer executors on `claude/lw-m12-installer`, unmerged). The packages LW-M6, LW-M12, LW-M13, LW-M14, `pkg-m2b`, `pkg-purch`, `pkg-backup`, `pkg-lic` are merged but mostly **unwired or inert** (Program.cs has no reference to the LW-M14 endpoint classes; verified on main `a5952f7c`); wiring and activation are tasks, not done. 11 tasks are "inert/unwired" and 9 "wired-gated" per the inventory state column.
- **Blocked (BATCH-1 19 tasks, BATCH-2 15 tasks marked `BLOCKED: Batch-0/owner` in the plans):** by owner answers or authorizations (sittings A-G of OUTSTANDING; exact SQL hashes; D-214 gate instructions), by professional evidence (accounting specialist V-13/V-48, Syrian IFRS and tax sources), by external items (signing certificate, hosting, reference VM, native Windows/Linux runs), and by the licensing activation blocker D-569. A further group is `tech-blocked` (waits for a prerequisite task, not an owner). T-IDN-005 (AD/Kerberos) is OUT of Release 1 (D-080) and must not start (log C-10); T-LNX-001 is startable (the Linux direction is accepted, R3); T-LNX-006 still needs the owner environment.

## 5. What must be completed BEFORE implementation starts

Neither batch starts until (a) its scope in the plan is reviewed and accepted by the lead and the owner, and (b) the Batch 0 decisions it needs are answered: at minimum the sittings that unblock the first milestones (Sitting A permissions/presets, Sitting B accounting and business policy, the migration-number allocation Q-ADM-010, and for each migration the owner's exact-hash authorization). Until then work is limited to what the plans label `READY-NOW` and fail-closed. The owner's one-line confirmations of the findings (log section C) are requested first. Dependency-ready tasks that need no Batch 0 answer are exactly the rows labelled `L0 READY-NOW` in the plans: 11 tasks (190 h) in BATCH-1 and 9 tasks (160 h) in BATCH-2 (section 4.1 of each plan).

## 6. Policy summary (applies only to future Batch work, NOT retroactive)

- Pushes to non-PR branches (`claude/*`, `local/*`, `feature/*`, `docs/*`, `batch/*`, `codex/*`) trigger no hosted CI (verified by the `on:` blocks of all workflows). Open the single PR to `main` only when BOTH batches are complete and integrated; then every required check, the independent full-diff review and the exact-head gates apply unchanged. The standing exceptions of `CLAUDE.md` (Local-First section) are unchanged: separate PRs remain permitted for protected or owner-authorized migrations, sensitive accounting changes needing their own Opus review, urgent security fixes, unavoidable dependencies and excessive review size. Three measurable risks (3000-file cap of `verify-head`, 45-minute PostgreSQL shard timeout, 45-minute merge-gate wait) are measured first; a minimum owner-approved change is requested only if a threshold is hit. Details and numbers: CI-AND-PUSH-ASSESSMENT.md. No workflow, tool or check is modified by this set.
- The existing working model is unchanged: existing open and merged PRs finished under the old rules, the Autonomous merge policy, independent reviews, protected-file rules and the pre-merge target-platform validation (`docs/PRE-MERGE-TARGET-VALIDATION.md`) continue to apply.

- **Continuous progress preservation (owner directive 2026-12-14, D-635).** Cloud (lead and subagents) commit and push to their assigned development branches at most every 15 minutes of productive work when eligible changes exist, after milestones, before refactoring/integration/compaction/rotation, near usage limits and before handing over; WIP is labelled and never presented as validated; the lead verifies the remote head (`git ls-remote`) before reporting work as preserved and makes sure a finished, failed or limit-stopped subagent's work is pushed. Local commits are local only until the owner's one-line push is verified (the console cannot push; see `docs/local-worker/ASSIGNMENT-LW-BATCH1.md` section 6 item 7). No push to `main`, no intermediate PR, no intermediate hosted CI.

## 7. Hard rules (reminders; the sources are CLAUDE.md and the cited documents)

- No new tools or infrastructure for this plan. D-214 stays closed (posting gates opened only by the owner's instruction with exact-head evidence). No migration without the owner's exact-hash authorization (generated names are never reused; numbers are allocated in `docs/INTEGRATION-STATUS.md`).
- Claude Local never touches protected files, migrations, schema generators, the decision register, accounting policy outside the approved SRS, credentials or the network; it never merges or approves; its output is untrusted until reviewed (`docs/LOCAL-WORKER-ALLOCATION.md`).
- Cloud: at most five agents including the lead; PostgreSQL validation only through `scripts/test-pg/cloud-validate.sh`; one writer per worktree and branch; independent review of every batch PR (Opus for accounting/security/architecture).
- Evidence is never claimed without being executed; source, browser, real-backend and native evidence are reported separately.

## 8. Files in this folder

| File | Description |
|---|---|
| [README.md](README.md) | This entry point. |
| [HANDOVER.md](HANDOVER.md) | State of main, merged and open PRs, unmerged branches, blockers and per-batch remaining work; sections the lead must still fill are marked. |
| [RECONCILIATION-LOG.md](RECONCILIATION-LOG.md) | Every contradiction between the source branches and main, once each, with resolution or "owner confirmation needed". |
| [REMAINING-WORK-INVENTORY.md](REMAINING-WORK-INVENTORY.md) | Verified inventory of what remains for Release 1: 143 tasks `T-<AREA>-<NNN>` with state, evidence, definition of completion, dependencies, Batch-0/DP ids, effort estimates (about 2,347 h realistic), work that exists outside main. |
| [DEPENDENCY-MAP.md](DEPENDENCY-MAP.md) | Edge types and the dependency edges between tasks, the DP-to-task table, the question-to-task table (section 6.2), the migration-number order and shared artefacts. |
| [BATCH-1-PLAN.md](BATCH-1-PLAN.md) | The 80-task plan of the core batch: scope, numbers, phases, task table, what can start now, internal milestones, required Batch-0 answers, database changes, validation, definition of completion. |
| [BATCH-2-PLAN.md](BATCH-2-PLAN.md) | The same for the 63-task platform, security, licensing, delivery, UI and release batch. |
| [ASSIGNMENT-RECOMMENDATION.md](ASSIGNMENT-RECOMMENDATION.md) | Proposal: BATCH-1 to Claude Local with Cloud-owned slices, BATCH-2 to Claude Cloud; packages, bottlenecks, day-0 idle check. |
| [CROSS-BATCH-DEPENDENCIES.md](CROSS-BATCH-DEPENDENCIES.md) | The 32 edges and 7 shared artefacts that cross the cut and the earliest point each side can proceed. |
| [VALIDATION-AND-RELEASE-REMAINING.md](VALIDATION-AND-RELEASE-REMAINING.md) | Release acceptance sections A to J, target-platform validation, the final validation and release strategy (section 9) and what evidence is still missing (nothing is claimed as met). |
| [ALLOCATION-V2.md](ALLOCATION-V2.md) | Local/Cloud allocation v2 (supersedes the numbers of the assignment recommendation); edited by the lead. |
| [design/README.md](design/README.md) | Design continuity: page patterns, specs DS-00..DS-16, remaining design deliverables; edited by the lead. |
| [CI-AND-PUSH-ASSESSMENT.md](CI-AND-PUSH-ASSESSMENT.md) | Read-only inspection: pushes to non-PR branches run no hosted CI; open one PR when both batches are complete; three measurable risks; minimum owner-approved changes only if thresholds are hit. |
| [batch0/README.md](batch0/README.md) | How the Batch 0 register is organized, counts, how the owner answers, the Batch-field mapping rule (section 6). |
| [batch0/QUESTION-REGISTER.md](batch0/QUESTION-REGISTER.md) | The single source of truth: 223 questions `Q-<AREA>-<NNN>` with the owner's 13 fields, status, class, batch and answer text; findings 1-12 on top. |
| [batch0/ANSWER-REGISTER.md](batch0/ANSWER-REGISTER.md) | Generated-style index of the register with status, batch and DP cross-reference; counts. No answer text of its own. |
| [batch0/OWNER-DECISIONS-OUTSTANDING.md](batch0/OWNER-DECISIONS-OUTSTANDING.md) | The 112 entries that need the Product Owner grouped in sittings A-G, blocker view, confirmations of findings, DP cross-reference. |
| [batch0/RESEARCH-PLAN.md](batch0/RESEARCH-PLAN.md) | Research packages RP-01..RP-12 for the research and professional-validation questions. |

## 9. Locations and revisions

Main at the time of writing: `a5952f7c4082c922d1cab8924831bfa9f80760cd`. Source branch revisions merged into this set: `docs/strategy-batch0-questions` `e4245bca`, `docs/strategy-batches` `e894ebe8`, `docs/owner-decision-package-2026-12-14` `adc326b9`. Working branch: `docs/strategy-final`; delivery branch: `docs/strategy-and-state`, PR #819 (which also carries the end-of-day state records). Stable links (the revision is the merge commit of PR #819, see the PR page):

### Document links (stable, `main`)

Revision = the merge commit of PR #819 (see the PR page); the links below follow `main`.

| Document | Permalink |
|---|---|
| README.md | `https://github.com/salem2020s/hasm/blob/main/docs/strategy/README.md` |
| HANDOVER.md | `https://github.com/salem2020s/hasm/blob/main/docs/strategy/HANDOVER.md` |
| RECONCILIATION-LOG.md | `https://github.com/salem2020s/hasm/blob/main/docs/strategy/RECONCILIATION-LOG.md` |
| REMAINING-WORK-INVENTORY.md | `https://github.com/salem2020s/hasm/blob/main/docs/strategy/REMAINING-WORK-INVENTORY.md` |
| DEPENDENCY-MAP.md | `https://github.com/salem2020s/hasm/blob/main/docs/strategy/DEPENDENCY-MAP.md` |
| BATCH-1-PLAN.md | `https://github.com/salem2020s/hasm/blob/main/docs/strategy/BATCH-1-PLAN.md` |
| BATCH-2-PLAN.md | `https://github.com/salem2020s/hasm/blob/main/docs/strategy/BATCH-2-PLAN.md` |
| ASSIGNMENT-RECOMMENDATION.md | `https://github.com/salem2020s/hasm/blob/main/docs/strategy/ASSIGNMENT-RECOMMENDATION.md` |
| CROSS-BATCH-DEPENDENCIES.md | `https://github.com/salem2020s/hasm/blob/main/docs/strategy/CROSS-BATCH-DEPENDENCIES.md` |
| VALIDATION-AND-RELEASE-REMAINING.md | `https://github.com/salem2020s/hasm/blob/main/docs/strategy/VALIDATION-AND-RELEASE-REMAINING.md` |
| CI-AND-PUSH-ASSESSMENT.md | `https://github.com/salem2020s/hasm/blob/main/docs/strategy/CI-AND-PUSH-ASSESSMENT.md` |
| batch0/README.md | `https://github.com/salem2020s/hasm/blob/main/docs/strategy/batch0/README.md` |
| batch0/QUESTION-REGISTER.md | `https://github.com/salem2020s/hasm/blob/main/docs/strategy/batch0/QUESTION-REGISTER.md` |
| batch0/ANSWER-REGISTER.md | `https://github.com/salem2020s/hasm/blob/main/docs/strategy/batch0/ANSWER-REGISTER.md` |
| batch0/OWNER-DECISIONS-OUTSTANDING.md | `https://github.com/salem2020s/hasm/blob/main/docs/strategy/batch0/OWNER-DECISIONS-OUTSTANDING.md` |
| batch0/RESEARCH-PLAN.md | `https://github.com/salem2020s/hasm/blob/main/docs/strategy/batch0/RESEARCH-PLAN.md` |
| owner decision package | `https://github.com/salem2020s/hasm/blob/main/docs/owner-requests/OWNER-DECISION-PACKAGE-2026-12-14.md` |

Status update 2026-12-14: Batch 0 approved; docs PR authorised. Final plans, allocation (total 2,347 h, Local 815 h, Cloud 1,532 h), D1-D9 and the non-authorizations are recorded in `docs/DECISIONS.md` D-634.
