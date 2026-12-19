# Roadmap reconciliation 2026-12-13 (phase-by-phase, 55-phase baseline)

Basis: `origin/main` = `65bcf3e6` (PR #790 merged 2026-12-13 20:46Z); `tools/roadmap/phases.js` states; `docs/ROADMAP-BASELINE-55.md`; `docs/INTEGRATION-STATUS.md`; `docs/VERIFICATION-BACKLOG.md`; `docs/local-worker/BACKLOG.md` (branch `docs/local-worker-packages` and `docs/lw-m6-package`); GitHub REST (open PRs #775, #776, #791-#794; remote branch list; Actions runs). Section 17 (source verification of the 14 NOT VERIFIED phases, 2026-12-13) supersedes the numbers of sections 12 to 16 where they differ. Read-only analysis, no code changed. Anything not verifiable is written UNKNOWN or NOT VERIFIED. The phases.js state text is the tracker's own free text (last refreshed 2026-12-13 for several phases); where I could not cross-check it against code I say "per tracker".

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
| 3.8C | 14/17 | 82% | 82% | 29% | 0% | 14 | 0 | 3 | S1a-S5 merged incl. tracked posting behind the gate (default OFF); open S3c (OQ-1), S6 (OQ-5), reservations R (D-257); S3b, S4b have no route | Cloud (S3b/S4b routes, S3c, S6, R) | 8/14/31 | source-verified 2026-12-13, section 17 |
| 3.8D | 10/15 | 67% | 67% | 0% | 0% | 10 | 0 | 5 | E1-E3 executor, plan storage, snapshots merged internal and UNWIRED; CI journal writer, P, E4/E5 wiring, Q3 revaluation, Q4 conversion not built | Cloud only (Critical, Opus) | 12/23/52 | source-verified 2026-12-13, section 17 |
| 3.8E | 5/7 | 71% | 71% | 43% | 0% | 5 | 0 | 2 | valuation endpoint wiring = LW-M6 P2; cost-of-sales activation | Local (LW-M6 P2) | 5/9/21 | UNWIRED: StockValuationReport merged (#791), 0 refs in Hasm.Api, 5 test files |
| 3.12 | 6/9 | 67% | 67% | 33% | 0% | 6 | 0 | 3 | Q3=B code is MERGED (ancestor of main), no longer a branch | Cloud (security critical) | 8/14/31 | source-verified 2026-12-13, section 17 |
| 3.13 | 46/74 | 62% | 62% | 1% | 0% | 46 | 0 | 28 | family-level verification; S4d-6d merged (PR 471) not open; NC UI exists in shell; effects unregistered (production: purchase_order only) | Cloud; Codex for NC UI | 70/129/291 | source-verified 2026-12-13, section 17 |
| 3.14 | 10/15 | 67% | 67% | 47% | 0% | 10 | 0 | 5 | S1-S5 wired; S2b/S3b posting registered INERT (cash_posting_not_enabled, D-214); S6 completeness pass not evidenced; PA-1/3/4/8 owner | Cloud | 12/23/52 | source-verified 2026-12-13, section 17 |
| 3.15 | 11/15 | 73% | 73% | 0% | 0% | 11 | 0 | 4 | new S6 design revision + exact SQL hash (D-601..D-608, V-42..V-48); D-214 | Cloud (design/accounting); Local only skeleton/UI contract parts | 10/18/42 | LW-M4 S3 skeletons: delivered locally 4b1c8cde, NOT on origin; audit says they already existed on main: NOT VERIFIED, not counted |
| 3.16 | 3/12 | 25% | 25% | 0% | 0% | 3 | 0 | 9 | D-214; Q-S11/S13/S14, P-TERMS Q-PT-1..5 | Cloud; Local skeletons only | 22/41/94 | PARTIALLY: sales_order, delivery_note, sales_invoice, sales_return registered in SalesModel (S3 skeletons verified on main), inert, 0 refs in Hasm.Api |
| 3.17 | 6/14 | 43% | 43% | 0% | 0% | 6 | 0 | 8 | D-214 (voucher paths); Q-R3-9..13; V-12; statement endpoint = LW-M6 P3 | Local (statement, exports); Cloud (posting) | 20/37/83 | UNWIRED: CreditLimitEvaluator, CreditNoteSkeleton merged (#796), 0 refs in Hasm.Api |
| 3.18 | 2/7 | 29% | 29% | 14% | 0% | 2 | 0 | 5 | arithmetic UNWIRED; validator live; c-g not built (Q-FX) | Cloud after owner | 12/23/52 | source-verified 2026-12-13, section 17 |
| 3.19 | 4/8 | 50% | 50% | 12% | 0% | 4 | 0 | 4 | state machine, register 0071, policy UNWIRED; read endpoints live; links, entries, reports, screens not built | Cloud; Local (report) | 10/18/42 | source-verified 2026-12-13, section 17 |
| 3.20 | 5/8 | 62% | 62% | 0% | 0% | 5 | 0 | 3 | 0074 activation not authorized; B.8 conditions V-36/V-37 (D-587) | Cloud (accounting) / Local (adapters) | 8/14/31 | PARTIALLY: parsers (CAMT053, MT940, CSV), service, session manager UNWIRED; UI/endpoints/V-36 code open |
| 3.21 | 3/6 | 50% | 50% | 0% | 0% | 3 | 0 | 3 | 0073 on main; activation not instructed | Cloud / Local (scheduler) | 8/14/31 | UNWIRED: Recurring/RecurringRunEngine merged (#796), 0 refs in Hasm.Api |
| 3.22 | 1/5 | 20% | 20% | 0% | 0% | 1 | 0 | 4 | only ClearingBalanceReport (unwired) | Cloud | 10/18/42 | source-verified 2026-12-13, section 17 |
| 3.23 | 4/11 | 36% | 36% | 0% | 0% | 4 | 0 | 7 | HTTP surface = LW-M6 P1; (c)(e)(f)(g) blocked by D-214 / 3.16 activation | Local (LW-M6 P1); Codex UI | 18/32/73 | engine+export docs on main, unwired |
| 3.24 | 2/5 | 40% | 40% | 20% | 0% | 2 | 0 | 3 | Q-FX (mixed currency); OD-1 decided | Cloud | 8/14/31 | COMPLETE wired same-currency: AggregationEndpoints, Program.cs:168 MapAggregationEndpoints (#796) |
| 3.25 | 0/7 | 0% | 0% | 0% | 0% | 0 | 0 | 7 | 3.23 stable definitions exist; UI (d) is Codex | Local (LW-M6 P5 backend a,b,c,e); Codex (d) | 18/32/73 | NOT IMPLEMENTED: git grep ReportDesign in src and tests finds nothing |
| 3.26 | 2/6 | 33% | 33% | 0% | 0% | 2 | 0 | 4 | 0075 on main; renderer/barcode; UI Codex | Local / Codex | 10/18/42 | UNWIRED: PrintTemplates/* merged (#796), 0 refs in Hasm.Api |
| 3.27 | 4/13 | 31% | 31% | 0% | 0% | 4 | 0 | 9 | M1, M2a, M3, M4a pure and UNWIRED; M2b, M4b, M5-M11 not built (exact-SQL authorization) | Cloud (accounting critical) | 22/41/94 | source-verified 2026-12-13, section 17 |
| 4.0 | 9/10 | 90% | 90% | 90% | 0% | 9 | 0 | 1 | e2e-fullstack E2E-001..016, ui-geometry, desktop-build are required checks; V-7 preferences/guide scenarios open | Local (V-7 specs); Cloud | 2/5/10 | source-verified 2026-12-13, section 17 |
| 4.1 | 10/15 | 67% | 67% | 47% | 0% | 10 | 0 | 5 | S0-S4 live (S4 offline admin); S5a notices, S7a DR verifier UNWIRED; S6a flag inert; recovery workflow, emergency account, mfa-dr-reset, S8, AD not built | Cloud (security) | 12/23/52 | source-verified 2026-12-13, section 17 |
| 4.2 | 6/12 | 50% | 50% | 0% | 0% | 6 | 0 | 6 | D-569 activation blocker; D-595 decided | Cloud (security) | 15/28/62 | UNWIRED/INACTIVE: Licensing/Gate, State merged (#796); activation blocked D-569 |
| 4.3 | 10/13 | 77% | 77% | 0% | 0% | 10 | 0 | 3 | slices 1-6, 8a-8d1 merged (Hasm.Admin CLI); 7 cutover, 8d-2, 8d-3 not built; retention apply INACTIVE (D-137) | Cloud (critical) | 8/14/31 | source-verified 2026-12-13, section 17 |
| 4.4 | 3/6 | 50% | 50% | 0% | 0% | 3 | 0 | 3 | signing/release owner-reserved | Cloud | 8/14/31 |  |
| 4.5 | 4/11 | 36% | 36% | 0% | 0% | 4 | 0 | 7 | E1, E2 (WindowsServiceHost), E3, E4 layout-check merged; E5-E11 not built | Local (Linux-testable E-items); Cloud; owner VM | 18/32/73 | source-verified 2026-12-13, section 17 |
| 4.6 | 6/8 | 75% | 75% | 0% | 0% | 6 | 0 | 2 | S1, S3, S4, S5, S7 merged (Hasm.Admin), S6 unwired; S2, S8 open | Local / Cloud | 5/9/21 | source-verified 2026-12-13, section 17 |
| 4.7 | 0/5 | 0% | 0% | 0% | 0% | 0 | 0 | 5 | 3.17; open question 4.7-Q1; needs a migration (not authorized) | Cloud + Codex | 12/23/52 |  |
| 5.1 | 3/4 | 75% | 75% | 0% | 0% | 3 | 0 | 1 | seed, perf, baseline, soak harness merged (tooling); no real 60-minute run, reference environment unknown | Local (scripts) / Cloud | 2/5/10 | source-verified 2026-12-13, section 17 |
| 5.2 | 9/12 | 75% | 75% | 50% | 0% | 9 | 0 | 3 | SA-01/02/03/06/07/12 live; SA-08 header via preview/sidecar; SA-09/10 strict-mode only; SA-04, SA-05, independent review open | Cloud (Opus) | 8/14/31 | source-verified 2026-12-13, section 17 |

Phases outside the slice table: the 24 complete phases (13 earlier + 3.7A-D, 3.8A, 3.8B, 3.9A-C, 3.10, 3.11): implementation 100 %, integration 100 %, activation 100 % (nothing released), release readiness 0 % (gates G2-G7 unmet; native, installer, professional accounting validation absent); remaining agent-hours 0 coding. 4.8 localization/UX: slice counts are Codex-tracked and NOT MEASURED, so no percentages are given (tracker: partial; open: #775 Wave 3 draft, F1-F6 `codex/ui-f1-f6`, V-51); agent-hours NOT MEASURED. 5.3 acceptance: 0 % implemented; not coding; depends on everything; owner reserved.

### 12.3 Executive summary (slice basis over the 29 incomplete coding phases, T = 325)
| Metric | Value | Denominator / evidence |
|---|---|---|
| Overall implementation (code exists on main or in PR #796 / reviewed branch) | 161 / 325 = 49.5 % (sensitivity with the 24 complete phases as 24 units: 185 / 349 = 53.0 %) | 152 merged + 9 not merged; unPR'd tooling and NC S7 excluded |
| Integration (on main) | 152 / 325 = 46.8 % (sensitivity 176 / 349 = 50.4 %) | `origin/main` `1ecefbaa` |
| Activation (live behaviour) | about 24 / 325 = 7.4 % (sensitivity 48 / 349 = 13.8 %) | tracker; 4.3 UNKNOWN counted 0 |
| Release readiness | 0 of 7 gates (0 %) | section 9 gates |
| Phases fully completed (implementation 100 % AND integration 100 % AND activated) | 24 | |
| Nearly completed (implementation >= 80 %, not complete) | 1: 4.3 (91 %, slice 7 cutover missing; activation owner-gated) | threshold applied mechanically to the table above |
| Partially completed (0 % < implementation < 80 %) | 27: 3.8C, 3.8D, 3.8E, 3.12, 3.13, 3.14, 3.15, 3.16, 3.17, 3.18, 3.19, 3.20, 3.21, 3.22, 3.23, 3.24, 3.26, 3.27, 4.0, 4.1, 4.2, 4.4, 4.5, 4.6, 5.1, 5.2 (26 by slice percentage) + 4.8 (tracker, no percentage) | 26 computed + 4.8 |
| Genuinely unstarted (implementation 0 %) | 3: 3.25, 4.7, 5.3 | 3.25 backend starts in LW-M6 P5 |
| Total | 24 + 1 + 27 + 3 = 55 | |
Closest to done in coding terms (>= 70 %): 4.3 (91 %), 3.15 (73 %, pure components only, register and UI open), 3.8E (71 %, valuation unwired), 4.1 (71 %), 3.14 (69 %), 3.12 (67 %).

## 13. Prioritized remaining-work plan
Priority is by (a) unblocks the most slices, (b) not owner-gated, (c) risk. Owner/accounting items are listed separately so that coding is not idle.
1. Merge Batch D (#796) after exact-head CI and `verify-head`; then keep `main` and the open Local branches reconciled (Cloud). Unblocks 7 slices and the registry bookkeeping chain.
2. LW-M6 (active, Local): HTTP surface and export for existing engines (3.23, 3.8E, 3.17 statement, 3.19 report; about 8 to 12 slices incl. P1-P4), 3.25 designer backend (4 of 7 slices; UI is Codex), V-7 specs. Codex then builds the report pages and designer UI on the contracts in `docs/api-contracts/`.
3. Cloud, not owner-gated: 3.12 Q3=B code and quota/scan remainder, 4.6 remaining slices, 5.2 policy slices (D-596, V-39) and independent review, 4.1 S8/S4 and S5 mark-read (D-597), 4.3 slice 7 is owner-gated (4.3-ACT), 4.0 V-3.. required e2e, 3.13 remaining non-5k slices.
4. Local-eligible after LW-M6: 4.5 Linux-testable E-items, 4.6 operations slices, 5.1 stage 2/3 scripts, 3.20 adapters (XLSX/MT940/CAMT), 3.21 scheduler wiring, 3.26 renderer/barcode backend.
5. Codex: #775 Wave 3 review and merge, V-51 F1-F6, NC D1 frontend, report pages, designer UI, 4.8 parity audit.
6. Owner-gated (ask once, work continues elsewhere): D-214 (posting) and the S6 design revision with exact SQL hashes, Q-FX, D-569 plus independent security re-review, 3.27 opening-balance SQL, 3.8D contract, 4.3-ACT/CUTOVER-ACT, activation instructions for 0072-0075, professional accounting validation package (V-13/V-48, R-01), final acceptance.
7. Last: 5.1 load measurement (needs functional completeness), 5.3.

Critical release dependencies (unchanged from section 6, reordered by calendar risk): professional accounting validation and owner accounting decisions (calendar, not agent time), D-569 re-review, native Windows evidence and installer (V-1/V-2/V-3, 4.5), release identity (V-10/V-11/V-50), then 5.1/5.2/5.3.

Tasks by actor. Claude Local (non-posting, no migration, non-security, test-composition work): LW-M6, 4.5 E-items, 4.6, 5.1 scripts, 3.20/3.21/3.26 backend remainder, report exports. Claude Cloud: anything migration-bearing or protected, accounting policy and posting (3.13-3.22), security (3.12, 4.1, 4.2, 4.3, 5.2), integration, independent reviews (Opus for Critical), hosted CI. Codex: all UI/UX (4.8, report pages, designer UI, NC UI, Wave 3, F1-F6) and its geometry/visual tests.

## 14. Forecasts: method, measured basis and uncertainty

Measured inputs (all read 2026-12-13):
- Local package delivery, from commit timestamps (Local reports no wall clock: `docs/evidence/lw-m1/METRICS.md`: "Wall-clock: not available"; tokens/cost NOT AVAILABLE; owner interventions 0). Assignment file first committed to launch of last Local commit: LW-M1 about 2.4 h (16:31Z to 18:56Z, 3 slices, 58 tests added, 29 files), LW-M2 about 0.5 h (19:10Z to 19:40Z, 3 slices, 105 tests added), LW-M3 about 1.4 h (19:31Z to 20:56Z, 3-4 slices, 3138 lines). These are UPPER/LOWER bounds only: the assignment commit may precede or follow the real launch and commits are batched. Mean about 1.4 h per package, about 0.5 h per slice of Local coding (n = 3, packages deliberately chosen as tractable engine/skeleton work; not representative of accounting-critical slices).
- Cloud integration after delivery: LW-M1 delivered 18:56Z, PR #791 opened 20:21Z, merged 21:24Z (about 2.5 h delivery to merge, MEASURED; includes two Opus reviews, fixes and one 31.7-min hosted cycle); LW-M2 delivered 19:40Z, PR #792 20:39Z, then folded into Batch D #796 (open); LW-M3 delivered 20:56Z, PR #794 21:14Z, folded into #796.
- Hosted CI cycle: 25.2 and 31.1 min Backend wall (`docs/WORKFLOW-METRICS.md`).
- Merged additions on main per day (MEASURED `git log --first-parent -m --shortstat`, lines added incl. docs/tests, not slices): 12-11 10 merges +33,070 lines; 12-12 4 merges +12,240; 12-13 31 merges +40,728 (UTC/Vienna boundary caveat). Slices per day were never recorded: 12-11 about 30 (lead's reading, includes backlog); NOT MEASURED otherwise.

Method. Remaining coding R = 164 slices. Cloud/Codex-only slices and Local-eligible slices are separated: Local-eligible = about 32 (DERIVED by counting slices that LW-M6, the backlog and the audit mark as non-posting, migration-free and non-security: 3.23 7, 3.25 backend 4, 3.8E 2, 3.17 3, 3.19 3, 4.5 3, 4.6 3, 5.1 3, 4.0 3 = 31, rounded to 32). The remaining 132 slices are Cloud (including owner-gated slices that can only be coded inert); Codex UI slices are not in R (NOT MEASURED).

Local agents (32 slices, packages of 3 slices, about 11 packages):
| Scenario | 1 Local agent: Local time | 4 Local agents: Local time | Cloud review/integration (serial, per consolidated batch of about 3 packages, about 2.5 h each, about 4 batches) | Wall clock estimate |
|---|---|---|---|---|
| Optimistic (0.5 h per package, the LW-M2 pace) | about 6 h | about 1.5 h | about 10 h | 1 agent about 10-12 h; 4 agents about 10 h (review-bound) |
| Realistic (1.4 h per package, the measured mean) | about 15 h | about 4 h | about 10 h | 1 agent about 15-20 h; 4 agents about 10-12 h (review-bound) |
| Conservative (2.4 h per package, the LW-M1 pace, plus one re-delivery per two packages) | about 26 h + about 13 h rework = 39 h | about 10 h | about 14 h (more fix rounds, CI re-runs) | 1 agent about 40-50 h; 4 agents about 16-20 h |
Reading: four Local agents shorten Local coding by about 4x only if file ownership never overlaps and PostgreSQL test capacity (2 workers by policy) is not the limit; the serial Cloud review/CI integration is the bottleneck, so the realistic gain of 4 over 1 agent is about 1.5-2x wall clock, not 4x. Local PG test capacity is NOT MEASURED for four agents (owner-reported single run 158 s test, 285 s wall).

Cloud (lead plus up to 4 subagents; 132 slices + review/CI work). Rates (slices/day, whole Cloud team of 4 productive agents): optimistic 24 (about 80 % of the one measured 12-11 reading of about 30), realistic 12, conservative 6 (the audit's old-workflow 4-8/day). Growth factors 1.0 / 1.15 / 1.3 on 132 slices:
| Scenario | Remaining Cloud coding | Days at that rate | Code-complete date if started 2026-12-14 |
|---|---|---|---|
| Optimistic | 132 slices | about 5.5 days | about 2026-12-19 |
| Realistic | about 152 slices | about 12.7 days | about 2026-12-26 |
| Conservative | about 172 slices | about 28.6 days | about 2027-01-12 |
Whole-project coding agent-hours (all 164 slices at 2.5 / 4.6 / 10.4 h): about 410 / 754 / 1,706 agent-h; with Local taking 32 slices at its measured 0.5 h per slice plus review overhead the Cloud share falls to about 330 / 600 / 1,400 agent-h (derived: 132 x rate). Review overhead about 3 agent-h per batch, 14 batches, about 40 agent-h, not included above.

Uncertainty: plus or minus 50 % on every figure; n = 3 Local packages; 12-11 rate is a single lead's reading; slices are equal-weighted (3.13 and 3.15 slices are larger than 4.6 slices); coding dates ignore owner latency. Owner decisions, hosted CI waits (about 25-32 min per cycle), professional accounting validation and native evidence are calendar-bound, are not reducible by agent count and are excluded; the production Release 1 date therefore cannot be derived from these numbers (NOT FORECASTABLE from repository evidence).

## 15. NOT VERIFIED additions
Hosted CI of PR #796; LW-M4 object `4b1c8cde` (not in this clone); contents of `docs/review-batch-d` (read only via the PR body); LW-M6 P1-P6 delivery (none yet); activated slice counts of 4.3; whether `claude/nc-s7-cheques` is already covered by merged work; Local wall-clock (no data).

## 16. Refresh against `origin/main` `152851e2` (PR #796 Batch D merged 2026-12-13 22:27Z); supersedes sections 12-15 numbers where they differ

### 16.1 Batch mapping (merge history, first-parent)
Labels "Batch A", "Batch B", "Batch C" do not exist in the repository (only "Batch D": branch `claude/batch-d`, `docs/review-records/batch-d-merge-notes.md`; earlier consolidated batches are numbered 1-10 and named by content). Mapped to PR numbers for 2026-12-13: Batch D = #796 (`152851e2`; integrates LW-M2 + 324 aggregation + LW-M3 + docs, replaces #792-#794); consolidated integrations before it: #791 LW-M1 (`17273f7e`), #790 C-5 guard + Lows (`65bcf3e6`), #787 migrations 0072-0075 (`0ac1236a`), #785 batch 4.6 (`46928e10`), #786 (`cb05e469`); tooling #795 local PostgreSQL runner (`1ecefbaa`). Open: #775 Codex Wave 3 draft (`894b1f99`), #776 validation only (never merge). Codex branches unchanged: `codex/ui-f1-f6` `c6ca446c`, `codex/nc-d1-frontend` `66da210a`, `codex/ui-mod-wave1` `f18559363`, `codex/privileged-approval-read-design`. Cloud branches: `claude/local-broker-b0` `c0e69fa6` (reported approved by Opus; reviews not re-read by me), `claude/local-multi-agent` `72ce8e16` (round-3 fixes reported in progress by the lead, not on origin yet beyond this head), `claude/lw-m6-launch` `8dd5f1c3`, `claude/nc-s7-cheques` `e9968ac0`; `docs/cloud-next-tasks`: no such ref on origin at read time (NOT VERIFIED). Local deliveries on origin: `local/LW-46`, `LW-47`, `LW-M1`, `LW-M2`, `LW-M3` only (all merged via #791, #796 or earlier batches); `local/LW-M6`: none on origin (NOT VERIFIED / not delivered); LW-M4 `4b1c8cde`: not on origin. These tooling branches are not roadmap slices and are not counted.

### 16.2 Corrections from SOURCE-CODE evidence (git grep / file listing on `152851e2`, not tracker labels)
Class vocabulary as in `docs/PRE-ASSIGNMENT-AUDIT.md`. "api = 0" means `git grep <class> src/backend/Hasm.Api` is empty.
| Area | Source evidence | Class | Effect on counts |
|---|---|---|---|
| 3.24 aggregation | `Hasm.Api/Company/AggregationEndpoints.cs`, `Program.cs:168 app.MapAggregationEndpoints();`, `Reporting/AggregationReport.cs`, 2 test files | COMPLETE (same currency; mixed currency refused) and reachable | Dm +1, activation +1 (reachable in the production composition; nothing released) |
| 3.20 bank reconciliation | `BankReconciliation/`: `Camt053Parser`, `Mt940Parser`, `CanonicalCsvParser`, `StatementSheetMapper`, `StatementMatcher`, `BankReconciliationService`, `ReconciliationSessionManager`, `ReconciliationSessionRules`; 7 test files; api = 0 | PARTIALLY IMPLEMENTED, engine UNWIRED | OLD count missed the adapters (3.20c merged 12-12) and the service: Dm 2 -> 5 (logic, 0074, adapters, service, session manager), R 4 -> 3 (endpoints/UI, adjustment documents, V-36 conditions code); T 7 -> 8 |
| 3.21 recurring | `Recurring/RecurringRunEngine`, `RecurrenceSchedule`, `RecurringRunLedgerService/Store`; api = 0 | UNWIRED | Dm +1 (run engine, was Db) |
| 3.26 print templates | `PrintTemplates/PrintTemplateLifecycle`, `PrintTemplateRendering`, `PrintTemplateService`; api = 0 | UNWIRED (rendering class exists: remaining renderer/barcode scope may be smaller; NOT VERIFIED) | Dm +1 (was Db) |
| 3.17 R4/R5 | `Receivables/CreditLimitEvaluator`, `CreditNoteSkeleton`, `ReceivableCreditLimitCheck`; api = 0 | UNWIRED | Dm +2 (were Db) |
| 4.2 L4b/L4c | `Licensing/Gate/CountedActionGate`, `OverLimitSelection`, `TrialFloorReconciler`, `LicenceStatusProjection`, `State/TrialCounter`, `LicenceStateService`; no `LicenceGate` class by that name; api = 0 | UNWIRED/INACTIVE (activation blocked D-569) | Dm +2 |
| 3.16 sales S3 skeletons | `Sales/SalesModel.cs` registers `sales_order`, `delivery_note`, `sales_invoice`, `sales_return`; `Sales/SalesDocumentService.cs`, 3 test files; api = 0 | PARTIALLY IMPLEMENTED (document skeletons inert, no HTTP surface) | Dm 2 -> 3, R 10 -> 9 (T unchanged); avoids double-counting LW-M4's S3 skeleton scope: LW-M4 (not on origin) adds nothing countable |
| 3.15 purchasing | `PurchaseModel.cs` registers `purchase_order`, `goods_receipt`, `supplier_invoice`, `purchase_return`; `GrniRegister`, `LandedCostAllocation`, `SupplierInvoiceClearing`, `DirectSupplierInvoice`, `PurchaseReturnPlanner`; api = 0 | PARTIALLY IMPLEMENTED, inert | unchanged (S1-S10 already counted) |
| 4.6 | `Diagnostics/LogRedactor` (S1), audit export (S3), `SupportBundle` + `SupportBundleSections` (S5), `Alerts/AlertChannel` + `SmtpAlertSender` (S6), `KeyRotationCheck` (S7); plan has S1-S8 (`docs/PHASE-4.6.md`) | PARTIALLY IMPLEMENTED | Dm 3 -> 5, R 3 (S2, S4, S8), T 6 -> 8 |
| 3.8E valuation | `Inventory/StockValuationReport.cs`, 5 test files, api = 0 | UNWIRED | no change from section 12 (Dm 5) |
| 3.23 endpoints | engines `LedgerReportService.BranchSummaryAsync/CostCenterSummaryAsync`, `TaxReport.cs`, `OperationalReportDocuments.cs`; api = 0 | UNWIRED (LW-M6 P1 not delivered) | no change |
| 3.25 designer | `git grep ReportDesign` finds nothing in `src` or `tests` | NOT IMPLEMENTED | no change |
| 4.4 apply engine | `Updates/UpdateApplyEngine`, `UpdateApplyJournal`, `UpdateStaging`; api = 0, 1 test file | UNWIRED | no change (Dm 3) |
| 3.12 Q3=B | branch only (`claude/312-q3b-legacy-unscanned`, no PR) | IN PROGRESS (branch, not on main) | Db 1 (only remaining not-merged slice) |
Superseded by section 17: the 14 phases listed here as "not re-grepped" (3.8C, 3.8D, 3.13, 3.14, 3.18, 3.19, 3.22, 3.27, 4.0, 4.1, 4.3, 4.5, 5.1, 5.2) were source-verified on 2026-12-13 against `152851e2`; their rows in section 12.2 are rewritten. The remark about the Cash directory still holds: posting stays closed by D-214.

### 16.3 Recalculated metrics and diff versus `2455e7ba`
Slice table (section 12.2, rows updated in place): Dm 165, Db 1, R 162, T 328 (the previous T = 325 grew by 3 because source evidence added three real slices: 3.20 adapters + service (net +1) and 4.6 S5/S6/S7 recount (net +2)).
| Metric | At `2455e7ba` (main `1ecefbaa`) | Now (main `152851e2`) | Change |
|---|---|---|---|
| Merged slices Dm / T | 152 / 325 = 46.8 % | 165 / 328 = 50.3 % | +13 slices (8 from #796, 5 from source-evidence corrections) |
| Implementation (Dm + Db) / T | 161 / 325 = 49.5 % | 166 / 328 = 50.6 % | +1.1 points |
| Integration | 46.8 % | 50.3 % | +3.5 points |
| Activation | 24 / 325 = 7.4 % | 25 / 328 = 7.6 % | +1 (aggregation endpoint reachable) |
| Release readiness | 0 of 7 gates | 0 of 7 gates | none (hosted CI green on #796 head, `verify-head` result NOT VERIFIED by me; native/installer/accounting/load/security/owner unmet) |
| Sensitivity incl. 24 complete phases as units | 53.0 / 50.4 / 13.8 % | 54.0 / 53.7 / 13.9 % | |
| Remaining slices R | 164 | 162 | -2 net (R was reduced by 8 delivered slices in #796 only as Db, not R: the R change comes from 3.16 S3 (-1) and 3.20 (-1)) |
| Remaining agent-hours o / r / c | 410 / 754 / 1,706 | 405 / 745 / 1,685 | about -1 % |
| Phase classes | 24 / 1 / 27 / 3 | 24 / 1 / 27 / 3 | unchanged: 4.3 91 % nearly complete; 3.20 and 4.6 now 62 %, 3.16 25 %, 3.17 43 %; still unstarted 3.25, 4.7, 5.3 |
| Cloud-only slices (162 - 32 Local-eligible) | 132 | 130 | |
| Cloud forecast (days at 24 / 12 / 6 slices per day, growth 1.0 / 1.15 / 1.3) | 5.5 / 12.7 / 28.6 days: 2026-12-19 / 12-26 / 2027-01-12 | 5.4 / 12.5 / 28.2 days: about 2026-12-19 / 12-26 / 2027-01-11 | within rounding |
| Local 1 vs 4 agents (32 slices) | unchanged: 10-12 / 15-20 / 40-50 h vs about 10 / 10-12 / 16-20 h | unchanged; no new Local delivery (LW-M6 not delivered, LW-M4 not on origin); measured Local pace stays n = 3 | |
Honesty notes: the movement is small because #796's slices were already counted as Db (Dm/Db moves with no change to implementation %), and corrections from source evidence are partial (14 phases were not re-grepped); every slice remains equally weighted; about plus or minus 50 %. Phase-level counts (24 complete of 55) and release readiness did not change.

### 16.4 Batch D delivery metrics
PR #796 opened 21:47:14Z, merged 22:27:01Z (39.8 min); one hosted cycle on the single head `a40adf27`: Backend 27.7 min, E2E full-stack 15.8 min, Merge gate 28.5 min (details and shard times in `docs/WORKFLOW-METRICS.md`).

## 17. Source verification of the 14 phases marked NOT VERIFIED (main `152851e2`, 2026-12-13); supersedes sections 12.3, 13 and 16.3 numbers where they differ

### 17.1 Method, stamp and limits
- Procedure: the permanent pre-assignment implementation audit (`docs/PRE-ASSIGNMENT-AUDIT.md` and `scripts/ops/pre-assignment-audit.js` on `origin/docs/pre-assignment-audit`): for each phase the slices come from `docs/PHASE-<id>.md` and its design/plan documents, `tools/roadmap/phases.js` and section 12.2; then for each slice `git grep` on `origin/main` for production classes, endpoints and DI registrations in `Hasm.Api` and `Hasm.Admin`, tests, migrations (`tools/schema`), error codes; classes: NOT IMPLEMENTED, PARTIALLY IMPLEMENTED (PARTIAL), IMPLEMENTED BUT UNWIRED, IMPLEMENTED BUT INACTIVE, IN PROGRESS, COMPLETE. "Live" (activated) means reachable in the production composition and enabled by default; nothing is released.
- Unmerged work: 44 `feature/*`, `claude/*`, `codex/*` and `local/*` branches that name these phases were diffed against `origin/main` (`git diff main...ref`, scope `src tests tools/schema tools/loadtest`): every one has merge-base equal to its tip (fully contained in `main`, no unmerged work) except `claude/nc-s7-cheques` (5 files: Notification Center cheque alert source, IN PROGRESS, 3.13-NC S7 / 3.19 f) and `codex/ui-f1-f6` (60 UI files, 4.8). The only open PRs are #775 (Codex Wave 3 UI, 3.19 g / 4.8) and #776 (validation only, never merge). `feature/phase-3-13-s4d3-5h-effect` has no merge base in the shallow clone (NOT VERIFIED). No Local worker had an active reservation on these 14 phases in `docs/COORDINATION.md` at the time (not re-read; LW-M6 is the only active Local package and does not overlap).
- Limits: the clone is shallow (history from the PR 701 graft), so "short SHA of the last change" shows the graft merge `452de585` for older files; the PR number in code comments or the tracker is the reliable pointer. Slices are equally weighted, counts are of slice rows as defined in each phase's own plan (3.13 is verified at family level, 74 slices not individually re-enumerated: NOT VERIFIED per slice). Nothing here was run against PostgreSQL, a native Windows host, or hosted CI.
- Machine-readable evidence: `docs/roadmap-evidence.json` (phase -> slices -> class -> evidence with `path:line @sha`, plus planned names and watch prefixes). Incremental refresh: `node scripts/ops/roadmap-evidence-refresh.js --base <stamp sha> [--ref origin/main]` re-greps only slices whose evidence files, watch prefixes or (for wired slices) `Hasm.Api`/`Hasm.Admin` changed since the base, and flags drift; unit tests `scripts/ops/tests/roadmap-evidence-refresh.test.js` (`node --test`). It reports candidates; a human edits the class and the counts below.

### 17.2 Revised slice counts for the 14 phases (diff versus `fdf617f6`)
Dm = implemented and merged on `main` (all of it: there is no unmerged implemented work for these phases, so Db = 0 and implementation = integration); R = remaining; Live = activated. Of Dm, the wiring status is shown separately (17.3).
| Phase | Old Dm/T (R) | New Dm/T (R) | Change | Old / new Live | Main correction |
|---|---|---|---|---|---|
| 3.8C | 5/10 (5) | 14/17 (3) | Dm +9, T +7 | 0 / 5 | S2a-S5 are merged (ledger 0056/0057, tracked receipts/issues/transfers/reversal, expiry, stocktake count 0063, reassignment 0061, trace reads and shared UI); tracked posting is behind the per-company gate (default OFF) |
| 3.8D | 7/12 (5) | 10/15 (5) | Dm +3, T +3 | 0 / 0 | executor E1-E3, plan storage, snapshots merged but internal and unwired; CI/P/E4-E5/Q3/Q4 not built |
| 3.13 | 45/74 (29) | 46/74 (28) | Dm +1 | 1 / 1 | S4d-6d merged (PR 471, 2026-12-04), tracker said open; family-level only |
| 3.14 | 11/16 (5) | 10/15 (5) | Dm -1, T -1 | 2 / 7 | slices re-enumerated (S1-S6 plus PA-1..PA-8 minus deferred PA-6); S1-S5 wired and live, posting S2b/S3b INERT (D-214) |
| 3.18 | 2/8 (6) | 2/7 (5) | T -1 | 0 / 1 | a-g per the phase plan; arithmetic unwired, validator live |
| 3.19 | 2/8 (6) | 4/8 (4) | Dm +2 | 0 / 1 | register 0071, policy service and cheque read endpoints exist (plan doc status table is stale) |
| 3.22 | 1/5 (4) | 1/5 (4) | none | 0 / 0 | confirmed: only the pure clearing report |
| 3.27 | 1/10 (9) | 4/13 (9) | Dm +3, T +3 | 0 / 0 | M1, M2a, M3, M4a pure and merged, all unwired; M2/M4 split into a/b |
| 4.0 | 5/8 (3) | 9/10 (1) | Dm +4, T +2 | 5 / 9 | e2e-fullstack (16 scenarios), ui-geometry, desktop-build are required checks; only V-7 remainder open |
| 4.1 | 10/14 (4) | 10/15 (5) | T +1 | 7 / 7 | S5a/S7a unwired, S6a inert flag; recovery workflow, emergency account, mfa-dr-reset, S8, AD not built |
| 4.3 | 10/11 (1) | 10/13 (3) | T +2 | 0 / 0 | slice 7, S8d-2 and S8d-3 remain: 77 %, no longer "nearly complete" |
| 4.5 | 2/11 (9) | 4/11 (7) | Dm +2 | 0 / 0 | E2 `WindowsServiceHost` and E4 layout logic merged |
| 5.1 | 1/4 (3) | 3/4 (1) | Dm +2 | 0 / 0 | seed, perf baseline, soak harness merged (tooling, no real run) |
| 5.2 | 3/6 (3) | 9/12 (3) | Dm +6, T +6 | 3 / 6 | per-finding enumeration SA-01..SA-12, SA-04/05, review |
| **Sum** | **105/197 (92)** | **136/219 (83)** | **Dm +31, T +22, R -9** | **18 / 37** | |

Spill-over corrections found while checking branches and wiring (phases outside the 14, counted in the totals below): 3.12 Q3=B code is an ancestor of `main` (branch `claude/312-q3b-legacy-unscanned` fully merged; `AttachmentService.cs` returns `attachment_quarantined` for unscanned legacy files): Db 1 -> Dm (+1, Db -1). 4.6 S4 (`audit-retention-report`, `audit-retention-preview`, `audit-copy` in `Hasm.Admin`, `Audit/AuditExportCommands.cs`) is merged: Dm +1, R -1 (S2 and S8 remain). 4.4 apply/rollback is reachable through `Hasm.Admin update-apply|update-rollback|update-status` with ports null (refuses `update_apply_not_wired`): class INACTIVE, not UNWIRED; no count change.

### 17.3 Class distribution of the 219 slices of the 14 phases
Counts are slice rows (3.13 as 46 merged-family + 28 remaining). Live = activated.
| Phase | COMPLETE | INACTIVE | UNWIRED | PARTIAL | NOT IMPLEMENTED | Live |
|---|---|---|---|---|---|---|
| 3.8C | 5 | 7 | 2 | 0 | 3 | 5 |
| 3.8D | 0 | 0 | 10 | 0 | 5 | 0 |
| 3.13 | mixed (46 merged: effects and registries exist but are unregistered; 1 live) | | | | 28 | 1 |
| 3.14 | 7 | 3 | 0 | 1 | 4 | 7 |
| 3.18 | 1 | 0 | 1 | 0 | 5 | 1 |
| 3.19 | 1 | 0 | 3 | 0 | 4 | 1 |
| 3.22 | 0 | 0 | 1 | 0 | 4 | 0 |
| 3.27 | 0 | 0 | 4 | 0 | 9 | 0 |
| 4.0 | 9 | 0 | 0 | 1 | 0 | 9 |
| 4.1 | 7 | 1 | 2 | 1 | 4 | 7 |
| 4.3 | 9 | 1 | 0 | 0 | 3 | 0 (operator CLI present; automatic operation owner-gated, 4.3-ACT) |
| 4.5 | 4 | 0 | 0 | 0 | 7 | 0 |
| 5.1 | 3 | 0 | 0 | 0 | 1 | 0 (tooling only) |
| 5.2 | 6 | 3 | 0 | 0 | 3 | 6 |
Genuinely missing functionality (NOT IMPLEMENTED plus the missing part of PARTIAL): 83 slices (3.13 28, 3.27 9, 3.8D 5, 3.14 5, 3.18 5, 4.1 5, 3.19 4, 3.22 4, 3.8C 3, 4.3 3, 5.2 3, 4.5 7, 4.0 1, 5.1 1). Code awaiting wiring, integration or activation (merged): 38 slice rows in these 14 phases (23 UNWIRED, 15 INACTIVE) plus the 3.13 merged family (46, mostly unregistered effects); the list with file, missing piece, blocker and actor is `docs/UNWIRED-INVENTORY-2026-12-13.md`.

### 17.4 Executive totals (29 incomplete coding phases plus spill-over), diff versus `fdf617f6` (main `152851e2`, section 16.3)
| Metric | At `fdf617f6` | Now | Change |
|---|---|---|---|
| Slice denominator T | 328 | 350 | +22 (re-enumeration of 3.8C +7, 3.8D +3, 3.27 +3, 4.3 +2, 4.0 +2, 4.1 +1, 5.2 +6; 3.14 -1, 3.18 -1) |
| Merged slices Dm | 165 | 198 | +33 (14 phases +31, 3.12 +1, 4.6 +1) |
| Implemented but not merged Db | 1 | 0 | -1 (3.12 Q3=B is merged) |
| Remaining R | 162 | 152 | -10 (14 phases -9, 4.6 -1) |
| Implementation (Dm + Db) / T | 166 / 328 = 50.6 % | 198 / 350 = 56.6 % | +6.0 points |
| Integration (on main) | 165 / 328 = 50.3 % | 198 / 350 = 56.6 % | +6.3 points |
| Activation (live in the production composition) | 25 / 328 = 7.6 % | 44 / 350 = 12.6 % | +19 slices, +5.0 points: about 2/3 from stricter source reading (3.14 S1-S5 and PA-2/PA-7 are live reads/drafts and rules, 3.8C S5, 5.2 hardening, 4.0 CI gates), not new releases |
| Release readiness | 0 of 7 gates | 0 of 7 gates | none |
| Sensitivity incl. the 24 complete phases as units (impl / integ / activation) | 54.0 / 53.7 / 13.9 % | 59.4 / 59.4 / 18.2 % | |
| Phase classes complete / nearly (>= 80 %) / partial / unstarted | 24 / 1 / 27 / 3 | 24 / 2 / 26 / 3 | 4.3 leaves "nearly" (10/13 = 77 %); 3.8C (14/17 = 82 %) and 4.0 (9/10 = 90 %) enter it |
| Remaining agent-hours (R x 2.5 / 4.6 / 10.4 h per slice) | 405 / 745 / 1,685 | 380 / 699 / 1,581 | -25 / -46 / -104 (-6 %) |
| Local-eligible slices | 32 | 26 | 4.0 -2, 5.1 -2 (done by source), 4.6 -1 (S4 merged), 3.19 and others unchanged; derivation: 3.23 7, 3.25 4, 3.8E 2, 3.17 3, 3.19 3, 4.5 3, 4.6 2, 5.1 1, 4.0 1 |
| Cloud-only slices | 130 | 126 | -4 |
| Cloud forecast (24 / 12 / 6 slices per day; growth 1.0 / 1.15 / 1.3), from 2026-12-14 | 5.4 / 12.5 / 28.2 days: about 12-19 / 12-26 / 2027-01-11 | 5.3 / 12.1 / 27.3 days: about 2026-12-19 / 12-26 / 2027-01-10 | within rounding |
| Local 1 vs 4 agents | 10-12 / 15-20 / 40-50 h vs about 10 / 10-12 / 16-20 h | proportionally 26 instead of 32 slices (about -19 %): about 8-10 / 12-16 / 32-40 h (1 agent) | review/CI bound, as before |
Honesty notes: the activation gain and part of the T growth are re-enumeration, not new work (3.8C and 5.2 were coarsely counted before); the +33 Dm is mostly work that already existed on `main` but the tracker did not credit. Still equal-weighted slices, +/- 50 %, n = 3 Local packages. Owner decisions, hosted CI waits, professional accounting validation and native evidence remain calendar-bound.

### 17.5 Tracker and document statements the source does not support
Overclaims (tracker says more is done or live than the source shows):
1. 4.3 "nearly complete" (91 %): slice 7 cutover, S8d-2 (`DestinationProtection`, destination-aware apply: absent) and S8d-3 (retirement/attestation workflows) are not built: 10/13, and retention apply is INACTIVE (D-137).
2. 5.2 "SA-06..SA-12 hardening merged": SA-08 is an HTTP header via `vite preview` and a `dist-hosting` sidecar file only (no production Web host applies it); SA-09/SA-10 are active only in strict production mode (Windows Service or `Hasm:Hosting:StrictProduction`); SA-11 is "no change"; no independent security review is bound to the hardening head.
3. 3.14 `docs/PHASE-3.14.md` S6 "completeness pass" is not evidenced in source; PA-5 policy engine is merged but inert behind D-214.
4. 3.8D "replay executor E5/enabled": the executor is internal, unregistered and its journal writer refuses (`compensation_not_integrated`); nothing is reachable.
Understatements (source shows more than the tracker): 3.8C (tracker: S1 only, plan doc first slice S2.0: actually S1a through S5 merged, tracked posting gate default OFF); 3.8D E2a-E3 merged although the tracker says "E2a-E5 open"; 3.13 S4d-6d merged (tracker "open as PR #471") and the Notification Center UI exists in the shell (`notifications/NotificationCenter.tsx`, inbox API, E2E-015) although the tracker says "no UI"; 4.0 e2e-fullstack is a required check in `.github/required-checks.json` and E2E-001..016 exist (tracker: "not a required check", `docs/VERIFICATION-BACKLOG.md` V-7: "no scenario exists", partly stale: preferences and assistance-guide scenarios are still missing); 4.5 E2 (`Hosting/WindowsServiceHost.cs`, tests `WindowsServiceHostTests`) and E4 layout-check logic are merged although the tracker says E2/E4 not started; 5.1 tracker "Not started" although harness, perf baseline and soak tooling are merged (but never run for 60 minutes); 3.19 `docs/PHASE-3.19.md` lists b/c as BLOCKED although 0071, the register and policy services are on `main`; 3.27 M1, M2a, M3, M4a merged (previous 1/10); 3.12 Q3=B merged; 4.6 S4 merged; `docs/SECURITY-5.2-FOLLOWUPS-2026-12-12.md` says SA-08 is only ROUTED (it is implemented as a header).
Confirmed as stated: 3.22 (only the pure clearing report), 3.18 (arithmetic plus validator), 3.14 posting closed by D-214, 4.1 S5-S8 mostly open, 4.0 V-11 owner item.

### 17.6 Existing UNWIRED/INACTIVE components to complete before any new work is assigned (per phase)
Full table with file, missing piece, blocker and actor: `docs/UNWIRED-INVENTORY-2026-12-13.md`. Per phase of the 14:
- 3.8C: wire `ExpiryCorrectionService` (route plus permission, Cloud, then Codex UI) and decide the S4b reassignment surface (route or stay offline, Cloud); activate tracked posting per company only by operator action after the CQ-15 reconciliation (no code).
- 3.8D: nothing may be wired until CI (journal writer), P (close-probe) and E4/E5 exist; build those only under the Opus workstream and the owner's D-214 / runtime-grant decisions.
- 3.13: unregistered effects (`CommercialDirectOutboundEffect`, `CommercialInboundEffect`, accounting effects) wait for S4d-8 activation criteria; finish `claude/nc-s7-cheques` (IN PROGRESS, 5 files) and the NC settings activation.
- 3.14: nothing to wire (posting is intentionally INERT); S6 completeness pass is coding work that exists in no branch.
- 3.18: no consumer exists for `FxDifferenceArithmetic`; blocked by Q-FX.
- 3.19: wire register create/transition endpoints and the policy service (Cloud); reports/alerts via `claude/nc-s7-cheques` and LW-M6 P4; screens via Codex #775.
- 3.22: clearing balance report endpoint (Local/Cloud).
- 3.27: M3 download endpoint (Local, no SQL), M2b read-only analysis endpoint (Cloud); M4b and later need exact-SQL authorization.
- 4.0: add the preferences and assistance-guide E2E scenarios (Local, LW-M6 P6); V-11 stays an owner item.
- 4.1: register `DrTokenVerifier` (S7a) so the first-grant path can leave its permanent refusal, S5a notice endpoints (exact GRANT, D-597); both Cloud security.
- 4.3: nothing to wire; slice 7, S8d-2/-3 are new work behind owner gates.
- 4.5: E2/E3/E4 are present but invoked by nobody (no installer): complete only with the E6 wizard; no standalone wiring.
- 5.1: run the soak/perf harness on a reference environment (owner provides it); no wiring.
- 5.2: SA-04, SA-05 protected diffs (owner instruction), independent security review of the hardening (Cloud, Opus), SA-08 hosting header with 4.5.

### 17.7 Incremental refresh policy (permanent)
After each consolidated delivery the lead asks for a refresh of only the changed phases: run `node scripts/ops/roadmap-evidence-refresh.js --base <stamp.mainSha in docs/roadmap-evidence.json>`; for every DRIFT/WATCH line read the code, correct the class in `docs/roadmap-evidence.json` (and `--write-evidence` to store the new path:line @sha), update the counts in 17.2/17.4 and `docs/UNWIRED-INVENTORY-2026-12-13.md`, then move `stamp.mainSha`. A refresh that finds no drift changes only the stamp.

### 17.8 Per-slice evidence (generated from `docs/roadmap-evidence.json`; `Infra/` = `src/backend/Hasm.Infrastructure/`, `IT/` and `UT/` = integration and unit test projects)

**3.8C**

| Slice | Class | Evidence (path:line @short-sha of the last change; wiring) |
|---|---|---|
| S1a Shared tracking flag rule and CQ-15 pre-check | COMPLETE (live) | TrackingFlagRules Infra/Imports/InventoryImportAdapters.cs:482 @452de585; test TrackingFlagRulesTests (1) |
| S1b Lot/serial registers and item tracking flags (company 0054) | COMPLETE (live) | tools/schema/company-0054-lot-serial-registers.cjs @452de585; test LotSerialRegistersTests (1); test StockItemTrackingFlagsTests (1) |
| S2.0 Engine opt-in (TrackedItemsAccepted) and caller enumeration | COMPLETE (live) | TrackedItemsAccepted Infra/Costing/CostingModel.cs:32 @85187871; test TrackedEngineOptInTests (1) |
| S2a Tracking ledger schema and gate storage (company 0056) | INACTIVE | TrackingGate Infra/CompanyDatabase/CompanyRuntimePrivileges.cs:173 @f57ea748; tools/schema/company-0056-tracking-ledger.cjs @452de585; test TrackingLedgerTests (2) |
| S2b Tracking reconciliation triggers and OFF-rule (company 0057) | INACTIVE | tools/schema/company-0057-tracking-reconciliation.cjs @452de585; test TrackingLedgerTests (2) |
| S2c Receipts of tracked items | INACTIVE | StockTrackingRules Infra/Inventory/StockDocumentService.cs:273 @c1e2e097; test TrackedReceiptTests (1) |
| S2d Issues and transfers of tracked items | INACTIVE | test TrackedIssueTransferTests (2); test TrackedIssueNegativeMixTests (1) |
| S2e Reversal of tracked postings | INACTIVE | test TrackedReversalTests (1) |
| S3a Expiry: refusal of expired dispatch, expiry required, identificatio... | INACTIVE | TrackingExpiryStates Infra/Inventory/TrackingBalanceRead.cs:24 @452de585; test TrackedExpiryTests (1) |
| S2f Audited activation action and CQ-15 reconciliation tooling (offline... | COMPLETE (live) | TrackingActivationService Admin/Program.cs:978 @541b45cf; tools/schema/company-0062-tracking-ack.cjs @452de585; test TrackingActivationTests (1); test TrackingAcknowledgementTests (1) ; wired: TrackingActivationService -> Admin/Program.cs |
| S3b Privileged audited expiry correction (company 0059) | UNWIRED | ExpiryCorrectionService Infra/Inventory/ExpiryCorrection.cs:45 @452de585; ExpiryCorrectionManagementService Infra/Inventory/ExpiryCorrection.cs:147 @452de585; tools/schema/company-0059-expiry-correction.cjs @452de585; test ExpiryCorrectionTests (2) ; Api/Admin refs: none |
| S3c Expired-stock disposal exit | NOT_IMPLEMENTED |  none found; OQ-1 (CQ-16 mapping shape, owner) |
| S4a Stocktake and adjustment per lot and serial (company 0063) | INACTIVE | tools/schema/company-0063-stocktake-tracking-count.cjs @452de585; test StocktakeTrackingCountTests (1) |
| S4b Tracking reassignment document (company 0061) | UNWIRED | TrackingReassignmentService Infra/Inventory/TrackingReassignment.cs:60 @452de585; tools/schema/company-0061-tracking-reassignment.cjs @452de585; test TrackingReassignmentTests (1) ; Api/Admin refs: none |
| S5 Tracking settings, balances, trace reads (API and shared UI) | COMPLETE (live) | StockTrackingEndpoints Api/Company/StockTrackingEndpoints.cs:30 @452de585; TrackingBalanceService Api/Company/StockTrackingEndpoints.cs:16 @452de585; web/pages/StockTrackingBalances.tsx @452de585; test StockTrackingApiTests (2) ; wired: StockTrackingEndpoints -> Api/Company/StockTrackingEndpoints.cs |
| S6 Returns of tracked goods | NOT_IMPLEMENTED |  none found; OQ-5 commercial-return dependency |
| R Reservations (separate stock-allocation contract, D-257) | NOT_IMPLEMENTED |  none found; separate contract not started |

**3.8D**

| Slice | Class | Evidence (path:line @short-sha of the last change; wiring) |
|---|---|---|
| A Classification evidence and plan guard reads | UNWIRED | ClassificationEvidence Infra/Costing/ClassificationEvidence.cs:45 @87ad417a; PlanGuardReader Infra/Costing/ClassificationEvidence.cs:227 @87ad417a; test ClassificationEvidenceTests (3) ; Api/Admin refs: none |
| B Cost-flow snapshot, comparison and impact preview | UNWIRED | CostFlowSnapshot Infra/Costing/CompensationPlanApproval.cs:18 @452de585; CostFlowComparison Infra/Costing/CostFlowComparison.cs:18 @452de585 ; Api/Admin refs: none |
| C Compensation calculator and date guard | UNWIRED | CompensationCalculator Infra/Costing/CompensationCalculator.cs:25 @452de585; CompensationDateGuard Infra/Costing/CompensationDateGuard.cs:11 @452de585 ; Api/Admin refs: none |
| D Compensation plan storage and approval (company 0036) | UNWIRED | CompensationPlanService Infra/Costing/CompensationPlanStorage.cs:116 @452de585; CompensationPlanApproval Infra/CompanyDatabase/CompanyRuntimePrivileges.cs:200 @f57ea748; tools/schema/company-0036-plan-execution.cjs @452de585 ; Api/Admin refs: none |
| E1 Replay derivation (pure) | UNWIRED | ReplaySchedule Infra/Costing/CostReplayBlocks.cs:58 @452de585; EpochSchedule Infra/Costing/CompensationPlanExecutor.cs:184 @08cafdf9 ; Api/Admin refs: none |
| E1b Epoch content as data and T2 epoch text | UNWIRED | EpochContent Infra/Costing/CompensationPlanExecutor.cs:185 @08cafdf9; EpochText Infra/Costing/CompensationPlanExecutor.cs:186 @08cafdf9 ; Api/Admin refs: none |
| E2a Guarded exception in the engine (epoch write scope) | UNWIRED | EpochWriteScope Infra/Costing/CompensationPlanExecutor.cs:214 @08cafdf9; tools/schema/company-0043-replay-epoch-commit.cjs @452de585 ; Api/Admin refs: none |
| E2b Entry-level storno and rebook writers, event hook | UNWIRED | EventPostingIdReader Infra/Costing/EventPostingIdReader.cs:12 @43173d06; Infra/Costing/CostReplayBlocks.cs @452de585 ; Api/Admin refs: none |
| E2c Service answers and reader refusals | UNWIRED | CostFlowSnapshot Infra/Costing/CompensationPlanApproval.cs:18 @452de585 ; Api/Admin refs: none |
| E3 Executor orchestration (internal, unregistered) | UNWIRED | CompensationPlanExecutor Infra/Costing/CompensationPlanExecutor.cs:80 @08cafdf9; test PlanExecutionEpochScopeTests (2) ; Api/Admin refs: none |
| CI Compensation journal writer (real ICompensationJournalWriter) | NOT_IMPLEMENTED |  none found; owner contract, D-214 |
| P Close-probe extension, compensation repair, audit-verification block | NOT_IMPLEMENTED |  none found; depends on CI |
| E4E5 Endpoint wiring, DI registration and full-matrix verification | NOT_IMPLEMENTED |  none found; depends on CI and P; runtime INSERT grant owner decision |
| Q3 Revaluation (REVALUATION-CONTRACT) | NOT_IMPLEMENTED |  none found; 3.8D-Q1..Q5 owner needs_review |
| Q4 Cost-method conversion (CONVERSION-CONTRACT) | NOT_IMPLEMENTED |  none found; 3.8D-Q4 owner |

**3.13**

| Slice | Class | Evidence (path:line @short-sha of the last change; wiring) |
|---|---|---|
| merged-subslices (x46) Merged sub-slices S1a..S6, S3a-e, S4d-*, S5a/S5b, short close, NC S... | MIXED | CommercialDocumentService Api/Company/CommercialEndpoints.cs:27 @452de585; DocumentLinkService Api/Company/CommercialEndpoints.cs:29 @452de585; test NotificationCenterTests (2); test NotificationCenterRouteTests (1) ; wired: CommercialDocumentService -> Api/Company/CommercialEndpoints.cs |
| remaining-subslices (x28) Remaining: S4d3-5k (OQ-A/D-471/ODP-10), 5i/5j after D-527, S4d-8 ac... | NOT_IMPLEMENTED |  none found; OQ-A, D-471, ODP-10 (D-529), V-12, D-576 |

**3.14**

| Slice | Class | Evidence (path:line @short-sha of the last change; wiring) |
|---|---|---|
| S1 Cash and bank account master (API, permissions, screen) | COMPLETE (live) | CashAccountService Api/Company/CashAccountEndpoints.cs:17 @452de585; CashAccountManagementService Api/Company/CashAccountEndpoints.cs:19 @452de585; web/pages/CashAccounts.tsx @33bf9e2c ; wired: CashAccountService -> Api/Company/CashAccountEndpoints.cs |
| S2a Cash vouchers backend without posting (company 0040) | COMPLETE (live) | CashVoucherService Api/Company/CashVoucherEndpoints.cs:14 @452de585; CashVoucherManagementService Api/Company/CashVoucherEndpoints.cs:16 @452de585; tools/schema/company-0040-cash-vouchers.cjs @4645695e ; wired: CashVoucherService -> Api/Company/CashVoucherEndpoints.cs |
| S2b Voucher posting (D-522) | INACTIVE | CashVoucherPostingService Api/Company/CashVoucherEndpoints.cs:16 @452de585 ; wired: CashVoucherPostingService -> Api/Company/CashVoucherEndpoints.cs |
| S3a Cash transfers without posting (company 0041) | COMPLETE (live) | CashTransferService Api/Company/CashTransferEndpoints.cs:14 @19bfa117; CashTransferManagementService Api/Company/CashTransferEndpoints.cs:15 @19bfa117; tools/schema/company-0041-cash-transfers.cjs @19bfa117 ; wired: CashTransferService -> Api/Company/CashTransferEndpoints.cs |
| S3b Transfer posting | INACTIVE | CashTransferPostingService Api/Company/CashTransferEndpoints.cs:15 @19bfa117 ; wired: CashTransferPostingService -> Api/Company/CashTransferEndpoints.cs |
| S4 Voucher and transfer screens | COMPLETE (live) | web/pages/CashVouchers.tsx @0d147bc9; web/pages/CashTransfers.tsx @027ba791; web/cashVouchers.test.tsx @04f68599 |
| S5 Cash movement report (backend, export, screen) | COMPLETE (live) | CashMovementReportService Api/Company/CashAccountEndpoints.cs:21 @452de585; web/pages/CashMovementReport.tsx @6f0b358f ; wired: CashMovementReportService -> Api/Company/CashAccountEndpoints.cs |
| S6 Close and reconciliation hardening, completeness pass | PARTIAL | VoucherOwnedEntryProtection Infra/Ledger/JournalService.cs:276 @c1e2e097 |
| PA-1 Soft-closed approval rule confirmation | NOT_IMPLEMENTED |  none found; owner (PA-1) |
| PA-2 Overdraw refusal for manual journals on cash-bound accounts (servic... | COMPLETE (live) | CashFundsAtPosting Infra/Cash/CashTransferPostingService.cs:186 @38263d54 |
| PA-3 Reversal-line guard migration (draft only: docs/drafts/company-0067... | NOT_IMPLEMENTED |  none found; owner exact-SQL authorization (PA-3) |
| PA-4 Rejection-back-to-draft guard replacement | NOT_IMPLEMENTED |  none found; owner (PA-4 Q-A) |
| PA-5 Approval policy engine (single approval step) | INACTIVE | CashApprovalPolicy Infra/Cash/CashApprovalPolicy.cs:21 @c1e2e097; tools/schema/company-0064-cash-voucher-approval.cjs @452de585; tools/schema/company-0065-cash-transfer-approval.cjs @19bfa117 |
| PA-7 Cash approver preset (system 0046) | COMPLETE (live) | tools/schema/system-0046-cash-approver-preset.cjs @8358db2e |
| PA-8 Offline command recording the two reviews (Q-G) | NOT_IMPLEMENTED |  none found; owner (PA-8) |

**3.18**

| Slice | Class | Evidence (path:line @short-sha of the last change; wiring) |
|---|---|---|
| a Pure FX difference arithmetic | UNWIRED | FxDifferenceArithmetic Infra/Ledger/FxDifferenceArithmetic.cs:18 @b2970cdd; test FxDifferenceArithmeticTests (1) ; Api/Admin refs: none |
| b Central exchange-rate validator | COMPLETE (live) | ExchangeRateValidator Infra/Commercial/CommercialDocumentService.cs:547 @3b113da6 |
| c Rate source and closing confirmation (migration, Class B) | NOT_IMPLEMENTED |  none found; Q-FX-1..3, exact-SQL authorization |
| d Realized difference at settlement | NOT_IMPLEMENTED |  none found; Q-FX, D-214, 3.17 R3 |
| e Period-end remeasurement | NOT_IMPLEMENTED |  none found; Q-FX, Opus Critical |
| f Year end and carry-forward (replace foreign-balance check) | NOT_IMPLEMENTED |  none found; Q-FX-1, AUTH for guard diff |
| g Screens | NOT_IMPLEMENTED |  none found; depends on c-f; Codex |

**3.19**

| Slice | Class | Evidence (path:line @short-sha of the last change; wiring) |
|---|---|---|
| b-core Pure cheque state machine | UNWIRED | ChequeStateMachine Infra/Cheques/ChequeRegisterService.cs:20 @6a258001; test ChequeStateMachineTests (1) ; Api/Admin refs: none |
| b Cheque register (company 0071) | UNWIRED | ChequeRegisterService Infra/Cheques/ChequeRegisterService.cs:25 @6a258001; tools/schema/company-0071-cheque-register.cjs @218b1a55 ; Api/Admin refs: none |
| c Per-company policy settings (OD-13) | UNWIRED | ChequePolicyService Infra/Cheques/ChequePolicyService.cs:19 @218b1a55 ; Api/Admin refs: none |
| read Cheque read surface (list/detail endpoints) | COMPLETE (live) | ChequeReadService Api/Company/ChequeReadEndpoints.cs:15 @c79dc176; ChequeReadEndpoints Api/Company/ChequeReadEndpoints.cs:25 @c79dc176 ; wired: ChequeReadService -> Api/Company/ChequeReadEndpoints.cs |
| d Links to parties, invoices and receivables | NOT_IMPLEMENTED |  none found; 3.17 R1/R3 |
| e Entries (posting) | NOT_IMPLEMENTED |  none found; D-214, 3.17 B |
| f Notices and reports | NOT_IMPLEMENTED |  none found; LW-M6 P4; claude/nc-s7-cheques (unmerged alert source) |
| g Screens | NOT_IMPLEMENTED |  none found; Codex Wave 3 PR 775 (unmerged) |

**3.22**

| Slice | Class | Evidence (path:line @short-sha of the last change; wiring) |
|---|---|---|
| 1 Clearing balance report (pure) | UNWIRED | ClearingBalanceReport Infra/InterBranch/ClearingBalanceReport.cs:13 @838d3abb; test ClearingBalanceReport (1) ; Api/Admin refs: none |
| 2 Clearing account mapping | NOT_IMPLEMENTED |  none found; owner mapping decisions |
| 3 Settlement posting | NOT_IMPLEMENTED |  none found; D-214 |
| 4 Approval rule | NOT_IMPLEMENTED |  none found; owner package |
| 5 Branch reports and screens | NOT_IMPLEMENTED |  none found; depends on 2-3 |

**3.27**

| Slice | Class | Evidence (path:line @short-sha of the last change; wiring) |
|---|---|---|
| M1 Canonical reader, validator, reconciliation, plan hash, evidence (p... | UNWIRED | CanonicalMigrationReader Infra/DataMigration/CanonicalMigrationReader.cs:14 @90a6b140; MigrationReconciliation Infra/DataMigration/MigrationAnalysis.cs:83 @fcee7ce4; test DataMigrationReaderTests (1); test DataMigrationReconciliationTests (1) ; Api/Admin refs: none |
| M2a Pure analysis: reference snapshot and validator | UNWIRED | MigrationAnalyzer Infra/DataMigration/MigrationAnalysis.cs:90 @fcee7ce4; MigrationReferenceValidator Infra/DataMigration/MigrationAnalysis.cs:32 @fcee7ce4; test DataMigrationAnalysisTests (1) ; Api/Admin refs: none |
| M2b Database reads and analysis endpoint | NOT_IMPLEMENTED |  none found; audit point pilot P1 |
| M3 Canonical template writer (CSV/XLSX, bilingual help) | UNWIRED | MigrationTemplateWriter Infra/DataMigration/MigrationTemplateWriter.cs:20 @fcee7ce4; test DataMigrationTemplateWriterTests (1) ; Api/Admin refs: none |
| M4a Stage state machine, duty profiles, cutover rules, trial classifier... | UNWIRED | MigrationStageState Infra/DataMigration/MigrationStage.cs:3 @96d67ae3; MigrationCutoverRules Infra/DataMigration/MigrationStage.cs:208 @96d67ae3; test DataMigrationStageTests (2); test DataMigrationStageInvariantTests (1) ; Api/Admin refs: none |
| M4b Stage persistence, duty-profile setting, permissions seed | NOT_IMPLEMENTED |  none found; exact-SQL authorization |
| M5 Opening AR/AP open items | NOT_IMPLEMENTED |  none found; exact-SQL authorization, accounting review |
| M6 Migration inventory movement and clearing | NOT_IMPLEMENTED |  none found; exact-SQL authorization, costing review |
| M7 Reference history (non-posting) | NOT_IMPLEMENTED |  none found; exact-SQL authorization |
| M8 Encrypted originals, evidence retention, legal hold | NOT_IMPLEMENTED |  none found; exact-SQL authorization, retention review |
| M9 Trial counter integration, anti-circumvention | NOT_IMPLEMENTED |  none found; PENDING-EVIDENCE (D-578) |
| M10 Apply orchestration | NOT_IMPLEMENTED |  none found; depends on M4b-M9 |
| M11 Wizard UI in the Data Import Center | NOT_IMPLEMENTED |  none found; after M2b; Codex |

**4.0**

| Slice | Class | Evidence (path:line @short-sha of the last change; wiring) |
|---|---|---|
| 1 Always-on docs/traceability check (check-docs, roadmap generator) | COMPLETE (live) | tools/verify/check-docs.js @452de585 |
| 2 Playwright browser smoke (e2e-smoke required check) | COMPLETE (live) | src/frontend/e2e/go-menu.spec.ts @452de585 |
| 3 Dependency and secret scanning | COMPLETE (live) | tools/verify/scan-secrets.js @452de585; tools/verify/dependency-audit-policy.cjs @452de585 |
| 4 Review-record validator | COMPLETE (live) | tools/verify/check-review-record.js @452de585 |
| 5 CI-weakening guard | COMPLETE (live) | tools/verify/ci-guard.js @055f91b5 |
| 6 Head-SHA verifier and merge-gate | COMPLETE (live) | tools/verify/verify-head.js @452de585; .github/workflows/merge-gate.yml @452de585 |
| 7 Full-stack E2E harness and scenarios E2E-001..016 (required check e... | COMPLETE (live) | src/frontend/e2e-fullstack/harness/orchestrate.mjs @586727ec; .github/workflows/e2e-fullstack.yml @452de585 |
| 8 Desktop build (required check desktop-build) | COMPLETE (live) | .github/workflows/desktop.yml @452de585 |
| 9 UI geometry gate (required check ui-geometry) | COMPLETE (live) | .github/workflows/ui-geometry.yml @452de585 |
| 10 V-7 remainder: preferences and assistance-guide real-backend scenarios | PARTIAL |  E2E-008..016 cover journal, pagination, attachments, stock, backup, period close, notification, MFA policy; preferences and guide scenarios absent |

**4.1**

| Slice | Class | Evidence (path:line @short-sha of the last change; wiring) |
|---|---|---|
| S0 Plan and decision IDs | COMPLETE (live) | docs/PHASE-4.1.md @b896be5b |
| S1 user_totp secret table, TotpSecretProtector, MfaVerifier | COMPLETE (live) | TotpSecretProtector Admin/Program.cs:606 @541b45cf; MfaVerifier Admin/Program.cs:607 @541b45cf ; wired: TotpSecretProtector -> Api/Auth/HasmAuthentication.cs |
| S2 Enrolment endpoints, two-step login, throttle keys | COMPLETE (live) | MfaChallengeStore Api/Auth/HasmAuthentication.cs:115 @452de585; MfaAttemptLimiter Admin/Program.cs:607 @541b45cf ; wired: MfaChallengeStore -> Api/Auth/HasmAuthentication.cs |
| S3a Requirement model and policies (MfaVerified/MfaFresh) | COMPLETE (live) | MfaPolicyService Api/Access/AccessEndpoints.cs:37 @55f310b7; MfaRequirement Api/Auth/AuthEndpoints.cs:173 @98900fff; Api/Auth/MfaPolicies.cs @55f310b7 ; wired: MfaPolicyService -> Api/Access/AccessEndpoints.cs |
| S3b Step-up, endpoint-table enforcement test, shared UI | COMPLETE (live) | MfaFreshness Api/Access/AccessEndpoints.cs:86 @55f310b7 ; wired: MfaFreshness -> Api/Access/AccessEndpoints.cs |
| S4 Independent-approval framework (offline Hasm.Admin) | COMPLETE (live) | ApprovalService Admin/Program.cs:1163 @541b45cf; ApprovalRouting Admin/Program.cs:135 @541b45cf ; wired: ApprovalService -> Admin/Program.cs |
| S5a Security notices (system 0047), service | UNWIRED | SecurityNoticeService Infra/Security/SecurityNoticeService.cs:52 @5095fbc4; tools/schema/system-0047-security-notice.cjs @0b1f4394; test SecurityNotice (8) ; Api/Admin refs: none |
| S5b Recovery request workflow (file, approve with evidence, cancel, exe... | NOT_IMPLEMENTED |  none found; depends on S5a; V-10 |
| S6a Emergency flag (system 0048) | INACTIVE | EmergencyFlag Infra/Identity/UserIntegrity.cs:7 @ec12dd1f; tools/schema/system-0048-emergency-flag.cjs @0b1f4394 |
| S6b Emergency account create/activate/deactivate/rotate, allow-list, se... | NOT_IMPLEMENTED |  none found; depends on S5b and S7b |
| S7a DR token verifier (INERT) | UNWIRED | DrTokenVerifier Infra/Approvals/DrTokenVerifier.cs:10 @7c2f423d; test DrTokenVerifier (4) ; Api/Admin refs: none |
| S7b mfa-dr-reset command, installation id, key registry, runbook | NOT_IMPLEMENTED |  none found; depends on S7a |
| S8 Key-retire and restore.execute approvals wired, runbook | PARTIAL | EncryptionKeyRetirementService Admin/Program.cs:1623 @541b45cf |
| AD Optional Active Directory/Kerberos | NOT_IMPLEMENTED |  none found; optional; no owner instruction |
| INT Identity integrity (PRs 227-239) | COMPLETE (live) | UserIntegrity Infra/Identity/IdentityStore.cs:9 @98900fff; SessionIntegrity Infra/Identity/IdentityStore.cs:8 @98900fff |

**4.3**

| Slice | Class | Evidence (path:line @short-sha of the last change; wiring) |
|---|---|---|
| 1 backup-company (database + attachments of one company) | COMPLETE | CompanyBackupService Admin/Program.cs:1183 @541b45cf ; wired: CompanyBackupService -> Admin/Program.cs |
| 2 trial-restore-company | COMPLETE | RecoveryTest Admin/Program.cs:1248 @541b45cf ; wired: RecoveryTest -> Admin/Program.cs |
| 3 Recovery kit and recovery test | COMPLETE | RecoveryKit Admin/Program.cs:448 @541b45cf; RecoveryKeys Admin/Program.cs:437 @541b45cf ; wired: RecoveryKit -> Admin/Program.cs |
| 4 backup-run (system database and all companies) | COMPLETE | BackupRun Admin/Program.cs:340 @541b45cf; BackupSet Infra/Backup/BackupDestinations.cs:118 @452de585 ; wired: BackupRun -> Admin/Program.cs |
| 5 Signing and key export | COMPLETE | BackupSigning Admin/Program.cs:1424 @541b45cf; KeyExport Admin/Program.cs:1251 @541b45cf ; wired: BackupSigning -> Admin/Program.cs |
| 6 Retention plan and apply (INACTIVE, D-137) | INACTIVE | RetentionService Admin/Program.cs:1663 @541b45cf ; wired: RetentionService -> Admin/Program.cs |
| 7 Live restore cutover (D-081) | NOT_IMPLEMENTED |  none found; 4.3-ACT, CUTOVER-ACT, D-080(6) |
| 8a Backup destinations | COMPLETE | BackupDestinations Admin/Program.cs:357 @541b45cf ; wired: BackupDestinations -> Admin/Program.cs |
| 8b Replication | COMPLETE | ReplicationService Admin/Program.cs:1309 @541b45cf ; wired: ReplicationService -> Admin/Program.cs |
| 8c Replica verification | COMPLETE | ReplicaVerifyService Admin/Program.cs:1289 @541b45cf ; wired: ReplicaVerifyService -> Admin/Program.cs |
| 8d1 Read-only replication_pending, tombstone classification | COMPLETE | ReplicationPending Infra/Backup/DeletionReadiness.cs:49 @452de585; DeletionReadiness Admin/Program.cs:378 @541b45cf ; wired: DeletionReadiness -> Admin/Program.cs |
| 8d2 Closed apply path (destination protection, backup-retention-apply -... | NOT_IMPLEMENTED |  none found; gate closed (D-137); owner activation |
| 8d3 Retirement, attestation, confirmation workflows | NOT_IMPLEMENTED |  none found; approval-gated; 4.1 S8 |

**4.5**

| Slice | Class | Evidence (path:line @short-sha of the last change; wiring) |
|---|---|---|
| E1 Self-contained win-x64 publish profile (manual unsigned package wor... | COMPLETE | .github/workflows/windows-test-package.yml @452de585 |
| E2 Backend as Windows Service (WindowsServiceHost, inert outside the S... | COMPLETE | WindowsServiceHost Api/Hosting/WindowsServiceHost.cs:20 @46998c85; test WindowsServiceHostTests (1) ; wired: WindowsServiceHost -> Api/Hosting/WindowsServiceHost.cs |
| E3 PostgreSQL preflight (read-only) | COMPLETE | PostgresPreflight Admin/Program.cs:319 @541b45cf ; wired: PostgresPreflight -> Admin/Program.cs |
| E4 Installer layout, ACL plan, preservation rules (layout-check) | COMPLETE | LayoutCheck Admin/Program.cs:171 @541b45cf; AclPlan Infra/Installer/AclPlan.cs:9 @d9a89005; test InstallerLayoutTests (5) ; wired: LayoutCheck -> Admin/Program.cs |
| E5 Secure key and credential generation/storage | NOT_IMPLEMENTED |  none found; 4.1 key custody |
| E6 Integrated install/config wizard | NOT_IMPLEMENTED |  none found; E1-E5, 4.1 |
| E7 PostgreSQL installation by the installer | NOT_IMPLEMENTED |  none found; deferred; redistribution review |
| E8 Licensing/Trial wizard step | NOT_IMPLEMENTED |  none found; 4.2 activation (D-569) |
| E9 Signed packages, update, rollback, upgrade tests | NOT_IMPLEMENTED |  none found; 4.4; code-signing certificate (owner) |
| E10 Desktop first-run backend address dialog | NOT_IMPLEMENTED |  none found; CSP design decision |
| E11 Safe uninstall preserving data | NOT_IMPLEMENTED |  none found; E4 package |

**5.1**

| Slice | Class | Evidence (path:line @short-sha of the last change; wiring) |
|---|---|---|
| 1 Reference data seeding (tools/loadtest seed) | COMPLETE | tools/loadtest/lib/seed.js @452de585; test smoke.test (4) |
| 2 P95 measurement: plan, run, perf commands and baseline script | COMPLETE | tools/loadtest/lib/perf.js @10e9c118; scripts/perf/run-baseline.sh @2d8e0a6c |
| 3 Soak mode (60-minute) harness, stats and report | COMPLETE | tools/loadtest/soak.js @63b625bc; tools/loadtest/lib/soak.js @73a95abd; test soak.test (1) |
| 4 Reference-environment run and recorded results | NOT_IMPLEMENTED |  none found; reference environment unknown; depends on 4.8; owner OD-PERF |

**5.2**

| Slice | Class | Evidence (path:line @short-sha of the last change; wiring) |
|---|---|---|
| SA-01 Four privilege routes routed to approvals | COMPLETE (live) | PendingRoutes Infra/Approvals/ApprovalRouting.cs:112 @541b45cf; Infra/Approvals/ApprovalRouting.cs @541b45cf |
| SA-02 Fresh MFA on role/permission/member routes | COMPLETE (live) | MfaFresh Api/Access/AccessEndpoints.cs:86 @55f310b7; Api/Access/AccessEndpoints.cs @55f310b7 ; wired: MfaFresh -> Api/Access/AccessEndpoints.cs |
| SA-03 MFA-policy downgrade approval | COMPLETE (live) | MfaPolicyService Api/Access/AccessEndpoints.cs:37 @55f310b7 ; wired: MfaPolicyService -> Api/Access/AccessEndpoints.cs |
| SA-06 Export gate (concurrency and rate) | COMPLETE (live) | ExportGate Api/Company/LedgerReportEndpoints.cs:38 @3b238dd5; test ExportGate (2) ; wired: ExportGate -> Api/Company/LedgerReportEndpoints.cs |
| SA-07 Login abuse meter and events | COMPLETE (live) | AuthMetrics Infra/Identity/AuthMetrics.cs:10 @55f310b7 |
| SA-08 CSP and frame-ancestors for the Web bundle (HTTP header via vite pr... | INACTIVE | src/frontend/apps/web/vite.config.ts @ffcf0722; src/frontend/e2e/web-hosting-csp.spec.ts @ffcf0722 |
| SA-09 Strict AllowedHosts guard | INACTIVE | ProductionConfigGuard Api/Hosting/ProductionConfigGuard.cs:11 @aed5856c ; wired: ProductionConfigGuard -> Api/Hosting/ProductionConfigGuard.cs |
| SA-10 Strict refusal of insecure config opt-outs | INACTIVE | AllowInsecureFilePermissions Admin/Program.cs:270 @541b45cf ; wired: AllowInsecureFilePermissions -> Api/Hosting/ProductionConfigGuard.cs |
| SA-12 Symlink/junction attachment storage refused | COMPLETE (live) | attachment_storage_link_refused Infra/Attachments/AttachmentService.cs:133 @160708a3 |
| SA-04 Pin GitHub Actions by commit SHA (protected workflow files) | NOT_IMPLEMENTED |  none found; protected diff, owner instruction (D-590 C-3) |
| SA-05 Mandatory Rust cargo-audit job (protected) | NOT_IMPLEMENTED |  none found; protected diff, owner instruction (D-590 C-3) |
| REV Independent security review of the hardening | NOT_IMPLEMENTED |  none found; no recorded independent review bound to the hardening head (NOT VERIFIED) |


## 18. Incremental refresh of 2026-12-14 (T-QA-008; main `e1da17897`; supersedes the slice classes it names)

Method: `node scripts/ops/roadmap-evidence-refresh.js --base 152851e2 --ref origin/main` (863 files changed, 111 slice entries re-checked), then a human read of every DRIFT row (mapping chain from `Program.cs` and service registration read in `src/backend/Hasm.Api`). Classes changed in `docs/roadmap-evidence.json` (each with a `refreshNote`): 3.8C S3b, 3.8C S4b, 3.27 M3, 4.1 S5a, 3.8E valuation, 3.20 engine, 3.21 engine, 3.23 engines, 3.26 templates: UNWIRED to COMPLETE (wired and registered; table activation of 0072 to 0075 stays owner-gated, see section 4); 3.25 designer: NOT_IMPLEMENTED to INACTIVE (code merged, no store registration, routes answer 501); 4.3 8d2: NOT_IMPLEMENTED to INACTIVE (DestinationProtection exists, gate closed); 3.19 f: NOT_IMPLEMENTED to PARTIAL (cheque report endpoint mapped). Tool false positive, class unchanged: 3.16 skeletons (the sales document endpoints are NOT mapped). WATCH rows (changed files under a watch prefix, class re-read only by the tool) are NOT VERIFIED beyond the tool's grep. `docs/RELEASE1-TRACEABILITY.md` is regenerated from `tools/roadmap/requirements.js` (60 rows re-evidenced; the other rows keep their earlier evidence, NOT VERIFIED as current). Counts: 23 MERGED, 38 PARTIAL, 59 NOT STARTED, 4 CONSTRAINT, 4 NOT MANDATORY before; 32 MERGED, 82 PARTIAL, 6 NOT STARTED, 4 CONSTRAINT, 4 NOT MANDATORY after (merged-but-inert code counts as PARTIAL, never MERGED).
