# HASM progress audit 2026-12-14 (source-verified, whole project, forward-looking)

Assessment date: 2026-12-14 (read between about 14:30Z and 15:30Z). Basis: `origin/main` = `8a7f53734e8031c3ac703febfb45516ff307f066` (merge of PR #810, 2026-12-14 15:44 +01:00). Comparable earlier reports: `docs/ROADMAP-RECONCILIATION-2026-12-13.md` (main `152851e2`, section 17 is the slice baseline T = 350), `docs/PROGRESS-REPORT-2026-12-11.md` (phase level), `docs/RELEASE-FORECAST-2026-12-04.md` (milestone forecast). Documentation only: no code, test, workflow or protected file is changed by this report.

**Updated in the evening of 2026-12-14: sections 1 to 19 above are the FIRST version (main `8a7f5373`) and are kept unchanged as the record; the current state (main `e8f3a8071d91`, Batch-1 merged, LW-M14 delivered, five package branches) is in section 20 (changelog "Update 2026-12-14 (evening)"), which supersedes the figures of sections 1, 4, 5.1, 9.3, 11, 12 and 14 wherever they differ, with the same 350-slice unit and definitions.**

## 0. Labels, method, limits

Every statement carries one label (inline, or stated for a whole table in its caption):

- VERIFIED FACT: read by me today from git (`origin/main` or a named ref), GitHub REST, or run output. The command family is named.
- ESTIMATE: my numeric judgement from verified inputs; the inputs and the reasoning are stated; plus or minus 30 to 50 percent unless noted.
- ASSUMPTION: a premise I adopted without evidence; it is marked so the lead can overturn it.
- UNVERIFIED: could not be confirmed (not run, not readable, or sources conflict). Never counted as done.

What I actually executed: `git fetch`, `git log --first-parent`, `git diff --shortstat`, `git grep`/`grep` on `Program.cs` and `src/backend/Hasm.Api` (endpoint wiring), `node scripts/ops/roadmap-evidence-refresh.js --base 152851e2 --ref origin/main` (re-greps 91 slice entries), `node scripts/ops/hasm-query.js owner-open`, `gh api` for pulls, check-runs, workflow runs and merged PRs, `git ls-remote` for branch heads, the PostgreSQL registry header in `.github/workflows/backend.yml`. What I did NOT execute: any build, unit test, PostgreSQL test, E2E, Windows or native check (this is a read-only audit; all test claims below are the PR authors' own statements and are labelled so).

Limits that matter for reading the numbers:

1. The slice register is the one of Dec 13 (T = 350 over 29 incomplete coding phases; `docs/roadmap-evidence.json`, machine-checked for 14 phases, tracker-derived for the other 15). Slices are equally weighted. There is no per-slice effort record. ESTIMATE, about plus or minus 10 points on any percentage.
2. My per-phase split of slices into the eight mutually exclusive categories (section 3) is VERIFIED for the 14 source-verified phases at their Dec 13 classes (the refresh tool reported "ok" for 68 of 91 entries; 23 needed a human decision, which I took) and ESTIMATE for the other 15 phases and for the 3.13 family (74 sub-slices were never enumerated individually).
3. Active agent sessions are not visible to me. "In progress" (category 5) therefore counts only what the repository or an open PR shows; it is 0 slices today. UNVERIFIED whether a Cloud agent has uncommitted work.
4. Native Windows, real-device, screen-reader and professional accounting validation: none exists (VERIFIED by the registers `docs/VERIFICATION-BACKLOG.md` V-1 to V-3, V-13; no evidence file found).

## 1. Executive summary

Headline (T = 350 slices; same definitions as Dec 13, so comparable):

| Indicator | Now | Dec 13 | Projected if all active work lands (section 4.3) |
|---|---|---|---|
| Implementation (code exists on main or in a complete reviewed PR) | 218/350 = 62.3% | 198/350 = 56.6% (Db = 0) | 62.3% (the open PRs are already counted) |
| Integration (on main) | 202/350 = 57.7% | 198/350 = 56.6% | 218/350 = 62.3% |
| Wired (reachable in the production host composition) | 126/350 = 36.0% | not reported | about 144/350 = 41% (ESTIMATE) |
| Operational (live by default, usable without an operator step) | 44/350 = 12.6% | 44/350 = 12.6% | about 45 to 52 (13 to 15%), ESTIMATE |
| Validation (hosted CI plus independent review on the merged head) | 202/350 = 57.7% at source level; real-backend E2E about 13% (ESTIMATE); native Windows 0%; professional accounting 0% | n/a | source level 62.3%; others unchanged |
| Production readiness (sections A to J of `docs/RELEASE1-ACCEPTANCE.md`; Dec 13 reported "0 of 7 gates", its gate list is not in the current text of that file: UNVERIFIED definition, same conclusion) | 0 of 10 sections met | 0 of 7 gates | 0 of 10 |

Phases (55 baseline): 24 complete and live; 29 incomplete coding phases (slice-counted); 4.8 localization/UX (UI track, not slice-counted); 5.3 acceptance (not started, not coding). No phase changed class since Dec 13 (VERIFIED on the merged basis: 24 complete, 2 nearly done, 26 partial, 3 unstarted, as on Dec 13).

What changed in the last 24 hours (VERIFIED from the merge list, section 2.2): 12 PRs merged to main on Dec 14 (#775 Codex Wave 3 UI, #798 Batch E, #800, #801, #802 LW-M12, #803, #805, #807, #808 UI F-1..F-6, #809, #810, #813). Slice credit: merged +4 (3.20, 3.21, 3.26 gained their HTTP APIs, fail-closed), wired-class changes +2 (3.8C S3b expiry correction route, 4.1 S5a security notice reads), and +16 slices completed but waiting in open PRs (LW-M6 #811, LW-M13 #815, NC-S7 #812, plus LW-M12 installer on a branch). "Delivered" is not "integrated": in the 17 hours since the Dec 13 baseline (23:27 +01:00) the slice register gained about 20 slice credits (4 merged, 16 waiting in open PRs or on a branch), 19 of them from the Local worker.

Biggest facts for planning:

1. The binding constraint is integration, not coding. Four Local/Cloud deliveries (#811, #812, #814, #815) are open, every one raises the same PostgreSQL registry line in `backend.yml` (3397 to 3428, 3398, 3426) so they conflict pairwise; #811 is already `dirty` and has a failed merge gate on its head; main's own push CI (Backend) for `8a7f5373` has been queued 27 minutes at the time of reading. VERIFIED (REST).
2. 58 slices (16.6%) wait on an owner decision or an owner-arranged professional/evidence item; 36 (10.3%) wait on a technical predecessor. The remaining free coding is 39 slices plus 9 newly identified (LW-M14) plus about 36 UI units. See sections 3, 5 and 15.
3. Nothing is releasable: no accounting posting is enabled (D-214), licensing activation is blocked (D-569), no native Windows installer run is recorded (V-2), no professional accounting validation exists (V-13).
4. Realistic calendar (section 12, ESTIMATE): Internal Alpha about 2027-01-16, Customer Beta about 2027-02-03, Production 1.0 about 2027-03-17; optimistic 2026-12-29 / 2027-01-06 / 2027-01-27; conservative 2027-03-23 / 2027-05-06 / 2027-08-04. That is about 2 weeks earlier than the Dec 4 forecast in every case (expected 1.0 was 2027-04-02, conservative 2027-08-20), mainly because of delivered work; the ranges are wide because owner latency, professional validation and native evidence cannot be reduced by agent count.
5. The per-PR merge pattern did cost avoidable time (same-line registry conflicts, serial head+main CI cycles, 12 cancelled and 7 failed Backend runs today); the large-batch strategy is estimated to remove 50 to 65 percent of per-package integration overhead (section 13, ESTIMATE).

## 2. Evidence base (VERIFIED FACT, REST and git, read 2026-12-14 about 15:10 to 15:30Z)

### 2.1 Open pull requests (6; `gh api repos/salem2020s/hasm/pulls?state=open`)

| PR | Head SHA | Branch | State | Scope (author statement) | Hosted CI on that head (check-runs) | mergeable |
|---|---|---|---|---|---|---|
| #811 | `ec3b8eb85c58` | `claude/lw-m6-integration` | Ready, 18 commits, 69 files | LW-M6: operational/tax reports, stock valuation, receivables statement, cheque report, report-designer backend (fail-closed); registry 3397 to 3428 | all jobs success (4 pg-shards, e2e-fullstack, desktop-build, ui-geometry) except `merge-gate` = failure (cause not readable from the log: UNVERIFIED) | dirty (conflicts with main) |
| #812 | `43bdde717ee3` | `claude/nc-s7-cheques` | Ready, 7 commits, 8 files | Notification Center S7 `cheque_due` alert source; registry 3397 to 3398 | pg-shards, e2e-fullstack, merge-gate in progress; Verification, parity, docs success | mergeable, blocked (checks pending) |
| #814 | `557c6cb3c884` | `claude/ct4-batchd-lows` | Ready, 11 commits, 26 files | CT-4: Batch-D Lows hardening (V-26, V-25, V-54, LW-M2 F5-F7, LW-M3 L4) | pg-shards in progress; merge-gate failure while siblings pending (expected) | mergeable, blocked |
| #815 | `573a175afa31` | `claude/lw-m13-integration` | Draft, 23 commits, 70 files | LW-M13 integration (M-A reconciliation report, M-B template download, M-C clearing-balance report wired; M-D/E/F purchase/sales endpoints deliberately NOT wired); registry +29 facts, 3397 to 3426 | Backend and Verification queued/in progress | mergeable, blocked |
| #806 | `4a51c1c274e3` | `claude/console-interactive-launch` | Draft | Local console: initial prompt internal, owner TTY kept (fixes "Input closed"); needs real Windows/WSL validation before merge (PRE-MERGE-TARGET-VALIDATION) | not read | behind |
| #797 | `3205c4191621` | `claude/batch-f` | Draft, frozen | Broker + four-agent Local launcher core; Broker DISCONTINUED by owner 2026-12-14, multi-agent initiative FROZEN | not read | dirty |

Previous head of #815 `79d83c36` had a failed Backend run (30 min); #812's previous head `730a1cc6` had a cancelled Backend run and a failed merge gate. VERIFIED (run list).

### 2.2 Merged to main since the Dec 13 baseline (152851e2 to 8a7f5373; 12 first-parent merges, 488 files, +29,328/-675 lines of which `src`+`tests` 204 files +12,673, docs 229 files +10,778)

#775 Codex UI Wave 3 (cheques/receivables read views, mixed alerts, V-16 keyboard; merged 00:51 +01:00); #800 console terminal-input flood fix; #798 Batch E (CT-1 update-apply DB steps inert behind `Hasm__Update__ApplyEnabled`, CT-2 access policy D-596 M-1/M-2/M-3, 3.8C S3b expiry-correction route, 4.1 S5a security-notice reads with the D-575 gate closed, registry 3352); #801 single-worker Broker delivery (later discontinued by owner); #803 CLAUDE.md pre-merge target validation rule (owner-authorized patch); #805 CI serialization of the non-prefixed-update-database class; #802 LW-M12 (print engine API, bank-reconciliation API without close, recurring API, stage-3 load harness, installer executors separated out; registry 3352 to 3397); #809 recursive local-PG test discovery; #807 state sync docs; #808 UI F-1..F-6 integration (shell geometry, Information Panel, tab memory, cash-voucher reference, DF-03 pin 1680 to 1738 under the owner's authorization); #813 3.27 M2b design revision 3 + owner package (docs only); #810 CT-2 Lows (offline MFA coverage revocation approval, H-1 test fix, raise-only registry; registry now 3402).

### 2.3 Branch heads that matter (`git ls-remote`, 8-char SHAs)

| Ref | Head | Meaning |
|---|---|---|
| `origin/main` | `8a7f5373` | integration branch, registry header 3402 tests |
| `local/LW-M13` | `6f11d606` | Local package delivered 2026-12-14 14:50 +01:00 (16 commits ahead of base 245635ed, 64 files, +3,770); integrated by #815 |
| `local/LW-M6` | `761a6341` | delivered 2026-12-14 00:08 +01:00 (8 commits ahead of its base, 54 files, +4,881); integrated by #811 |
| `local/LW-M12` | `f3badbb6` | merged via #802 |
| `local/LW-M1`, `LW-M2`, `LW-M3` | `5e1b2518`, `4b60818e`, `b207218f` | merged (#791, #796) |
| `claude/lw-m14-launch` | `06c80926` | LW-M14 brief, audit, launcher entry; NOT launched (package doc says "PREPARED, NOT LAUNCHED") |
| `claude/lw-m12-installer` | `2521a5fe` | installer executors split out of #802; protected exemption patch awaits the owner's exact hash `fb900110a3b8d13368cc4007a365467e92c0a0e636bbb50bdaee88d50d1ee86e` (register OWNER-2026-12-14-INSTALLER-EXEMPTION-PATCH) |
| `claude/lw-m13-integration` / `-continuation` | `573a175a` / `fd72c957` | #815 head / follow-up branch |
| `codex/ui-f1-f6` | `aa4f4ef6` | taken over and merged by Claude in #808 (Codex out of usage until 2026-12-19, per the lead) |
| `codex/rm8-frontend`, `codex/nc-d1-frontend`, `codex/ui-mod-wave1`, `codex/privileged-approval-read-design`, `codex/file-import-visual-fixture`, `codex/ui-f1-f6-design-review` | `baa40a41`, `66da210a`, `f1855936`, `a7327a77`, `3cf267c8`, `34046c51` | Codex branches; Wave 1 / NC-D1 / F1-F6 are on main; contents of `rm8-frontend` not examined (UNVERIFIED) |

### 2.4 Scale (VERIFIED, `git ls-files` / grep on main)

Company migrations 0022 to 0075 present as generators in `tools/schema` (53 company files, 14 system files, system max 0048; earlier numbers live elsewhere); 649 backend `.cs` files, 678 test `.cs` files, 591 frontend ts/tsx files, 17 full-stack E2E spec files (E2E-001 to E2E-017), 1,058 review-record files, 2,736 files under `docs/`; PostgreSQL expected-count registry 3402 tests. Backend CI wall time on main push: 25 to 41 minutes (6 runs today, MEASURED from `run_started_at`/`updated_at`; includes queueing).

## 3. Category model and denominators (read this before any percentage)

### 3.1 The eight mutually exclusive categories (every slice in exactly one)

Precedence when a slice could fit several: 1 > 2 > 3 for merged work; 4 for finished-but-unmerged work (even if its activation is also gated, the gate is noted); 5 to 8 only for unfinished work, taken in the order 5, 8, 7, 6 (a slice waiting on an owner item is 8 even if it also has a technical predecessor).

| Cat | Name | Test (all VERIFIED unless the phase table says ESTIMATE) |
|---|---|---|
| 1 | Implemented, merged, operational, validated | on main; reachable in the production host composition AND enabled by default; hosted CI green and independent review recorded. "Validated" is source/CI/review level; no native or professional validation exists for anything |
| 2 | Wired, not fully validated or not operational | on main and referenced from `Program.cs` or an Admin command, but fail-closed (permission code in no preset, gate off, activation not authorized) or available only to operators |
| 3 | Implemented, not wired / inert | on main, but no reference from `Hasm.Api`/`Hasm.Admin` (git grep empty) or a pin forbids the reference |
| 4 | Completed, not merged | complete in an open PR or on a delivered branch (`local/*`, `claude/*`) |
| 5 | In progress | visible partial work on a branch or PR (0 today; active sessions not visible, UNVERIFIED) |
| 6 | Remaining, startable now | no predecessor, no owner item |
| 7 | Blocked by a technical dependency | a named predecessor slice, PR, security re-review or validation must land first |
| 8 | Blocked by an owner decision or owner-arranged evidence | owner decision, exact-SQL/diff authorization, professional review, owner-provided environment |

### 3.2 Denominators and double counting

- Phases: 55 (baseline `docs/ROADMAP-BASELINE-55.md`: 13 earlier phases + 42 roadmap phases). The baseline already counts lettered sub-phases as phases (12 of the 42 roadmap phases: 3.7A to 3.7D, 3.8A to 3.8E, 3.9A to 3.9C; 9 complete, 3 partial: 3.8C, 3.8D, 3.8E; plus the lettered members of the 13 earlier phases, all complete). The repository has no separate "subphase" register, so "subphases" in this report are these lettered phases and are not counted a second time; the unit below the phase is the slice.
- Slices: T = 350 over the 29 incomplete coding phases (Dec 13 section 17.4, same enumeration; unchanged here). The 24 complete phases and 4.8 and 5.3 are NOT in T: they appear separately (complete phases as 24 phase units; 4.8 as UI units; 5.3 as the acceptance gate). Adding them as units would give a "sensitivity" number; I report slice figures on T only and the phase figures on 55.
- Newly identified requirement coverage: 9 slices (LW-M14 audit: document movement report, daily transaction report, print sources I and II with labels/standard templates, allocation read surface, bank-reconciliation report, tracking exports and expiry register, numbering register, document flow). They are NOT in T (T stays comparable to Dec 13) and are shown as "NEW", category 6. T plus NEW = 359.
- UI units (4.8 and screens for backend features) are a separate ESTIMATE denominator of 46 units, about 10 delivered and about 36 remaining (section 7.2); never added to T.
- SRS requirement view (independent check, STALE, last edited 2026-12-11, `docs/RELEASE1-TRACEABILITY.md`, 116 rows): 21 MERGED, 36 PARTIAL, 52 NOT STARTED, 4 not mandatory, 3 constraint (VERIFIED counts of that file). Its "NOT STARTED" rows are overstated after Dec 11 delivery (for example row 2.6 deployment models is still listed NOT STARTED although E1 to E4 exist); UNVERIFIED current values. I use it only as a coarse cross-check: about 19 percent of mandatory requirement rows were fully merged on Dec 11 versus 58 percent of slices now merged, because slices are inert-first: requirement rows count only live capability.
- Not counted anywhere above (no slice was credited): tooling and process PRs (console, broker, local PG runner, CI serialization), docs, review records, the D-596 access-policy hardening (CT-2), the CT-4 Lows. They are real work, but they would inflate slice progress.

## 4. Dashboard

### 4.1 Counts and percentages (VERIFIED where marked; the slice split is explained in section 3)

| Level | Total | Complete | Partial / in progress | Unstarted | Basis |
|---|---|---|---|---|---|
| Phases (55), merged basis (Dec 13 definition) | 55 | 24 (43.6%), live, nothing released | 2 nearly done (3.8C 82%, 4.0 90% merged) + 26 partial (incl. 4.8) = 28 (50.9%) | 3 (5.5%): 3.25, 4.7, 5.3 have no merged code (3.25 has a complete designer backend in open PR #811) | VERIFIED vs `tools/roadmap/phases.js` and the table of section 5; same classes as Dec 13 (24 / 2 / 26 / 3) |
| Phases, counting complete unmerged work | 55 | 24 | 4 at 80% or more (3.8C, 3.8E, 3.15, 4.0) + 25 partial (incl. 4.8) = 29 | 2 (4.7, 5.3) | arithmetic on section 5.1: 3.25 becomes 57% implemented |
| Lettered sub-phases (within the 55) | 12 (+ earlier lettered, all complete) | 9 | 3 | 0 | VERIFIED |
| Slices (T = 350, 29 phases) | 350 | 44 live (12.6%) + 158 merged but wired-gated or inert (45.1%) = 202 merged (57.7%) | 16 complete in open PRs/branches (4.6%); 0 visible in progress | 132 (37.7%): 39 startable now, 36 technically blocked, 57 owner/evidence blocked | section 5 table; split of the 15 unverified phases is ESTIMATE |
| Slices incl. NEW coverage | 359 | 202 | 16 | 141 | 9 NEW slices from the LW-M14 audit |
| UI units (not in T) | 46 | about 10 delivered | 0 in an open PR | about 36 | ESTIMATE (section 7.2) |

Note: a "partial slice" does not exist in this register (slices are the atomic plan items); the two slices the audit tool labels PARTIAL (3.14 S6 completeness pass, 4.1 S8) are counted as remaining (category 6).

### 4.2 The five indicators (definitions and current values)

| Indicator | Definition | Now | Label |
|---|---|---|---|
| Implementation | slices with complete code on main or in a complete, independently reviewed open PR/delivered branch (cat 1+2+3+4) | 218/350 = 62.3% | VERIFIED counts, ESTIMATE split for 15 phases |
| Integration | slices on main (cat 1+2+3) | 202/350 = 57.7% | as above |
| Operational | slices that are live by default in the production composition (cat 1) | 44/350 = 12.6% (identical to the Dec 13 "Live" count: the new wiring is fail-closed) | VERIFIED vs Dec 13 recount |
| Validation | (a) hosted CI green and independent review on the head that merged: all merged slices 202/350 = 57.7% (the registry shows 3402 PostgreSQL tests; Backend runs are required checks); (b) real-backend E2E coverage: 17 spec files, covers about the live set: about 13% (ESTIMATE); (c) native Windows/Tauri 0%; (d) professional accounting 0% (V-13), screen reader 0% (V-3) | (a) 57.7%, (b) about 13%, (c) 0%, (d) 0% | (a) VERIFIED rule, (b) ESTIMATE, (c)(d) VERIFIED absent |
| Production readiness | sections A to J of `docs/RELEASE1-ACCEPTANCE.md` met on the exact release head (section 16) | 0 of 10 = 0% | VERIFIED (Dec 13: 0 of 7 gates, same conclusion) |

### 4.3 Projected figure (separate; assumes every active work item lands as delivered)

"Active" = open PRs #811, #812, #815 (and #814, which carries no slices) plus LW-M14 only AFTER delivery (not assumed). Not assumed: #806, #797 (tooling), the installer branch (needs the owner's exact hash and a Windows run), anything blocked by an owner decision.

| Indicator | Now | Projected | Reasoning |
|---|---|---|---|
| Implementation | 62.3% | 62.3% | the 16 slices in those PRs are already counted |
| Integration | 57.7% | 62.3% (218/350) | +16 merged; 3.27 M-B template endpoint and the M-D/M-E/M-F routes land unwired (cat 3) |
| Wired | 36.0% | about 41% (about 144/350) | +4 designer routes, +2 to 3 report engines, valuation, statement, cheque report, clearing report, NC alert source, e2e-017 (ESTIMATE: counts depend on which LW-M6 routes are wired in Program.cs at integration; LW-M13's own PR wires only M-A, M-B, M-C) |
| Operational | 12.6% | 13 to 15% | wired routes answer only to permission codes that no preset holds (VERIFIED for LW-M12 routes in #802: "none in any preset"); only read-only reports whose view permission already sits in a preset become live (UNVERIFIED which) |
| Validation (a) | 57.7% | 62.3% | same rule on three more merges; the 29 new LW-M13 PostgreSQL facts have never run green (Local reported 18 passed, 11 failed before fixes; not re-evidenced): until `cloud-validate.sh` or hosted CI passes they are NOT validated |
| Readiness | 0 of 10 | 0 of 10 | no section moves |

## 5. Phase-by-phase table (every roadmap phase)

### 5.1 Status counts per phase (slices; categories of section 3.1; hours = open slices of cat 6 to 8 at 2.5 / 4.6 / 10.4 h each + cat 4 integration at 1.0 / 1.8 / 3.5 h + 40 percent of cat 3 slices wired at 0.8 / 1.5 / 3.0 h; ESTIMATE; excludes UI, NEW, validation, platform and release buckets of section 11)

tot [44, 82, 76, 16, 0, 39, 36, 57] 350
| Phase | Name | T | 1 live | 2 wired-gated | 3 inert | 4 unmerged | 5 in prog | 6 startable | 7 tech-blocked | 8 owner-blocked | Impl % (incl. unmerged) | Merged % | Wired % | Operational % | Open tasks (4 to 8) | To wire/activate (2+3) | Est. remaining agent-h o / r / c |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 3.8C | Lots, serials, expiry, reservations | 17 | 5 | 8 | 1 | 0 | 0 | 1 | 1 | 1 | 82% | 82% | 76% | 29% | 3 | 9 | 8 / 14 / 32 |
| 3.8D | Back-dated movements, recalculation, revaluation | 15 | 0 | 0 | 10 | 0 | 0 | 0 | 2 | 3 | 67% | 67% | 0% | 0% | 5 | 10 | 16 / 29 / 64 |
| 3.8E | Inventory reports, cost-of-sales | 7 | 3 | 0 | 2 | 1 | 0 | 0 | 0 | 1 | 86% | 71% | 43% | 43% | 2 | 2 | 4 / 8 / 16 |
| 3.12 | Attachments, key management | 9 | 3 | 3 | 0 | 0 | 0 | 1 | 0 | 2 | 67% | 67% | 67% | 33% | 3 | 3 | 8 / 14 / 31 |
| 3.13 | Commercial document framework (+NC) | 74 | 1 | 25 | 20 | 1 | 0 | 11 | 8 | 8 | 64% | 62% | 35% | 1% | 28 | 45 | 75 / 138 / 308 |
| 3.14 | Cash/bank, vouchers, transfers | 15 | 7 | 3 | 0 | 0 | 0 | 1 | 0 | 4 | 67% | 67% | 67% | 47% | 5 | 3 | 12 / 23 / 52 |
| 3.15 | Purchasing | 15 | 0 | 2 | 9 | 2 | 0 | 0 | 1 | 1 | 87% | 73% | 13% | 0% | 4 | 11 | 10 / 18 / 39 |
| 3.16 | Sales | 12 | 0 | 0 | 3 | 1 | 0 | 0 | 3 | 5 | 33% | 25% | 0% | 0% | 9 | 3 | 22 / 40 / 90 |
| 3.17 | Receivables and payables | 14 | 0 | 0 | 6 | 1 | 0 | 2 | 2 | 3 | 50% | 43% | 0% | 0% | 8 | 6 | 20 / 38 / 84 |
| 3.18 | FX differences | 7 | 1 | 0 | 1 | 0 | 0 | 0 | 2 | 3 | 29% | 29% | 14% | 14% | 5 | 1 | 13 / 24 / 53 |
| 3.19 | Cheques | 8 | 1 | 0 | 3 | 1 | 0 | 1 | 1 | 1 | 62% | 50% | 12% | 12% | 4 | 3 | 9 / 17 / 38 |
| 3.20 | Bank reconciliation | 8 | 0 | 6 | 0 | 0 | 0 | 1 | 0 | 1 | 75% | 75% | 75% | 0% | 2 | 6 | 5 / 9 / 21 |
| 3.21 | Recurring documents | 6 | 0 | 4 | 0 | 0 | 0 | 1 | 1 | 0 | 67% | 67% | 67% | 0% | 2 | 4 | 5 / 9 / 21 |
| 3.22 | Inter-branch settlements | 5 | 0 | 0 | 1 | 1 | 0 | 0 | 0 | 3 | 40% | 20% | 0% | 0% | 4 | 1 | 9 / 16 / 36 |
| 3.23 | Operational reports | 11 | 0 | 0 | 4 | 2 | 0 | 0 | 3 | 2 | 55% | 36% | 0% | 0% | 7 | 4 | 16 / 29 / 64 |
| 3.24 | Multi-company aggregation | 5 | 1 | 1 | 0 | 0 | 0 | 1 | 1 | 1 | 40% | 40% | 40% | 20% | 3 | 1 | 8 / 14 / 31 |
| 3.25 | Visual report designer | 7 | 0 | 0 | 0 | 4 | 0 | 2 | 1 | 0 | 57% | 0% | 0% | 0% | 7 | 0 | 12 / 21 / 45 |
| 3.26 | Document and print designer | 6 | 0 | 4 | 0 | 0 | 0 | 1 | 1 | 0 | 67% | 67% | 67% | 0% | 2 | 4 | 5 / 9 / 21 |
| 3.27 | Opening balances, legacy migration | 13 | 0 | 0 | 4 | 0 | 0 | 1 | 0 | 8 | 31% | 31% | 0% | 0% | 9 | 4 | 24 / 44 / 98 |
| 4.0 | Verification infrastructure | 10 | 9 | 0 | 0 | 1 | 0 | 0 | 0 | 0 | 100% | 90% | 90% | 90% | 1 | 0 | 1 / 2 / 4 |
| 4.1 | Identity completion | 15 | 7 | 2 | 1 | 0 | 0 | 5 | 0 | 0 | 67% | 67% | 60% | 47% | 5 | 3 | 13 / 24 / 53 |
| 4.2 | Licensing and Trial | 12 | 0 | 0 | 6 | 0 | 0 | 2 | 2 | 2 | 50% | 50% | 0% | 0% | 6 | 6 | 17 / 31 / 70 |
| 4.3 | Backup and restore | 13 | 0 | 10 | 0 | 0 | 0 | 3 | 0 | 0 | 77% | 77% | 77% | 0% | 3 | 10 | 8 / 14 / 31 |
| 4.4 | Signed manual updates | 6 | 0 | 3 | 0 | 0 | 0 | 0 | 2 | 1 | 50% | 50% | 50% | 0% | 3 | 3 | 8 / 14 / 31 |
| 4.5 | Installer and deployment models | 11 | 0 | 0 | 4 | 1 | 0 | 2 | 2 | 2 | 45% | 36% | 0% | 0% | 7 | 4 | 17 / 32 / 71 |
| 4.6 | Diagnostics, operations, audit retention | 8 | 0 | 5 | 1 | 0 | 0 | 2 | 0 | 0 | 75% | 75% | 62% | 0% | 2 | 6 | 5 / 10 / 22 |
| 4.7 | Desktop offline drafts | 5 | 0 | 0 | 0 | 0 | 0 | 0 | 3 | 2 | 0% | 0% | 0% | 0% | 5 | 0 | 12 / 23 / 52 |
| 5.1 | Performance and load validation | 4 | 0 | 3 | 0 | 0 | 0 | 0 | 0 | 1 | 75% | 75% | 75% | 0% | 1 | 3 | 2 / 5 / 10 |
| 5.2 | Security review and hardening | 12 | 6 | 3 | 0 | 0 | 0 | 1 | 0 | 2 | 75% | 75% | 75% | 50% | 3 | 3 | 8 / 14 / 31 |
| **Total** | 29 phases | **350** | **44** | **82** | **76** | **16** | **0** | **39** | **36** | **57** | **62.3%** | **57.7%** | **36.0%** | **12.6%** | **148** | **158** | **372 / 683 / 1519** |

The 24 complete phases (13 earlier + 3.7A-D, 3.8A, 3.8B, 3.9A-C, 3.10, 3.11) are 100 percent implemented, merged and live, with 0 remaining coding hours; 4.8 and 5.3 are covered in 5.2 and section 7.2.

### 5.2 Phase narrative (area; original requirement; completed; remaining; blockers; evidence). Path prefix `B/` = `src/backend/Hasm.Infrastructure/`, `A/` = `src/backend/Hasm.Api/Company/`, `W/` = `src/frontend/apps/web/src/`. Slice facts are VERIFIED for the 14 phases source-verified on Dec 13 and unchanged per the refresh tool; others are tracker/PR-body based (ESTIMATE where stated in 5.1)

| Phase | Area | Original requirement (plan) | Completed | Remaining | Dependencies / blockers | Evidence |
|---|---|---|---|---|---|---|
| 3.8C | Inventory | tracked lots, serials, expiry, reservations | S1a/S1b flags and registers (0054), S2.0 engine opt-in, S2a-S2e tracked ledger/receipts/issues/transfers/reversal (0056/0057, behind a per-company gate default OFF), S3a expiry, S4a stocktake (0063), S2f activation tooling, S5 settings/balances/trace reads (live), S3b expiry-correction route wired by #798 (privileged, no preset) | S3c expired-stock disposal (OQ-1), S6 returns of tracked goods (OQ-5), reservations contract (D-257); S4b reassignment has no route | OQ-1 CQ-16 mapping shape (owner); S6 needs commercial returns (3.16) | `docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md`, `B/Inventory/ExpiryCorrection.cs`, `A/StockTrackingEndpoints.cs`, `A/ExpiryCorrectionEndpoints.cs` |
| 3.8D | Inventory | back-dated movements, impact preview, recalculation, revaluation, method change | classification, snapshots, calculator, plan storage/approval (0036), executor E1-E3 (internal, unregistered) | CI journal writer, P close-probe, E4/E5 endpoint wiring, Q3 revaluation, Q4 conversion | owner contract for CI (D-214), REVALUATION-CONTRACT RQ-1..16 and Q4 guard diff open; Opus authorship only | `B/Costing/CompensationPlanExecutor.cs`, `docs/PHASE-3.8D-*.md` |
| 3.8E | Inventory reporting | movement report, valuation, cost-of-sales | movement report + subtotals (live), `StockValuationReport` (merged #791, unwired) | valuation endpoint (in #811), cost-of-sales statement | cost-of-sales needs posted COGS (D-214 closed) | `B/Inventory/StockValuationReport.cs`, PR #811 |
| 3.12 | Security / documents | attachments, key management, quota/scan, retention | upload/keys, Phase R, 0072 migration on main, Q3=B legacy-unscanned refusal merged, CT-4 V-54 in #814 | key-rotation drill, 0072 activation, purge enablement | 0072 activation not authorized; retention legal basis D-600 PENDING-EVIDENCE | `B/Attachments/AttachmentService.cs`, `docs/PHASE-3.12.md` |
| 3.13 | Commercial documents | framework: lifecycle, links, effects, notifications | about 46 merged sub-slices (framework, links, effects, NC inbox/S1-S6); only purchase_order registered in production; 1 live rule (#200) | 11 sub-slices not started; S4d3-5k, 5i/5j; S4d-8 activation criteria; NC S7 (in #812) | OQ-A, D-471, ODP-10, V-12 rounding; sales/purchase type registration is activation | `B/Commercial/`, `A/CommercialEndpoints.cs:19`, `docs/PHASE-3.13.md` |
| 3.14 | Cash/bank | accounts, vouchers, transfers, approvals, reports | S1 accounts, S2a/S3a drafts, S4 screens, S5 movement report, PA-2, PA-7 (live); S2b/S3b posting and PA-5 policy merged INERT | S6 completeness pass; PA-1, PA-3, PA-4, PA-8 | D-214 (posting stays closed until recorded accounting and security reviews); owner PA items; exact-SQL for PA-3 | `B/Cash/`, `A/CashVoucherEndpoints.cs`, `docs/PHASE-3.14.md` |
| 3.15 | Purchasing | purchase documents, GRNI, landed cost, returns | S1-S5 (company 0046/0067), S6-S10 pure components (inert), skeletons | LW-M13 M-D/M-E (complete, unwired in #815), S6 register (new design revision + SQL), UI, activation | D-601..D-608 decisions made; new S6 revision with exact SQL hash required; E-2 tax source PENDING-EVIDENCE; D-214 | `B/Purchasing/`, `B/PurchaseAccounting/`, `docs/PHASE-3.15*.md` |
| 3.16 | Sales | sales order, delivery, invoice, return | S1 foundation (0068), skeleton document types (inert, no HTTP) | LW-M13 M-F header endpoints (in #815, unwired), S2.. rest, registration, activation | D-214; Q-S11/S13/S14, Q-PT-1..5 | `B/Sales/SalesModel.cs`, `docs/PHASE-3.16.md` |
| 3.17 | Receivables/payables | open items, ageing, allocation, credit limit, notes | R1/R2 ageing and statements, R3 (0069/0070), R4 credit-limit and R5 note skeleton (inert) | statement endpoint and exports (#811), allocation posting, UI | D-214 (voucher paths), V-12, no allocation permission code yet | `B/Receivables/`, `docs/PHASE-3.17.md` |
| 3.18 | Accounting (FX) | exchange differences, remeasurement | pure arithmetic (unwired); central rate validator (live) | rate source and closing confirmation (migration), realized difference, period-end remeasurement, year-end, screens | Q-FX-1..3 answered 2026-12-11 per `docs/OWNER-DECISION-REPORT-2026-12-13.md` but slices c-f need exact SQL and D-214; rate-source legal evidence PENDING | `B/Ledger/FxDifferenceArithmetic.cs`, `docs/PHASE-3.18.md` |
| 3.19 | Cheques | register, states, policies, entries, reports | state machine, register 0071, policy (unwired); read endpoints (live); Wave 3 read screens (#775) | links, entries (posting), alerts and reports (#811 report, #812 alert source), write screens | D-214 for entries; R-01/D-550 evidence; Q-CHQ-4 permission codes | `B/Cheques/`, `A/ChequeReadEndpoints.cs` |
| 3.20 | Bank reconciliation | statement import, matching, sessions, adjustments | parsers (CAMT.053, MT940, CSV), matcher, service, session manager (0074 on main); API without close wired by #802 | UI, adjustment documents, close/correction (V-37 design first) | 0074 activation not authorized; B.8 conditions V-36/V-37 | `B/BankReconciliation/`, `A/BankReconciliationEndpoints.cs`, `Program.cs:78,154` |
| 3.21 | Recurring documents | schedules, run ledger, scheduler | schedule rules, run engine, ledger (0073), API wired (retry answers 501) | scheduler wiring (hosted service), UI | activation not instructed | `B/Recurring/`, `A/RecurringEndpoints.cs`, `Program.cs:79,155` |
| 3.22 | Accounting (branches) | inter-branch clearing, settlements | pure clearing report; report endpoint in #815 (M-C, movement by entry date, owner-approved semantics) | mapping, posting, settlement approvals, branch reports | AR-35/P11 clearing account mapping and approver: INTEGRATION-STATUS 2026-12-14 says still open, older report says decided 2026-12-11 (conflict, treated as open); D-214 | `B/InterBranch/`, PR #815 |
| 3.23 | Reporting | operational reports (branch, cost-centre, tax, statements, exports) | engines on main (unwired); HTTP surface and exports in #811 | UI, reports dependent on 3.16/3.17 activation; LW-M14 reports (NEW) | D-214 for COGS-based reports; Codex UI | `B/Reporting/`, PR #811 |
| 3.24 | Reporting | multi-company aggregation (OD-1 simple) | same-currency engine + endpoint live (`Program.cs:168`) | mixed currency, UI, more reports | Q-FX (mixed currency refused fail-closed) | `A/AggregationEndpoints.cs` |
| 3.25 | Reporting | visual report designer | backend (definitions, runs, fail-closed gate) complete in #811 | UI designer, remaining backend slices, catalog/permission codes | owner requests (catalog, migration) not applied; Codex UI | PR #811 `B/Reporting/Designer/` (9 files) |
| 3.26 | Documents | A4/A5/thermal print designer | templates (0075), lifecycle, deterministic PDF renderer, barcode encoders, print API wired (journal entries, cash vouchers only) | commercial print sources, labels, standard templates (NEW), designer UI | permission codes in no preset | `B/PrintTemplates/`, `A/PrintSetup.cs`, `Program.cs:77,153` |
| 3.27 | Data migration | opening balances, legacy import | M1 import + duty profiles, M2a, M3 template, M4a (all unwired); M2b design revision 3 (docs) | M2b code (may start fail-closed), M4b and M5-M11 financial-writing slices | OQ-1 (receivable control account authority), OQ-2 (permission preset), exact-SQL authorization per slice, accounting items D-578 | `B/DataMigration/`, `docs/PHASE-3.27-M2B-DESIGN.md` |
| 4.0 | Verification | CI, E2E, geometry gates | 9 of 10 slices live (e2e-fullstack E2E-001 to 017, ui-geometry, desktop-build are required checks) | V-7 remainder (PR #811 adds e2e specs) | V-11 owner item | `.github/required-checks.json`, `src/frontend/e2e-fullstack/specs/` |
| 4.1 | Identity (security) | MFA, approvals, recovery, notices | S0-S4 live; S5a notice reads wired (gate closed); S6a flag inert; S7a verifier unwired | recovery workflow, emergency account, mfa-dr-reset, S8, AD sign-in | CUTOVER-ACT; D-597 exact GRANT; V-10/V-11 release blockers | `B/Identity/`, `B/Approvals/` |
| 4.2 | Licensing | licence verification, Trial, activation | verifier, identity, central-service skeleton, licence state, gate, counters (all unwired) | activation, L5-L10, UI, hosting | D-569 blocker (High/Medium findings plus independent exact-head security re-review) | `B/Licensing/`, `docs/PHASE-4.2-LICENSING-ARCHITECTURE.md` |
| 4.3 | Operations | backup, restore, retention | slices 1-6 and 8a-8d1 (Hasm.Admin CLI) | slice 7 cutover, 8d-2, 8d-3 | 4.3-ACT, CUTOVER-ACT, REL-ACC (encrypted backups before release) | `B/Backup/`, `docs/PHASE-4.3.md` |
| 4.4 | Operations | signed manual updates | preflight, live-facts reader, apply engine + DB steps (INACTIVE, readiness guard refuses with 9 prerequisites unbuilt) | signing/release, install integration, UI | signing key custody owner; needs 4.5 | `B/Updates/`, `docs/PHASE-4.4.md` |
| 4.5 | Installation | installer, three deployment models, Windows/Linux server | E1 self-contained backend, E2 Windows service host, E3 PG preflight, E4 layout | E5-E11 (keys, wizard, PG install, licensing step, signed packages, first-run address, uninstall); installer executors (complete on a branch) | E4-S1 owner questions; installer exemption patch hash; Windows run (V-1, V-2); code signing; no Linux unit/package exists (grep finds only docs) | `B/Installer/`, `docs/PHASE-4.5-*.md`, branch `claude/lw-m12-installer` |
| 4.6 | Operations | diagnostics, alerts, audit retention | S1, S3, S4, S5, S7 (CLI), S6 alerts unwired | S2, S8 | none external | `B/Diagnostics/`, `B/Alerts/`, `docs/PHASE-4.6.md` |
| 4.7 | Desktop | offline drafts | contract text only | all 5 slices | depends on 3.17; 4.7-Q1 open; needs a migration (not authorized) | `docs/ROADMAP.md` |
| 5.1 | Validation | performance and load | seed, perf baseline, soak harness stages 1 to 3 (tooling; stage 3 via #802) | a real run on the reference environment | owner-provided reference environment and data (UNKNOWN if available) | `tools/loadtest/` |
| 5.2 | Security | security review and hardening | SA-01/02/03/06/07/12 live; SA-08 header (sidecar only); SA-09/10 strict-mode; D-596 access policy (#798, not slice-counted) | SA-04, SA-05 protected diffs, independent review of the hardening head | owner exact diffs (V-38 C-1/C-3/C-6) | `docs/SECURITY-AUDIT-5.2-PREP-2026-12-11.md` |
| 3.1A-3.6 earlier (13) | Foundations | accounts, ledger, calendar, inventory master data, costing foundation | all (PRs #10-#27) | none | none | `docs/ROADMAP.md` Delivered |
| 3.7A-3.11 (11 phases) | Accounting/inventory/commercial base | inventory posting, stock balances, stocktaking, parties, tax, pricing | all merged and activated | none | none (release readiness 0%: no native/professional validation) | PRs #31-#75 |
| 4.8 | UI/UX | localization and UX completion | spec v1.0, Revision 4/5, W1-W4, Wave 1-3, F-1..F-6, NC inbox | see section 7.2 (about 10 of 46 UI units delivered) | Codex usage until 2026-12-19; V-3, V-5/V-6 human sign-offs | `docs/UI-UX-MODERNIZATION-BATCH.md`, `docs/QA/design-fidelity-audit/RM-8-READY-2026-12-14.md` |
| 5.3 | Release | final validation and acceptance | none | all | all phases; V-10..V-13; owner acceptance reserved | `docs/RELEASE1-ACCEPTANCE.md` |

NEW (not in T): 9 LW-M14 slices, category 6 (startable now: package approved, launch pending owner), spread over 3.23 (2), 3.26 (2), 3.17 (1), 3.20 (1), 3.8C/3.8E (1), 3.13 (1: document flow) and numbering register (1); estimated 22 / 41 / 94 agent-h of content (9 x 2.5 / 4.6 / 10.4, the Dec 13 per-slice rates; Local's own pace is lower, see section 9.3). Source: `docs/local-worker/LW-M14-PACKAGE.md` on `origin/claude/lw-m14-launch`.

## 6. Tracks (who delivered what; ESTIMATE unless marked)

### 6.1 Claude Cloud (lead plus up to four agents; the number of live sessions is not visible to me, UNVERIFIED)

VERIFIED merged since Dec 13 baseline: Batch E #798 (CT-1, CT-2, expiry route, notice reads), integrations #802 (LW-M12) and #808 (UI F-1..F-6), #810 CT-2 Lows, CI fixes #805 and #809, #813 M2b design revision 3 (docs), policy PR #803. In flight (open): #811, #812, #814, #815 integrations/hardening. Not started by Cloud (no branch or code found): 3.15 S6 new design revision, 3.8D CI/P/E4E5, 3.13 remaining sub-slices, 3.17 allocation posting, 3.18 c to g, 4.1 recovery workflow/AD, 4.3 slice 7, 4.2 L5 onward. Cloud accounting slices credited since Dec 13: 1 (3.13 NC S7, open) plus 2 wiring class changes; i.e. the last 24 hours of Cloud capacity went to integration, CI repair, policy and tooling (VERIFIED by PR list), not to the accounting critical chain.

### 6.2 Claude Local (supervised worker on the owner machine; one package at a time; untrusted until reviewed)

Commit windows are first-to-last commit on the delivery branch (git timestamps; batching means they overstate speed), wall clock includes owner relaunch time (UNVERIFIED, not recorded).

| Package | Scope delivered | Window (+01:00) | Size | T-slice credit (ESTIMATE) | Integration state |
|---|---|---|---|---|---|
| LW-M1 | 3.8E valuation, 3.23 engines, 4.4 apply engine | 12-13, about 2.4 h (Dec 13 report) | 3 slices, 29 files | 5 | merged #791 |
| LW-M2 | 3.17 R4/R5, 4.2 L4b/L4c | about 0.5 h | 3 slices, 33 files | 4 | merged in #796 |
| LW-M3 | 3.21 engine, 3.20 session manager, 3.26 lifecycle, 5.1 plan | about 1.4 h | 3-4 slices, 24 files | 4 | merged in #796 |
| LW-46 / LW-47 / 4.6 S3b-S4 / S6 | audit export, alerts, bundle, retention | Dec 13 | multiple | about 5 | merged #782-#785 |
| LW-M6 | 3.23 HTTP surface and exports, stock valuation endpoint, receivables statement, cheque report, report designer backend, e2e | 12-13 22:57 to 12-14 00:08 (8 commits) | 6 packages, 54 files, +4,881 | 10 | OPEN #811 (dirty, merge gate failed) |
| LW-M12 | print engine and API, reconciliation API, recurring API, stage-3 load harness, installer executors | 12-14 00:36 to 02:44, delivery fix 08:32 | 4 milestones, 142 files, 22 commits | 4 merged + 1 (installer, branch only) | merged #802 (delivery to merge about 9 h, 3 Opus review rounds); installer on `claude/lw-m12-installer` |
| LW-M13 | commercial reconciliation, template download, clearing balance, purchase/sales/purchase-accounting endpoints, hardening | 12-14 11:32 to 14:50 (16 commits) | 7 milestones, 64 files, +3,770 | 4 (+1 wiring) | OPEN #815 draft (CI running) |
| LW-M14 | 9 milestones M-A..M-I plus J requests: document movement and daily transaction reports, print sources I/II, allocation read surface, bank-rec report, tracking exports, numbering register, document flow | not launched | brief, audit and launcher entry on `claude/lw-m14-launch` | 9 NEW slices | approved; launch pending (owner starts it; the running LW-M13 console ended) |
| LW-M4 / LW-M5 | 3.15/3.16 skeletons, 3.16/3.22 | never launched | the audit found the skeletons already on main (Dec 13 section 16.2) | 0 | not needed as designed |
| Frozen / discontinued | four-worker Local initiative (frozen 2026-12-14), Broker (discontinued 2026-12-14), PR #797 | | | 0 | not merged; direct `git push` replaces the Broker |

Local contribution (ESTIMATE from the credits above): of the 20 slice credits added since the Dec 13 baseline (4 merged, 16 complete in open PRs or branches; the 2 class changes 3.8C S3b and 4.1 S5a are not credits), Local produced 19 (95%) and Cloud 1 (NC S7). Local has been fast on tractable engine/endpoint work (about 4 to 7 milestones per 2 to 3.3 hours of commits) and every package has needed Cloud rework or review findings (LW-M12: three Opus review rounds; LW-M13: Opus "request changes" Medium M-1, test expectations corrected, 11 of 29 new PostgreSQL facts failing before fixes, final status not evidenced). Local never touches posting, migrations, security or protected files by policy, so its eligible backlog is finite (section 14: three more packages).

### 6.3 Codex UI/UX

VERIFIED: Wave 1 (#756), Wave 2 (#758, #762-#764), NC-D1 (#751), Wave 3 (#775 merged 2026-12-14 00:51), F-1..F-6 content (merged by Claude in #808; Codex branch `codex/ui-f1-f6` `aa4f4ef6`). Codex is usage-limited until 2026-12-19 (per the lead's brief; UNVERIFIED independently). Remaining Codex-owned work: section 7.2 (about 36 units), starting with the RM-8 ready list (`docs/QA/design-fidelity-audit/RM-8-READY-2026-12-14.md`: RM-8a-1/2/3 re-verification, RM-8b, RM-8d, RM-8e R5-3b/4a/B6). During the outage the lead has carried UI delivery (precedent #808).

### 6.4 Open PRs and what each needs (VERIFIED state, section 2.1)

#811: merge `main` (conflicts), recompute the registry header, re-run hosted CI, independent review of the integration delta (the author says "a delta review of the integration changes follows"; no record bound to this head seen: UNVERIFIED), then merge. #815: hosted CI (Backend queued at read time), the 29 PostgreSQL facts must run on Cloud (`scripts/test-pg/cloud-validate.sh`), the independent accounting review of the clearing-balance movement semantics, M-D/M-E/M-F stay unwired. #812 and #814: wait for CI; #814 needs the one raise-only registry line after PostgreSQL validation. #806: needs real Windows/WSL validation (owner). #797: frozen.

## 7. Implemented but not wired, not operational, and UI units

### 7.1 Inert or unwired components (categories 2 and 3; VERIFIED at Dec 13 or by the refresh tool unless marked; full table `docs/UNWIRED-INVENTORY-2026-12-13.md`)

| Component | State | Why inert | To activate |
|---|---|---|---|
| LW-M13 M-D purchase documents, M-E purchase accounting mapping drafts, M-F sales documents (in #815) | complete, unwired by design | `PurchaseFoundation`/`SalesFoundation` pins treat any `Program.cs` reference as activation; M-E depends on AR-35 mapping/approver (open); D-214 | owner activation instruction plus pins update; Cloud |
| 3.8D plan executor E1-E3, classification, snapshots, storage (10 slices) | unwired | CI journal writer, P close-probe, E4/E5 missing; executor journal writer refuses `compensation_not_integrated` | Opus workstream after owner contracts |
| 3.13 effects (`CommercialDirectOutboundEffect`, `CommercialInboundEffect`, accounting effects) | merged, unregistered | production registers only `purchase_order` (`A/CommercialEndpoints.cs:19`) | S4d-8 activation criteria |
| 3.14 S2b/S3b voucher/transfer posting, PA-5 policy | wired but gated | `cash_posting_not_enabled`, D-214 | recorded accounting and security reviews, owner activation |
| 3.15 GRNI, landed cost, supplier-invoice clearing, direct invoice, purchase-return planner | unwired | no S6 register, posting closed | new S6 revision and exact SQL |
| 3.16 sales document skeletons | unwired | no sales type registered, no HTTP | LW-M13 M-F plus registration |
| 3.17 `CreditLimitEvaluator`, `CreditNoteSkeleton`, allocation records | unwired | no permission code `company.allocations`, no posting | codes decision plus Cloud |
| 3.18 `FxDifferenceArithmetic` | unwired | no consumer | slices c to f |
| 3.19 cheque state machine, register 0071, policy service | unwired | R-01/D-550, Q-CHQ-4 codes | Cloud wiring after owner evidence |
| 3.20, 3.21, 3.26 APIs (in `Program.cs:77-79,153-155`) | wired, fail-closed | 8 new permission codes in no preset; recurring/reconciliation/publish/retire privileged; recurring retry 501; no close route | owner preset decision; 0074 activation |
| 3.8C S3b expiry-correction route, 4.1 S5a notice reads | wired, fail-closed | privileged permission without preset; D-575 gate closed | exact GRANT (D-597) |
| 3.23 engines, 3.8E valuation, 3.25 backend (in #811) | complete, unmerged | open PR | #811 merge; designer: catalog request, migration request not applied |
| 3.27 M1, M2a, M3, M4a | unwired | financial-writing slices need exact SQL; M-B template endpoint in #815 | OQ-1/OQ-2 |
| 4.2 licence verifier, identity, gate, state, trial reconciler | unwired | D-569 blocker; service outside the solution | independent exact-head security re-review |
| 4.1 `DrTokenVerifier` (S7a) | unwired | first-grant path permanently refuses | register verifier |
| 4.4 apply engine and DB steps | inactive | `Hasm__Update__ApplyEnabled` guard refuses while 9 prerequisites are unbuilt | 4.5, signing |
| 4.5 E2 `WindowsServiceHost`, E3, E4 | present, invoked by nobody | no installer wizard (E6) | E6 plus Windows validation |
| 4.3 retention apply, restore cutover | inactive | 4.3-ACT, CUTOVER-ACT owner items | owner instruction |
| Installer executors (`claude/lw-m12-installer`) | complete on a branch | protected exemption patch awaits exact-hash authorization; Windows run | owner hash plus Windows validation |
| Report designer routes (in #811) | fail-closed | codes not in catalog; 403 before 501 | catalog request, migration request |

### 7.2 UI units (ESTIMATE; no UI slice register exists; built from `docs/UI-UX-MODERNIZATION-BATCH.md` rows A-E, `RM-8-READY-2026-12-14.md` and the backend features without screens)

| Group | Units | Delivered (est.) | Remaining | Notes |
|---|---|---|---|---|
| Fidelity and shell (F-3 short-height gaps, RM-8a-1..4, RM-8b, RM-8d, RM-8e three items, scroll adoption, SA-08 hosting header, approval-id UI for CT-2-F6/D9-D10, Wave 2 follow-ups, Arabic and learning copy for new screens) | 15 | about 8 (Wave 1-3, F-1..F-6 content, A6-A9, A12, B1) | about 7 to 8 | F-3 and cash-voucher fidelity still OPEN per register; fidelity is not claimed |
| Reports (operational/tax/branch/cost-centre, valuation, receivables statement and ageing, cheque report, aggregation, document movement, daily transaction, bank-rec report, tracking exports, numbering register, document flow) | 12 | 1 (movement report UI) | 11 | blocked on #811/#815/LW-M14 integration |
| Designers (report designer 2, print-template designer 2) | 4 | 0 | 4 | backend fail-closed |
| Operations screens (bank reconciliation 2, recurring 1, allocation 1) | 4 | 0 | 4 | APIs wired, no preset |
| Commercial screens (purchasing 2, sales 2) | 4 | 0 | 4 | backend activation first |
| Licensing 2, update UI 1, security notices/approvals inbox 1 | 4 | 0 | 4 | D-569; D-597 |
| NC settings and cheque alerts 1; data migration wizard 2 | 3 | about 1 (NC inbox, read cheque views) | 2 | |
| **Total** | **46** | **about 10** | **about 36** | at 4 / 8 / 16 agent-h each: 144 / 288 / 576 h (native evidence is priced in section 11 bucket 5) |

## 8. Deduplicated remaining backlog (each item once; effort = ESTIMATE realistic agent-hours of content; track = who should do it; P0 = unblocks the critical path or integration now, P1 = needed for Internal Alpha/Beta and startable, P2 = needed, dependent or owner-gated, P3 = deferrable within Release 1)

| ID | Item | Area | P | Effort (h) | Depends on | Track | Parallel? | Owner approval? |
|---|---|---|---|---|---|---|---|---|
| B-01 | Integrate #811 (merge main, recompute registry, CI, delta review) | Reporting | P0 | 4 | none | Cloud | yes | no |
| B-02 | Integrate #815 (Opus accounting review of clearing-balance semantics, cloud-validate 29 PG facts, CI) | Commercial/reports | P0 | 6 | none | Cloud | yes | no |
| B-03 | Integrate #812 and #814 (CI, delta reviews, raise-only registry line) | Notifications/hardening | P0 | 3 | none | Cloud | yes | no |
| B-04 | Launch LW-M14 (9 milestones) | Reporting/print | P0 | 41 content | owner launch | Local | yes | owner starts the run |
| B-05 | Consolidated owner decision package (section 15) | Governance | P0 | 6 | none | Cloud | yes | answers needed |
| B-06 | D-569 licensing: fix all High/Medium findings, independent exact-head security re-review | Licensing/security | P0 | 60 | none | Cloud (Opus) | yes | no |
| B-07 | 3.15 S6 new design revision with exact SQL SHA-256, then S6 to S12 backend | Purchasing | P0 | 40 | D-601..D-608 (decided) | Cloud | yes | SQL hash authorization |
| B-08 | Professional accounting validation package (V-48/V-13) and specialist engagement | Accounting validation | P0 | 24 prep | none | Cloud prep, owner arranges specialist | yes | owner arranges |
| B-09 | 3.27 M2b code (fail-closed, option C) | Data migration | P1 | 14 | design r3 merged (#813) | Cloud | yes | activation needs OQ-1/OQ-2 |
| B-10 | 3.13 remaining sub-slices (about 27 incl. S4d3-5k, 5i/5j, S4d-8 criteria) | Commercial | P1 | 124 | OQ-A, D-471 | Cloud | partly | 5k exact body review |
| B-11 | 3.16 sales slices (8) | Sales | P1 | 37 | B-07 order, Q-S11/13/14 | Cloud | after B-07 | yes (decisions) |
| B-12 | 3.17 allocation posting, permission codes, credit-limit wiring, UI contracts (7) | Receivables | P1 | 32 | D-214, codes | Cloud | partly | codes, D-214 |
| B-13 | 4.1 recovery workflow, emergency account, mfa-dr-reset, S8, AD (5) | Identity | P1 | 24 | D-597 | Cloud (security) | yes | exact GRANT |
| B-14 | 4.2 L5 onward: activation, hosting, UI contracts (6) | Licensing | P1 | 28 | B-06 | Cloud | after B-06 | hosting/key custody |
| B-15 | 5.2 SA-04/SA-05 protected diffs, independent review of hardening | Security | P1 | 30 | owner exact diffs | Cloud | yes | yes (C-1/C-3/C-6) |
| B-16 | 4.5 E5-E11, installer wizard, signed packages | Installation | P1 | 32 | E4-S1 answers, installer hash | Cloud + Local | partly | yes |
| B-17 | Windows validation: V-1, V-2, V-3, WIN scripts, upgrade rehearsal | Installation | P1 | 90 | B-16 | Cloud + owner VM | partly | owner VM |
| B-18 | LW-M15 Linux server and operations package (systemd unit, packaging, TLS/proxy docs, health, backup scheduling, runbooks) | Deployment | P1 | 70 | none | Local | yes | scope confirmation |
| B-19 | Posting activation program: independent accounting/security review packages and activation PRs per gate (3.14, 3.13, 3.15 to 3.17, 3.19, 3.22) | Accounting | P1 | 112 | B-07, B-10, B-12 | Cloud | staged | each activation |
| B-20 | UI fidelity closure (F-3 short-height, RM-8a-4 cash voucher, RM-8a-1..3 re-verify, RM-8b, RM-8d, RM-8e) | UI | P1 | 56 | none | Codex (Cloud until 12-19) | yes | no |
| B-21 | UI reports screens (11 units) | UI | P1 | 88 | B-01, B-02, B-04 | Codex | after integration | no |
| B-22 | 3.14 S6 completeness pass, PA-1/3/4/8 | Cash | P2 | 23 | owner PA items | Cloud | partly | yes |
| B-23 | 3.18 c to g | FX | P2 | 24 | exact SQL, D-214 | Cloud (Opus) | no | SQL hash |
| B-24 | 3.19 d, e, wiring, register/policy routes | Cheques | P2 | 14 | R-01, D-214, codes | Cloud | partly | yes |
| B-25 | 3.22 mapping, posting, settlements | Accounting | P2 | 14 | AR-35/P11 | Cloud | no | yes |
| B-26 | 3.8C S3c, S6, reservations contract | Inventory | P2 | 14 | OQ-1, OQ-5, D-257 | Cloud | partly | OQ-1 |
| B-27 | 3.8D CI journal writer, P close-probe, E4/E5, Q3 revaluation, Q4 conversion | Inventory | P2 | 29 | owner contracts, guard diff | Cloud (Opus) | no | yes |
| B-28 | 3.12 key-rotation drill, 0072 activation, purge, retention basis | Documents | P2 | 14 | D-600 | Cloud | partly | activation |
| B-29 | 4.3 slice 7 cutover, 8d-2, 8d-3 | Backup | P2 | 14 | CUTOVER-ACT, 4.1 | Cloud | partly | yes |
| B-30 | 3.27 M4b and M5-M11 financial-writing slices | Data migration | P2 | 41 | exact SQL per slice | Cloud | no | yes |
| B-31 | LW-M16 E2E scenarios, PostgreSQL gap closure, exports | Test/reports | P2 | 50 | B-01..B-04 | Local | yes | no |
| B-32 | UI designers, operations, commercial, licensing/notices/migration screens (18 units) | UI | P2 | 144 | backends wired | Codex | after backends | no |
| B-33 | 5.1 real run on reference environment | Performance | P2 | 5 + env | owner environment | Cloud + owner | no | yes (environment) |
| B-34 | Release validation: 5.3 regression, scenarios 21.1-21.10, user/admin docs, traceability refresh | Release | P2 | 120 | all | Cloud | late | final acceptance |
| B-35 | V-10/V-11 independent approver identity and workflow-file protection | Governance | P2 | owner | none | owner | yes | owner only |
| B-36 | 4.4 signing, install integration, update UI | Updates | P3 | 14 | 4.5, key custody | Cloud | no | key custody |
| B-37 | 4.6 S2, S8 | Operations | P3 | 10 | none | Local | yes | no |
| B-38 | 4.7 offline drafts (5) | Desktop | P3 | 23 | 3.17, 4.7-Q1, migration | Cloud + Codex | no | migration |
| B-39 | 3.24 mixed currency and three reports | Reporting | P3 | 14 | Q-FX | Cloud | no | yes |
| B-40 | 3.8E cost-of-sales statement | Inventory | P3 | 5 | D-214 | Cloud | no | no |
| B-41 | Console launcher #806 Windows/WSL validation | Tooling | P3 | 4 | owner machine | owner + Local | yes | owner run |
| B-42 | CT-4 residual (V-55, V-58, V-19), Local Lows, launcher R4 lows | Hardening | P3 | 10 | decisions | Cloud | yes | partly |
| B-43 | Refresh `docs/roadmap-evidence.json` (23 entries need a human class) and `docs/RELEASE1-TRACEABILITY.md` (stale since 12-11) | Governance | P2 | 6 | B-01..B-03 | Cloud | yes | no |
| B-44 | Native Windows/Tauri acceptance and screen-reader evidence (RM-9/RM-10, V-3) | UI/Release | P2 | 40 | RC1 (D-626) | owner + Codex | no | owner |

Counts: 44 deduplicated items (P0 8, P1 13, P2 16, P3 7). 33 need some owner input (decision, exact hash or label, environment, activation, launch or a run); 11 need none and can proceed without the owner: B-01, B-02, B-03, B-06, B-20, B-21, B-31, B-32, B-37, B-40, B-43 (the coding parts of B-09 to B-14 can also start, only their activation is gated). Effort figures are single-item estimates; they are not additive to section 14 (the packages re-group the same work and add batch overhead).

## 9. Comparison with the Dec 13 reconciliation (definitions reconciled: same T = 350, same slice register and categories mapped to its "Dm/Db/Live")

### 9.1 Completed since the baseline (VERIFIED from first-parent merges, PR bodies and the refresh tool)

Merged slice credit +4 (3.20 API, 3.21 API, 3.26 renderer plus API: #802); wired-class changes +2 (3.8C S3b, 4.1 S5a: #798); complete but unmerged +16 (section 6.2). Merged non-slice work: UI Wave 3 and F-1..F-6, CT-1 update-apply DB steps (inert), CT-2 access policy D-596 M-1/M-2/M-3 and Lows, CI race and discovery fixes, owner-approved policy (#803), M2b design revision 3, Local worker supervision fixes (#800, #801).

### 9.2 Newly operational functions (cat 1)

No slice moved into category 1: the operational count is 44, identical to Dec 13 (VERIFIED by recount). UI and security hardening became live without slice credit: Wave 3 cheque/receivable read views and mixed alerts (permission-gated), F-1..F-6 shell geometry and tab memory, D-596 MFA-policy and access-change approval requirements (production composition; effect for operators: privileged access changes now fail closed with `approval_required` unless an approval id is sent, as noted in `docs/UI-UX-MODERNIZATION-BATCH.md` D9/D10). The wired-but-gated APIs of 3.20, 3.21, 3.26, 3.8C S3b, 4.1 S5a are reachable but answer 403/501 until presets or activation exist (VERIFIED for #802 wording and `Program.cs`).

### 9.3 Effort, new requirements, projection (same per-slice rates as Dec 13: 2.5 / 4.6 / 10.4 h)

| Item | Dec 13 (main `152851e2`) | Now | Change |
|---|---|---|---|
| T | 350 | 350 (+9 NEW) | +9 newly identified (LW-M14 audit) = 359 |
| Merged (cat 1-3) | 198 | 202 | +4 |
| Complete incl. unmerged | 198 | 218 | +20 |
| Unfinished coding slices (cat 5-8) | 152 | 132 (+9 NEW = 141) | -20 (or -11 with NEW) |
| Remaining coding hours, o / r / c | 380 / 699 / 1,581 | 330 / 607 / 1,373 (352 / 649 / 1,466 with NEW) | -13% realistic before NEW, -7% after |
| Cloud-only forecast, code-complete (their 24/12/6 slices per day) | about 2026-12-19 / 12-26 / 2027-01-10 | the same method gives about 12-19 / 12-26 / 2027-01-09 | unchanged within rounding: delivered Local work was mostly outside the Cloud-only set |
| Local-eligible remainder | 26 slices | most of the 26 are now delivered (LW-M6, LW-M12, LW-M13); remaining about 10 plus 9 NEW | Local backlog is nearly exhausted without new scope |

Projection: BETTER on completion (+20 slice credits, -13% remaining coding hours) but not on landing: delivered work is not merged, and the realistic calendar is bounded by integration, owner decisions and UI capacity, not by slices. Dec 13's Cloud-only rate assumption (12 slices per day realistic) is not supported by the last 17 hours (Cloud credited about 1 slice and 2 conversions while integrating Local output): the conservative end (6 per day) is the more plausible planning rate for the accounting chain. UNVERIFIED either way (n = 1 day).

Dec 13 numbers I revised: nothing in T; 3.26 Dm credit +2 (the Dec 13 text said "renderer/barcode may be smaller; NOT VERIFIED": the print engine and barcode encoders merged in #802 settle it); the Dec 13 statement "Q-FX decisions block 3.18" is softened because `docs/OWNER-DECISION-REPORT-2026-12-13.md` lists Q-FX-1..3 as already decided on 2026-12-11 (the SQL/D-214 gates remain).

### 9.4 Local's contribution and avoidable delay from the per-PR pattern

Local: 95% of the new slice credits (section 6.2), at about 0.4 h of commit time per milestone (ESTIMATE from 17 milestones in about 6.6 h of commit windows for LW-M6, LW-M12, LW-M13). Cost on the Cloud side per package: about 9.5 h from the first full delivery (02:44) to merge (12:20 +01:00) for LW-M12, about 3.8 h from its last delivery commit (08:32) (MEASURED from branch and merge timestamps) and still open 14 h after delivery for LW-M6 (delivered 00:08, PR opened 13:57 +01:00, VERIFIED).

Did the per-PR strategy create avoidable delay? YES, in part (VERIFIED facts, interpretation ESTIMATE): (1) three open PRs raise the identical registry header line in `backend.yml` (3428, 3398, 3426 from base 3397), so each merge forces the next to conflict and re-run (#811 is already `dirty`); (2) today's Backend workflow runs: 40 started since midnight, 12 cancelled (superseded heads), 7 failed, with the push run for the last merge queued for more than 27 minutes at read time, so every extra head costs a 25 to 41 minute cycle plus queue; (3) Batch D (#796) already proved the alternative: one branch replaced three PRs and merged in 39.8 minutes with one hosted cycle (VERIFIED, Dec 13 section 16.4). Not the root cause: review capacity (Opus reviews are serial) and Cloud attention spent on tooling/policy PRs. Estimated avoidable cost today (ESTIMATE): about 2 to 4 hours of serialized wall time and about 6 to 10 runner-hours of Backend/E2E CI for the four open PRs if they are merged one by one rather than as one batch (three extra head cycles and three extra main-push cycles at about 35 minutes and 1.7 runner-hours each, plus three registry recomputations).

## 10. Critical path

Two chains determine the calendar (VERIFIED dependencies from `tools/roadmap/phases.js` and the registers; durations ESTIMATE):

Chain A, accounting activation (decides Customer Beta): 3.13 remaining sub-slices and S4d-8 activation criteria -> 3.14 posting activation after recorded accounting and security reviews (D-214) -> 3.15 S6 design revision and owner SQL hash -> 3.15 S7-S12, 3.16 -> 3.17 allocation posting (needs permission codes) -> 3.19 entries and 3.22 posting (needs AR-35/P11) -> 3.23 dependent reports -> UI screens. About 50 slices serial in the worst case; owner/professional steps: SQL hash authorizations (typically 1 to 5 days each, 4 on the chain), D-214 reviews, V-13 professional validation (calendar weeks, not agent time).

Chain B, platform and release (decides Windows readiness and Production): D-569 remediation -> independent exact-head security re-review -> licensing activation -> installer E5-E11 (E4-S1 owner answers, installer exemption hash) -> signed packages (certificate owner) -> Windows validation V-1/V-2 on the owner VM -> 5.1 on a reference environment -> 5.2 independent review -> V-10/V-11 -> 5.3 acceptance.

Not on the critical path but on the integration path: #811, #812, #814, #815 (section 18) and the Local queue (LW-M14, M15, M16), which only need to be kept ahead of Cloud review capacity.

Parallelism available now (no owner input): B-01 to B-04, B-06 to B-09, B-13, B-18, B-20, B-31, B-37, B-43 (section 17).

## 11. Remaining agent-hours (ESTIMATE; optimistic / realistic / conservative)

Rates: per open slice 2.5 / 4.6 / 10.4 h (the Dec 13 rates, kept for comparability; Local's own measured pace is far lower, section 9.4, but its output costs Cloud review and integration time that the rate covers); per UI unit 4 / 8 / 16 h; integration per completed-unmerged slice 1.0 / 1.8 / 3.5 h; wiring/activation of an inert slice 0.8 / 1.5 / 3.0 h for 40 percent of the 158 category 2-3 slices (the rest stay gated or are fixed by owner decisions); batch overhead 3 / 5 / 8 h per consolidated PR for about 14 PRs (review, registry, CI repair). The buckets exclude owner time, professional specialist time, CI wall time and Codex waiting.

| # | Bucket | Content | Optimistic | Realistic | Conservative |
|---|---|---|---|---|---|
| 1 | Functional development | 132 unfinished slices + 9 NEW = 141 slices | 352 | 649 | 1,466 |
| 2 | UI/UX and design fidelity | about 36 UI units (section 7.2) | 144 | 288 | 576 |
| 3 | Integration and activation | 16 slices x integration (16 / 29 / 56) + wiring of about 63 slices (50 / 95 / 189) + batch overhead (42 / 70 / 112) | 108 | 194 | 357 |
| 4 | Accounting and security validation | D-569 remediation and re-review (20 / 40 / 80), 5.2 independent review (16 / 30 / 60), six posting-activation review packages (36 / 72 / 144), professional validation package preparation (16 / 30 / 60) | 88 | 172 | 344 |
| 5 | Windows standalone and server installation readiness | installer wizard follow-through, V-1/V-2/V-3 evidence runs, upgrade rehearsals, WIN scripts, signing steps, native Tauri evidence (beyond the 4.5 slices already in bucket 1) | 40 | 90 | 200 |
| 6 | Linux server readiness | service unit, packaging, TLS/proxy templates, health, backup timers, runbooks, validation (ARCHITECTURE.md line 39 requires Windows Server and Linux Server support; no unit or package exists: grep finds only docs) | 30 | 60 | 130 |
| 7 | Release validation | 5.1 run support, 5.3 regression, scenarios 21.1-21.10, user and administrator documentation (RELEASE1-ACCEPTANCE J), traceability closure | 60 | 120 | 260 |

Cumulative by milestone (definitions proposed in `docs/RELEASE-FORECAST-2026-12-04.md` section 2, reused; ASSUMPTION that they are still the owner's milestones):

| Milestone | Buckets | Optimistic | Realistic | Conservative |
|---|---|---|---|---|
| Internal Alpha (feature-complete merged under the gates; activation gates may stay closed) | 1 + 2 + 3 | 604 | 1,131 | 2,399 |
| Customer Beta (all activation gates opened under their recorded conditions, signed installers for the three models, licensing and Trial, V-2 and V-4 verified, no open owner item) | + 4 + 5 + 6 | 762 | 1,453 | 3,073 |
| Production release (RC with 5.1/5.2, human sign-offs, 5.3 acceptance) | + 7 | 822 | 1,573 | 3,333 |

Comparison: Dec 13 coding-only remaining 380 / 699 / 1,581; the corresponding bucket 1 now is 352 / 649 / 1,466 with NEW scope. The new totals are larger because they add UI, integration, validation and platform buckets that Dec 13 did not price (not because the work grew).

## 12. Calendar-time forecast (ESTIMATE; a lane model, not hours divided by agents)

### 12.1 Model (parameters are ASSUMPTIONS unless labelled; the first three come from measurements)

| Parameter | Optimistic | Realistic | Conservative | Basis |
|---|---|---|---|---|
| Cloud productive capacity (4 agents plus lead on integration), agent-h per day | 48 | 32 | 20 | 16 h/day x 4 agents x utilization 75 / 50 / 31 percent; utilization absorbs Opus review waits, CI cycles of 25 to 41 min (MEASURED, 6 main runs today) plus queue, merge-main churn, rework |
| Integration throughput (a check, not a formula input) | up to 12 merges/day | 8 | 4 | MEASURED: 12 merges today, 30 on Dec 13 (but many docs/tooling); one batch PR cycle 4 to 8 h wall (Batch D 39.8 min with a single CI cycle; LW-M12 9.5 h with 3 review rounds) |
| Codex UI lane | from 2026-12-19, 14 h/day | 9 | 5 | ASSUMPTION; usage limit duration per the lead; before 12-19 a Cloud UI lane exists (25 percent of UI work is assigned to Cloud) |
| Local lane | 3 packages in 3 days | 4.5 days | 7.5 days | MEASURED package windows 0.5 to 3.3 h plus owner relaunch gaps (not recorded); never binding |
| Local share of functional work | 24 slice-equivalents (60 / 110 / 250 h removed from Cloud load) | | | LW-M14 + LW-M15 + LW-M16 |
| Critical chain (section 10) | 13 days | 23 | 47 | about 8 serial packages at 1.5 / 2.5 / 5 days plus 4 owner SQL cycles at 1 / 2 / 5 days; owner answers assumed within the cycle |
| Integration tail after the last coding | 2 d | 4 | 8 | one final batch review plus CI repair rounds |
| Activation gates (11 gates, Dec 4 count, ASSUMPTION unchanged) | 1 d each | 2 | 4 | 40 percent overlap with coding |
| External allowance for V-2 owner VM, signing certificate | 5 d | 14 | 35 | owner-run steps; no measurement exists |
| RC allowance (5.1 reference run, independent review, V-3, V-5/V-6 human sign-offs) | 14 d | 28 | 60 | Dec 4 judgement, not re-measured |
| Final soak and acceptance | 7 d | 14 | 30 | Dec 4 judgement |

Alpha day = max(Cloud lane load / capacity, Codex lane completion, critical chain) + tail, where the Cloud lane load is bucket 1 minus the Local share + bucket 3 + 25 percent of bucket 2 (O 436 h, R 805 h, C 1,717 h) and the Codex lane is 75 percent of bucket 2 (108 / 216 / 432 h) starting on day 5. Beta = Alpha + max(gate chain + remaining validation buckets at half overlap, external allowance). RC and Production add the allowances above.

### 12.2 Result (dates from 2026-12-14; 12.1 formulas; VERIFIED arithmetic, ESTIMATE inputs)

| Milestone | Optimistic | Realistic | Conservative | Dec 4 forecast (opt / exp / cons) |
|---|---|---|---|---|
| Internal Alpha | 2026-12-29 (day 15) | 2027-01-16 (day 33) | 2027-03-23 (day 99) | 2027-01-08 / 2027-01-28 / 2027-04-08 |
| Windows standalone and server installation readiness (signed installer, V-2 run) | 2027-01-04 | 2027-01-25 | 2027-03-14 | not forecast separately |
| Linux server readiness | 2026-12-28 | 2027-01-11 | 2027-02-12 | not forecast |
| Customer Beta | 2027-01-06 | 2027-02-03 | 2027-05-06 | 2027-01-19 / 2027-02-19 / 2027-05-22 |
| Release candidate | 2027-01-20 | 2027-03-03 | 2027-07-05 | 2027-02-02 / 2027-03-19 / 2027-07-21 |
| Production release 1.0 | 2027-01-27 | 2027-03-17 | 2027-08-04 | 2027-02-09 / 2027-04-02 / 2027-08-20 |

Which lane binds: optimistic Alpha is bound by the critical chain (13 days) and the Codex return; realistic Alpha by the Codex lane (day 29 plus tail), i.e. UI capacity, not backend coding; conservative Alpha by both lanes together (about 86 to 91 days of work at the assumed capacity). Sensitivities (ESTIMATE): Codex absent beyond 12-19 with its 75 percent moved to Cloud adds about 3 days (realistic: the Cloud lane then binds at day 32); the realistic slack between the critical chain (23 days) and the UI lane (29 days) is 6 days, so owner answers that cost more than six extra days in total start to move Alpha one for one; a failed professional-validation start moves Beta and Production one for one; a PostgreSQL or CI regression on main (two main push failures today) stops merging until fixed. What the model deliberately does not contain: unknown defects found by native Windows runs or by the professional accounting review (a single failed-and-fixed cycle is the 14 to 60 day RC allowance), and any new owner scope.

### 12.3 Windows and Linux readiness, stated separately

Windows standalone: needs E5 to E11, the installer exemption hash, E4-S1 answers, a signing certificate (no procurement is recorded: UNVERIFIED), and a real run on a clean Windows 11 VM with PostgreSQL (V-2: NOT VERIFIED; hosted rehearsals only). Server on Windows: the same, plus the service host (E2 exists, invoked by nobody). Linux server: requirement stated in `docs/ARCHITECTURE.md` and `docs/RELEASE1-TRACEABILITY.md` row 2.4 ("Windows Server and Linux Server deployment verification (4.5, 5.3)"); the backend already runs on Linux in CI, but no unit file, package or installer path exists (VERIFIED by grep), and the roadmap prioritises Windows; treat the Linux deliverable as scope to confirm (B-18).

## 13. Effect of the large-batch strategy on CI waiting and integration overhead (ESTIMATE)

Per-PR path (measured inputs: CI cycle 25 to 41 min wall, main push run again after merge, 1.3 head cycles per PR because of conflict or fix pushes, review round 1.5 h wall, registry conflict churn 0.3 h): about 3.1 h of serialized wall time per package. Consolidated batch of about five packages: one head cycle, one main cycle, one larger review (3 h), 0.5 h churn: about 4.8 h, or about 1.0 h per package. Reduction about 65 percent (range 50 to 70). For the remaining about 18 packages (section 14): per-PR about 56 h serialized wall versus about 20 to 24 h in four to five batches, a saving of about 30 to 35 hours of integration wall time and about 55 runner-hours of CI (1.7 runner-h per cycle, 2.3 cycles per PR versus 2.3 per batch). Evidence for the direction: Batch D replaced #792-#794 and merged in 39.8 minutes with one hosted cycle; the LW-M12 batch took 9.5 hours including three review rounds. Not claimed: that fewer PRs lower review quality risk (they raise the size of each independent review; Opus full-diff reviews of 140-file batches have been completed, records `docs/review-records/lw-m12-*.md`).

## 14. Large development packages for the remaining project (8 to 12 milestones each; hours realistic, with optimistic and conservative after the slash; ESTIMATE, allocated from the section 11 buckets and reconciled to 1,573 h realistic; the section 8 backlog items are the building blocks)

Common rules: one writer per worktree and branch, reservations recorded in `docs/COORDINATION.md` before launch (I did not edit it: this report is read-only), migrations only with exact-SQL owner authorization, no protected file without the owner's recorded instruction, Opus independent review for accounting/security/architecture, PostgreSQL only through `scripts/test-pg/cloud-validate.sh` (Cloud) or `scripts/test-pg/local-pg-test.sh` (Local, LOCAL EVIDENCE). Paths prefix: `B/` = `src/backend/Hasm.Infrastructure/`, `A/` = `src/backend/Hasm.Api/Company/`.

### 14.1 Cloud packages (four agents)

**CP-1 Wave G integration and activation readiness** (62 h; 32 / 131). Milestones: (1) Batch G branch from main merging #811, #812, #814, #815 (precedent: #796 replaced three PRs) with one recomputed registry header; (2) cloud-validate of all new PostgreSQL classes (LW-M6 31 tests, LW-M13 29, NC, CT-4); (3) Opus accounting review (clearing-balance movement, statement sign Q-PT-4, designer fail-closed gate); (4) fixes; (5) hosted CI, `verify-head`, merge; (6) permission-catalog and preset proposal package for the owner; (7) pin/matrix updates for M-D/M-E/M-F when activation is authorized; (8) integration of LW-M14 on delivery; (9) integration of LW-M15 and LW-M16; (10) refresh of `docs/roadmap-evidence.json` and `docs/RELEASE1-TRACEABILITY.md`. Deliverables: LW-M6/M12/M13/NC/CT-4 on main, tracker current. Reserved: `.github/workflows/backend.yml` registry block (DP-02 raise-only), `src/backend/Hasm.Api/Program.cs`, `EndpointPermissionMatrix*` tests, `docs/INTEGRATION-STATUS.md`. Dependencies: none; activation boundary: routes stay fail-closed. Validation: PG via Cloud entry, exact-head CI, independent full-diff review. Track: Cloud. Start now: milestones 1 to 5 yes.

**CP-2 Commercial framework completion (3.13 and Notification Center)** (120 h; 63 / 254). Milestones: (1) S4d3-5i and 5j designs after D-527; (2) 5k exact-body review and merge request (OQ-A answered A: no advance authorization); (3) S4d-8 R3 to R7 activation criteria; (4) effects registration design and tests; (5) V-12 rounding reconciliation mechanism; (6) remaining 11 not-started sub-slices in three batches; (7) NC S7 follow-ups and settings; (8) document activity contracts for the UI; (9) permission catalog and preset notes; (10) E2E scenarios for sealed documents; (11) review package for activation. Reserved: `B/Commercial/*`, `B/CommercialAccounting/*`, `A/CommercialEndpoints.cs`. Dependencies: D-471, ODP-10; activation boundary: effects stay unregistered until S4d-8. Validation: Opus (Critical), PG. Track: Cloud. Start now: partly (1, 3 to 6).

**CP-3 Posting activation program (D-214 closure)** (112 h; 59 / 237). Milestones: independent accounting and security review packages, then activation PRs, for (1) 3.14 voucher posting, (2) 3.14 transfer posting, (3) 3.13 revenue and COGS effects, (4) purchase posting, (5) sales posting, (6) receipts and payments, (7) cheques, (8) inter-branch clearing, (9) drills and evidence per gate, (10) consolidated activation instruction request to the owner. Deliverables: recorded reviews bound to heads; gates opened one at a time. Reserved: `B/Cash/*`, `B/Ledger/*`, activation switches, `docs/review-records/`. Dependencies: CP-2, CP-4, CP-5; every activation needs the owner's explicit instruction; professional validation (V-13) is separate and calendar-bound. Validation: independent Opus review per gate, real-backend E2E. Track: Cloud. Start now: review-package preparation yes; activation no.

**CP-4 Purchasing and sales completion (3.15, 3.16)** (70 h; 37 / 148). Milestones: (1) S6 design revision with exact SQL hash (never the rev5 draft `ca307d18...00fa`); (2) owner hash authorization; (3) S6 register migration and tests; (4) S7 matching; (5) S8 wiring (E-7 partial-invoice policy, V-47); (6) S9/S10 returns and landed cost wiring; (7) tax source (E-2, fail-closed until evidence); (8) 3.16 delivery and invoice slices; (9) sales return and credit notes; (10) UI contracts for Codex; (11) activation test composition; (12) review package. Reserved: `B/Purchasing/*`, `B/PurchaseAccounting/*`, `B/Sales/*`, `A/PurchaseDocument*`/`SalesDocument*` (from #815). Dependencies: D-601..D-608 decided; E-2 tax source PENDING-EVIDENCE; activation boundary: types stay unregistered until CP-3. Validation: Opus, PG. Track: Cloud. Start now: milestone 1 yes.

**CP-5 Receivables, FX, cheques, inter-branch, aggregation (3.17, 3.18, 3.19, 3.22, 3.24)** (110 h; 57 / 233). Milestones: (1) allocation permission codes and routes; (2) allocation posting; (3) credit-limit wiring; (4) 3.18 c rate source migration (exact SQL); (5) realized difference; (6) period-end remeasurement (Opus); (7) year-end carry-forward; (8) cheque links and entries; (9) cheque write routes; (10) inter-branch mapping and posting (AR-35); (11) aggregation mixed currency; (12) review package. Reserved: `B/Receivables/*`, `B/Cheques/*`, `B/Ledger/FxDifference*`, `B/InterBranch/*`. Dependencies: CP-3, owner SQL hashes, AR-35. Track: Cloud. Start now: milestones 1, 3 yes.

**CP-6 Inventory completion (3.8C, 3.8D, 3.8E)** (60 h; 31 / 127). Milestones: (1) S3c disposal exit after OQ-1; (2) S6 returns of tracked goods; (3) reservations contract and slices (D-257); (4) CI compensation journal writer; (5) P close-probe and audit-verification block; (6) E4/E5 endpoint wiring and full-matrix verification; (7) Q3 revaluation; (8) Q4 conversion (guard diff B-4); (9) cost-of-sales statement. Reserved: `B/Costing/*`, `B/Inventory/*`, `A/StockTrackingEndpoints.cs`. Dependencies: owner contracts and guard diff; D-214. Validation: Opus Critical, real PG. Track: Cloud (Opus only; never Local). Start now: milestone 3 (design) only.

**CP-7 Security and licensing (4.1, 4.2, 5.2)** (134 h; 70 / 284). Milestones: (1) D-569 remediation of all High/Medium findings; (2) independent exact-head security re-review; (3) L5 licence activation flow; (4) Trial counter and over-limit policy (D-595) wiring behind the gate; (5) central-service hosting package; (6) 4.1 recovery workflow; (7) emergency account; (8) mfa-dr-reset and S7b; (9) S8 second approval and AD sign-in; (10) 5.2 SA-04/SA-05 protected diffs; (11) independent review of the hardening head; (12) D-597 exact GRANT for notice mark-read. Reserved: `B/Licensing/*`, `B/Identity/*`, `B/Approvals/*`, `src/licensing`. Dependencies: owner exact diffs (V-38), hosting/key-custody decision. Track: Cloud (Opus; never Local). Start now: 1, 2, 6 to 9.

**CP-8 Data migration (3.27 M2b to M11)** (61 h; 32 / 129). Milestones: (1) M2b analysis code, fail-closed option C; (2) permission SQL request after OQ-2; (3) receivable control authority after OQ-1; (4) M4b opening-balance write path; (5) M5 to M8 financial-writing slices; (6) M9 to M11 reconciliation, reports and file menu wiring; (7) third independent accounting review of revision 3; (8) activation tests on test companies; (9) UI contracts; (10) review package. Reserved: `B/DataMigration/*`, `docs/PHASE-3.27-*`. Dependencies: owner answers OQ-1/OQ-2, exact SQL per slice, D-578 items. Track: Cloud (accounting critical). Start now: milestone 1.

**CP-9 Platform: backup, updates, installer, offline drafts, performance (4.3, 4.4, 4.5, 4.6, 4.7, 5.1)** (182 h; 95 / 386). Milestones: (1) 4.3 slice 7 cutover engine; (2) 8d-2 destination protection; (3) 8d-3 retirement/attestation; (4) 4.5 E5 key custody; (5) E6 wizard; (6) E7/E8 PostgreSQL and licensing steps; (7) E9 signed packages; (8) E10 first-run address; (9) E11 uninstall; (10) installer executors after the owner's hash (`claude/lw-m12-installer`); (11) 4.4 signing and install integration; (12) 5.1 real run and 4.7 offline drafts contract. Reserved: `B/Backup/*`, `B/Installer/*`, `B/Updates/*`, `src/desktop`, installer scripts. Dependencies: E4-S1 answers, exemption hash, certificate, Windows validation. Track: Cloud plus owner VM. Start now: 1 to 3.

**CP-10 Release validation (5.1 run, 5.2, 5.3)** (120 h; 63 / 254). Milestones: (1) traceability matrix re-baselined; (2) scenarios 21.1 to 21.10 automated; (3) full regression suites on the final tree; (4) user and administrator documentation; (5) backup/restore/upgrade drills on target; (6) 5.1 reference-environment run and P95 report; (7) 5.2 closure; (8) accessibility and screen-reader evidence packaging; (9) release candidate checklist; (10) acceptance record. Reserved: `docs/RELEASE1-*`, `tests/e2e`. Dependencies: all. Track: Cloud. Start now: milestone 1 only.

**CP-OH Cross-cutting batch overhead** (94 h; 49 / 199): reviews, registry, CI repair for about 14 consolidated PRs.

### 14.2 Local packages (one at a time; policy `docs/LOCAL-WORKER-ALLOCATION.md`)

**LP-14 (approved, launch pending)** (41 h Cloud-equivalent; 21 / 87). Nine milestones M-A to M-I plus J (request files) exactly as `docs/local-worker/LW-M14-PACKAGE.md`: document movement report, daily transaction report, print sources I and II with labels and standard templates, allocation read surface, bank-reconciliation report, tracking exports and expiry register, numbering register, document flow. Reserved: new `Reporting/*` and print-source files named in the brief; no Program.cs, matrix or registry edits (requests only). Activation boundary: functions only, every route fail-closed; permissions are temporary view boundaries pending owner codes. Validation: local PG entry (LOCAL EVIDENCE), Cloud validation and Opus review at integration. Start now: yes (owner launches; LW-M13's console has ended).

**LP-15 Linux server and operations (proposed)** (70 h; 37 / 148). Nine milestones: systemd unit and environment file; Linux package build script; TLS/reverse-proxy templates; external PostgreSQL connectivity check on Linux; health and readiness endpoints (needs a Cloud-owned route reservation); log, audit and attachment path permissions; backup scheduling units; Linux upgrade and rollback runbook; smoke script and evidence. Reserved: new directories `deploy/linux/*`, `scripts/linux/*` (UNVERIFIED that the Local allow-list can cover new top-level directories; the lead must reserve them), no `.github`. Dependencies: scope confirmation (B-18). Start now: yes after confirmation.

**LP-16 E2E scenarios, PostgreSQL gap closure, exports (proposed)** (49 h; 26 / 104). Eight milestones: new E2E specs for the newly wired routes, completion of the 11 failing LW-M13 PostgreSQL facts, statement exports, report-definition tests, CT-4 residual tests, V-7 preference/guide scenarios, load scripts for the new reports, evidence. Reserved: new test files only. Dependencies: CP-1 integration. Start now: after CP-1 milestone 5.

### 14.3 UI packages (Codex from 2026-12-19; Cloud UI lane before; checkpoints on `codex/*` branches, no PR until complete)

**UP-1 Fidelity closure** (56 h; 29 / 119; 9 milestones): F-3 short-height Information Panel gaps at 960x600 and 1366x768, cash-voucher fidelity against the approved reference (F-4), RM-8a-1/2/3 re-verification, RM-8b list first-row, RM-8d tab strip into the geometry gate (never `known-gaps.json`), RM-8e R5-3b/4a/B6, scroll-region adoption, hosting headers (SA-08) with 4.5. Reserved: `WorkspaceFrame.tsx`, `Tabs.tsx`, `app.css`. Start now: yes (Cloud lane until 12-19).
**UP-2 Reports and statements UI** (88 h; 46 / 186; 11 milestones): operational/tax/branch/cost-centre, stock valuation, receivables statement and ageing, cheque report, aggregation, document movement, daily transaction, bank-rec report, tracking exports, numbering register, document flow. Dependencies: CP-1, LP-14. Start: after #811/#815 merge.
**UP-3 Designers and operations UI** (64 h; 33 / 136; 9 milestones): report designer (2), print-template designer (2), bank reconciliation (2), recurring (1), allocation (1), shared print preview. Dependencies: owner presets and catalog requests for designer routes.
**UP-4 Commercial transactional screens** (32 h; 17 / 68; 8 milestones): purchasing (2), sales (2), cheque write and receivable settlement screens. Dependencies: CP-3/CP-4 activation.
**UP-5 Licensing, updates, notices, migration wizard, NC settings** (48 h; 25 / 102; 9 milestones): licensing screens (UI-LIC-1/2), update UI, security-notice and approval inbox (CT-2-F6), File > Migrate wizard, NC settings and cheque alerts, AR/EN learning content. Dependencies: CP-7, CP-8, CP-9.

Totals: Cloud 1,125 h (incl. 94 overhead), Local 160 h, UI 288 h = 1,573 h realistic (822 optimistic, 3,333 conservative).

### 14.4 Status of the packages after 2026-12-14 (added in the evening update; states VERIFIED from git refs, review states per the lead's brief unless marked)

| Package | State | Evidence |
|---|---|---|
| CP-1 Wave G integration | FINISHED, merged: Batch-1 PR #816 (merge `e8f3a807`) replaced #811, #812, #814, #815 plus pkg-stock and the update-ops flake fix; milestones 1 to 5 of CP-1 done; milestone 8 (LW-M14 integration) and 9 to 10 open | section 20.2 |
| P-STOCK (3.8C S4b reassignment API, D-632) | FINISHED, merged inside Batch-1; routes mapped through `MapStockTrackingEndpoints` (`MapTrackingReassignmentEndpoints`), privileged, gate-bound | `StockTrackingEndpoints.cs:48` |
| CP-4a (3.15 S6 revision 6 design, inert pure services) | STARTED and delivered on `claude/pkg-purch` `703d50da`; NOT merged; the revision-6 SQL hash is NOT authorized | section 20.4 |
| CP-7a (4.2 licensing D-569 remediation) | STARTED and delivered on `claude/pkg-lic` `f6cdd271`; NOT merged; D-569 NOT cleared (B1 to B9) | section 20.4 |
| CP-8a (3.27 M2b code, fail-closed option C) | FINISHED as code on `claude/pkg-m2b` `90be46c2`; NOT merged, unwired | section 20.4 |
| CP-9a (4.3 slice 7 cutover engine, 8d-2, 8d-3 closed workflows) | FINISHED as code on `claude/pkg-backup` `b7f55d22`; NOT merged; inert | section 20.4 |
| LP-14 (Local, LW-M14) | FINISHED by Claude Local on `origin/local/LW-M14` `b0daaab8` (validated code head `419c6d73`); NOT wired; CORRECTION (L-B4 of `docs/review-records/batch-2-review.md`): reviewed in `docs/review-records/lw-m14-review.md` and its fixes landed in the batch-2 integration (PR #817) | section 20.3 |
| CP-2, CP-3, CP-5, CP-6, CP-10, LP-15, LP-16, UP-1 to UP-5 | NOT started (no branch found) | `git ls-remote` |
| Next to start (no owner answer needed): CP-2 items 1 and 3 to 6, CP-7 items 6 to 9 (4.1 recovery, blocked until the S5 request is answered, see 20.8), CP-5 items 1 and 3, CP-6 item 3 (design), CP-1 milestone 8 (integrate LW-M14 and the four package branches as Batch-2), UP-1 (UI lane), LP-16 | |

## 15. Consolidated owner decision register (only items that GENUINELY block progress; approved decisions are not reopened)

Sources: `node scripts/ops/hasm-query.js owner-open` (136 register rows: 15 open, 33 needs_review, 88 closed, read today), the register rows of `docs/INTEGRATION-STATUS.md` lines 452 to 470, `docs/PHASE-3.27-M2B-DESIGN.md` section 10, `docs/OWNER-DECISION-REPORT-2026-12-13.md`, `docs/VERIFICATION-BACKLOG.md`. "Critical" = on a chain of section 10 that moves Alpha or Beta; "Deferrable" = can be answered later without delaying Alpha. Many "needs_review" rows are historical remarks that the tool flags mechanically; I read only the rows named here.

| ID | Issue | Options | Recommended | Evidence | Affected | Class |
|---|---|---|---|---|---|---|
| OD-1 | Order and instruction for opening posting gates (D-214: posting stays closed until recorded independent accounting and security reviews; activation PRs need an explicit owner instruction) | A one consolidated activation instruction with a staged order (3.14 vouchers and transfers, 3.13 effects, purchase, sales, receipts/payments, cheques, clearing), each gate only after its review record is bound to the exact head; B an instruction per gate; C keep everything closed until V-13 professional validation | A, with the evidence discipline of B; C only as a Production condition | D-214 (`docs/DECISIONS.md` line 203), D-259, register rows OWNER-2026-12-04-*, `docs/PHASE-3.14.md` | 3.13 to 3.22 | Critical (Beta) |
| OD-2 | Engage the qualified Syrian accounting specialist and supply the authoritative sources (V-13, V-48, R-01/D-550, D-609, D-472) | A engage now for staged review; B engage at RC; C drop (contradicts D-472, so not offered as an option) | A: preparation of the consolidated package takes about 24 agent-h and the calendar lead time is weeks | `docs/VERIFICATION-BACKLOG.md` V-13, V-48; no external source readable from the environment | all accounting phases, Production | Critical for Production, long lead; deferrable for Alpha |
| OD-3 | 3.27 M2b: OQ-1 receivable control-account authority; OQ-2 preset of `company.migration.analyze`; exact-hash authorization of system migration 0049 (draft sha256 `80c9023720924c67c2a84f4faf69d53ed1e298c2d03b3c8096e627432c2dee36`) | OQ-1 A role account / B mapping account / C both equal; OQ-2 (a) dedicated privileged preset, (a2) not privileged, (b) Company Administrator | OQ-1 = C (fail-closed default); OQ-2 = (a); then authorize the hash after the third independent accounting review of revision 3 | `docs/PHASE-3.27-M2B-DESIGN.md` section 10; PR #813 | 3.27 | Critical for Beta (any real opening balances); code can start now |
| OD-4 | 3.15 S6: authorize the NEW S6 design revision's exact SQL hash once Cloud presents it; E-2 tax source (D-602) and E-7 partial-invoice policy implementation inputs | authorize / revise; E-2 stays fail-closed until evidence | authorize after the revision passes independent accounting review; keep E-2 fail-closed | register ODR-2026-12-13-E-1..E-9; V-42..V-48 | 3.15, 3.16, 3.17 | Critical (purchasing chain) |
| OD-5 | Installer exemption patch (`PlanExecutionDisabledTests.cs` exact-type exemption) exact-hash authorization, revision 3, sha256 `fb900110a3b8d13368cc4007a365467e92c0a0e636bbb50bdaee88d50d1ee86e` | authorize / reject / revise | authorize the hash (independent review round 3 exists: `docs/review-records/installer-exemption-patch-review.md`); merge only after the owner's Windows run per PRE-MERGE-TARGET-VALIDATION | register OWNER-2026-12-14-INSTALLER-EXEMPTION-PATCH, -INSTALLER-SPLIT | 4.5 | Critical (Windows readiness) |
| OD-6 | 4.5 E4-S1 installer layout open questions | answer each item recorded in the layout document | answers per the recommendations in that document (not restated here: UNVERIFIED which recommendation applies to each item) | register OWNER-2026-12-10-E4-S1-OPEN-QUESTIONS; `docs/PHASE-4.5-E4-INSTALLER-LAYOUT.md` section 12 | 4.5 E5-E11 | Critical (Windows readiness) |
| OD-7 | Licensing: hosting of the central service and key custody (Azure options are a PROPOSAL, nothing deployed); code-signing certificate for installers and updates | adopt/modify the options document; procurement | decide the hosting option and the signing approach once; keep D-569 as the technical gate | `docs/LICENSING-AZURE-OPTIONS.md` (status PROPOSAL), D-569, `docs/PHASE-4.5-EARLY-PREVIEW-PLAN.md` E9 | 4.2, 4.4, 4.5 | Critical (Beta) |
| OD-8 | AR-35 / P11: inter-branch clearing account mapping and approver (and with it the LW-M13 M-E purchase accounting mapping drafts) | mapping per company with maker-checker (the AR-35 reading), other | the AR-35 reading (mapping per company, maker-checker, no preset code) | `docs/OWNER-DECISIONS-FINAL-2026-12-10.md` P11 ("3.22 waits"); INTEGRATION-STATUS 2026-12-14 says still open; `docs/OWNER-DECISION-REPORT-2026-12-13.md` lists "3.22 clearing mapping (2026-12-11 P11)" as decided: SOURCES CONFLICT, treated as open | 3.22, 3.15 | Deferrable for Alpha; needed for Beta |
| OD-9 | Preset and catalog decisions for the new permission codes: LW-M12 (8 codes in no preset; recurring/reconciliation/publish/retire privileged), LW-M6 (`company.reportdesigner.*`, `*.export`), LW-M13/LW-M14 view boundaries, allocation codes, `company.migration.analyze` | per code: dedicated preset, existing preset, none | dedicated presets following D-254 (no widening of Company Administrator), mutating codes privileged | register OWNER-2026-12-14 rows; `docs/owner-requests/LW-M12-OWNER-REQUESTS.md`; PR #811 body | 3.20, 3.21, 3.23, 3.25, 3.26 | Critical for any operational use of the wired APIs (Alpha usability) |
| OD-10 | 3.8D: REVALUATION-CONTRACT RQ-1..16 and Q4 guard modification (B-4) | answer the RQs (the contract proposes a lineage-preserving approach for RQ-9); or record an explicit scope deferral | answer; a deferral changes Release 1 scope and is the owner's alone | register REVALUATION-CONTRACT, 3.8D-Q1..Q5 (needs_review) | 3.8D | Deferrable until after Alpha; needed for Beta |
| OD-11 | Protected diffs C-1, C-3, C-6 (V-38), SA-04/SA-05 exact diffs and the owner-applied `ci-change-approved` label | authorize each exact diff when presented | one consolidated request with all diffs (D-590) | ODR-2026-12-13-C-1..C-7 | 5.2, CI gates | Critical for Beta |
| OD-12 | Activation instructions 4.3-ACT (automatic backup deletion), CUTOVER-ACT (restore cutover), REL-ACC (encrypted backups tested before release) | instruct / defer | defer to Beta preparation; keep fail-closed | register rows 392, 393, 405 | 4.3 | Deferrable until Beta |
| OD-13 | V-10/V-11: independent approver identity and protection of workflow files against the development identity (release blockers by D-599) | owner action; a second account and an organization were rejected on 2026-12-04, so the mechanism is not yet defined | owner to define the mechanism once before RC; interim risk accepted for internal development only | V-10, V-11, OWNER-2026-12-04-IDENTITY-RISK | release | Deferrable until RC; long lead |
| OD-14 | 5.1 reference environment (8 vCPU, 32 GB, 500 GB SSD) and reference data; Linux server scope confirmation (B-18) | provide / defer | provide an environment by RC; confirm Linux scope now | `docs/RELEASE-FORECAST-2026-12-04.md`, ARCHITECTURE.md line 39 | 5.1, 4.5 | Deferrable (5.1); Linux scope decision needed to start LP-15 |
| OD-15 | Retention legal basis (D-600, PENDING-EVIDENCE), V-12 rounding reconciliation mechanism before final acceptance, 3.8C OQ-1 and OQ-5 | answer/evidence | answer with the OD-2 specialist | register rows | 3.12, 3.13, 3.8C | Deferrable |

Not blocking and therefore not asked: Codex capacity (resource), OWNER-2026-11/12 "needs_review" rows that are historical, items answered in ODR-2026-12-13-A..G and 2026-12-14 (F-3, F-4, DF-03, clearing-balance movement semantics, Broker discontinuation, binary policy) which this report treats as closed. Windows/native acceptance deferral to RC1 is DECIDED (D-626).

## 16. Release-readiness checklist (sections of `docs/RELEASE1-ACCEPTANCE.md`; VERIFIED status as of 2026-12-14, none met)

| Section | Requirement | State | Evidence / gap |
|---|---|---|---|
| A Traceability closure | no NOT STARTED requirement row | NOT MET | `docs/RELEASE1-TRACEABILITY.md` (stale since 12-11): 52 NOT STARTED, 36 PARTIAL of 116 rows; needs refresh (B-43) |
| B Scenarios 21.1 to 21.10 | automated test or recorded drill each | NOT MET | E2E-001 to 017 exist; mapping to the ten scenarios not verified (UNVERIFIED) |
| C Invariants (SRS 19) incl. concurrency | automated tests | PARTIAL (UNVERIFIED completeness) | accounting/inventory invariant tests exist; no matrix to SRS 19 verified |
| D Test categories (SRS 18.4) green on the release commit | all present | PARTIAL | hosted CI green on merged heads; no release commit |
| E Performance (SRS 18.1-18.3) | reference environment run | NOT MET | harness only; no run, no environment |
| F Licensing and Trial (SRS 15) | working | NOT MET | components unwired, D-569 blocker |
| G Backup, restore, update, installation (SRS 2, 16) | all deployment models, drills | NOT MET | CLI backup/restore (cutover and retention inactive), no installer, V-2/V-4 unverified, no Linux path |
| H Security (SRS 17, 4) | review closed, no Critical/High | NOT MET | SA-04/05 open, independent review of hardening open, V-10/V-11 open |
| I Quality gates | CI green on the exact head, Tauri build, manual AR/EN visual review with owner sign-off | PARTIAL | CI and geometry gates green on merged heads; owner visual sign-off and native evidence absent; design-fidelity gaps F-3/F-4 open |
| J Documentation | user and administrator documentation | NOT MET (UNVERIFIED) | no complete installation/backup/licensing/update guide found |
Additional release blockers recorded: V-1, V-2, V-3, V-4 (platform evidence), V-5/V-6 (human Arabic terminology sign-off), V-10 to V-13, D-569, D-214.

## 17. Recommended parallel allocation (ESTIMATE; Cloud cap five including the lead; Local worker outside the cap; Codex limited)

| Lane | Now (this week) | After 2026-12-19 |
|---|---|---|
| Lead | B-05 owner package (OD-1 to OD-15), batch G planning, reviews | integration of batches, owner liaison |
| Cloud agent 1 | CP-1 batch G (B-01 to B-03, B-43) | CP-1 tail, LW-M14 integration |
| Cloud agent 2 | CP-7: D-569 remediation and re-review (B-06), 4.1 recovery (B-13) | CP-7 L5, SA-04/05 after owner diffs |
| Cloud agent 3 | CP-2 3.13 sub-slices and CP-4 S6 design revision (B-07, B-10) | CP-4 S6 after hash, CP-5 |
| Cloud agent 4 | CP-8 M2b code (B-09) and CP-9 4.3 slice 7 (B-29) | CP-9 installer E5-E11 after answers, CP-6 |
| Local | LP-14 (launch now) | LP-15 (after scope confirmation) then LP-16 |
| UI lane | Cloud UI lane on UP-1 (B-20) until Codex returns | Codex: UP-1 closure, then UP-2 reports UI (B-21), UP-3 |
| Owner | answer OD-3, OD-5, OD-6, OD-9 first (cheapest, unblock code), start OD-2 engagement, launch LW-M14 | OD-1, OD-4, OD-7, OD-11, OD-12 as packages mature |
Keeps four Cloud agents plus the Local worker busy for at least two weeks on startable work without any owner answer (CP-1, CP-7 items 1 to 2 and 6 to 9, CP-2 items 1 and 3 to 6, CP-4 item 1, CP-8 item 1, CP-9 items 1 to 3, CP-6 item 3, UP-1); Codex has at least 56 h of fidelity work plus about 88 h of reports UI as soon as #811/#815 merge.

## 18. Integration and merge batching strategy (recommendation)

1. Batch G now: build one branch from `origin/main` that merges #811, #812, #814 and #815 (precedent: Batch D #796 replaced three PRs and merged in 39.8 minutes with one hosted cycle). Recompute the registry header once (3402 plus the four raise-only deltas, counts checked against `[PostgresFact]` source), run `cloud-validate.sh` for the new PostgreSQL classes, one independent full-diff review of the combined head (Opus for the accounting reads), one hosted cycle, `verify-head` from main, merge with `--match-head-commit`; close the four PRs as superseded (never force-push, never delete branches with unmerged work).
2. Batch H (LW-M14 plus LW-M15/16 as delivered, 2 to 3 packages per batch) and Batch I (CP-2/CP-4/CP-5 accounting slices behind closed gates, Opus review) as the next consolidated PRs; protected, migration-bearing and owner-authorized SQL changes stay in separate PRs by rule.
3. Keep merges to at most three batch PRs per day so main CI (25 to 41 minutes plus queue) stays healthy; a failed main push run suspends merging (it failed twice today: `245635ed` fixed by #805).
4. Target-platform validation (rule of 2026-12-14): Windows and WSL items (#806, installer branch) stay unmerged until the owner's run on the exact head; do not batch them with backend work.
5. Update dependent branches by merging main in at checkpoints, not per merge.

## 19. Biggest uncertainties and source conflicts

1. Per-slice split for the 15 phases not source-verified on Dec 13 and for the 3.13 family (ESTIMATE; plus or minus 10 points).
2. Equal-weight slices; the 2.5 / 4.6 / 10.4 h rates are Dec 13's judgement; Local's own pace is about ten times faster on tractable work but integration cost does not shrink.
3. Calendar inputs that cannot be measured: owner latency, professional validation duration, signing certificate procurement, Windows VM runs, Codex return and capacity, the Cloud agent utilization of 31 to 75 percent.
4. Conflicting records: AR-35/P11 (open vs decided), Q-FX (decided 2026-12-11 per the Dec 13 owner report vs blocking in the Dec 13 reconciliation), the "7 gates" definition, the LW-M4 table inconsistency noted on Dec 13.
5. #811 merge-gate failure cause not read; LW-M13 PostgreSQL results not evidenced after fixes; hosted CI of #815, #812, #814 pending at read time.
6. The refresh tool flagged 23 slice entries needing a human class decision; I applied the reading of section 5 without editing `docs/roadmap-evidence.json` (documentation-only task; refresh is B-43).
7. Everything here is source-level: no native Windows, no Linux server, no screen-reader, no professional accounting evidence exists.

## 20. Update 2026-12-14 (evening)

Basis: `origin/main` = `e8f3a8071d91c8c0e6d1de6fd3832c1072a051c1` (merge of PR #816 "Batch-1 integration", 2026-12-14 17:54:26 +01:00 = 16:54:26Z), re-read with `git fetch` at the start of this update. Same unit (T = 350 slices over 29 incomplete coding phases), same eight categories (section 3.1), same labels (VERIFIED / ESTIMATE / ASSUMPTION / UNVERIFIED). Documentation only. What I executed for this update: `git fetch`, `git rev-parse`, `git log`, `git diff --shortstat`, `git show` of named files on named refs, `grep` on `Program.cs` and `src/backend/Hasm.Api`, `gh api` for pulls, check-runs and workflow runs. What I did NOT execute: any build, unit test, PostgreSQL test, E2E, Windows or native check. All test counts below are the authors' own statements (PR body, `docs/evidence/lw-m14/VALIDATION.md`) unless marked "hosted CI" (read from check-runs).

### 20.1 Evidence base (VERIFIED, read 2026-12-14 about 17:00 to 18:00Z)

Open pull requests (`gh api repos/salem2020s/hasm/pulls?state=open`): 2 only.

| PR | Head SHA | Branch | State |
|---|---|---|---|
| #806 | `4a51c1c2` | `claude/console-interactive-launch` | Draft; needs real Windows/WSL validation (PRE-MERGE-TARGET-VALIDATION) |
| #797 | `3205c419` | `claude/batch-f` | Draft, frozen (Broker discontinued) |

Branch heads that matter now (`git rev-parse origin/<ref>`, 8 characters):

| Ref | Head | Meaning |
|---|---|---|
| `origin/main` | `e8f3a807` | integration branch; PostgreSQL registry header now 3580 tests (was 3402) |
| `origin/claude/batch-int-1` | `1782fbf2` | Batch-1 head (merged as #816) |
| `origin/local/LW-M14` | `b0daaab8` | Claude Local delivery; validated code head `419c6d73`; evidence commit on top; NOT merged, no PR |
| `origin/claude/pkg-m2b` | `90be46c2` | CP-8a, 3.27 M2b code |
| `origin/claude/pkg-purch` | `703d50da` | CP-4a, 3.15 S6 revision 6 |
| `origin/claude/pkg-backup` | `b7f55d22` | CP-9a, 4.3 slice 7 and closed workflows |
| `origin/claude/pkg-lic` | `f6cdd271` | CP-7a, 4.2 licensing (Opus delta approval was recorded at `40e38bea`, two commits before this head; the head `f6cdd271` itself adds Lows D1 to D5 and has no review recorded that I could read: UNVERIFIED when written; CORRECTION (L-B4): `docs/review-records/licensing-delta2-review.md` approves `f6cdd271`) |
| `origin/docs/4-1-s5-owner-request` | `cc0cf943` | merged into main (ancestor of `e8f3a807`, VERIFIED `git merge-base --is-ancestor`) |
| `origin/claude/lw-m12-installer` | `2521a5fe` (as in 2.3; not re-read) | installer executors, still awaits the owner's exact hash |

Local checkout branches are not meaningful as evidence (the Cloud agents' worktrees are not visible to me); only `origin/*` heads are stated.

### 20.2 Delivered since the first version of this audit (main `8a7f5373` to `e8f3a807`: 1 first-parent merge, 188 files, +11,066 / -84)

Batch-1 (PR #816, `claude/batch-int-1`, 82 commits) constituents, taken from its PR body (VERIFIED text) and checked against the code:

| # | Constituent | Slices (T) | Source verification (grep on main `e8f3a807`) |
|---|---|---|---|
| 1 | #812 NC S7 `cheque_due` alert source | 3.13: 1 | `IInboxAlertSource` registered with `ChequeDueAlertSource` in `Inbox/InboxEndpoints.cs:32`: wired; becomes live only for users holding the cheque view permission (UNVERIFIED which presets) |
| 2 | #814 CT-4 Batch-D Lows (V-26, V-25, V-54, LW-M2 F5-F7, LW-M3 L4) | 0 (hardening, not slice-counted) | n/a |
| 3 | #815 LW-M13 integration | 3.22 M-C clearing balance 1; 3.15 M-D/M-E 2; 3.16 M-F 1; plus M-A reconciliation and M-B templates (non-T) | `Program.cs` now maps `MapCommercialReconciliationEndpoints` (M-A), `MapMigrationTemplateEndpoints` (M-B), `MapInterBranchEndpoints` (M-C). M-D/M-E/M-F purchase/sales endpoints are NOT referenced from `Program.cs` (the pins forbid it): inert |
| 4 | #811 LW-M6 integration | 3.23: 2; 3.8E: 1 (valuation); 3.17: 1 (receivables statement); 3.19: 1 (cheque report); 3.25: 4 (designer backend); 4.0: 1 (e2e specs) | `MapHasmReportEndpoints` (`Program.cs`) is wired and registers operational reports, `StockValuationEndpoints`, `ReportDesignerEndpoints` (fail-closed, designer routes need catalog/permission codes). The production composition registers no receivables statement entry source (Q-PT-4), so the statement route answers but returns nothing |
| 5 | pkg-stock: tracking reassignment API (3.8C S4b, D-632) | 3.8C S4b: 1 class change (inert to wired) | `StockTrackingEndpoints.cs:48` calls `MapTrackingReassignmentEndpoints()`; privileged, gate-bound, maker-checker; this closes the first version's "S4b reassignment has no route" |
| 6 | update-ops flake fix (hosted PG flake, 42501) | 0 | test infrastructure only |
| 7 | docs: this audit (first version) and the 4.1 S5 owner request | 0 | docs |

Registry: 3402 to 3580 tests, 604 classes, 32 classes added, 2 raised (AttachmentQuotaScanTests 24 to 25, AggregationEndpointTests 8 to 12), none lowered (PR body statement; header read on main: 3580, VERIFIED). Hosted CI on the Batch-1 head `1782fbf2`: every job `success` (backend-build-test, 4 pg-shards, postgres-integration, e2e-fullstack, e2e-smoke, ui-geometry, desktop-build, frontend-build-test, secret-scan, dependency-scan, docs-traceability, errorcodes-parity, merge-gate); VERIFIED from check-runs. Author-stated local tests: Infrastructure 5535 passed, Api 444 passed. An earlier head `40678b32` had a FAILED Backend run (TrackingReassignment test defects, fixed in `1782fbf2`; VERIFIED run list).

Slice credit moves (T = 350; ESTIMATE for the exact split of the 15 phases not source-verified on Dec 13, VERIFIED for the wiring facts above): of the 16 slices that were "complete in open PRs or branches" in the first version, 15 are now merged (11 wired-gated, 3 inert, 1 live: the e2e spec slice of 4.0); 1 (the installer executors, 4.5) remains on its branch. Plus 3.8C S4b moved from inert to wired-gated. Nothing else moved: operational +1.

### 20.3 LW-M14 (Claude Local) mapped to the slice register

Source: `docs/evidence/lw-m14/FINAL.md`, `VALIDATION.md`, `STATE.md`, `METRICS.md` on `origin/local/LW-M14` (VERIFIED file contents; the claims inside are the Local worker's own, labelled LOCAL EVIDENCE). Commit window: 2026-12-14 15:24:43 to 17:06:43 +01:00 (13 commits, 87 files, +6,580, all files new; base `5cfffc8e` = main after #813). Start-to-finish is 1 h 42 min of commit time for nine milestones. Local statements: build 0 errors; `Hasm.Infrastructure.Tests` 5,492 passed; `Hasm.Api.Tests` 444 passed; database project non-PostgreSQL 100 passed (3,268 PG-gated skipped); PostgreSQL 53 of 53 passed in 18 classes through `scripts/test-pg/local-pg-test.sh` (executed equals expected, none skipped); local cost reported by the lead as about 14.40 USD (UNVERIFIED by me: `METRICS.md` says cost figures were not available to Local). Status in the evidence itself: IMPLEMENTED yes, WIRED "not wired", OPERATIONAL "no" for every milestone; owner-delivered by direct push (PUSH-PENDING at the time of writing the evidence; the branch exists on origin now).

| Milestone | Delivered | Maps to the 9 additional slices of the LW-M14 audit (section 3.2) | Phase (family) |
|---|---|---|---|
| M-A | document movement report (7 PG + 2 isolation, 8 unit) | NEW-1 document movement report | 3.23 |
| M-B | daily transaction report (6 + 2 PG, 4 unit) | NEW-2 daily transaction report | 3.23 |
| M-C | print sources I: stock document, stocktake, cash transfer with composite decorator (6 PG, 6 unit) | NEW-3 print sources I | 3.26 |
| M-D | print sources II: commercial print source, permission-aware label resolver, standard templates, catalogue endpoint (5 + 2 PG, 40 unit) | NEW-4 print sources II (with labels and standard templates) | 3.26 |
| M-E | bank reconciliation report (3 + 1 PG, 3 unit); matches NOT listed (needs a list-matches read in merged files, NEEDS N-E-1) | NEW-5 bank-reconciliation report | 3.20 |
| M-F | allocation read surface and suggestion, read-only (5 + 1 PG, 3 unit) | NEW-6 allocation read surface | 3.17 |
| M-G | tracking balance, expiry register and trace reports with exports (5 + 1 PG, 2 unit) | NEW-7 tracking exports and expiry register | 3.8C / 3.8E |
| M-H | numbering register and continuity report (2 + 1 PG, 3 unit) | NEW-8 numbering register | 3.13 / numbering |
| M-I | document flow chain read (2 + 1 PG, 4 unit) | NEW-9 document flow | 3.13 |
| M-J | cross-route hostile-input hardening suite (1 PG), consolidated request files, evidence | none (consolidation) | n/a |

All nine are therefore "complete in an unmerged branch" (category 4 of the NEW set; they are NOT in T and stay outside the 350 so that T remains comparable). Not VERIFIED by Local itself: overlap with main and `local/LW-M13` since the branch start (`git fetch` was denied in its environment: Cloud must merge-check; main has moved by Batch-1, which also changed `Program.cs` and the registry), visual quality of the standard-template PDFs, collision of report ids with `ReportDefinitions.All`. Reserve items R-3, R-4, R-5, R-8 were not started. Integration needs Cloud: wiring (`WIRING-REQUEST.md`), endpoint matrix rows, PostgreSQL registry counts (`PG-REGISTRY-REQUEST.md`, 53 facts in 18 classes), error-code mappings, permission codes (every route is fail-closed until the owner chooses codes). Not counted as wired or operational.

### 20.4 New packages: all NON-PR branches, pending review/integration (counted as complete-in-branch or inert; never operational)

Review states are per the lead's brief unless marked; I read branch contents (commit lists, diff stats, docs) but not the review records.

| Package | Branch (head) | Content (VERIFIED from commits/docs) | State | T-slice treatment (ESTIMATE) |
|---|---|---|---|---|
| CP-8a 3.27 M2b | `claude/pkg-m2b` (`90be46c2`; 4 commits, 7 files, +721) | control configuration snapshot, classifier, per-party binding, analysis service; code only, unwired, `ApplyAuthorized` always false; no SQL, no endpoint, no permission code; the snapshot reader is not implemented (needs PostgreSQL facts) | Opus approved (lead). Owner OQ-1 (receivable control authority, option C fail closed) and OQ-2 (permission preset) NOT answered; the exact SQL of system migration 0049 is NOT authorized | 1 slice complete in branch (3.27, category 4) |
| CP-4a 3.15 S6 rev 6 | `claude/pkg-purch` (`703d50da`; 6 commits, 18 files, +1,388) | E-5 clearing date rule, fail-closed expected-tax port (E-2), return lineage (E-1), clearing orchestration behind ports with in-memory double, exact BigInteger receipt share, S6 revision 6 SQL DRAFT (NOT AUTHORIZED, not executed; new hash after review fixes M-1, M-3), UI contracts for Codex | approved (lead); owner questions Q-CP4a-1..7 open (partial-invoice variance policy, receipt recognition date fact, uninvoiced return journal poster, GRNI net-debit reconciliation, late landed cost, authoritative tax source, share arithmetic switch) | S6 counted as 1 slice IN PROGRESS (category 5): the register SQL is unauthorized, so it is not complete |
| CP-9a 4.3 | `claude/pkg-backup` (`b7f55d22`; 8 commits, 23 files, +1,934) | slice 7 pure cutover decisions and journaled engine (closed gate CUTOVER-ACT), checkpoint epochs (D-147), closed admin commands for cutover and S8d-3 destination workflows (always refuse, audited), S8d-2 apply-path hardening, 1 new PostgreSQL fact (BackupRetentionTests 12 to 13, registry 3402 to 3403; NOT executed by the author, needs `cloud-validate.sh`) | approved (lead); owner requests R1 (cutover persistence migration, exact SQL), R2 (Phase 4.1 operations for S8d-3), R3 (accounting review of the lost-tail table), R4 (activation gates unchanged), R5 (registry bookkeeping, protected file, stale against main's 3580 so it must be recomputed) | 3 slices complete in branch (4.3 slice 7, 8d-2, 8d-3), inert |
| CP-7a 4.2 licensing | `claude/pkg-lic` (`f6cdd271`; 5 commits, 10 files, +353) | D-569 source-level audit and blocker table; N1 (store and re-verify the signed HSTS2 token on every evaluation) and N2 (company/seat scope for every write class, inert seam) FIXED in code; L3 trial limit from the gate snapshot; Lows D1 to D5 | Opus delta approved at `40e38bea` (lead); D-569 NOT cleared; open blockers B1 to B9 of `PHASE-4.2-D569-BLOCKER-AUDIT.md`: B1 independent exact-head security re-review of the integrated licensing code (L4b/L4c has no independent review record), B2 review records not on main, B3 migrations need exact-SQL owner authorization (including the signed token column, licensing N1), B4 protected CI for the licensing service tests, B5 key custody and hosting (OD-7), B6 L3a two-person approvers and int32 serial, B7 L4b/L4c wiring and activation flows, B8 behaviour before company selection, B9 native Windows verification (NOT VERIFIED) | 0 new slices (hardening of existing slices); reduces D-569 remediation effort (section 20.7) |

The `docs/4-1-s5-owner-request` item is on main: the Phase 4.1 S5 lost-authenticator recovery (package P-IDENT) is BLOCKED because recovery must revoke sessions with new reason `MfaRecovery` while CHECK `k_47a2a2e9` on the session table permits reasons 0 to 2 and `MigrationGuard` has no allowed form for `DROP CONSTRAINT`; options A (widen to 0..3: a system migration, owner exact SQL, plus a protected `MigrationGuard` change for one named `DROP CONSTRAINT`), B (reuse reason 1, deviates from spec), C (hard delete, not recommended). No code was written. 4.1 recovery (B-13) therefore does not start until the owner answers.

### 20.5 Updated headline indicators (T = 350)

| Indicator | First audit (main `8a7f5373`) | Now: main `e8f3a807` | Now incl. complete-in-branch package slices (4) | Now incl. NEW (LW-M14 9 slices, T plus NEW = 359) | Projected if LW-M14 and the five package branches land |
|---|---|---|---|---|---|
| Implementation (code exists on main or in a complete reviewed branch) | 218/350 = 62.3% | 218/350 = 62.3% (the 16 were already counted) | 222/350 = 63.4% | 231/359 = 64.3% | 222/350 = 63.4% (231/359 = 64.3%); the S6 slice stays in progress |
| Integration (on main) | 202/350 = 57.7% | 217/350 = 62.0% | 217/350 = 62.0% | 217/359 = 60.4% | 221/350 = 63.1% (230/359 = 64.1%) |
| Wired (reachable in the production composition) | 126/350 = 36.0% | 139/350 = 39.7% | 139/350 | 139/359 = 38.7% | about 139 to 148/359 = 39 to 41% (ESTIMATE: LW-M14 routes need Cloud wiring and permission codes the owner has not chosen; the package branches are inert by design) |
| Operational (live by default) | 44/350 = 12.6% | 45/350 = 12.9% | 45 | 45/359 = 12.5% | about 45 to 50 (13 to 14%), ESTIMATE; the wired APIs answer only to permission codes no preset holds |
| Validation (a) hosted CI plus independent review on the merged head | 202/350 = 57.7% | 217/350 = 62.0% (Batch-1 head `1782fbf2`: all hosted jobs success, VERIFIED) | same | same | 221/350 = 63.1% |
| Validation (b) real-backend E2E | about 13% (ESTIMATE) | about 14% (e2e-017 joined; ESTIMATE) | | | |
| Validation (c) native Windows/Tauri, (d) professional accounting, screen reader | 0% | 0% (VERIFIED: no evidence file) | 0% | 0% | 0% |
| Production readiness (A to J of RELEASE1-ACCEPTANCE) | 0 of 10 | 0 of 10 | 0 of 10 | 0 of 10 | 0 of 10 |

Category split of the 350 slices (section 3.1 definitions; the second column is the first audit):

| Category | First audit | Now (main) | Now incl. package branches |
|---|---|---|---|
| 1 live | 44 | 45 | 45 |
| 2 wired, gated | 82 | 94 | 94 |
| 3 inert | 76 | 78 | 78 |
| 4 complete, not merged | 16 | 1 (installer executors) | 5 (installer + 3 backup + 1 M2b) |
| 5 in progress | 0 | 0 | 1 (3.15 S6, branch only) |
| 6 startable now | 39 | 39 | 35 |
| 7 technically blocked | 36 | 36 | 36 |
| 8 owner/evidence blocked | 57 | 57 | 56 (S6 moved to in progress) |
| Total | 350 | 350 | 350 |

Phases (55): no phase changed class from the merge alone (VERIFIED against the section 5.1 table: 3.25 now has its complete designer backend merged and fail-closed, so it moves from "no merged code" to 57% merged but stays "partial"; 3.8E rises to 86% merged; 3.22, 3.23, 3.19, 3.15, 3.16, 3.17 gain merged percentages). Per-phase rows of section 5.1 are not re-issued; the per-phase deltas are: 3.8C +1 wired (S4b); 3.8E +1 wired; 3.13 +1 wired; 3.15 +2 inert; 3.16 +1 inert; 3.17 +1 wired; 3.19 +1 wired; 3.22 +1 wired; 3.23 +2 wired; 3.25 +4 wired (fail-closed); 4.0 +1 live.

### 20.6 Remaining effort (same rates as the first audit: 2.5 / 4.6 / 10.4 agent-h per open slice; optimistic / realistic / conservative; ESTIMATE)

| Bucket | First audit | Now (main plus package branches plus LW-M14 as complete-in-branch) | Reasoning |
|---|---|---|---|
| 1 Functional development | 352 / 649 / 1,466 (141 slices incl. 9 NEW) | 320 / 589 / 1,331 (128 slices: 35 startable + 36 technically blocked + 56 owner-blocked + 1 in progress at full weight) | 9 NEW delivered, 4 T slices delivered, 1 in progress |
| 2 UI/UX | 144 / 288 / 576 | 144 / 288 / 576 | unchanged: no UI delivered today (Codex out of usage until 2026-12-19, per the lead) |
| 3 Integration and activation | 108 / 194 / 357 | 111 / 198 / 369 | integration of 14 complete-in-branch slices (14 / 25 / 49) plus wiring 40% of 172 merged inert/wired slices plus 9 LW-M14 (about 72 slices: 58 / 108 / 216) plus batch overhead for about 13 remaining batches (39 / 65 / 104): about the same total, because merging Batch-1 converted integration into wiring/activation work rather than removing it |
| 4 Accounting and security validation | 88 / 172 / 344 | 83 / 162 / 324 | CP-7a delivered N1/N2 and the D-569 audit (about 25% of the remediation line removed; the independent re-review is still required) |
| 5 Windows installation readiness | 40 / 90 / 200 | unchanged | no installer work today |
| 6 Linux server readiness | 30 / 60 / 130 | unchanged | scope still to confirm (20.8) |
| 7 Release validation | 60 / 120 / 260 | unchanged | |
| Internal Alpha (1+2+3) | 604 / 1,131 / 2,399 | 575 / 1,075 / 2,276 | -5% |
| Customer Beta (+4+5+6) | 762 / 1,453 / 3,073 | 728 / 1,387 / 2,930 | -4% to -5% |
| Production (+7) | 822 / 1,573 / 3,333 | 788 / 1,507 / 3,190 | -4% to -5% (realistic -66 h) |

Delta versus Dec 13 (main `152851e2`, coding-only 380 / 699 / 1,581 for 152 unfinished slices): bucket 1 now 320 / 589 / 1,331 for 128 slices, i.e. -16% in hours and -24 slices (merged 198 to 217, complete incl. branches 198 to 222). The bucket 1 reduction since the first version of this audit (about 5 hours earlier) is -32 / -60 / -135 h; the first version already counted the Batch-1 slices as complete, so most of the new delta is LW-M14 (9 NEW slices, 41 h realistic by the rate) and the four package slices (18 h realistic, 4 slices at 4.6 h), not Batch-1.

### 20.7 Calendar forecast (ESTIMATE; same lane model as section 12, dates counted from 2026-12-14)

| Milestone | First audit (opt / real / cons) | Now (opt / real / cons) | Why it moved or did not |
|---|---|---|---|
| Internal Alpha | 2026-12-29 / 2027-01-16 / 2027-03-23 | 2026-12-29 / 2027-01-16 / 2027-03-23 | unchanged: the Cloud lane load fell by about 2 to 3% (realistic 805 to about 786 h, 25.2 to about 24.6 days at 32 h/day), but the binding lanes did not move: the optimistic case is bound by the critical chain (13 days), the realistic and conservative cases by the Codex UI lane (216 / 432 h from day 5 at 9 / 5 h per day), and no UI work was delivered |
| Customer Beta | 2027-01-06 / 2027-02-03 / 2027-05-06 | unchanged to the day within the resolution of the model (it resolves about 2 days) | validation bucket fell 5% but the external allowances (V-2 owner VM, signing, owner SQL cycles) dominate |
| Release candidate | 2027-01-20 / 2027-03-03 / 2027-07-05 | unchanged | |
| Production 1.0 | 2027-01-27 / 2027-03-17 / 2027-08-04 | unchanged | |
| Windows installation readiness | 2027-01-04 / 2027-01-25 / 2027-03-14 | unchanged | no installer work; the installer hash is still unanswered |
| Linux server readiness | 2026-12-28 / 2027-01-11 / 2027-02-12 | unchanged | scope unconfirmed |

Honest reading: today's evening delivery shortens the hours but not the calendar, because the calendar is bound by UI capacity, owner decisions and external evidence, none of which moved. Versus the Dec 4 forecast the gain remains about two weeks (as in the first version), versus Dec 13 (which gave no calendar) the effective work-remaining reduction is about 16% in coding hours. The delivered work is mostly NOT yet merged (LW-M14 and the packages), so the "projected" columns above show the better figures only after Batch-2 lands. Uncertainty is as in section 12: plus or minus 30 to 50 percent on hours; the model's calendar inputs (Codex return on 12-19, owner latency, professional validation) are unmeasured. The first-version Cloud rate of 12 slices a day is still not supported by the evening: Cloud delivered 3.8C S4b, the tracking API, four package branches and the integration in about 9 hours, i.e. about 5 slices plus 1 integration batch, roughly the 6 per day of the conservative rate; UNVERIFIED (n = 1 day).

### 20.8 Owner-decision register delta (new or changed since section 15; each class as in section 15)

| ID | Item | Class | Recommended |
|---|---|---|---|
| OD-16 (NEW) | 4.1 S5 MFA recovery: session-revoke reason `MfaRecovery`. Option A needs (1) an allocated system migration number, (2) the owner's exact-SQL authorization (draft SHA-256 `1a5cb987fe1721ac56775e1b0ceb2ae56d2bed7395fdfa1560fd013bace6ba8a`), (3) a protected `MigrationGuard` change allowing one named `DROP CONSTRAINT` (same shape as D-485); B reuses reason 1; C hard delete | Critical for 4.1 (identity completion) | A, after independent review of the real draft |
| OD-17 (NEW) | Licensing N1 column: authorization of the exact SQL for the signed token column / licence-state change and the L4a/L4b migrations (B3), plus protected CI for the licensing service tests (B4) | Critical for Beta (licensing) | one consolidated request after the independent re-review B1 |
| OD-18 (NEW) | CP-4a Q-CP4a-1..7 (partial-invoice variance policy; receipt recognition date fact; uninvoiced-return journal poster; net-debit GRNI reconciliation; late landed cost policy; authoritative tax source and rules; share arithmetic switch) and exact-SQL authorization of the S6 revision 6 hash (new hash after fixes M-1/M-3) | Critical for purchasing | answer 1 to 5 with the accounting specialist (OD-2); keep tax (6) fail-closed; authorize the hash after the delta review |
| OD-19 (NEW) | CP-9a backup requests R1 (cutover persistence migration, exact SQL), R2 (Phase 4.1 operations for the S8d-3 workflows), R3 (accounting review of the lost-tail table and fiscal/numbering options), R4 (CUTOVER-ACT and destination activation gates, unchanged), R5 (protected registry bookkeeping, DP-02 raise-only; stale against main 3580) | Deferrable until Beta (4.3-ACT, CUTOVER-ACT already in OD-12) | R1 and R3 together |
| OD-3 (UPDATED) | M2b OQ-1 and OQ-2 remain unanswered; code now exists (CP-8a); the exact SQL of system migration 0049 is NOT authorized and its number is contested with licensing L4a | Critical for Beta | as in section 15, plus allocate the system migration numbers in `docs/INTEGRATION-STATUS.md` once for 0049, the licensing L4a/L4b and the 4.1 S5 widening |
| OD-8 (UPDATED) | AR-35 / P11 clearing mapping: the sources still conflict (`INTEGRATION-STATUS` 2026-12-14 open; `OWNER-DECISION-REPORT-2026-12-13` decided 2026-12-11). Batch-1 merged the clearing-balance report on the owner's separate decision OWNER-2026-12-14-CLEARING-BALANCE-MOVEMENT (movement by entry date); the mapping and approver (needed for M-E and 3.22 posting) are still treated as open | Deferrable for Alpha, needed for Beta | the owner to state once which record holds |
| OD-14 (UPDATED) | Linux server scope: needs confirmation. `docs/ARCHITECTURE.md` line 39 requires Windows Server and Linux Server deployment, yet no unit file, package or installer path exists (VERIFIED by grep in the first version, not re-run) and the roadmap prioritises Windows. Confirm whether Linux server is Release 1 scope, which blocks starting LP-15 | decision needed to start LP-15 | confirm now; if in scope, start LP-15 |
| OD-9 (UPDATED) | permission codes and presets: LW-M14 adds nine more fail-closed report/print/read routes needing view boundaries, on top of LW-M12, LW-M6 and LW-M13 | Critical for any operational use | decide codes by area once |

Counts after the update: the 15 rows of section 15 plus 4 new (19); items that need an exact-SQL authorization now are 0049 (M2b), licensing L4a/L4b/N1, the 4.1 S5 widening with its protected guard change, the S6 rev 6 hash, the backup cutover persistence, and the installer exemption hash (OD-5, unchanged): six independent authorizations, which a single owner session could answer together.

### 20.9 Process lessons (MEASURED from GitHub and git timestamps)

1. Per-PR cycles earlier today (PR created to merged, `gh api pulls/<n>`): #798 7 h 21 min (51 commits), #802 1 h 51 min (35), #808 2 h 20 min (45), #810 1 h 52 min (8), #805 26 min (1 commit). Four PRs of the LW-M13/LW-M6/NC/CT-4 set sat open 2 h 36 min to 3 h 57 min (created 12:57 to 14:18Z, merged 16:54Z through the batch) while conflicting pairwise on the same registry header line.
2. Batch-1: assembled 15:45 to 15:47Z (all constituents merged `--no-ff` into one branch in about 90 seconds of git time), PR #816 created 15:53:49Z, first hosted run FAILED at 16:14Z (two TrackingReassignment test defects), fix pushed 16:19:48Z, second hosted run all green by 16:52:38Z (backend runs of the passing head: 32 min 41 s; pg-shards 18 to 28 min; merge-gate 16:53:39Z), merged 16:54:26Z. Creation-to-merge 1 h 00 min 37 s for four PRs plus two further packages (82 commits, 188 files); last push to merge 34 min 38 s; two hosted cycles (one failed, one passing). All MEASURED.
3. Observed reduction: the first version estimated about 3.1 h of serialized wall time per package on the per-PR path and about 4.8 h for a batch of five (about 65% less per package). The measured Batch-1 total, from branch assembly (15:45Z) to merge (16:54Z), was 1 h 09 min for six constituent items, i.e. about 12 minutes per item versus 3.1 h per package on the per-PR path, but the comparison is not like for like: the constituents had already been through their own independent reviews and CI cycles before batching (their open time of 2.6 to 4.0 h is not removed, only the merge serialization after it), the batch cost one extra failed cycle, and one sample proves nothing statistically. Statement for planning: MEASURED hosted-CI cost for the four PRs fell from the first version's estimate of three extra head cycles and three extra main-push cycles (about 6 to 10 runner-hours) to two head cycles and one main-push cycle; the measured merge-serialization delay after the last constituent became ready fell to about 1 hour. Registry conflicts were resolved once ("kept HEAD, recomputed once at the end"), confirming the pairwise registry-conflict diagnosis of section 9.4. Conflict-resolution cost still occurred: V-ids renumbered (V-62..V-68 to V-64..V-70) and a D-631 clash resolved to D-632, i.e. serialization by shared counters also bites inside a batch.
4. Not yet merged but pending: five package branches and LW-M14 each also edit the same shared files (registry header, `Program.cs`, endpoint matrix). The backup branch already raises the registry by one test on the OLD base (3402 to 3403), which is stale against main's 3580; the next batch must recompute the header once and not merge per branch. Lesson recorded: do registry bookkeeping only in the integration branch, never in package branches.
5. One more observation: Local's LW-M14 delivered nine milestones in 1 h 42 min of commit time with a fully passing local PostgreSQL gate (LOCAL EVIDENCE), but it could not read origin (fetch denied), so integration cost (overlap, registry, wiring, codes) falls entirely to Cloud, as in section 9.4.

### 20.10 Uncertainties added by this update

1. The split of Batch-1 slices into categories 1 to 3 rests on grep of `Program.cs` and the endpoint registration files (VERIFIED for wiring) and on my reading of "fail-closed" (ESTIMATE for operational status: whether any wired route answers with data for a preset role is not verified).
2. LW-M14 figures are Local's own; the branch has NOT been built or tested by me or by Cloud; overlap with Batch-1 is unchecked; "local cost 14.40 USD" is the lead's figure.
3. The package branches' review approvals are the lead's statement; I did not read the records. `pkg-lic` head `f6cdd271` is two commits after the recorded delta approval (CORRECTION, L-B4: `docs/review-records/licensing-delta2-review.md` later approved exactly `f6cdd271`).
4. The category assignment of the four package slices (3 backup, 1 M2b) and the S6 in-progress slice is my ESTIMATE; the first version's per-slice register has no enumerated identity for them.
5. The forecast is a model, not a measurement: the evening shows hours moving by about 4 to 5% and calendar dates not moving at all; the 12-19 Codex return is the biggest single swing (about plus 3 days if Codex stays absent, as in section 12.2).
6. Still no native Windows, Linux server, screen-reader or professional accounting evidence exists (VERIFIED absent).

## Final update (end of day 2026-12-14)

Recorded after the audit text above; the tables above are NOT rewritten. Source: `gh api repos/salem2020s/hasm/pulls/N` and `git log origin/main`.

1. **Final main SHA of the day: `a5952f7c4082c922d1cab8924831bfa9f80760cd`** (merge of #818, 2026-12-14T19:18Z). Open pull requests: none.
2. **Correction of facts above:** the five package branches (CP-8a M2b analysis code, CP-4a purchasing S6 rev6 design and inert logic, CP-9a backup/cutover inert engines, CP-7a licensing N1/N2 and Lows) and LW-M14 (Claude Local package, merged UNWIRED, with Cloud fixes) were CONTAINED in Batch-2 PR #817 (`bdaf9a99`), and Batch-1 (#811, #812, #814, #815, tracking reassignment API, update-ops flake fix, progress audit, S5 owner request) in #816 (`e8f3a807`); the Lows cleanup is #818. Statements above that these were "not yet merged" or "pending" describe the state at the time of writing and are superseded.
3. **Closed unmerged today:** #797 (frozen/discontinued Broker batch F), #804 and #806 (branches preserved; #806 must not merge before the owner's Windows validation); #799: closed (pin folded into #808; REST shows merged flag, merge commit equals #808's: not understood).
4. **Planning:** the strategy documents under `docs/strategy/` (once merged; `docs/strategy/README.md`) supersede the forecast sections of this audit for planning. This update claims nothing about their implementation.
5. Post-merge main CI of the day's merges: NOT VERIFIED by this record.
