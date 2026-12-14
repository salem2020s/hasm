# Phase 3.27 Data migration (Revision 5): design and migration-free local slice

Status: DESIGN under the owner decisions of 2026-12-11 (ODP-22, topics 1-12; `docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md`, branch `docs/owner-decisions-2026-12-11`). NOT independently reviewed yet. It authorizes no SQL, no posting, no endpoint, no production cutover, no automatic posting and no unreviewed history replay (owner, "3.27 scope"). Accounting content that the SRS (14.1, 14.2), `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` (OR-22, P1-15: PENDING-EVIDENCE plus professional validation) and the owner decisions do not settle is marked **PENDING-EVIDENCE** and fails closed.

Builds on, does not repeat: `docs/DATA-MIGRATION-WIZARD-DESIGN-PILOT.md` (R5-C2: read-only analysis wizard, persistence options P1/P2/P3, UI constraints) and `docs/OWNER-DECISION-PACKAGE-DATA-MIGRATION-2026-12-03.md` (topic texts T1-T12). Where those documents list an option as open, the 2026-12-11 decision below governs.

## 1. Owner decisions applied (2026-12-11)

| Topic | Decision | Applied here as |
|---|---|---|
| 1 Formats | B: canonical XLSX/CSV first; versioned reviewed export profiles later; no arbitrary format detection | Four canonical templates, version 1 (section 3). The caller names template and version; nothing is guessed. Export profiles: later, each its own reviewed adapter. |
| 2 Cutover | One cutover at the first day of an OPEN fiscal period, company timezone | `MigrationCutoverRules` (section 6). Changing the cutover after approval cancels the unexecuted stage. |
| 3 Scope | Opening-only first; optional NON-POSTING reference history; full effective history later, independently reviewed | Only opening templates are built. Reference history: slice M7 (needs SQL). Effective history: not designed, not enabled. |
| 4 Control balances | Option A intent: ONE authoritative GL control balance; traceable opening AR/AP open items and dedicated migration inventory movements/clearing creating correct quantities and cost layers WITHOUT duplicating GL; exact reconciliation; separate SQL authorization | The opening trial balance is the only source of every control-account amount. Subledger files are reconciled to it exactly (section 5). Open-item records and the migration inventory movement are designed in section 8, built only after their SQL is authorized. |
| 5 Currency | A: preserve source FC amounts and base carrying values; zero unexplained residual; no automatic revaluation | Every line carries both amounts; no conversion, no rate lookup, no tolerance (section 5.3). |
| 6 Tax | A: informational historical tax details and approved opening tax balances; never auto redeclare/recompute; jurisdiction evidence before tax activation | Opening tax balances are ordinary trial-balance lines on the company's tax accounts. No tax column exists in the opening templates; historical tax detail belongs to reference history (M7) and is display-only. |
| 7 References | Preserve searchable source references and stable source identities | `source_ref` is mandatory and unique per file in every template; `document_ref` kept as text; nothing renumbered, nothing generated. |
| 8 Trial | B: genuine opening-only imports and approved opening entries do NOT consume the Trial transaction limit; ordinary effective-history transactions are counted or need a paid entitlement; other Trial entitlements and anti-circumvention apply | `MigrationTrialCounting` classifier (section 7). Multi-currency stays a paid entitlement (SRS 15). Anti-circumvention rules: PENDING-EVIDENCE (slice M9). |
| 9 Duties | A: separate prepare/approve/apply/accept; submitter never approves own migration; only an APPROVED small-company fallback that keeps independence. Follow-up owner decision OWNER-2026-12-11-3.27-DUTIES-VS-TRIAL (D-578): a CONFIGURABLE two-person maker-checker profile for Trial and small companies, the four-person profile kept for organizations that require it | Two stored per-company duty profiles, `FourPerson` (default) and `TwoPerson`, with the exact actor-role matrix of section 4.1; all four duties always performed; approval bound to the frozen plan hash and evidence digest (company context and profile included); every permission enforced; any post-approval change needs Withdraw and renewed approval; profile changes need independent approval and never happen while a stage is open; the profile in force is frozen on the stage and recorded in the evidence. Policy authorization only: the setting store needs SQL (slice M4), apply stays disabled, and an independent security and accounting review is required before activation. |
| 10 Evidence | Retain encrypted originals and immutable reconciliation evidence under reviewed retention/legal hold; no automatic purge | SHA-256 of exact bytes and a deterministic evidence digest are computed now; storage and retention (M8) need SQL and a reviewed retention design. |
| 11 Recovery | Verified recoverable backup AND rehearsed recovery before applying financial stages | Apply preconditions (section 6) refuse without both pieces of evidence. |
| 12 Corrections | Post-cutover corrections only through authorized accounting documents; no free edit, delete or overwrite of opening data | Applied and accepted stages are immutable (`opening_data_immutable`). |

## 2. Scope of Phase 3.27 (opening-only first)

In scope (design): the opening trial balance (draft opening journal through the normal approval path, ROADMAP 3.27), opening receivables and payables as open items, opening stock as quantities and cost layers, reusable canonical templates, the four-duty approval, reconciliation evidence, and refusal of re-runs that would duplicate documents or balances.

Out of scope: effective-history replay; automatic posting; overwrite or merge of existing records; direct connection to another system's database; production cutover; any vendor-specific profile.

## 3. Canonical templates (version 1)

Common rules (enforced by `CanonicalMigrationReader`):
- File kinds: `.csv` and `.xlsx` only, read by the existing bounded `ImportFileReader` (size, rows, columns, worksheets, cell length, expanded size, zip entries, time; no macros, external links, embedded objects or formula cells). No second low-level parser.
- CSV: strict UTF-8 (BOM allowed; invalid bytes refuse the file), comma delimiter only (no detection), RFC 4180 quoting, header in row 1.
- XLSX: exactly one visible worksheet; any hidden worksheet refuses the file; header in row 1.
- Header: lower-case column names exactly as listed, compared byte-exactly (a header cell with leading or trailing spaces is refused as `whitespace_ambiguous`, never trimmed); unknown, duplicate, blank or missing required columns refuse the file. Optional columns may be omitted.
- Cells: no leading or trailing whitespace (ambiguous identity); no control or format characters (zero-width characters, soft hyphen, BOM, word joiner, invisible operators, bidi marks, overrides and isolates, tag characters), no line or paragraph separators, no Default_Ignorable_Code_Point characters (variation selectors, combining grapheme joiner, Hangul fillers and the rest of that Unicode property) or U+2800, no private-use or unassigned code points and no space other than U+0020 anywhere in a value (`text_invalid_character`; checked per Unicode scalar value; two identities must not look alike; NFC is already applied by the bounded reader); values beyond the header refuse; amounts and quantities are plain decimals (`123.45`; digits and one point; no sign, thousands separator, exponent, comma decimal or currency symbol), strictly positive; dates `yyyy-MM-dd`; currency ISO 4217 upper case; `side` is `debit` or `credit`.
- Technical bounds: amounts at most 6 decimals and 18 integer digits; quantities at most 10 decimals; codes at most 100 characters; references at most 200. The per-currency minor-unit check is a separate validation step (section 5.1). XLSX: every value cell must be a TEXT cell (a date cell is accepted only in a date column); numeric, boolean and other cells are refused (`xlsx_cell_not_text`), because a numeric cell passes through a binary double and can be changed silently (independent review M-1 probes: `100000000000000.001` became 100000000000000, `10000000000000001` became 10000000000000000, `1.0000000000000001` became 1; a numeric account code `11` loses the leading zeros of `0011`). The bounded reader exposes the source cell type for this (`ParsedRow.Kinds`, informational; no value or other behaviour of the reader changed); a missing cell type is refused, never assumed to be Text). Text cells carry the exact text, so the same limits as CSV apply. The canonical XLSX template (M3) formats every column as Text.
- Whole-file refusal: any issue refuses the file as a whole; no partial result is returned. The SHA-256 of the exact uploaded bytes is returned even on refusal (for the audit event), never the content.
- `source_ref` is mandatory and unique within the file; ids are never invented.
- Formula-like text (`=`, `+`, `-`, `@`, tab, CR at the start) is accepted as data in codes and references and is never evaluated; every later export or report of imported values (M3, M11, reference history M7, evidence exports M8) MUST pass each cell through `SpreadsheetSafe.Neutralize`.

| Template (code, v1) | Required columns | Optional columns |
|---|---|---|
| `opening_trial_balance` | source_ref, account_code, currency, side, amount_fc, amount_base | branch_code |
| `opening_receivables` | source_ref, party_code, control_account_code, document_date, currency, amount_fc, amount_base | branch_code, due_date, document_ref |
| `opening_payables` | same as receivables | same as receivables |
| `opening_stock` | source_ref, item_code, warehouse_code, unit_code, inventory_account_code, layer_date, quantity, value_base | branch_code |

Open items are strictly positive: a receivable is a debit balance, a payable a credit balance. Credit balances on customers and debit balances on suppliers (advances, unapplied credits) are not representable and are refused, consistent with Q-R3-13 (refuse unsupported advances/offsets); their treatment is PENDING-EVIDENCE. Lots, serials and expiry (3.8C) are not supported in v1 (unknown column refused). Opening stock carries base-currency carrying values only.

## 4. Stage state machine

States: `Draft` -> `Prepared` -> `Approved` -> `Applied` -> `Accepted`; `Rejected` and `Cancelled` are terminal.

| Transition | Actor | Preconditions | Refusals |
|---|---|---|---|
| prepare (Draft -> Prepared) | preparer (the user who created the draft; recorded at creation) | every file parsed and validated, reconciliation passed; plan hash AND evidence digest frozen | `not_stage_preparer`, `permission_denied`, `reconciliation_failed`, `plan_hash_missing`, `evidence_digest_missing`, `stale_revision` |
| approve (Prepared -> Approved) | approver | approver != preparer (every profile); plan hash presented equals the frozen hash; a FRESH reconciliation digest equals the frozen evidence digest | `self_approval_forbidden`, `plan_changed_since_approval`, `evidence_changed_since_approval` |
| reject (Prepared -> Rejected) | approver | approver != preparer | `self_approval_forbidden` |
| apply (Approved -> Applied) | applier | apply capability authorized (OFF in this phase); applier is never the approver; in `FourPerson` also never the preparer (section 4.1); plan hash unchanged; a FRESH reconciliation, computed with the CURRENT company context, has passed and its evidence digest equals the frozen one (so a change of base currency, currencies or minor units, control-account classification, entitlement or data after approval blocks BEFORE any write); verified recoverable backup; rehearsed recovery; cutover period still open | `apply_not_authorized`, `duty_separation_violation`, `plan_changed_since_approval`, `reconciliation_failed`, `evidence_changed_since_approval`, `backup_not_verified`, `recovery_not_rehearsed`, `cutover_period_not_open` |
| accept (Applied -> Accepted) | accepter | accepter is never the preparer nor the applier; in `FourPerson` also never the approver (section 4.1); post-apply reconciliation passed | `duty_separation_violation`, `post_apply_reconciliation_failed` |
| cancel (Draft/Prepared/Approved -> Cancelled) | Draft: the preparer; Prepared/Approved: preparer or approver | not applied | `not_stage_preparer`, `opening_data_immutable`, `duty_separation_violation` |
| edit (Draft only) | the preparer | Draft | `not_stage_preparer`, `opening_data_immutable` (Applied/Accepted), `stage_not_editable` (other states) |
| withdraw (Prepared/Approved -> Draft) | the preparer | not applied; the caller clears the approver and the frozen plan hash and evidence digest (`ClearsApproval`), so preparation and approval are repeated | `not_stage_preparer`, `invalid_transition`, `opening_data_immutable` |
| any transition | | expected revision equals current; actor id is not empty; the stage profile is valid; the company's CURRENT stored profile is known and equals the profile frozen on the stage; the actor holds the action's permission | `stale_revision`, `actor_invalid`, `duty_profile_invalid`, `duty_profile_unknown`, `duty_profile_changed`, `permission_denied`, `invalid_transition` |

An ad-hoc relaxation beyond the stored profile is refused (`duty_separation_fallback_not_approved`). Permissions are re-read server side and passed to the pure rules; the permission codes below are PROPOSED for the permission catalog in slice M4 (catalog process; nothing is seeded here).

### 4.1 Duty profiles and actor-role matrix (owner decision OWNER-2026-12-11-3.27-DUTIES-VS-TRIAL, D-578)

Both profiles always perform all four duties in order (prepare, approve, apply, accept); no profile skips a duty, none can be completed by one person, and no third profile exists (`MigrationDutyProfile` has exactly two values).

| Duty | Permission | FourPerson (default, stricter) | TwoPerson (configurable maker-checker) |
|---|---|---|---|
| prepare (also edit, withdraw, cancel in Draft) | `company.migration.prepare` | the draft's creator (P) | the draft's creator (P) |
| approve / reject | `company.migration.approve` | A != P | A != P |
| apply | `company.migration.apply` | X not in {P, A} | X != A (X = P allowed) |
| accept | `company.migration.accept` | C not in {P, A, X} | C not in {P, X} (C = A allowed) |
| cancel Prepared/Approved | prepare (P) or approve (A) | P or A | P or A |
| minimum distinct users | | 4 | 2 |

Pairs that may NEVER coincide: FourPerson: every pair. TwoPerson: P-A (the preparer never approves), A-X (the approver never applies the plan they approved, so nobody both approves and executes), X-C (nobody accepts their own execution) and P-C (nobody accepts their own preparation). Pairs that MAY coincide in TwoPerson only: P-X (the maker executes the approved, hash-bound plan, which they can no longer change) and A-C (the checker accepts the applied result after the post-apply reconciliation). With exactly two users the only completion is: user 1 prepares and applies, user 2 approves and accepts. A third eligible user may take apply or accept within the same rules.

Profile setting: a stored per-company setting (slice M4; needs company SQL and the permission seed, separate exact-SQL authorization). A change needs a requester holding `company.migration.profile.request` and a DIFFERENT approver holding `company.migration.profile.approve` (`profile_change_self_approval`, `permission_denied`), is refused while any stage is in Draft, Prepared, Approved or Applied (`profile_change_during_migration`), is refused when the company has fewer eligible users than the requested profile needs (`duty_profile_needs_more_users`), and an unchanged or unknown profile is refused (`profile_unchanged`, `duty_profile_invalid`). The profile in force is frozen on the stage at creation and is part of the context fingerprint, so the evidence digest records it and any change after approval also changes the digest. Default when no setting exists: FourPerson. A Trial company (two users, SRS 15) uses TwoPerson; FourPerson is infeasible for it.

Acceptance tests (unit level, `tests/unit/Hasm.Infrastructure.Tests/DataMigrationStageTests.cs`):

| Id | Requirement |
|---|---|
| AT-327-DUTY-01 | FourPerson completes with four distinct users |
| AT-327-DUTY-02 | a Trial two-user company completes the TwoPerson profile (user 1 prepares and applies, user 2 approves and accepts) |
| AT-327-DUTY-03 | FourPerson is infeasible with two users; no profile needs fewer than two users; only two profiles exist |
| AT-327-DUTY-04 | no duty can be skipped in either profile |
| AT-327-DUTY-05 | the preparer never approves or rejects (both profiles) |
| AT-327-DUTY-06 | the approver never applies (both profiles) |
| AT-327-DUTY-07 | the accepter is never the preparer nor the applier (both profiles) |
| AT-327-DUTY-08 | FourPerson forbids the P-X and A-C coincidences that TwoPerson allows; a third user may still apply or accept |
| AT-327-DUTY-09 | the TwoPerson matrix is exhaustive for two users |
| AT-327-DUTY-10 | a profile change mid-flight blocks every transition |
| AT-327-DUTY-11 | unknown or invalid profiles are refused; the default is FourPerson |
| AT-327-DUTY-12 | a profile change needs independent approval, both permissions, no open stage and enough users |
| AT-327-DUTY-13 | any modification after approval (files, plan, context, evidence, failed reconciliation) blocks apply |
| AT-327-DUTY-14 | withdraw returns to Draft, clears the approval and requires renewed preparation and approval |
| AT-327-DUTY-15 | withdraw only from Prepared or Approved |
| AT-327-DUTY-16 | approval binds the frozen plan hash and evidence digest |
| AT-327-DUTY-17 | the evidence records the profile in force |
| AT-327-DUTY-18 | every action needs its permission |

Activation: this is a policy authorization only. `ApplyAuthorized` stays false; an independent security and accounting review of the profiles and of their wiring (M4, M10) is required before activation.

## 5. Validation and reconciliation (pure calculators)

### 5.1 Context validation (`MigrationValidator`)
Inputs supplied by the caller (read from the company database in a later slice): base currency, enabled currencies and their minor units, cutover date, multi-currency entitlement.
- Currency enabled (`currency_not_enabled`); FC amount scale within the currency's minor units and base amounts within the base minor units (`amount_precision_exceeds_currency`; never rounded, Q-R3-11).
- A base-currency line must have amount_fc == amount_base (`base_currency_amount_mismatch`).
- A foreign currency without the multi-currency entitlement is refused (`multi_currency_not_entitled`, SRS 15 Trial).
- Open items: document_date before the cutover (`document_on_or_after_cutover`); due_date not before document_date (`due_before_document`). Stock: layer_date before the cutover (`layer_on_or_after_cutover`).
- Trial balance: one line per (account, branch, currency) (`duplicate_balance_key`); open items unique per (party, source_ref) through the file-level source_ref uniqueness.
- Existence of accounts, parties, items, warehouses, units and branches, and that a stock line's inventory account is the account the item would use, are database lookups: slice M2 (migration-free read; see section 9).

### 5.2 Trial balance totals
Base debit total must equal base credit total (`trial_balance_not_balanced`, with the exact difference). Per-currency FC totals are reported as information only (an FC trial balance need not balance).

### 5.3 Control-balance equality and FC residual
Keys: (control kind, account, branch, currency). The caller supplies which accounts are AR, AP or inventory control accounts.
- GL side: signed net from the trial balance (debit positive), base and FC.
- Subledger side: receivables +amount, payables -amount, stock +value (currency = base).
- Every key must have base difference 0 and FC difference 0 (`control_balance_mismatch`). A control account with a GL balance but no subledger lines is a mismatch; a subledger line on an account that is not a control account of the matching kind is refused (`subledger_account_not_control`, `control_kind_mismatch`).
- Inventory control lines in a foreign currency are refused (`inventory_control_foreign_currency`, PENDING-EVIDENCE).
- FC residual: for every (account, branch, foreign currency) of the trial balance, FC net 0 with base net non-zero, or base net 0 with FC net non-zero, is an unexplained residual (`fc_residual_unexplained`). Tolerance is exactly zero. The dedicated rounding-residual correction (Q-FX-1) is not designed here and its absence keeps such files refused. DEFENCE IN DEPTH: after reading and validation this code is not reachable (amounts are strictly positive and there is one line per key), so a user sees `amount_not_positive` for an FC-0 or base-0 line and `duplicate_balance_key` for a split; the check stays so the calculator remains correct if it is ever fed aggregated or unvalidated lines.

### 5.4 Evidence and plan hash
- File hash: SHA-256 (lower-case hex) of the exact bytes.
- Plan hash: SHA-256 over a canonical, length-prefixed serialization of template codes and versions, file hashes (ordered by template), cutover date and company timezone id. A change in any of them invalidates the approval.
- Evidence digest: SHA-256 over the plan hash, a company-context fingerprint (base currency; every enabled currency with its minor units; cutover; multi-currency entitlement; duty profile in force (D-578); control-account classification; all in ordinal order) and the canonical serialization of the reconciliation report (totals, rows, issues). Frozen at Prepare; Approve and Apply recompute it and must obtain the same value. It is the value an immutable evidence record (M8) stores and re-verifies.
- Binding precondition (independent review of M2a, finding A1): the evidence digest binds the plan, the context fingerprint and the reconciliation report, but NOT the reference snapshot (accounts, parties, items and their inventory accounts, warehouses, units, branches). Approve and Apply MUST therefore re-run the WHOLE `MigrationAnalyzer.Analyze` with a fresh snapshot and fresh files and compare the resulting digest with the frozen one; recomputing only `EvidenceDigest` over a fresh reconciliation is NOT sufficient (a changed item inventory account must make the analysis fail, so no digest exists). Tracker row: M2b/M4/M10 wiring must tripwire this (test that Approve and Apply call the full analysis); owner of the row: the slice that builds M2b.
- The analysis refuses an unknown, empty or invalid company timezone id (`timezone_unknown`; it never throws and issues no plan hash or digest). A result read for another template than its slot is refused (`template_unknown`) and builds no reconciliation report.

## 6. Cutover and timezone (`MigrationCutoverRules`)
The cutover date must equal the start date of a period whose status is Open (`cutover_not_period_start`, `cutover_period_not_open`, `cutover_period_unknown`). A timestamp belongs before the cutover when its date in the company timezone (IANA or Windows id resolved by .NET) is earlier than the cutover date; an unknown timezone refuses (`timezone_unknown`). The company timezone is mandatory (no server-local default).

## 7. Trial counting (`MigrationTrialCounting`)
Opening-only content (opening trial balance, opening open items, opening stock) and the approved opening entry: NOT counted. Non-posting reference history: not counted (it is not a posted business transaction). Effective-history transactions: counted (or need a paid entitlement). Unknown content: counted (fail closed). The counter integration with the 4.x licensing counter and the anti-circumvention rules (for example an "opening" file that carries ordinary post-cutover activity, or repeated opening stages) are slice M9 and PENDING-EVIDENCE: until then a second opening stage for a company that already has an applied opening stage is refused (`opening_already_applied`, also the re-run duplicate guard of the ROADMAP acceptance).

## 8. Persistence and posting design (NOT built; each needs exact-SQL authorization)

- Opening journal: a DRAFT journal through the existing journal approval and posting path, dated on the cutover date, lines from the trial balance with FC and base amounts as given (no rate lookup). The offset of a non-balanced source is never invented: an unbalanced trial balance is refused, not plugged. Whether an opening-balance equity account is needed (for example when the source trial balance excludes retained earnings) is PENDING-EVIDENCE (accounting reviewer).
- Opening AR/AP open items: open-item records in the 3.17 allocation model (allocation records, authorized 0070) with source role `opening_migration`, party, control account, FC and base amounts, document date, due date, source_ref and document_ref, linked to the opening journal line that carries the control balance. They have NO ledger effect of their own; later receipts and payments allocate against them. Needs SQL (new source role in the reviewed allowlist, Q-R3-10, plus source identity columns and a unique index on (company, source kind, source_ref), so an AR and an AP item with the same source reference do not collide).
- Migration inventory movement: a dedicated movement kind that creates quantity and cost layers (one layer per stock line, base value as given, date = layer_date for layer order). Two designs satisfy "no GL duplication" (owner decision: Option A intent): (a) the movement has no ledger effect and the opening journal carries the inventory control amount; or (b) the movement posts Dr inventory / Cr migration clearing and the opening journal carries Dr migration clearing instead of the inventory amount, so the clearing account nets to zero after both. The choice is for the independent accounting review; this document proposes (b) because every layer stays traceable to a ledger line and a non-zero clearing balance is a visible control. Needs SQL (movement kind, clearing account mapping, source identity). PENDING-EVIDENCE: costing method interaction (FIFO layer order vs weighted average collapse) needs the 3.13 costing reviewer. Decision route (independent review of M1, adopted): variant (b) stays the PROPOSAL and goes to the independent accounting (Opus) and costing reviews of slice M6, not to the owner, because both variants are within the owner's topic 4 text; it goes to the owner only if that review finds that a mandatory system clearing account (chart-of-accounts policy) or a change in how opening inventory is presented is material. (b) needs a dedicated, user-non-postable clearing account per company (per branch where balances are branch-keyed), and the wording of section 5.3 then reads: the GL inventory balance comes from the movement postings and is still reconciled exactly to the trial balance.
- Stage record, cutover record, plan hash, duty actors, evidence digests: needs SQL (company database).
- Retained encrypted originals and immutable evidence with retention and legal hold, no automatic purge: needs SQL and a reviewed retention design (attachments/evidence store; key custody).
- Reference history (non-posting, searchable, informational tax detail): needs SQL; display-only, no posting, tax, stock or balance effect.

## 9. Slices

| Slice | Content | SQL | Status |
|---|---|---|---|
| M1 | Canonical CSV/XLSX template reader, context validation, trial balance totals, control-balance and FC-residual reconciliation, plan hash and evidence digest, stage state machine with duties and apply preconditions, cutover rules, Trial classifier, refusal codes | none | LOCAL implementation in this branch (`src/backend/Hasm.Infrastructure/DataMigration/`), unit tests |
| M2 | Read-only analysis service: reference lookups (accounts, parties, items, warehouses, units, branches, inventory account per item), P1 stateless analysis endpoint, audit event without a batch subject | none if the audit point holds (pilot P1) | M2a LOCAL, pure and unwired (`MigrationAnalysis.cs`: `MigrationReferenceData` snapshot, `MigrationReferenceValidator`, `MigrationAnalyzer`); M2b (the database reads that fill the snapshot, the endpoint, the audit event) is NOT built: it needs a wiring/API slice with its own review, and the analysis endpoint audit point (pilot P1) |
| M3 | Canonical template downloads (CSV and XLSX with Text-formatted amount columns), bilingual headers help | none | LOCAL, pure and unwired (`MigrationTemplateWriter.cs`: header-only templates, neutralized exports, bilingual column help); the download endpoint is not built |
| M4 | Stage, cutover, plan hash, actors, evidence digest records; the per-company duty profile setting (D-578); permissions `company.migration.prepare/approve/apply/accept` and `company.migration.profile.request/approve` via the permission catalog | company SQL + system permission seed | needs exact-SQL authorization |
| M5 | Opening AR/AP open items (3.17 model, source role `opening_migration`) | company SQL | needs exact-SQL authorization + accounting review |
| M6 | Migration inventory movement and clearing | company SQL | needs exact-SQL authorization + accounting and costing review |
| M7 | Reference history (non-posting) | company SQL | needs exact-SQL authorization |
| M8 | Encrypted originals and immutable evidence retention, legal hold | company SQL | needs exact-SQL authorization + retention review |
| M9 | Trial counter integration and anti-circumvention | possibly system SQL | PENDING-EVIDENCE |
| M10 | Apply orchestration (draft opening journal, open items, movements in one audited unit per stage, idempotent retry, refusal on re-run), backup/recovery precondition wiring (4.3) ; the opening journal is created as a DRAFT and goes through the existing journal approval, whose approver must satisfy the journal's own maker-checker rule in addition to the stage duties (the journal approver may not be the stage preparer); Accept is refused until the opening journal is POSTED and, under variant (b), the migration clearing account is zero per branch | depends on M4-M6 | after M4-M6; PostgreSQL import tests with reconciliation on 5433 |
| M11 | Wizard UI in the Data Import Center (shared frontend, AR/EN, QA gates) | none | after M2 |

No migration number is allocated here; numbers are allocated in `docs/INTEGRATION-STATUS.md` when the SQL is authorized. Any SQL draft stays branch-only until its exact bytes are authorized.

## 10. Refusal codes (stable, machine-readable)

File and template: `file.<reader code>` (from `ImportFileReader`: `file.empty_file`, `file.unsupported_format`, `file.invalid_encoding`, `file.formula_not_allowed`, `file.macro_not_allowed`, ...), `template_unknown`, `template_version_unsupported`, `xlsx_multiple_worksheets`, `xlsx_hidden_worksheet`, `empty_file`, `unknown_column`, `duplicate_column`, `missing_column`, `extra_cell`, `value_required`, `whitespace_ambiguous`, `text_invalid_character`, `text_too_long`, `amount_invalid`, `amount_not_positive`, `amount_scale_exceeded`, `quantity_invalid`, `quantity_not_positive`, `quantity_scale_exceeded`, `xlsx_cell_not_text`, `date_invalid`, `currency_invalid`, `side_invalid`, `duplicate_source_ref`.
Validation: `currency_not_enabled`, `amount_precision_exceeds_currency`, `base_currency_amount_mismatch`, `multi_currency_not_entitled`, `document_on_or_after_cutover`, `due_before_document`, `layer_on_or_after_cutover`, `duplicate_balance_key`.
Reconciliation: `trial_balance_not_balanced`, `control_balance_mismatch`, `subledger_account_not_control`, `control_kind_mismatch`, `inventory_control_foreign_currency`, `fc_residual_unexplained`.
Analysis (M2a): `account_unknown`, `party_unknown`, `branch_unknown`, `item_unknown`, `warehouse_unknown`, `unit_unknown`, `inventory_account_mismatch`, `analysis_empty`, `timezone_unknown`, `trial_balance_required`, `duplicate_file_in_analysis`, `file_refused`. A plan hash and an evidence digest exist only when the whole analysis passed.
Cutover: `cutover_not_period_start`, `cutover_period_not_open`, `cutover_period_unknown`, `timezone_unknown`.
Stage: `invalid_transition`, `stale_revision`, `actor_invalid`, `permission_denied`, `duty_profile_invalid`, `duty_profile_unknown`, `duty_profile_changed`, `duty_profile_needs_more_users`, `profile_change_self_approval`, `profile_change_during_migration`, `profile_unchanged`, `not_stage_preparer`, `evidence_digest_missing`, `evidence_changed_since_approval`, `self_approval_forbidden`, `duty_separation_violation`, `duty_separation_fallback_not_approved`, `plan_changed_since_approval`, `plan_hash_missing`, `reconciliation_failed`, `apply_not_authorized`, `backup_not_verified`, `recovery_not_rehearsed`, `post_apply_reconciliation_failed`, `opening_data_immutable`, `stage_not_editable`, `opening_already_applied`.

## 11. Tests

M1 (this branch): `tests/unit/Hasm.Infrastructure.Tests/DataMigration*Tests.cs`: every refusal code above that M1 owns, CSV and XLSX happy paths with identical results, the independent review probes (numeric XLSX cells, lookalike characters, exact headers, three-decimal one-minor-unit difference, context-bound evidence digest), whole-file refusal, byte-exact hashing (BOM included), determinism of plan hash and evidence digest, duty matrix, apply precondition matrix, cutover with DST zones, exact-zero tolerance (one minor unit off refuses).
Later (M10): PostgreSQL import tests with reconciliation on the isolated 5433 cluster: re-run refused without duplicate documents or balances; zero-write proof for analysis; interruption before and after commit; failed restore preflight.

## 11a. Open design and owner questions recorded by the M2a/M3 review (NOT decided here)
- A3 (party role): the reference snapshot holds one undifferentiated party set, so a supplier code is accepted in the receivables file and a customer code in the payables file; design 5.1 requires existence only. To settle in M2b/M5 with the accounting review (party role per open-item kind).
- A4 (existence only): `unit_code` is checked against the company unit list, not against the item's own units and conversions; accounts are checked for existence only (a group, non-postable or inactive account passes). Silent in 5.1; to settle before M5/M6 with the costing review.
- W1 (export neutralization): `NeutralizeExport` also covers the full-width forms of = + - @ and the same triggers after leading space, NBSP or line feed. NOT VERIFIED how Excel or LibreOffice treat these variants; confirm in the M3 download slice.
- Glossary question: the Arabic term for "cutover date" (draft help text uses «تاريخ الانتقال») is not in `docs/QA/GLOSSARY.md`; the owner/glossary process decides the term, it is not invented silently. The Arabic help uses the shipped term «حساب المراقبة» for control accounts.

## 11b. M2b status (2026-12-13)
M2b (read-only control-account classification and reconciliation analysis) is DESIGN-READY: `docs/PHASE-3.27-M2B-DESIGN.md`. Design revision 3 (2026-12-14; round 2 requested changes, fixed in revision 3, third review pending). The M2b CODE slice may start with the fail-closed behaviour; ACTIVATION is blocked only by (a) the exact-hash authorization of the permission SQL (`docs/owner-requests/3.27-M2B-PERMISSION-SQL-REQUEST.md`: dedicated preset, draft, not authorized, generator and number allocation pending) and (b) a third independent accounting review, and the owner questions OQ-2 (permission preset and privilege) and OQ-1 (receivables control-account authority, with A3; it blocks ONLY the acceptance of receivable opening lines, not the code slice) in `docs/PHASE-3.27-M2B-DESIGN.md` sections 8 and 10; A4 and the former Q1-Q5 are settled or routed (M6 costing review). Knowledge base: `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` section 6 (owner research, not verified by Claude; rules PROPOSED, not approved). Nothing here authorizes SQL, code, posting or activation.

## 12. PENDING-EVIDENCE (fail closed until resolved)
Opening-balance equity/offset account policy; treatment of customer credit and supplier debit balances (advances); FC residual correction (Q-FX-1); inventory control in foreign currency; costing-method interaction of migrated layers; Trial anti-circumvention;  evidence retention periods per jurisdiction; tax activation per jurisdiction (topic 6). Professional validation of OR-22 remains required before any applying stage.
