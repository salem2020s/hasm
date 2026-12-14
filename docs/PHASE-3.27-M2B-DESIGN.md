# Phase 3.27 slice M2b: read-only control-account classification and reconciliation analysis (DESIGN)

Status: DESIGN ONLY, REVISION 2 (2026-12-13), after the independent accounting review of c48893cd (verdict: request changes; record `docs/review-records/ACCOUNTING-M2B-design-review.md` on branch `docs/review-accounting-m2b`; findings H1, M1-M4, L1-L4 addressed here). Authorizes no code, no SQL, no endpoint, no posting, no activation. The revision awaits a second independent review (`docs/evidence/accounting-m2b/REVIEW-REQUEST.md`). Knowledge base: `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` section 6 (owner-supplied research of 2026-12-13, NOT verified by Claude; its Tier 3 rules are PROPOSED, not approved). Builds on `docs/PHASE-3.27-DATA-MIGRATION-DESIGN.md` (sections 5.3, 8, 9, 11a, 12) and the M2a code (`src/backend/Hasm.Infrastructure/DataMigration/MigrationAnalysis.cs`, `MigrationReconciliation.cs`).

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

**Minimal proposed mapping source (no new table, no SQL, routine technical choice under D-048): a read-only derivation `ControlAccountClassifier`** (pure function over a read snapshot; later code slice, reviewed) computing, per chart account code, the SET of kinds that existing configuration assigns it. It must NOT fail open (review M1): every explicit configuration reference counts, active or not, current or historical, matching the existing precedent `CashVoucherService` (lines 262-264), which treats the control account of ANY party role, active or not, as a control account.
- Receivable: `ControlAccountId` of ANY customer role (active or inactive); `ReceivableAccountId` of ANY commercial accounting mapping version (current or earlier);
- Payable: `ControlAccountId` of ANY supplier role (active or inactive);
- Inventory: the company default inventory account, any group account of any inventory accounting version, any item inventory account of the snapshot.
- Other explicit configuration sources found by the review, with their treatment (evidence: `ChequeModel.cs` line 28; cash account master; `CommercialAccountingModel` mapping lines): cheque policy `ReceivableAccountId`, `UnderCollectionAccountId`, `ReturnedAccountId`; cash and bank accounts bound to a ledger account; the unbilled receivable account (`UnbilledReceivableAccountId`) of the commercial mapping; inventory obligation, variance and counter accounts. These carry their OWN subledger or registry that the v1 templates do not migrate, so they are classified `subledger_bound_not_migratable_v1` (N): a trial-balance balance on such an account is a finding that BLOCKS acceptance (never "ordinary GL"). A loss-allowance (IFRS 9 expected credit loss) contra account is referenced by no configuration and correctly stays ordinary GL by design (ECL is out of M2b scope).
- A kind assigned only through an INACTIVE role or a NON-CURRENT mapping version is additionally reported as the finding `control_reference_inactive_only` (N) so the accountant sees it; it still counts as classified.
Result per account: exactly one kind = classified; none = `ordinary` (not a control account; a subledger line naming it is `subledger_account_not_control`, existing code); more than one kind = `conflicting` (refused, never resolved by priority). An account not found in the chart is `unmapped` when a file line names it (`account_unknown`, existing).

### 2a. Per-party binding (review H1, HIGH): a party's opening line must name that party's OWN control account
A union per kind is NOT sufficient: supplier S1's opening payable on supplier S2's control account would reconcile per account yet make party balances wrong after apply. A later code slice adds `party_control_account_mismatch` (N) and the check runs per line, fail closed:
- Payables (D-571, Purchasing S6 option A applied to opening items; this answers the payables part of A3): the line's `party_code` must have an ACTIVE supplier party role, and the line's `control_account_code` must equal the `ControlAccountId` of THAT role. A missing or inactive role, or a missing account, is refused with the matching existing style of code (`supplier_role_missing`, `supplier_role_inactive`, `supplier_control_account_missing`). No company-default, mapping or other fallback exists. The claim of the first version that the union was consistent with D-571 is WITHDRAWN: only the per-party binding is.
- Receivables: the line's `party_code` must have an ACTIVE customer party role (refused otherwise, receivables part of A3). Which control account an opening receivable must use is the GENUINE OPEN OWNER QUESTION OQ-1 (section 8): two explicit candidates exist in source and the design does not choose silently. Until it is answered the check FAILS CLOSED: a receivable line is accepted only if its account is the customer role account AND (where a current mapping exists) the mapping `ReceivableAccountId` of the document type used by sales posting, otherwise `party_control_account_mismatch`; if the two candidates differ for the party the line is refused.
- Inventory: the existing per-item check `inventory_account_mismatch` is the analogue and stays.

## 3. Result categories (report items; all are findings, never corrections)
| Category | Code (existing = E, new = N) | Meaning |
|---|---|---|
| unmapped | `account_unknown` (E); `control_account_unmapped` (N: a trial-balance account that existing configuration maps as no control kind but receives a subledger line) | no configuration supports the classification |
| ambiguous | `control_mapping_ambiguous` (N) | defined precisely: for ONE party, the receivable candidates differ (the party's customer role account is not the `ReceivableAccountId` of the current mapping for the document type sales posting uses), so the authoritative account is not determinable until OQ-1 is answered; also one party with more than one active role of the same kind. Not used for anything else |
| party binding | `party_control_account_mismatch` (N) | the line names an account that is not the party's own control account (2a) |
| subledger-bound | `subledger_bound_not_migratable_v1` (N) | balance on a cheque, cash/bank, unbilled receivable or obligation/counter account (section 2) |
| inactive-only reference | `control_reference_inactive_only` (N) | classification rests only on an inactive role or a non-current mapping version (finding, still classified) |
| conflicting | `control_kind_conflict` (N) | one account classified as more than one kind (section 2) |
| duplicate | `duplicate_balance_key` (E), `duplicate_file_in_analysis` (E), `duplicate_source_ref` (E) | the same balance twice |
| missing subledger | `control_balance_mismatch` (E; GL control balance with no subledger line) | GL control balance without detail |
| currency inconsistency | `base_currency_amount_mismatch`, `currency_not_enabled`, `multi_currency_not_entitled`, `fc_residual_unexplained`, `inventory_control_foreign_currency` (E) | currency facts disagree |
| valuation discrepancy | `inventory_account_mismatch` (E); stock value versus inventory control: reported through `control_balance_mismatch` (E); costing questions belong to the M6 review (section 8) | stock value vs inventory control or item account |
| non-zero difference | `control_balance_mismatch` (E; tolerance exactly zero, 5.3) | base or FC difference != 0 |
Every issue carries file, row, field and account/key like the existing `MigrationIssue`. New codes extend design section 10 only when implemented. The analysis fails closed: any finding withholds the plan hash and evidence digest (existing rule) and blocks any future acceptance.

## 4. Rules mapped to the proposal
- No offsetting (PROPOSED HASM rule, a stricter bookkeeping rule than the standards: IAS 32.42 PERMITS offsetting when a legally enforceable right and the intention to settle net both exist, so it does not itself require "never offset"; IAS 1.32, no offsetting of assets and liabilities unless required or permitted by an IFRS, is the closer presentation reference; both from model knowledge, NOT verified): receivable and payable keys never share a key; a party's customer balance and supplier balance are separate keys of different kinds; the analyzer never nets them. A negative receivable or positive payable (abnormal sign) is a BLOCKING finding `control_balance_abnormal_sign` (N): it blocks acceptance, is consistent with Q-R3-13 (unsupported advances and offsets are refused) and the open-items-strictly-positive rule, and is NEVER used to classify or re-classify an account (advances stay PENDING-EVIDENCE, design section 12).
- No inference: kinds come only from section 2 configuration; a balance sign never changes a kind.
- Several control accounts per category: allowed (the classifier returns a set of accounts per kind; reconciliation keys include the account).
- Customer-level and supplier-level reconciliation: opening receivables/payables lines carry `party_code`; per party and per account the file total is reported next to the GL control balance of the account; the equality that exists is per (kind, account, branch, currency) (5.3); per-party GL balances do not exist in the opening trial balance, so party-level reconciliation means file detail summed per account plus the per-line binding of 2a, never a second GL balance (settled, section 8 S-2).
- Inventory: the v1 `opening_stock` template carries `source_ref, item_code, warehouse_code, unit_code, inventory_account_code, layer_date, quantity, value_base` (and optional branch); there is NO unit-cost column. Stock `value_base` is summed per inventory control account and compared to the trial-balance amount (exactly zero tolerance). The cost method (the engine knows `CostMethod.Fifo` and `CostMethod.MovingAverage`, `CostingMath.cs`; a moving average is a weighted-average variant) and the layers are NOT computed or checked in M2b: that belongs to the M6 accounting and costing review (design 8, 12).
- No double posting: the analysis creates nothing; the future apply creates the control balance only through the opening journal (design 8), exactly once, subledger records carrying no ledger effect.

## 5. Components reused, none duplicated
`MigrationAnalyzer`, `MigrationReconciliation`, `MigrationReferenceValidator`, `ControlKind`, `PartyRoleService` reads, `CommercialAccounting` mapping reads, `InventoryAccounting` resolver. No new engine, table or posting path.

## 6. Mandatory tests of the later code slice (not written now)
Classifier: account in two kinds is conflicting; an account that is a control account only through an inactive role or an older mapping version is still classified and reported (`control_reference_inactive_only`); cheque/cash/unbilled accounts give `subledger_bound_not_migratable_v1`; per-party binding: S1's payable on S2's control account is refused (`party_control_account_mismatch`), a supplier without an active role is refused, a receivable line follows OQ-1 (fail closed when the candidates differ); abnormal sign blocks and never changes a kind; account by number/name pattern only is ordinary; inactive role excluded; several accounts per kind; supplier and customer of the same party do not net; abnormal sign reported not corrected; zero database writes (statement log/ read-only transaction proof); every category above has a refusal test; `Analyze` re-run with a fresh snapshot at Approve/Apply (design 5.4 binding precondition A1).

## 7. Dependencies and blockers
M2b code is blocked ONLY by: (a) exact-hash authorization of the permission SQL after the owner answers OQ-2 (request file), (b) a second independent accounting review of this revised design, (c) the owner's answer to OQ-1 (code may start with the fail-closed behaviour of 2a). Allocation: system 0049 is next free on main but held by the L4a design draft (renumber by merge order, the hash then changes); company next free is 0076 (also the L4a draft); M2b needs NO company SQL. Code to add later (not now): `PermissionAction` has no `Analyze` member and `company.migration` is not yet a catalog resource, so the code slice adds the member (first checking whether action names or numbers are persisted) and the catalog resource, plus the preset parity test.

## 8. Settled by existing decisions (not reopened, D-619) and the genuine open owner questions
**Settled, applied here:**
- S-1 Rounding tolerance: SETTLED, exactly zero. Sources: owner topic 5 "no conversion, no rate lookup, no tolerance" (data-migration design section 1, row 5), design 5.3 "Tolerance is exactly zero", Q-R3-11 amounts never rounded, D-571 "rounding tolerance stays disabled"; register section 6.4 lists a non-zero tolerance as not approved.
- S-2 Per-party GL balances: SETTLED. Owner topic 4 Option A: ONE authoritative GL control balance; per-party detail exists only in the subledger by construction (design section 1, row 4).
- S-3 Payables control account per party: SETTLED by D-571 (Purchasing S6 option A), applied in 2a.
- S-4 Account usability (A4): not an owner question: follow the existing posting validators (`PartyRoleService` type checks: customer asset, supplier liability, active, postable; `SupplierLiabilityAccountResolver`; `InventoryAccountingService.CheckPostingAccount`); a unit that is neither the item's base unit nor a defined conversion is refused as a technical fail-closed check.
- S-5 Classification source (Q1): routine technical choice under D-048 (derivation from existing approved configuration, section 2); becomes an owner question only if a NEW company table is proposed.
- S-6 Opening cost evidence, FIFO/MovingAverage layers and stock rounding (former Q3, Q4): NOT M2b blockers; they belong to the M6 accounting and costing review (data-migration design sections 8, 12: costing-method interaction of migrated layers, PENDING-EVIDENCE). The `opening_stock` template has no unit-cost column.

**Genuine open owner questions (exactly two), in the blocking-question template of `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` section 6.5:**
```
BLOCKING QUESTION OQ-1 (Phase 3.27, slice M2b): receivables control-account authority for opening items
1. Exact question: for an OPENING receivable of a customer, which account must the line name: (A) the customer party role's ControlAccountId, (B) the ReceivableAccountId of the CommercialAccounting mapping for the document type, or (C) both must be equal (refuse when they differ)?
2. Existing decisions: owner topic 4 Option A (one authoritative GL control balance); D-322 (commercial accounting mapping, versioned); Purchasing S6 option A / D-571 (supplier side: own role account only, no fallback); 3.17 allocation model (3.27 design section 8). The customer role account is validated asset/active/postable by PartyRoleService; the mapping ReceivableAccountId is asset-checked in CommercialAccountingService (line 141) and USED BY the sales revenue planner (CommercialRevenueAccountingEffect); customer-role ControlAccountId is data on the party; the independent review (2026-12-13) reports that the sales posting path uses the mapping account, NOT re-verified by the author.
3. Affected functionality: M2b receivable per-party binding (2a), M5 opening open items, later receipts/allocations against opening items (the allocation account must equal the account the invoices of the party use).
4. Alternatives: A role account (per-party; mirrors D-571; may differ from what invoices post to: party balance per account then wrong after apply); B mapping account (matches sales posting; one account per document type, not per party); C both equal (strictest, fail closed; may refuse companies whose two sources legitimately differ). Recommended: C until the owner chooses, which is the current fail-closed default.
5. Required evidence: which account sales posting actually uses for a customer invoice in the company's configuration; accountant confirmation; authority is HASM design (practice: Dynamics posting profiles map subledger to control accounts, NOT verified), not a standard.
6. Authority class: HASM design choice; standards do not decide it.
7. Reply: option letter A/B/C, no professional sign-off claimed unless stated.
```
```
BLOCKING QUESTION OQ-2 (Phase 3.27, slice M2b): preset for the permission company.migration.analyze
1. Exact question: is the read-only analysis permission (a) kept in NO existing preset and given a DEDICATED preset assigned to nobody (0046 cash-approver pattern; recommended), or (b) added to the Company Administrator preset? For (a): is the dedicated preset PRIVILEGED (mandatory MFA)?
2. Existing decisions: D-254 (X4-PRESET-ROLE Option A: existing roles are not widened; every new code since then kept out of Company Administrator: D-267 (f), D-268 (c), D-269 (d), D-287, catalog comments), D-096 (privileged = any Company Administrator or administrative permission; when in doubt privileged), D-578 (M4 duty separation will need dedicated codes), D-619 (no blanket authorization).
3. Affected functionality: who may run the read-only analysis; the SQL bytes and hash (they change with the answer); the ApprovedTriggerSwitches entry.
4. Alternatives: (a) dedicated preset, privileged by the D-096 fail-closed reading (recommended: least privilege; the analysis receives the company's opening financial files and chart/party/item configuration); (a2) dedicated preset not privileged (owner may decide so); (b) Company Administrator (already privileged under D-096; widens an existing role, contrary to the D-254 practice).
5. Required evidence: none external; security review of the preset.
6. Authority class: HASM security policy.
7. Reply: option (a), (a2) or (b).
```

## 9. Traceability of the owner's proposed rules
| Rule | Where | Approved status |
|---|---|---|
| 1 explicit mappings, no inference | 2, 2a, 4 | PROPOSED; supported by existing explicit configuration (D-322, D-571); consistency with D-571 holds ONLY with the per-party binding 2a |
| 2 categories | 2, 3 | PROPOSED |
| 3 several accounts per category | 4 | PROPOSED; consistent with per-party role accounts |
| 4 party-level reconciliation | 2a, 4, S-2 | PROPOSED; settled by topic 4 Option A: no GL party balances |
| 5 inventory carrying value and cost evidence | 4, S-6 | PROPOSED; carrying value reconciliation in M2b; cost method and layers belong to the M6 costing review |
| 6 no double posting | 4 | consistent with Option A (ODP-22 topic 4, APPROVED) |
| 7 no offsetting/inference | 4 | PROPOSED HASM rule, stricter than IAS 32.42 (which permits offsetting under conditions); IAS 1.32 closer reference; NOT verified |
| 8 findings list and blocking | 3 | consistent with approved fail-closed reconciliation |
| 9 read-only | 1 | consistent with D-214 and pilot P1 |
| 10 reuse | 5 | PROPOSED |
| 11 permission SQL | request file, OQ-2 | needs exact-hash authorization (D-619) after OQ-2 |
| 12 independent review | evidence file | open |
