# HASM release forecast (2026-12-04)

Status: independent analysis, documentation only. Every number below traces to a counted work item in [ROADMAP-RECONCILIATION-2026-12-04.md](ROADMAP-RECONCILIATION-2026-12-04.md) or to a rate measured from git and GitHub REST on 2026-12-04 (`main` = `631ddc60`). Where evidence is missing, the gap is named and the range is widened instead of guessed. Milestone definitions in section 2 are **proposals** for the owner; they change no approved scope. The earlier statement "2 to 4 months" was not derived from counted work and is evaluated in section 6.

## 1. Measured throughput (evidence)

| Measure | Value | Source |
|---|---|---|
| Merged PRs, 2026-11-29 to 12-04 (6 days, agent cap 3, then 4 from 2026-12-03) | 222 (37.0/day); non-documentation 163 (27.2/day); accounting-track code (3.8/3.13/3.14/3.15) 44 (7.3/day) | `pulls?state=all`, merged_at, branch and title classes |
| Merged PRs, 2026-11-20 to 11-24 (5 days, cloud team of about nine agents) | 191 (38.2/day); accounting-track 25 (5.0/day) | same |
| Merged PRs by type, last 7 days (227) | UI/frontend 95, documentation 61, backend/accounting/security 54, CI/tooling 12, tests 5 | same |
| Phase 3.13 so far | 55 code PRs and 11 documentation PRs in 14 days (3.9 code PRs/day), still not activated | PR titles and branches |
| Plan-slice expansion (code PRs merged per planned slice) | 4.1: 19 PRs for 9 planned slices, not finished (2.1); 4.3: 21 for 8 (2.6); 3.14: 12 for 6 (2.0); 3.13: 55 for 7 top-level slices (7.9) | plans vs merged PRs |
| Critical-slice cycle time (first commit to merge, 25 accounting PRs 301-458) | median 1.5 h, p75 2.6 h, max 6.5 h | `pulls/<n>/commits`, merged_at |
| Independent review rounds (review-record files per PR, same sample) | median 2 (range 1-3) | `pulls/<n>/files` |
| Migrations merged | 17 in the last 7 days; 36 in the 8 days before | first-parent add commit per migration file |
| Backend CI (PostgreSQL, four shards) | push runs 2026-12-03..04: 47 green, median 20.6 min, p75 23.4, max 34.1; PR runs median 18.4 min; 19 of 47 PR runs cancelled (superseded heads) | `actions/workflows/backend.yml/runs`, job timings |
| Owner decision latency | same day (OWNER-S4D-6-ZERO-VALUE, 2026-12-03); 7 days (SHORT-CLOSE-READINGS, 11-24 to 12-01); still open after 13 days (4.3-ACT, CUTOVER-ACT since 11-21) | owner-decision register |
| Owner-blocked items open today | 4.3-ACT, CUTOVER-ACT, OQ-A, OQ-2 group, R5-OD3, R5-OD4, R5-OD5 (7) plus three defaults due 2026-12-10 (F-120, F-122, O-5) | register, RESTART-HANDOFF 2026-12-03 |

Note on CI: the briefing assumed about 50 minutes per PostgreSQL run; the measured value since the four-shard split (PR 345) is about 20 minutes. The 50-minute figure is used only in the conservative case (if sharding is reverted or runners degrade).

## 2. Milestone definitions (PROPOSALS)

| # | Milestone | Entry criteria (proposal) | Exit criteria (proposal) |
|---|---|---|---|
| 1 | Internal testable Windows preview | current `main` green | unsigned package of current `main` (incl. company 0048-0053) built by `windows-test-package`, hosted smoke and upgrade rehearsal green, installed by the owner on a clean Windows 11 VM (WIN-001..008); scope = what is Activated today (GL, inventory, parties, pricing, taxes configuration, cash drafts, workspace) |
| 2 | Feature-complete internal alpha | 1 | every remaining slice of 3.8C-3.27, 4.1-4.7 and the Revision 4/5 slices merged under the merge gates; traceability has no NOT STARTED row; activation gates may still be closed |
| 3 | Full-scope beta | 2 | every activation gate of the reconciliation section 6 opened under its recorded condition; signed installer for the three deployment models (4.5), signed updates (4.4), licensing and Trial (4.2); V-2 and V-4 verified; no open owner item |
| 4 | Release Candidate | 3 | 5.1 performance on the SRS reference environment; 5.2 with no open Critical/High; V-1..V-9 passed (incl. human AR/EN accounting and editorial sign-off V-5, V-6); every RELEASE1-ACCEPTANCE section B scenario automated or drilled |
| 5 | Official HASM 1.0 | 4 | 5.3 acceptance record complete (sections A-J); REL-ACC closed; RC soak with no Critical/High defect; owner acceptance |

## 3. Remaining work (counted)

Units are **plan slices** (the granularity of the phase plans). 42 of the 137 accounting-track slices are counted from existing plans (3.13 15, 3.14 5, 3.15 12, 3.8C 5, 3.8D executor 5); the other 95 are analogy estimates for phases without a plan (marked est.).

| Track | Phases and slices | Slices |
|---|---|---|
| Accounting and inventory (serialised on review and one migration slot, D-354) | 3.8C 8 (5 + reservations 3 est.), 3.8D 15 (5 + 10 est.), 3.8E 3 est., 3.13 15, 3.14 5, 3.15 12, 3.16 12 est. (3.15 analogy), 3.17 8 est., 3.18 4 est., 3.19 6 est., 3.20 5 est., 3.21 5 est., 3.22 4 est., 3.23 6 est., 3.24 3 est., 3.25 6 est., 3.26 6 est., 3.27 8 est., 4.2 6 est. | **137** |
| Platform and UI (parallel) | 3.12 3, 4.0 3, 4.1 5, 4.3 6, 4.4 4 est., 4.5 9, 4.6 4 est., 4.7 4 est., 4.8 20 (Revision 4/5 and W remainder, counted in reconciliation section 7, plus 3 est.) | **58** |
| Release validation | 5.1 3, 5.2 4, 5.3 3 (est.) | **10** |
| Activation gates | reconciliation section 6 | **11 gates** |

Serial critical chain (3.13 15 → 3.14 3 → 3.15/3.16 12 → 3.17 8 → 3.19 6 → 3.20 5) = **49 slices**, plus six new-phase plan/owner cycles.

## 4. Method and estimates

* **Alpha** = max(accounting-track volume, critical chain) + CI-freeze allowance. Volume = 137 slices × expansion ÷ accounting-track rate. Critical chain = 49 × expansion ÷ single-track rate (3.13 measured 3.9/day) + 6 plan/owner cycles. The platform track (58 × 2.35 ≈ 136 PRs at the non-accounting rate of about 20/day ≈ 7 days) is not binding, except for external inputs (certificate, VM).
  * Optimistic: expansion 2.0 (lowest measured), rate 7.3/day (measured): 274 PRs → 38 days; chain 98 ÷ 5.0 + 6 × 1 = 26 days; freeze 0 → **38 days**.
  * Expected: expansion 2.35 (median of the four measured), rate 6.0/day (measured 7.3 discounted for phases that post real entries and need more review rounds than the inert slices measured): 322 PRs → 54 days; chain 115 ÷ 3.9 + 6 × 1.5 = 39 days; freeze 2 → **56 days**.
  * Conservative: expansion 4.0 (between the 2.6 and the 7.9 of 3.13), rate 4.0/day (agent cap 3, PostgreSQL CI back at 50 min, more review rounds): 548 PRs → 137 days; chain 196 ÷ 2.5 + 6 × 5 = 108 days; freeze 7 → **144 days**.
* **Beta** = alpha + activation and platform completion: 11 gates with independent accounting and security reviews and drills, 4.5 E4-E11, V-2, V-4. No gate has ever been opened, so **no measured cycle time exists**; the allowance is 10 / 21 / 45 days (about 1, 2 and 4 days per gate, partly in parallel, plus the code-signing certificate and Windows VM, which are owner inputs with no recorded date).
* **RC** = beta + 14 / 28 / 60 days: 5.1 needs the reference environment (8 vCPU, 32 GB, 500 GB SSD) and reference data (100,000 invoices, 500,000 entries); neither exists and no measurement exists (harness stage 1 only). 5.2 has no measured precedent. V-5/V-6 need a human Arabic-fluent accountant; none is engaged.
* **1.0** = RC + 7 / 14 / 30 days: soak, 5.3 record, owner acceptance.
* **Windows preview**: package plus hosted smoke took two days on 2026-11-29/30 (PRs 260, 280-288, 329, 333). Rebuild on current `main` and rerun: 1 day; owner VM run and one fix round: 4 days; a migration or installer defect found on the VM: 14 days.

## 5. Forecast (calendar days from 2026-12-04)

| Milestone | Optimistic | Expected | Conservative |
|---|---|---|---|
| 1 Internal testable Windows preview | 1 d (2026-12-05) | 4 d (2026-12-08) | 14 d (2026-12-18) |
| 2 Feature-complete internal alpha | 38 d (2027-01-11) | 56 d (2027-01-29) | 144 d (2027-04-27) |
| 3 Full-scope beta | 48 d (2027-01-21) | 77 d (2027-02-19) | 189 d (2027-06-11) |
| 4 Release Candidate | 62 d (2027-02-04) | 105 d (2027-03-19) | 249 d (2027-08-10) |
| 5 Official HASM 1.0 | 69 d (2027-02-11) | 119 d (2027-04-02) | 279 d (2027-09-09) |

## 6. Assumptions

* **Agent concurrency:** 4 including the lead until Revision 5 is complete, then 3 (CLAUDE.md, OWNER-2026-12-03-TEMPORARY-AGENT-CAP). The measured rates were taken under 3 and 4; the conservative case assumes 3 throughout.
* **CI:** PostgreSQL about 20 min (measured); 50 min in the conservative case. Merges are serialised (each merge invalidates other heads); docs-only merges trigger full main runs.
* **CI-gate hardening freeze (in effect per the briefing):** its corrective patches touch protected files and need the owner; modelled as 0 / 2 / 7 days of reduced merging. No end date is recorded.
* **Independent review:** median 2 review records per critical PR (measured); Opus reviews for accounting and security; never dropped.
* **Accounting verification:** activation requires independent accounting review (D-214, S4d-8); human sign-off (V-5, V-6) is not available today.
* **Installer readiness:** E4-E11 not started; a code-signing certificate is required for signed packages (4.4/4.5) and no procurement is recorded.
* **Security and performance testing:** no phase-level precedent; ranges are allowances, not measurements.
* **Owner decision latency:** 0-7 days typical, more than 13 days for two items; seven items open today.
* **Dependencies:** as in `tools/roadmap/phases.js`; no prerequisite is bypassed.

## 7. Key risks and where evidence is missing (each widens the range)

1. **Expansion of unplanned Critical phases** (3.16, 3.17, 3.19, 3.20, 3.27, 4.2): 95 of 137 accounting slices are analogy estimates; 3.13 expanded 7.9× against its plan. This is the largest driver of the conservative case.
2. **Activation has never been exercised**: 0 of 11 gates opened; the first activation (S4d-8) depends on a Pending-document recovery path that is not yet designed (D-351).
3. **Measured rates come from inert, pre-designed slices**: slices that post real entries, change existing posting paths (3.8D E2a-E2c) or touch the same tables will need more review rounds.
4. **External inputs without dates**: Windows 11 VM verification (owner), code-signing certificate, reference performance environment, human bilingual accounting reviewer.
5. **Owner-blocked items** (3.27 package, OQ-A, OQ-2, restore activation) can stall the critical path; 3.27 cannot start without R5-OD3..OD5.
6. **CI and process**: the gate-integrity findings and the freeze, the serialised merge treadmill, and post-merge main failures (which suspend merging) are not modelled beyond the allowances above.

## 8. Evaluation of the earlier estimate ("2 to 4 months")

On counted work and measured rates, 60-120 days matches the **optimistic-to-expected** range for HASM 1.0 (69 / 119 days), not a safe commitment: the conservative case is about 9 months (279 days). It also conflates milestones: an internal Windows preview is days away, while a feature-complete alpha is about two months away in the expected case. The estimate should be quoted as "1.0 expected about April 2027, range February to September 2027", and re-forecast after the first activation gate (S4d-8) and after 3.16 and 3.17 have plans, which convert the largest estimated block into counted slices.
