# Phase 3.27 slice M2b: read-only control-account classification and reconciliation analysis (DESIGN)

Status: DESIGN ONLY (2026-12-13). Authorizes no code, no SQL, no endpoint, no posting, no activation. Not independently accounting-reviewed (request: `docs/evidence/accounting-m2b/REVIEW-REQUEST.md`). Knowledge base: `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` section 6 (owner-supplied research of 2026-12-13, NOT verified by Claude; its Tier 3 rules are PROPOSED, not approved). Builds on `docs/PHASE-3.27-DATA-MIGRATION-DESIGN.md` (sections 5.3, 8, 9, 11a, 12) and the M2a code (`src/backend/Hasm.Infrastructure/DataMigration/MigrationAnalysis.cs`, `MigrationReconciliation.cs`).

## 1. Behaviour (strictly read-only)
M2b fills the M2a `MigrationReferenceData` snapshot and the `controlAccounts` map (`IReadOnlyDictionary<string, ControlKind>`, today supplied by the CALLER, accountCode to Receivable|Payable|Inventory) from the company database with one bounded read-only query set, runs `MigrationAnalyzer.Analyze`, and returns a report. It writes no journal, no inventory movement, no balance, no open item, no audit subject row for a batch (the analysis audit event of pilot P1 only), never auto-corrects, and activates nothing (D-214 gate untouched, `ApplyAuthorized` false). The permission is the proposed `company.migration.analyze` (SQL request `docs/owner-requests/3.27-M2B-PERMISSION-SQL-REQUEST.md`).

## 2. What existing source provides for classification (read 2026-12-13 on main `152851e2`)
| Need | Existing component | Finding |
|---|---|---|
| Receivables control | `PartyRole.ControlAccountId` (company schema 0023, `PartyRoleService`): per customer role; validated active, postable, type asset (`customer_account_must_be_asset`). Also `CommercialAccounting` mapping line `ReceivableAccountId` per document type (versioned, hashed; D-322) | Two explicit sources; both are company configuration, neither is a flag on the chart. |
| Payables control | `PartyRole.ControlAccountId` of the SUPPLIER role (liability, base currency, `SupplierLiabilityAccountResolver`; owner Purchasing S6 option A: no company-default and no mapping fallback) | One explicit source per supplier. |
| Inventory control | `InventoryAccounting` configuration (3.7A): company default inventory account and per-item-group account with nearest-group resolution (`InventoryAccountResolver.Resolve`); M2a snapshot already carries `ItemInventoryAccount` per item | Explicit; group-level and company default. |
| Chart-account flag "is control account" | NONE in source (no such column in the chart schema) | There is no single control-account registry. |
| Existing classification type | `ControlKind { Receivable = 1, Payable = 2, Inventory = 3 }` and the reconciliation by (kind, account, branch, currency) | Kind exists; its INPUT is a caller-supplied map with no production source. |
Precise statement: classification input for M2b exists as scattered, explicit configuration (customer/supplier role control accounts, commercial accounting receivable mapping, inventory accounting default and group accounts); no component assembles it, and nothing records a conflict or "ordinary GL" status. Account number, name, type alone, sign and translated labels are never used (P1/P7 and the M2a rule that codes compare ordinally).

**Minimal proposed mapping source (no new table, no SQL): a read-only derivation `ControlAccountClassifier`** (pure function over a read snapshot; later code slice, reviewed) computing, per chart account code, the SET of kinds that existing configuration assigns it:
- Receivable: account is `ControlAccountId` of at least one ACTIVE customer role, or the `ReceivableAccountId` of the CURRENT commercial accounting mapping version;
- Payable: account is `ControlAccountId` of at least one ACTIVE supplier role;
- Inventory: account is the company default inventory account, a group account of the current inventory accounting version, or an item inventory account of the snapshot.
Result per account: exactly one kind = classified; none = `ordinary` (not a control account; a subledger line posting to it is `subledger_account_not_control`, existing code); more than one kind = `conflicting` (refused, never resolved by priority). An account not found in the chart is `unmapped` when a file line names it (`account_unknown`, existing). If the owner prefers an explicit per-company classification table instead, that needs company SQL and is OPEN question Q1 below; this design needs none.

## 3. Result categories (report items; all are findings, never corrections)
| Category | Code (existing = E, new = N) | Meaning |
|---|---|---|
| unmapped | `account_unknown` (E); `control_account_unmapped` (N: a trial-balance account that existing configuration maps as no control kind but receives a subledger line) | no configuration supports the classification |
| ambiguous | `control_mapping_ambiguous` (N) | one account is reachable through two roles of the SAME kind with differing evidence (e.g. a receivable mapping version and a customer role disagree on currency or branch policy) |
| conflicting | `control_kind_conflict` (N) | one account classified as more than one kind (section 2) |
| duplicate | `duplicate_balance_key` (E), `duplicate_file_in_analysis` (E), `duplicate_source_ref` (E) | the same balance twice |
| missing subledger | `control_balance_mismatch` (E; GL control balance with no subledger line) | GL control balance without detail |
| currency inconsistency | `base_currency_amount_mismatch`, `currency_not_enabled`, `multi_currency_not_entitled`, `fc_residual_unexplained`, `inventory_control_foreign_currency` (E) | currency facts disagree |
| valuation discrepancy | `inventory_account_mismatch` (E); `stock_value_mismatch` (N, see Q4) | stock value vs inventory control or item account |
| non-zero difference | `control_balance_mismatch` (E; tolerance exactly zero, 5.3) | base or FC difference != 0 |
Every issue carries file, row, field and account/key like the existing `MigrationIssue`. New codes extend design section 10 only when implemented. The analysis fails closed: any finding withholds the plan hash and evidence digest (existing rule) and blocks any future acceptance.

## 4. Rules mapped to the proposal
- No offsetting: receivable and payable keys never share a key; a party's customer balance and supplier balance are separate keys of different kinds; the analyzer never nets them, and a negative receivable or positive payable is reported as an abnormal-sign finding `control_balance_abnormal_sign` (N, information, never re-classifies and never nets; advances are PENDING-EVIDENCE, design section 12).
- No inference: kinds come only from section 2 configuration; a balance sign never changes a kind.
- Several control accounts per category: allowed (the classifier returns a set of accounts per kind; reconciliation keys include the account).
- Customer-level and supplier-level reconciliation: opening receivables/payables lines carry `party_code`; per party and per account the file total is reported next to the GL control balance of the account; the equality that exists is per (kind, account, branch, currency) (5.3); per-party GL balances do not exist in the opening trial balance, so party-level reconciliation means file detail summed per account, never a second GL balance (Q5).
- Inventory: stock lines (item, warehouse, quantity, unit cost, value) are summed per inventory control account and compared to the trial-balance amount; the valuation method and layers are NOT computed in M2b (Q3, Q4).
- No double posting: the analysis creates nothing; the future apply creates the control balance only through the opening journal (design 8), exactly once, subledger records carrying no ledger effect.

## 5. Components reused, none duplicated
`MigrationAnalyzer`, `MigrationReconciliation`, `MigrationReferenceValidator`, `ControlKind`, `PartyRoleService` reads, `CommercialAccounting` mapping reads, `InventoryAccounting` resolver. No new engine, table or posting path.

## 6. Mandatory tests of the later code slice (not written now)
Classifier: account in two kinds is conflicting; account by number/name pattern only is ordinary; inactive role excluded; several accounts per kind; supplier and customer of the same party do not net; abnormal sign reported not corrected; zero database writes (statement log/ read-only transaction proof); every category above has a refusal test; `Analyze` re-run with a fresh snapshot at Approve/Apply (design 5.4 binding precondition A1).

## 7. Dependencies and blockers
M2b code is blocked ONLY by: (a) exact-hash authorization of the permission SQL (request file), (b) the independent accounting review of this design, (c) owner answers to Q1-Q5 where they alter code (Q2-Q5 may start as fail-closed defaults below). Allocation: system 0049 is next free on main but held by the L4a design draft (renumber by merge order); company next free is 0076 (also the L4a draft), M2b needs NO company SQL.

## 8. OPEN accounting and design choices (single questions; the standards do not answer them)
- Q1 (source of classification): is the derivation in section 2 from existing configuration accepted, or must the owner approve an explicit per-company classification table (company SQL)? Default: derivation.
- Q2 (rounding tolerance): keep exactly zero (design 5.3, Q-R3-11) or approve a per-currency tolerance? Default: exactly zero.
- Q3 (opening cost evidence): for FIFO, is the evidence a layer file (layer_date, quantity, unit cost) summed to the control value; for weighted average, a single (item, warehouse) average cost? The valuation policy of the company is read from the costing configuration, never guessed. Default: stock file carries unit cost and layer date as in design 3; method check refuses a layer file for a weighted-average company and vice versa (needs policy confirmation).
- Q4 (valuation discrepancy): stock file value vs. quantity x unit cost under the minor-unit rule: which rounding point is approved (per line or per layer)? Default: report `stock_value_mismatch`, never round (Q-R3-11).
- Q5 (party level): does the owner require per-party GL control balances at cutover (not available in a trial balance) or only the file-detail-to-account equality of 5.3? Default: 5.3 only.
- A3 (party role per open-item kind) and A4 (unit/account usability: group, non-postable or inactive account, unit not belonging to the item) from section 11a of the data-migration design: proposed default (fail closed, needs approval before M5/M6): a receivables line requires an active CUSTOMER role of the party, a payables line an active SUPPLIER role; control and inventory accounts must be active, postable (non-group), and for subledger kinds of the right account type (asset for receivable and inventory, liability for payable); unit must be the item's base or a defined conversion. Owner/accountant must approve each.

## 9. Traceability of the owner's proposed rules
| Rule | Where | Approved status |
|---|---|---|
| 1 explicit mappings, no inference | 2, 4 | PROPOSED; consistent with existing explicit configuration (D-322, purchasing S6 A) |
| 2 categories | 2, 3 | PROPOSED |
| 3 several accounts per category | 4 | PROPOSED; consistent with per-party role accounts |
| 4 party-level reconciliation | 4, Q5 | PROPOSED; GL party balances not available |
| 5 inventory carrying value and cost evidence | 4, Q3, Q4 | PROPOSED; valuation policy not approved for migration (design 12) |
| 6 no double posting | 4 | consistent with Option A (ODP-22 topic 4, APPROVED) |
| 7 no offsetting/inference | 4 | PROPOSED; IAS 32 para 42 as reported by owner research, NOT verified |
| 8 findings list and blocking | 3 | consistent with approved fail-closed reconciliation |
| 9 read-only | 1 | consistent with D-214 and pilot P1 |
| 10 reuse | 5 | PROPOSED |
| 11 permission SQL | request file | needs exact-hash authorization (D-619) |
| 12 independent review | evidence file | open |
