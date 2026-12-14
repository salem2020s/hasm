# Q-ADM-010 preparation: proposed system and company migration numbers for the Batch 1 tasks

Status: PROPOSED by the preparing agent for the lead's decision (2026-12-14). Nothing is allocated, nothing is applied, no SQL or generator is written. The lead records the FINAL allocation in `docs/INTEGRATION-STATUS.md` (rows `MIGRATION ALLOCATION STATE 2026-12-14` and `ALLOC-SYSTEM-0049-M2B-2026-12-14` stay PROPOSED until then) BEFORE any hash is presented; a renumbering voids a hash (Q-ADM-010, register line 2266; OWNER-DECISIONS-OUTSTANDING.md section 3).

## 1. Verified state (git, fetched 2026-12-14)
- `origin/main` `e1da17897`: system migrations 0001-0048 (last `0048_emergency_flag.sql`), company 0001-0075 (last `0075_company_print_templates.sql`). Verified with `git ls-tree -r --name-only origin/main` on `src/backend/Hasm.Infrastructure/{SystemDatabase,CompanyDatabase}/Migrations`.
- Open remote branches (`git ls-tree` on every `origin/*` ref except main): none contains a system migration above 0048 or a company migration above 0075. No branch has claimed a number. (The `batch/*` and `audit/*` branches hold older numbers that are already on main.)
- Drafts and requests naming numbers: `docs/drafts/0049_system_licence_state.sql.draft` (L4a, system 0049), `docs/owner-requests/3.27-M2B-0049_system_migration_analysis_access.sql.draft` (M2b, system 0049; CONFLICT), `docs/drafts/0076_company_trial_counter.sql.draft` (company 0076), `docs/drafts/company-supplier-invoice-clearing-register-rev6.sql.draft` (no number), `docs/drafts/0067_company_reversal_dimension_guard.sql.draft` and `company-0067-reversal-dimension-guard.cjs.draft` (T-CASH-001, PA-3). FINDING: company 0067 is ALREADY TAKEN on main (`0067_company_receipt_valuation.sql`), so the PA-3 draft and its generator name an occupied number and must be renumbered before any hash.
- Rule: migrations are contiguous per database and the loader refuses gaps (CLAUDE.md, integration principles); generated names are never reused. Consequence: the order below is an order of MERGE; an unready item with a lower number blocks every later number from merging (see 3).

## 2. Proposed allocation (baseline = the order already proposed in Q-ADM-010 and DP package section 5, extended to the other Batch 1 tasks flagged Y)

Task list from `BATCH-1-PLAN.md` (Mig column Y or U). Database column is the layer the task's data lives in; UNVERIFIED where the source says so.

| Number | Task / purpose | Source | Status |
|---|---|---|---|
| system 0049 | T-MIG-001 M2b `migration-analyst` preset (role id `...0e`) | `3.27-M2B-PERMISSION-SQL-REQUEST.md` | PROPOSED; L4a renumbers |
| system 0050 | T-LIC-002 L4a licence state (`status_token`) | `docs/drafts/0049_system_licence_state.sql.draft` | PROPOSED; gated by D-569 and DP-13 |
| system 0051 | T-IDN-001 4.1 S5 session-revoke reason widening | DP package section 5 | PROPOSED; guard change first |
| system 0052 | T-BKP-001 4.3 cutover persistence R1 | `CP-9A-BACKUP-OWNER-REQUESTS.md` R1 | PROPOSED; no bytes yet |
| system 0053 | T-ADM-001 operational preset migration (matrix of `PRESET-MATRIX.md` Part B, one authorization) | this package | PROPOSED; new; the matrix does not exist as authorized text |
| system 0054 | T-MIG-002 M4b permissions seed (`company.migration.prepare/approve/apply/accept`, profile codes, D-578) | M2b request section 1 (M4 codes excluded from 0049) | PROPOSED; UNVERIFIED that it is a separate system migration |
| company 0076 | T-LIC-002 L4a Trial counter | `docs/drafts/0076_company_trial_counter.sql.draft` | PROPOSED; gated by D-569 |
| company 0077 | T-PUR-001 S6 supplier-invoice clearing register rev6 | DP-15 | PROPOSED; generator not yet present |
| company 0078 | T-PRT-002 recurring template (LW-M12 MIGRATION-REQUEST-1) | `LW-M12-OWNER-REQUESTS.md` section 1 | PROPOSED; after N-321-1/2 |
| company 0079 | T-RPT-006 report designer persistence (LW-M6 MIGRATION-REQUEST-1) | `LW-M6-MIGRATION-REQUEST-1.md` | PROPOSED |
| company 0080 | T-FX-001 3.18 rate source / closing confirmation (Class B) | inventory T-FX-001 | PROPOSED; no draft exists; UNVERIFIED shape |
| company 0081 | T-CASH-001 PA-3 reversal-dimension guard (re-numbered from the occupied 0067) | `docs/drafts/0067_company_reversal_dimension_guard.sql.draft` | PROPOSED; draft and `.cjs` generator must be renumbered; header text and hash change |
| company 0082 | T-INV-003 3.8C reservations (D-257 contract) | inventory T-INV-003 | PROPOSED; no draft; UNVERIFIED |
| company 0083-0085 | T-CASH-008 cheque forward fixes: Q-CASH-004 identity key, Q-CASH-005 re-presentation, Q-CASH-006 outgoing Returned/Stopped | plan row T-CASH-008 ("three requests") | PROPOSED RANGE; whether it is three migrations or fewer is decided when drafted, unused numbers are released |
| company 0086 | T-MIG-002 M4b stage persistence | plan row T-MIG-002 | PROPOSED; UNVERIFIED |
| company 0087 | T-INV-007 runtime INSERT grant (Q-INV-008) | plan row T-INV-007 | PROPOSED; UNVERIFIED |
| company 0088 | T-MIG-006 M8 encrypted originals / evidence retention | plan row T-MIG-006 | PROPOSED; UNVERIFIED |
| not allocated (reserve when drafted) | T-AR-005, T-INV-001, T-CDF-003, T-SAL-001, T-SAL-002, T-MIG-003/004/005/007, T-CASH-006, T-CASH-007, T-INV-008, T-INV-009 | plan rows marked U or later layers | database and need not verified; numbers follow at the time of drafting |

Notes: (a) T-CASH-007 is marked Y but its text is wiring/activation of the already authorized 0074; no new schema is evident (NOT VERIFIED), so no number. (b) LW-M13 and LW-M14 need no migration (DP package section 5 says "none found"; the LW-M14 evidence lists no migration request: UNVERIFIED beyond that). (c) Generated file names are `NNNN_<snake>.sql` for the migration and the generator `tools/schema/{system|company}-NNNN-<name>.cjs` (existing pattern, `tools/schema/`); the number appears in both, so a renumbering touches both and voids the hash.

## 3. Risk and an alternative order (recommended for the lead's consideration)
The gap rule means a number can merge only after every lower number. In the baseline order, licensing items (system 0050, company 0076) sit before the ready-to-author items and are gated by the D-569 licensing blocker (CLAUDE.md "Licensing blocker"); if they stall, 0051+ and 0077+ cannot merge. Alternative B (risk-ordered, recommended): put the licensing, 4.1 S5 and backup items LAST in each database, e.g. system 0049 M2b, 0050 ADM-001 presets, 0051 MIG-002 seed, 0052 S5, 0053 backup R1, 0054 licence state; company 0076 PUR-001, 0077 PRT-002, 0078 RPT-006, then FX/CASH/INV items, with the Trial counter after them. Trade-off: the licensing hashes are design-stage only (no authorization requested; `MIGRATION-AUTHORIZATION-INDEX-2026-12-11.md` section 10), so moving them later voids nothing authorized. Which order is chosen is the lead's decision; either way the final table is recorded before any hash is requested, and numbers are re-checked against the actual `origin/main` at that time (ChatGPT review of Q-ADM-010 and R3 condition: allocate from actual main, never hard-coded).

## 4. NOT VERIFIED
- Whether every row marked UNVERIFIED actually needs a migration; whether system or company; counts of cheque migrations.
- Open pull requests were not enumerated through GitHub (branches were checked through `git ls-tree` on fetched remote refs only); a PR from a fork is not covered.
- No file named here was created; no hash was computed.
