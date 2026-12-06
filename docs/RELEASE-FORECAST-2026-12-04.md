# HASM release forecast (2026-12-04)

Status: independent analysis, documentation only. Inputs are of two kinds and each is labelled: **[M]** measured from git and GitHub REST on 2026-12-04 (`main` = `631ddc60`) or counted from the work items of [ROADMAP-RECONCILIATION-2026-12-04.md](ROADMAP-RECONCILIATION-2026-12-04.md); **[J]** an analyst judgement or allowance, stated with its rationale because no measurement exists. Judgement inputs make up most of the beta-to-1.0 additions; this forecast is only as good as those allowances and must be re-run when they can be replaced by measurements (section 8). Milestone definitions in section 2 are **proposals** for the owner and change no approved scope.

## 1. Measured throughput [M]

| Measure | Value | Source |
|---|---|---|
| Merged PRs, 2026-11-29 to 12-04 (6 days; agent cap 3, then 4 from 2026-12-03) | 222 (37.0/day); non-documentation 163 (27.2/day); accounting-track code (3.8/3.13/3.14/3.15 titles and branches) 44 (7.3/day; the classification is approximate, 40-47 depending on how UI adoption PRs are classed) | `pulls?state=all`, merged_at |
| Merged PRs, 2026-11-20 to 11-24 (5 days, cloud team of about nine agents) | 191 (38.2/day); accounting-track 25 (5.0/day) | same |
| Merged PRs by type, last 7 days (227) | UI/frontend 95, documentation 61, backend/accounting/security 54, CI/tooling 12, tests 5 | same |
| Phase 3.13 so far | 55 code PRs and 11 documentation PRs in 14 days (3.9 code PRs/day); 41 merged sub-slices, so 1.34 code PRs per sub-slice | PR titles and branches |
| Plan-slice expansion (code PRs per slice of a written phase plan) | 3.14: 12 PRs for 6 planned slices (2.0); 4.1: 19 for 9, not finished (2.1); 4.3: 21 for 8, not finished (2.6). 3.13: 55 for 7 coarse top-level slices (7.9), the case of a coarse plan | plans vs merged PRs |
| Critical-slice cycle time (first commit to merge, 25 accounting PRs 301-458) | median 1.5 h, p75 2.6 h, max 6.5 h | `pulls/<n>/commits`, merged_at |
| Independent review rounds (review-record files per PR, same sample) | median 2 (range 1-3) | `pulls/<n>/files` |
| Migrations merged | 17 in the last 7 days; 36 in the 8 days before | first-parent add commit per file |
| Backend CI on `main` (whole workflow wall time) | push runs 2026-12-03..04: 60 runs, 54 green, median 20.1 min, p75 23.4, max 34.1 (PostgreSQL in four shards since PR 345, about 10-19 min per shard); 6 runs cancelled (reconciliation R-7) | `actions/workflows/backend.yml/runs` |
| Windows package cycle | package, hosted smoke and upgrade rehearsal made green in about 2 days (2026-11-29/30; PRs 260, 280-288, 329, 333; the rehearsal failed twice before passing) | PRs and workflow runs |
| Owner decision latency | same day (OWNER-S4D-6-ZERO-VALUE, 2026-12-03); 2 days (Phase 3.15 package, 11-29 to 12-01); 7 days (SHORT-CLOSE-READINGS); still open after 13 days (4.3-ACT, CUTOVER-ACT) | owner-decision register |
| Owner-blocked items open today | 7: 4.3-ACT, CUTOVER-ACT, OQ-A, the S4d-6 design OQ-2 group, R5-OD3, R5-OD4, R5-OD5 (plus three defaults due 2026-12-10: F-120, F-122, O-5) | register, RESTART-HANDOFF 2026-12-03 |

The briefing assumed about 50 minutes per PostgreSQL run; the measured whole-workflow median is about 20 minutes. 50 minutes enters only the conservative rate as a reason for it.

## 2. Milestone definitions (PROPOSALS)

| # | Milestone | Exit criteria (proposal) |
|---|---|---|
| 1 | Internal Windows preview package | unsigned package of current `main` (incl. company 0048-0053) built by `windows-test-package`, hosted smoke and hosted upgrade rehearsal green. **Content: only what is Activated today** (general ledger, fiscal calendar, chart, reports, inventory master data, stock documents and posting, stocktakes, parties, pricing, tax configuration, cash and bank account master, attachments, workspace). It contains **no commercial, purchase, sales, cash-voucher, cash-posting or licensing function** (production registers only an inert `purchase_order`; voucher and transfer codes are in no preset). The previous package (2026-11-30, `0a5ddfc7`) is NOT VERIFIED on the owner's VM. |
| 1b | Owner-verified Windows preview | milestone 1 installed by the owner on a clean Windows 11 VM with PostgreSQL 18.6, WIN-001..008 and V-2 recorded as passed |
| 2 | Feature-complete internal alpha | every remaining slice of 3.8C-3.27, 4.1-4.7 and the Revision 4/5 slices merged under the merge gates; traceability has no NOT STARTED row; activation gates may still be closed |
| 3 | Full-scope beta | every activation gate of reconciliation section 6 opened under its recorded condition; signed installer for the three deployment models (4.5), signed updates (4.4), licensing and Trial (4.2); V-2 and V-4 verified; no open owner item |
| 4 | Release Candidate | 5.1 performance on the SRS reference environment; 5.2 with no open Critical/High; V-1..V-9 passed (incl. human AR/EN accounting and editorial sign-off V-5, V-6); every RELEASE1-ACCEPTANCE section B scenario automated or drilled |
| 5 | Official HASM 1.0 | 5.3 acceptance record complete (sections A-J); REL-ACC closed; RC soak with no Critical/High defect; owner acceptance |

## 3. Remaining work (counted, with the unit of each item)

| Track | Items | Unit | Count |
|---|---|---|---|
| Accounting, 3.13 | 11 not started + S4d-6d + S4d3-5k (reconciliation section 5) | PR-sized sub-slice [M] | **13** |
| Accounting, planned phases | 3.14 4 (voucher posting, transfer posting, S5, S6), 3.15 12 (PW-A, S3, S4a, S4, S5-S12), 3.8C 5 (S1-S5), 3.8D 5 (E2a, E2b, E2c, E3, E5) | slice of a written plan [M] | **26** |
| Accounting, unplanned | 3.8C reservations 3, 3.8D remainder 10 (compensation, API/UI, revaluation, conversion), 3.8E 3, 3.16 12 (3.15 analogy), 3.17 8, 3.18 4, 3.19 6, 3.20 5, 3.21 5, 3.22 4, 3.23 6, 3.24 3, 3.25 6, 3.26 6, 3.27 8, 4.2 6 | plan-slice equivalent [J] (analogy with planned phases of the same risk) | **95** |
| Platform | 3.12 3, 4.0 3, 4.1 5 (S4-S8), 4.3 6, 4.5 9 (E2, E4-E11) counted; 4.4 4, 4.6 4, 4.7 4 estimated | plan slice [M] 26 + [J] 12 | **38** |
| UI (4.8) | R4-7e, R4-8; R5-2c, 3a, 3b, 4a, 4b, 5a, 5b, 6a, 6b, 6c, 7; R5-B3, B4, B5, B6; R5-C2, C3, S8; W2-S3, S7, S9 (reconciliation section 7) = 23 counted, plus 3 completion slices [J] | PR-sized slice | **26** |
| Release validation | 5.1 3, 5.2 4, 5.3 3 | [J] | **10** |
| Activation gates | reconciliation section 6 | gate [M] | **11** |

**Critical chain** (reconciliation section 6, recorded prerequisites only): 3.13 13 → 3.14 4 → 3.15 ∥ 3.16 12 → 3.17 8 → 3.23 6 → 3.25 6 = **49 items** (13 sub-slices, 4 planned, 32 unplanned), with four new phase plans on it (3.16, 3.17, 3.23, 3.25).

## 4. Method and estimates

Expansion factors convert each unit to code PRs:
* PR-sized sub-slices: 1.0 / 1.34 / 2.0 (optimistic / expected / conservative). 1.34 is measured [M]; 1.0 and 2.0 are bounds [J].
* Slices of a written plan: 2.0 / 2.1 / 2.6, the minimum, median and maximum of the three measured plan-granularity phases [M].
* Unplanned estimates: 2.0 / 2.6 / 4.0 [J]. These phases have no plan, and 3.13's coarse plan expanded 7.9×, so the expected case takes the highest measured fine-plan factor and the conservative case doubles the optimistic one.

**Alpha** = max(accounting volume, critical chain) + freeze allowance. The UI and platform tracks (38 × 2.1 + 26 × 1.34 ≈ 115 PRs at the measured non-accounting rate of about 20/day [M] ≈ 6 days) are not binding in volume. Their binding inputs are external and fall in the beta allowance.

| Input | Optimistic | Expected | Conservative |
|---|---|---|---|
| Accounting PRs (13, 26, 95 items × factors) | 13 + 52 + 190 = 255 | 17 + 55 + 247 = 319 | 26 + 68 + 380 = 474 |
| Accounting rate (PRs/day) | 7.3 [M] (last 6 days) | 6.0 [J]: 7.3 less about 18% because the remaining slices post real entries and change existing posting paths (3.8D E2a-E2c, S4d-8), which the measured inert slices did not | 4.0 [J]: the lowest measured rate (5.0, 2026-11-20..24) less 20% for the cap of 3 after Revision 5 and slower CI |
| Volume days | 35 | 53 | 118 |
| Chain PRs (13, 4, 32 items × factors) | 85 | 109 | 164 |
| Single-track rate | 3.9 [M] (3.13) | 3.9 [M] | 2.5 [J] |
| Plan and owner cycles (4 on the chain) | 4 × 1 day [M: 3.13, 3.15 plan to first slice] | 4 × 2 days [M: 3.15 plan to owner answer] | 4 × 7 days [M: typical upper owner latency] |
| Chain days | 26 | 36 | 94 |
| CI-gate freeze allowance | 0 [J] | 2 [J] | 7 [J] (no end date recorded; corrective patches touch protected files and need the owner) |
| **Alpha** | **35** | **55** | **125** |

**Beta** = alpha plus 11 activation gates at 1 / 2 / 4 days each, taken serially = **11 / 22 / 44** [J]. The gates are taken serially because each changes production behaviour, several share the composition root, and each needs its own independent accounting or security review and drill. No gate has ever been opened, so no cycle time exists. The 1-4 days per gate is anchored only on the measured review-to-merge time of critical slices (hours) plus a drill. The 4.x platform chain (4.4 → 4.5) and the external inputs (code-signing certificate, Windows VM) are assumed to complete inside this window; if they do not, the beta moves with them.

**RC** = beta + **14 / 28 / 60** days [J]. There is no precedent. 5.1 needs a reference environment (8 vCPU, 32 GB, 500 GB SSD) and reference data (100,000 invoices, 500,000 entries) that do not exist; only harness stage 1 exists. 5.2 has no phase-level precedent. V-5 and V-6 need a human Arabic-fluent accountant who is not engaged. The allowance covers one run-and-fix cycle for each, partly in parallel.

**1.0** = RC + **7 / 14 / 30** days [J]: soak, the 5.3 record and owner acceptance.

**Windows preview:**
* Milestone 1 (package of current `main`, hosted smoke and rehearsal green): **1 / 2 / 5** days. The expected 2 days is the measured 2026-11-29/30 cycle [M]. The optimistic case assumes the rebuild passes first time [J]. The conservative case allows one defect round, since migrations 0048-0053 have not been through the rehearsal and the last rehearsal failed twice before passing [J].
* Milestone 1b adds owner VM time of 2 / 7 / 21 days [J]. The owner latencies of 0-7 days are measured, but there is no measurement for a VM install. The 2026-11-30 package is still unverified on the VM four days later.

## 5. Forecast (calendar days from 2026-12-04)

| Milestone | Optimistic | Expected | Conservative |
|---|---|---|---|
| 1 Internal Windows preview package (no commercial, purchase, sales, cash-posting or licensing function) | 1 d (2026-12-05) | 2 d (2026-12-06) | 5 d (2026-12-09) |
| 1b Owner-verified Windows preview | 3 d (2026-12-07) | 9 d (2026-12-13) | 26 d (2026-12-30) |
| 2 Feature-complete internal alpha | 35 d (2027-01-08) | 55 d (2027-01-28) | 125 d (2027-04-08) |
| 3 Full-scope beta | 46 d (2027-01-19) | 77 d (2027-02-19) | 169 d (2027-05-22) |
| 4 Release Candidate | 60 d (2027-02-02) | 105 d (2027-03-19) | 229 d (2027-07-21) |
| 5 Official HASM 1.0 | 67 d (2027-02-09) | 119 d (2027-04-02) | 259 d (2027-08-20) |

Of the expected 119 days to 1.0, 55 (alpha) combine measured throughput with judged inputs (the 6.0 expected rate, and 95 unplanned items estimated by analogy with a judged 2.6 expansion factor), and 64 are judgement allowances (beta, RC and 1.0 additions); none of the milestone dates is a purely measured figure.

## 6. Assumptions

* **Agent concurrency:** 3 including the lead, permanent (superseded by D-466, owner 2026-12-06; the earlier temporary 4 has ended; originally OWNER-2026-12-03-TEMPORARY-AGENT-CAP). The measured rates were taken under 3 and 4. The conservative rate assumes 3.
* **CI:** about 20 min per Backend run on `main` (measured). Merges are serialised, because each merge invalidates other heads, and docs-only merges also trigger full runs on `main`.
* **CI-gate hardening freeze:** in effect per the briefing. It is modelled only as the 0 / 2 / 7 day allowance.
* **Independent review:** a median of 2 review records per critical PR (measured). Reviews are never dropped; Sonnet by default, Opus for complex accounting and security reviews (D-466).
* **Accounting verification:** activation requires an independent accounting review (D-214, S4d-8). Human sign-off (V-5, V-6) is not available today.
* **Installer:** E2 and E4-E11 not started. Signed packages need a code-signing certificate; no procurement is recorded.
* **Security and performance testing:** no phase-level precedent (judgement allowances).
* **Owner decision latency:** 0-7 days typical, more than 13 days for two items; seven items are open.
* **Dependencies:** as recorded in `tools/roadmap/phases.js`; no prerequisite is bypassed.

## 7. Key risks and missing evidence (each widens the range)

1. **Unplanned Critical phases:** 95 of the 134 accounting items are analogy estimates (3.16, 3.17, 3.19-3.27, 4.2). This is the largest driver of the conservative case.
2. **No activation has ever been exercised:** 0 of 11 gates are open. The first activation (S4d-8) depends on a Pending-document recovery path that is not yet designed (D-351).
3. **Measured rates come from inert, pre-designed slices.** Slices that post real entries, or change existing posting paths, will need more review rounds.
4. **External inputs without dates:** Windows VM verification (owner), code-signing certificate, the reference performance environment, and a human bilingual accounting reviewer.
5. **Owner-blocked items:** 3.27 (R5-OD3..OD5), OQ-A, the S4d-6 design OQ-2 and the restore activations can stall the near-critical paths.
6. **CI process:** the gate-integrity findings and the freeze, the six cancelled push runs on `main` (R-7), the serialised merge treadmill, and main failures that suspend merging. None is modelled beyond the allowances.

## 8. Evaluation of the earlier estimate ("2 to 4 months") and when to re-forecast

On counted work and measured rates, 60-120 days matches the **optimistic-to-expected** range for HASM 1.0 (67 / 119 days); it is not a safe commitment. The conservative case is about 8.5 months (259 days).

The estimate also conflates milestones:
* a package-level Windows preview is days away, but it contains none of the commercial functions;
* a feature-complete alpha is about two months away in the expected case.

Quote it as "1.0 expected early April 2027, range February to August 2027". Re-forecast when any of these happens:
* the first activation gate (S4d-8) opens, which replaces the per-gate allowance with a measurement;
* 3.16, 3.17, 3.23 and 3.25 have plans, which turns 32 critical-chain estimates into counted slices;
* the performance environment exists.
