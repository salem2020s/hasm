# Handover: strategy set and repository state (2026-12-14)

Status: documentation only. Filled from repository and GitHub facts read on 2026-12-14 (`git`, `gh api repos/salem2020s/hasm/...`); the final state was recorded at ~20:12Z after the merge of PR #819. Any remaining **LEAD TO FILL** marker is unknown. Nothing here is an owner decision or a verification of anything not named.

## Update 2026-12-14 (after the Batch 0 reconciliation; docs-only branch `docs/batch0-docsB`)

- Main: `origin/main` = `edfe38896` (PR #821). Sections 1 to 5 and 7 below record the earlier state (main `7df6acaa`) and are DONE as history; sections 6, 8, 9 and 10 are superseded by this block where they differ. Open branches of this work (none merged, no PR, no hosted CI by design): `docs/batch0-consolidation` (`5cef02d6c`), `docs/batch0-fix`, `-recon1/2/3`, `-review2/-review13/-reviewdesign`, `-design1`, `-designfix`, `-docsA`, `-docsB`, `-localpkg`.
- Remaining tasks (inventory, recomputed by script): 143 tasks. BATCH-1 80 tasks, 1,165 h: startable 17, tech-blocked 29, owner-blocked 18, inert/unwired 7, wired-gated 6, in progress 1, complete-unmerged 2 (the state counts of the earlier line used a different partition). BATCH-2 63 tasks, 1,182 h: startable 16, tech-blocked 25, owner-blocked 13, inert/unwired 4, wired-gated 3, complete-unmerged 1, out of Release 1 1 (T-IDN-005). Total about 2,347 h human-equivalent (ESTIMATE; 1,254 optimistic, 5,317 conservative).
- Decisions needing the owner are unchanged in kind: 112 questions (sittings A to G), plus the residuals R1 R-1/R-2/R-4..R-6, R2 R-1 (tracked-item sales) and R-2 (automatic posting of recurring documents, SRS/D-024 compliant option recommended), R3-2, R3-5..R3-7. Reconciliation corrections (permission code versus preset grant, D-279 (4), D-627, Q-CDF-010) are recorded in the REVIEW files.
- Not done and NOT claimed: implementation of any task, wiring or activation, hosted CI for the combined program, Windows/Linux native validation, professional accounting/legal/tax validation, commercial readiness (signing, hosting, licensing blocker D-569), screen-reader and Arabic terminology evidence.
- Next executable work: the `L0 READY-NOW` rows of both plans (BATCH-1 11 tasks 190 h; BATCH-2 11 tasks 196 h incl. T-LNX-001 and T-UI-009); Local queue per the Local package sequence prepared by the lead on branch `docs/batch0-localpkg` (not on this base); Cloud: C0 package (permission/preset after Sitting A, Q-ADM-010 allocation, shared contracts, T-UI-009).

## 1. Final main SHA

**Final state (read 2026-12-14 ~20:12Z):** `origin/main` = `7df6acaa4da9b687b9e0d37c09701e74f8098fc5` (merge of PR #819, the strategy set and state records; its parent chain: #819 head `cbf33c66`, PR #818 merge `a5952f7c4082c922d1cab8924831bfa9f80760cd` at 19:18Z, #817 merge `bdaf9a99`, #816 merge `e8f3a807`). No pull request is open. The preparation documents are on main in `docs/strategy/` at revision `7df6acaa`.

## 2. Merged PRs (most recent first, GitHub REST `pulls?state=closed`)

| PR | Merged (UTC) | Merge commit | Title |
|---|---|---|---|
| #818 | 12-14 19:18 | a5952f7c | Lows cleanup: close pending low review findings of Batch-1/Batch-2 |
| #817 | 12-14 18:40 | bdaf9a99 | Batch-2 integration (part 1): M2b analysis code, purchasing S6 rev6 design, backup, licensing |
| #816 | 12-14 16:54 | e8f3a807 | Batch-1 integration: NC S7 cheques, CT-4 Batch-D Lows, LW-M13, LW-M6 (includes #811, #812, #814, #815) |
| #810 | 12-14 14:44 | 8a7f5373 | CT-2 Lows |
| #813 | 12-14 14:13 | 5cfffc8e | Docs: 3.27 M2b design revision 3 and owner decision package |
| #808 | 12-14 13:44 | c67bb138 | UI F-1..F-6 integration with the DF-03 geometry pin (protected; owner-authorized); #799: closed (pin folded into #808; REST shows merged flag, merge commit equals #808's: not understood) |
| #807 | 12-14 12:58 | b743ce5a | docs: state sync after the 2026-12-14 merges |
| #809 | 12-14 11:42 | 3c2edbfe | Local PG gate: recursive test-class discovery |
| #802 | 12-14 11:20 | c367d00c | LW-M12 Cloud integration |
| #805, #803, #801, #798, #800 | 12-14 | various | CI serialization, pre-merge target validation rule, Broker delivery, Batch E update-apply, console input fix |

Earlier merges (for example #796 Batch D, #775/#776 UI Wave 3) are in the GitHub list; the full ordered list is available through `gh api repos/salem2020s/hasm/pulls?state=closed`.

## 3. Open PRs and blockers

- Open PRs at the time of preparation: **none** (REST `pulls?state=open` returned an empty list).
- Closed unmerged: #806 `claude/console-interactive-launch` and #797 `claude/batch-f` (both closed 2026-12-14T18:31Z, branches kept) and #804 `claude/broker-windows-compat` (closed 10:45Z). #799: closed (pin folded into #808; REST shows merged flag, merge commit equals #808's: not understood).
- Blockers: see section 9 and [batch0/OWNER-DECISIONS-OUTSTANDING.md](batch0/OWNER-DECISIONS-OUTSTANDING.md); licensing activation blocker D-569 (compromised-signing-key allow-list) stays until all High and Medium findings are fixed and an independent exact-head re-review exists; D-214 posting gates closed; protected migrations need exact-hash authorization.

## 4. Completed but unmerged (branches on origin; commits ahead of main counted on 2026-12-14)

| Branch | Head | Ahead of main | What | Remaining |
|---|---|---|---|---|
| `claude/lw-m12-installer` | `2521a5fe` | 4 | InstallExecutor, InstallPorts, UninstallExecutor and tests; exemption request (patch rev 3, sha256 `fb900110a3b8d13368cc4007a365467e92c0a0e636bbb50bdaee88d50d1ee86e`) | merge main in, the owner's exact hash (Q-WIN-001), a real-Windows run: T-WIN-008 |
| `claude/local-direct-push` | `5cbec2a0` | 5 | direct push through one fixed console command | owner Windows/WSL run (Q-ADM-011), T-ADM-008 |
| `claude/console-interactive-launch` | `4a51c1c2` | 3 | interactive console launch fix (PR #806 closed) | same |
| `claude/batch-f` | `3205c419` | 21 | Windows Broker (credential-free); frozen, Broker discontinued 2026-12-14 | none (out of scope) |
| `docs/lw-m15-package` | `d9c5af9a` | 19 | prepared (NOT launched) LW-M15 assignment: API/CLI reference package | launch as T-ADM-004 under Batch 1 |
| `local/LW-M12`, `LW-M13`, `LW-M14`, `LW-M6` | | 0 | merged (ancestors of main) | none; branches may be retired by the lead |
| `local/LW-M1`, `LW-M2`, `LW-M3`, `LW-46`, `LW-47` | | 0 | older Local branches | merged (0 commits ahead of main) |
| `codex/*` | | see right | Codex UI branches (pushes up to 2026-12-14); Codex out of usage until 2026-12-19 per the lead (UNVERIFIED) | `nc-d1-frontend`, `rm8-frontend`, `ui-f1-f6`, `ui-mod-wave1`: 0 ahead of main (merged); `file-import-visual-fixture`, `privileged-approval-read-design`, `ui-f1-f6-design-review`: 1 commit ahead each; `ui-mod-wave3` does not exist on origin |
| `docs/strategy-final` (merged into the delivery branch `docs/strategy-and-state`, PR #819) | e056e9be | | this reconciled set plus the end-of-day state records | merged by PR #819 |

## 5. Implemented but unwired or inert

Merged to main but not mapped in `Program.cs` or gated off: the LW-M14 report, print, allocation, numbering, tracking, daily-transaction and flow endpoint classes (grep of the `Map...Endpoints` extensions in `Program.cs`: 0 references, 2026-12-14); `pkg-m2b` analysis code (system migration 0049 not authorized); `pkg-purch` S6 revision 6 design (register SQL not authorized); `pkg-backup`, `pkg-lic` and Batch E update-apply (inert); 3.14, 3.15, 3.16, 3.17, 3.19, 3.22 posting paths (D-214 closed). Per the inventory state column 11 tasks are "inert/unwired" and 9 "wired-gated". Wiring and activation are tasks T-ADM-003, T-RPT-003 and the T-ACC activation program.

## 6. Remaining tasks per batch

- BATCH-1 (proposed Local, 77 tasks): READY-NOW and dependency order in BATCH-1-PLAN.md sections 4, 4.1 and 5. State counts (inventory): startable 17, tech-blocked 29, owner-blocked 15, inert/unwired 7, wired-gated 6, in progress 1, complete 2 (T-ADM-007 merged, T-ADM-008 unmerged).
- BATCH-2 (proposed Cloud, 61 tasks): BATCH-2-PLAN.md. State counts: startable 14, tech-blocked 24, owner-blocked 14 (incl. T-LNX-001), out of Release 1 1 (T-IDN-005, D-080), inert/unwired 4, wired-gated 3, complete-unmerged 1 (T-WIN-008).
- Estimated effort (ESTIMATE, plus or minus 30 to 50 percent): about 1,125 h and 1,142 h realistic (about 2,267 h in total).
- Nothing starts before the scope and Batch 0 prerequisites of README.md section 5 are reviewed and approved.

## 7. Final CI status

- Final CI (VERIFIED by `gh api repos/salem2020s/hasm/actions/runs?head_sha=<sha>` at ~20:12Z): the push runs for main `a5952f7c` (#818 merge) all completed with success (Backend incl. PostgreSQL shards, E2E full-stack, Frontend, Desktop, UI geometry, Verification, Error-code parity, Picomatch validation); the push runs for main `7df6acaa` (#819 merge, documentation only) all completed with success on the same set. No failed run on either. The exact-head checks of PR #819 (`cbf33c66`) were all green and `verify-head` passed before merge. Native Windows/Tauri, Linux-server, real-PostgreSQL-cluster-on-owner-machine and professional accounting validation remain NOT VERIFIED (never claimed).
- This folder is documentation only. Checks this preparation ran: `node tools/verify/check-docs.js`, `scan-secrets`, and a relative-link check of `docs/strategy/**` (results in section 11). No build, test, PostgreSQL, native or professional run was executed by the preparation.

## 8. Outstanding Batch 0 questions

223 questions: APPROVED 54, PROPOSED 144, OPEN 25. 112 need the Product Owner (sittings A-G in [batch0/OWNER-DECISIONS-OUTSTANDING.md](batch0/OWNER-DECISIONS-OUTSTANDING.md)); one-line confirmations of the findings first (RECONCILIATION-LOG sections B and C: C-05, C-06, C-08, C-10, C-13, C-14). 46 entries need research or professional validation ([batch0/RESEARCH-PLAN.md](batch0/RESEARCH-PLAN.md)).

## 9. Blocker summary

| Blocker | Affects | Needs |
|---|---|---|
| D-214 posting gates closed | all T-ACC activation tasks, T-AR-002, T-INV-005 and others | owner instruction after the independent exact-head reviews (Q-ACC-001) |
| Exact-hash SQL authorizations (system 0049-0052, company 0076-0079, guard replacements) | T-CASH-001, T-MIG-*, T-PUR-001, T-IDN-001, BKP-001, LIC, PRT-002 | allocation in INTEGRATION-STATUS (Q-ADM-010), generated bytes, the owner's hash |
| Permission and preset package (Sitting A) | T-ADM-001 and every wiring task | owner decisions (Q-ADM-001, Q-ADM-002, Q-RPT-003 ...) |
| Accounting specialist and sources (V-13/V-48, R-01) | T-ACC-009, T-TAX-001, release | owner engages specialist (Q-ACC-016, Q-ACC-017) |
| Licensing activation blocker D-569 | T-LIC-* | remediation and independent re-review (Q-LIC-001) |
| Real Windows/WSL/Linux evidence | T-WIN-009, T-ADM-008, installer | owner machine (pre-merge target validation) |
| Codex capacity for UI | BATCH-2 UI tasks | stated assumption: out until 2026-12-19, UNVERIFIED |

## 10. Current Local status

Claude Local is IDLE: LW-M14 was delivered and integrated unwired (merged in PRs #816/#817); LW-M15 (API/CLI reference, T-ADM-004) is prepared on `docs/lw-m15-package` and NOT launched; no active reservation is recorded for Local; the recommendation (BATCH-1 to Local) is not yet accepted. Known from the repository: `local/LW-M6`, `LW-M12`, `LW-M13`, `LW-M14` are merged into main (PRs #811, #802, #815, #816/#817); the prepared LW-M15 package is NOT launched; the recommendation is BATCH-1 to Local (ASSIGNMENT-RECOMMENDATION.md), not yet accepted.

## 11. Locations and revisions

| Item | Location | Revision |
|---|---|---|
| This set | branches `docs/strategy-final` (e056e9be) and `docs/strategy-and-state` (delivery branch of PR #819) | head of the PR: see the PR page |
| Source: register | `origin/docs/strategy-batch0-questions` | `e4245bca` |
| Source: plans | `origin/docs/strategy-batches` | `e894ebe8` |
| Source: owner package | `origin/docs/owner-decision-package-2026-12-14` | `adc326b9` |
| Main when reconciled | `origin/main` | `a5952f7c4082c922d1cab8924831bfa9f80760cd` |
| Permalinks | [README.md](README.md) section 9 | stable links on `main` (revision = merge commit of PR #819) |
| Docs checks | `node tools/verify/check-docs.js`, `scan-secrets`, link check | recorded in the final report of the preparing agent (not claimed here before they were run) |

## 12. Batch 0 consolidation state (2026-12-14, Cloud session)

- Consolidated documentation branch: `origin/docs/batch0-consolidation` (base main `edfe3889`; contains the reconciled register, reviews, plans, design baseline, Local package; docs only, no protected file touched). NOT yet merged to main: merging it needs the documentation PR under the existing rules (independent review, exact-head checks); it is also prerequisite P-24 of the Local package (launch base must contain the package documents). No PR has been opened.
- Register: 223 entries reconciled: APPROVED 54, RECOMMENDED 79, CONDITIONAL 65, OPEN 25; residual owner decisions D1-D9 in batch0/OWNER-DECISIONS-OUTSTANDING.md; independent Opus reviews recorded in batch0/reconciliation/REVIEW-*.md, design/REVIEW-*.md, local-worker/REVIEW-LW-BATCH1-PACKAGE.md (all findings fixed).
- Allocation: ALLOCATION-V2.md (Local about 35 percent; owner rejected the UI pilot gate; design baseline = Revision 5 + packages/ui + design/PAGE-PATTERNS.md).
- Local package: docs/local-worker/ASSIGNMENT-LW-BATCH1.md, LOCAL-STARTUP-PROMPT-BATCH1.md, BATCH1-DEPENDENCY-PREREQUISITES.md. Local NOT started. Batch 1 and Batch 2 implementation start only after the Product Owner approves the final plans.
- 2026-12-14 (later): Batch 0 approved by the Product Owner; docs PR authorised (final plans, allocation, UI approach, Local package, C0-C5 milestones; D1-D9 decided; D-634). Hosted CI is deferred: no intermediate implementation PRs, comprehensive hosted CI only after both coding scopes are complete and integrated.
- Next (before approval): owner approval; documentation PR; Cloud milestone C0 (Sitting-A permissions package, Q-ADM-010 migration-number allocation, shared-package prerequisites SP-1..SP-8).
- Head when written: ed1b32793.
