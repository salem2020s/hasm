# Owner authorization package, consolidated, revision 2 (2026-12-15, r2)

Prepared by Cloud on `claude/owner-package-2` (base `origin/feature/batch-1-2-cloud` `f0bec08fc`; refreshed after the system file rename without the `system_` infix, D-660/D-661, and the delta review `docs/review-records/mig-delta-0086-system-2026-12-15.md`). Documentation only. **Supersedes** `OWNER-AUTHORIZATION-CONSOLIDATED-2026-12-15.md` (kept for history; its numbering, the hashes of the old 0087/0089/0055 numbering and its U-table are void or replaced here). Every hash below was recomputed with `sha256sum` on the exact committed bytes on 2026-12-15 (not copied); `node scripts/ops/verify-owner-auth-hashes.js` recomputes them again from the machine-checkable blocks of section 9 (valid hashes, then the VOID ones).

## 0. READ THIS FIRST
- **NO blanket authorization and NO production activation is granted or implied.** Every authorization is individual and bound to an exact SHA-256 (D-254, D-619). A reply binds only the item it names; any byte change or renumbering voids it.
- **D-214 posting gates stay CLOSED.** Nothing here opens, tests or activates a gate. **The D-569 licensing blocker stays** (system 0055 and company 0087 are listed only so the owner sees them; neither is requestable). **System DR trust-on-first-use (TOFU), custodians and key ceremony are NOT activated** and not authorized (Q-IDN-005, D-641 item (2), Q-UPD-001).
- Numbering: `docs/strategy/mig/FINAL-NUMBERING-2026-12-15.md` (D-659) as revised by D-660: **company 0076..0087, system 0049..0055**, dense (the loader refuses gaps: a number merges only after every lower number). The Batch 0 supplement queue (`docs/strategy/batch0/supplement/OWNER-AUTHORIZATION-QUEUE.md`) is DATA; `LEAD-ANNOTATIONS.md` prevails where they differ (its old "system 0055 = DR stores" is system 0052; its "company 0089" is company 0086; the permission seed is system 0051; the 0049 file is the Migration Analyst preset). The supplement entry format is followed, with the lead's stricter status rule below.
- **Status rule (strict).** READY-FOR-OWNER-DECISION only if (a) the candidate bytes are final, (b) an independent review of THOSE bytes (record in `docs/review-records`) ends in approve with no open Critical, High or Medium, and (c) the test evidence is named. Otherwise PREPARATION with the missing piece named. DRAFT-NOT-READY stubs (no SQL) are listed separately (section 5). Obsolete hashes are VOID (section 7).
- **Test evidence, stated once.** For every SQL candidate PostgreSQL is **NOT RUN** (no record says otherwise; PostgreSQL validation on the Cloud VM only via `scripts/test-pg/cloud-validate.sh`, `docs/CLOUD-PG-VALIDATION.md`). The full-suite pass 3692/3692 at `1b90973990fe` is LOCAL EVIDENCE of the integration tree and says nothing about these files (they are not in that tree as migrations). "Test evidence named" for READY items therefore means the static evidence in the review record (generator `--check`, patch application, real `MigrationGuard.EnsureAcceptable`, PostgreSQL 17 grammar parse), plus the PostgreSQL run that the real PR must still pass on its exact head before merge (Pre-merge target validation).
- **Result: 5 items READY-FOR-OWNER-DECISION (company 0078, 0079, 0080, 0081, 0082); 7 migration items in PREPARATION (company 0076, 0086, 0087; system 0049, 0052, 0053, 0055) plus the protected-change rows PC-1..PC-9 of section 6 (all PREPARATION); 7 DRAFT-NOT-READY stubs and 1 catalog note (section 5); 2 already authorized (section 4); VOID list in section 7.** No item is requestable out of gap order: company 0078..0082 cannot MERGE before 0076 (PREPARATION) and 0077 (stub) exist.

Reply form for a READY item (one sentence per item, copy exactly): "I authorize exact bytes sha256 `<hash>` (`<path>`, company migration `<NNNN>`, reviewed commit `<sha>`) and its companion protected change `<patch path>` sha256 `<hash>` to be applied in the batch PR." The owner applies the `ci-change-approved` label (agents never do). A reply to one item does not bind another.

## 1. Numbering (D-659 as revised by D-660)

| Company | Item | Artifact state |
|---|---|---|
| 0076 | S6 supplier-invoice clearing register rev6 (DP-15) | PREPARATION (candidate, Opus delta-4 approve; FULL SUITE PASS of the patched tree outstanding) |
| 0077 | cheque forward fix A: identity key (Q-CASH-004) | DRAFT-NOT-READY stub |
| 0078 | report designer persistence | READY |
| 0079 | stock reservations | READY |
| 0080 | recurring templates | READY |
| 0081 | PA-3 reversal dimension guard | READY |
| 0082 | FX rate sources | READY |
| 0083 | cheque forward fix B (Q-CASH-005/006) | DRAFT-NOT-READY stub |
| 0084 | stage persistence M4b | DRAFT-NOT-READY stub |
| 0085 | migration evidence retention M8 (T-MIG-006) | DRAFT-NOT-READY stub |
| 0086 | indexed audit evidence (V-58 option (a)), formerly 0087 (D-659) and 0089 | PREPARATION |
| 0087 | Trial counter (D-569/DP-13 gated, LAST) | PREPARATION, not requestable |
| (none) | runtime INSERT grant (Q-INV-008): catalog change by `grant-company-runtime`, NOT a migration (D-660) | note |

| System | Item | Artifact state |
|---|---|---|
| 0049 | M2b `migration-analyst` preset | PREPARATION (candidate) |
| 0050 | operational presets | DRAFT-NOT-READY stub |
| 0051 | migration permission seed | DRAFT-NOT-READY stub |
| 0052 | DR persistent stores (Identity R-1) | PREPARATION (candidate) |
| 0053 | S5 session-revoke reason widening | PREPARATION (candidate, blocked on a guard decision) |
| 0054 | backup cutover persistence R1 | DRAFT-NOT-READY stub |
| 0055 | licence state (D-569 gated, LAST) | PREPARATION, not requestable |

Repository facts: company 0001-0075 and system 0001-0048 exist on the base. Gap consequence stated once: a dropped or delayed number voids every hash above it (the lead renumbers and the owner is told once).

## 2. READY-FOR-OWNER-DECISION (5): company 0078, 0079, 0080, 0081, 0082
Common to all five. **Reviewed commit** `74923174ab38252905b752b362ed325c00e03168` (delta 3, Opus, `docs/review-records/mig-company-final-delta2-review.md`, section "Delta 3": verdict **approve**, no Blocker or High open). Chain: `mig-company-final-0078-0087-review.md` at `cee2b7f2d8afb911eafd18f2f37716dbda2a170c` request changes (M-1 0082 permanent CHECKs, M-2 migration timeout), delta 2 at `eee51c35f468f47574aafda313bbefe3bcb7112b` request changes (M-3 0082 confirmation evidence), all closed at 74923174; the bytes of 0078-0082 (SQL, dictionary, generator, patch) are unchanged since 74923174 (verified with `git diff 74923174 HEAD` on the folder: only the 0086 files and INDEX changed). **Open findings:** no Critical, High or Medium; Low L-5 (0081 facts re-run on the renumbered tree), L-7 (lock and duration NOT MEASURED; foreign keys take SHARE ROW EXCLUSIVE on referenced tables), L-13 (two PostgreSQL fact names to add: `Design_TwoVersionsInOneTransaction_Accepted`, `Reservation_CreationTimeNotFuture`), L-11/L-12 (documentation wording), L-8 tracker row (backdated reclassification, FX slices (d)/(e)). **Validation executed (static, by the reviewer):** SHA-256 of 24 candidate/draft/patch files equal INDEX (24 of 24); the six patches applied in order on `c4b3ac94b` and each generator `--check` printed "schema files match the generator" (6 of 6), applied SQL byte-identical to the candidates; real C# `MigrationGuard.EnsureAcceptable` accepted the six candidates and refused a DROP mutation; PostgreSQL 17 grammar parse 6 of 6 and PL/pgSQL IF/ELSIF conditions 56 of 56; 14 `MigrationRunnerCommandTimeoutTests` cases passed (21 tests, 0 failed, with the probe). **PostgreSQL NOT RUN.** **Rollback:** each migration runs in its own transaction (`MigrationRunner`), so a failed run rolls back completely and is safe to retry; after it merges it is permanent (the loader refuses DROP; correction is a forward migration). All statements are additive (CREATE TABLE/INDEX/FUNCTION/TRIGGER; 0082 also one seeded INSERT of three vocabulary rows, precedent 0048/0056/0060). Default script command timeout 1800 s (`HASM_MIGRATION_COMMAND_TIMEOUT_SECONDS` 1..86400; runner code in the same PR). **Prerequisites (gap rule):** 0076 and 0077 exist and are authorized first, then 0078, 0079, 0080, 0081, 0082 in this order; the batch PR also needs the pinned count updates, the registry rows and the `CompanyRuntimePrivileges` rows (not drafted; DP-02 bookkeeping only after validation). **Owner action:** reply per item with the exact-hash sentence; the PostgreSQL run on the exact head is a merge gate, not a precondition of the decision.

### R-0078 Report designer persistence (T-RPT-006), company 0078
- Artifact ID R-0078. Path `docs/strategy/mig/final/company/0078_company_report_designer.sql.candidate`; sha256 `fd0d5a369d2d23ea43b9924018e440c5e7e546a60723ee2fdb5b826507364588` (7691 bytes).
- Also bound (not authorized separately): dictionary `CompanySchema.ReportDesigner.cs.candidate` `707b34c94579f4f16d62ff99bbe03e9b92e1ed4d150e3e48df581f8b57ca66aa` (5555 bytes); generator draft `company-0078-report-designer.cjs.draft` `9a161429210f0c0cfecfab1dccb6abb707ff5663704a3bbb775e8b35893678d4` (9216 bytes).
- Reviewed commit and verdict: see common block (approve at 74923174). Open: Low only. Owner-answer dependence: the bytes assume the recommended defaults for DP-03 and Q-RPT-003/004/005; an answer that needs a stored field voids the bytes.
- Lock/rollback/runtime privileges: foreign keys (SHARE ROW EXCLUSIVE on referenced tables), additive. Runtime (code of the same PR, not in the migration): design SELECT, INSERT, column UPDATE (names, visibility, is_disabled, current_version, revision, updated_at); version SELECT, INSERT; never DELETE/TRUNCATE.
- Companion protected diff: `docs/strategy/mig/final/company/patches/0078-protected-change.patch` `0ffe56b631737cd44e3206674d4f6f2c4437861b490dba5e12fd30bdfd46b124` (24641 bytes) (generator under `tools/schema/`, migration, dictionary, one `backend.yml` `--check` step after the 0075 step).
- Affected tasks: Local LW-M25 M-B, LW-M26 designer; Cloud CU-3b.

### R-0079 Stock reservations (T-INV-003), company 0079
- Artifact ID R-0079. Path `docs/strategy/mig/final/company/0079_company_stock_reservations.sql.candidate`; sha256 `e0f687397a8ff2eec58890e57098003631be67d31a9993ea96b053f734a227d5` (7700 bytes).
- Also bound: dictionary `CompanySchema.StockReservation.cs.candidate` `80e7f92c5d33b7295cbdfed7ced8a00a787cc370cd639469c8c57461ea045b54` (4255 bytes); generator `company-0079-stock-reservations.cjs.draft` `31bf323f4ba7474960ebd4b60326c1243220168c7b7834ea246fc8817802939a` (9499 bytes).
- Reviewed: common block (approve at 74923174; L-4 insert guard `expires_at > transaction_timestamp()` fixed). Caveat: the Q-R7 reservation-reversal WORKFLOW design (`RESERVATION-REVERSAL-RESOLUTION-DESIGN.md`) still needs its own Opus accounting review; it is not a byte of this migration. The store must write `transaction_timestamp()`.
- Lock/rollback/runtime: additive; runtime reservation SELECT, INSERT, column UPDATE (status, released_by, released_at, release_kind, release_reason, resolution_ref, revision). Permission codes `company.reservations.*` are catalogue code, not schema (NOT VERIFIED against the catalogue layout).
- Companion protected diff: `patches/0079-protected-change.patch` `b42e4c718c0fb2d91f3a58cde5ab477e780377f05721bedc8b2fee3e3f2a4d14` (23572 bytes).
- Affected tasks: Local LW-M19 M-C; Cloud CU-3f.

### R-0080 Recurring templates (T-PRT-002), company 0080
- Artifact ID R-0080. Path `docs/strategy/mig/final/company/0080_company_recurring_template.sql.candidate`; sha256 `7e10e3c3f368602ab73211d064a272b5a1d6b69bd45c0ce18cce75a4217ebc90` (8557 bytes).
- Also bound: dictionary `CompanySchema.RecurringTemplate.cs.candidate` `4afa644b2a728d756456bdba9bbf5dec112e884999a464953e5b363c94224e5e` (6213 bytes); generator `company-0080-recurring-template.cjs.draft` `67ceb507cb7b79569f74a0f196ece59f72aff2a85bac46427f931abe0782421d` (10688 bytes).
- Reviewed: common block. Owner-answer dependence: assumes recommended defaults (N-321-1/2, AR-34 are unanswered in the repository; NOT DETERMINED whether they were answered); an answer needing a stored field voids the bytes.
- Lock/rollback/runtime: adds a trigger on the existing 0073 run table (short lock, duration NOT MEASURED); runtime template SELECT, INSERT, column UPDATE (end date, payload reference, is_paused, paused_at, paused_by, revision, updated_by, updated_at); skip SELECT, INSERT.
- Companion protected diff: `patches/0080-protected-change.patch` `ff1e0e8083560361571c98d8b5a078476202458e3fc3f4702cc580b23d743a0e` (27683 bytes).
- Affected tasks: Local LW-M25 M-A; Cloud CU-3a.

### R-0081 PA-3 reversal dimension guard (T-CASH-001/002, Q-CASH-002), company 0081
- Artifact ID R-0081. Path `docs/strategy/mig/final/company/0081_company_reversal_dimension_guard.sql.candidate`; sha256 `1841fa1a68f2db55b2bae1b2f49981dd7b13174379db561eacf59b392d67ffc7` (3661 bytes).
- Also bound: dictionary `CompanySchema.ReversalDimensionGuard.cs.candidate` `b9fdf3f8e1fa89e1ef3e95dfdcdbec1a90bbac2dced479131348522aa15bcff5` (900 bytes); generator `company-0081-reversal-dimension-guard.cjs.draft` `bcace89e7da8923d03a88e48cb0760c075168e1b18436cd76779335142639431` (5638 bytes) (converted onto `lib-b6-generator.cjs`; opaque names identical to the draft).
- Reviewed: common block plus `PR-724-review.md` (design). Open Low L-5: the earlier cluster evidence (7/7 and 251/251 subset on 5433 for the 0067 draft per `PHASE-3.14-PA3-REVERSAL-DIMENSION-GUARD.md`) predates the renumbered bytes and is NOT re-run.
- Lock/rollback/runtime: one function and one trigger on the journal-entry table; not SECURITY DEFINER; no runtime privileges.
- Companion protected diff: `patches/0081-protected-change.patch` `a3db92d4f2895cc87e786caf6306445780f896001d3ad2c755d903f203274e89` (12253 bytes).
- Affected tasks: Cloud T-CASH-002, posting integrity before any D-214 gate; Local LW-M29 T-CASH-002.

### R-0082 FX rate sources and monetary classification (T-FX-001), company 0082
- Artifact ID R-0082. Path `docs/strategy/mig/final/company/0082_company_fx_rate_sources.sql.candidate`; sha256 `088b633b87b2b000ee34e7b86030ef6ba7936404461dd435e674a3640a8c52ad` (15086 bytes).
- Also bound: dictionary `CompanySchema.FxRateSources.cs.candidate` `afe5b8b443efcc41a535a9af0e0f1ab21266a120c5b2443dacd466064b747e06` (10502 bytes); generator `company-0082-fx-rate-sources.cjs.draft` `77985f6f1eb3307a727b0e50a09add4dd03715d4abbb15c6fbdffac34aa44bd3` (18297 bytes).
- Reviewed: common block; the review was an Opus database plus accounting (Class B) review of these bytes (M-1 insert-only `FxRateKind`, M-3 confirmation evidence immutable after decision, both closed). FXQ-1..6 were resolved under D-048 only (`0082-FX-RESOLUTIONS.md`); Q-FX-003/006 external evidence stay OPEN (fail closed, no source seeded); the revaluation slices (d)/(e) are separate migrations.
- Lock/rollback/runtime: additive plus one seeded INSERT of three kind rows; runtime `FxRateKind` SELECT ONLY, sources SELECT, INSERT, column UPDATE (names, description, is_active, revision, updated_at), sourced rate SELECT, INSERT, column UPDATE (status, decided_by, decided_at, decision_note, superseded_by, exchange_rate_id, revision), classification SELECT, INSERT. MigrationGuard acceptance of the INSERT: the real guard accepted it in the review probe.
- Companion protected diff: `patches/0082-protected-change.patch` `f765fb8e11126ee7b14ca362f1787280302fc77f131fb55bc76343319f902d9d` (46344 bytes).
- Affected tasks: Local LW-M19 M-B, LW-M23 M-E; Cloud CU-3e.

## 3. PREPARATION (7 migration items): what is missing for each
Common: PostgreSQL NOT RUN; owner action NONE until the missing piece exists (a hash is not requested).

### P-0076 S6 supplier-invoice clearing register rev6 (T-PUR-001, DP-15, Q-PUR-007), company 0076
- Path `docs/strategy/mig/final/s6/0076_company_supplier_invoice_clearing_register.sql.candidate`; sha256 `8effeff3a89ae2b51bcee10983f1d1aac4d856619d1becadbd84e96d521dd9aa` (35146 bytes) (329 lines). Design hash (already authorized, design only) `861463f4953688e5358b5e5db265bd9f2cee72627ddfeeaaab88780e58472abf` (item AA-2).
- Also bound: dictionary `e640fd99d5b2225073526075c086a4632deba83a6bb58cde28e2523ccd267713` (7178 bytes); generator draft `9bd15127e7003c1b81f4d5c834d0b561bf72e95dc86b850578f8737370822612` (52753 bytes); equivalence verifier `1f98f2cd27eac0067335f4de08830452d52a333b0f985a5665922c4fccd08be3` (6878 bytes); tests: PostgreSQL class 1 (10 facts) `d9fe5a736cb211ee9beb8e4bb21b9309d44c310aef02a70167f9885d1e5b1811` (15273 bytes), classes 2 and 3 (101 + 2 facts) `7e10d099f68c89d80d68e21477446c51acf009c254eba1c98dc3fb7606fb1faf` (65758 bytes), unit `e40a7ccb72f12572e35c46ad0c0d077dfb68ccb1dd753b8d4dc985d953688c0a` (11470 bytes).
- Reviewed commit `689e6f79d72d47fe7b08c1b56618904738ecbbe3` (`mig-s6-final-0076-review.md`, Opus, bytes of the candidate identical to today's: sha256 `8effeff3...` unchanged). Verdict **request changes**: H-1 (owner patch missed 16 pinned counts) and M-1 (C34 fixture) were fixed at `7bdd4f57cce4c484402b0f2e1c9fc0efb6711697` (patch regenerated, 113 authored facts, a 0075-company gate drill, embedded-first loading). **Opus delta-4 confirmation at head `13c09cf62fe64e19e8d73f76c50e65532f74a586` (record `docs/review-records/mig-s6-final-0076-review.md`, top section, branch `claude/mig-s6-review4` @3fb273a1): APPROVE; no Critical, High or Medium** (N-1 and N-4 closed; the delta-3 round at `c42185c2` was request changes for N-4). Open: N-2 (Low, test R5_57 not written, tracked). Open: M-2 (Medium, coverage: the 77 + C31..C40 cases and 16 mutants are authored but NOT RUN; the review says do not present the hash for authorization until they have run through `cloud-validate.sh`), L-1 (no committed owner record of the design approval; lead to record it in the register), L-2 (patched comments assert an authorization; write the register entry in the same change).
- Validation actually executed: unit derivation tests 5/5 (run by the reviewer and the author), equivalence verifier EQUIVALENT (two independent methods), real `MigrationGuard.Analyze` accepts; PostgreSQL 0 of 113 facts RUN.
- Lock/rollback/runtime: the R6-3 DO block takes SHARE ROW EXCLUSIVE on the commercial-document table before its check, inside the runner's single transaction, and aborts the migration (full rollback) if an approved separate-mode invoice exists. Runtime: register table SELECT, INSERT only (line in the patch); no function grant; not SECURITY DEFINER. Deadlock freedom across invoices rests on the wiring obligation (application duty until S12).
- Companion protected diff: `docs/strategy/mig/final/s6/owner-patch/s6-protected-changes.patch` `973601ea41ae2363d243b38ebe440e9f81bcb08a8a6743c9c84a8379f047f30c` (230271 bytes) (patch sha256 `973601ea41ae2363d243b38ebe440e9f81bcb08a8a6743c9c84a8379f047f30c`; generator, migration, dictionary, `CompanySchema.cs`, `CompanyRuntimePrivileges.cs`, `backend.yml` check step and registry 3634 -> 3747, the 16 pinned-count edits, two test classes). The earlier patch hashes b0d3e475..., af711ca9... and 15ec3faf... are VOID (section 7). The patch was regenerated at `13c09cf62` (N-1 and N-4 fixed); the candidate SQL `8effeff3...` is unchanged.
- Prerequisites: none below it (first number after 0075). Affected tasks: Cloud T-PUR-001 and S12; Local LW-M22 M-A.
- Missing (why it stays PREPARATION): the gate the reviewer names: a `cloud-validate.sh` **FULL SUITE PASS** of the patched tree (the 113 S6 facts, the 15 mutant flips and the 35 re-pinned tests are NOT RUN). **OWNER QUESTION:** running it needs the owner's go-ahead to push an unmerged, no-PR validation branch that contains the patch's protected-path changes (`tools/schema/**`, `backend.yml`, `CompanyRuntimePrivileges`); nothing is pushed until the owner says yes. The wiring gate stays closed.

### P-0086 Indexed audit evidence (V-58 option (a)), company 0086
- Path `docs/strategy/mig/final/company/0086_company_audit_upload_evidence.sql.candidate`; sha256 `40951257a9ef56e4fda3ac5f48550558310eaa5532d889adfbc03722542bc4a6` (1270 bytes). Also bound: dictionary `e08d21f087fe04126927924a09e7504446c6d44ad582ea1fe2467f04fc0f55e2` (734 bytes); generator `b369fa837095519859e98c72bcc3316b63887afd44390b5c4d6aa4b6fca21700` (2406 bytes).
- Reviewed commits: the Opus review covered the 0087-numbered candidate (void sha256 `ab3a80d248...`, section 7) at `cee2b7f2`..`74923174` (approve, M-2 timeout closed in code). The renumbered 0086 bytes (D-660, `6d11c8f9c`; header line only, the single `CREATE INDEX k_46a146f7 ON t_2db8cf1f (c_629e971c) WHERE c_4c6c6496 = 1600;` byte-identical) are covered by the **delta review `docs/review-records/mig-delta-0086-system-2026-12-15.md` (Sonnet 5.5, head `8afb5bd35832b1f8f2ec5ae7bf2cb9d068aa5a2a`): approve, no Critical, High or Medium** (patch chain 0078..0082 then 0086 applied, six generator `--check` OK, written file equals the candidate). It is a Sonnet delta, not a new Opus review of the final bytes.
- Missing (why it stays PREPARATION): MEASURED build duration on a seeded audit table via `cloud-validate.sh` (NOT MEASURED; plain CREATE INDEX takes a SHARE lock on the append-only audit table for the build, appends wait, CONCURRENTLY is infeasible inside the runner transaction; default timeout 1800 s, larger tables need `HASM_MIGRATION_COMMAND_TIMEOUT_SECONDS`); an index-exists schema fact.
- Runtime privileges: none. Rollback: single transaction, full rollback on failure; run the upgrade only while the API refuses the company.
- Companion protected diff: `patches/0086-protected-change.patch` `c047601e9e5733c6f50a8e10aee8ce70795bf1c4c2948753435334053a94519c` (6378 bytes).
- Prerequisites: 0076, 0077, 0083, 0084, 0085 exist first (gap rule). Affected tasks: Cloud T-SEC-005 V-58 (download-gate query by subject).

### P-0087 Trial counter (T-LIC-002 L4b), company 0087 (LAST)
- Path `docs/strategy/mig/final/company-tail/0087_company_trial_counter.sql.draft`; sha256 `eed5babf396e4f461540bf3ab35cd8b419efc09010ba314fcff315f01192041d` (13837 bytes). Logical names (needs a generator; the generated hash will be NEW). Body equals `docs/drafts/0076_company_trial_counter.sql.draft` apart from two header lines.
- Review: none for the SQL (`lic-001-signed-allowlist-review.md` e7fe4d6c is a code review). Missing: D-569 licensing High/Medium remediation and independent exact-head security re-review, DP-13 answer, L4b tables, 64-bit serial design, key custody OD-7, generator and `--check`. **Not requestable.** Affected tasks: licensing activation only.

### P-S0049 Migration Analyst preset (M2b, Q-MIG-002, D-640 OQ-2 = (a)), system 0049
- Path `docs/strategy/mig/final/system/0049_migration_analyst_preset.sql.candidate`; sha256 `0b288b1ebbe1ea33a98082f72be0e6d348c2231714c88c947cbb73a491316a43` (2108 bytes). Also bound: generator draft `eb3c92d01aea14aea05ad7abc8ecc7423779cca5368b4309698f6ffb539e1ba2` (5441 bytes).
- Reviewed commit `ce1803bc0e33382f2b3bdc5ce1b024e01462b1bd` (`mig-system-final-review.md`, Opus security and database): **no defect found in the 0049 bytes by Opus** (body equals the earlier draft apart from lines 1 and 6; Q-MIG-002 met: one privileged code `company.migration.analyze`, no assignment, Company Administrator untouched). The Opus record verdict was request changes for M-1 (0052 grant design), L-1, L-2, L-3, L-6, L-7. These are **closed**: fixes at `7833d1b8e` and the rename `a4ac59ce9` (L-7 resolved by dropping the `system_` infix) are **confirmed by the Sonnet delta review `mig-delta-0086-system-2026-12-15.md`** (approve, no Critical, High or Medium; the 0049 then 0052 patches apply on a clean checkout; open Lows: the 0052 header sentence kept to preserve the hash). SQL bytes unchanged by the fixes and by the rename.
- Missing (why it stays PREPARATION): PostgreSQL run via `cloud-validate.sh` (NOT RUN); `PresetRoles`/parity/`SystemDatabaseTests` changes; the owner's protected-change instruction for the patch (it carries the `ApprovedTriggerSwitches` entry and allow-list test pins) and no Opus review of the final protected patch (Sonnet delta only).
- Lock/rollback/runtime: the file pauses two immutability triggers for exactly this versioned change (ALTER TABLE DISABLE/ENABLE TRIGGER, brief ACCESS EXCLUSIVE on the role and role-permission tables) and inserts one role row (id `5c1b0f6e-0000-4a00-8000-00000000000e`) and one permission row; single transaction, full rollback on failure; no runtime privileges; inert (no assignment).
- Companion protected diff: `system/0049-protected-changes.patch.draft` `8ec77fc009ea5233bc883440a2abba8dd15e907e3905e0526e7832673993cfb3` (5450 bytes) (30th `ApprovedTriggerSwitches` entry, `backend.yml` `--check` line, generator, allow-list test pins and the corrected frozen-count comment; the Sonnet delta applied it). Generator copy to `tools/schema/` is protected.
- Prerequisites: company-independent; system 0001-0048 exist, so it is the next system number. Affected tasks: Local LW-M19 M-A endpoint, LW-M24; Cloud T-MIG-001 (CU-3d).

### P-S0052 DR persistent stores (Identity R-1), system 0052
- Path `docs/strategy/mig/final/system/0052_dr_persistent_stores.sql.candidate`; sha256 `f838a00d51d99c3b8a82db281ddb89423ab96e6e67bcb0a279098c4c21122659` (6667 bytes). Also bound: generator `1d6d1209657a288cd5eb5782a9154d6d2145100f24c1e806b57099bbe9d5017e` (9645 bytes); design `docs/strategy/mig/0055-DESIGN-RESOLUTION.md`.
- Reviewed commit `ce1803bc0e33382f2b3bdc5ce1b024e01462b1bd` (same record): **no defect found in the bytes by Opus** (installation table immutable, key table insert plus retire-once, nonce never updated, high-water monotonic and capped, M-5 of r4 closed); the Opus verdict was request changes only for M-1 (the companion design must grant NO runtime-role privileges on the four DR tables; DR commands run in `Hasm.Admin`). Closed: INDEX and design text corrected at `7833d1b8e`, **confirmed by the Sonnet delta** (`mig-delta-0086-system-2026-12-15.md`, approve; the SQL hash did not change; renamed `0052_dr_persistent_stores`, `a4ac59ce9`). Earlier design records r1..r4 (`docs/review-*-0055*` branches) were request changes and are superseded by the bytes review.
- Missing (why it stays PREPARATION): PostgreSQL facts; the security residuals list; the Sonnet delta is not an Opus SECURITY review of the final bytes (this is a security item, the lead decides whether a fresh Opus confirmation is required); `SystemRuntimePrivileges` completeness (no grant); code requirements from review L-6 (an UPDATE of the high-water row affecting 0 rows is FAILURE; the seeding admin command bounds the seed to the database clock). OWNER-RESERVED and not activated: TOFU first registration, custodians, key ceremony (Q-IDN-005).
- Lock/rollback: additive (6 functions, triggers, no SECURITY DEFINER, no dynamic SQL); single transaction; full pg_restore recreates triggers post-data; a far-future seed is an unrecoverable lock-out (owner-account-only residual).
- Companion protected diff: `system/0052-protected-changes.patch.draft` `7d907d1b197749b347f6c3f538d597257fd1d0655bd06cab426dcc6d85290b77` (958 bytes) (`backend.yml` only; apply after the 0049 patch).
- Prerequisites (gap rule): 0049, 0050, 0051 exist first (0050 and 0051 are stubs), so 0052 cannot merge yet and dropping 0050/0051 voids this hash. Affected tasks: Cloud T-IDN-002.

### P-S0053 Session-revoke reason widening (4.1 S5), system 0053
- Path `docs/strategy/mig/final/system/0053_session_revoke_reason.sql.candidate`; sha256 `e9e289fdf34823eb3288eb2944da8a97500dd203ded496bd1317a6cd58e659ff` (1322 bytes). Also bound: generator `8309b6e142ecdb0ab7ca6b63eaea21217df80deb4fd8fbd99acf4fe8416b8dc4` (4333 bytes); spec `b1bda7d47806400251d0a172d1e65dc38518d5bd7309912e13042fb6094b28c2` (3675 bytes).
- Reviewed commit `ce1803bc0e33382f2b3bdc5ce1b024e01462b1bd`: bytes semantically the minimal widening (CHECK `k_47a2a2e9` replaced by the same CHECK with the bound 0..3); the real guard REFUSES it today (DROP CONSTRAINT). L-3 is decided by **D-661**: keep option A (replace the reason CHECK, new reason MfaRecovery) and request the protected `DROP CONSTRAINT` guard allow path in the ONE consolidated protected-change request together with system 0054; the additive `revoke_detail` column (option B, would change the bytes and the hash) is the recorded fallback if the owner declines the guard path. The Sonnet delta confirmed the spec additions (refusal of `IF EXISTS`/`CASCADE`/`RESTRICT`/combined actions, `ADD CONSTRAINT` pairing).
- Missing (why it stays PREPARATION): the protected guard change PC-1 does not exist as a patch and has no security review, and today's guard REFUSES this file; without it 0053 cannot load; then the PostgreSQL run. ALTER TABLE on the session table takes an ACCESS EXCLUSIVE lock (standard PostgreSQL behaviour; duration NOT MEASURED); no runtime privileges; single-transaction rollback.
- Companion protected change request (not applied): `system/PROTECTED-CHANGE-REQUEST-DROP-CONSTRAINT.md` `ab1486fb37dc76e2e8a4d883bc1dc2d6641ce724475536d5b15d14394dc8d80a` (3981 bytes) (`ApprovedConstraintDrops`, a narrow `MigrationGuard` regex, tests; covers 0053 and 0054).
- Prerequisites: 0049..0052 exist first; 0054 after it. Affected tasks: S5 offline MFA recovery (P-IDENT).

### P-S0055 Licence state (T-LIC-002 L4a), system 0055 (LAST)
- Path `docs/strategy/mig/final/system/0055_licence_state.sql.draft`; sha256 `5975018019b3470bc9f5e64791848d3f34bc147cbf05d0cd87af72e8563ab166` (8049 bytes). Logical names (needs a generator; NEW hash). D-569 blocker, DP-13. Review: none for the SQL. **Not requestable.** Affected tasks: licensing activation only.

## 4. Already authorized (NOT outstanding; listed so nothing is lost)
- **AA-1 DP-18 installer exemption protected test patch (revision 3).** `docs/owner-requests/PLAN-EXECUTION-INSTALLER-EXEMPTION-PROTECTED-CHANGES.patch` at commit `2521a5fe993d312582eb799fc2437beb24e0773a`, sha256 `fb900110a3b8d13368cc4007a365467e92c0a0e636bbb50bdaee88d50d1ee86e` (18775 bytes). Independent review `installer-exemption-patch-review.md` round 3 approve (R2-1 High and R2-2 Medium closed). Recorded as authorized per the lead's brief of 2026-12-15 (the register row is lead-maintained). Validation: reviewer ran apply-check, scratch build, real-type harness; PostgreSQL execution of the patched class and hosted discovery of the raised registry count (4 to 5, header 3397 to 3398) NOT RUN; merge stays gated by a real-Windows run. Affected: Cloud installer PR (B-16).
- **AA-2 DP-15 design only (Q-PUR-007), S6 rev6 design.** `docs/drafts/company-supplier-invoice-clearing-register-rev6.sql.draft`, sha256 `861463f4953688e5358b5e5db265bd9f2cee72627ddfeeaaab88780e58472abf` (45598 bytes); design-stage approval only, no SQL bytes, no number; independent review `pkg-purch-review-delta2.md` at `703d50da7c2f671f8f3e4ffd30252d674c0ae69f` approve. Recorded as authorized (design only) per the lead's brief; `S6 review L-1` asks the lead to record the owner's reply in the register. The exact SQL is P-0076 (separate approval).

## 5. DRAFT-NOT-READY stubs and notes (no SQL; NOT requestable; listed separately)
Each: path, sha256, spec gap, protected change, prerequisite. All validation n/a; reviewed none.

| No. | Path (under `docs/strategy/mig/final/`) | sha256 | Gap / protected change | Affected tasks |
|---|---|---|---|---|
| company 0077 | `company-tail/0077-cheque-identity-key.DRAFT-NOT-READY.md` | `9143f4f3d6daf0aa6b27b342b7e12da3c9209f64a19e57a5ac6ddf2c2de61d57` (2494 bytes) | Q-CASH-004 identity key; allow path for the old unique-key replacement; blocks 0078..0087 by the gap rule | T-CASH-008 |
| company 0083 | `company-tail/0083-cheque-represent-outgoing-states.DRAFT-NOT-READY.md` | `bc007b9c8e862b680729dbb441024626d829078cb0f325ca066930c84a8caf6f` (3002 bytes) | Q-CASH-005/006; `ApprovedFunctionReplacements` for `f_de1c4b3e` | T-CASH-005/008 |
| company 0084 | `company-tail/0084-stage-persistence-m4b.DRAFT-NOT-READY.md` | `f8109cd0e15f5a1f0e7d14b9d6b142b23029ed9548eff191d0a79ef463214e82` (2239 bytes) | Q-MIG-009; `--check` line, runtime grants | T-MIG-002 |
| company 0085 | `company-tail/0085-migration-evidence-retention-m8.DRAFT-NOT-READY.md` | `401d8bb557a0975c2b4f43d6ba08044a54399f62a02e2b4b5b61f636f12ea714` (2022 bytes) | T-MIG-006 M8 encrypted originals | T-MIG-006 |
| (catalog) | `company-tail/runtime-insert-grant.CATALOG-CHANGE-NOT-A-MIGRATION.md` | `e8989576f699a2dc169a37edd806a0fae57fe38b78ad90acb486adb9d3ed2b66` (876 bytes) | Q-INV-008: change to `CompanyRuntimePrivileges` by `grant-company-runtime`, NOT a migration (D-660); no number allocated | T-INV-007 |
| system 0050 | `system/0050-operational-presets.DRAFT-NOT-READY.md` | `ff16c36b45382783f5a8e12571f02325f2def27f3e436d525ff72846161ff5eb` (3167 bytes) | T-ADM-001, Q-ADM-001/003; preset matrix; blocks 0051..0055 | T-ADM-001 |
| system 0051 | `system/0051-migration-permission-seed.DRAFT-NOT-READY.md` | `2fcc1d9ab9157d1932190efde962390c4d4e809ff2e803926238d221f58b41e2` (2442 bytes) | T-MIG-002 M4b permission codes (D-578; Q-MIG-003 per annotations) | T-MIG-002 |
| system 0054 | `system/0054-backup-cutover-persistence.DRAFT-NOT-READY.md` | `25a98f54837d6e3391cf8af611e0975cfc925218392c7a3e02d2d10c97b0cd51` (3040 bytes) | T-BKP-001 R1; two DROP CONSTRAINT (shared guard path) | T-BKP-001 |

## 6. Protected-change request drafts and prepared patches (owner instruction plus owner-applied `ci-change-approved` label each; nothing applied)
Items that are exact-byte patches and have NO independent review record yet are PREPARATION (review missing); none is READY.

| Id | Path and sha256 | Content, status, missing |
|---|---|---|
| PC-1 DROP CONSTRAINT guard path | `system/PROTECTED-CHANGE-REQUEST-DROP-CONSTRAINT.md` `ab1486fb37dc76e2e8a4d883bc1dc2d6641ce724475536d5b15d14394dc8d80a` (3981 bytes); spec `system/0053-protected-changes.md` `b1bda7d47806400251d0a172d1e65dc38518d5bd7309912e13042fb6094b28c2` (3675 bytes) | Request draft (not a patch; D-661 chooses this path for 0053 and 0054): `ApprovedConstraintDrops.cs`, narrow `MigrationGuard` regex (whole top-level `ALTER TABLE .. DROP CONSTRAINT`, no `IF EXISTS`/`CASCADE`, paired with an `ADD CONSTRAINT .. CHECK` on the same table, review L-3), tests. Missing: patch against `MigrationGuard.cs`; independent security review; the owner's instruction (one consolidated protected-change request). Fallback if declined: option B (additive column). Serves system 0053, 0054 (DP-12, D-661). |
| PC-2 company `backend.yml` generator steps and companion code, 0078-0082, 0086 | six patches under `company/patches/` (hashes in sections 2 and 3: 0078 `0ffe56b631737cd44e3206674d4f6f2c4437861b490dba5e12fd30bdfd46b124` (24641 bytes); 0079 `b42e4c718c0fb2d91f3a58cde5ab477e780377f05721bedc8b2fee3e3f2a4d14` (23572 bytes); 0080 `ff1e0e8083560361571c98d8b5a078476202458e3fc3f4702cc580b23d743a0e` (27683 bytes); 0081 `a3db92d4f2895cc87e786caf6306445780f896001d3ad2c755d903f203274e89` (12253 bytes); 0082 `f765fb8e11126ee7b14ca362f1787280302fc77f131fb55bc76343319f902d9d` (46344 bytes); 0086 `c047601e9e5733c6f50a8e10aee8ce70795bf1c4c2948753435334053a94519c` (6378 bytes)) | Each adds the generator, migration, dictionary and ONE `backend.yml` step; applied in sequence in a throwaway worktree by the reviewer (0078..0082, 6 of 6 `--check` OK). The 0086 patch was rebuilt after the renumbering and has no review. When 0076/0077 and the cheque numbers land first, the anchor moves and each patch is re-based and re-hashed. |
| PC-3 S6 | `s6/owner-patch/s6-protected-changes.patch` (hash in P-0076) | includes `backend.yml` step and registry 3634 -> 3747 (DP-02 bookkeeping, only after validation); Opus delta-4 approve at `13c09cf62`. |
| PC-4 system | `system/0049-protected-changes.patch.draft` `8ec77fc009ea5233bc883440a2abba8dd15e907e3905e0526e7832673993cfb3` (5450 bytes); `system/0052-protected-changes.patch.draft` `7d907d1b197749b347f6c3f538d597257fd1d0655bd06cab426dcc6d85290b77` (958 bytes) | see P-S0049, P-S0052; the revised 0049 patch is not re-reviewed. |
| PC-5 SA-04 pin Actions to commit SHAs | `b177437b1749198652443d936b96619a2923cee8:docs/protected-diffs/sa04-pin-actions-to-sha.patch` `cc76eec65bd9d5d41ba3dd1dcc00fdeefa4ef3d6ba2a95cd1b30847c3d2b9c50` (54598 bytes) | final patch; provenance of the seven pinned SHAs NOT verified; no independent review; first hosted run. Q-SEC-002. |
| PC-6 SA-05 Rust audit + Dependabot | `b177437b...:docs/protected-diffs/sa05-rust-audit-and-dependabot.patch` `14d3370c2ead011f6d763d4bf751719df01e7da8d9cf2765c9b64ac35623fff7` (1860 bytes) | revised (the original `1cb6fcd6...6b` fails an existing test); `cargo audit` not run; no review. |
| PC-7 licensing service CI workflow (step 1) and required-check registration (step 2) | `b177437b...:docs/protected-diffs/c4-licensing-workflow.patch` `a90544f034dd9c137a3b01f5944944774d990962f91d6af48a7f9221667bb49e` (6853 bytes); `docs/protected-diffs/licensing-tests-ci-step2-required-check.patch` `ca60a437c62784283322a52f8d969fab4b127906a332869a66a52fefe3a10e12` (2461 bytes) | D-591 needs both exact patches reviewed (none recorded); the expected count 76 comes from a test listing, not an executed run; step 2 only after step 1 ran green on `main`. Q-LIC-004. |
| PC-8 MigrationGuard V-14 hardening | `b177437b...:docs/protected-diffs/c5-v14-migration-guard.patch` `32769cc06d6fc6931c90f337ab55aa404c7e30692cdef7d9cc75368d4ddbffd9` (11891 bytes) | needs a security and database-integrity review; only 305 guard tests were run by the preparer; PostgreSQL suite NOT RUN. D-592. |
| PC-9 pre-assignment audit rule in `CLAUDE.md` | `docs/owner-requests/PRE-ASSIGNMENT-AUDIT-PROTECTED-CHANGES.patch` `447fdcb728fc81476d6ec76b8280618eff85fc58c93fc55a8cf2bcdd80700694` (3240 bytes) | whether the owner already authorized it is NOT DETERMINED; no review. |
| PC-10 (no artifact) | n/a | `.github/required-checks.json` entries (rust-audit, licensing, only after green runs), `tools/verify/**`, `.github/secret-scan-allow.json`, `.github/CODEOWNERS`, C-6 A13 pin removal (the Codex A13 commit does not exist), Q-SEC-001 workflow-file protection: nothing prepared. |

## 7. VOID hashes (do not authorize; superseded by renumbering or re-generation)
All of these are verified in section 9 (block `void-hashes`) so no one can confuse them.
- Old company numbering 0087/0089/0088 and old 0076 trial counter: the V-58 candidate at the 0087 number, its 0087 patch, the earlier draft at 0089, the Trial counter at 0088 (`1fe63fb4...fec4`) and at 0076 (`0417e809...`); old system 0055 DR-stores draft, its REVISED-PROPOSAL, and the older licence draft at 0049/0050 numbering (`4f6aa31c...`).
- Old M2b draft (`d438ba00...`) and its generator draft (`f959e376...`): superseded by the 0049 candidate; the older hand-written M2b draft (`80c90237...ee36`) was already void.
- Old 0081 draft (`cae71c5a...`) and the old draft generators/templates of 0078, 0079, 0080, 0082 (opaque output replaces the logical templates; "never treat the hash of a logical template as final SQL").
- Superseded patches and generators: S6 patches `b0d3e475...` (16 pinned counts missing, review H-1) and `af711ca9...` (before N-1, replaced by `15ec3faf...`), 0049 protected patch `b724acdc...` and `d9b89247...`, the three system generator drafts, the 0053 spec and the 0052 generator of earlier revisions (changed at `7833d1b8e` and by the rename `a4ac59ce9`). The SQL hashes of system 0049, 0052, 0053, 0055 did NOT change; only their paths (no `system_` infix, L-7 resolved).
- The old consolidated document's hash block is void for the SQL items; its entries for the protected CI patches are carried over unchanged in section 9.

## 8. Dependency order and owner action summary
1. Company chain order: 0076 (needs the FULL SUITE PASS run of the patched tree), 0077 (stub), then 0078..0082 (READY), 0083..0085 (stubs), 0086, 0087 last. READY items 0078..0082 can be authorized now but merge only after 0076 and 0077.
2. System chain: 0049 (closest to ready: its remaining pieces are the PostgreSQL run and the owner's protected-change instruction), 0050, 0051 (stubs), 0052, 0053, 0054, 0055 last. 
3. Supplement queue mapping (38 rows; rows with no artifact stay as in the old document section 5): Q-PUR-007 -> AA-2, P-0076; Q-RPT-006 -> R-0078; Q-INV-005/006 -> R-0079; Q-CDF-014 -> R-0080; Q-CASH-002 -> R-0081; Q-FX-* -> R-0082; Q-SEC-009/V-58 -> P-0086; Q-LIC-003 -> P-0087, P-S0055; Q-MIG-002/003 -> P-S0049, stub 0051; Q-IDN-001 -> P-S0053; Q-IDN-005/Q-UPD-001 -> P-S0052 (owner-reserved parts); Q-BKP-001 -> stub 0054; Q-MIG-009 -> stubs 0084/0085; Q-INV-008 -> catalog note; Q-WIN-001 -> AA-1; Q-SEC-002, Q-LIC-004, Q-SEC-001 -> section 6; Q-ACC-001 and the rest need no artifact now (D-214 per-gate instruction at ACT time).
4. Owner action now: decide items R-0078..R-0082 (five replies); everything else waits for the named missing piece. No reply to a PREPARATION item is requested.

## 9. Machine-checkable hash blocks (recomputed by `node scripts/ops/verify-owner-auth-hashes.js`)
Format per line: `sha256  bytes  location` (repo-relative path in the working tree, or `<40-hex commit>:<path>` for a file on another ref). Valid entries first.

```hashes
fd0d5a369d2d23ea43b9924018e440c5e7e546a60723ee2fdb5b826507364588  7691  docs/strategy/mig/final/company/0078_company_report_designer.sql.candidate
707b34c94579f4f16d62ff99bbe03e9b92e1ed4d150e3e48df581f8b57ca66aa  5555  docs/strategy/mig/final/company/CompanySchema.ReportDesigner.cs.candidate
9a161429210f0c0cfecfab1dccb6abb707ff5663704a3bbb775e8b35893678d4  9216  docs/strategy/mig/final/company/company-0078-report-designer.cjs.draft
0ffe56b631737cd44e3206674d4f6f2c4437861b490dba5e12fd30bdfd46b124  24641  docs/strategy/mig/final/company/patches/0078-protected-change.patch
e0f687397a8ff2eec58890e57098003631be67d31a9993ea96b053f734a227d5  7700  docs/strategy/mig/final/company/0079_company_stock_reservations.sql.candidate
80e7f92c5d33b7295cbdfed7ced8a00a787cc370cd639469c8c57461ea045b54  4255  docs/strategy/mig/final/company/CompanySchema.StockReservation.cs.candidate
31bf323f4ba7474960ebd4b60326c1243220168c7b7834ea246fc8817802939a  9499  docs/strategy/mig/final/company/company-0079-stock-reservations.cjs.draft
b42e4c718c0fb2d91f3a58cde5ab477e780377f05721bedc8b2fee3e3f2a4d14  23572  docs/strategy/mig/final/company/patches/0079-protected-change.patch
7e10e3c3f368602ab73211d064a272b5a1d6b69bd45c0ce18cce75a4217ebc90  8557  docs/strategy/mig/final/company/0080_company_recurring_template.sql.candidate
4afa644b2a728d756456bdba9bbf5dec112e884999a464953e5b363c94224e5e  6213  docs/strategy/mig/final/company/CompanySchema.RecurringTemplate.cs.candidate
67ceb507cb7b79569f74a0f196ece59f72aff2a85bac46427f931abe0782421d  10688  docs/strategy/mig/final/company/company-0080-recurring-template.cjs.draft
ff1e0e8083560361571c98d8b5a078476202458e3fc3f4702cc580b23d743a0e  27683  docs/strategy/mig/final/company/patches/0080-protected-change.patch
1841fa1a68f2db55b2bae1b2f49981dd7b13174379db561eacf59b392d67ffc7  3661  docs/strategy/mig/final/company/0081_company_reversal_dimension_guard.sql.candidate
b9fdf3f8e1fa89e1ef3e95dfdcdbec1a90bbac2dced479131348522aa15bcff5  900  docs/strategy/mig/final/company/CompanySchema.ReversalDimensionGuard.cs.candidate
bcace89e7da8923d03a88e48cb0760c075168e1b18436cd76779335142639431  5638  docs/strategy/mig/final/company/company-0081-reversal-dimension-guard.cjs.draft
a3db92d4f2895cc87e786caf6306445780f896001d3ad2c755d903f203274e89  12253  docs/strategy/mig/final/company/patches/0081-protected-change.patch
088b633b87b2b000ee34e7b86030ef6ba7936404461dd435e674a3640a8c52ad  15086  docs/strategy/mig/final/company/0082_company_fx_rate_sources.sql.candidate
afe5b8b443efcc41a535a9af0e0f1ab21266a120c5b2443dacd466064b747e06  10502  docs/strategy/mig/final/company/CompanySchema.FxRateSources.cs.candidate
77985f6f1eb3307a727b0e50a09add4dd03715d4abbb15c6fbdffac34aa44bd3  18297  docs/strategy/mig/final/company/company-0082-fx-rate-sources.cjs.draft
f765fb8e11126ee7b14ca362f1787280302fc77f131fb55bc76343319f902d9d  46344  docs/strategy/mig/final/company/patches/0082-protected-change.patch
8effeff3a89ae2b51bcee10983f1d1aac4d856619d1becadbd84e96d521dd9aa  35146  docs/strategy/mig/final/s6/0076_company_supplier_invoice_clearing_register.sql.candidate
e640fd99d5b2225073526075c086a4632deba83a6bb58cde28e2523ccd267713  7178  docs/strategy/mig/final/s6/CompanySchema.SupplierInvoiceClearing.cs.candidate
9bd15127e7003c1b81f4d5c834d0b561bf72e95dc86b850578f8737370822612  52753  docs/strategy/mig/final/s6/company-0076-supplier-invoice-clearing-register.cjs.draft
1f98f2cd27eac0067335f4de08830452d52a333b0f985a5665922c4fccd08be3  6878  docs/strategy/mig/final/s6/verify-candidate-equivalence.cjs
d9fe5a736cb211ee9beb8e4bb21b9309d44c310aef02a70167f9885d1e5b1811  15273  docs/strategy/mig/final/s6/SupplierInvoiceClearingRegisterTests.cs.draft
7e10d099f68c89d80d68e21477446c51acf009c254eba1c98dc3fb7606fb1faf  65758  docs/strategy/mig/final/s6/SupplierInvoiceClearingRegisterCasesTests.cs.draft
e40a7ccb72f12572e35c46ad0c0d077dfb68ccb1dd753b8d4dc985d953688c0a  11470  docs/strategy/mig/final/s6/SupplierInvoiceClearingSchemaDerivationTests.cs.draft
973601ea41ae2363d243b38ebe440e9f81bcb08a8a6743c9c84a8379f047f30c  230271  docs/strategy/mig/final/s6/owner-patch/s6-protected-changes.patch
40951257a9ef56e4fda3ac5f48550558310eaa5532d889adfbc03722542bc4a6  1270  docs/strategy/mig/final/company/0086_company_audit_upload_evidence.sql.candidate
e08d21f087fe04126927924a09e7504446c6d44ad582ea1fe2467f04fc0f55e2  734  docs/strategy/mig/final/company/CompanySchema.AuditUploadEvidence.cs.candidate
b369fa837095519859e98c72bcc3316b63887afd44390b5c4d6aa4b6fca21700  2406  docs/strategy/mig/final/company/company-0086-audit-upload-evidence.cjs.draft
c047601e9e5733c6f50a8e10aee8ce70795bf1c4c2948753435334053a94519c  6378  docs/strategy/mig/final/company/patches/0086-protected-change.patch
eed5babf396e4f461540bf3ab35cd8b419efc09010ba314fcff315f01192041d  13837  docs/strategy/mig/final/company-tail/0087_company_trial_counter.sql.draft
0b288b1ebbe1ea33a98082f72be0e6d348c2231714c88c947cbb73a491316a43  2108  docs/strategy/mig/final/system/0049_migration_analyst_preset.sql.candidate
eb3c92d01aea14aea05ad7abc8ecc7423779cca5368b4309698f6ffb539e1ba2  5441  docs/strategy/mig/final/system/system-0049-migration-analyst-preset.cjs.draft
8ec77fc009ea5233bc883440a2abba8dd15e907e3905e0526e7832673993cfb3  5450  docs/strategy/mig/final/system/0049-protected-changes.patch.draft
f838a00d51d99c3b8a82db281ddb89423ab96e6e67bcb0a279098c4c21122659  6667  docs/strategy/mig/final/system/0052_dr_persistent_stores.sql.candidate
1d6d1209657a288cd5eb5782a9154d6d2145100f24c1e806b57099bbe9d5017e  9645  docs/strategy/mig/final/system/system-0052-dr-persistent-stores.cjs.draft
7d907d1b197749b347f6c3f538d597257fd1d0655bd06cab426dcc6d85290b77  958  docs/strategy/mig/final/system/0052-protected-changes.patch.draft
e9e289fdf34823eb3288eb2944da8a97500dd203ded496bd1317a6cd58e659ff  1322  docs/strategy/mig/final/system/0053_session_revoke_reason.sql.candidate
8309b6e142ecdb0ab7ca6b63eaea21217df80deb4fd8fbd99acf4fe8416b8dc4  4333  docs/strategy/mig/final/system/system-0053-session-revoke-reason.cjs.draft
b1bda7d47806400251d0a172d1e65dc38518d5bd7309912e13042fb6094b28c2  3675  docs/strategy/mig/final/system/0053-protected-changes.md
ab1486fb37dc76e2e8a4d883bc1dc2d6641ce724475536d5b15d14394dc8d80a  3981  docs/strategy/mig/final/system/PROTECTED-CHANGE-REQUEST-DROP-CONSTRAINT.md
5975018019b3470bc9f5e64791848d3f34bc147cbf05d0cd87af72e8563ab166  8049  docs/strategy/mig/final/system/0055_licence_state.sql.draft
9143f4f3d6daf0aa6b27b342b7e12da3c9209f64a19e57a5ac6ddf2c2de61d57  2494  docs/strategy/mig/final/company-tail/0077-cheque-identity-key.DRAFT-NOT-READY.md
bc007b9c8e862b680729dbb441024626d829078cb0f325ca066930c84a8caf6f  3002  docs/strategy/mig/final/company-tail/0083-cheque-represent-outgoing-states.DRAFT-NOT-READY.md
f8109cd0e15f5a1f0e7d14b9d6b142b23029ed9548eff191d0a79ef463214e82  2239  docs/strategy/mig/final/company-tail/0084-stage-persistence-m4b.DRAFT-NOT-READY.md
401d8bb557a0975c2b4f43d6ba08044a54399f62a02e2b4b5b61f636f12ea714  2022  docs/strategy/mig/final/company-tail/0085-migration-evidence-retention-m8.DRAFT-NOT-READY.md
e8989576f699a2dc169a37edd806a0fae57fe38b78ad90acb486adb9d3ed2b66  876  docs/strategy/mig/final/company-tail/runtime-insert-grant.CATALOG-CHANGE-NOT-A-MIGRATION.md
ff16c36b45382783f5a8e12571f02325f2def27f3e436d525ff72846161ff5eb  3167  docs/strategy/mig/final/system/0050-operational-presets.DRAFT-NOT-READY.md
2fcc1d9ab9157d1932190efde962390c4d4e809ff2e803926238d221f58b41e2  2442  docs/strategy/mig/final/system/0051-migration-permission-seed.DRAFT-NOT-READY.md
25a98f54837d6e3391cf8af611e0975cfc925218392c7a3e02d2d10c97b0cd51  3040  docs/strategy/mig/final/system/0054-backup-cutover-persistence.DRAFT-NOT-READY.md
cc76eec65bd9d5d41ba3dd1dcc00fdeefa4ef3d6ba2a95cd1b30847c3d2b9c50  54598  b177437b1749198652443d936b96619a2923cee8:docs/protected-diffs/sa04-pin-actions-to-sha.patch
14d3370c2ead011f6d763d4bf751719df01e7da8d9cf2765c9b64ac35623fff7  1860  b177437b1749198652443d936b96619a2923cee8:docs/protected-diffs/sa05-rust-audit-and-dependabot.patch
a90544f034dd9c137a3b01f5944944774d990962f91d6af48a7f9221667bb49e  6853  b177437b1749198652443d936b96619a2923cee8:docs/protected-diffs/c4-licensing-workflow.patch
ca60a437c62784283322a52f8d969fab4b127906a332869a66a52fefe3a10e12  2461  docs/protected-diffs/licensing-tests-ci-step2-required-check.patch
32769cc06d6fc6931c90f337ab55aa404c7e30692cdef7d9cc75368d4ddbffd9  11891  b177437b1749198652443d936b96619a2923cee8:docs/protected-diffs/c5-v14-migration-guard.patch
447fdcb728fc81476d6ec76b8280618eff85fc58c93fc55a8cf2bcdd80700694  3240  docs/owner-requests/PRE-ASSIGNMENT-AUDIT-PROTECTED-CHANGES.patch
861463f4953688e5358b5e5db265bd9f2cee72627ddfeeaaab88780e58472abf  45598  docs/drafts/company-supplier-invoice-clearing-register-rev6.sql.draft
fb900110a3b8d13368cc4007a365467e92c0a0e636bbb50bdaee88d50d1ee86e  18775  2521a5fe993d312582eb799fc2437beb24e0773a:docs/owner-requests/PLAN-EXECUTION-INSTALLER-EXEMPTION-PROTECTED-CHANGES.patch
```

VOID entries (verified so that the superseded hashes are unmistakable; the same line format):

```void-hashes
1fe63fb446e650dd5be3250e316add2ea365b27b29033a0eba087b1d9d95fec4  13781  230acf527864fb792ab9c2bea0cd642f27b9bc0f:docs/strategy/mig/final/company-tail/0088_company_trial_counter.sql.draft
ab3a80d248a865e47a962dc274bc284f93d70edbee80e530654073ec64ad0b4e  1256  17f7a1a614353ee1bd5f1d89ef987114ea2a738a:docs/strategy/mig/final/company/0087_company_audit_upload_evidence.sql.candidate
6d13377a0a674f4ecab4666ab3fc91050309920ac12452c97a527f96bff4318f  6317  17f7a1a614353ee1bd5f1d89ef987114ea2a738a:docs/strategy/mig/final/company/patches/0087-protected-change.patch
bd013e2a77d3b04be38bedea516942ccfcd61496e2ce1c68518c569d8aa58e83  1111  docs/strategy/mig/drafts/0089_company_audit_upload_evidence.sql.draft
0417e8097bcea25524f9735de5aa3cdb4d6cd4adeaba65e575b6ae8da218cb5b  13603  docs/drafts/0076_company_trial_counter.sql.draft
4f6aa31c549947d09041a06d661bc25b062302341665ff3a054c8324d874f221  7858  docs/drafts/0049_system_licence_state.sql.draft
e8705d29a6fab6e5fe1c4274b011ecc13f38e80ec2b952dfb5dd403f82756f04  4586  docs/strategy/mig/drafts/0055_system_dr_stores.sql.draft
f837e481902522934c743e4cd7058ddd50cf8093298b9a27ed7a98d9c826802d  5358  docs/strategy/mig/drafts/0055_system_dr_stores.REVISED-PROPOSAL.md
d438ba0097d7d694d546c46530e5334844ac9274f903ed8474c4f0b9e5400b4a  2098  docs/strategy/mig/drafts/0049_system_migration_analysis_access.sql.draft
f959e3762db9f5c014c8c4163a514677181a8ad21316e010a55ed06ddeb801c7  5380  docs/strategy/mig/drafts/system-0049-migration-analysis-access.cjs.draft
cae71c5ad7e73c52156c604d375c83382af1fd61646d566391c025627389756e  3583  docs/strategy/mig/drafts/0081_company_reversal_dimension_guard.sql.draft
9c74669f360f771e2f29626d1cd2d8edf0540f7203370b8a3912cf118b4077e3  9310  docs/strategy/mig/drafts/company-0078-report-designer.cjs.draft
4a72a822af3b036d80c61dce72d2a36b7093036bfec1a2d14dc854b75e058216  10002  docs/strategy/mig/drafts/0078_company_report_designer.LOGICAL-TEMPLATE.sql.draft
ef9936b46d77449291f8d7019fc504a9cdd8d3ee91fc7bcd26eb2a0249a3257a  9429  docs/strategy/mig/drafts/company-0079-stock-reservations.cjs.draft
18ced651beb26b917b9df99ae0c45cc7aafbdf9d752a5428c78dac753b5ce994  10172  docs/strategy/mig/drafts/0079_company_stock_reservations.LOGICAL-TEMPLATE.sql.draft
bd03e6f9cc41a61289344b883a78b4a76bcd5644269e4c52831a6dd83ec1ed8e  10782  docs/strategy/mig/drafts/company-0080-recurring-template.cjs.draft
f4e214205f9c01ca87fa24de535732ca58090424882742f4ee0e2aaf7f3d1ae8  11155  docs/strategy/mig/drafts/0080_company_recurring_template.LOGICAL-TEMPLATE.sql.draft
25eb104575bff2ede754b2cff4dee9c35189c08b7df6374d8b135f713f487b89  14666  docs/strategy/mig/drafts/company-0082-fx-rate-sources.cjs.draft
3f3f306cde5b4c84deca54df5ad64e40c1df979abbf401e359a17af20b0b765c  16142  docs/strategy/mig/drafts/0082_company_fx_rate_sources.LOGICAL-TEMPLATE.sql.draft
b0d3e4756a226a0459c8c705d0dd3970eb650ed609735558c2cda6303d2dcf3a  155038  689e6f79d72d47fe7b08c1b56618904738ecbbe3:docs/strategy/mig/final/s6/owner-patch/s6-protected-changes.patch
b724acdc14673324d1337103ab49bc8406a1566922ed2f1d0b1f0a4311a2fdbc  2373  ce1803bc0e33382f2b3bdc5ce1b024e01462b1bd:docs/strategy/mig/final/system/0049-protected-changes.patch.draft
7930ec6b4ea8fae39608b622b83439ec0c2d52c81ec9cfd0b43759807db995e1  9635  ce1803bc0e33382f2b3bdc5ce1b024e01462b1bd:docs/strategy/mig/final/system/system-0052-dr-persistent-stores.cjs.draft
af711ca99a4804f5ecd64a28b41e7bed46a207358dff0252ddae648937a126aa  230183  7bdd4f57cce4c484402b0f2e1c9fc0efb6711697:docs/strategy/mig/final/s6/owner-patch/s6-protected-changes.patch
15ec3faf409bf0140b11b608e3789aa697528fd29fdb7d098fd8da91b528eebf  230183  c42185c2398f2e877edd2ce485c56c84c569de4e:docs/strategy/mig/final/s6/owner-patch/s6-protected-changes.patch
d9b892471a86598ba045f562cfecfc932e0149bbcc12c942e8de15d54c4481e4  5407  7833d1b8e338d3946fe8779684fe3d1f99d78250:docs/strategy/mig/final/system/0049-protected-changes.patch.draft
9ecdd6b874ca47f144ac79fbc35098fbc83910b097c577984fd3ecfcf847f82f  5448  7833d1b8e338d3946fe8779684fe3d1f99d78250:docs/strategy/mig/final/system/system-0049-migration-analyst-preset.cjs.draft
49e2f403038a8fc7afb46fa163c44b4bbb24a5ffb79f3c0d3181a0dfea91ef42  9652  7833d1b8e338d3946fe8779684fe3d1f99d78250:docs/strategy/mig/final/system/system-0052-dr-persistent-stores.cjs.draft
ba641e9dae9f0c5491c77c66421a0df7159c4ea248e5666c171caea8c536f31e  4340  7833d1b8e338d3946fe8779684fe3d1f99d78250:docs/strategy/mig/final/system/system-0053-session-revoke-reason.cjs.draft
7e20d31390f0b8235664251c89f453d453903a004ab4f1972a091883dde1f56f  3689  7833d1b8e338d3946fe8779684fe3d1f99d78250:docs/strategy/mig/final/system/0053-protected-changes.md
```

## 10. NOT VERIFIED / limits
- No PostgreSQL run exists for any SQL candidate of this document; no SQL was executed in this task (docs only). The 3692/3692 full-suite result is LOCAL EVIDENCE of the integration tree only.
- Review verdicts were read from the committed records, not re-run. The S6 Opus delta-4 confirmation is recorded (approve); its bytes have still never run on PostgreSQL. The `docs/review-*-0055*` design-review branches were read by their recorded heads only.
- Whether N-321-1/2 and AR-34 (assumed by R-0080) and the DP-03/Q-RPT answers (assumed by R-0078) were answered, and whether PC-9 was authorized, could not be determined from the repository.
- Statements that the real MigrationGuard accepted a file come from the review records; the set-level guard and loader were NOT run (gap 0076/0077).
