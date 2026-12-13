# Owner decision report, 2026-12-13 (consolidated and re-verified; NOTHING here is decided)

ANSWERED 2026-12-13: the owner answered all 41 items; the decisions are recorded in [the owner directive record](OWNER-DIRECTIVE-RECORD-2026-12-13.md) (D-586 to D-626). The text below is the question report, unchanged except that the destructive line-ending command in G-2 is WITHDRAWN (D-621). The "P0 (owner)" priority of G-1 to G-6 is superseded by C-2 (D-589: Local SDK is a high-priority optional workstream, not a blocker).

Status: DRAFT for the owner. Supersedes `docs/OWNER-DECISION-PACKAGE-2026-12-13.md` (26-row draft) and `docs/OWNER-PACKAGE-2026-12-12.md`. Compiled 2026-12-13 by an implementation agent from repository records only, on branch `docs/owner-report-2026-12-13` (base `origin/main` `1e3dc3bb`, plus the input branches `origin/docs/owner-package-2026-12-13` and `origin/docs/ls-broker-push-design`). It decides nothing, invents no accounting rule and edits no protected file. "Recommendation" is always labelled "recommendation, not a decision" and appears only where an approved document supports it; otherwise "no recommendation: evidence missing". Every open item stays fail-closed until answered. Line numbers (`file:line`) refer to this branch's copy. Trust GitHub over this text; anything not re-checked is marked NOT VERIFIED.

Method: `node scripts/ops/hasm-query.js owner-open` (register `docs/INTEGRATION-STATUS.md`, 117 rows: 12 open, 29 needs_review), `blocked`, `docs/ROADMAP.md` (no OPEN OD-n or T-n remains: `docs/ROADMAP.md:561-578`), `docs/DECISIONS.md` up to D-584, `docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md`, `docs/MIGRATION-AUTHORIZATION-INDEX-2026-12-11.md`, the migration packages and review branches, `docs/VERIFICATION-BACKLOG.md`, `docs/COORDINATION.md`, `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` (D-472 hierarchy), the Local SDK branches and GitHub REST (`gh api`) for PR and ruleset state. Every SQL hash below was recomputed with `git show <commit>:<path> | sha256sum`.

## Answer sheet (reply with the ID and the chosen option)

| ID | Section | One-line question | Recommended option (recommendation, not a decision) | Unblocks | Priority |
|---|---|---|---|---|---|
| A-1 | A | Authorize company 0072 rev8 SQL (sha256 `0c14d690...c3d94c`) and confirm Q3 "scanner OFF: legacy unscanned files served as built"? | none recorded for Q3; SQL fit for authorization per review | 0072 then 0073 (authorized, waiting); 3.12 remainder; 3.21 | P1 |
| A-2 | A | Authorize company 0074 rev5 SQL (sha256 `73003859...479c5b`) incl. the B.8 activation conditions? | none recorded beyond the review's "fit for authorization" | 0074 then 0075 (authorized, waiting); 3.20; 3.26 | P1 |
| C-1 | C | Authorize the generator `--check` steps for 0072-0075 in `backend.yml` and apply `ci-change-approved` | none (2 of 4 steps already authorized) | integration of the 0072-0075 batch | P1 (with A-1/A-2) |
| G-1 | G | Run the read-only Local SDK pre-checks now; install after PR #767 merges | run checks now (owner P0) | Local SDK path to LS-001 | P0 (owner) |
| E-1 | E | 3.15 S6 Q-S6-1 uninvoiced returns: (a) sibling table later or (b) one register with `kind` now | (b), per package | S6 SQL rev6, S8 wiring | P1 |
| E-2 | E | 3.15 S6 Q-S6-2 expected tax source (and consequence V-18) | no recommendation: evidence missing | S6 SQL authorization, matcher wiring | P1 |
| E-3 | E | 3.15 S6 Q-S6-7 invoice lines not tied to a receipt line: (a) not allowed, (b) allowed per kind, (c) separate document | no recommendation: evidence missing | S6 journal check (lower bound vs equality) | P1 |
| E-4 | E | 3.15 S6 confirmations Q-S6-3, -4, -5, -6 | Q-S6-6: D-565 default; others none | S6 SQL authorization | P2 |
| E-5 | E | 3.15 S6 Q-NEW-A: may an invoice journal precede its receipt's period/date? | no recommendation: evidence missing | S6 wiring/activation | P2 |
| E-6 | E | 3.15 S6 Q-NEW-B: per-portion vs cumulative rounding on the purchase side | no recommendation: evidence missing | S6 residual/cap parity | P2 |
| E-7 | E | V-17 stranded GRNI units: is a partial-invoice policy wanted? | none; default stays "final residual share only" | S8 wiring tests | P3 |
| E-8 | E | S3E zero-valued receipt line: keep refused or define a zero-cost rule? | keep refused for Release 1 | S3e out of WIP | P2 |
| E-9 | E | R-01 / V-13: supply Syrian sources or allow hosts; arrange the professional validation | owner arranges (mandatory before commercial release) | release acceptance | P2 |
| D-1 | D | L4a: licence limits below existing data: A writes refused beyond limits; B current; C whole install read-only | A | L4b wiring | P1 |
| D-2 | D | Audit 5.2 M-1, M-2, M-3 access-policy tightening (and L-2) | M-1 B, M-2 A, M-3 C now then B, L-2 re-check | 5.2 close-out | P1 |
| D-3 | D | 4.1 S5 mark-read: in which form may the runtime account get INSERT on the read-receipt table? | no recommendation: evidence missing | NC-S4 mark-read | P2 |
| D-4 | D | Local SDK permanent push: credential type and the 8 design questions | GitHub App (b) | broker push slices P4-P7 | P3 (after LS-001) |
| D-5 | D | V-10/V-11 release identity blockers: which distinct identity or control? | keep as release blockers (ODP-23) | release acceptance | P3 |
| D-6 | D | Retention legal basis for kinds `local_party`, `inventory_item` and audit-purge policy | supply evidence; meanwhile preserve (ODP-19) | purge slice R2, 4.6 Q1 | P3 |
| C-2 | C | Instruct the protected edit of `CLAUDE.md`/`docs/SESSION-ROTATION.md` for the 2026-12-13 standing instructions | approve one protected edit | removes conflicting agent-count text | P2 |
| C-3 | C | Authorize SA-04 (pin Actions to SHA) and SA-05 (Rust audit + Dependabot) patches | direction already approved; authorize after review | supply-chain gates | P2 |
| C-4 | C | Authorize the licensing workflow patch and its step-2 required-check patch | no recommendation: evidence missing | licensing service in hosted CI | P2 |
| C-5 | C | V-14 MigrationGuard L-1/L-2 hardening | include in next guard change (V-14 text) | guard hardening | P3 |
| C-6 | C | A13: apply `ci-change-approved` for the known-gaps pin-removal commit | none | geometry gate pins | P3 |
| C-7 | C | Local SDK permanent push: ruleset JSON + server rules + App (checklist section 9) | after LS-001 | broker push | P3 |
| F-1 | F | A8: navigation 240 vs 182 px; tool column 320 vs 205 px (BLK-O) | no recommendation: evidence missing | A8, geometry gates | P2 |
| F-2 | F | L1-ACT: document activity in the History tab or above the tabs, for all screens | no recommendation: evidence missing | 6 document screens aligned | P3 |
| F-3 | F | L3-CLIP-L1: keep, raise or remove the 28vh Information Panel cap (or compact calculator) | no recommendation: evidence missing | G5 no-clipping | P3 |
| F-4 | F | CV-REF: supply a cash voucher editor reference or accept production-only evidence | no recommendation: evidence missing | design-fidelity evidence | P3 |
| F-5 | F | L11-QTY: accept an adaptive exception for the 68/74 px quantity input, or require 144 px | no recommendation: evidence missing | commercial layout slice | P3 |
| F-6 | F | RM-8f: R4-F12 density, R4-F13 tab memory (page sizes partly settled by D-365) | no recommendation: evidence missing | RM-8f | P3 |
| B-1 | B | Confirm Notification Center assumptions A-1..A-4 | confirm as written (core slices built on them) | none blocked | P3 |
| B-2 | B | Confirm Codex repository access and the session-activation mechanism | keep manual start, add `@codex` trigger if the app is installed | none blocked | P3 |
| B-3 | B | Future activation authorizations (no answer needed now) | n/a | listed gates | info |
| B-4 | B | Future exact-SQL / protected authorizations not yet presented (no answer needed now) | n/a | listed slices | info |
| G-2..G-6 | G | Local SDK install, self-check, validate, activation, LS-001 (in order; most await fixes) | see section G | Local SDK | P0 (owner) |
| G-7 | G | Native Windows/Tauri/installer acceptance (V-1, V-2, E4 real-Windows checks) | deferred to RC1 (owner 2026-12-11) | release | info |

Counts per section: A 2, B 4, C 7, D 6, E 9, F 6, G 7 (G-1..G-7). Total 41.

## A. URGENT development blockers

### Ranked top 10 (by how much product development each unblocks)

| Rank | ID | Why it ranks here | Blocked now (slices, branches, PRs) |
|---|---|---|---|
| 1 | A-1 | 0072 is the next number of the company chain (main ends at 0071); 0073 is authorized but cannot load across the gap | `feature/3.12-remainder-local` @ `d1108298`; 0073 on `feature/b6-drafts-local`; 3.12 endpoints/screens; 3.21 recurring ledger |
| 2 | A-2 | 0075 (authorized) sits behind 0074; together with A-1 they release four migrations and three phases | `feature/b6-drafts-local` @ `3bf5513e`; 3.20 bank reconciliation; 3.26 print templates |
| 3 | C-1 | without the `--check` steps the 0072-0075 batch cannot pass the protected workflow change gate | same batch as A-1/A-2 |
| 4 | G-1 | owner instruction 2026-12-13: Local SDK is P0 until LS-001 is validated; read-only checks surface Windows blockers before install | Local SDK install/validate path; PR #767 |
| 5 | E-1 | S6 SQL changes if (b) is chosen; S8 wiring stays disabled until answered | `feature/3.15-s6-register-draft` @ `38d7697b`; 3.15 S8; 3.17 purchase side |
| 6 | E-2 | matcher wiring is blocked; real supplier tax can be refused (V-18) | S6 matcher (`origin/feature/3.15-s6-matcher-parity-local`), S12 tests |
| 7 | E-3 | decides whether the S6 journal check is an equality or a lower bound (SQL text) | S6 SQL revision 6 |
| 8 | D-1 | L4b wiring "must not ship before the answer" | licensing L4b slice |
| 9 | D-2 | 5.2 audit close-out cannot finish; behaviour unchanged meanwhile | access-service follow-up slice |
| 10 | F-1 | A8 and the shell geometry gates stay BLK-O | UI A8 (`docs/UI-UX-MODERNIZATION-BATCH.md:21`) |

### A-1. Company migration 0072 rev8 (attachment scan and quota)
- Affected phase: 3.12 remainder (attachments scan/quota); dependency of 0073 (3.21) by contiguity.
- Exact question: authorize the exact SQL; and Q3 with scanning OFF. Source, package `origin/feature/3.12-remainder-local:docs/PHASE-3.12-REMAINDER-MIGRATION-AUTHORIZATION-PACKAGE.md:93`: "With scanning switched OFF an installation cannot scan; the as-built behaviour is: attachments without scan evidence are served as before, nothing is claimed scanned, a pending row stays blocked. The literal reading of Q3 would refuse every such file. The owner confirms or changes this reading (a change is a code and test change, not an SQL change)."
- Identity (verified 2026-12-13): file `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0072_company_attachment_scan_quota.sql`; branch `feature/3.12-remainder-local`, head = commit `d1108298a5e4d02489d657e7ae6a93198eb1afe5`; computed SHA-256 `0c14d6908ae5ef3211a63479cdcc421f58d4a1cda0f903cbe0c0e0a563c3d94c`. Matches `docs/MIGRATION-AUTHORIZATION-INDEX-2026-12-11.md` section 10 and the review record. NO mismatch. (Index section 2 still shows the VOID draft hash `a4049dd0...058d` at `7f465be1`: historical, never authorize it.)
- Independent review: `origin/docs/review-312-rev8:docs/review-records/3.12-0072-rev8-review.md` (separate Claude Opus agent; head `d1108298`; verdict approve; bound to sha256 `0c14d690...c3d94c`, body `e8ed54bc...e318`; Critical/High/Medium open 0; Lows open L8-1 wording, L8-2 missing committed tests of concurrent `EnsureScannedAsync` paths).
- Options: SQL: authorize or refuse. Q3: (A) confirm as built; (B) refuse unscanned legacy files while scanning is OFF (code and tests change, hash unchanged).
- Recommendation: SQL: none beyond the reviewer's "fit to be presented for the owner's individual authorization". Q3: no recommendation: evidence missing (the 2026-12-11 owner text "Legacy unscanned attachments must be successfully scanned before download", `docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md` "0072 Q3" row, read literally supports B; the as-built A is the team reading).
- Reasoning and risks: A keeps legacy files usable on installations without a scanner but serves unscanned content; B is stricter but makes every pre-existing attachment unavailable when scanning is off.
- Rollback: forward-only (the loader refuses DROP; package section "Rollback / forward-only", line 32); reversal = a new separately authorized migration; before activation nothing depends on it.
- Dependent tasks: 0073 integration (authorized 2026-12-11, `9732882e...8193`, bytes unchanged at `3bf5513e`, verified); 3.12 endpoints and screens; C-1.
- Delay impact: the whole company chain after 0071 stays frozen (0072-0075).
- Copy-ready: "AUTHORIZE 0072_company_attachment_scan_quota.sql, SHA-256 0c14d6908ae5ef3211a63479cdcc421f58d4a1cda0f903cbe0c0e0a563c3d94c, commit d1108298a5e4d02489d657e7ae6a93198eb1afe5, position 0072; Q3 = A or B."

### A-2. Company migration 0074 rev5 (bank reconciliation)
- Affected phase: 3.20 (and 3.26 via 0075 contiguity).
- Exact question: authorize the exact SQL; the owner sees the binding activation conditions first (`origin/feature/b6-drafts-local:docs/PHASE-3.20-3.26-MIGRATION-AUTHORIZATION-PACKAGES.md:601`: "B.8 Binding activation conditions (the owner sees them BEFORE authorizing; PostgreSQL cannot prove them)"), e.g. line 605: "A reviewed session is frozen (no match, no void): a review cannot be withdrawn in this migration."
- Identity (verified): `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0074_company_bank_reconciliation.sql`; branch `feature/b6-drafts-local`, head = commit `3bf5513e1e0853e3033fe3dffb1c3f52cc2bd19e`; computed SHA-256 `730038594d183887be69fd7d2a216613ec7b50bed8d9ad2555e48dc305479c5b`; matches index section 10 and the review. NO mismatch. 0075 at the same head: `2b39056267cc32b2a2d323f88aa5c9087336f63eb6a84aa893c5044a1e899b41` = the authorized hash (verified).
- Independent review: `origin/docs/review-3.20-0074-rev5:docs/review-records/3.20-0074-rev5-review.md` (separate Claude Opus agent; head `3bf5513e`; verdict approve; "No Critical, High, Medium or Low finding is open against it"; bound to `73003859...479c5b`).
- Options: authorize; refuse. B-Q1/B-Q2 policy is already ANSWERED (2026-12-11, package T.3, line 791).
- Recommendation: none beyond the reviewer's "fit for authorization".
- Risks: B.8 item 1: user ids are not bound to authenticated principals by SQL; the activation slice must bind them (owner awareness, not a defect). A rejection/re-open path for a reviewed session would be a new migration.
- Rollback: forward-only (package B.3, line 176); not applying it is the only reversal before activation.
- Dependent tasks: 0075 (authorized) integration; 3.20 activation slice; 3.26 print templates.
- Delay impact: 3.20 and 3.26 persistence stay branch-only.
- Dependency order after both answers: 0072 -> 0073 -> 0074 -> 0075, integrated serially on fresh `main` (index section 7), then C-1 steps, full PostgreSQL suite, independent full-diff review, exact-head CI. The merge needs no further owner approval beyond A-1, A-2 and C-1 (Autonomous batch merging, CLAUDE.md).
- Copy-ready: "AUTHORIZE 0074_company_bank_reconciliation.sql, SHA-256 730038594d183887be69fd7d2a216613ec7b50bed8d9ad2555e48dc305479c5b, commit 3bf5513e1e0853e3033fe3dffb1c3f52cc2bd19e, position 0074."

Other pending migration drafts (derived from the index and packages): 3.15 S6 clearing register (design hash `ca307d18...00fa`, not presented for authorization: open questions E-1..E-6); 4.2 L4a system 0049 rev3 and company 0076 rev3 (index section 10: "design-stage hashes only; no authorization requested"). Neither is asked now.

## B. Non-blocking decisions

### B-1. Notification Center assumptions A-1..A-4
- Phase: 3.13-NC (D-576). Question: `docs/INTEGRATION-STATUS.md:447`: "OPEN for owner confirmation: assumptions A-1..A-4 (section 9)". Text: `docs/PHASE-NOTIFICATION-CENTER.md:106-109` (in-app only; polling 60 s instead of SignalR; watermark only, no dismissal history; no new escalation rules).
- Options: confirm; change any of the four. Recommendation, not a decision: confirm as written (the register already lets core slices proceed under them as "conservative defaults"). Risk of delay: none (nothing blocked); a later change costs rework. Dependent: optional S8 SQL only on request.

### B-2. Codex repository access and session activation
- Question: `docs/INTEGRATION-STATUS.md:441` "OPEN, needs owner confirmation: Codex repository access"; `:442` "OPEN for the owner: the AUTOMATIC ACTIVATION mechanism". Options and recommendation in `docs/COORDINATION.md:85-89`: "keep 4 as the guaranteed baseline, adopt 2 after the owner confirms the Codex GitHub app/cloud environment". Codex PRs have merged since (for example #744), so access works in practice; the register row was not updated (NOT VERIFIED which access form is in use). Recommendation, not a decision: as COORDINATION states. Nothing blocked.

### B-3. Future activation authorizations (information; no answer needed now)
Each stays closed until its prerequisites exist and the owner gives a separate instruction: D-214 cash posting (P2, 2026-12-11: "do not re-ask"); automatic backup deletion `:392` (GATE CLOSED); live restore cutover `:393`; release acceptance G `:405`; licensing activation (D-569 item 2, `docs/DECISIONS.md:564`, and CLAUDE.md "Licensing blocker": no owner decision until the L1/L2/L3a High/Medium findings are resolved and an exact-head security re-review exists); S4d-8 commercial accounting activation; Local SDK worker activation (G-5); 0071 cheque policy enabling.

### B-4. Future exact authorizations not yet presented (information)
Directions are approved; the exact diff/SQL will be presented separately and none is ready to answer today: S6 clearing register SQL (after E-1..E-6); PA-3 reversal-dimension guard (2026-12-11 "PA-3" row); 3.8D Q4 method-immutability guard change (`docs/INTEGRATION-STATUS.md:400` "Q4 GUARD MODIFICATION: still OPEN"); ODP-07 third-parent guard, ODP-09 tax migration, ODP-10 5k guard, ODP-11 tax-category CHECK, ODP-15 guard gap 0055/0058 (D-529); Q-E evidence table (D-546 item 1 A); 3.27 M4 duty-profile setting store (D-578); 3.8C Q-R7 reviewed design (D-530 ODP-18); NC S8; L4a 0049/0076.

## C. Protected-file approvals (each needs the owner's explicit instruction; the label `ci-change-approved` is applied only by the owner)

### C-1. Generator `--check` steps for 0072-0075 (`.github/workflows/backend.yml`)
- Source: index section 9: Patch C "Batch 3 applies its 8, the other 2 with the 0073/0075 batch"; `docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md` "Protected patches" row. The 0072 and 0074 steps were never authorized (they were not part of the 10). No prepared patch for the four steps exists on any origin branch (searched `docs/protected-diffs/` on all branches): NOT VERIFIED until prepared.
- Options: authorize the 4 additive steps once the exact patch is shown; refuse. Recommendation: none recorded. Unblocks: integration of A-1/A-2. Delay: batch cannot merge (protected workflow gate).

### C-2. CLAUDE.md / SESSION-ROTATION.md: standing instructions of 2026-12-13
- Source: `origin/docs/standing-instructions-2026-12-13:docs/RESTART-HANDOFF.md:3` "AMENDMENT ... keep an AVERAGE of 4 to 5 agents in total (lead included)" and `:5` "(1) Maintain a MINIMUM of five ... (2) LOCAL SDK = P0 ... CLAUDE.md is protected and is NOT edited by this note". Main `CLAUDE.md:204` says "Cloud: at most five agents including the lead"; the CLAUDE.md section "Maximum of eight concurrent agents" says at most eight. The texts differ.
- Options: (A) instruct one protected edit that records the 2026-12-13 wording (average 4-5, Local SDK P0) and marks the older counts superseded; (B) keep it in the handoff only. Recommendation, not a decision: A (the handoff itself notes the conflict and "the stricter reading applies"). Risk of B: agents keep reconciling three counts. Not blocking development.

### C-3. SA-04 and SA-05 supply-chain patches
- Source: `docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md` "SA-04/SA-05: Approved in principle; final protected diffs need SEPARATE authorization". Prepared, not applied: `origin/feature/4.7-5x-local` @ `a2326121b7a0ed6576261437917726175064944d`, `docs/protected-diffs/sa04-pin-actions-to-sha.patch` (sha256 `cc76eec65bd9d5d41ba3dd1dcc00fdeefa4ef3d6ba2a95cd1b30847c3d2b9c50`) and `sa05-rust-audit-and-dependabot.patch` (sha256 `1cb6fcd6db9b045be44a0c4a0dfe304985a34e6ce241e65b5595916a7cfaee6b`). Correctness of each pinned SHA and an independent review of the patches: NOT VERIFIED here.
- Options: authorize after an independent review and a hosted run of every workflow; refuse. Recommendation, not a decision: authorize after that review (direction already approved). Risk: a wrong SHA breaks workflows; `.github/required-checks.json` registration only after the first green run. Delay: mutable Action tags; no Rust advisory gate.

### C-4. Licensing service workflow
- Files on main: `docs/protected-diffs/licensing-tests-ci.patch` (new `.github/workflows/licensing.yml`; sha256 `595c4a02d36241e00d4f6ba627caff602c848d6aef6e1fa992bd30a0abb90f8e`) and `licensing-tests-ci-step2-required-check.patch` (sha256 `ca60a437c62784283322a52f8d969fab4b127906a332869a66a52fefe3a10e12`). Not applied (no licensing workflow on main, verified). Patch header: "Without this workflow a divergence between the codecs would pass hosted CI." Recommendation: no recommendation: evidence missing (no owner-facing record found). Review status of the patch: NOT VERIFIED.

### C-5. V-14 MigrationGuard follow-ups
- `docs/VERIFICATION-BACKLOG.md:20`: L-1 raw NotNullDropText count = canonical count; L-2 bind Set and Version in allowlist entries; "Both touch the protected guard area, so they need the owner's explicit instruction"; "Include in the next owner-approved migration-guard change". Low; nothing blocked.

### C-6. A13 known-gaps pins
- `docs/UI-UX-MODERNIZATION-BATCH.md:27`: pins closed by A2-A4 removed in "separate FINAL commit, flagged; owner applies `ci-change-approved`" (`src/frontend/e2e-geometry/known-gaps.json`, `tools/verify/tests/known-gaps.test.js`). Whether that commit exists yet: NOT VERIFIED. Owner action when the Codex/UI PR presents it.

### C-7. Local SDK permanent push (server side)
- `docs/LOCAL-SDK-BROKER-PUSH-DESIGN.md:73-82` (owner checklist, each step owner-only): confirm plan supports `local/**` rulesets; choose credential; create a NEW GitHub App (not the Claude App) with Contents read/write + Metadata read; ruleset `LocalSdkBranches`; merge the protected PR adding the ruleset JSON under `.github/rulesets-proposed/` and any CODEOWNERS change; install the key as WSL root; drill; `push_enabled=true`. Direction DECIDED (`docs/INTEGRATION-STATUS.md:449`), "does not delay activation or LS-001". No CODEOWNERS diff is pending anywhere else (searched). Do after LS-001.
- Dropped as done: CI gate hardening/ruleset (ruleset `ProtectMain` active, verified via REST; `docs/CI-GATE-HARDENING.md:90` "the ruleset was applied and verified").

## D. Security decisions

### D-1. L4a: licence limits lower than existing data
- `docs/INTEGRATION-STATUS.md:450`: "QUESTION: when a VALID licence's signed limits are lower than the data already present ... what may the installation still do in the companies and with the users beyond the limit?" Options A/B/C as in the row. Recommendation, not a decision (from the row): A "writes ... refused in the companies beyond `maxCompanies` (the customer chooses which companies stay active) and sign-in for writing limited to `seats` ...; every company stays readable, reportable, exportable and backupable; perpetual rights are never disabled by time." Consistent with D-577 Q-4 read-only scope. Risk: C holds all data hostage to one excess company; B leaves an unlicensed-use gap. Dependent: L4b wiring ("must not ship before the answer"). Separate: the signing-key allow-list blocker (D-569) needs no owner answer (engineering re-review).

### D-2. Audit 5.2 access-policy follow-ups
- `docs/SECURITY-5.2-FOLLOWUPS-2026-12-12.md:3`: "M-1 to M-3 change who may do what, so they are NOT implemented here and need an owner decision".
- M-1 (`:7-8`) widening approval does not bind the holder set: A hash of assignment set; B refuse when an assignment was created after filing; C accept. Recommendation in source: "B now ..., A later".
- M-2 (`:11-13`) reactivation revives privileged assignments: A route through approval; B revoke on disable; C accept. Recommendation in source: A.
- M-3 (`:16-18`) MFA roles policy downgrade by role substitution: A coverage by permission set; B treat as downgrade; C record. Recommendation in source: "C now with an explicit owner acceptance, B as the follow-up slice".
- L-2 (`:23-24`) re-check requester at claim: recommendation re-check ("owner-visible"). L-1 and L-3 need no owner decision.
- Risk of delay: residual privilege paths stay as described in the review; behaviour unchanged. Dependent: 5.2 close-out slice.

### D-3. 4.1 S5 security-notice mark-read privilege
- `docs/PHASE-NOTIFICATION-CENTER.md:141`: "Still open: ... mark-read (INSERT privilege owned by Phase 4.1 S5)". System 0047 (merged) grants the runtime role SELECT only (index section 3). Question: may the runtime account receive INSERT on `security_notice_read`, and by which form (new authorized migration vs runtime-privilege code)? Which form is required (migration or `SystemRuntimePrivileges` code, and whether that file counts as protected): NOT VERIFIED. No recommendation: evidence missing. Gate: D-575 audience must use verified `UserRow.TrustedEmergency`. Dependent: NC-S4 mark-read adapter.

### D-4. Local SDK push credential and related questions
- `docs/LOCAL-SDK-BROKER-PUSH-DESIGN.md:100-108` (8 questions): credential type; plan support for rulesets; identity name; size cap 50 MiB and 10 pushes/hour; rotation 90 days key / 1 h tokens / PAT 30 days; auto-deletion of stale `local/**` branches; `server_enforced` verifier mode; separate pusher uid. Recommendation, not a decision (design `:43`): GitHub App (b), PAT (a) fallback, no deploy key. Not needed before LS-001 (manual flow).

### D-5. V-10 / V-11 release identity blockers
- `docs/VERIFICATION-BACKLOG.md:16-17`: "OPEN: NOT RESOLVED. Accepted for INTERNAL development only"; needs "a distinct author or approver identity" and "a verified boundary" before release. `docs/CI-GATE-HARDENING.md:107`: "the owner rejected a second account, an organization and new infrastructure". ODP-23 = A retains both. Question for later: which identity or control will close them (the D-4 App could be one input). No recommendation: evidence missing. Blocks release acceptance only.

### D-6. Retention legal basis
- `docs/INTEGRATION-STATUS.md:443`: direction ODP-19 = A (preserve); "the per-kind boundary for `local_party` and `inventory_item` stays unclassified (no basis verified)". 4.6 Q1 (2026-12-11): audit deletion disabled "pending retention policy and legal evidence". Owner or legal reviewer action: supply the applicable legal basis per kind. Nothing becomes eligible meanwhile.

## E. Accounting decisions (D-472: only `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` and `docs/ACCOUNTING-REFERENCE-PLAYBOOK.md` entries; IFRS is the design reference, Syrian applicability R-01 PENDING-EVIDENCE, D-550)

Common source for E-1..E-7: `docs/PHASE-3.15-S6-MIGRATION-AUTHORIZATION-PACKAGE.md` (revision 5, draft SQL on `origin/feature/3.15-s6-register-draft` @ `38d7697b`, computed sha256 `ca307d1892c3fdfc6b034ae7e5082fd2749977259822bc707e739c3c61c400fa` = package text; accounting review `origin/docs/review-3.15-s6-draft-6:docs/review-records/3.15-S6-register-draft-accounting-review-6.md:19` "APPROVE (accounting) for the SQL design; M-K/M-L block later wiring/activation ... Open owner questions: Q-S6-1/2/7 then 3-6; proposed Q-NEW-A, Q-NEW-B"). Answer order per package `:96-99`. Already decided and NOT re-asked: S6 payable account = supplier role control account (D-571 option A), S7-1 inventory account (option B), exact-match valuation with tolerance disabled (2026-12-11).

VERIFIED requirements that frame E-1..E-7 (sourced, not decisions): AR-19 (playbook `:111-112`, IAS 2.10-11, D-313) receipt "Dr inventory 100 / Cr GRNI 100"; AR-20 (`:114-115`, IAS 2.10-11, IFRS 9.3.3.1) matching invoice "Dr GRNI 100 / Cr AP 100; no duplicate inventory", "Invoice difference 5 not automatically expensed or capitalized"; AR-21 (`:117-118`) freight/duty attributable to acquisition is inventory cost; AR-22 (`:120-121`) purchase return "Dr AP 20 / Cr inventory 20", "Price/cost difference and taxes require a reviewed rule". Status of these playbook entries: EVIDENCE READ, not independently resolved for Syrian entities (R-01).

### E-1. Q-S6-1 uninvoiced returns
- Quote `:39`: "(a) a sibling append-only return-clearing table in a separate authorized migration ...; (b) one register with a `kind` column (invoice, uninvoiced return) now. Recommendation: (b) decided before authorization, otherwise the S8 wiring must stay disabled. Needs the S8-2 policy (which quantity a return takes first ...)".
- Recommendation, not a decision: (b) as the package states; the S8-2 return-order policy: no recommendation: evidence missing (AR-22 says return clearing "only under approved contract"). UNRESOLVED/PENDING-EVIDENCE: which quantity a return consumes first. Risk: (a) leaves DB caps weaker than the matcher until the sibling migration. Dependent: S6 SQL revision 6 (new hash, new review), S8 wiring.

### E-2. Q-S6-2 expected tax source (and V-18)
- Quote `:40`: "Does the owner want the database to enforce it (needs the sealed order-line tax in a reviewed form), or is the application plus the journal-equals-register check sufficient?" Consequence `docs/VERIFICATION-BACKLOG.md:24`: "a supplier charging tax on every partial invoice sees later invoices refused with `cleared_tax_exceeds_expected_tax`; only the final residual share clears".
- Evidence: OR-19 (`docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md:276-282`) tax rounding PENDING-EVIDENCE, "No Syrian indirect-tax law or rounding rule read". No recommendation: evidence missing. Risk: genuine supplier tax refused at wiring; no tax rule may be invented. Dependent: matcher wiring, S12 expected-tax tests.

### E-3. Q-S6-7 invoice lines not tied to a receipt line
- Quote `:45`: "freight or landed cost ..., services or expenses, discounts, withholding, a second payable line. No approved rule says whether they are allowed on a separate-mode invoice and how they post. Options: (a) not allowed ... equality ...; (b) allowed, with a defined posting per kind (accounts and the invoice line kinds decided by the owner ...); (c) ... separate document".
- Evidence: AR-21 (attributable freight is cost of purchase) and AR-20 (differences follow an approved policy) say what the cost is, not which document carries it. No recommendation: evidence missing. Dependent: S6 SQL (lower bound vs equality).

### E-4. Q-S6-3 to Q-S6-6 confirmations
- `:41` Q-S6-3 tolerance later needs a forward-fix of the guard (confirm the route); `:42` Q-S6-4 account identity enforced by the application plus tests, not SQL; `:43` Q-S6-5 no cancel/re-approval/reversal of an invoice with rows (as enforced) or a release-row design (own migration); `:44` Q-S6-6 base currency only until 3.18.
- Recommendation, not a decision: Q-S6-6 confirm (D-565, and 2026-12-11 P10 "unsupported settlements fail closed until 3.18"); Q-S6-3 to Q-S6-5: none recorded. Q-S6-5 risk: a wrongly approved supplier invoice can only be corrected by a later document (AR-22 return/credit), never by reversal.

### E-5. Q-NEW-A period/date cutoff (review M-L)
- Review record `:11`: "no check that invoice journal date/period is not before the receipt ... Could leave debit GRNI plus payable before receipt (AR-19). Needs owner rule (Q-NEW-A)." AR-19 places the receipt entry at receipt; no read source states a rule for an invoice dated earlier. No recommendation: evidence missing. Blocks wiring, not the SQL text.

### E-6. Q-NEW-B purchase-side rounding (review L-M)
- Review record `:14`: "per-portion vs cumulative rounding (P1-3/OR-2) for purchase side NOT VERIFIED". Sales side: ODP-08 = B cumulative (D-528). Whether that policy extends to purchases: no recommendation: evidence missing (OR-2 calls rounding a configurable policy; no source prescribes it).

### E-7. V-17 stranded GRNI units
- `docs/VERIFICATION-BACKLOG.md:23`: "units 6 to 9 of a receipt ... cannot be invoiced one at a time, only together as the final residual share ... owner decision needed only if a partial-invoice policy is wanted". No recommendation: evidence missing. Default (no answer): fail-closed, a test pins that the final residual share always clears.

### E-8. S3E zero-valued receipt line
- `docs/INTEGRATION-STATUS.md:438`: "S3e ... refuses a receipt line whose explicit valuation amount is zero (`receipt_amount_required`); this is a fail-closed team reading, NOT an owner-approved rule. RECOMMENDATION (preferred): keep zero refused for Release 1".
- Evidence: OR-18 (`docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md:268-274`): same-purchase bonus units = OWNER-DIRECTION supported by an inference from IAS 2.10-11; gifts and zero-value goods PENDING-EVIDENCE ("a cost of nil follows from a literal reading of para 10-11, but whether a measurement other than nil is required or permitted is not stated in anything read"). AR-23 (`playbook:123-124`): "refuse unsupported zero-value receipt". D-528 ODP-14 policy part: independent gifts stay fail-closed pending evidence.
- Recommendation, not a decision: keep refused (A); a zero-cost rule needs evidence first. Whether ODP-14 already closes this row: NOT recorded in the register. Dependent: S3e (status of its branch NOT VERIFIED).

### E-9. R-01 / V-13 professional validation and sources (owner action)
- `docs/VERIFICATION-BACKLOG.md:19`: "allow the source hosts or supply the documents, verify each entry ..., independent review, then the specialist's validation (revenue recognition, tax treatment and rounding, inventory costing, foreign currency, opening balances)". D-550: "keep R-01 pending current authoritative Syrian legal and accounting evidence". Also needed by: Q-FX-2 rate source (3.18), tax activation (3.27 topic 6), E-2, E-6. Not a development blocker; release-blocking.

Accounting items checked and NOT carried (already decided): S4d-8 Q4/Q9/Q10 (2026-12-11 P5/P3/P4 and D-528 ODP-04); S4d-8 Q1-Q3 (ODP-25: OR-3 to OR-6 retained); Q-E items 1-5 (D-546, D-548); 3.8D Q1-Q5 except the guard diff (B-4) and REVALUATION-CONTRACT RQ-1..16 (D-255); 3.17 Q-R4/Q-R6 (D-530 ODP-17 defaults; R4 record target is a lead seam choice under D-048); 3.18 Q-FX-1..3 (2026-12-11); 3.22 clearing mapping (2026-12-11 P11); 3.27 topics 1-12, ODP-22, R5-OD3..OD5 (2026-12-11, D-578); V-12 rounding (ODP-08 direction; implementation item); ESC-1/ESC-2 (2026-12-11 P6, ESC-2); OWNER-QUESTION-5J-REGISTER (ODP-05); P1-9 categories (ODP-11 direction, exact CHECK in B-4); P1-1R (ODP-02). Inventory accounting version column (S4d-8 design 5.2 step 6) is an engineering verification, not an owner item.

## F. UI/UX choices (source `docs/UI-UX-MODERNIZATION-BATCH.md`; references `docs/QA/design-fidelity-audit/REMEDIATION-ROADMAP.md`)

### F-1. A8 navigation and tool column widths (BLK-O)
- `:21`: "navigation width and R3-vs-R5 tool column 320/205 are owner choices = BLK-O". R3 geometry `REMEDIATION-ROADMAP.md:24-25` (nav 182/56, rail default 320); `:292` "Navigation 240 px (R3 182 px) ... owner decision if it changes the shell". Options: A R3 values (182 nav, 320 tools); B production/R5 values (240 nav, 205 tools); C mixed. No recommendation: evidence missing (references conflict; CLAUDE.md requires reporting the conflict, done here). Dependent: A8 and the workspace geometry gates.

### F-2. L1-ACT activity placement
- `:73`: "only the cash voucher shows it in the History tab; Journal, Cash transfers, Commercial, Stock documents and Stocktakes keep it above the tabs. Decide one placement for all document screens". Options: History tab; above tabs. No recommendation: evidence missing.

### F-3. L3-CLIP-L1 Information Panel cap
- `:75`: "The cut is the approved 28vh cap (RG-4) with a scroll cue; removing it is a design decision: owner/design decision to raise or remove the approved 28vh cap RG-4 (or compact the calculator, D-497)". Options: keep (accept cut with scroll cue); raise; remove; compact calculator. No recommendation: evidence missing. Also `docs/VERIFICATION-BACKLOG.md:28` (V-22).

### F-4. CV-REF cash voucher reference
- `:76`: "No approved standalone cash voucher editor artwork exists". Options: supply a reference; accept production-only evidence. No recommendation: evidence missing.

### F-5. L11-QTY quantity input width
- `:77`: quantity input "68 px (EN) / 74 px (AR), below the S-role minimum of 144 px ... OR a documented adaptive exception approved by the design owner". Options: require 144 px; approve the exception. No recommendation: evidence missing.

### F-6. RM-8f owner items
- `REMEDIATION-ROADMAP.md:309`: "R4-F12 density, R4-F13 page sizes / tab memory | R4 D1..D3 | owner | RM-8f | BLOCKED". Page sizes are covered by D-365 (team decision, owner item O-3); whether D-365 closes R4-F13 D2 entirely: NOT VERIFIED. Remaining: density preference (D1) and tab memory (D3). No recommendation: evidence missing.

## G. Actions required on the owner's local machine (Windows PowerShell 5.1 + WSL Ubuntu-24.04)

State read 2026-12-13: Local SDK on main (#754, #760 merged), workers DISABLED. PR #767 (`claude/local-sdk-ps-count-fix`, head `f68aa74b`, Draft, open) fixes the reported `PropertyNotFoundStrict on Count` install failure; its independent review (`origin/docs/review-ps-count-fix:docs/review-records/local-sdk-ps-count-fix-review.md:16`) is "request changes" (1 High: the new dynamic test is likely to fail `install_tests` in the owner's validation). Branches `claude/ls-fix-encoding`, `claude/ls-fix-powershell`, `claude/ls-fix-wsl`, `claude/ls-fix-lifecycle` and `claude/ls-bundle-transfer` do NOT exist on origin (checked after `git fetch`); `docs/LOCAL-SDK-LS001-MANUAL-PUSH.md` is not present. Blocker audits: `origin/claude/ls-blocker-audit-a` (`docs/LOCAL-SDK-BLOCKER-AUDIT-A.md`, High F-01..F-04 unfixed), `origin/claude/ls-blocker-audit-b`, rehearsal `origin/claude/ls-ls001-rehearsal` (`docs/LOCAL-SDK-LS001-REHEARSAL.md`, High F-01..F-03 unfixed). NO Windows validation has passed; none is claimed. Paths assume the documented layout `C:\HASM\Repository`, `C:\HASM\AgentSDK`, distro `Ubuntu-24.04` (`docs/LOCAL-SDK-INSTALL.md:5`).

### G-1. Read-only pre-checks (available NOW; change nothing; source: audit A "One-line read-only checks")
- Node/Python as WSL root: `wsl.exe -d Ubuntu-24.04 -u root --exec /usr/bin/env node --version; wsl.exe -d Ubuntu-24.04 -u root --exec /usr/bin/python3 --version`
- System dotnet: `wsl.exe -d Ubuntu-24.04 -u root --exec /usr/bin/dotnet --version`
- BOM in kit files: `foreach($f in 'C:\HASM\AgentSDK\hasm_resource_policy.json','C:\HASM\AgentSDK\reservations\slot1.json'){ if(Test-Path $f){ $b=[IO.File]::ReadAllBytes($f); "$f : " + (($b[0..3] | % { '{0:X2}' -f $_ }) -join ' ') } }` (bad: `EF BB BF`, `FF FE`)
- Python and modules: `python -c "import claude_agent_sdk,prompt_toolkit;print('modules ok')"`
- Processor counter (localized Windows): `try{ (Get-Counter '\Processor(_Total)\% Processor Time' -SampleInterval 1 -MaxSamples 1).CounterSamples.CookedValue }catch{ 'COUNTER FAILS: ' + $_.Exception.Message }`
- Execution policy: `Get-ExecutionPolicy -List`
- Line endings: `git -C C:\HASM\Repository ls-files --eol scripts/ops/local-sdk-validate.sh scripts/ops/local-sdk/install/install-wsl.sh`
Send the outputs to the lead; they decide which audit-A fixes are urgent.

### G-2. Update and install (available after PR #767 merges)
- `git -C C:\HASM\Repository pull --ff-only origin main`
- WITHDRAWN 2026-12-13 (owner directive G-2, D-621, ODR-2026-12-13-G-2: "Never delete or overwrite modified local scripts to fix line endings without verifying clean state or preserving changes"): the former command here deleted and re-checked out every `.sh` file without a clean-state check. Do NOT run it. A replacement will be provided only in a form that first requires `git -C C:\HASM\Repository status --porcelain` to be empty, or that preserves local modifications first.
- Dry run: `powershell -NoProfile -ExecutionPolicy Bypass -File C:\HASM\Repository\scripts\ops\local-sdk\install\Install-HasmLocalSdk.ps1 -WhatIf`
- Install: `powershell -NoProfile -ExecutionPolicy Bypass -File C:\HASM\Repository\scripts\ops\local-sdk\install\Install-HasmLocalSdk.ps1`
- Then (group membership, audit A F-08): `wsl.exe --terminate Ubuntu-24.04; wsl.exe -d Ubuntu-24.04 --exec /usr/bin/id`
- Caveat: audit A F-01 (BOM in `hasm_resource_policy.json` breaks the WSL side) has no fix branch yet.

### G-3. Windows self-check (available after a fix for audit A F-02 merges; none on origin when read)
- `powershell -NoProfile -ExecutionPolicy Bypass -File C:\HASM\Repository\scripts\ops\local-sdk\install\Test-HasmLocalSdkWindows.ps1`
- Audit A F-02: line 66 reads `$c.status` under StrictMode and will throw; run it now only to collect evidence.

### G-4. Validate (available after #767's High finding and audit A F-03 are fixed)
- `powershell -NoProfile -ExecutionPolicy Bypass -File C:\HASM\Repository\scripts\ops\local-sdk\install\Validate-HasmLocalSdk.ps1`
- Prerequisite (rehearsal step 7, F-07): the WSL-root `prepare-base` command needs a documented `--config`; the lead supplies the exact line when the doc is fixed.

### G-5. Activation (owner decision + action; only after G-4 passes)
- Question: authorize activation of local workers (CLAUDE.md:206 "`local_workers_enabled` stays false until a passing validation on the owner machine is recorded and the owner runs the activation command"). Recommendation, not a decision: not before G-3 and G-4 pass and the rehearsal High findings F-01..F-03 are fixed (otherwise LS-001 cannot checkpoint and turns STALE after 60 minutes).
- Command: `powershell -NoProfile -ExecutionPolicy Bypass -File C:\HASM\Repository\scripts\ops\local-sdk\install\Activate-HasmLocalSdk.ps1 -ConfirmActivation`
- Rollback: `powershell -NoProfile -ExecutionPolicy Bypass -File C:\HASM\Repository\scripts\ops\local-sdk\install\Deactivate-HasmLocalSdk.ps1`

### G-6. LS-001 and the manual push (NOT AVAILABLE yet)
- Decided for LS-001 only (`docs/INTEGRATION-STATUS.md:449`): the owner reviews and pushes manually via bundle export/import ("branch claude/ls-bundle-transfer"). That branch and its manual-push document are not on origin. The rehearsal (`docs/LOCAL-SDK-LS001-REHEARSAL.md`, section 1) says: "Fix F-01 to F-03 before the owner is asked to run anything." Commands will follow when those land.

### G-7. Native Windows / Tauri / installer acceptance (information)
- `docs/VERIFICATION-BACKLOG.md:7-8` (V-1 builds/launch, V-2 install and upgrade: "owner VM test remains the acceptance"); E4 installer real-Windows checks (`docs/INTEGRATION-STATUS.md:445`, D-544: "verify SID and reparse points on real Windows"; Q1-Q12 otherwise answered). Owner 2026-12-11 (`docs/RESTART-HANDOFF.md:24`): owner-testing packages are DEPRIORITIZED until RC1. No action now; native acceptance stays NOT VERIFIED.

## Rows dropped (already decided or within the lead's authority)
- Draft package (26 rows): 17 carried (some split or merged), 9 dropped: A-1..A-3 (owner 2026-12-11 P3, P4, P5 and D-528 ODP-04), A-4 (ODP-25), A-5 (D-546, D-548), P-4 (#754 merged 2026-12-13), T-1 (lead seam under D-048), N-1 (D-584 routine), X-3 (documented technical acceptance, `docs/CLOUD-PG-VALIDATION.md:29`).
- Register: of the 41 rows that `owner-open` flags (12 open, 29 needs_review), 13 are carried (some combined: B-2, B-3, B-4, D-5, D-6, E-8, D-1, G-7, B-1), 28 dropped because their current text shows DECIDED, superseded or historical OPEN wording (for example CI-GATE-HARDENING rows 430/432: ruleset applied; SESSION-DIRECTIVES 439: superseded agent counts). Bullet entries checked: OWNER-QUESTION-5J-REGISTER (dropped, ODP-05), OPEN-2026-12-08-P1-9-CATEGORIES (moved to B-4), R-01 (carried as E-9).
- Finding (stale register text, not a decision): row `docs/INTEGRATION-STATUS.md:446` still says "ESC-1/ESC-2 ... is PENDING the owner decision", but `docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md` records P6/ESC-1 and ESC-2 decisions; the earlier draft package also listed S4d-8 Q4/Q9/Q10 as open although P3-P5 answered them. The lead should reconcile both in the next docs PR.

## NOT VERIFIED in this report
Correctness and review status of the SA-04/SA-05 and licensing patches (C-3, C-4); existence of a C-1 patch and of the A13 pin-removal commit; the form required for the D-3 grant; the S3e branch state (E-8); whether D-365 closes R4-F13 (F-6); which Codex access form is in use (B-2); every Windows, WSL, PowerShell 5.1, real SDK, real PostgreSQL and GitHub-side Local SDK fact (G); register rows were triaged by their current text, and review branches other than those cited were not re-read.
