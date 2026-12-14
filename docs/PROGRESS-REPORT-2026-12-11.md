# HASM Release 1 progress report, 2026-12-11 (canonical; rewritten from verified GitHub state)

Evidence base (all read 2026-12-11, `git fetch` plus `gh api` REST only): `origin/main` = `e3b7629071cdaed8d6f5cb4f7e21a1df79f265c9` (PR 747); no open PR; remote branch heads (batch/5-migration-free `0216869f`, batch/6-local `3c1dacd6`, codex/ui-modernization-followups `b3d0d7d7`, feature heads in `docs/MIGRATION-AUTHORIZATION-INDEX-2026-12-11.md`); review records under `docs/review-records/` and `origin/docs/review-*`; hosted push checks of main heads `25f5b2c5`, `e5972f9d`, `e3b76290`: 19 success, 14 skipped, 0 failed, 0 pending each (REST `commits/<sha>/check-runs`). Denominator: the FIXED 55 phases of `docs/ROADMAP-BASELINE-55.md` (never changed). Reporting rules: `docs/PROGRESS-REPORTING-PROCEDURE.md`; daily series: `docs/PROGRESS-HISTORY.md`. Anything not evidenced is NOT VERIFIED or NOT MEASURED.

## 0. Headline (end of 2026-12-11, main e3b76290)
| Class (each phase counted once, highest maturity) | Start of day | End of day |
|---|---|---|
| Fully implemented AND activated | 24 | 24 |
| Partially implemented / partly activated | 9 | 10 (5.2 added: hardening merged, review open) |
| Code-complete-so-far but INACTIVE (merged to main, gates off) | 12 | 16 (3.16, 3.17, 4.2, 4.6 added) |
| Reviewed but unmerged (branch only) | 6 | 2 (3.26 draft SQL, 3.27 M1) |
| Blocked (an owner/evidence decision is missing and no code exists) | 1 (3.27) | 0 |
| Unstarted | 3 | 3 (3.25, 4.7, 5.3) |
| Total | 55 | 55 |
Reading: phase-level "fully activated" did not move (24/55 = 43.6%, unchanged since 2026-11-20) because activation is gated by owner/accounting decisions and by D-214, D-569 and R-01; the day moved 4 phases from branch to main (inert) and unblocked 3.27. "Merged" is never "activated". Classification is the lead's reading of the evidence above (same method as the baseline); 5.2 partial is a judgement call (security fixes SA-01/02/03/06..12 are live code, independent security review and 5.3 evidence are open).

## 1. Per-phase table (55 phases)
Columns: start-of-day class (S) / current class (C) as F = fully activated, P = partial, MI = merged inactive, RU = reviewed unmerged, B = blocked, U = unstarted. "Impl %" is an ESTIMATE: merged slices over planned slices, counts not effort-weighted; denominators from phase plans and `docs/ROADMAP-AUDIT-3.16-3.27-2026-12-10.md` section 4 (3.18 to 3.27 denominators are analogy estimates in that audit); numerators are the lead's reading, NOT re-counted PR by PR (NOT RE-MEASURED). 100 means all planned slices merged and activated.

### 1a. Earlier complete phases (13; merged 2026-11-08 to 2026-11-15, see ROADMAP "Delivered")
3.1A, 3.1B, 3.1C, 3.1D, 3.2A, 3.2B, 3.2C, 3.2D, 3.3, 3.4, 3.4B, 3.5, 3.6: S=F, C=F, 100%, activated, no blockers, no next steps (residual inventory wiring lives in 3.7/3.8).

### 1b. The 42 roadmap phases
| Phase | S | C | Done (merged unless noted) | Remaining | Impl % (est.) | Activation | Blockers | Next |
|---|---|---|---|---|---|---|---|---|
| 3.7A-D | F | F | all four (PRs 31, 33, 35, 37) | none | 100 | activated | none | none |
| 3.8A | F | F | PR 40 | none | 100 | activated | none | none |
| 3.8B | F | F | PRs 42, 43, 45 | none | 100 | activated | none | none |
| 3.8C lots/serials/reservations | MI | MI | S1a PR 515, S1b 0054 PR 543, S5 API PR 627 and others | S3c, reservations, activation | ~50 | inactive | none external | next 3.8C slice per plan |
| 3.8D recalculation/revaluation | MI | MI | PR 48 0036, E1/E1b, T2 A1-A3, E3 plan executor (PR 746, inert) | E2a, E4, E5, revaluation | ~50 | inactive; replay/revaluation closed by code gates | revaluation contract owner items (3.8D-Q1..Q5) | E4/E5 after owner contract |
| 3.8E inventory reports | P | P | RR-1 movement report (PRs 356, 368, 384), subtotals (PR 740), D1 contract fix (PR 744) | valuation, cost-of-sales statement | ~60 | movement report activated | depends on 3.8D | valuation report |
| 3.9A | F | F | PR 46 | none | 100 | activated | none | none |
| 3.9B | F | F | PR 56 | none | 100 | activated | none | none |
| 3.9C | F | F | PRs 63, 64 | none | 100 | activated | none | none |
| 3.10 tax engine | F | F | PR 54 | document wiring is 3.13 S4d-7 | 100 | activated | none | none |
| 3.11 pricing | F | F | PRs 58, 65, 68, 69, 75 | margin control moved to 3.13 S5b | 100 | activated | none | none |
| 3.12 attachments/keys | P | P | PRs 57, 66, Phase R 131, 139 | quota/malware/retention (0072), purge enablement | ~70 | partly activated; purge disabled | 0072 rev8 SQL not authorized (Q3 scanner-OFF behaviour, Q-6); D-109 retention periods | branch `feature/3.12-remainder-local` @d1108298 awaits owner SQL decision |
| 3.13 commercial framework (+ sub-track 3.13-NC) | P | P | ~45 code sub-slices, 55+ code PRs; 1 activated (PR 200); S4d-8 R1 (PR 737), R2 (PR 740) | ~26-32 (O2, S4d-8 R3-R7, 5k, S5b, presets); NC S1-S3 reviewed unmerged on batch/5; NC S4-S7 and UI open | ~55-60 | mostly inactive | OQ-A (5k), ODP items, R-01; NC UI needs Codex | batch 5 review/merge; NC contract for Codex; S4d-8 R3+ |
| 3.14 cash and bank | P | P | S1, presets, S2a, S3a, S4 screens, S5, S2b (PR 662), S3b (PR 702), PA-2 (PR 732), PA-5 (PR 736), PA-7 0046 (PR 745) | PA-1, PA-3, PA-4, PA-8, S6, activation | ~55 | accounts activated; vouchers/transfers inactive; posting closed by D-214 | D-214, tier semantics of PR 736, PA-2 overdraft | PA-3 draft, activation after owner |
| 3.15 purchasing | MI | MI | S1 (company 0046 old numbering PR 301), S2, S3, S3f, S4a, S5 receipt valuation 0067 (PR 745); S6-S10 reviewed (approve, Opus) on batch/6-local | S11 UI, S12, activation, S6 clearing register migration (not built) | ~35 merged; ~65 incl. reviewed unmerged | inactive (codes in no preset) | S6/S7-1 decided (D-571), engine-cost gates, D-336 statutory gate | batch 6 PR and merge |
| 3.16 sales | RU | MI | S1 sales foundation 0068 and sales service code (PR 745) | S2-S5, B2-B7 (about 10) | ~20 | inactive; no sales type registered, permissions in no preset | Q-S11/S13/S14, P-TERMS Q-PT-1..5 | next sales slices on top of main |
| 3.17 receivables/payables | RU | MI | R1/R2 open items, ageing, party statement; R3 due-date seal 0069 and allocation records 0070 (PR 745) | R3 posting, R4-R6, Block B (about 9-11) | ~25 | inactive; no posting | Q-R3-9..13, D-214 for voucher paths | R4+ after 3.16 |
| 3.18 FX differences | MI | MI | pure arithmetic and central rate validator (PR 740) | policy slices c-f, posting, revaluation (about 5-7) | ~15 | inactive | Q-FX-1..3, IAS 21 policy, R-01 | design per Q-FX |
| 3.19 cheques | MI | MI | state machine (PR 740), register 0071 (PR 745) | entries/posting, policy activation (about 5-7) | ~25 | inactive; policy cannot be enabled | R-01/D-550 evidence, Q-CHQ-1..5 | posting slices after 3.17 |
| 3.20 bank reconciliation | MI | MI | pure matching logic (PR 740); 0074 rev5 reviewed, branch only | adapters (XLSX/MT940/CAMT), service, UI | ~15 merged (~30 incl. branch) | inactive | 0074 rev5 SQL not authorized; B-Q1, B-Q2 | 3.20(c) adapters; integrate 0072-0075 after authorization |
| 3.21 recurring | MI | MI | pure logic (PR 740); 0073 authorized, branch only | scheduler service, templates | ~15 | inactive | 0073 cannot integrate before 0072 | after 0072 |
| 3.22 inter-branch | MI | MI | pure settlement logic (PR 740) | mapping, posting, migration | ~20 | inactive | clearing mapping, approval rule (owner package) | slice (a)/(b) follow-ups |
| 3.23 operational reports | MI | MI | branch, cost-centre, tax report engines (PR 740) | remaining reports (after 3.17), UI | ~25 | inactive | depends on 3.17 | after 3.17 R-slices |
| 3.24 multi-company reports | MI | MI | same-currency aggregation engine (PR 740) | mixed-currency policy, UI | ~25 | inactive | depends on 3.18/3.23 | after 3.18 |
| 3.25 report designer | U | U | none | all (about 6-8) | 0 | n/a | depends on 3.23 | start after 3.23 core |
| 3.26 print designer | RU | RU | 0075 print templates SQL reviewed, authorized, branch only (b6 drafts) | engine, templates, UI | ~0 merged (~15 branch) | n/a | 0075 cannot integrate before 0072/0074 | after the 0072-0075 batch |
| 3.27 opening balances/legacy migration | B | RU | M1 data migration + duty profiles (D-578) reviewed, on batch/5, unmerged | M2-M10 (SQL needs separate authorization) | ~10 (unmerged) | n/a | accounting items PENDING-EVIDENCE (OR-22), R5-OD3..OD5 residue | batch 5 merge; M2-M10 drafts |
| 4.0 verification infra | P | P | PR 32, harness, local-ci e2e wiring (PR 742) | V-7 scenarios, e2e as required check | ~70 | partly active | none external | per backlog |
| 4.1 identity completion | P | P | S0-S3b, identity integrity, S5/S6 security notice + emergency flag 0047/0048, S7 DR token (PRs 745, 746; inert) | S8, S7 stores, activation | ~70 | partly active; notices/flag inactive | CUTOVER-ACT, 4.1-1..6 owner items | S8, then activation |
| 4.2 licensing and Trial | RU | MI | S1 verifier, identity, L2/L3a code, central-service skeleton (PR 746, inert, service outside the solution); L4a licence state reviewed, batch/5 | L4b/L4c, L5-L10, portal, Trial counter, deployment | ~30 | inactive; ACTIVATION BLOCKED (D-569, Medium/High findings and independent exact-head security re-review) | D-569; L4a Q-4/Q-7 (D-577), Trial rules, Azure authorization; system 0049 / company 0076 are design hashes only | resolve D-569 findings; L4b |
| 4.3 backup/restore | P | P | slices 1-6, 8a-8d1 | slice 7 cutover | ~85 | partly active | 4.3-ACT, CUTOVER-ACT | slice 7 after owner |
| 4.4 signed updates | MI | MI | plan PR 152; preflight + live-facts reader (PR 740, inert) | signing, install, release | ~15 | inactive | signing/release owner-reserved | after 4.3/4.5 |
| 4.5 installer/deployment | P | P | E1 (PR 272), E3 (PR 372), unsigned internal package | E2, E4-E11 | ~20 | internal preview only | E4-S1 open questions | E4 per layout doc |
| 4.6 diagnostics/ops/retention | RU | MI | S1 log redaction, S3 audit export (PR 746, inert) | S2 and operations slices | ~30 | inactive | none external | S2 |
| 4.7 offline drafts | U | U | backend contract text only | S0-S4 | ~0-5 | n/a | depends on 3.17 | S0-S2 backend after 3.17 |
| 4.8 localization/UX completion | P | P | UI spec v1.0 slices, Rev 4/5, W1-W4, UI-MOD-BATCH-1 (PR 744, Codex, 31 items, independently approved with deferrals) | follow-ups: L7, R5-B4/B7, approvalRequestId input (D9/D10), NC UI S5/S6, UI-LIC-1, items A8 widths; follow-up branch `codex/ui-modernization-followups` @b3d0d7d7 (unmerged, 2 commits) | ~65 | active in the web client; native acceptance NOT VERIFIED | contract gaps D2-D10; owner A8 | Codex follow-ups, UI for authorised migrations after merge |
| 5.1 performance | MI | MI | load harness stage 1 (PR 154) | measured results (needs functional completeness) | ~10 | inactive | needs all phases | after code-complete |
| 5.2 security review/hardening | RU | P | audit-prep doc; hardening 1+2 (SA-01/02/03, SA-06..12; PR 746) | remaining audit findings, SA-04/SA-05 diffs (protected, not prepared), independent review | ~30 | fixes live; review not done | protected CI changes need owner; D-569 | SA-04/05 diffs, final review |
| 5.3 final validation/acceptance | U | U | none | all | 0 | n/a | everything above; acceptance is owner-reserved | last |

Class totals check (end of day): F 24 (13 + 3.7A-D 4 + 3.8A, 3.8B + 3.9A-C 3 + 3.10 + 3.11 = 24); P 10 (3.8E, 3.12, 3.13, 3.14, 4.0, 4.1, 4.3, 4.5, 4.8, 5.2); MI 16 (3.8C, 3.8D, 3.15, 3.16, 3.17, 3.18, 3.19, 3.20, 3.21, 3.22, 3.23, 3.24, 4.2, 4.4, 4.6, 5.1); RU 2 (3.26, 3.27); U 3 (3.25, 4.7, 5.3); 24+10+16+2+3 = 55.

## 2. Today's work under the Local-First batch workflow (verified from GitHub)
| PR | Merged (UTC) | Merge SHA | Content | Size (GitHub fields) |
|---|---|---|---|---|
| 740 Batch 1 | 07:06 | 5cb22548 | inert backend: FX arithmetic, cheque state machine, branch/cost-centre/tax/aggregation reports, 3.8E subtotals, 3.20/3.21/3.22 pure logic, 4.4 preflight, S4d-8 R2, rate validator | +2162/-22, 49 files |
| 742 Batch 2 | 09:44 | f505c33c | docs, owner packages, licensing architecture, review records, local-ci e2e tooling (no backend code) | +6104/-17, 136 files |
| 743 | 09:59 | fe6b18ec | autonomous batch-merge policy (docs) | +38, 3 files |
| 745 Batch 3 | 18:54 | 3fa0f0bf | migrations system 0046-0048, company 0067-0071 with inert code; protected patches A, B and reduced C (8 steps) owner-authorized | +9802/-120, 152 files |
| 744 UI-MOD-BATCH-1 (Codex) | 19:31 | 25f5b2c5 | UI modernization 31 items + D1 stock-movement contract fix | +1145/-507, 166 files |
| 746 Batch 4 | 19:55 | e5972f9d | licensing (inert), DR token, security hardening 1+2, E3 executor, no migration | +12635/-199, 129 files |
| 747 | 19:57 | e3b76290 | owner decisions, 55-phase baseline, Notification Center requirements, handoff | +295/-6, 15 files |
(Legacy-queue PRs 736, 732 merged at 00:04/00:34 UTC on 12-11 under the old per-task process.) Owner decisions of the day: 10 migrations authorized individually (0046-0048, 0067-0071, plus 0073, 0075 which cannot integrate before 0072/0074), Notification Center official (D-576), 3.27 design/local implementation authorized, licensing centralization (activation still blocked).
Unmerged but reviewed (branch heads verified): Batch 5 `batch/5-migration-free` @0216869f (NC S1-S3, 3.27 M1/D-578, L4a licence state, main merged in; each component independently APPROVED individually, the assembled-batch full-diff review and PR are NOT DONE; local full PostgreSQL 3032/3032 was on the pre-merge head e3521dbc, not re-run after merging main) and Batch 6 `batch/6-local` @3c1dacd6 (3.15 S6-S10 plus S6/S7-1 decisions, main merged in, Opus review approve with delta confirmed at 0f39a40c; assembled-branch re-validation and PR NOT DONE; another agent is working on it). Both are "reviewed, unmerged / in progress", not complete.

## 3. Pending migration authorizations
Authorized by the owner 2026-12-11 and on main: system 0046, 0047, 0048; company 0067, 0068, 0069, 0070, 0071. Authorized but cannot integrate (contiguity): company 0073, 0075. NOT authorized, independently approved, hashes current: 0072 rev8 (sha256 `0c14d690...3d94c`, @d1108298; open Q3 scanner-OFF behaviour) and 0074 rev5 (sha256 `73003859...79c5b`, @3bf5513e). Design-stage only (no authorization requested): system 0049, company 0076 (L4a). Not yet drafted: 3.15 S6 register (S6 option A needs none), 3.14 PA-3, 3.18 c-f, 3.8C/3.8D, ESC-1/ESC-2 M-1..M-7, 4.1 S7 stores, 4.2 central schema and Trial counter, 4.6 S2, 3.27 M2-M10. Also pending protected items: licensing tests CI patch, SA-04/SA-05 diffs, remaining Patch C steps for 0072-0075. Full hashes: `docs/MIGRATION-AUTHORIZATION-INDEX-2026-12-11.md`.

## 4. Special tracks
- Codex UI: PR 744 merged; follow-ups on `codex/ui-modernization-followups` (workspace header/routine import alignment, evidence); UI-LIC-1 proposed, NC UI waits for the API contract (`docs/api-contracts/notification-center.md`); native Windows acceptance NOT VERIFIED.
- Notification Center (3.13-NC, adds no phase): S1-S3 backend reviewed on batch/5, unmerged; S4 waits for 4.1 S5 (now merged), S5-S7 and UI open.
- Licensing: inert verifier/identity/service skeleton merged; centralized service, portal, Trial counter not started; activation BLOCKED (D-569).
- Data migration (3.27): M1 reviewed unmerged; no financial writing slice exists; accounting evidence PENDING.

## 5. Old versus new workflow (method and limits in docs/PROGRESS-HISTORY.md)
Verified: 2026-12-04 to 12-10 merged 36/37/39/32/30/43/44 PRs per day (GitHub `merged_at`, UTC; mostly per-task PRs with one hosted CI cycle each); 2026-12-11 merged 9 PRs, 7 of them batch/docs/UI PRs carrying about 32 000 added lines (GitHub fields). PR counts are NOT phase completion: no phase changed class to fully activated in either regime after 2026-11-20. Slice-level: the 2026-12-10 audit counted 59 merged slices in 3.13-3.27; the lead's rough reading for 2026-12-11 is about 30 slice-level items merged (Batches 1, 3, 4, PRs 732/736) plus about 14 reviewed-unmerged (batch 5/6 and SQL branches), NOT re-counted per PR and including work produced since about 19:30 UTC on 12-10, so it is not a single-day rate. Token efficiency: NOT MEASURED (no aggregated counts, no baseline); no savings are claimed. Hosted CI cycles per batch: 1 per batch PR (plus reruns of merge-gate); per-run counts NOT MEASURED. The Local-First flow cost: local PostgreSQL full run 57 to 130 minutes on a shared 4-core machine, and reviewers found real defects before merge (see WORKFLOW-METRICS).

## 6. Forecast (judgement, low confidence; refresh each day with the procedure)
Remaining slice estimate: audit of 2026-12-10 gave 127-165 for 3.13-3.27, plus ESC-1/ESC-2 about 20, licensing about 15-25, other 4.x/5.x about 15 (total 180-225); after about 40 slice-level items delivered or reviewed today the remaining is about 140-185, growing as designs land (NC and L4a were added today). Observed rate: old workflow 4-8 phase slices/day (audit estimate); 2026-12-11 about 30 merged plus about 14 reviewed (not repeatable per day, includes backlog). Capacity assumed: four concurrent subagents plus lead (owner reduced from eight), CPU-bound PostgreSQL runs (about 2 concurrent), daily sessions including weekends.
| Milestone (definition in procedure) | Optimistic | Expected | Conservative |
|---|---|---|---|
| Code completeness (every Release 1 slice coded, reviewed, merged; gates may be off) | 2026-12-18 | 2026-12-30 | 2027-01-20 |
| Functional activation (gates opened where owner decisions and accounting evidence allow) | 2027-01-08 | 2027-01-29 | 2027-03-15 |
| RC1 (functionally complete, automated suites and 5.1 results green, ready for structured owner testing) | 2027-01-15 | 2027-02-12 | 2027-04-01 |
| Production Release 1 (5.2 independent security review, 5.3 acceptance, licensing service deployed, native evidence, owner release decision) | 2027-02-01 | 2027-03-15 | 2027-05-31 |
Assumptions: optimistic = 20-25 slice-level merges/day sustained, owner answers all pending SQL/decisions within 2 days, no major rework; expected = about 12-15/day, owner answers in batches weekly; conservative = about 6-8/day (the old-workflow rate), owner latency of 2-3 weeks per round and a re-review cycle for D-569. Not forecastable from evidence: Codex UI throughput (no data), Syrian legal/IFRS evidence (R-01/V-13), Azure/licensing deployment authorization, signing/release decisions. Blocking owner decisions: SQL authorization of 0072 (Q3, Q-6) and 0074 (B-Q1/B-Q2) and later migrations; R-01/V-13 and Syrian-law evidence (gates activation of 3.17-3.19, 3.18 policy); D-214/PR 736 tier semantics (cash posting); ESC-1 option R and AP-1..AP-9, ESC-2 scope; Q-FX-1..3; L4a licensed-over-limit and Trial anti-circumvention rules; retention periods (D-109); UI A8 widths; protected CI changes; production deployment and final acceptance (owner-reserved). The earlier forecast (code-complete 1-2 weeks, Release 1 4-8 weeks from 2026-12-11) lies between the optimistic and expected columns above.

## 7. Uncertainties and NOT VERIFIED
Implementation percentages and the per-day slice figures are estimates; phase classes are the lead's reading; post-merge main CI is verified only for the three heads named above; batch 5 and 6 results are from branch notes, not re-run here; native Windows/Tauri evidence not reviewed; no hosted-CI run counts, waiting times or token data were measured; `gh` GraphQL not used. A pointer to the new procedure in CLAUDE.md needs the owner's explicit instruction (CLAUDE.md is protected; not edited).

## 8. Addendum after e3b76290 (verified by REST 2026-12-12 06:13 UTC; origin/main = d9f526aea28f3d7a97a6e835c05e21fd6022a2e7)
Merged since the main head named above (GitHub fields):
| PR | Merged (UTC) | Merge SHA | Content | Size | Post-merge main checks on that SHA |
|---|---|---|---|---|---|
| 748 | 2026-12-11 22:36 | fa4cd8b4 | docs: progress report, reporting procedure, history | +239/-76, 8 files | 19 success, 14 skipped, 0 failed |
| 749 Batch 5 | 2026-12-11 23:32 | 2d269ea2 | Notification Center S1-S3 backend, 3.27 drafts (M1 data migration, duty profiles), L4a licence state (inert), DataMigration; migration-free; PostgreSQL expected-count registry 3128 to 3145 | +7173/-43, 68 files | 19 success, 14 skipped, 0 failed |
| 750 Batch 6 | 2026-12-12 06:12 | d9f526ae | 3.15 S6-S10 purchasing/inventory valuation components, pure and unwired, no migrations | +1515/-9, 17 files | NOT VERIFIED: 6 success, 14 skipped, 12 in progress at read time |
Class changes: 3.27 RU to MI (M1 code merged inert, no financial writing slice, SQL for M2-M10 not authorized). Reading at 2d269ea2 and d9f526ae: F 24, P 10, MI 17, RU 1 (3.26), B 0, U 3 = 55; M2 stays 24/55 = 43.6%. No phase is activated or complete by these merges: 3.13-NC (sub-track of 3.13, phase stays P), 3.15 (stays MI, S11 UI, S12, S6 register and activation open, est. about 65 percent incl. S6-S10 slices merged), 4.2 (stays MI; L4a inert; activation blocked by D-569), 3.27 (MI, est. about 10 percent). The corresponding rows of section 1b and the section 0 headline above are the reading at e3b76290 and are superseded by this addendum for 3.13, 3.15, 3.27 and 4.2 (batch 5/6 are no longer unmerged). PR count (11 on 2026-12-11 UTC, 1 so far on 12-12) is not progress. Migrations unchanged: system 0048 / company 0071; 0072 and 0074 SQL still not authorized. Forecast: unchanged since 2026-12-11 (no material M1/M3 change). Token efficiency: NOT MEASURED. Hosted CI cycles: one per batch PR; run counts NOT MEASURED. Native Windows evidence: NOT VERIFIED.

## 9. Addendum 2026-12-13 (history is kept above; this section supersedes the headline counts and the forecast inputs where they differ)
Verified from GitHub/REST 2026-12-13 ~21:20Z, `origin/main` = `65bcf3e6` (PR #790). Full per-phase and per-slice reconciliation: `docs/ROADMAP-RECONCILIATION-2026-12-13.md` (separate implementation / integration / activation / release-readiness metrics with denominators).
- M1 classes: F 24, P 10, MI 18, RU 0, B 0, U 3 = 55 (3.26 RU to MI: migration 0075 merged with 0072-0074 in PR #787). M2 unchanged at 24/55 = 43.6 percent.
- Slice level (estimate, 29 incomplete coding phases, T = 325): merged 149 (46 percent), implemented in open PRs #791-#794 another 11 (implementation about 49 percent), activated about 24 (about 7 percent), remaining coding about 165 (12-11 report estimated 140-185 remaining). Release readiness 0 of 7 gates (no native Windows, installer, load, professional accounting, security re-review, owner acceptance evidence).
- Remaining coding effort: about 410 / 760 / 1700 agent-hours (optimistic / realistic / conservative), method and assumptions in the reconciliation section 10. The 12-11 calendar forecast (code completeness expected 2026-12-30) is not contradicted; non-coding gates (owner SQL, D-214, D-569, professional accounting validation, native evidence) are outside the agent-hour figures.
- Open PRs: #791 (LW-M1), #792 (LW-M2), #793 (324 aggregation), #794 (LW-M3), #775 Codex Wave 3 (draft), #776 validation-only (never merge). Hosted CI per head and durations: `docs/WORKFLOW-METRICS.md`.

## 10. Addendum 2026-12-13 late (re-reconciled against `origin/main` `1ecefbaa`; supersedes section 9 counts where they differ)
Details, per-phase table and method: `docs/ROADMAP-RECONCILIATION-2026-12-13.md` sections 12-15. Merged since section 9: #790, #791 (LW-M1), #795 (local PostgreSQL runner). Batch D PR #796 (LW-M2, 324 aggregation, LW-M3, docs) is open; #792-#794 are closed as superseded.
- Slice basis (29 incomplete coding phases, estimate, T = 325): implementation 161/325 = 49.5 percent, integration 152/325 = 46.8 percent, activation about 24/325 = 7.4 percent, release readiness 0 of 7 gates.
- Phases (threshold: implementation 100 percent and activated = complete; >= 80 percent = nearly complete; > 0 and < 80 percent = partial; 0 = unstarted): complete 24; nearly complete 1 (4.3, 91 percent); partial 27 (26 by percentage plus 4.8, tracker only); unstarted 3 (3.25, 4.7, 5.3).
- Remaining coding: 164 slices; agent-hours 410 / 754 / 1,706 (optimistic / realistic / conservative). Measured Local delivery: about 1.4 h per 3-slice package (n = 3, bounds from commit timestamps), delivery to merge about 2.5 h (LW-M1). Forecasts for 1 versus 4 Local agents and for Cloud with up to five agents are in section 14 of the reconciliation (review/CI-bound; plus or minus 50 percent).

## 11. Addendum 2026-12-13 refresh (main `152851e2`; supersedes section 10 numbers where they differ)
Full method, source-code evidence table, batch mapping and diff versus section 10: `docs/ROADMAP-RECONCILIATION-2026-12-13.md` section 16. Merged since section 10: PR #796 (Batch D: LW-M2, 324 aggregation, LW-M3, docs; one hosted cycle on `a40adf27`).
- Slice basis (29 incomplete coding phases, estimate, T = 328): implementation 166/328 = 50.6 percent (was 49.5), integration 165/328 = 50.3 percent (was 46.8), activation 25/328 = 7.6 percent (was 7.4), release readiness 0 of 7 gates (unchanged).
- Phases: complete 24, nearly complete 1 (4.3), partial 27, unstarted 3 (3.25, 4.7, 5.3): unchanged.
- Remaining coding 162 slices (was 164), 405 / 745 / 1,685 agent-hours (was 410 / 754 / 1,706); Cloud code-complete about 2026-12-19 / 12-26 / 2027-01-11 for 5.4 / 12.5 / 28.2 days; Local 1 versus 4 agents unchanged (no new Local delivery).
- Source-code corrections: 3.20 adapters and service were uncounted, 3.16 S3 skeletons and 4.6 S5/S6/S7 exist on main; most 12-13 deliveries are UNWIRED (api = 0 references). `local/LW-M6` not on origin; LW-M4 `4b1c8cde` not on origin.

## 12. Addendum 2026-12-13 source verification of the 14 NOT VERIFIED phases (main `152851e2`; supersedes section 11 numbers where they differ)
Method, per-slice evidence (`path:line @sha`), the corrected rows and the tracker overclaims: `docs/ROADMAP-RECONCILIATION-2026-12-13.md` section 17; machine-readable evidence `docs/roadmap-evidence.json`; unwired components `docs/UNWIRED-INVENTORY-2026-12-13.md`.
- Slice basis (T = 350, was 328): implementation 198/350 = 56.6 percent (was 50.6), integration 198/350 = 56.6 percent (was 50.3), activation 44/350 = 12.6 percent (was 7.6; about two thirds is stricter source reading, not new releases), release readiness 0 of 7 gates (unchanged).
- Phases: complete 24, nearly complete 2 (3.8C 82 percent, 4.0 90 percent; 4.3 drops to 77 percent), partial 26, unstarted 3.
- Remaining coding 152 slices (was 162), 380 / 699 / 1,581 agent-hours (was 405 / 745 / 1,685); Cloud code-complete about 2026-12-19 / 12-26 / 2027-01-10; Local-eligible slices 26 (was 32).
- Source shows more done than the tracker for 3.8C (S1a-S5 merged, gate default OFF), 3.8D (E2a-E3 merged, unwired), 3.13 (S4d-6d merged, NC UI exists), 4.0 (e2e-fullstack required, 16 scenarios), 4.5 (E2, E4), 5.1 (harness, baseline, soak tooling), 3.19, 3.27, 3.12 Q3=B, 4.6 S4; less for 4.3 (10 of 13), 5.2 (SA-08/09/10 not live by default). NOT VERIFIED: 3.13 per slice, PostgreSQL and native behaviour, hosted CI.
