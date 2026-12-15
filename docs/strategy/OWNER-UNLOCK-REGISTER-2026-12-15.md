# Owner unlock register (2026-12-15)

Prepared by Cloud on `claude/owner-unlock-register` (base `origin/feature/batch-1-2-cloud` `5e5177ef8`). Documentation only. It CONSOLIDATES, it does not replace, `docs/strategy/mig/OWNER-AUTHORIZATION-CONSOLIDATED-2026-12-15-r2.md` (the exact-hash package, refreshed separately by the lead) and the gated-phase table B of `docs/strategy/v4/LOCAL-BACKEND-PHASE-CANDIDATES-2026-12-15.md`. **Nothing here authorizes, applies or activates anything; no owner approval is stated that is not in the register.** Facts are marked VERIFIED only where I recomputed or read them in the tree; everything else is quoted from the named record and carries its limits.

## 0. Findings first (read before acting)

1. **Hash verification.** `node scripts/ops/verify-owner-auth-hashes.js` printed `OK: 65 valid entries and 60 void entries match (125 total)`. I also recomputed with `sha256sum` every company candidate (0078, 0079, 0080, 0081, 0082, 0086), the six company patches, R-CAT-1, the system candidates 0049, 0052, 0053, the PC-1 request and the system patches 0049 and 0052: **all equal the package**. No mismatch in any VALID entry.
2. **S6 patch hash drift (finding, not a verifier failure).** The package lists the S6 protected patch as `10b2896c...e0d8d` (blob at commit `f129dbac2`). The patch file in the tree today (`docs/strategy/mig/final/s6/owner-patch/s6-protected-changes.patch`, commit `431e336ab`, newer) has sha256 **`b2b1c7093135e6d2ee6ea8ad4cadd7132ef2c148186b2d773a1ac932c6629bfa`** (VERIFIED by `sha256sum`). `10b2896c` is therefore superseded by delta-7 and must be treated as VOID for authorization (the verifier still passes because it checks that blob at the named commit). The candidate SQL `8effeff3...9dd9aa` is unchanged (VERIFIED). Status of `b2b1c709`: **VALIDATION PENDING**. `docs/AUTONOMOUS-PROGRESS.md` line 290 says "S6 delta-7 full-suite run still in progress; NOT a pass until FULL SUITE PASS", and no `FULL SUITE PASS` for delta-7 is recorded in that file or in the S6 `STATUS.md` (which still describes a "PREPARED FOR OWNER REVIEW" state and the 113 facts as NOT RUN). I found no independent review record bound to `b2b1c709`.
3. **Package count drift.** `docs/INTEGRATION-STATUS.md` (row OWNER-AUTHORIZATION-CONSOLIDATED-...-r2) says "60 valid + 22 void"; the verifier now reports 65 + 60. Cosmetic; the lead's refresh should align the row.
4. **Chain patches may need re-basing.** The six company patches were "re-issued on top of the S6 patch" `10b2896c` (package, patch chain section). S6 has since been regenerated (`b2b1c709`); I did not test whether the six apply on top of it. Treat as NOT VERIFIED; if the anchor moved they are re-hashed and any authorization given on today's hashes is void.
5. **Artifacts newer than the package, status unknown.** The tree now also holds `company/patches/integration-pins-0077-0086.patch` (sha256 `f6b08943...0567b6`), `pg-tests-0078-0086.patch` (`4b9f1d99...9b68`) and four more `pg-tests-*` patches. The package says the integration pins are "NOT yet prepared". They are not in the package and I found no review record for them. Not asked of the owner; flag for the lead.
6. **Gap rule is the structural blocker for the whole company chain.** Authorizing the six READY company hashes does not let any of them MERGE: the loader refuses gaps, and 0076 (VALIDATION PENDING) plus 0077, 0083, 0084, 0085 (DESIGN INCOMPLETE stubs) must exist first. Authorization still unlocks DEVELOPMENT (see section 4: Local treats an owner-authorized schema as existing, precedent 0074/D-587), but only the stubs and S6 unlock MERGE.

## 1. Status vocabulary (strict)

- **AUTHORIZABLE NOW**: exact bytes final, independent review of THOSE bytes recorded as approve, no open Critical/High/Medium (package status rule). PostgreSQL is NOT RUN for every SQL item; that run is a merge gate on the exact head, not a precondition of the owner's decision (package section 2).
- **VALIDATION PENDING**: bytes exist and were reviewed, but a required test run has not passed.
- **DESIGN INCOMPLETE**: no SQL, a stub, or a protected patch that does not exist yet; the owner is not asked for a hash.
- **EXTERNAL EVIDENCE**: legal, professional or commercial input that no agent can produce.
- **DECISION**: a question to the owner (recommended answer and consequence given).

## 2. Items that need an owner action, by artifact

### 2.1 Exact-hash authorizations (SQL and protected patches)

| Id | Item (company/system number) | Artifact, sha256 (recomputed) | Status | Owner action |
|---|---|---|---|---|
| OA-01 | company 0078 report designer persistence | `docs/strategy/mig/final/company/0078_company_report_designer.sql.candidate` `360950f4fb4cb5a78673f38913a0a750342abb2589af057745f1800032718475`; patch `patches/0078-protected-change.patch` `6da9ddd1eac1458ab1c613ecba442ef388fd7118db702c8637e0b29bcd971c97`. Review: `resv-resolve-code-review-2026-12-15.md` item 3 approve; chain review `company-patch-chain-review-2026-12-15.md` approve | AUTHORIZABLE NOW (PostgreSQL NOT RUN; chain assumptions of package section 2) | Reply with the package sentence (exact bytes and companion patch hash). |
| OA-02 | company 0079 stock reservations + Q-R7 resolution record | `0079_company_stock_reservations.sql.candidate` `310f76f57592f568061b0b43d1f77954b4030b4018bf26d45c788ecfd46b4d08`; patch `82a61300...03e6` (`82a6130000860147bbe04e9a4934489b8f8b26aba1f299fa02b958e2db4d03e6`) | AUTHORIZABLE NOW as chain item (Lows only; PostgreSQL NOT RUN) | Same form. |
| OA-03 | company 0080 recurring templates | `0080_company_recurring_template.sql.candidate` `1538d7a3368ffeb1efedb97d47ad947eb4074494544c7517c2518d710dabd282`; patch `c7e6417c58b1481c05f81837358617e83021a4d124f8893102d6ab32b6107b75` | AUTHORIZABLE NOW | Same form. Note two application defaults (O-1 catch-up window storage, O-2 auto-posting only by approval policy) are application-PR choices, not bytes. |
| OA-04 | company 0081 PA-3 reversal dimension guard | `0081_company_reversal_dimension_guard.sql.candidate` `1841fa1a68f2db55b2bae1b2f49981dd7b13174379db561eacf59b392d67ffc7`; patch `2d22d09169c2a5f616fe343b2cb93d674e9c66f911e0ce2992a52cffe402061a` | AUTHORIZABLE NOW (cluster evidence of the old 0067 draft predates these bytes, Low L-5) | Same form. |
| OA-05 | company 0082 FX rate sources and classification | `0082_company_fx_rate_sources.sql.candidate` `088b633b87b2b000ee34e7b86030ef6ba7936404461dd435e674a3640a8c52ad`; patch `47c483ac04aeb5acc4a9e007bb5c82d301c515f798b6cd9667d6b5e08a89fd08` | AUTHORIZABLE NOW (Opus DB plus accounting review of these bytes) | Same form. No rate source is seeded; Q-FX-003/006 stay fail closed. |
| OA-06 | company 0086 indexed audit evidence (V-58 a) | `0086_company_audit_upload_evidence.sql.candidate` `40951257a9ef56e4fda3ac5f48550558310eaa5532d889adfbc03722542bc4a6`; patch `dfed72ec4028389683e651d43407d7aefbeb0a39ab2254bbd508b3962e5fef55` | AUTHORIZABLE NOW (Sonnet delta over an Opus-approved statement; index build duration NOT MEASURED; plain CREATE INDEX takes a SHARE lock on the append-only audit table) | Same form. |
| OA-07 | R-CAT-1 catalogue codes `company.reservations.resolve.request` / `.approve` (D-665, owner decision already taken) | `docs/strategy/mig/RESERVATIONS-RESOLVE-CODE.patch.draft` `8f181d68c5d61ddc78270b16f1e1199277ebb0ab0bed886f58f95d8129f10674` (protected `PermissionCatalog.cs`, `PrivilegedAccess.cs`; Opus security review approve at `a52b62b5f`) | AUTHORIZABLE NOW (no schema, no PostgreSQL dependence beyond the Company Administrator DB pin, NOT VERIFIED) | Exact-hash reply plus owner-applied `ci-change-approved` label. The only item that can merge without the gap rule. |
| OA-08 | company 0076 S6 supplier-invoice clearing register rev6 | candidate `docs/strategy/mig/final/s6/0076_company_supplier_invoice_clearing_register.sql.candidate` `8effeff3a89ae2b51bcee10983f1d1aac4d856619d1becadbd84e96d521dd9aa`; CURRENT patch `b2b1c7093135e6d2ee6ea8ad4cadd7132ef2c148186b2d773a1ac932c6629bfa` (finding 2) | VALIDATION PENDING: Opus delta-4 approved the old patch only; nine test defects were found and fixed in later patches; delta-7 full suite not recorded as passed; Opus M-2 says do not present the hash until the 113 facts have run | None until Cloud reports `FULL SUITE PASS` on the tested head and an independent review bound to `b2b1c709`; then one exact-hash reply. |
| OA-09 | system 0049 `migration-analyst` preset (M2b) | `system/0049_migration_analyst_preset.sql.candidate` `0b288b1ebbe1ea33a98082f72be0e6d348c2231714c88c947cbb73a491316a43`; patch draft `8ec77fc009ea5233bc883440a2abba8dd15e907e3905e0526e7832673993cfb3` | VALIDATION PENDING (PostgreSQL NOT RUN; the revised protected patch has only a Sonnet delta, no Opus review) | None yet. Closest to ready of the system items. |
| OA-10 | system 0052 DR persistent stores | `system/0052_dr_persistent_stores.sql.candidate` `f838a00d51d99c3b8a82db281ddb89423ab96e6e67bcb0a279098c4c21122659`; patch `7d907d1b197749b347f6c3f538d597257fd1d0655bd06cab426dcc6d85290b77` | VALIDATION PENDING (no Opus security confirmation of the final bytes; PostgreSQL NOT RUN; gap rule: 0050, 0051 are stubs). TOFU, custodians and key ceremony are NOT activated and not asked. | None yet. |
| OA-11 | system 0053 session-revoke reason widening | `system/0053_session_revoke_reason.sql.candidate` `e9e289fdf34823eb3288eb2944da8a97500dd203ded496bd1317a6cd58e659ff` | DESIGN INCOMPLETE: today's `MigrationGuard` refuses it (DROP CONSTRAINT) and protected change PC-1 does not exist as a patch | See OA-12. |
| OA-12 | PC-1 protected `DROP CONSTRAINT` guard allow path (D-661; serves 0053 and 0054) | request draft `system/PROTECTED-CHANGE-REQUEST-DROP-CONSTRAINT.md` `ab1486fb37dc76e2e8a4d883bc1dc2d6641ce724475536d5b15d14394dc8d80a` | DESIGN INCOMPLETE (no patch, no security review) | None yet; later ONE exact-diff authorization. Fallback if declined: additive column (changes 0053 hash). |
| OA-13 | Company 0087 Trial counter, system 0055 licence state | `company-tail/0087_company_trial_counter.sql.draft` `eed5babf...041d`; `system/0055_licence_state.sql.draft` `59750180...a166` | DESIGN INCOMPLETE and D-569 licensing blocker (not requestable) | None. |
| OA-14 | Stubs company 0077, 0083, 0084, 0085; system 0050, 0051, 0054 | the seven `*.DRAFT-NOT-READY.md` files (hashes in package section 5, all verified by the verifier) | DESIGN INCOMPLETE (no SQL) | None; Cloud completes designs. See section 5 for the leverage. |
| OA-15 | Protected CI/security patches PC-5 (SA-04), PC-6 (SA-05), PC-7 (licensing CI), PC-8 (MigrationGuard V-14), PC-9 (pre-assignment audit rule) | hashes in package section 6, verified by the verifier (blobs at `b177437b`) | VALIDATION PENDING: no independent review recorded for any of them; PC-9 prior authorization NOT DETERMINED | None until reviewed. They unlock no backend phase directly. |
| OA-16 | AA-1 installer exemption patch | `fb900110...ee86e` | ALREADY AUTHORIZED (`OWNER-2026-12-15-INSTALLER-EXEMPTION-AUTHORIZED`); applies only in the installer PR; merge gated by a real-Windows run | Do not re-ask. |

### 2.2 Decisions (questions with a recommended answer)

| Id | Question | Recommended answer and consequence | Source |
|---|---|---|---|
| OA-20 | D-214 posting gates: the FORM of the staged activation instruction (not whether to open: P2 of 2026-12-11 forbids re-asking that). Gates stay closed until each has its own exact-head review record. | **Option A**: one consolidated staged instruction with the order 3.14 vouchers and transfers, 3.13 effects, purchase, sales, receipts and payments, cheques, clearing; each gate opens only when its review record is bound to the exact head and the owner records the instruction for that gate (conditions of Q-ACC-001 ACCEPTED-CONDITIONAL, D-618, D-619). Option C (keep closed until V-13 professional validation) is recorded as a Production, not Beta, condition. Consequence if deferred: nothing posts; no posting-dependent phase can be accepted. | DP-11, Q-ACC-001 |
| OA-21 | FXQ-6: add the privileged code `company.fxclassification.approve` (in no preset) and a code for spot/estimated rate confirmation? | **Yes, both privileged, in no preset.** Reuse of the existing codes is already decided (D-663). Consequence if "no" or unanswered: the application refuses classification approval and spot/estimated confirmation (fail closed), so FX slices (d)/(e) cannot go live. | package R-0082, `FXQ-6-RESOLUTION-2026-12-15.md` |
| OA-22 | Confirm P11 of 2026-12-11 (explicit company-level inter-branch mapping, maker-checker, no preset grants) as the governing record; the 2026-12-14 "still open" remark contradicts it. | **Confirm** (one line). Consequence: 3.22 mapping design is unblocked for Cloud; the mapping-store migration still needs its own number and hash. | Q-ACC-009 |
| OA-23 | T-AR-003 statement entry source: Q1 which type-activation PR first declares sign/side; Q2 how are settlements dated (Q-PT-3); Q3 accept 501 until activation. | Q3 **yes** (keep `NoStatementEntrySource`, fail closed). Q1 is a sequencing choice the lead can make under D-048 (recommended: implement inside the first type-activation PR, after 3.16 S1). Q2 needs dated allocation movements, i.e. a NEW company migration (no number allocated), owner-reserved: DESIGN INCOMPLETE; Cloud writes the migration request. | `docs/review-records/t-ar-003-statement-source-blocker-2026-12-15.md` |
| OA-24 | S3e zero-amount goods receipt (D-422): `hasm-query owner-open` still lists it OPEN. | NOT checked whether D-528 and later decisions answered it. Lead to confirm before presenting; do not ask until confirmed. | register S3E-ZERO-AMOUNT-2026-12-04 |
| OA-25 | L4a licensed over-limit (register OWNER-2026-12-11-L4A-LICENSED-OVER-LIMIT) | Probably answered by D-595 option A (D-1 = A, ODR-2026-12-13); lead to reconcile the row. Do not re-ask. | DP package section 4 |

### 2.3 Activation and release-time instructions (stay fail closed; asked only at their time)

4.3-ACT (automatic backup deletion), CUTOVER-ACT (live restore cutover), REL-ACC (release acceptance, blocked until encrypted backups tested), 0074 activation (D-587 five conditions, DP-02), Q-SEC-009 attachment activation (0072 authorized; V-35/V-54/V-55, scanner policy, exact head), cheque `ChequePolicyGate.ActivationAuthorized` (R-01/D-550), per-gate D-214 instructions after OA-20. None is requestable today; each needs its evidence pack first.

### 2.4 External evidence (no agent can produce it)

| Item | Needed from | Blocks |
|---|---|---|
| Q-TAX-001 / Q-TAX-002 (Syrian indirect tax regime, rounding) | legal research | tax authority T-TAX-001; supplier and sales tax activation (3.15 S6 tax part, 3.16) |
| Q-SEC-003 (legal retention basis) | legal research | any purge or deletion code (3.12, backups) |
| Q-FX-003 (IAS 29), Q-FX-006 (exchangeability, rate sources) | professional and ACCT research | FX activation (no source seeded) |
| DP-22 / V-13 / V-48: qualified Syrian accounting specialist and authoritative sources | engagement (long lead) | Production acceptance, R-01 cheque gate, D-214 gates as a Production condition |
| DP-21: licensing hosting, key custody, signing certificate (Q-UPD-001, Q-UPD-002) | procurement and ceremony | licensing activation, update signing, installer E9, T-UPD-001 |
| DP-23 installer layout items, DP-24 Linux scope and environment | owner calendar (D-544 defaults exist) | 4.5 E5..E11, Linux tasks |
| Q-UI-001 / Q-QA-008 / Q-UI-002 sign-offs, Q-QA-006 beta customers | human review | release |

## 3. The 22 gated phases of table B (21 named in the brief plus the T-UPD-003 draft row) and the exact gate for each

Sizes are the ESTIMATES recorded in `docs/owner-requests/OWNER-DECISION-PACKAGE-2026-12-14.md` (B-nn hours); "not recorded" means no estimate in the sources I read. "Unlocks" is plain-language for the worker named.

| # | Phase (table B row) | What it unlocks (plain terms) | Size | Owner action / gate (item ids) | Chain |
|---|---|---|---|---|---|
| G-01 | 3.21 recurring templates, scheduler, retry | Local builds template service, scheduler on the run ledger, retry; Cloud wires approval | not recorded | OA-03 (0080); decisions N-321-1/2 and R-2 are ALREADY answered (D-634 D4, D-637, D-663) | gap rule: OA-08, OA-14 |
| G-02 | 3.25 report designer persistence | Local builds the designer store and the 200 routes behind the authorized preset | not recorded | OA-01 (0078); DP-03 codes answered (D-638/D-663) | gap rule |
| G-03 | 3.8C reservations | Local/Cloud build reservation service, posting guard, approval-plus-reversal atomicity | not recorded | OA-02 (0079) and OA-07 (codes); D-667 direction, Q-INV-006 conditions (separately reviewed design: delivered by D-662/D-667) | gap rule |
| G-04 | 3.15 purchasing S6..S12 | supplier-invoice clearing, matching, returns, landed cost (B-07 40 h, B-11 37 h) | 77 h with 3.16 | OA-08 (S6, VALIDATION PENDING); Q-PUR-001..013 policies answered (D-637); tax parts need OA external evidence (Q-TAX) | first number: root of the chain |
| G-05 | 3.16 sales S5+, tracked-item lines | delivery and invoice flows, lot/serial lines, returns | within the 77 h above | OA-08 chain plus type registration with sign/side; D3 scope is decided (D-634, D-640) | after G-04 |
| G-06 | 3.17 / T-AR-002/003/006 allocation posting, statement source, settlement | allocation posting, credit-limit wiring, statement source | not recorded | OA-20 (D-214 instruction form) and type registration (G-04/G-05); OA-23 | after G-04/G-05 |
| G-07 | 3.18 FX and 3.24 mixed-currency aggregation | rate sources store, realized difference, remeasurement, aggregation | not recorded | OA-05 (0082), OA-21, OA-20; external Q-FX-003/006 | gap rule |
| G-08 | 3.19 cheque register writes and policy | create/transition routes, policy versions, re-presentation, outgoing Returned/Stopped | not recorded | OA-14 stubs 0077 and 0083 (design incomplete, need hashes after design: Q-CASH-004/005/006/009), ChequePolicyGate (R-01/D-550, needs DP-22) | DESIGN INCOMPLETE |
| G-09 | 3.20 close, reopen, correction, adjustment | evidence seal storage, reopen workflow persistence, successor session | not recorded | schema S1..S4 of D-648 = a NEW migration (no number allocated, DESIGN INCOMPLETE) and the 0074 activation conditions (D-587) | needs a new number after 0087 |
| G-10 | 3.14 PA-3/PA-4 guard and cash-voucher posting | reversal-dimension guard in the database; voucher posting | not recorded | OA-04 (0081), OA-20 | gap rule |
| G-11 | 3.22 inter-branch mapping, settlement, branch reports | mapping store with maker-checker, settlement posting (B-25 14 h) | 14 h | OA-22 (confirmation), mapping-store migration (DESIGN INCOMPLETE), OA-20 | new number |
| G-12 | 3.27 data migration M2b..M9 | analysis endpoint, stage persistence, opening balances, reference history, encrypted originals | not recorded | OA-09 (system 0049, VALIDATION PENDING), stubs system 0051 and company 0084, 0085 (DESIGN INCOMPLETE); OQ-1 and OQ-2 answered (D-646, D-640) | gap rule, both DBs |
| G-13 | 3.8D replay, revaluation, conversion | compensation journal writer, revaluation, method conversion (B-27 29 h) | 29 h | OA-20 (D-214 writer contract), protected guard diff DP-20, Opus-only; DP-09 RQ-1..16 answers | none allocated |
| G-14 | 4.3 cutover persistence, retention apply | cutover store and retention apply (B-29 14 h) | 14 h | system 0054 stub (DESIGN INCOMPLETE, needs OA-12), 4.3-ACT, CUTOVER-ACT | system chain |
| G-15 | 4.2 licensing, 4.1 identity, 5.2 hardening | licence remediation B1..B9, state, Trial counter, recovery workflow (60 h + 28 h; 4.1 S5 24 h) | 112 h | OA-13 (D-569 gated), OA-10/OA-11/OA-12, DP-10 wiring fail closed, DP-21 external | LAST in each DB |
| G-16 | 4.6 bundle contents and audit | health/schema read in the support bundle with audit and approval | not recorded | Cloud audit writer plus 4.1 independent approval (not an owner decision); TR-4.6-AUDIT-EXPORT-GOVERNANCE is owner-reserved | none |
| G-17 | 4.5 installer E5..E11, Linux validation | key generation, wizard, PostgreSQL install, signed packages | 32 h + 90 h; Linux 70 h | DP-23, DP-24, DP-21, DP-18 (OA-16 done), owner Windows environment | external |
| G-18 | 3.12 attachment activation and purge | quota/scan activation, purge | not recorded | Q-SEC-009 activation conditions (0072 authorized), Q-SEC-003 legal basis (external) | external |
| G-19 | 3.13 effects activation, V-12 rounding, S8 dismissal, T-CDF-* | effect registration, persisted notifications | 28 sub-slices | OA-20, Q-CDF-006 exact-body review, Q-ACC-015; notification S8 needs its own SQL (DESIGN INCOMPLETE) | new number |
| G-20 | 3.23 / 3.8E reports needing posted data | movement ledgers, payables ageing, statements, cost-of-sales endpoint | small | OA-20 and type registrations (no data source before); Q-INV-015 answered | after G-04/G-05 |
| G-21 | Tax authority T-TAX-001 | effective-dated rules, rounding | not recorded | external legal evidence only (section 2.4) | external |
| G-22 | Update HTTP read surface T-UPD-003 | status and preflight routes | not recorded | lead decision on routes and a permission code after the T-WIN-005 design; no owner decision needed | none |

## 4. Dependency chains

1. **Company chain (single sequence, D-659/D-660):** 0076 (OA-08, VALIDATION PENDING) then 0077 (stub) then 0078, 0079, 0080, 0081, 0082 (OA-01..05) then 0083, 0084, 0085 (stubs) then 0086 (OA-06) then 0087 (Trial counter, D-569). A number merges only after every lower number. Authorizing OA-01..06 is useful for development now but none merges before 0076 and the stubs exist.
2. **System chain:** 0049 (OA-09) then 0050, 0051 (stubs) then 0052 (OA-10) then 0053 (OA-11, needs OA-12) then 0054 (stub, needs OA-12) then 0055 (D-569). Dropping 0050 or 0051 voids the 0052 hash.
3. **Protected-diff dependency:** OA-12 (PC-1) is a prerequisite of system 0053 and 0054; the company patches of OA-01..06 are re-hashed when 0076/0077 change the anchor (finding 4).
4. **D-214 chain:** OA-20 (form) then, per gate, an exact-head review record and an owner instruction; gates need the type registrations of G-04/G-05 first for purchase and sales; cheques also need DP-22.
5. **New migrations without a number** (G-09 close/reopen seal, G-11 mapping store, G-19 notification S8, T-AR-003 dated settlements, Q-ADM-003 policy seed): the lead allocates a number after the last company number, Cloud drafts, then an exact-hash authorization. They sit behind 0087 (which is D-569 gated), so the lead will have to decide the ordering; that is a lead decision under D-048, not an owner question.

## 5. Ranking: which owner action unlocks the most substantial development

Rank by development unlocked per action (sizes are estimates from the sources; "unlock" is DEVELOPMENT unless MERGE is stated).

| Rank | Action | Unlocks | Caveat |
|---|---|---|---|
| 1 | OA-20 decision on the D-214 instruction form | B-19 about 112 h staged posting activation across 3.13..3.22, and the activation-dependent halves of G-06, G-07, G-10, G-13, G-19, G-20 | A decision, no hash. It only fixes the FORM; each gate still needs its exact-head evidence. |
| 2 | OA-01..OA-07 as one sitting (six SQL hashes plus R-CAT-1; seven replies) | development of G-01, G-02, G-03, G-07, G-10 and evidence retention (Local LW-M25, LW-M26, LW-M19, LW-M23, LW-M29; Cloud CU-3a..CU-3f) | MERGE needs rank 3 and 4 first (gap rule). PostgreSQL NOT RUN. |
| 3 | OA-08 S6 0076 (after FULL SUITE PASS and review of `b2b1c709`) | purchasing S6..S12 and 3.16 (about 77 h) AND it is the first number of the company chain, so it unblocks the MERGE of everything in rank 2 | Owner action only after Cloud validation; today it is VALIDATION PENDING. |
| 4 | Stub completion for 0077, 0083, 0084, 0085 (Cloud designs; then owner hashes) | MERGE of the whole company chain; cheque writes (G-08), M2b stage persistence (G-12) | DESIGN INCOMPLETE; needs Cloud design first. Lead option: ask Cloud whether the stubs can be re-ordered after the READY items to shorten the gap (renumbering voids hashes; not recommended without the lead's analysis). |
| 5 | OA-09 + OA-12 + OA-10/OA-11 (system chain and the `DROP CONSTRAINT` guard path, one consolidated protected-change request) | identity recovery (24 h), M2b analysis (G-12), backup cutover (14 h) and DR stores | All VALIDATION PENDING or DESIGN INCOMPLETE; ask once, later. |

Cheap one-line answers worth batching with rank 2: OA-21 (FXQ-6 codes) and OA-22 (P11 confirmation).

## 6. Top-5 highest-leverage owner actions

| # | Action | What it unlocks | Status today | Do it when |
|---|---|---|---|---|
| 1 | Decide the FORM of the D-214 staged activation instruction (OA-20, option A recommended) | the largest chain (about 112 h, every posting activation) | DECISION, answerable now | now |
| 2 | Exact-hash authorization sitting for OA-01..OA-07 (company 0078, 0079, 0080, 0081, 0082, 0086 plus R-CAT-1, with the six companion patches) | 3.21, 3.25, 3.8C, FX store, PA-3, audit evidence for Local and Cloud | AUTHORIZABLE NOW; PostgreSQL NOT RUN; chain patches may need re-basing (finding 4) | now, with the stated limits |
| 3 | Exact-hash authorization of S6 company 0076 (OA-08) | purchasing S6..S12, sales chain, and the merge of rank 2 | VALIDATION PENDING (delta-7 `b2b1c709` has no recorded FULL SUITE PASS; do NOT authorize `10b2896c`) | after Cloud reports FULL SUITE PASS and the review |
| 4 | One-line answers OA-21 (FXQ-6 codes) and OA-22 (confirm P11) | FX application slices; 3.22 mapping design | DECISION, answerable now | now |
| 5 | Consolidated protected-change request for the system chain (OA-09/10/11/12) | M2b, identity recovery, backup cutover | VALIDATION PENDING / DESIGN INCOMPLETE | after Cloud produces the PC-1 patch, the PostgreSQL run and the Opus confirmations |

## 7. Already resolved: do NOT re-ask

Each item below is recorded as decided. Sources: `docs/DECISIONS.md`, the owner-decision register of `docs/INTEGRATION-STATUS.md`, `docs/owner-requests/OWNER-DECISION-PACKAGE-2026-12-14.md` section 4, package r2 section 8.

- Whether to open the D-214 gates (P2 2026-12-11, D-618, D-619: closed, no blanket authorization). OA-20 asks only the form.
- D1 to D9 (D-634): controlled correction, IAS 29 limits, tracked-item sales IN Release 1 (D3, superseding Q-S9, D-640), submit-into-approval recurring default (D4), customer-managed scanning (D5), TLS (D6), and the rest.
- 0078/0080 defaults (DP-03, Q-RPT-003/004/005, N-321-1/2, AR-34): answered by D-634 D4, D-637, D-642, D-663.
- Reservations Q-R1..Q-R9, FX-1..FX-5, M2b OQ-1 = option C, reconciliation close/reopen direction, DR timing (D-646); OQ-2 = option (a) (D-640); migration numbering scope (D-640(3), D-659, D-660).
- Reservation resolution: two separate codes (D-665, `OWNER-2026-12-15-RESERVATION-RESOLVE-TWO-CODES`); single resolution design (D-662); atomicity (D-667, lead).
- FXQ-6: reuse of existing catalogue codes (D-663). 0053 guard path choice (D-661) as design (the protected change itself is still OA-12).
- Q-AR-002 allocation permissions and Q-UI-005 (D-637); the 24 formerly OPEN policies answered as implementation policies (D-637; their external evidence stays open, section 2.4).
- 0072 rev8 (D-586) and 0074 rev5 (D-587) exact authorizations; D-1 = A (D-595), D-2, D-4, D-5, D-6, E-1..E-9, F-1..F-6, B-1..B-4, G-1..G-7; 0047 and 0048 exact bytes; DF-03 pin; startup patches applied (`OWNER-2026-12-15-STARTUP-PATCHES-APPLIED`).
- AA-1 installer exemption patch AUTHORIZED; AA-2 S6 design `861463f4...472abf` approved as design only (DP-15 design; the exact SQL is OA-08).
- DP-01, DP-03 export and designer codes (D-638, lead decision under D-048 and the 2026-12-14 acceptance).
- Open ROADMAP decisions OD-1..OD-14 and T-2: none is open (each is DECIDED, APPROVED or DEFAULT in `docs/ROADMAP.md`).

## 8. Not verified / limits

- No PostgreSQL run exists for any SQL item here; I ran none. Review verdicts were read from records, not re-run. Hosted CI has not run (no PR).
- I did not test whether the six company patches still apply on top of S6 `b2b1c709`, nor read the review (if any) of the `integration-pins` and `pg-tests` patches.
- Sizes marked "not recorded" have no estimate in the sources I read. The 21-versus-22 gated-phase count is a counting difference with the brief (table B has 22 rows).
- Whether PC-9 was authorized, and the S3e zero-amount status, were not determinable from the repository.

## Note 2026-12-15: N-4 patch re-pinned
The N-4 11-fact patch hash 45f03d241687932a9d47e822011add1778fb1abedad23bd9970bcbe7c075c501 is superseded by 882e8704a17a6a34332d06459e4feed21c55107bd8282f66cb477f7408ef8c90 (details in OWNER-REQUEST-DP02-PGFACTS-2026-12-15.md, addendum). The new hash needs independent confirmation before the conditional DP-02 N-4 authorization can apply; nothing is executed or authorized by this note.
