# Roadmap reconciliation 2026-12-13 (phase-by-phase, 55-phase baseline)

Basis: `origin/main` = `65bcf3e6` (PR #790 merged 2026-12-13 20:46Z); `tools/roadmap/phases.js` states; `docs/ROADMAP-BASELINE-55.md`; `docs/INTEGRATION-STATUS.md`; `docs/VERIFICATION-BACKLOG.md`; `docs/local-worker/BACKLOG.md` (branch `docs/local-worker-packages` and `docs/lw-m6-package`); GitHub REST (open PRs #775, #776, #791-#794; remote branch list; Actions runs). Read-only analysis, no code changed. Anything not verifiable is written UNKNOWN or NOT VERIFIED. The phases.js state text is the tracker's own free text (last refreshed 2026-12-13 for several phases); where I could not cross-check it against code I say "per tracker".

## 1. Status categories (used separately; one phase can hold several)

- IMPLEMENTED: code exists anywhere (main, a PR branch or a remote branch). Y = complete for the phase scope per tracker, P = partial, N = none found.
- REVIEWED: an independent review record exists bound to a head. Y = for all merged slices of the phase (records under `docs/review-records/` or `docs/review-*` branches); P = some slices only; U = UNKNOWN/not verified.
- MERGED: on `main`. Y = whole phase; P = some slices (many inert); N.
- ACTIVATED: live behaviour enabled in the production composition. "inert" = merged but fail-closed/unwired/no preset grants. Nothing is released (Release 1 not accepted).
- BLOCKED: names the specific owner decision/OD/T/V/D id that stops part of the phase, or "none".

## 2. Headline counts (55 baseline = 13 earlier + 42 roadmap phases)

| Category | Count | Phases |
|---|---|---|
| Complete: IMPLEMENTED + REVIEWED + MERGED + ACTIVATED (reaching production composition; nothing released) | 24 | the 13 earlier phases + 3.7A-D, 3.8A, 3.8B, 3.9A, 3.9B, 3.9C, 3.10, 3.11 (matches the baseline's 24) |
| Partially implemented, partly merged (mostly inert), not complete | 27 | 3.8C, 3.8D, 3.8E, 3.12, 3.13, 3.14, 3.15, 3.16, 3.17, 3.18, 3.19, 3.20, 3.21, 3.22, 3.23, 3.24, 3.26, 3.27, 4.0, 4.1, 4.2, 4.3, 4.4, 4.5, 4.6, 4.8, 5.2 |
| No production code on main per tracker | 4 | 3.25 (no code anywhere), 4.7 (branch `feature/4.7-5x-local` exists, content NOT VERIFIED), 5.1 (tracker "Not started"; load-test harness stage 1 PR #154 merged, results not verified; plan in open PR #794), 5.3 |
| 55 total | 55 | 24 + 27 + 4 |

Of the 27 partial phases: with an owner/evidence BLOCKED item recorded: 3.8D, 3.12 (activation), 3.13, 3.14, 3.15, 3.16, 3.17, 3.18, 3.19, 3.20 (activation), 3.21 (activation), 3.22, 3.24 (mixed currency), 3.27, 4.1, 4.2, 4.3 = 17; the remaining 10 have no blocker for independent slices (3.8C, 3.8E, 3.23, 3.26, 4.0, 4.4, 4.5, 4.6, 4.8, 5.2).
Fully ACTIVATED phases among the 42 roadmap phases: 11 (3.7A-3.11 list above). No other phase is fully activated; several have individual activated slices (3.13 PR #200, 3.14 accounts and presets PRs #206/#229). Phases whose entire merged code is inert: 3.15-3.22, 3.24, 3.27, 4.2, 4.4, 4.6 (per tracker).
Open PRs hold unmerged IMPLEMENTED work: #791 (3.8E/3.23, 4.4), #792 (3.17 R4/R5, 4.2 L4b/c), #793 (3.24 endpoint), #794 (3.21, 3.20, 3.26, 5.1 plan), #775 (Codex Wave 3 UI, 4.8), #776 (validation only, never merge).

## 3. The 13 earlier phases (baseline "3.1A to 3.6"; exact enumeration of the 13 is not written in the baseline file, this is my reading of the Delivered table of `docs/ROADMAP.md`: 3.1A-1, 3.1A-2, 3.1B, 3.1C, 3.1D, 3.2A, 3.2B, 3.2C, 3.2D, 3.3, 3.4, 3.5, 3.6)

All: IMPLEMENTED Y, MERGED Y, ACTIVATED Y (Delivered table, reconciled 2026-11-17), BLOCKED none, remaining none, actor none. REVIEWED: Y per the project's per-PR review rule of that time, review-record binding per PR not re-verified here (U for individual heads). Evidence: PRs #10, #11, #13, #14, #15, #16 (`f145f00`), #17 (`d2d2a11`), #18 (`b23013d`), #19 (`c34f99c`), #21 (`85035d1`), #24/#25 (`d4038ed`/`5f194d6`), #26 (`4ffc4ec`), #27 (`2d2f187`).

## 4. The 42 roadmap phases

Actor key: Cloud = Claude Cloud; LW-Mn = Claude Local package n (reserved via `docs/local-worker/BACKLOG.md`); Codex = UI track. D-214 = posting stays closed (owner). "inert" = merged, fail-closed, unwired, permissions in no preset.

| Phase | IMPL | REV | MERGED | ACTIVATED | BLOCKED | Remaining scope | Actor | Evidence |
|---|---|---|---|---|---|---|---|---|
| 3.7A inventory accounting config | Y | Y | Y | Y | none | none | - | PR #31 `1b27ad2` |
| 3.7B atomic inventory posting | Y | Y | Y | Y | none | none | - | PR #33 `5e4d627` |
| 3.7C reversal/close protection | Y | Y | Y | Y | none | none | - | PR #35 `484b4be` |
| 3.7D posting UI | Y | Y | Y | Y | none | none | - | PR #37 `ab60b55` |
| 3.8A stock balances, item ledger | Y | Y | Y | Y | none | none | - | PR #40 `9c43fc9` |
| 3.8B stocktaking, adjustments, negative-stock | Y | Y | Y | Y | none | none | - | PRs #42, #43, #45 |
| 3.8C lots, serials, expiry, reservations | P | P | P (S1a #515, S1b #543 migration 0054) | no (tracking inert) | none | Plan `docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md`: S2.0 first slice, S2a/S2b (migration requests), rest of slices; no registered activation | Cloud (S2.0 also in LW-M2 scope per backlog; whether delivered in #792: NOT VERIFIED, #792 title lists R4, R5, 4.2 only) | tracker; PRs #197, #515, #543 |
| 3.8D back-dated movements, recalculation, revaluation | P | P (Opus security reviews on slices) | P (#48 0036, #219/#221, #233/#236/#238) | no (gated by code) | REVALUATION-CONTRACT, 3.8D-Q1..Q5, 3.8D-Q5-WORK (owner needs_review, per hasm-query) | E2a-E5 (executor remainder, revaluation, conversion); branch `feature/3.8d-e3-local` exists (content NOT VERIFIED) | Cloud (Critical: Opus authorship, not for Local) | tracker |
| 3.8E inventory reports, cost-of-sales | P | P | P (#356, #368, #384 movement report) | movement report activated per tracker (UNKNOWN exact); valuation not | none | Stock valuation report is in open PR #791; cost-of-sales statement activation; Excel export parity | LW-M1 (delivered, integrated by Cloud) | PR #791 head `e87bf903`; reviews `docs/review-lwm1-integration` (759642c2), `-integration2` (02d7184f approve), `docs/review-pr791-e87bf903` |
| 3.9A party registry | Y | Y | Y | Y | none | none | - | PR #46 `bd56a25` |
| 3.9B customers/suppliers | Y | Y | Y | Y | none | none | - | PR #56 |
| 3.9C party import, mapping templates | Y | Y | Y | Y | none | none | - | PRs #63, #64 |
| 3.10 tax engine | Y | Y | Y | Y | none (document tax wiring is 3.13 S4d-7) | none for the engine | - | PR #54 |
| 3.11 pricing and discount engine | Y | Y | Y | Y | none (margin control moved to 3.13 S5b, D-207) | none | - | PRs #58 #65 #68 #69 #75 |
| 3.12 attachments, key management | P | P | P (#57, #66, #131, #139; 0072 on main via #787) | no (purge disabled) | 0072 activation not authorized; Q3 = B code change required before activation (D-586, V-35); D-223 quota/malware slice | Q3 = B code (legacy unscanned download refused, branch `claude/312-q3b-legacy-unscanned` `0b04ea0a`, in a PR: NO), quota/scan slice code, key-rotation drill, activation | Cloud | tracker; #787 |
| 3.13 commercial document framework (+ sub-track 3.13-NC notifications) | P | P | P (55 code PRs; 40 sub-slices merged but not activated; 1 activated: #200) | 1 slice (duplicate-policy, #200); rest inert | S4d3-5k: OQ-A / D-471 / ODP-10 (D-529); ownership of P1 rounding V-12; OWNER-2026-12-11-NOTIFICATION-CENTER (D-576) | 11 sub-slices not started, S4d-6d (#471), 5i/5j after D-527, NC slices (S4-S7; branches `feature/nc-s4-s7-local`, `claude/nc-s7-cheques`, `codex/nc-d1-frontend` content NOT VERIFIED as merged) | Cloud (backend), Codex (NC UI D1) | tracker; hasm-query |
| 3.14 cash/bank, vouchers, transfers | P | P | P (#206, #229 activated; #247, #250, #252 inert; #732, #736, #745 PA-2/PA-5/PA-7 inert) | accounts and presets only | D-214 (posting closed); D-254/D-259 | posting activation, remaining screens | Cloud | tracker |
| 3.15 purchasing | P | P | P (#301, #314; S5 0067 #745; S6-S10 pure components #750) | no | NEW S6 design revision with exact SQL hash required (D-601 to D-608; V-42..V-48; rev5 draft not authorized); D-214 | S3 skeletons (assigned LW-M4), S6 register, S7-S12, UI, activation | Cloud (S6 design), LW-M4 (S3) | tracker; `ASSIGNMENT-LW-M4.md` |
| 3.16 sales | P | P | P (S1 0068 #745 inert) | no | D-214; owner accounting items | S2-S?: delivery, invoice, return skeletons (LW-M4 P2), remaining slices; branch `feature/3.16-sales-local` `84ae721f` (content NOT VERIFIED) | LW-M4 / Cloud | tracker |
| 3.17 receivables and payables | P | P | P (R1/R2/R3: 0069/0070 #745) | no | D-214; V-12 rounding; Q-FX for FX settlement | R4 credit-limit check + R5 credit/debit-note skeleton in open PR #792; allocation posting, statements UI, activation | LW-M2 (R4/R5, delivered), Cloud | PR #792 head `7f0ead53`; review `docs/review-lwm2-integration` (def1c18f approve) and `docs/review-pr792-7f0ead53` (record exists on branch; verdict NOT READ) |
| 3.18 FX differences | P | P | P (pure arithmetic and validator #740) | no | Q-FX decisions (owner) | posting, revaluation, year-end close, accounting policy | Cloud (after Q-FX) | tracker |
| 3.19 cheques | P | P | P (state machine #740, register 0071 #745) | no (policy cannot be enabled) | R-01 / D-550 evidence; D-214 | entries/posting, reports (UI Wave 3 #775 shows cheque alert) | Cloud | tracker |
| 3.20 bank reconciliation | P | P | P (pure logic #740; 0074 on main via #787) | no | 0074 activation not authorized; B.8 conditions (V-36, V-37, D-587) | session manager in open PR #794 (V-36 inert), matching UI, adjustments, activation | LW-M3 (delivered), Cloud | PR #794 head `56618044`; review `docs/review-lwm3-integration` (8b3bca44, M1 fixed; confirmation of final head `docs/review-pr794-56618044` record exists on branch) |
| 3.21 recurring documents | P | P | P (pure logic #740; 0073 on main via #787) | no | activation (no instruction) | recurring run engine in open PR #794; scheduler wiring, UI | LW-M3 (delivered), Cloud | PR #794 |
| 3.22 inter-branch settlements | P | P | P (pure logic #740) | no | D-214; mapping decisions | posting, mapping, branch reports | LW-M5 (planned, blocked) / Cloud | tracker |
| 3.23 operational reports | P | P | P (branch, cost-centre, tax engines #740) | no | none | stock valuation (PR #791), aggregation endpoint support (#793), remaining reports after R-slices (LW-M4 outline per backlog) | LW-M1 (delivered), LW-M4 outline, Cloud | #740, #791 |
| 3.24 multi-company aggregation | P | P | P (same-currency engine #740) | no | Q-FX (mixed currency refused fail-closed); OD-1 decided (D-217): simple aggregation only | endpoint in open PR #793 (8 PG tests); mixed-currency | Cloud | PR #793 head `e46272c6`; reviews `docs/review-324` (18b4517b approve), `docs/review-pr324-e46272c6` |
| 3.25 visual report designer | N | N | N | N | depends on 3.23 | everything | Cloud/unassigned | tracker "Not started" |
| 3.26 document and print designer | P | P | P (migration 0075 on main via #787; code on main: NOT VERIFIED beyond migration) | no | none | print template lifecycle in open PR #794; renderer, barcode, UI | LW-M3 (delivered), Codex (UI) | PR #794; #787 |
| 3.27 opening balances, legacy migration | P | P | P (M1 data migration + duty profiles #749, inert) | no | opening-balance SQL not authorized; accounting items PENDING-EVIDENCE (D-578) | M2 and later financial-writing slices; branches `feature/3.27-local`, `feature/3.27-m2-local` (content NOT VERIFIED) | Cloud | tracker |
| 4.0 verification infrastructure | P | P | P (#32; E2E harness #259/#262 not a required check) | CI gates active | V-7 scenarios open; V-11 workflow-file protection | V-7 real-backend scenarios, geometry gates | LW-M6 (READY per backlog), Cloud | tracker; V-7, V-11 |
| 4.1 identity completion | P | P | P (S0-S3b #72..#185, #227-#239; S5/S6/S7 inert #745/#746) | partly (S0-S3b) | CUTOVER-ACT (open), 4.1-1..6 (needs_review); V-10 independent approver identity (release blocker) | S4-S8 (MFA completion, AD, second approval), S5 mark-read exact GRANT (D-597, V-40) | Cloud (security: not for Local) | tracker |
| 4.2 licensing and Trial | P | P | P (verifier, identity, central service #746; L4a #749; all inert, service outside the solution) | no | **D-569 licensing activation blocker** (all High/Medium findings + independent exact-head security re-review); L4b over-limit option A decided (D-595, V-41) | L4b/L4c in open PR #792 (service layer, trial reconciler, licence gate), signed-licence activation, UI | Cloud (design), LW-M2 (L4b/c delivered) | PR #792; tracker |
| 4.3 backup and restore | P | P | P (slices 1-6, 8a-8d1) | partly | 4.3-ACT, CUTOVER-ACT (owner items open); V-4 | slice 7 cutover (not built), restore drills, V-4 older-backup restore | Cloud (critical) | tracker |
| 4.4 signed manual updates | P | P | P (preflight, live-facts reader #740) | no | none; signing key material is a deployment decision (UNKNOWN) | apply engine in open PR #791; signing, install steps | LW-M1 (delivered), Cloud | PR #791; #740 |
| 4.5 installer and deployment models | P | P | P (E1 #272, E3 #372, unsigned preview) | no (unsigned internal package) | V-1, V-2 (native Windows installer evidence NOT VERIFIED); owner signing decisions UNKNOWN | E2, E4-E11, signed package, three deployment models | Cloud / LW-M4 outline (Linux-testable E-items) | tracker; V-1, V-2 |
| 4.6 diagnostics, operations, audit retention | P | P | P (S1 redaction, S3 export #746; batch 4.6 #785) | no (inert) | none | remaining slices (S2/S4/S5/S6; branch `feature/4.6-s2-s5-local` content NOT VERIFIED vs main), runbooks | Cloud / LW-M4 outline | tracker; #785 |
| 4.7 desktop offline drafts | N on main (branch `feature/4.7-5x-local` NOT VERIFIED) | N | N | N | depends on 3.17 | everything; backend contract only per baseline | Cloud + Codex | tracker "Not started" |
| 4.8 localization and UX completion | P | P (UI waves independently reviewed per record branches) | P (spec v1.0, Revision 4/5, W1-W4, Wave 2 #758/#762-#764) | UI live in shell, nothing released | V-51 UI directions F-1..F-6 (D-610..D-615); V-3 (screen reader), V-5/V-6 human terminology sign-off; V-16 | Wave 3 PR #775 (draft; independent design-fidelity review pending, record `docs/review-pr775-confirm` / `review-wave3*` exist on branches, verdict NOT READ), F1-F6 `codex/ui-f1-f6`, Arabic audit, Web/Desktop parity | Codex | PR #775; V-51 |
| 5.1 performance and load validation | P (harness stage 1 #154) | U | P | N | depends on 4.8; reference environment UNKNOWN | stage 2/3 load validation, P95 results (all NOT VERIFIED today) | LW-M3 (plan in #794), Cloud | tracker; #154 |
| 5.2 security review and hardening | P | P (Opus security reviews on hardening PRs) | P (SA-01..03, SA-06..SA-12 #746; C-5 guard #790) | n/a | D-596 decisions made (M-1 = B, M-2 = A, M-3 = B); V-39; V-25 key-id anchor | independent security review and remaining findings; SA-04/SA-05 protected diff (D-590 C-3) | Cloud (Opus) | tracker; V-38, V-39 |
| 5.3 final validation, Release 1 acceptance | N | N | N | N | depends on all; V-10..V-13, V-48; owner final acceptance (reserved) | full regression, scenarios 21.1-21.10, closure | Cloud + owner | `docs/RELEASE1-ACCEPTANCE.md` |

REVIEWED notes. The tracker records no per-head review binding for partial phases; "P" means review records exist for the merged slices that I saw cited (PR numbers under `docs/review-records/` and `docs/review-*` branches); I did not re-verify each record's head binding (UNKNOWN). The 1032 files under `docs/review-records` and about 290 `docs/review-*` branches exist; a full per-PR audit was out of scope.

## 5. Unmerged work and its state (GitHub, 2026-12-13 ~21:20Z)

| PR / branch | Head | Scope | Independent review | Hosted CI on that head |
|---|---|---|---|---|
| #791 `claude/lw-m1-integration` (29 files, +2310/-3) | `e87bf903` | LW-M1: stock valuation report (3.8E/3.23), update apply engine (4.4); registry header 3289 | Opus full-diff: `docs/review-lwm1-integration` (759642c2, Mediums, fixed), `-integration2` (02d7184f, approve); record for exact head `docs/review-pr791-e87bf903` exists on branch (verdict not read) | Backend, E2E full-stack, Verification, Error-code parity, Merge gate: success (run 49161803341 conclusion success 21:18:52Z); mergeable_state clean |
| #792 `claude/lw-m2-integration` (33 files, +1913/-5) | `7f0ead53` | LW-M2: R4 credit-limit check, R5 credit/debit-note skeleton, licence gate and trial reconciler; header 3286 | `docs/review-lwm2-integration` (def1c18f approve); records for 0d4093a5 and 7f0ead53 exist on branches | Frontend, UI geometry, Desktop, Verification, parity, E2E success; Backend and Merge gate in_progress at last read (NOT VERIFIED final); mergeable_state blocked |
| #793 `claude/324-refresh` (11 files, +387/-11) | `e46272c6` | 324 aggregation endpoint, 8 PG tests; header 3291 | `docs/review-324` (18b4517b approve), `docs/review-pr324-e46272c6` (approve) | Verification and parity success; Merge gate failure at 21:09:48Z on an in-progress run (expected, other jobs pending); Backend/E2E in_progress at last read (NOT VERIFIED) |
| #794 `claude/lw-m3-integration` (24 files, +3152/-2) | `56618044` | LW-M3: recurring run engine (3.21), reconciliation session manager (3.20, V-36 inert), print template lifecycle (3.26), 5.1 plan; header 3299 | `docs/review-lwm3-integration` (8b3bca44, M1 fixed), `docs/review-pr794-56618044` | UI geometry, Desktop, parity, Verification success; Backend, E2E, Frontend, Merge gate in_progress at last read (NOT VERIFIED) |
| #775 `codex/ui-mod-wave3` (draft) | `894b1f99` | Codex Wave 3 UI (cheques/receivables, mixed alerts, V-16) | independent design-fidelity review pending per PR body; `docs/review-pr775-confirm` and `docs/review-wave3*` branches exist (NOT READ) | real-backend E2E-017 evidence is to come from #776 per PR body; status NOT VERIFIED |
| #776 `claude/e2e017-fixture` (draft) | `f772ad54` | VALIDATION ONLY, never merge | n/a | n/a |
| No-PR branches with implemented work (content versus main not verified by me) | | `claude/nc-s7-cheques` (`e9968ac0`), `feature/3.12-remainder-local`, `claude/312-q3b-legacy-unscanned`, `feature/4.2-l4bc-local`, `feature/4.6-s2-s5-local`, `feature/3.8d-e3-local`, `feature/3.15-s6-*`, `feature/3.27-m2-local`, `feature/4.7-5x-local` | status UNKNOWN; many are likely already folded into merged batches (UNKNOWN) | none (no PR, so no hosted CI by design) |
| Local SDK / broker / PG runner branches (`claude/local-broker-b0` `64a39363`, `claude/local-pg-runner` `77b46aed`, `claude/local-multi-agent`: ref NOT found in `ls-remote`) | | tooling, not a roadmap phase | records `docs/review-pg-runner`, `docs/review-pg-runner2`, `docs/review-broker-b2` exist | none |

`local/LW-M1`, `LW-M2`, `LW-M3` (Local delivery branches) and `local/LW-46`, `LW-47` exist on the remote; the integrations above are the Cloud branches built on them. LW-M4 and LW-M6 assignments exist (`ASSIGNMENT-LW-M4.md`, `ASSIGNMENT-LW-M6.md`); no `local/LW-M4..M6` branch exists yet on the remote (verified by `ls-remote`). Observed inconsistency: the BACKLOG table (branch `docs/local-worker-packages`) describes LW-M4 as "3.23 remaining reports, 3.24 mixed-currency, 4.6, 4.5 E-items" while `ASSIGNMENT-LW-M4.md` describes "3.15 S3 and 3.16 S3 skeletons"; the lead should reconcile the table before launching.

## 6. Critical path to Release 1

Dependency order (from `phases.js` prerequisites): 3.13 framework -> 3.14 cash -> 3.15 purchasing / 3.16 sales -> 3.17 receivables -> 3.18 FX -> 3.19 cheques -> 3.20 bank rec / 3.21 recurring / 3.22 inter-branch -> 3.23 reports -> 3.24 aggregation -> 3.25 designer; 3.26 print -> 4.8 localization -> 5.1 performance; 4.1 -> 4.5 installer (also needs 4.4) -> 4.6 -> 5.2 security; 5.3 requires all.

Top blockers, in order of how much work they gate:

1. **Accounting posting is closed (D-214) and the posting-owner accounting decisions are open.** 3.14, 3.15, 3.16, 3.17, 3.19, 3.22 all stop at "inert, no posting". Needs the owner/accounting-policy decisions recorded in D-601..D-609 (new 3.15 S6 design revision with exact SQL hash, expected-tax source V-44, partial-invoice policy V-47, consolidated professional review package V-48/V-13, rounding V-12). Until D-214 is lifted nothing in 3.14-3.22 can be ACTIVATED.
2. **Licensing activation blocker D-569 (4.2).** Compromised-signing-key allow-list vulnerability: all High/Medium findings must be fixed and an independent exact-head security re-review must exist. L4b over-limit is decided (D-595); L4b/c service code is in PR #792, still inert. 4.2 gates Trial/paid behaviour of every module.
3. **Migrations and owner SQL authorizations.** 0072-0075 are on main (PR #787, owner-authorized D-586/D-587, activation NOT authorized). Still awaiting owner exact-hash authorization (per tracker and V-items): 3.15 S6 register (new design revision first), opening-balance SQL (3.27), 3.8C S2a/S2b requests, licensing tables request from LW-M2, FX/posting-related schema (UNKNOWN until Q-FX), C-1/C-3/C-6 protected diffs (V-38). Registry-count raise per PR is a protected bookkeeping step (DP-02) that serializes the four open PRs.
4. **UI design gate F1-F6 (V-51, D-610..D-615) and Codex Wave 3 (#775).** Shell 182/56 nav and 320 tool column, Document Activity in History tab, responsive Information Panel policy etc. must be implemented and reviewed with design-fidelity evidence before 4.8 can close; full fidelity gate needs independent reviewer inspection (green CI is not proof).
5. **Windows/Tauri native evidence, installer and release identity (V-1, V-2, V-3, V-10, V-11, V-50).** The Windows installer clean install/upgrade (V-2), NVDA/JAWS/Narrator (V-3), Tauri native build (V-1: hosted desktop-build green, local `cargo check` not possible) are NOT VERIFIED; 4.5 installer E2-E11 not started; release identity/server-enforced approver boundaries (V-10, V-11, V-50) are Release 1 acceptance blockers.

Further gates: 4.3 slice 7 cutover and 4.3-ACT/CUTOVER-ACT owner items; 4.1 S4-S8 (MFA/AD/second approval); 3.12 Q3 = B code before activation; 5.1 load validation on a reference environment (not run); 5.2 independent security review; 5.3 owner final acceptance (reserved) and the V-13/V-48 professional accounting review (no human sign-off exists). V-5/V-6 (Arabic accounting terminology and educational content sign-off) are NOT VERIFIED.

## 7. Recommendation: next consolidated large-batch PRs

Rules applied (CLAUDE.md Local-First): group compatible completed phases; one independent full-diff review and one hosted CI run per batch; protected/migration/sensitive accounting stay separate.

Observation from the data: the four open integration PRs (#791, #792, #793, #794) each raise the registry header (3289, 3286, 3291, 3299) in a separate protected(registry) commit, so they conflict pairwise on the same line and each needs a merge of `main` and a full hosted re-run (Backend 25-35 min wall) after the previous one merges. Four separate cycles is the per-task-PR pattern the workflow was meant to avoid.

Batch D (recommended now, no migration, no protected file beyond DP-02 registry bookkeeping): #791 + #792 + #793 + #794 on one branch built on current `main`, with a single recomputed registry header and one independent full-diff review of the combined head. Phases covered: 3.8E, 3.23, 3.24 endpoint, 4.4 apply engine, 3.17 R4/R5, 4.2 L4b/c, 3.21, 3.20 (inert), 3.26. Pre-conditions: #791 CI is already fully green on its head; #792-#794 final runs were still in progress at the last read (NOT VERIFIED). If the lead prefers lower risk: merge #791 now (clean, green, review bound), then fold #792+#793+#794 into one batch after merging `main`, so only two hosted cycles remain instead of four. The existing per-head reviews do not carry over to a combined head: a combined full-diff review is mandatory.

Batch E (after LW-M4 delivery): 3.15 S3 + 3.16 S3 skeletons (test composition, no effect, no migration, no D-214 change). Keep separate from Batch D because it touches the commercial document framework (Critical risk) and needs its own Opus review.

Batch F (LW-M6, no migration, no protected file): 4.0 V-7 real-backend scenarios + PostgreSQL test-gap closure; Cloud registers and runs the PG tests (cloud-validate.sh). Compatible with Batch D follow-on registry bookkeeping only if the header is recomputed once.

LW-M5 (3.16 remaining, 3.15 S6, 3.22 posting/mapping): do NOT batch yet; blocked on owner accounting answers and the new S6 design revision. Its non-posting parts can be split out if the lead wishes.

Cloud-side next batches (independent, none needs the owner): (a) 3.12 Q3 = B code + remaining slices (`claude/312-q3b-legacy-unscanned`) with any registry bookkeeping; (b) 4.6 remaining slices + 5.2 policy slice (D-596, V-39) as a security batch with Opus review; (c) 4.1 S5 mark-read (D-597) + L4b follow-ups; (d) UI: Codex Wave 3 #775 gets its own independent design-fidelity review (separate PR, Codex track), not folded into Batch D. Protected-file diffs (C-1/C-3/C-6, V-38) and the owner-authorized exact-hash migrations stay separate PRs by rule.

Legacy PR queue: 6 open PRs (the 4 integration PRs, #775, #776); #776 is validation only and must never be merged.

## 8. NOT VERIFIED / UNKNOWN list

- Per-head binding of every historical review record (not audited).
- Final CI result of #792, #793, #794 (runs in progress when last read).
- Contents and merge status relative to main of many unPR'd `feature/*` and `claude/*` branches (listed in section 5); `claude/local-multi-agent` not found on the remote.
- Whether 3.8C S2.0 was delivered in #792 (title does not say so).
- Phase 4.7 and 5.1 branch content; native Windows/Tauri behaviour; real-device mobile; screen-reader tests.
- ACTIVATED column reflects the tracker text, not a runtime inspection of a deployed system; no system is deployed or released.

## 9. Deliverable (slice) level reconciliation, four separate metrics (owner request)

Method and honesty limits. There is no machine-readable slice register. Slice counts below are the lead's-reading style estimates built from (i) the per-phase done/remaining lists of `docs/PROGRESS-REPORT-2026-12-11.md` (itself an estimate: "Remaining" ranges, midpoints used), (ii) merged PR titles named in `tools/roadmap/phases.js`, (iii) the open PRs #791-#794 and #775 (read from GitHub 2026-12-13), (iv) unPR'd branches which are NOT counted as implemented unless named in a PR or package (their content versus `main` is NOT VERIFIED). Denominator: the 29 incomplete coding phases listed in the table (the 42 roadmap phases minus the 11 fully activated 3.7A-3.11 minus 4.8 and 5.3). 4.8 is excluded because UI slice counts are Codex-tracked and NOT MEASURED; 5.3 is validation, not coding. The 24 complete phases are shown separately as a sensitivity (each counted as ONE unit, which understates them: they contain many PRs). Slice weights are equal (not effort-weighted). Percentages are therefore indicative (plus or minus about 10 points), not measurements.

Per-phase slice estimate. Dm = done and merged on main; Db = implemented in an open PR (#791-#794; delivered by Local or Cloud) but not merged; R = remaining coding slices (range midpoint). T = Dm + Db + R.

| Phase | Dm | Db | R | Notes (evidence) |
|---|---|---|---|---|
| 3.8C | 5 | 0 | 5 | PRs #515, #543, #627 and others; S2.0 onward open |
| 3.8D | 7 | 0 | 5 | #48, E1/E1b, A1-A3, E3 plan executor; E2a, E4, E5, revaluation open |
| 3.8E | 4 | 1 | 2 | movement report, subtotals, D1 fix; valuation in #791; cost-of-sales activation |
| 3.12 | 5 | 1 | 3 | #57, #66, #131, #139, 0072 (#787); Q3 = B branch; quota/scan code |
| 3.13 | 45 | 0 | 29 | 12-11 report: about 45 done, 26-32 remaining; NC branch status NOT VERIFIED |
| 3.14 | 11 | 0 | 5 | PA-1, PA-3, PA-4, PA-8, S6 |
| 3.15 | 11 | 0 | 4 | S1-S5 plus S6-S10 pure components (#750); S11 UI, S12, S6 register (new design), S3 skeletons (LW-M4) |
| 3.16 | 2 | 0 | 10 | S1 (#745) |
| 3.17 | 4 | 2 | 8 | R1-R3; R4/R5 in #792 |
| 3.18 | 2 | 0 | 6 | arithmetic, validator |
| 3.19 | 2 | 0 | 6 | state machine, register |
| 3.20 | 2 | 1 | 4 | logic, 0074; session manager in #794 |
| 3.21 | 2 | 1 | 3 | logic, 0073; run engine in #794 |
| 3.22 | 1 | 0 | 4 | logic |
| 3.23 | 3 | 0 | 8 | three engines; valuation counted in 3.8E |
| 3.24 | 1 | 1 | 3 | engine; endpoint in #793 |
| 3.25 | 0 | 0 | 7 | 6-8 per report |
| 3.26 | 1 | 1 | 4 | 0075 on main; lifecycle in #794 |
| 3.27 | 1 | 0 | 9 | M1; M2-M10 |
| 4.0 | 5 | 0 | 3 | V-7 scenarios, required e2e |
| 4.1 | 10 | 0 | 4 | S0-S3b, S5-S7; S8, S4, activation |
| 4.2 | 4 | 2 | 6 | S1, L2, L3a, L4a; L4b/L4c in #792; L5-L10 |
| 4.3 | 10 | 0 | 1 | slices 1-6, 8a-8d1; slice 7 cutover |
| 4.4 | 2 | 1 | 3 | plan, preflight/reader; apply engine in #791 |
| 4.5 | 2 | 0 | 9 | E1, E3; E2, E4-E11 |
| 4.6 | 3 | 0 | 3 | S1, S3, #785 batch; S2 and rest |
| 4.7 | 0 | 0 | 5 | S0-S4 per report |
| 5.1 | 1 | 0 | 3 | harness stage 1; stages 2-3 (plan in #794) |
| 5.2 | 3 | 0 | 3 | hardening 1+2, C-5 guard; SA-04/05 diffs, remaining findings |
| Total (29 phases) | 149 | 11 | 165 | T = 325 |

Phases 3.7A-3.11 and the 13 earlier phases are complete and not in the denominator (see sensitivity). Excluded as not slice-countable: 4.8 (Codex UI, NOT MEASURED) and 5.3.

### Four separate metrics (do not mix; none equals "phases activated")

| Metric | Numerator / denominator | Percent | Evidence and caveat |
|---|---|---|---|
| (a) IMPLEMENTATION: code exists anywhere (main + open PRs #791-#794) | (149 + 11) / 325 | about 49 percent | unPR'd branches excluded (NOT VERIFIED), so this is a lower bound on "code anywhere"; with the sensitivity (24 complete phases as 24 units) (160 + 24) / 349 = about 53 percent |
| (b) INTEGRATION: merged to main | 149 / 325 | about 46 percent | `origin/main` 65bcf3e6; sensitivity 173 / 349 = about 50 percent. Merged is not activated |
| (c) ACTIVATION: live behaviour enabled | about 24 / 325 | about 7 percent (about 10 percent if the 4.3 activated slices, UNKNOWN, are counted) | slices activated: 3.13 PR #200 (1), 3.14 accounts and presets (2), 3.12 early slices (about 3), 3.8E movement report (3), 4.0 CI gates (5), 4.1 S0-S3b (about 7), 5.2 live hardening (3). Sensitivity with 24 complete phases = (24 + 24) / 349 = about 14 percent. Nothing is released |
| (d) RELEASE READINESS | 0 of 7 gates fully met | 0 percent | gates: G1 slices independently reviewed AND hosted-CI green on the exact head (met for merged slices by policy, not audited; partial); G2 native Windows/Tauri evidence (V-1, V-2, V-3): not met; G3 installer clean install/upgrade on three deployment models (4.5): not met; G4 professional accounting validation (V-13, V-48, V-5, V-6, R-01): not met (no human sign-off exists); G5 load P95 on reference environment (5.1): not run; G6 independent security review and D-569 closure (5.2, 4.2): not met; G7 owner acceptance (5.3): not started |

For comparison, the phase-level count (24 complete of 55 = 43.6 percent) is NOT a coding-progress measure: it counts only phases that are both fully coded and activated, and has not moved since 2026-11-20 although about 160 further slices were implemented since then.

### Separated remaining work (what is NOT coding)

1. Remaining CODING: about 165 slices (range 140-185 per the 12-11 report; growth as designs land).
2. Review: one independent full-diff review per batch (Opus for accounting/security/architecture); about 14 batches at about 12 slices per batch (derived).
3. Hosted CI: about 35 minutes wall clock per batch cycle (measured, see `docs/WORKFLOW-METRICS.md`); not agent-hours.
4. Activation: owner decisions (D-214 posting open, D-569, activation of 0072-0075 not authorized, Q-FX, OQ-A/5k, CUTOVER-ACT, 4.3-ACT) and gate switches; calendar time depends on owner latency.
5. Owner SQL authorizations: 3.15 S6 new design revision hash, opening-balance SQL (3.27), 3.8C S2a/S2b, licensing tables, 0076 L4a design stage (per 12-11 report); protected diffs C-1/C-3/C-6.
6. PROFESSIONAL ACCOUNTING VALIDATION (external, calendar-bound, not agent work): V-13/V-48 professional review package, R-01 Syrian legal/IFRS evidence, V-5/V-6 terminology and educational sign-off. No human sign-off exists today.
7. Native and installer validation on Windows (owner machine/VM): V-1, V-2, V-3.

### Code-complete or nearly code-complete (coding remainder 3 or fewer slices; activation or validation outstanding)
3.8E (valuation in #791), 3.12 (Q3 = B + quota/scan code), 3.15 per plan (S11 UI, S12, S6 register still open: nearly code-complete only for the pure components), 3.21, 3.24, 4.3 (slice 7 only), 4.0 (V-7), 4.1 (S8 + S4), 4.4, 4.6, 5.1 (harness only; measurement impossible until functional completeness), 5.2. Complete and activated: 24 phases (section 2).
Genuinely unstarted (no code found anywhere): 3.25, 4.7 (branch NOT VERIFIED), 5.3 (acceptance); 3.16 is nearly unstarted (2 of 12 slices).
Dependency blockers by slice mass: D-214 and posting decisions gate about 60 of the 165 remaining slices (3.14-3.22 posting parts, 3.13 posting remainder), Q-FX gates 3.18 (6) and 3.24 mixed-currency, D-569 gates 4.2 activation, owner SQL gates 3.15 S6, 3.27 M2-M10 (9), 3.8C S2a/S2b. The 60 is a derived approximation (UNKNOWN exact).

## 10. Remaining effort in agent-hours (method and throughput basis)

Throughput basis from this repository (measured where stated): slice-level merges per day were never recorded per slice; the best evidence is `docs/PROGRESS-REPORT-2026-12-11.md` section 5/6 and `docs/PROGRESS-HISTORY.md` Table A: about 30 slice-level items merged on 2026-12-11 (lead's reading, includes backlog, not repeatable per day), old workflow about 4-8 phase slices per day (audit estimate), merged PRs per day 4-8 UTC (first-parent merges: 39 on 12-10, 10 on 12-11, 4 on 12-12, 29 on 12-13, measured, but PR count is not progress). Agent time per slice is NOT MEASURED. Capacity assumption (not measured): 4 productive agents x 12 productive hours = 48 agent-hours per calendar day, giving 8 / 4 / 2.5 agent-hours per slice for rates of 6 / 12 / 24 slices per day (the 12-11 report's conservative / expected / optimistic rates: 6-8, 12-15, 20-25).

| Forecast | Rate (slices/day) | Agent-hours per slice | Growth factor on 165 | Remaining coding (agent-hours) | Calendar days at 48 agent-h/day | Code-complete date from 2026-12-13 |
|---|---|---|---|---|---|---|
| Optimistic | 24 | 2.5 | 1.0 (165 slices) | about 410 | about 9 | about 2026-12-22 |
| Realistic | 12 | 4 | 1.15 (190 slices) | about 760 | about 16 | about 2026-12-29 |
| Conservative | 6 | 8 | 1.3 (215 slices) | about 1700 | about 36 | about 2027-01-18 |

Plus review overhead (about 3 agent-hours per batch x about 14 batches = about 40 agent-hours, derived) and CI-repair rework (NOT MEASURED; the 2026-12-13 batch #790 needed 2 hosted cycles, #792 needed 3 head SHAs). These rows are coding only. Functional activation, RC1 and production Release 1 depend on owner latency, professional accounting validation, native evidence and the D-569 re-review; they cannot be expressed in agent-hours and the prior calendar forecast (activation 2027-01-29, RC1 2027-02-12, Release 1 2027-03-15 expected) is neither confirmed nor refuted here: it is consistent with the code-complete dates above (2026-12-30 expected in the 12-11 report vs 2026-12-29 here), which is partly circular because the same rates are used. Treat all figures as order-of-magnitude (about plus or minus 50 percent), not precise.

## 11. Class mapping note (reconciles section 2 with `docs/PROGRESS-REPORTING-PROCEDURE.md` M1)
M1 classes at 2026-12-13 end of day reading: F 24; P 10 (3.8E, 3.12, 3.13, 3.14, 4.0, 4.1, 4.3, 4.5, 4.8, 5.2); MI 18 (3.8C, 3.8D, 3.15-3.24, 3.26 (0075 on main via #787, now merged), 3.27, 4.2, 4.4, 4.6, 5.1); RU 0; B 0; U 3 (3.25, 4.7, 5.3); total 55. Section 2 uses a different split (27 partial / 4 no production code) and is retained; the two agree on F 24 and on the three unstarted phases; 5.1 is MI in M1 and listed under "no production code" in section 2 because the tracker says "Not started".
