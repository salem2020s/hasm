# HASM roadmap backlog and blocker re-evaluation, 2026-12-08

Status: **PROPOSAL, docs only.** This is a prioritised list of work for the lead. Nothing in it is an owner decision, an activation or an authorization. It was prepared from `origin/main` at `98427898` (PR 635) on 2026-12-08 by a research agent of lead session d092a53a. It changes no code, test, schema, protected file or register row. Trust GitHub and the canonical documents over this file where they differ.

**Why this file exists.** The owner's directive of 2026-12-08 in the lead conversation: an empty unblocked queue does not end development. This file re-checks every recorded blocker against the merged accounting knowledge base and lists independent work that can start now.

**Sources read (targeted sections only):** `scripts/ops/hasm-query.js` (`ready`, `blocked`, `owner-open`); [ROADMAP.md](ROADMAP.md) and `tools/roadmap/phases.js` (lines 181-222); [RESTART-HANDOFF.md](RESTART-HANDOFF.md) (END OF SESSION 2026-12-08); [OWNER-DECISION-REPORT-3.13-2026-12-08.md](OWNER-DECISION-REPORT-3.13-2026-12-08.md) (sections 0-2, OR-2, OR-9, OR-17 to OR-19, 4-6); [ACCOUNTING-REFERENCE-PLAYBOOK.md](ACCOUNTING-REFERENCE-PLAYBOOK.md); [ACCOUNTING-STANDARDS-AND-REFERENCES.md](ACCOUNTING-STANDARDS-AND-REFERENCES.md) (P1-9, OR-19); [PHASE-3.8C-IMPLEMENTATION-PLAN.md](PHASE-3.8C-IMPLEMENTATION-PLAN.md) (sections 6-13); [PHASE-3.15.md](PHASE-3.15.md) (section 5); [PHASE-3.14.md](PHASE-3.14.md) (section 5); [PHASE-3.8D-EXECUTOR-PLAN.md](PHASE-3.8D-EXECUTOR-PLAN.md) (E2a, E2b); [PHASE-4.1.md](PHASE-4.1.md) (slice table, M2-TOTP); [PHASE-R-attachment-retention.md](PHASE-R-attachment-retention.md); [PHASE-3.12-QUOTA-SCAN.md](PHASE-3.12-QUOTA-SCAN.md); [PHASE-4.5-EARLY-PREVIEW-PLAN.md](PHASE-4.5-EARLY-PREVIEW-PLAN.md); [VERIFICATION-BACKLOG.md](VERIFICATION-BACKLOG.md); [COORDINATION.md](COORDINATION.md) sections (c) and (g); [CI-BASELINE.md](CI-BASELINE.md); the register rows of [INTEGRATION-STATUS.md](INTEGRATION-STATUS.md) named below; the 2026-12-05 audit remediation package on branch `origin/audit/weekly-budget-2026-12-05` (`docs/QA/findings/2026-12-05/remediation/NEXT-SESSION-EXECUTION-PLAN.md`, `REMEDIATION-INDEX.md`, `OWNER-DECISIONS-REQUIRED.md`, `AUDIT-SUMMARY.md`; read with `git show`, not on `main`); open GitHub issues and pull requests (REST, 2026-12-08).

**GitHub state at writing.** Open pull requests: none. Open issues: 563, 631, 628, 559, 558, 557, 556, 555, 554, 551. All of them are `track:codex` UI work, so none is a Claude task. Work in flight: branch `feature/hardening-lows-2026-12-08` (head `c746c3e2`, D-493). It closes the Lows of PRs 624-633: one snapshot for the tracking balance list, a shared current-tracking-set helper, `revision_conflict` wording, and edits to `PHASE-3.15.md`, `VERIFICATION-BACKLOG.md` and `COORDINATION.md`. Nothing below duplicates it. Each candidate that touches the same area says so.

**Numbers.** Next free company migration: **0064** (0063 = 3.8C S4a, merged). Next free system migration: **0045** (`0044_personal_note.sql` is the last on `main`); none is allocated. Only one migration PR may be open at a time. Next free decision id: D-494 (D-493 is taken by the hardening-lows branch).

**Rules applied.**
- D-472: only reviewed answers count. "EVIDENCE READ" settles nothing by itself.
- Owner-reserved decisions stay with the owner.
- Protected files and guard changes need owner authorization.
- UI is the Codex/ChatGPT track (D-461). Claude owns APIs, backend, schema, security and tooling.
- No migration-bearing task is marked "safe today" without a caveat about migration authority. See the note under section 2.

---

## 1. Genuine blockers: re-evaluation

**Key.**
- **TRULY BLOCKED**: nothing useful can be built before the owner or the dependency answers.
- **PARTLY**: an independent preparation part exists (design document, test scaffolding, read-only tooling or a fail-closed inert build). The activation or the decision stays blocked.
- **UNBLOCKED**: buildable now under the existing decisions.
- **Changed?**: whether this status differs from the handoff of 2026-12-08 ("every remaining 3.13 slice blocked; 3.15 after S3, 3.12, 4.1, 3.8D, S4b/S6 blocked") or from `hasm-query blocked`.

| # | Blocker (id) | Blocks | Depends on | Reason (evidence) | Status now | Changed? |
|---|---|---|---|---|---|---|
| 1 | OR-1 / P1-1R (D-471, D-472) | 3.13 S4d3-5i | owner confirmation | The owner recorded a conflict between his own statements. The evidence supports A (IFRS 15 paras 31, 38, 107, 108), but evidence alone settles nothing (D-472). | TRULY BLOCKED (design-only stays) | no |
| 2 | OR-2 (V-12, D-353 M1, S4d-6 OQ-2/OQ-3) | S4d-5b activation, S4d-6d activation, S4d-8 | team measurement; owner may object | Report section 0: OWNER-DIRECTION (D-472 P1-3 "cumulative allocation"), so no owner answer is needed. The recommendation first needs a **pinned measurement of A, B and C**: the figure "168 of 5,670" is NOT VERIFIED (report section 6 item 6). | PARTLY: measurement test, then the inert variant B of the pure planner, after independent accounting review | **yes** |
| 3 | OR-3, OR-5 (S4d-8 Q1, Q10) | S4d-8 recovery | none for Release 1 | Fail-closed under D-351; nothing to build. | TRULY BLOCKED for activation (no work item) | no |
| 4 | OR-7 with OR-14 (D-473) and SoD-1 | S4d-8 recovery permissions; re-creator identity | owner (SEC) | Permission names and the identity rule are security authorizations. | TRULY BLOCKED | no |
| 5 | OR-9 (P3-6 migration framework; S4d-5b wording) | every further 3.13 migration outside the D-354 list; in practice the migration authority of other phases too (see the note under section 2) | owner (governance) | D-354 covers only the listed S4d-6/S4d3-5 migrations. | TRULY BLOCKED | no |
| 6 | OR-10 (S4d-7 tax: migration and the second replacement of `f_8b49ace7`) | S4d-7 | owner (SEC); Syrian tax PENDING-EVIDENCE | Protected guard and migration. | PARTLY: its prerequisite P1-9 (row 15) is buildable now | **yes** |
| 7 | OR-11 (slice 5k, guard `f_8b49ace7`) | 5k | owner authorization **at presentation** (D-471 P1-4) | D-471 says the team builds 5k and presents the exact body. Report section 2: prerequisites a-j appear merged, but "full verification against plan section 4 NOT VERIFIED". | PARTLY: verify conditions 1-6 read-only, then build the 5k branch and present the exact guard body. Never merge without the owner's authorization of that exact change. | **yes** (the handoff listed all of 3.13 as blocked) |
| 8 | OR-12, OR-13 (S5b margin) | S5b | owner (BIZ; migration only for OR-13) | No written design exists (report section 2). OR-13's cost basis is consistent with IAS 2 para 25. | PARTLY: write the S5b design with team default A; the code waits | **yes** |
| 9 | OR-15 (status 5/6 direct-insert gap of guards 0055/0058) | gap guard | owner (guard migration) | Guard migration, low priority. | TRULY BLOCKED | no |
| 10 | OR-16 (P3-9: no role holds the commercial-accounting permissions) | real-role acceptance of 3.13 | owner (SEC) | Preset and permission grant. | TRULY BLOCKED | no |
| 11 | OR-17 (does S4d-5b need a migration?) | S4d-5b | team | Report: "Owner needed: NO". The S4d-6 design lists 5b with migration "none" (kind-1 record of 0053). | UNBLOCKED (design and verification) | **yes** |
| 12 | OR-18 / S3E-ZERO-AMOUNT (D-422) | gifts and zero-value receipts | evidence (R-08), V-13 | Gifts: PENDING-EVIDENCE. Same-purchase bonus: OWNER-DIRECTION P1-5. | PARTLY: design the bonus allocation; the gift refusal stays | **yes** |
| 13 | OR-20 / P1-11 / OD-FIN-F (D-459) | nothing in Release 1 (interim guard applies) | owner confirmation; Phase 3.18 | The default already applies. IAS 21 paras 23 and 28 give only the 3.18 target rule. | TRULY BLOCKED (no work before 3.18) | no |
| 14 | OR-21 / P1-14 (D-319 vs OD-4) | 3.8E RR-2 informational columns | owner (BIZ) | Documented conflict. `PriceEntry` has no validity history ([PHASE-3.12-QUOTA-SCAN.md](PHASE-3.12-QUOTA-SCAN.md) selection table). | TRULY BLOCKED | no |
| 15 | OR-19 / P1-9 (and audit F-311, PKG-FIN-09 / OD-FIN-D) | S4d-7 prerequisite | none: owner direction exists | [ACCOUNTING-STANDARDS-AND-REFERENCES.md](ACCOUNTING-STANDARDS-AND-REFERENCES.md) P1-9: "change the status-quo untaxed behaviour to refusal `no_tax_rule` with explicit tax categories". Report: "Owner needed: NO". | UNBLOCKED (the lead confirms that P1-9 answers OD-FIN-D; migration need for explicit categories NOT VERIFIED) | **yes** |
| 16 | OR-22 / P1-15 (R5-OD3..OD5) | Phase 3.27 | owner (BIZ) and professional validation | | TRULY BLOCKED | no |
| 17 | OR-23 / V-10, V-11 | Release 1 acceptance | owner and Anthropic (App identity and permissions) | | TRULY BLOCKED (release only) | no |
| 18 | OR-24 / V-13 | commercial Release 1 | owner arranges the validation | | TRULY BLOCKED (owner act) | no |
| 19 | OQ-8 (third parent of tracking entries; S4a part 2) | 3.8C S4a posting of a tracked net | owner (guard and CHECK replacement beyond D-485) | Refused today with `tracked_adjustment_posting_not_available`. | PARTLY: draft the exact guard body and CHECK, with catalog-test and drill plans, for one owner presentation (the same pattern as D-485). No migration PR. | **yes** (preparation identified) |
| 20 | 3.8C OQ-1 (S3c expiry-disposal mapping, D-256 CQ-16) | S3c | owner (accounting configuration, POL in playbook AR-06) | | TRULY BLOCKED | no |
| 21 | 3.8C S6 (OQ-5) | tracked returns | a 3.13 return slice; OQ-5 is a **lead** decision | No 3.13 commercial return slice carries tracking today. | TRULY BLOCKED for code. The lead can record OQ-5 in `COORDINATION.md` now. | no |
| 22 | 3.8C OQ-4 / D-257 (reservations) | the phase-completion criterion "reservations never exceed available stock" | none for the design | D-257: the next task of the reservation track is the stock-allocation contract design, which is planning only. | PARTLY: design document now; the roadmap split (OQ-4) belongs to the owner or lead | no (actionable) |
| 23 | 3.15 Block B (S4a, S4-S8; register OWNER-REVIEW-3.15 line 366) | purchase posting | 3.13 S3/S4 "and the counting hook, which are not on main" | **Stale.** `Commercial/PostedBusinessTransactionCounter.cs`, `CommercialInboundEffect.cs` and the `commdoc:` keys ARE on `main` now. S4a (purchase mapping) needs only S1 and Q-P1, which is answered (D-313). The activation conditions (PHASE-3.15 section 6) still apply. | PARTLY: S4a buildable inert (company and system migration). S4 and S5 need the lead to name the exact 3.13 pieces they consume. | **yes** |
| 24 | 3.14 posting (D-214 gate) | S2b voucher approval and posting, S3b transfer posting, S6 | independent accounting and security reviews **before enabling** | D-214 closes ENABLING, not building. PHASE-3.14 section 5: "Slices S1 to S3 are independent of 3.13 S3, S4 and S5b". All eleven 3.14 questions are decided (D-212, D-213, D-259 and others). `hasm-query` shows 3.14 as blocked only through the roadmap prerequisite 3.13. | PARTLY: S2b and S3b buildable inert with the gate closed | **yes** |
| 25 | 3.12 retention (D-109 basis; register R-Q1..Q3) | purge | owner answered D-221/D-222 | Register line 386: "eligibility must be re-implemented on the decided basis and reviewed; until then `retention_basis_pending` stays". `AttachmentRetentionService.cs` still answers `retention_basis_pending`. | PARTLY: R1b eligibility on the decided basis is buildable. Purge execution (R2) stays disabled. Quota persistence needs a migration (D-412 follow-up). | **yes** |
| 26 | 3.8D REVALUATION-CONTRACT (RQ-1..RQ-16) | revaluation execution | owner | | TRULY BLOCKED | no |
| 27 | 3.8D Q4 guard modification (D-199) | method conversion | owner (protected guard) | | TRULY BLOCKED | no |
| 28 | 3.8D executor E2a-E3 | back-dated replay (X1-A) | none for the inert build: Q1 decided (D-190); execution gate closed | The executor plan says "Nothing is enabled before E5". E2a has no migration and is inert by construction (`EpochWriteScope`). | UNBLOCKED (Critical risk: Opus review) | **yes** |
| 29 | 4.1 S4-S8 (register 4.1-1..6; CUTOVER-ACT) | restore approvals, recovery, emergency account, DR | D-080 resolved; CUTOVER-ACT concerns only the 4.3 activation | PHASE-4.1 slice table: S4 depends on S3 (merged); the `Q` first-grant ships fail-closed until S7. | UNBLOCKED (S4; system migration 0045) | **yes** |
| 30 | M2-TOTP (register line 400, "IN REVIEW as Draft #201, migration PENDING") | acceptance H | owner (acceptance only) | **Stale row.** PR 201 merged; `0035_totp_owner_only_trigger.sql` is on `main`. | Code UNBLOCKED and done; only the owner's acceptance H remains. The register needs a correction. | **yes** |
| 31 | 4.3 slice 7 / CUTOVER-ACT (D-081, D-144, D-229) | live restore cutover | 4.1 S4/S8; owner activation PR with a drill | | PARTLY: engine design after 4.1 S4; activation TRULY BLOCKED | no |
| 32 | 4.3-ACT (D-137, automatic backup deletion) | deletion | owner instruction plus evidence | | TRULY BLOCKED | no |
| 33 | REL-ACC (D-088, item 11) | release acceptance G | real offline-kit recovery test | | TRULY BLOCKED (release) | no |
| 34 | OD-SoD-1..4 (F-370, F-390), OD-ADM-1 (F-391) | SoD fixes, admin grant command | owner | 2026-12-05 audit package C | TRULY BLOCKED. PKG-SEC-01 Phase 1 needs OD-SoD-1. | no |
| 35 | OD-FIN-B (PKG-FIN-06 / F-352), OD-FIN-E (PKG-FIN-08b) | the respective fixes | owner | The plan says the PKG-FIN-06 obligation-account guard and edit logging "can ship under D-048". Whether that part is already on `main` is NOT VERIFIED (F-120 appears in 12 files on `main`). | PARTLY (verify first) | no |
| 36 | OD-PERF-1 (index or `pg_trgm`), OD-PERF-2 (import apply) | F-182/F-184 index, F-181 | measurement first, then the owner | | PARTLY: build the PKG-PERF-00 harness and measure now | no (actionable) |
| 37 | V-4 (restore from a pre-migration backup) | release evidence | none | An automated drill on the 5433 cluster is possible. | UNBLOCKED (test work) | **yes** (newly scheduled) |
| 38 | V-7 / F-140 (real-backend e2e scenarios) | 4.0 completion | none (capped runtime) | Adding scenarios is a normal test change, not a protected workflow change. | UNBLOCKED | **yes** (newly scheduled) |
| 39 | V-12 (rounding recovery) | Release 1 acceptance | OR-3 to OR-8 | | TRULY BLOCKED (design R0 merged, PR 588) | no |
| 40 | V-1, V-2, V-3, V-5, V-6, V-8 | release evidence | owner, Windows VM, human reviewers, target hardware | Manual or owner items. V-1/V-2 workflow extensions need the owner's instruction. | TRULY BLOCKED for agents | no |
| 41 | 4.5 E2 (Windows Service host) | installer | none: the plan says "bring forward, inert unless started as a service" | `hasm-query` reports 4.5 as blocked only through the 4.1/4.4 roadmap prerequisites. | UNBLOCKED | **yes** |
| 42 | 4.4 signed updates (4.4-Q1..Q4 decided, D-231..D-233) | update applier | 4.3; 4.1 S4 for the independent approval (D-232) | | PARTLY: package-signature verifier and compatibility checker as tooling with no apply path | no |
| 43 | 4.2 licensing (D-273, OD-12/D-215) | Trial and licence | 3.17; licensing is owner-reserved | | PARTLY: a plan document only, owner review of every commercial rule | no |
| 44 | 3.16, 3.17 | sales, AR/AP | 3.13 (and 3.14, 3.15) | | PARTLY: plan documents (Block A skeleton analogue of 3.15) | no |
| 45 | Codex items: issue 631 (RM-8h-M2, RM-8g before the next Windows preview package), issue 628 (3.8C S5 UI) | Windows preview package; S5 screens | Codex/ChatGPT track | | other track | no |
| 46 | OWNER-2026-12-04-CI-GATE-HARDENING (Draft ruleset not applied) | CI gate hardening | owner (protected files and rulesets) | | TRULY BLOCKED for agents | no |

**Totals.** 46 blockers re-evaluated. **17 changed status**: rows 2, 6, 7, 8, 11, 12, 15, 19, 23, 24, 25, 28, 29, 30, 37, 38 and 41.
- 3 are UNBLOCKED outright (rows 11, 15, 41).
- 4 are UNBLOCKED for an inert build or test work (rows 28, 29, 37, 38).
- 1 is a stale register row whose code is already merged (row 30).
- 9 are newly PARTLY, with an identified preparation part (rows 2, 6, 7, 8, 12, 19, 23, 24, 25). Two of them rest on a stale register text (row 23; row 30 above).

The other 29 stay as recorded. Rows 22 and 36 were already actionable and are scheduled below.

---

## 2. Candidate tasks

**Columns.**
- **Safe today**: Y = no owner decision, no protected file, no migration conflict. Y* = safe, but a migration is needed (see the note below). N = needs the owner or another track.
- **Scope source**: the document that defines the work.

**Note on migration authority (read before any Y* task).** Additive company migrations inside owner-approved phase plans have been merged under D-048 (for example D-470 company 0057, D-486 company 0060, D-491 company 0063, all 3.8C). [PHASE-3.12-QUOTA-SCAN.md](PHASE-3.12-QUOTA-SCAN.md) records the stricter reading: per-company quota persistence "would need a company migration, which is owner-only". OR-9 (row 5) asks the owner to formalise this. Before a Y* task starts, the lead records which reading applies and allocates the number in `INTEGRATION-STATUS.md`. Inside 3.13, only the D-354 list is authorised. Only one migration PR may be open at a time.

### (A) Implementation-ready slices (backend, API, tools; no UI)

| Rank | Id | Task | Scope source | Files (expected) | Migration | Tests | Safe today |
|---|---|---|---|---|---|---|---|
| 1 | A-1 | **3.13 OR-2 measurement, then planner variant B (inert).** Pin, in a deterministic test, the refused-composition counts of options A, B and C over the band-1 compositions of the reachability report. If B is confirmed, implement B in the pure delivery-revenue planner behind the existing seam, inert until S4d-8. | OWNER-DECISION-REPORT OR-2 "Recommended (i)"; D-353; D-375; `docs/PHASE-3.13-S4D-6A-REACHABILITY-REPORT.md` | `src/backend/Hasm.Infrastructure/CommercialAccounting/` pure planner; unit tests next to the S4d-6a planner tests | none | exhaustive band-1 test (counts pinned); final delivery exact; never over-allocates (D-350 Q9); sum of parts = line total; the existing refusals unchanged for A | Y (accounting-critical: independent Opus accounting review; owner may object to the settled OR-2) |
| 2 | A-2 | **3.13 OR-19 / P1-9: refuse a missing or expired required tax rule (`no_tax_rule`) instead of treating it as untaxed.** Supports explicit zero-rated, exempt, outside-scope and not-registered categories. Also closes audit F-311. | ACCOUNTING-STANDARDS P1-9 and OR-19; OWNER-DECISION-REPORT OR-19; audit F-311 (PKG-FIN-09) | 3.10 tax resolution and `TaxRecognitionMatrix.cs`; the commercial quote path; AR/EN error text in the same PR (`errorCodes.test.ts` parity) | NOT VERIFIED: explicit categories may need a column (then Y*) | missing rule refused; expired rule refused; each explicit category posts with its snapshot; no rate constants; deliberate, reviewed updates of the tests that expect "untaxed" | Y* (lead confirms that P1-9 answers OD-FIN-D) | **[DONE 2026-12-09: PR 646 merged (d31681be, D-520); follow-up A-2b (additive category values) OPEN for the owner.]**
| 3 | A-3 | **3.13 OR-17: S4d-5b design.** Establish whether migration 0053 (kind-1 record) suffices for delivery revenue on the original order-line terms. If yes, 5b implementation follows without a migration, inert until S4d-8. | OWNER-DECISION-REPORT OR-17; D-471 P1-3; `docs/PHASE-3.13-S4D-6-DESIGN.md` (5b row) | design document under `docs/` first | none expected | design: idempotency, source key, period gate, reversal; later code: retry and concurrency tests on the 5433 cluster | Y (docs first) | **[DONE 2026-12-09: design merged in PR 649 (docs/PHASE-3.13-S4D-5B-DESIGN.md; no migration; Q-5b-3 and Q-5b-5 OPEN).]**
| 4 | A-4 | **3.13 5k preparation.** Re-check plan section 4 conditions 1-6 on `main`, read-only, with a written result. Then build the 5k branch and its catalog test, and present the exact `f_8b49ace7` replacement body to the owner once. | D-471 P1-4; OWNER-DECISION-REPORT OR-11 and section 6 item 1 | verification note; later a migration branch (company number at merge) | yes, at merge only (protected guard, owner authorization) | catalog comparison (T9-style), COGS reclass tests, mutation proofs | Y for the verification note; N for merge |
| 5 | A-5 | **3.14 S2b voucher approval and journal creation, inert behind D-214.** Independent approver bound to the revision; number at approval; `cashvoucher:<id>` source key; derived accounting state; privileged `reverse`; D-213 no-negative-cashbox; D-259 deactivation rule. The posting stays disabled until both D-214 reviews are recorded. | [PHASE-3.14.md](PHASE-3.14.md) section 5a "S2b"; D-157, D-212, D-213, D-214, D-259, D-254 (Cash Approver preset pattern) | `Hasm.Infrastructure/Cash/*`, `Hasm.Api/Company/Cash*Endpoints.cs`, schema generator `tools/schema/company-00NN-cash-bank.cjs` | company 0064 and system 0045 (permissions and preset) | the S2 tests of section 8 that concern approval, numbering, ledger, periods and entry uniqueness; matrix rows; runtime grants; `PrivilegedAccess` pins; gate-closed proof | Y* |
| 6 | A-6 | **3.8D executor E2a: the guarded engine exception** (`EpochWriteScope` with a private constructor; the database condition re-read per entry; `GREATEST` date write; the IL caller allow-list T3/T4). E2b follows. | [PHASE-3.8D-EXECUTOR-PLAN.md](PHASE-3.8D-EXECUTOR-PLAN.md) E2a, E2b; D-190 | `InventoryCostingService` barrier, position write, executor part | none | N6, N12, N16, N22, N23; ordinary-path pin; inertness proof with empty plan and epoch tables; mutation proofs; existing suites unchanged | Y (Critical: changes an existing posting path; Opus review; the whole PostgreSQL assembly) |
| 7 | A-7 | **4.1 S4: independent-approval framework** (MAC'd rows with `mac_key_id`, a single service, restore epoch, routing of every privilege-granting route and admin-tool command, the DR-quorum first grant shipped fail-closed until S7). It unblocks 4.3 slice 7, the 4.4 production-update approval (D-232) and 4.5 E6. | [PHASE-4.1.md](PHASE-4.1.md) S4 row; D-080, D-099; register 4.1-1..6 | `Hasm.Infrastructure/Identity/*`, `Hasm.Admin/Program.cs`, endpoint table | system 0045 | enumeration test of all privilege-granting routes and commands; MAC tamper tests; restore-epoch invalidation; refusal until S7 | Y* (security: Opus review) |
| 8 | A-8 | **3.12 R1b: retention eligibility on the decided basis** (D-221: company-approved versioned policy; D-222: the LATER of the removal date and the fiscal or legal boundary of the related document; unknown basis = preserve). Purge execution (R2) stays unbuilt or disabled. | [PHASE-R-attachment-retention.md](PHASE-R-attachment-retention.md) sections 5 and 15; register R-Q1..Q3 (line 386) | `Attachments/AttachmentRetentionModel.cs`, `AttachmentRetentionService.cs` | none expected (NOT VERIFIED: the related-document boundary may need data the model lacks) | pure eligibility tests per basis; no retroactive shortening; legal hold; unknown basis preserved; API answers | Y |
| 9 | A-9 | **3.15 S4a: purchase accounting mapping** (versioned, independently approved, content hash, account rules, tax declaration rows), inert, enabling nothing. | [PHASE-3.15.md](PHASE-3.15.md) S4a row; D-313 Q-P1 A; D-254 | `Hasm.Infrastructure/Purchasing/*`, mapping service, schema generator | company and system (preset only if the owner agrees; otherwise catalog-only permission) | approval independence, hash, account-class refusals, versioning, runtime grants | Y* (lead first corrects the stale register reading of row 23) |
| 10 | A-10 | **3.8C stock-allocation contract (reservations) design document.** Creation, release, expiry, concurrency, warehouse restrictions, available stock; never oversubscribe; no document reserves silently. | D-257; [PHASE-3.8C-IMPLEMENTATION-PLAN.md](PHASE-3.8C-IMPLEMENTATION-PLAN.md) section 10; playbook AR-04 | `docs/PHASE-3.8C-RESERVATIONS-CONTRACT.md` (new) | none | test plan only (CT24 stays) | Y (docs) |
| 11 | A-11 | **3.13 S5b design (margin and cost control)** with team default A for the cost source (OR-13, IAS 2 para 25); OR-12 stays an owner question inside the document. Also the OR-18 same-purchase bonus allocation design (1,000 over 110 units, no premature rounding). | OWNER-DECISION-REPORT OR-12, OR-13, OR-18; D-207; playbook AR-16, AR-23 | design documents under `docs/` | none (the OR-13 snapshot migration would be Class B under OR-9) | test plans | Y (docs) |
| 12 | A-12 | **OQ-8 presentation package**: the exact third-parent guard body and the CHECK replacement, the allowlist entries, catalog test, drill and refusal tests. Written once for the owner, like D-485. | PHASE-3.8C plan OQ-8; D-485, D-490 | `docs/` presentation only | none now | test plan | Y (docs; owner decides) |
| 13 | A-13 | **4.5 E2: backend as a Windows Service** (service host, Kestrel endpoint and certificate binding from configuration, protected log directory). Inert unless started as a service; no key-custody decision. | [PHASE-4.5-EARLY-PREVIEW-PLAN.md](PHASE-4.5-EARLY-PREVIEW-PLAN.md) E2; audit F-413 | `Hasm.Api` host builder, `scripts/windows-preview/**` (coordinate with PKG-WIN-04/06) | none | host-mode unit tests; console mode unchanged; hosted Windows smoke where the existing workflow allows | Y |
| 14 | A-14 | **3.16 Sales and 3.17 AR/AP plan documents**, written the way 3.15 was (Block A skeletons that need nothing unbuilt; Block B posting). Owner questions are collected, not answered. | ROADMAP 3.16, 3.17; playbook AR-12 to AR-16, AR-24 to AR-28 | `docs/PHASE-3.16.md`, `docs/PHASE-3.17.md` | none | none | Y (docs) |
| 15 | A-15 | **4.4 package verifier tooling** (signature check against the publisher key, compatibility and database-version checks; no apply path). | `docs/PHASE-4.4.md` (PR 152); D-231 to D-233 | `tools/` or `Hasm.Admin` read-only verb | none | signature and tamper tests | Y (lead confirms the 4.4 plan has no newer owner item) |
| 16 | A-16 | **3.14 S3b transfer posting, inert** (after A-5; the same gate). | PHASE-3.14 section 5b | Cash transfer service | company (after A-5's) | two-sided entry, same branch and currency (Q7), gate-closed | Y* (after A-5) |
| 17 | A-2b | **P1-9 additive tax category values** (outside-scope and not-tax-registered as enforced treatments; PR 646 follow-up) | OWNER-DECISION register OPEN-2026-12-08-P1-9-CATEGORIES (docs/INTEGRATION-STATUS.md); D-520 | company migration changing the CHECK 1..4 of 0022 and the posting matrix | BLOCKED: owner question, not decided | per-category treatment enforced and reportable | owner |

### (B) Missing test coverage (real gaps, with evidence)

| Rank | Id | Gap | Evidence | Work | Safe today |
|---|---|---|---|---|---|
| 1 | B-1 | **Stale exclusion in the authorization matrix.** `EndpointPermissionMatrixTests.Excluded` still exempts `POST /stock-documents/{id}/posting/` and `/reversal` with "PR #107 in flight", which merged long ago. These two posting routes therefore have no 403 matrix rows. | `tests/integration/Hasm.Database.IntegrationTests/EndpointPermissionMatrixTests.cs` lines 171-176 on `main` | add the two rows; empty the exclusion list; registry count +n | Y (small; check overlap with hardening-lows: none seen) | **[DONE (found on main 2026-12-09): landed with PR 637 (72aa3427).]**
| 2 | B-2 | **Read-endpoint authorization is not matrix-tested** (F-142, PKG-SEC-08). The matrix covers only POST/PUT/PATCH/DELETE. GET routes such as `/stock-tracking` balances and traces, reports and `cash-movement` have no discovered 403 coverage. | matrix class comment line 29; audit F-142 | a discovery-based GET matrix (403 without permission, 404 cross-company, branch scope), mirroring the mutating one | Y | **[DONE for 401/403/non-member (PR 637, EndpointReadPermissionMatrixTests); OPEN: cross-company 404 and branch-scope read cases.]**
| 3 | B-3 | **No concurrency tests for attachment retention, legal hold and removal** (F-141, PKG-TEST-01). | `AttachmentRetentionTests.cs` has no concurrent case (grep for parallel or `WhenAll`: none) | two-connection races: hold vs eligibility; removal vs hold; policy approval vs revoke | Y (pair with A-8) |
| 4 | B-4 | **V-4: restoring a backup taken at an older schema, then migrating, is not exercised.** | [VERIFICATION-BACKLOG.md](VERIFICATION-BACKLOG.md) V-4 | an automated drill on the 5433 cluster: backup at the previous schema, restore into a clean cluster, `migrate-companies` and grant, then checksums, row counts, audit chain and invariants | Y (5433 only) |
| 5 | B-5 | **V-7 / F-140: the real-backend e2e suite lacks posting, period-close, attachment and backup flows.** | VERIFICATION-BACKLOG V-7; audit F-140 (PKG-TEST-02a-c) | add e2e-fullstack scenarios in capped batches (the e2e-fullstack job is about 40 min); no workflow change | Y (runtime budget: lead decides batch size) |
| 6 | B-6 | **Statement checks are tautological** (F-313, PKG-FIN-10). "Agrees with the trial balance" compares figures from the same query, and the comparative balance-sheet equation is never checked. | audit F-313 (not referenced on `main`) | independent recomputation from journal lines; a comparative equation test | Y (PR 668 follow-ups LOW-2 (year-end closing/carryforward, branch filter) and LOW-4 (foreign credit, non-exact rate, foreign reversal): DONE by PR 676 (tests only)) |
| 7 | B-7 | **Recorded review Lows without tests:** PR 568 L-4 (same-period settlement "allowed" case untested); PR 569 L1 (no mapping-save lock test). | RESTART-HANDOFF 2026-12-06 section 3 | add the two tests | Y (check that hardening-lows does not take them; it covers PRs 624-633 only) |
| 8 | B-8 | **3.15 S3 (D-492): the in-transaction link entry point of PHASE-3.15 section 7.1 is still a hypothesis** ("NOT verified, to be tested by S3 and S5"). S3 built skeletons without the real approval. | PHASE-3.15 section 7.1; D-492 | a READ COMMITTED status-then-link test against the existing link guard, plus refusal at other isolation levels | Y (test-only; it informs A-9 and S5) |

### (C) Security hardening

| Rank | Id | Task | Evidence | Safe today |
|---|---|---|---|---|
| 1 | C-1 | **F-240 (PKG-SEC-06):** the company MFA policy is not applied to the named-company scope of notes and preferences. Verify with a failing test, then fix. | audit F-240 (suspected, Low); not on `main` | Y |
| 2 | C-2 | **Audit the offline grant commands** `grant-system-runtime` and `grant-company-runtime` (M2-TOTP follow-up), and **F-392**: offline grants and revokes audited with a null actor and no operator. | [PHASE-4.1.md](PHASE-4.1.md) line 165 "follow-up: audit both"; audit F-392 | Y (audit block number allocated by the lead) |
| 3 | C-3 | **F-393:** `identity-audit-report --out` writes identities with default file permissions and overwrites silently. Restrict the mode, refuse to overwrite without a flag. | audit F-393 | Y |
| 4 | C-4 | **PURCHASING-S2-FOLLOWUPS L2:** the supplier re-check at submit takes no row lock on the party. Add a lock-taking variant now that S3 exists (L4 waits for the S11 endpoints). | register line 368; D-287 | Y (check overlap with hardening-lows) |
| 5 | C-5 | **Rust dependency audit for the Tauri crates.** CI runs `npm audit` and `dotnet list package --vulnerable` (`verification.yml` lines 90-110), but no `cargo audit` was found. First a read-only local report. A CI step later only through a dedicated, reviewed CI-change PR (and owner instruction if it touches `verification.yml`). Dependabot alerts are disabled for the repository (REST 403); enabling them is an owner setting. | grep of `.github`, `scripts`, `tools` | Y for the report; N for CI or settings |
| 6 | C-6 | **F-200 / PKG-SEC-07:** `-ServiceAccount` over-grants Modify on all work directories but cannot read creator-only keys. | audit F-200 (needs a real Windows run) | N (needs a Windows run) |
| 7 | C-7 | Owner-gated SoD set: F-370 (journal approval ignores the last editor; OD-SoD-1/3, migration), F-390 (Company Administrator holds approve, post and reverse; OD-SoD-2/4), F-391 (no admin grant for Retention or Commercial Approver; OD-ADM-1). | audit package C | N |

### (D) Performance and regression

| Rank | Id | Task | Evidence | Safe today |
|---|---|---|---|---|
| 1 | D-1 | **PKG-PERF-00 measurement harness**: extend `tools/loadtest` (stage 1, PR 154) with timed scenarios for the ledger report, transaction lists and single-record lookups on seeded data. No production code. | audit remediation "PERF-00 may run any time"; ROADMAP 5.1 | Y |
| 2 | D-2 | **F-180 (PKG-PERF-01):** unpaged full-collection endpoints are used to look up one record. Add by-id reads or server paging after D-1 shows the cost. | audit F-180 (confirmed, Medium) | Y (after D-1; API changes coordinated with Codex if the frontend calls them) |
| 3 | D-3 | **F-182, F-184:** the ledger report SQL rescans the posted ledger per page; `count(*) OVER()` and a leading-wildcard `ILIKE` without an index. Measure with D-1, then query rewrites without schema. Any index or `pg_trgm` change is OD-PERF-1 (owner) and a migration. | audit F-182 (suspected), F-184 | Y for measurement and rewrite; N for an index |
| 4 | D-4 | **PostgreSQL integration suite profiling.** The suite takes 25.3 min of a 27.4 min Backend PR run ([CI-BASELINE.md](CI-BASELINE.md) section 2). Produce a per-class duration report from `.trx` (`scripts/ops/test-summary.js`) and cut fixture cost in test code only (shared fixtures, fewer per-test database creations). Never change protected workflows, filters or expected counts. | CI-BASELINE | Y |
| 5 | D-5 | **Windows packaging (on demand):** PKG-WIN-04 (setup state file, resume and `-Cleanup`), PKG-WIN-06 (exit-5 rule and rehearsal); PKG-WIN-05 launcher (its workflow part needs the owner's instruction). The next preview package also waits for Codex issue 631. | audit WINDOWS-ONBOARDING-PLAN | Y for WIN-04/06 scripts; N for workflow parts |
| 6 | D-6 | **F-181 (PKG-PERF-04):** import apply holds the audit-stream lock for up to 50,000 rows. Measure the lock-hold time; the remedy is OD-PERF-2 (owner). | audit F-181 | Y for measurement only |

---

## 3. Ranked list: what an implementer can start today

The order puts the accounting critical path first (3.13, then 3.14 and 3.15, then 3.8C and 3.8D), then security, then tests and performance. One migration-bearing task runs at a time (A-5, A-7, A-9 and A-2 if it needs one, in that order of value, after the lead confirms the migration-authority reading).

1. A-1: 3.13 OR-2 measurement test, then inert planner variant B (no migration; Opus accounting review).
2. A-3: 3.13 S4d-5b design (OR-17), then a 5b implementation without a migration if 0053 suffices.
3. A-2: P1-9 `no_tax_rule` refusal with explicit categories (also F-311).
4. B-1 with B-2: fix the stale matrix exclusion and add the read-endpoint authorization matrix.
5. A-6: 3.8D executor E2a (no migration; Critical; Opus).
6. A-8 with B-3: 3.12 R1b eligibility on D-221/D-222, plus the retention concurrency tests.
7. A-5: 3.14 S2b inert voucher approval and posting path (Y*: company 0064 and system 0045).
8. A-7: 4.1 S4 independent-approval framework (Y*: system migration; it unblocks 4.3 slice 7, 4.4 and 4.5 E6).
9. C-2 with C-3: audited offline grant commands and the audit-report file hardening.
10. A-4: 5k prerequisite verification note (read-only), then the owner presentation.
11. B-4: V-4 old-schema restore drill (5433).
12. D-1 then D-4: performance harness and suite profiling.
13. A-10, A-11, A-12, A-14: design and plan documents (reservations, S5b and bonus allocation, OQ-8 package, 3.16 and 3.17 plans).
14. A-13, D-5: Windows service host and setup scripts (on demand before the next preview package).

**Needs the owner or another track (not to be started by an implementer):** rows 1, 4, 5, 9, 10, 13, 14, 16-18, 20, 26, 27, 32-34 and 46 of section 1; the merge of A-4 (guard `f_8b49ace7`); any index (OD-PERF-1); C-5 CI and settings parts; C-6; C-7; all UI work (Codex issues 551-631). The lead also corrects two stale register rows through the next docs PR: OWNER-REVIEW-3.15 ("counting hook not on main") and M2-TOTP ("Draft #201, migration pending").

## 4. NOT VERIFIED in this file

1. That P1-9 is the owner's answer to OD-FIN-D (A-2), and whether its explicit tax categories need a migration.
2. That 0053 suffices for S4d-5b (A-3 establishes it).
3. The 5k conditions 1-6 (A-4 establishes them).
4. Which 3.13 pieces 3.15 S4 and S5 consume. The counting hook and the inbound effect exist on `main`, but their review and activation state for 3.15 use was not checked.
5. Whether the PKG-FIN-06 D-048 part is already on `main` (row 35).
6. The suspected audit findings F-181, F-182, F-200 and F-240: auditor reading only, not reproduced here.
7. Whether 3.12 R1b needs data the model does not hold (the related-document fiscal boundary).
8. No test, build or measurement was run for this file. Its claims come from reading `origin/main`, the audit branch and the GitHub REST API on 2026-12-08.
