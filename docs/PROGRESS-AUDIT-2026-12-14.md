# HASM progress audit 2026-12-14 (source-verified, whole project, forward-looking)

Assessment date: 2026-12-14 (read between about 14:30Z and 15:30Z). Basis: `origin/main` = `8a7f53734e8031c3ac703febfb45516ff307f066` (merge of PR #810, 2026-12-14 15:44 +01:00). Comparable earlier reports: `docs/ROADMAP-RECONCILIATION-2026-12-13.md` (main `152851e2`, section 17 is the slice baseline T = 350), `docs/PROGRESS-REPORT-2026-12-11.md` (phase level), `docs/RELEASE-FORECAST-2026-12-04.md` (milestone forecast). Documentation only: no code, test, workflow or protected file is changed by this report.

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
| Production readiness (7 gates of `docs/RELEASE1-ACCEPTANCE.md`) | 0 of 7 | 0 of 7 | 0 of 7 |

Phases (55 baseline): 24 complete and live; 29 incomplete coding phases; 4.8 localization/UX (UI track, not slice-counted); 5.3 acceptance (not started, not coding). No phase changed class since Dec 13 (VERIFIED: 24 / 29 / 2).

What changed in the last 24 hours (VERIFIED from the merge list, section 9): 12 PRs merged to main on Dec 14 (#775 Codex Wave 3 UI, #798 Batch E, #800, #801, #802 LW-M12, #803, #805, #807, #808 UI F-1..F-6, #809, #810, #813). Slice credit: merged +4 (3.20, 3.21, 3.26 gained their HTTP APIs, fail-closed), wired-class changes +2 (3.8C S3b expiry correction route, 4.1 S5a security notice reads), and +16 slices completed but waiting in open PRs (LW-M6 #811, LW-M13 #815, NC-S7 #812, plus LW-M12 installer on a branch). The audit rule "delivered is not integrated" matters here: the Local worker delivered about 20 slice credits in about 24 hours, Cloud merged 4.

Biggest facts for planning:

1. The binding constraint is integration, not coding. Four Local/Cloud deliveries (#811, #812, #814, #815) are open, every one raises the same PostgreSQL registry line in `backend.yml` (3397 to 3428, 3398, 3426) so they conflict pairwise; #811 is already `dirty` and has a failed merge gate on its head; main's own push CI (Backend) for `8a7f5373` has been queued 27 minutes at the time of reading. VERIFIED (REST).
2. 58 slices (16.6%) wait on an owner decision or an owner-arranged professional/evidence item; 36 (10.3%) wait on a technical predecessor. The remaining free coding is 39 slices plus 9 newly identified (LW-M14) plus about 34 UI units. See sections 3, 6, 11.
3. Nothing is releasable: no accounting posting is enabled (D-214), licensing activation is blocked (D-569), no native Windows installer run is recorded (V-2), no professional accounting validation exists (V-13).
4. Realistic calendar (section 12, ESTIMATE): Internal Alpha about 2027-01-15, Customer Beta about 2027-02-02, Production 1.0 about 2027-03-16; optimistic 2026-12-29 / 2027-01-06 / 2027-01-27; conservative 2027-03-19 / 2027-05-01 / 2027-07-30. That is about 2.5 weeks earlier than the Dec 4 expected case for 1.0 (2027-04-02), mainly because of delivered work; the conservative end barely moved.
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
| `claude/lw-m12-installer` | `2521a5fe` | installer executors split out of #802; protected exemption patch awaits the owner's exact hash `fb900110...86e` (register OWNER-2026-12-14-INSTALLER-EXEMPTION-PATCH) |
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
- UI units (4.8 and screens for backend features) are a separate ESTIMATE denominator of 46 units, 12 to 14 delivered (section 7.2); never added to T.
- SRS requirement view (independent check, STALE, last edited 2026-12-11, `docs/RELEASE1-TRACEABILITY.md`, 116 rows): 21 MERGED, 36 PARTIAL, 52 NOT STARTED, 4 not mandatory, 3 constraint (VERIFIED counts of that file). Its "NOT STARTED" rows are overstated after Dec 11 delivery (for example row 2.6 deployment models is still listed NOT STARTED although E1 to E4 exist); UNVERIFIED current values. I use it only as a coarse cross-check: about 19 percent of mandatory requirement rows were fully merged on Dec 11 versus 58 percent of slices now merged, because slices are inert-first: requirement rows count only live capability.
- Not counted anywhere above (no slice was credited): tooling and process PRs (console, broker, local PG runner, CI serialization), docs, review records, the D-596 access-policy hardening (CT-2), the CT-4 Lows. They are real work, but they would inflate slice progress.

## 4. Dashboard

### 4.1 Counts and percentages (VERIFIED where marked; the slice split is explained in section 3)

| Level | Total | Complete | Partial / in progress | Unstarted | Basis |
|---|---|---|---|---|---|
| Phases (55) | 55 | 24 (43.6%), live, nothing released | 26 (47.3%) partial on the merged basis (Dec 13 definition); 4.8 included | 3 (5.5%): 3.25, 4.7, 5.3 have no merged code (3.25 has a complete designer backend in open PR #811) | VERIFIED vs `tools/roadmap/phases.js` and slice table; unchanged vs Dec 13 (24 / 26 / 3 with 2 "nearly done": 3.8C 82%, 4.0 90%) |
| Phases, including unmerged complete work | 55 | 24 | 28 | 2 (4.7, 5.3) | ESTIMATE-free arithmetic on the table of section 5: implementation of 3.25 becomes 57% |
| Lettered sub-phases (within the 55) | 12 (+ earlier lettered, all complete) | 9 | 3 | 0 | VERIFIED |
| Slices (T = 350, 29 phases) | 350 | 44 live (12.6%) + 158 merged but wired-gated or inert (45.1%) = 202 merged (57.7%) | 16 complete in open PRs/branches (4.6%); 0 visible in progress | 132 (37.7%): 39 startable now, 36 technically blocked, 57 owner/evidence blocked | section 5 table; split of the 15 unverified phases is ESTIMATE |
| Slices incl. NEW coverage | 359 | 202 | 16 | 141 | 9 NEW slices from the LW-M14 audit |
| UI units (not in T) | 46 | about 12 to 14 delivered | 0 in an open PR | about 32 to 34 | ESTIMATE (section 7.2) |

Note: a "partial slice" does not exist in this register (slices are the atomic plan items); the two slices the audit tool labels PARTIAL (3.14 S6 completeness pass, 4.1 S8) are counted as remaining (category 6).

### 4.2 The five indicators (definitions and current values)

| Indicator | Definition | Now | Label |
|---|---|---|---|
| Implementation | slices with complete code on main or in a complete, independently reviewed open PR/delivered branch (cat 1+2+3+4) | 218/350 = 62.3% | VERIFIED counts, ESTIMATE split for 15 phases |
| Integration | slices on main (cat 1+2+3) | 202/350 = 57.7% | as above |
| Operational | slices that are live by default in the production composition (cat 1) | 44/350 = 12.6% (identical to the Dec 13 "Live" count: the new wiring is fail-closed) | VERIFIED vs Dec 13 recount |
| Validation | (a) hosted CI green and independent review on the head that merged: all merged slices 202/350 = 57.7% (the registry shows 3402 PostgreSQL tests; Backend runs are required checks); (b) real-backend E2E coverage: 17 spec files, covers about the live set: about 13% (ESTIMATE); (c) native Windows/Tauri 0%; (d) professional accounting 0% (V-13), screen reader 0% (V-3) | (a) 57.7%, (b) about 13%, (c) 0%, (d) 0% | (a) VERIFIED rule, (b) ESTIMATE, (c)(d) VERIFIED absent |
| Production readiness | gates of `docs/RELEASE1-ACCEPTANCE.md` (7 gates in the Dec 13 report) met on the exact release head | 0 of 7 = 0% | VERIFIED |

### 4.3 Projected figure (separate; assumes every active work item lands as delivered)

"Active" = open PRs #811, #812, #815 (and #814, which carries no slices) plus LW-M14 only AFTER delivery (not assumed). Not assumed: #806, #797 (tooling), the installer branch (needs the owner's exact hash and a Windows run), anything blocked by an owner decision.

| Indicator | Now | Projected | Reasoning |
|---|---|---|---|
| Implementation | 62.3% | 62.3% | the 16 slices in those PRs are already counted |
| Integration | 57.7% | 62.3% (218/350) | +16 merged; 3.27 M-B template endpoint and the M-D/M-E/M-F routes land unwired (cat 3) |
| Wired | 36.0% | about 41% (about 144/350) | +4 designer routes, +2 to 3 report engines, valuation, statement, cheque report, clearing report, NC alert source, e2e-017 (ESTIMATE: counts depend on which LW-M6 routes are wired in Program.cs at integration; LW-M13's own PR wires only M-A, M-B, M-C) |
| Operational | 12.6% | 13 to 15% | wired routes answer only to permission codes that no preset holds (VERIFIED for LW-M12 routes in #802: "none in any preset"); only read-only reports whose view permission already sits in a preset become live (UNVERIFIED which) |
| Validation (a) | 57.7% | 62.3% | same rule on three more merges; the 29 new LW-M13 PostgreSQL facts have never run green (Local reported 18 passed, 11 failed before fixes; not re-evidenced): until `cloud-validate.sh` or hosted CI passes they are NOT validated |
| Readiness | 0 of 7 | 0 of 7 | no gate moves |

## 5. Phase-by-phase table (every roadmap phase)

### 5.1 Status counts per phase (slices; categories of section 3.1; hours = open slices of cat 6 to 8 at 2.5 / 4.6 / 10.4 h each + cat 4 integration at 1.0 / 1.8 / 3.5 h + 40 percent of cat 3 slices wired at 0.8 / 1.5 / 3.0 h; ESTIMATE; excludes UI, NEW, validation, platform, release buckets of section 11)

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
| 4.8 | UI/UX | localization and UX completion | spec v1.0, Revision 4/5, W1-W4, Wave 1-3, F-1..F-6, NC inbox | see section 7.2 | Codex usage until 2026-12-19; V-3, V-5/V-6 human sign-offs | `docs/UI-UX-MODERNIZATION-BATCH.md`, `docs/QA/design-fidelity-audit/RM-8-READY-2026-12-14.md` |
| 5.3 | Release | final validation and acceptance | none | all | all phases; V-10..V-13; owner acceptance reserved | `docs/RELEASE1-ACCEPTANCE.md` |

NEW (not in T): 9 LW-M14 slices, category 6 (startable now: package approved, launch pending owner), spread over 3.23 (2), 3.26 (2), 3.17 (1), 3.20 (1), 3.8C/3.8E (1), 3.13 (1: document flow) and numbering register (1); estimated 22 / 41 / 94 agent-h of content (9 x 2.5 / 4.6 / 10.4, the Dec 13 per-slice rates; Local's own pace is lower, see section 9.3). Source: `docs/local-worker/LW-M14-PACKAGE.md` on `origin/claude/lw-m14-launch`.
