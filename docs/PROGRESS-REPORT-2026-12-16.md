# HASM progress report 2026-12-16 (comprehensive reconciliation; documentation only; evidence: origin/main e1da17897, origin/feature/batch-1-2-cloud 0c0d7b5ac, local/* and launch/* heads read by `git` on 2026-12-16; procedure docs/PROGRESS-REPORTING-PROCEDURE.md)

Author: documentation and reconciliation agent (Sonnet 5.5), read-only analysis of git objects: `git ls-tree`, `git grep`, `git rev-list`, `git merge-base`, `node scripts/ops/roadmap-evidence-refresh.js --resolve-all` (read-only, run against both trees), `node scripts/ops/hasm-query.js owner-open`. NOT executed: any build, unit test, PostgreSQL run (policy: only `scripts/test-pg/cloud-validate.sh`, never run here), browser, Windows or native check. GitHub REST was not queried (no PR is open per the 2026-12-14 report; the integration branch has no hosted CI by design). Labels: VERIFIED(source) = read from named git object today; ESTIMATE = judgement from stated inputs; NOT MEASURABLE = no data exist; NOT VERIFIED = could not be confirmed. The 55-phase denominator and every historical metric are unchanged.

## 0. Answer in five lines
1. The historical metric "24 of 55 phases fully activated = 43.6 %" is unchanged since 2026-11-20 and is kept. It is a binary, activation-only measure and it is failing to reflect progress: since 2026-11-20 backend source grew from 40.8k to 115.4k lines on `main` (131.3k on the integration branch), test source from 37.0k to 169.7k (204.1k), shared frontend from 25.0k to 92.0k (96.1k), migrations from 54 to 123 files (130), with 713 first-parent merges on `main` (section 7).
2. The project is NOT progressing slowly in implementation. It IS slow where the phase metric is flat: activation (about 12.5 % of slices live) and commercial release readiness (0 of 10 acceptance sections). Those two are held by owner decisions, the D-214 posting gates, the D-569 licensing blocker, missing target-platform evidence and missing professional validation, not by coding speed (section 7.3).
3. Evidence-based percentages on the slice basis (T = 359 = 350 register slices + 9 LW-M14 slices; section 3): backend implementation 64.5 % on `main`, 68.7 % on the Cloud integration branch; frontend about 21.7 % (ESTIMATE, bounded); integration and wiring 51.4 % / 53.5 %; activation 12.5 % / 12.5 %; testing and validation 38.3 % / 39.3 %; commercial release readiness 0 % (0 of 10) on every tree. Weighted overall (fixed lifecycle credits, section 3.2) 38.5 % on `main`, 40.1 % on the integration branch (range with two alternative fixed credit tables: 33.5 to 47.8 % and 34.8 to 50.3 %).
4. Remaining effort (agent-hours, realistic with optimistic / conservative; ESTIMATE, plus or minus 30 to 50 %): implementation 1,582 (844 / 3,583), integration and wiring 247 (131 / 563), validation 455 (245 / 1,028); total about 2,284 (1,220 / 5,174) on the integration branch, against 2,347 (1,254 / 5,317) on `main`.
5. Calendar: the lane model of the 2026-12-14 audit is unchanged to its resolution (Internal Alpha 2026-12-29 / 2027-01-16 / 2027-03-23; Production 1.0 2027-01-27 / 2027-03-17 / 2027-08-04) because the binding lanes (Codex UI, owner decisions, native and professional evidence) did not move (section 9).

## 1. Headline (M1/M2) and phase classes per tree
Fixed denominator 55. Historical M1 (F/P/MI/RU/B/U): last evidenced 24/10/18/0/0/3, M2 = 24/55 = 43.6 %.
Re-read today (VERIFIED(source) by the evidence tool and the greps in section 2): 3.25 (visual report designer) is no longer unstarted: the designer engine is merged on `main` (class INACTIVE after the 2026-12-14 refresh, routes answer 501). 4.7 (offline drafts) has a server half on the integration branch only.

| Tree | F | P | MI | RU | B | U | M2 |
|---|---|---|---|---|---|---|---|
| main e1da17897 (historical reading 12-14) | 24 | 10 | 18 | 0 | 0 | 3 | 24/55 = 43.6 % |
| main e1da17897 (re-read today) | 24 | 10 | 19 | 0 | 0 | 2 (4.7, 5.3) | 43.6 % (F unchanged) |
| Cloud integration 0c0d7b5ac | 24 | 10 | 20 (adds 4.7 server half merged inert on the branch) | 0 | 0 | 1 (5.3) | 43.6 % (F unchanged) |
| Local deliveries (union of `origin/local/*`, `origin/launch/*`) | as integration | | | | | | LW-V3 is NOT integrated and its review is REQUEST CHANGES, so it is not RU and changes no class |

No phase changed F today: none of the activation gates opened. Two phases (3.25, 4.7) moved out of U. This re-reads M1 only for the phases the evidence tool and greps covered; the P versus MI split of the other phases was not re-derived (carried from the 2026-12-13 reading).

### 1.1 Nine-class classification of all 55 phases
Rule (fixed before counting, mechanical, ESTIMATE where the slice register itself is an estimate): the 24 complete phases = "Fully implemented, activated and validated" (the historical F definition: merged, activated in the production composition, hosted CI; NO release exists and native/professional validation is absent, which is the separate "Awaiting final validation" of Phase 5.3). For the other 31 phases the class is the largest group among the NON-live slices of the register (`docs/strategy/REMAINING-WORK-INVENTORY.md` section 2.1: wired-gated, inert, unmerged, in progress, startable = Not implemented, technically blocked, owner-blocked); ties go to the group nearer to done. 4.0 has no non-live slice and V-7 scenarios are open: Awaiting final validation. 4.8 is Codex-tracked and NOT MEASURED per slice: In progress. 5.3: Not implemented. One class per phase hides live slices (shown in section 1.2).

| Class | main | integration | Local deliveries |
|---|---|---|---|
| Fully implemented, activated, validated | 24 | 24 | 24 |
| Implemented + wired but gated | 13 | 14 | 14 |
| Implemented but unwired | 8 | 9 | 9 |
| Delivered but not integrated | 0 | 0 | 0 (LW-V3 is delivered but unmapped to a phase: listed in 4.2, not a class count) |
| In progress | 1 (4.8) | 1 (4.8) | 1 |
| Not implemented | 2 (4.1 by non-live majority, 5.3) | 1 (5.3) | 1 |
| Technically blocked | 1 (4.7) | 1 (4.7) | 1 |
| Owner-blocked | 5 (3.14, 3.16, 3.18, 3.22, 3.27) | 4 (3.14, 3.18, 3.22, 3.27) | 4 |
| Awaiting final validation | 1 (4.0) | 1 (4.0) | 1 |
| Sum | 55 | 55 | 55 |

Technically blocked and Owner-blocked at PHASE level are few because most phases hold both coded and blocked slices; the slice-level counts are in section 3.1.

### 1.2 Per-phase table (29 incomplete coding phases; L = live, G = wired-gated, U = merged but unwired/inert, N = delivered unmerged, P = in progress, S = startable not implemented, T = technically blocked, O = owner-blocked; main / integration)
| Phase | main class | main L/G/U/N/P/S/T/O | integration class | integration L/G/U/N/P/S/T/O | change main to integration (source-verified) |
|---|---|---|---|---|---|
| 3.8C | gated | 5/9/0/0/0/1/1/1 | gated | 5/9/1/0/1/0/0/1 | reservations R: `Inventory/Reservations`, `ReservationEndpoints.cs`, company 0078 (inert, D-647); S6 `TrackedReturnRule.cs` rule only |
| 3.8D | unwired | 0/0/10/0/0/0/2/3 | unwired | 0/0/12/0/1/0/0/2 | `CompensationJournalWriter.cs`, close-probe clause, pure revaluation write-down arithmetic (slice 1, review APPROVE round 2) |
| 3.8E | unwired | 3/1/2/0/0/0/0/1 | same | same | none |
| 3.12 | gated | 3/3/0/0/0/1/0/2 | same | same | none |
| 3.13 | gated | 1/26/20/0/0/11/8/8 | gated | 1/26/22/0/0/9/8/8 | S5b-b bonus allocator, receivable/payable due alert source (review APPROVE) |
| 3.14 | owner-blocked | 7/3/0/0/0/1/0/4 | same | same | none (D-214 closed) |
| 3.15 | unwired | 0/2/11/0/1/0/1/0 | unwired | 0/2/12/0/1/0/0/0 | M2 GRNI clearing read adapters, purchase-return snapshot (ESTIMATE of slice mapping) |
| 3.16 | owner-blocked | 0/0/4/0/0/0/3/5 | unwired | 0/0/5/0/0/0/2/5 | M2 sales draft adapter and stored-quotation reader (ESTIMATE of slice mapping) |
| 3.17 | unwired | 0/1/6/0/0/2/2/3 | same | same | none |
| 3.18 | owner-blocked | 1/0/1/0/0/0/2/3 | owner-blocked | 1/0/2/0/1/0/0/3 | `ClosingRateConfirmation.cs` + company 0081 (c); `FxRemeasurementRunKey`, `MasterFxRemeasurementPreparation`, period-end preflight (e partial; posting absent) |
| 3.19 | unwired | 1/1/3/0/0/1/1/1 | same | same (cheque write routes `ChequeWriteEndpoints.cs` exist on the branch: slice b candidate COMPLETE, not re-classified, needs the human read) | register routes on branch |
| 3.20 | gated | 0/6/0/0/0/1/0/1 | gated | 0/6/1/0/0/0/0/1 | encrypted statement source store (LB-2) |
| 3.21 | gated | 0/4/0/0/0/1/1/0 | gated | 0/4/1/0/0/0/1/0 | M2 recurring draft port adapter and alert projection (ESTIMATE of slice mapping) |
| 3.22 | owner-blocked | 0/1/1/0/0/0/0/3 | same | same | none |
| 3.23 | unwired | 0/2/4/0/0/0/3/2 | same | same | none |
| 3.24 | gated | 1/1/0/0/0/1/1/1 | same | same | none |
| 3.25 | gated | 0/4/0/0/0/2/1/0 | same | same | none (designer SQL store only on unmerged `claude/m2-cloud-fixes`) |
| 3.26 | gated | 0/4/0/0/0/1/1/0 | same | same | none |
| 3.27 | owner-blocked | 0/0/5/0/0/0/0/8 | same | same | none (0083/0084 candidate SQL not authorized) |
| 4.0 | awaiting validation | 10/0/0/0/0/0/0/0 | same | same | none |
| 4.1 | not implemented (non-live majority) | 7/2/1/0/0/5/0/0 | gated | 7/4/1/0/0/3/0/0 | S6b emergency account and S7b `mfa-dr-reset` in `Hasm.Admin` (fail-closed `dr_verifier_unavailable` until S7 stores exist; slice 1 review APPROVE round 3) |
| 4.2 | unwired | 0/0/6/0/0/2/2/2 | same | same | none (D-569 not cleared) |
| 4.3 | gated | 0/10/3/0/0/0/0/0 | same | same | none |
| 4.4 | gated | 0/3/0/0/0/0/2/1 | gated | 0/3/1/0/0/0/1/1 | apply readiness `Updates/UpdateApplyReadiness.cs` (LB-1) |
| 4.5 | unwired | 0/0/4/1/0/2/2/2 | same | same | none (installer exemption awaits owner hash) |
| 4.6 | gated | 0/5/1/0/0/2/0/0 | same | same | none |
| 4.7 | technically blocked | 0/0/0/0/0/0/3/2 | technically blocked | 0/0/0/0/1/0/2/2 | `OfflineDraftService.cs`, `LocalWork/OfflineDraftsEndpoints.cs` (server half, LB-3) |
| 5.1 | gated | 0/3/0/0/0/0/0/1 | same | same | none |
| 5.2 | gated | 6/3/0/0/0/1/0/2 | same | same | none |
| 4.8 / 5.3 | In progress / Not implemented | not measured | same | same | Codex lane: no `origin/codex/*` branch has a commit after 2026-12-14 |

The slice moves between main and integration (17 slices opened, of which 12 became inert or gated and 5 in progress) are the only source-verified deltas; 4.0 shows 10 live and no open slices. The register totals are 45/94/91/1/1/127 on `main` (T = 359 incl. 9 NEW LW-M14) and 45/96/102/1/5/110 on the integration branch (open = startable + blocked slices). Eight evidence-tool drifts (3.8C S6, 3.8C R, 3.8D CI, 3.8D Q3, 3.18 c, 3.18 e, 4.1 S6b, 4.1 S7b) were read by hand (symbols present in files named above); two are tool false positives on both trees (3.16 skeletons; 3.19 b, both already wired by endpoint classes) and were not reclassified.

## 2. How the evidence was read (per tree)
| Item | origin/main | Cloud integration | Evidence |
|---|---|---|---|
| Head | e1da17897 (2026-12-14 22:21 +01:00, PR #822 docs) | 0c0d7b5ac (2026-12-16); 1,137 commits and 1,490 files (+112,653 / -1,005) ahead of main; main is 0 ahead | `git rev-list --left-right --count` |
| Company migrations on the tree | 0075 (print templates) | 0082 (0076 supplier-invoice clearing, 0077 report designer, 0078 stock reservations, 0079 recurring template, 0080 reversal dimension guard, 0081 FX rate sources, 0082 audit upload evidence); system 0048 on both | `git ls-tree` |
| Activation of migrations | 0072 and 0074 authorized, activation NOT authorized | same; the 0076 to 0082 files come from the owner-authorized exact-hash records of the 12-15 launch; activation NOT authorized | register rows, `docs/INTEGRATION-STATUS.md` |
| PostgreSQL expected-count registry | 3,634 tests | 4,086 tests (DP-02 raise-only; LB-MASTER-02-FULL 37 classes, 186 facts) | `backend.yml` step name on each tree |
| Mapped HTTP routes (`.MapGet/Post/Put/Delete/Patch(` in `Hasm.Api`) | 488 | 504 | `git grep -c` (a count of mapping calls, not a coverage measure) |
| Review records (files in `docs/review-records`) | 1,090 | 1,247 | `git ls-tree` |
| Hosted CI | exact-head CI of the 12-14 merges: 19 success / 14 skipped / 0 failed (2026-12-14 report); the head e1da17897 is docs-only: NOT VERIFIED here | NONE for the batch (by design; one consolidated PR later) | no REST call made today |
| Real PostgreSQL | not re-run | LOCAL EVIDENCE only via `cloud-validate.sh`, as reported by the lead: run 1797455957 shards 3 and 5 of 8 passed on 6d293411; pg-reg6 shards 1 and 2 passed on 5397751d; FULL SUITE PASS on the merge head NOT yet obtained | lead brief; not reproduced by me |
| Native Windows/Tauri | NOT VERIFIED | NOT VERIFIED | no native evidence exists |

### 2.1 Branches that matter (VERIFIED(source) merge-base and counts)
| Ref | Head | State |
|---|---|---|
| origin/local/LW-M1..M3, M6, M12, M13, M14, LW-46, LW-47 | e.g. M14 b0daaab8 | ancestors of `main` (integrated) |
| origin/local/lb-launch (LB-1/2/3), local/lb-next (M2 delivery), local/LW-BATCH1-v2-final, launch/lb-next, lb-next-2, lb-master-01, 01c, 02-full | 3a9ee7f01, 5f1523746, 19d63e7c5, ... | in the integration branch, NOT on `main` |
| origin/local/LW-V3 | 9ac163e7b | delivered, NOT integrated: 54 commits, 88 files (+3,602 / -103: web screens and tests, Lw17 to Lw28 unit tests, `scripts/linux` tests); review REQUEST CHANGES (recorded 2026-12-15); counts as "Delivered but not integrated" |
| origin/local/LW-BATCH1-pre-refresh | bfd6d5fbc | 41 commits not in integration; superseded by `LW-BATCH1-v2-final` (in integration); not counted |
| origin/launch/lb-master-03-full | 9b9a8a9ba | metadata launch commit, 5 commits ahead of both trees; runtime review v08 recorded startup-critical APPROVE for 23ab0bd9, delivery-only DM-1 open; nothing executed by Cloud |
| claude/* ahead of integration | mostly review and prep branches (up to 61 commits: `lbm-03-runtime-v08-review`, `lb-master-03-full-prep` 53, `n6-review-*` up to 23, `mig-guard-harden`, `lbm-n2n3`, `claude/m2-cloud-fixes` 95 commits per the 12-16 recon, now merged as acfacd26) | review and documentation records; the code branches `m2-cloud-fixes` (merged), `phase-3.13-owner`, `3.8D-owner`, `4.1-owner`, `pg-fixes-1` are ancestors of the integration head |

## 3. Evidence-based completion percentages (owner request)
### 3.1 Unit and states
Unit: the 350-slice register of `docs/strategy/REMAINING-WORK-INVENTORY.md` section 2.1 (29 incomplete coding phases, the same unit as the 2026-12-13 and 2026-12-14 readings) plus the 9 NEW LW-M14 slices = T 359. States: 1 live, 2 wired-gated, 3 inert/unwired, 4 delivered unmerged, 5 in progress, 6/7/8 open (startable / technically blocked / owner-blocked). Counts: main 45/94/91/1/1/127 (inventory totals: 45/94/82/1/1/35/36/56 plus the 9 NEW in state 3 and with state 3.16 skeleton tool drift not applied); integration 45/96/102/1/5/110. The 17 slice moves of the integration branch and their source files are in section 1.2. Mapping of the M2 delivery items onto three slices (3.15, 3.16, 3.21) is an ESTIMATE; the other 14 moves are file-verified. The 24 complete phases are shown as a sensitivity (each as ONE unit at 100 %, which understates them, the 2026-12-13 convention).

### 3.2 Credit tables (fixed BEFORE counting; never tuned; alternatives shown)
| State | Implementation | Wiring | Activation | Validation | Lifecycle overall (0.2 coded + 0.2 merged + 0.2 wired + 0.2 validated + 0.2 activated, with validation credited only for live slices) |
|---|---|---|---|---|---|
| 1 live | 1 | 1 | 1 | 1 | 1.0 |
| 2 wired-gated | 1 | 1 | 0 | 0.5 (unit and PostgreSQL tests under hosted CI, no live validation) | 0.6 |
| 3 inert/unwired | 1 | 0.5 (merged and compiled in, no route or command) | 0 | 0.5 | 0.4 |
| 4 delivered unmerged | 1 | 0 | 0 | 0 | 0.2 (coded) |
| 5 in progress | 0.5 | 0 | 0 | 0 | 0.1 |
| 6, 7, 8 open | 0 | 0 | 0 | 0 | 0 |
Validation of an item delivered only on the integration branch (the 12 slices that became inert or gated there) is 0.25 (LOCAL EVIDENCE, no hosted CI), not 0.5. Validation never includes native Windows/Tauri evidence (none exists).
Effort weights: per-slice weights come from the 2026-12-13 section 12.2 per-phase hours divided by remaining slices; they range only 4.5 to 5.0 h per slice, so effort weighting is within 0.3 points of equal weighting (shown below). The phases differ much more in true effort (3.13 versus 5.1), but no per-slice effort history exists: a more discriminating weight is NOT MEASURABLE. The inventory's per-task hours (143 tasks, 2,347 h) cover only REMAINING work and are used for section 5, not for the completed share.

### 3.3 Results (register basis T = 359; in brackets, the sensitivity counting the 24 complete phases as 24 units at 100 %, T = 383)
| Dimension | main | Cloud integration | Local deliveries (union; LW-V3 unmapped to slices, so same as integration) | Formula |
|---|---|---|---|---|
| 1 Backend implementation | 64.5 % (66.7 %) | 68.7 % (70.6 %) | 68.7 % (70.6 %); NOT MEASURABLE per slice for LW-V3 (88 files of web and tests) | (S1+S2+S3+S4+0.5 S5)/T |
| 2 Frontend implementation | about 21.7 % (ESTIMATE) | 21.7 % lower bound, 58.7 % upper bound; central NOT MEASURABLE | same as integration; LW-V3 adds 27 web files, unmapped | the UI register is about 46 units, about 10 delivered (audit 2026-12-14 section 7.2, itself an ESTIMATE); the integration branch adds 17 screen folders (`pages/Lw16` 11, `Lw26` 5, `Lw27` 1) that nothing routes and no `api-client/lw` adapters; if each folder were one distinct unit the bound is (10+17)/46; shared frontend source grew only 92.0k to 96.1k lines on the branch |
| 3 Integration and wiring | 51.4 % (54.4 %) | 53.5 % (56.4 %) | same as integration | (S1+S2+0.5 S3)/T |
| 4 Feature activation | 12.5 % (18.0 %) | 12.5 % (18.0 %) | 12.5 % | S1/T; unchanged by the integration branch because no gate opened |
| 5 Testing and validation | 38.3 % (42.2 %) | 39.3 % (43.1 %) | 39.3 % | credits above; hosted-CI part: only `main`; PostgreSQL facts 3,634 (main) and 4,086 (branch) are counts of tests, not of coverage |
| 6 Commercial release readiness | 0 % (0 of 10 sections A to J of `docs/RELEASE1-ACCEPTANCE.md`) | 0 % | 0 % | sections met on an exact release head; the 2026-12-13 text said 0 of 7 gates, the gate list is not in the current file (conflict, same conclusion) |
| Weighted overall (lifecycle credits) | 38.7 % effort-weighted, 38.5 % equal (42.3 % with the 24 units) | 40.3 % / 40.1 % (43.9 %) | 40.3 % | sum of (weight x lifecycle credit)/sum of weights |
| Alternative credit tables (implementation-heavy: 1/0.75/0.6/0.5/0.25; validation-heavy: 1/0.5/0.3/0.15/0.05) | 47.8 % to 33.5 % | 50.3 % to 34.8 % | | shows the sensitivity to the credits; the headline uses the table of 3.2 |
| Historical metric (kept) | 24/55 phases = 43.6 % | 24/55 = 43.6 % | 24/55 | M2 |

Cross-reading against earlier readings (same unit, but the register was re-enumerated, so differences are not all progress): 2026-12-13 early 49.5 % implementation (T = 325), 2026-12-13 late 56.6 % merged (T = 350 after source verification, +6 points were re-enumeration), `main` today 63.1 % merged (221/350; 64.1 % = 230/359 with the 9 NEW) and the integration branch 66.9 % merged (234/350; 67.7 % = 243/359 with the 9 NEW). Activation 7.6 % (12-13 early) to 12.6 % (12-13 late) to 12.5 % today: flat because no gate opened.

## 4. Local deliveries (separate view)
4.1 Delivered by Claude Local and integrated: LW-M1..M3, M6, M12, M13, M14, LW-46, LW-47 on `main`; LB-1/2/3 (lb-launch), LW-BATCH1-v2-final (Linux deployment files, `scripts/linux`, runbook), lb-next (LB-MASTER-02-FULL: M2 recurring/purchase/sales/reservation/FX adapters and 37 PostgreSQL classes, review REQUEST CHANGES then Cloud fixes round 2 APPROVE, merged as acfacd26 with the owner-authorized `backend.yml` bytes sha256 d322c0e3...7ace6 raising the registry to 3,900 then DP-02 bookkeeping to 4,086) on the integration branch only. Per-slice attribution to Local is NOT MEASURABLE (commits carry no author split).
4.2 Delivered but not integrated: LW-V3 (REQUEST CHANGES, findings not yet closed on origin), `LW-BATCH1-pre-refresh` (superseded). Launched, not started by Cloud: LB-MASTER-03-FULL (candidate 23ab0bd9; startup-critical APPROVE; delivery-only DM-1 open; the final launch reference `launch/lb-master-03-full` 9b9a8a9ba exists; the full 31-test module of the runtime was NOT executed by me).
4.3 Local PostgreSQL results are LOCAL EVIDENCE only.

## 5. Remaining effort, separate buckets (from the inventory, 143 tasks, recomputed by script from the task tables; hours = agent-hours, realistic with optimistic / conservative in brackets; agent-day = 8 h)
Bucket rule (fixed): validation = the 17 tasks the inventory lists under "Performance / validation" and "Release / acceptance" (ACC-009, QA-001..QA-011, SEC-002, SEC-004, BKP-003, WIN-009, LNX-006); integration and wiring = tasks whose dominant state is 2, 3 or 4 (22 tasks); implementation = every other task (104), which still contains the wiring and test parts of partly built tasks, so implementation is an upper bound and integration a lower bound.
| Bucket (tasks) | `main` bdaf9a99 inventory | Integration branch (this report) | Agent-days (realistic) |
|---|---|---|---|
| Implementation (104) | 1,660 (886 / 3,760) | about 1,582 (844 / 3,583): minus 17 opened slices at 2.5 / 4.6 / 10.4 h | about 198 |
| Integration and wiring (22) | 232 (123 / 529) | about 247 (131 / 563): plus 12 newly inert or gated slices at the inventory's implied 1.25 h per wire slice (ESTIMATE) | about 31 |
| Validation (17) | 455 (245 / 1,028) | 455 (245 / 1,028): LOCAL EVIDENCE does not retire any validation task | about 57 |
| Total | 2,347 (1,254 / 5,317) | about 2,284 (1,220 / 5,174) | about 286 |
Reduction versus the 2026-12-14 inventory: about 63 h realistic (2.7 %). The inventory excludes: owner-run steps and external evidence (V-2 owner VM, signing certificate, professional validation), which are calendar allowances in section 9, and Codex UI hours that are partly counted in UI tasks (352 h realistic: 190 / 794). Of the 143 tasks, 89 need an owner decision, hash, activation instruction or owner-run evidence (inventory section 3).
Calendar capacity (audit section 12.1, ASSUMPTION): Cloud 48 / 32 / 20 agent-hours per day, Codex 14 / 9 / 5, Local about 3 packages in 3 to 7.5 days, never binding.

## 6. Remaining work for complete commercial Release 1
Each item names its state at the integration branch; owner items are listed, not decided.
1. Accounting activation (owner-gated): D-214 posting gates closed on every tree (3.13 revenue/COGS effects registered only for `purchase_order`; 3.14 `cash_posting_not_enabled`; 3.15/3.16/3.19/3.17/3.22 posting inert); 3.8C/3.8D tracked posting and compensation/revaluation wiring; 3.18 FX posting and period-end remeasurement (Q-FX, IAS 29 per D2); 3.27 opening-balance apply (0083/0084 candidate SQL not authorized); 3.24 mixed currency; activation of 0072/0074 and 0073/0075 tables (activation not authorized); 3.12 purge (Q3=B code merged, activation instruction missing); 4.3-ACT and CUTOVER-ACT.
2. UI (Codex lane and shared frontend): about 36 of about 46 UI units remaining (ESTIMATE); delivered-unrouted screens `Lw16/26/27`; no `api-client/lw` adapters; 8 report routes unmapped until export codes are decided (DP-01); report designer UI, print designer UI, NC UI follow-ups, offline-drafts queue (4.7 S3/S4); UI-MOD Wave 3 and F1 to F6 per `docs/COORDINATION.md`; the geometry, screenshot, AR/EN gates stay per unit. No `origin/codex/*` branch has a commit after 2026-12-14.
3. Licensing (4.2, D-569 blocker): signed-token store (migration needs exact SQL authorization), seat/company scope, two-person approvers, L4b/L4c wiring, independent exact-head security re-review, key custody and hosting (OD-7), native Windows verification. Licensing activation stays closed. System 0055 (TOFU) is not active; 0072/0074 activation closed.
4. Windows installation and upgrade (4.5, 4.4): installer wizard E5-E11 and signing (pure logic only), the installer exemption patch awaits the owner's exact-hash authorization, signed update pipeline and key custody, V-1/V-2 native installer evidence on a real Windows host, upgrade/restore drills; all NOT VERIFIED natively.
5. Linux server: files exist on the integration branch (LW-BATCH1: `deploy/linux`, `scripts/linux`, runbook; `LinuxDeploymentFilesTests`) but not on `main`; scope is OWNER-BLOCKED by `OWNER-2026-12-14-PENDING-LINUX-SERVER-SCOPE` (the register records a later answer: conflicting rows, section 10); LW-V3's Linux smoke tests are REQUEST CHANGES.
6. Security: 5.2 independent security review; SA-04/SA-05, S5 session revoke, identity S5b recovery workflow, S8 key-retire approvals, emergency-account activation path, MFA DR stores (S7 persistent stores); migration-guard hardening branches in review; D-569 re-review.
7. Performance: 5.1 real 60-minute run on the owner reference environment (8 vCPU, 32 GB, 500 GB SSD), P95 results; none exists.
8. Documentation: API reference (about 504 mapped routes versus 397 reference rows is not a coverage measure; T-ADM-004/LW-M15 not launched), user documentation, runbooks, glossary and QA-08 gates for new UI.
9. Final acceptance (5.3): traceability of SRS 21.1-21.10 scenarios, professional accounting and legal validation (V-13/V-48; engagement outstanding per D9), 0 of 10 acceptance sections, owner's release decision (reserved).
10. Outstanding owner decisions and authorizations (`hasm-query.js owner-open`: 28 open, 37 needs-review, 99 closed of 164 register rows today; list, not decided): installer exemption patch hash; S5 session revoke; licensing N1 (signed token column); CP-4a S6 revision 6 SQL; backup R1-R5; M2b OQ1/OQ2; Linux server scope; L4a licensed-over-limit; migration number allocation and the consolidated authorization package of 2026-12-15; ODR C-1..C-7 exact diffs; DF-03 pin flow; retention boundary kinds; E4-S1 questions; 4.3-ACT/CUTOVER-ACT; REL-ACC (unencrypted backups DEV/TEST only); preset matrix and exact-hash authorizations; specialist engagement for D1/D2/D9; commercial items of D8 at their milestones. The MASTER-02 `backend.yml` bytes were authorized by exact hash and are not re-asked.
11. Unvalidated: hosted CI of the whole batch (none), FULL SUITE PASS on the merge head (not obtained), native Windows/Tauri/WSL, installer, load run, browser/geometry gates for any screen not changed on `main`, the full 31-test module of the MASTER-03 runtime, the LW-V3 findings, and every item labelled ESTIMATE here.

## 7. Is the project slow, or is the metric failing?
### 7.1 Measured velocity (VERIFIED(source): `git ls-tree` / `git grep -c ''` on the named commits; lines of `*.cs` under `src/backend`, `tests`, and `*.ts/*.tsx` under `src/frontend` and `packages`)
| Date (commit on main unless stated) | backend lines | test lines | frontend lines | backend `.cs` files | company+system migration files | docs files |
|---|---|---|---|---|---|---|
| 2026-11-20 (67cb609bf) | 40,811 | 36,972 | 24,971 | 209 | 54 | 110 |
| 2026-12-04 (704a6f1cf) | 72,896 | 103,041 | 77,274 | 418 | 97 | 959 |
| 2026-12-11 (83eac13aa) | 94,407 | 140,926 | 86,792 | 561 | 119 | 2,296 |
| 2026-12-14 main (e1da17897) | 115,391 | 169,681 | 92,013 | 723 | 123 | 2,910 |
| 2026-12-16 integration (0c0d7b5ac) | 131,273 | 204,074 | 96,098 | 903 | 130 | n/m |
Rates on `main` 11-20 to 12-14 (24 days): backend about 3,100 lines/day (21.8k per week), tests about 5,500/day (38.7k per week), frontend about 2,800/day (19.6k per week). By interval backend: 2,290/day (11-20 to 12-04), 3,070/day (to 12-11), 7,000/day (to 12-14). Integration branch: +15.9k backend and +34.4k test lines beyond `main` in about two days. 713 first-parent merges on `main` since 11-20. Lines of code are a proxy, never a progress claim; tests growing faster than code and the 3,634 to 4,086 PostgreSQL registry growth are consistent with validated-by-test work.
### 7.2 Slice-level series (same unit, re-enumerated twice: read the caveat)
12-13 early 49.5 % implemented, 12-13 late 56.6 % merged, 12-14 main 63.1 % merged (221/350), integration today 66.9 % merged (234/350). Effort-weighted since 2026-11-20 on the slice basis: NOT MEASURABLE (no slice reading existed on 11-20; the first reading is 12-13; Table A rows for 11-08 to 12-10 carry n/r).
### 7.3 Reading
Implementation and wiring are progressing fast and accelerating (backend lines per day 2.3k, 3.1k, 7.0k by interval; mean 713 merges in 26 days). The flat 24/55 reflects (a) a binary activation-only definition that credits a phase only when every slice is live, (b) a hard dependency of every remaining phase on owner decisions and closed gates (89 of 143 remaining tasks need owner action; D-214 posting gates, D-569, migration authorizations), and (c) work since 11-20 landing in inert or gated form by design (the inventory shows 94 gated and 82 inert slices). Genuinely slow dimensions, backed by the counts above: feature activation (12.5 %), commercial release readiness (0 of 10), UI (about 10 of 46 units, no Codex commit since 12-14), and validation on target platforms (none). Those are not reflected by commit speed and are the critical path.

## 8. Merged today, CI, migrations, owner blockers (M3 to M8)
- Merged to `main` on 2026-12-16 (UTC): none read (main head is the 12-14 docs merge #822); NOT queried through REST. All 12-15 and 12-16 work is on the integration branch (merge acfacd26 of `claude/m2-cloud-fixes`, 4.1 slice 1, 3.8D slice 1, 3.13 slice 1, pg-fixes merges) with no PR and no hosted CI.
- Migrations (M6): `main` system 0048 / company 0075; integration system 0048 / company 0082; authorized exact-hash SQL is on the branch, activation not authorized; further open SQL: 0083/0084 (3.27), CP-4a S6 revision 6, licensing N1 column, backup R1-R5, cheque forward fixes (T-CASH-008).
- Owner blockers (M7): section 6 item 10.
- CI (M8): section 2; local-ci results of the batch NOT re-read.
- Efficiency (M9): NOT MEASURED (the batch workflow's hosted CI count is zero; no saving claimed).

## 9. Forecast (M10) with deltas
Method: the lane model of `docs/PROGRESS-AUDIT-2026-12-14.md` section 12.1 and 20.7, unchanged parameters. Cloud lane load realistic 786 h (audit 20.7) minus about 60 h of the 63 h reduction in section 5 (some of the 17 moved slices were Local work outside the Cloud lane) is about 726 h, 22.7 days at 32 h/day, still below the Codex UI lane (216 h realistic at 9 h/day from day 5 plus a 4-day tail) that binds the realistic case, so the dates do not move. Best / likely / worst:
| Milestone | Best | Likely | Worst | Delta versus the 2026-12-14 report |
|---|---|---|---|---|
| Code completeness (every slice coded, reviewed and merged, gates off) | 2026-12-29 | 2027-01-16 | 2027-03-23 | unchanged (maps to Internal Alpha of the audit) |
| Functional activation (gates opened where decisions permit) | 2027-01-06 | 2027-02-03 | 2027-05-06 | unchanged (Customer Beta row) |
| RC1 | 2027-01-20 | 2027-03-03 | 2027-07-05 | unchanged |
| Production Release 1 (5.2 review, 5.3 acceptance, licensing service, native evidence, owner's decision) | 2027-01-27 | 2027-03-17 | 2027-08-04 | unchanged |
| Windows installation readiness / Linux server readiness | 2027-01-04 / 2026-12-28 | 2027-01-25 / 2027-01-11 | 2027-03-14 / 2027-02-12 | unchanged |
Why unchanged: coding hours fell about 3 %, but no UI was delivered by Codex since 12-14, no owner decision of section 6 item 10 is recorded as answered after 12-14 except those already counted, and no target-platform evidence exists. The hours-based capacity statement is more favourable than the calendar: at the stated Cloud capacity the implementation hours alone (1,582 h) would take 33 to 79 days of one lane at 48 / 20 h per day; the dates above include parallel Local and Codex lanes, 5 Cloud agents including the lead, and the external allowances.

## 10. Conflicts and inconsistencies found (not resolved)
1. `docs/INTEGRATION-STATUS.md` still names `main` a5952f7c as the end-of-day state; `origin/main` is e1da17897 (docs-only #822 later). A dated state line was added.
2. Two classification systems coexist: M1 (F/P/MI/RU/B/U, 24/10/18/0/0/3) and the mechanical 24/1/27/3 or 24/2/26/3 thresholds of the 12-13 reconciliation; both keep F = 24.
3. `docs/RELEASE1-TRACEABILITY.md` states MERGED 23 / PARTIAL 38 / NOT STARTED 59 in its header; the audit counts 116 rows (audit 2.2); not re-read.
4. Release gates: "0 of 7 gates" (12-13) versus "0 of 10 sections" (12-14 audit); the 7-gate list is not in the current acceptance file.
5. Owner rows: `OWNER-2026-12-14-PENDING-LINUX-SERVER-SCOPE` is PENDING while `QUESTION-REGISTER.md` records an answer (the open row itself states this); `docs/strategy/REMAINING-WORK-INVENTORY.md` says OPEN for items later ANSWERED (its own header note); the owner conflicts are reported, not resolved.
6. The 12-14 inventory states `roadmap-evidence.json` 3.13 remainder as 28 aggregate (not enumerated); the NC remainder is UNVERIFIED (evidence file S4-S8 versus audit S1-S7 merged).
7. `ROADMAP-BASELINE-55.md` states M1 at 2026-12-11 (24/9/12/6/1/3) and the history table records later classes; the 12-14 report did not re-classify; this report does so only where verified (section 1).

## 11. Uncertainties, NOT VERIFIED, NOT MEASURED
Slice mapping of the M2 delivery (three slices) and of NC-S7/S5b-b (two slices); the P versus MI split of phases not touched by the evidence tool; the UI unit denominator (46) and delivered count (10); the effort-weight source (near-uniform); all hosted CI of the integration head; FULL SUITE PASS; native Windows/Tauri; Local attribution; the registry total as a count of tests rather than coverage; GitHub REST state of PRs and checks (not queried). Percentages are indicative, plus or minus about 10 points on the slice basis.

## 12. History row appended to docs/PROGRESS-HISTORY.md: yes.

Documents updated with this report: `docs/PROGRESS-HISTORY.md` (row), `docs/INTEGRATION-STATUS.md` (state line), `docs/roadmap-evidence.json` (block `integrationReading`; classes of `phases` unchanged), `docs/strategy/REMAINING-WORK-INVENTORY.md` (update note). NOT updated: `docs/ROADMAP.md`, which is generated by `tools/roadmap/generate.js` (its progress readings are text inside the generator; `node tools/roadmap/generate.js --check` fails on any manual edit, and `tools/**` is outside the scope of this reconciliation). The reading intended for ROADMAP.md is the section 0 and 3 of this report; the next authorised edit of the generator should carry it.

## 13. Addendum (2026-12-16, later): MASTER-03, scope label, task-by-task effort

- **Scope label (owner instruction).** The 359-slice figures in sections 1 to 3 (T = 350 register slices plus 9 LW-M14 slices) are metrics for the PREVIOUSLY INCOMPLETE phases (29 coding phases) only, NOT the entire product. The 24 completed phases are outside T. The whole-product reading, with its formula and inputs, is in section D of `docs/evidence/effort-plan/EFFORT-PLAN-2026-12-16.md`: indicative 44 to 51 percent (lower bound 43.9 percent counting each complete phase as one slice; about 50.6 percent with the source-line weighting), plus or minus 10 points, not an acceptance metric.
- **MASTER-03 delivery (Local, `local/lb-master-03-full` @ a6ff814d4, 17 new code and test files plus 6 evidence files, base 9b9a8a9ba).** Independent Opus review: APPROVE for the exact head (0 Critical/High/Medium, 5 Lows; `docs/review-records/lbm-03-delivery-review-2026-12-16.md`); reviewer reproduced Hasm.Infrastructure.Tests 5974 passed / 0 failed / 0 skipped and the 66 targeted tests, 6 of 6 mutation probes caught, licensing scans green. Merged into `feature/batch-1-2-cloud`; DP-02 registry lines added (2 PostgreSQL classes, header 4088). Both PostgreSQL classes are LOCAL EVIDENCE from Local only; NOT yet run through cloud-validate. State: delivered, reviewed, merged, INERT (nothing registered, routed or activated). Remaining Cloud wiring is task-by-task in the effort plan (about 28.5 h likely); only the stock report family can be registered now, the cheque, receivables and aggregation families wait for permission-code decisions; N-1 stays blocked-partial. Slice credit for MASTER-03 is not yet in the percentages above (those were computed before the delivery); the delivery moves five slices from not-implemented toward implemented-unwired, no activation.
- **Task-by-task effort.** The plan re-derives all 143 inventory tasks one by one (implementation, wiring/activation, validation separately): total likely about 2,143 agent-hours (best 1,144, worst 4,821), versus 2,284 in section 5 (generic per-slice subtraction). The two bucketings differ (activity inside a task versus whole task by state); the plan contains a like-for-like bridge. Measured finding: Local code authoring is about 2 to 4 percent of the inventory per-slice hours, so Cloud intake (review, fixes, wiring, permission decisions, registry, PostgreSQL validation) dominates and more inert components do not shorten the path to Release 1; finishing whole phases does.
- **Owner decisions.** See `docs/evidence/owner-decisions/OWNER-DECISIONS-2026-12-16.md`: 22 stale or superseded blocker entries found, 10 genuinely unresolved owner items. The conflict list in section 10 is unchanged except that the installer exemption patch is authorized (register row 694) and is no longer an outstanding decision.
- **Not verified:** hosted CI (none for the batch), a full-suite PostgreSQL PASS on the merge head (pg-full3 running), native Windows/Tauri/WSL evidence.
