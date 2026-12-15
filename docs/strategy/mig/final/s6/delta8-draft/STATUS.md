# S6 final candidate: company 0076 supplier invoice clearing register (rev 6) , STATUS

> DELTA-8 DRAFT COPY (2026-12-15, NOT AUTHORIZED): derived from the delta-7 STATUS.md; only the stale execution wording and the changed hashes were updated. See ../DELTA-8-DRAFT-2026-12-15.md. Unchanged text may still say delta-7 where it describes history.

Status: PREPARED FOR OWNER REVIEW. NOT AUTHORIZED. Design approved by the owner (draft hash `861463f4953688e5358b5e5db265bd9f2cee72627ddfeeaaab88780e58472abf`, design only, verified with `sha256sum`); the exact SQL below needs its own owner authorization of the hash. Nothing here is a protected-file change: no write was made to `tools/schema/**`, any Migrations directory, `.github/**` or `CLAUDE.md`; the protected changes exist only as an unapplied patch. Final number: company 0076 (`docs/strategy/mig/FINAL-NUMBERING-2026-12-15.md`, D-659). PostgreSQL tests ran clean only as LOCAL EVIDENCE on the delta-7 bytes; delta-8 needs a new run (Cloud policy: only `scripts/test-pg/cloud-validate.sh`, `docs/CLOUD-PG-VALIDATION.md`).

## 1. Artifacts (directory `docs/strategy/mig/final/s6/`)

| File | Role | SHA-256 |
|---|---|---|
| `company-0076-supplier-invoice-clearing-register.cjs.draft` | (1) deterministic generator source (seed `hasm.company.supplier-invoice-clearing.v1:`, D-029 names, no number in any name) | `a6f164636e3213cf5623d3d135765fc7688379324549606bf697c3c0555fe34b` |
| `0076_company_supplier_invoice_clearing_register.sql.candidate` | (2) FINAL-CANDIDATE SQL, 329 lines, 35178 bytes; byte-identical to what the patched `tools/schema` generator writes (checked in a throwaway copy) | `bb43eaf38fade7693d3c10bf56650dcc98285158491aadf22c6bf0e6c85daaa5` |
| `CompanySchema.SupplierInvoiceClearing.cs.candidate` | (3) schema dictionary (45 entries + `SupplierInvoiceClearingMap`) | `e640fd99d5b2225073526075c086a4632deba83a6bb58cde28e2523ccd267713` |
| `verify-candidate-equivalence.cjs` | read-only proof that the candidate is a plain renaming of the approved draft | `1f98f2cd27eac0067335f4de08830452d52a333b0f985a5665922c4fccd08be3` |
| `owner-patch/s6-protected-changes.patch` | (4) NOT APPLIED. Everything that needs the owner: generator under `tools/schema`, the migration, the dictionary, `CompanySchema.cs`, `CompanyRuntimePrivileges.cs`, `backend.yml` (check step, registry line, registry total 3634 -> 3747), pinned-count test updates, the two test classes. `git apply --check` passes on this branch | `13702109ccc2bec63ac48214922cb500f72d3f4a592ae2c66d45cd57e7ae5910` |
| `SupplierInvoiceClearingRegisterTests.cs.draft` | PostgreSQL class 1 (10 facts), compile-checked, RUN (delta-7, LOCAL EVIDENCE) | `d9fe5a736cb211ee9beb8e4bb21b9309d44c310aef02a70167f9885d1e5b1811` |
| `SupplierInvoiceClearingRegisterCasesTests.cs.draft` | PostgreSQL classes 2 and 3: `SupplierInvoiceClearingRegisterCasesTests` (101 facts: 76 of the 77 rev5 cases, C31-C33, C35-C40, mutants m1-m16) and `SupplierInvoiceClearingGateDrillTests` (2 facts, C34 on a company migrated only to 0075), compile-checked, RUN (delta-7, LOCAL EVIDENCE) | `605d22cb501d95e6c6b6a5b4f7bde6b8e33e437813d02a63d8d60406509de87f` |
| `SupplierInvoiceClearingSchemaDerivationTests.cs.draft` | unit-level tests (5; candidate loaded from the embedded migration once installed), RUN and passing | `e40a7ccb72f12572e35c46ad0c0d077dfb68ccb1dd753b8d4dc985d953688c0a` |

Regenerate: `node docs/strategy/mig/final/s6/company-0076-supplier-invoice-clearing-register.cjs.draft --write-draft` then `--check-draft`; verify: `node docs/strategy/mig/final/s6/verify-candidate-equivalence.cjs`.

## 2. Candidate versus the approved draft (semantics unchanged)

* Method: every new name of the draft (readable logical names such as `supplier_invoice_clearing_guard`) is replaced by an opaque D-029 name derived from a logical token; the 49 `[[Entity.Name]]` tokens are resolved from the committed dictionaries exactly as in the draft; the file number is 0076. String literals (74, including every refusal message the tests depend on) are untouched and contain no opaque name.
* Header: draft lines 1-37 (unnumbered/not-authorized banner, rev 5 history) replaced by a 16-line header (number, generator, design hash, kept rev 6 changes). The body comments (lock order, wiring obligation, M-A..M-E, R6-1b side effects) are kept verbatim, including their readable logical names. The header line "NOT AUTHORIZED until the owner authorizes the exact SHA-256" is true until that authorization; it is inside the hashed bytes, so it cannot be removed after authorization without a new hash (owner may prefer to strip that sentence before authorizing: then the hash changes, regenerate).
* Proof (verifier output): `EQUIVALENT`, 45 new names all used, comment-stripped whitespace-normalised code identical after mapping back, string literals identical; 1 table, 2 indexes, 12 functions, 5 triggers + 3 deferred constraint triggers, 1 DO block; no DROP, GRANT, REVOKE, SECURITY DEFINER, search_path, ALTER, INSERT/DELETE/UPDATE statement.
* Preserved by construction: GRNI reconciliation (net debit on the declared account must EQUAL the register total), append-only (row and TRUNCATE triggers), kind 2 refused, return gate in both directions, one transaction / one journal / one GRNI account per invoice, READ COMMITTED requirement, ascending write order and lock order, R6-3 gate with the lock taken before the check, fail-closed commit checks. Nothing was added, removed or reordered.
* Not verified: execution against PostgreSQL in the form of this file (rev 6 itself was never run; rev 5's cluster run does not transfer). The independent delta review and cluster run that the draft header demands before an exact-SQL presentation are STILL OPEN.

## 3. Schema dictionary mapping (3)

Dictionary file `CompanySchema.SupplierInvoiceClearing.cs` (entity `SupplierInvoiceClearing`), registered by adding `.Concat(SupplierInvoiceClearingMap)` in `CompanySchema.cs` (in the patch).

| Dictionary entry (CompanySchema.SupplierInvoiceClearing.*) | Physical name | Draft readable name |
|---|---|---|
| `Table` | `t_85678713` | `supplier_invoice_clearing` |
| `ClearingDocumentId` | `c_b887b717` | `clearing_document_id` |
| `Kind` | `c_a34f5194` | `kind` |
| `ClearingLineNo` | `c_88fe10b8` | `clearing_line_no` |
| `ReceiptDocumentId` | `c_8f49a99c` | `receipt_document_id` |
| `ReceiptLineNo` | `c_5279ebc9` | `receipt_line_no` |
| `Quantity` | `c_0683fdb5` | `quantity` |
| `GrniDebit` | `c_e9e9637c` | `grni_debit` |
| `TaxDebit` | `c_21c05e0c` | `tax_debit` |
| `TaxId` | `c_f884ea63` | `tax_id` |
| `IsFinalResidual` | `c_ae5e9815` | `is_final_residual` |
| `MinorUnits` | `c_fda13866` | `minor_units` |
| `JournalEntryId` | `c_3589d894` | `journal_entry_id` |
| `GrniAccountId` | `c_7514c757` | `grni_account_id` |
| `TxId` | `c_328b1035` | `tx_id` |
| `ContentHash` | `c_e44e3880` | `content_hash` |
| `Pk` | `k_2522f5fd` | `supplier_invoice_clearing_pk` |
| `UqReceiptLine` | `k_67179c06` | `supplier_invoice_clearing_uq_receipt_line` |
| `FkInvoiceLine` | `k_ac287509` | `supplier_invoice_clearing_fk_invoice_line` |
| `FkReceiptValuation` | `k_7937a80b` | `supplier_invoice_clearing_fk_receipt_valuation` |
| `FkJournal` | `k_18d263cb` | `supplier_invoice_clearing_fk_journal` |
| `FkGrniAccount` | `k_1f47edfe` | `supplier_invoice_clearing_fk_grni_account` |
| `CkValues` | `k_90ed4c3f` | `supplier_invoice_clearing_ck_values` |
| `IxReceiptLine` | `k_bbc407b2` | `supplier_invoice_clearing_ix_receipt_line` |
| `IxJournal` | `k_5ab8cb39` | `supplier_invoice_clearing_ix_journal` |
| `FnHash` | `f_3408c75e` | `supplier_invoice_clearing_hash` |
| `FnShare` | `f_05333962` | `supplier_invoice_clearing_share` |
| `FnGuard` | `f_ed49779d` | `supplier_invoice_clearing_guard` |
| `TrGuard` | `r_8f40c58b` | `supplier_invoice_clearing_tr_guard` |
| `FnAppendOnly` | `f_94543b16` | `supplier_invoice_clearing_append_only` |
| `TrNoChange` | `r_3aac1441` | `supplier_invoice_clearing_tr_no_change` |
| `TrNoTruncate` | `r_5ef2975a` | `supplier_invoice_clearing_tr_no_truncate` |
| `FnCheckRowData` | `f_ede7371c` | `supplier_invoice_clearing_check_row_data` |
| `FnCheckJournal` | `f_da1ac0dd` | `supplier_invoice_clearing_check_journal` |
| `FnCheck` | `f_febdcab0` | `supplier_invoice_clearing_check` |
| `FnCheckRow` | `f_c692d9e7` | `supplier_invoice_clearing_check_row` |
| `FnCheckDocument` | `f_5be0e535` | `supplier_invoice_clearing_check_document` |
| `TrDeferredRow` | `r_ad8cf910` | `supplier_invoice_clearing_ctr_row` |
| `TrDeferredDocument` | `r_b98bfc43` | `supplier_invoice_clearing_ctr_document` |
| `FnCheckLink` | `f_d96ed87a` | `supplier_invoice_clearing_check_link` |
| `TrDeferredLink` | `r_c9fa3318` | `supplier_invoice_clearing_ctr_link` |
| `FnJournalGuard` | `f_818c0b69` | `supplier_invoice_clearing_journal_guard` |
| `TrJournal` | `r_29f3e2bf` | `supplier_invoice_clearing_tr_journal` |
| `FnReturnLinkGuard` | `f_9e3ce928` | `supplier_invoice_clearing_return_link_guard` |
| `TrReturnLink` | `r_715b921a` | `supplier_invoice_clearing_tr_return_link` |

## 4. CI and test-registry changes (patch, owner decision; protected paths are named)

* NEW `tools/schema/company-0076-supplier-invoice-clearing-register.cjs` (protected: `tools/schema/**` is a generator path) and the generated `Migrations/0076_company_supplier_invoice_clearing_register.sql` (protected: migration).
* `.github/workflows/backend.yml`: ONE added step "Verify the company 0076 (supplier invoice clearing register, Phase 3.15 S6) generated schema is current" (`node tools/schema/company-0076-supplier-invoice-clearing-register.cjs --check`) after the 0075 step; registry bookkeeping under DP-02 (raise only): `"SupplierInvoiceClearingRegisterTests": 10, "SupplierInvoiceClearingRegisterCasesTests": 101, "SupplierInvoiceClearingGateDrillTests": 2` and the registry title total 3634 -> 3747 (113 facts counted from source discovery, NOT executed). No job, test or count removed or lowered. The registry line and total must be re-verified against actual discovery and execution before merge (113 is a source count, NOT executed).
* Pinned-count updates found by running the whole unit project against the patched tree (without them the migration breaks existing tests): unit `CompanySchemaTests` migration list (+76); `CompanyConfigurationUnitTests.ApprovedTables` (+ the register table); integration, the 16 pins of the previous migration (review H-1): 14 x `Assert.Equal(75L,` -> `76L` (BranchTests:79,127; ChartTests:65; CompanyConfigurationTests:99; CompanyProvisioningTests:83,269; CompanyRuntimeTests:257,292,349,373; CompanyRuntimeIsolationTests:186,611; FiscalTests:80; WarehouseTests:62), 2 x `Version is ... or 75` -> `or 75 or 76` (ExecutionIntegrityTests:650, PurchaseFoundationTests:500), plus the applied-migrations string in CompanyRuntimeIsolationTests (`0074, 0075` -> `0074, 0075, 0076`); no pinned 75/0075 occurrence remains (grep); the injected "extra" migration moves from 0076 to 0077 (CompanyProvisioningTests, CompanyRuntimeTests: `0076_extra.sql` -> `0077_extra.sql`, expected applied `[76]` -> `[77]`); `CommercialAccountingTestTables.Since0072` + the register table (drill placeholder). MigrationGuardPostCheckTests computes its extra number and needs no change. These integration edits are NOT RUN.
* Merge order note: this patch assumes 0076 is the next free number on the base (0001-0075 exist). Any other company migration merged first shifts every number above.

## 5. Runtime privileges (5)

* Register table: `SELECT, INSERT` only (line added to `CompanyRuntimePrivileges` in the patch). No UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER; PostgreSQL also refuses UPDATE/DELETE/TRUNCATE by trigger. No sequence, no function EXECUTE grant (functions keep the default PUBLIC execute, the 0066/0067 convention; not SECURITY DEFINER, no search_path; safe only while the runtime role has no CREATE and no TEMP, which `CompanyRuntimePrivileges` already reports as a violation).
* The guard takes row locks as the writing role: `FOR SHARE` on the commercial document, `FOR NO KEY UPDATE` on the receipt commercial line and on the journal entry. These need UPDATE on those tables, which the runtime role already holds (CommercialDocument SELECT/INSERT/UPDATE, CommercialDocumentLine SELECT/INSERT/UPDATE/DELETE, JournalEntry SELECT/INSERT/UPDATE). Reads: ReceiptValuation, PurchaseDocumentLine, DocumentLink, JournalLine, CompanyCurrency, Currency, Account: all SELECT-granted already. The DO block runs as the migration owner.
* No grant to any other role; the register is inert until the wiring slice (not part of this work) writes rows.

## 6. Test inventory

State legend: AUTHORED = source exists and compiles; RUN = executed here; NOT RUN = not executed yet (PostgreSQL: Cloud validation only); TO AUTHOR = not written. The fixture uses the real services (receipt, stock posting, supplier invoice with Kind 2 links, posted automatic journal); the valuation row is written directly with user triggers disabled (the test role is not superuser). Compile-checked in a throwaway patched copy (0 errors); no PostgreSQL test was executed.

### 6.1 Authored and run (unit level, no database)

`SupplierInvoiceClearingSchemaDerivationTests` (5): names derive from tokens and collide with nothing (45); additive shape (1 table, 12 functions, 5+3 triggers, no forbidden statement, DO block lock before check before CREATE TABLE); insert-guard lock order and kind-2 refusal before any lookup; every refusal message of the approved design present; runtime privilege SELECT, INSERT only. RUN in the patched throwaway copy: 5/5; full unit project there (with the final patch): 6133/6133.

### 6.2 Authored, compile-checked, RUN (delta-7, LOCAL EVIDENCE) (PostgreSQL; class SupplierInvoiceClearingRegisterTests, 11 facts)

S6_01 applies on an empty company and creates exactly the planned objects (C34 accepted half); S6_02 no SECURITY DEFINER / search_path; S6_03 trigger placement on the three existing tables; S6_C31 kind 2 refused (`return_kind_not_enabled`); S6_04 SERIALIZABLE refused, READ COMMITTED reaches the next check; S6_05 foreign tx id refused; S6_06 TRUNCATE refused; S6_C35 hash equals the independent computation and differs by kind and by GRNI account; S6_07 share function equals the exact half-away-from-zero rational share (13 vectors); S6_08 runtime role SELECT, INSERT only and no CREATE/TEMP.

### 6.3 The 77 revision 5 cases (all must be re-run on the candidate)

| No. | Case (revision 5 scratch suite) | Expected | Test (class SupplierInvoiceClearingRegisterTests unless stated) | State |
|---|---|---|---|---|
| 1 | happy path | valid flow accepted | `R5_01_happy_path` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 2 | one row of two | refused | `R5_02_one_row_of_two` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 3 | only the second row | refused | `R5_03_only_the_second_row` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 4 | descending receipt line order | refused | `R5_04_descending_receipt_line_order` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 5 | value one minor unit off | refused | `R5_05_value_one_minor_unit_off` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 6 | quantity differs | refused | `R5_06_quantity_differs` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 7 | no sealed purchase row | refused | `R5_07_no_sealed_purchase_row` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 8 | item differs | refused | `R5_08_item_differs` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 9 | no Kind 2 link | refused | `R5_09_no_kind_2_link` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 10 | Kind 1 link instead of Kind 2 | refused | `R5_10_kind_1_link_instead_of_kind_2` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 11 | journal with another event key | refused | `R5_11_journal_with_another_event_key` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 12 | journal with the old key form | refused | `R5_12_journal_with_the_old_key_form` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 13 | journal with another invoice's key | refused | `R5_13_journal_with_another_invoice_s_key` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 14 | manual journal | refused | `R5_14_manual_journal` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 15 | journal not posted | refused | `R5_15_journal_not_posted` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 16 | journal not in base currency | refused | `R5_16_journal_not_in_base_currency` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 17 | journal debit side short | refused | `R5_17_journal_debit_side_short` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 18 | journal credit side short | refused | `R5_18_journal_credit_side_short` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 19 | journal short by one cent | refused | `R5_19_journal_short_by_one_cent` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 20 | journal larger than the register | accepted (lower bound) | `R5_20_journal_larger_than_the_register` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 21 | approved invoice without rows | refused | `R5_21_approved_invoice_without_rows` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 22 | wrong txid | refused | S6_05 (bare row, no fixture: partial) | AUTHORED (partial), RUN (delta-7, LOCAL EVIDENCE) |
| 23 | wrong residual flag | refused | `R5_23_wrong_residual_flag` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 24 | SERIALIZABLE | refused | S6_04 (bare row, no fixture: partial) | AUTHORED (partial), RUN (delta-7, LOCAL EVIDENCE) |
| 25 | UPDATE of a register row | refused | `R5_25_update_of_a_register_row` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 26 | DELETE of a register row | refused | `R5_26_delete_of_a_register_row` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 27 | TRUNCATE of the register | refused | S6_06 | AUTHORED (partial), RUN (delta-7, LOCAL EVIDENCE) |
| 28 | cancel with rows refused by 0030 | refused | `R5_28_cancel_with_rows_refused_by_0030` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 29 | cancel with rows, 0030 guard disabled, refused by the register check | refused | `R5_29_cancel_with_rows_0030_guard_disabled_refused_by_the_register` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 30 | reversal entry of the register's journal | refused | `R5_30_reversal_entry_of_the_register_s_journal` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 31 | status change of the register's journal | refused | `R5_31_status_change_of_the_register_s_journal` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 32 | M-A: three linked lines with two rows | refused | `R5_32_m_a_three_linked_lines_with_two_rows` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 33 | M-A: three linked lines with three rows | accepted | `R5_33_m_a_three_linked_lines_with_three_rows` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 34 | M-A: top-up row in a later transaction | refused | `R5_34_m_a_top_up_row_in_a_later_transaction` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 35 | M-A: invoice line fed from two receipt lines with one row | refused | `R5_35_m_a_invoice_line_fed_from_two_receipt_lines_with_one_row` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 36 | M-A: Kind 1 link demands no row | accepted | `R5_36_m_a_kind_1_link_demands_no_row` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 37 | M-A: purchase-order link demands no row | accepted | `R5_37_m_a_purchase_order_link_demands_no_row` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 38 | M-C: second journal entry under the same key | refused by 0008 unique index | `R5_38_m_c_second_journal_entry_under_the_same_key` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 39 | L-B: 100.005 cleared as 100.01 | accepted | `R5_39_l_b_100_005_cleared_as_100_01` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 40 | L-B: 100.005 cleared as 100.00 | refused | `R5_40_l_b_100_005_cleared_as_100_00` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 41 | L-B: two invoices 50.00 + 50.01 | accepted | `R5_41_l_b_two_invoices_50_00_50_01` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 42 | L-B: two invoices 50.00 + 50.00 | refused | `R5_42_l_b_two_invoices_50_00_50_00` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 43 | L-B: CHECK backstop with the guard bypassed | refused | `R5_43_l_b_check_backstop_with_the_guard_bypassed` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 44 | 1 of 3 of 100.00 = 33.33 | accepted | `R5_44_1_of_3_of_100_00_33_33` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 45 | 1 of 3 of 100.00 = 33.34 | refused | `R5_45_1_of_3_of_100_00_33_34` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 46 | C1 series 3+2+2 of 7 (428571.43, 285714.29, residual 285714.28) | accepted | `R5_46_c1_series_3_2_2_of_7_428571_43_285714_29_residual_285714_28` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 47 | C1 series wrong final value | refused | `R5_47_c1_series_wrong_final_value` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 48 | cumulative over-quantity | refused | `R5_48_cumulative_over_quantity` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 49 | non-separate-mode invoice | refused | `R5_49_non_separate_mode_invoice` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 50 | M-D: late Kind 2 link | refused | `R5_50_m_d_late_kind_2_link` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 51 | M-D: late link with a later-transaction row | refused | `R5_51_m_d_late_link_with_a_later_transaction_row` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 52 | M-D: late link from another receipt | refused | `R5_52_m_d_late_link_from_another_receipt` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 53 | M-D: late link under SET CONSTRAINTS IMMEDIATE | refused | `R5_53_m_d_late_link_under_set_constraints_immediate` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 54 | M-D: late link into a rowless approved separate invoice | refused | `R5_54_m_d_late_link_into_a_rowless_approved_separate_invoice` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 55 | M-D: late Kind 1 link | accepted | `R5_55_m_d_late_kind_1_link` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 56 | M-D: late Kind 2 link from a purchase order | accepted | `R5_56_m_d_late_kind_2_link_from_a_purchase_order` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 57 | M-D: late Kind 2 link into a sales invoice | accepted | not authored | NOT AUTHORED: needs a sales-invoice target, no sales document type in the skeleton composition; DECISION NEEDED |
| 58 | M-D: late Kind 2 link into a combined-mode invoice | accepted | `R5_58_m_d_late_kind_2_link_into_a_combined_mode_invoice` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 59 | links after the rows | accepted | `R5_59_links_after_the_rows` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 60 | bulk insert of three links with three rows | accepted | `R5_60_bulk_insert_of_three_links_with_three_rows` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 61 | bulk insert of three links with two rows | refused | `R5_61_bulk_insert_of_three_links_with_two_rows` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 62 | no poisoning after a refused late link | accepted | `R5_62_no_poisoning_after_a_refused_late_link` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 63 | UPDATE of a link | refused | `R5_63_update_of_a_link` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 64 | DELETE of a link | refused | `R5_64_delete_of_a_link` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 65 | TRUNCATE of a link | refused (PostgreSQL foreign key rule) | `R5_65_truncate_of_a_link` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 66 | M-E: document trigger forced IMMEDIATE before the rows exist | refused | `R5_66_m_e_document_trigger_forced_immediate_before_the_rows_exist` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 67 | M-E: SET CONSTRAINTS ALL IMMEDIATE | refused | `R5_67_m_e_set_constraints_all_immediate` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 68 | M-E: row trigger IMMEDIATE with a short journal | refused | `R5_68_m_e_row_trigger_immediate_with_a_short_journal` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 69 | M-E: row trigger IMMEDIATE with a valid flow | accepted | `R5_69_m_e_row_trigger_immediate_with_a_valid_flow` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 70 | M-E: document trigger IMMEDIATE after valid rows | accepted | `R5_70_m_e_document_trigger_immediate_after_valid_rows` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 71 | M-E: row trigger IMMEDIATE with a link missing | refused | `R5_71_m_e_row_trigger_immediate_with_a_link_missing` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 72 | M-E: top-up row of a later transaction without a document write | refused by the guard | `R5_72_m_e_top_up_row_of_a_later_transaction_without_a_document_wri` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 73 | M-E: rows with no link and no document write | refused | `R5_73_m_e_rows_with_no_link_and_no_document_write` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 74 | M-E: row bound to another invoice's journal | refused | `R5_74_m_e_row_bound_to_another_invoice_s_journal` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 75 | M-E: row trigger alone, short journal, deferred | refused | `R5_75_m_e_row_trigger_alone_short_journal_deferred` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 76 | M-E: row trigger alone, short journal, IMMEDIATE | refused | `R5_76_m_e_row_trigger_alone_short_journal_immediate` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| 77 | M-E: row trigger alone, valid flow | accepted | `R5_77_m_e_row_trigger_alone_valid_flow` (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |

### 6.4 The 9 revision 5 mutants (each against the full 77-case suite; every one must flip at least one case on the candidate)

| Mutant | Change | Revision 5 result | Test | State |
|---|---|---|---|---|
| m1 | link check made a no-op | 5 flip | `m1_*` | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| m2 | guard's one-transaction check disabled | 3 flip | authored (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| m3 | deferred row trigger removed | 7 flip | authored (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| m4 | deferred document trigger removed | 4 flip | authored (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| m5 | journal coverage test removed | 6 flip | authored (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| m6 | link trigger WHEN changed to Kind 1 | 7 flip | authored (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| m7 | per-row link requirement removed | 4 flip | authored (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| m8 | journal side never run by the row trigger | 2 flip | authored (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| m9 | journal side run by the LOWEST row | 1 flips | authored (class SupplierInvoiceClearingRegisterCasesTests) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |

Revision 6 mutants required by the design record (authored as `m10_*` to `m16_*`, RUN on delta-7 as LOCAL EVIDENCE): m10 kind gate dropped (C31 flips); m11 return gate (a) dropped (C37 flips); m12 return gate (b) dropped (C38 flips); m13 GRNI equality removed (C32 flips); m14 GRNI total computed from debit instead of net (C32/C36 flip); m15 isolation check dropped from the return-link trigger (C39 REPEATABLE READ variant flips); m16 DO block without the lock (C40 flips).

### 6.5 New revision 6 scenarios C31-C40

| Id | Scenario | Test | State |
|---|---|---|---|
| C31 | kind 2 refused | S6_C31 | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| C32 | journal net on the declared account 1 minor unit short and 1 over refused, equal accepted, other accounts untouched | `C32_*` | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| C33 | two rows with different `grni_account_id` refused | `C33_*` | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| C34 | DO block aborts with an approved separate invoice, passes on an empty company | `SupplierInvoiceClearingGateDrillTests` (company migrated only to 0075; review M-1) + S6_01 | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| C35 | hash differs when kind or account differs | S6_C35 (function level) + `C35_*` (row-level) | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| C36 | account check with a tax line present | `C36_*` | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| C37 | clearing row on a receipt line with a Kind 3 link refused | `C37_*` | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| C38 | Kind 3 link from a receipt line with register rows refused | `C38_*` | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| C39 | concurrency: a Kind 3 link and a clearing row for one receipt line from two sessions never both commit; REPEATABLE READ link writer refused | `C39_*` | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |
| C40 | DO block waits for or excludes a concurrent approval | `C40_*` | AUTHORED, RUN (delta-7, LOCAL EVIDENCE) |

### 6.6 Patch-versus-draft equivalence (review N-1) and mutant count (N-3)

* N-1 fixed: the drill test C34 pass half asserts `75L` (company migrated only to 0075); the earlier global 75L -> 76L replacement had wrongly turned it into 76L.
* `verify-patch-test-equivalence.cjs` (read-only) proves that the two PostgreSQL classes in the patch are IDENTICAL to their `.cs.draft` sources minus the leading `//` banner (output: both IDENTICAL minus banner); the derivation unit test differs on purpose (embedded-loader `CandidateSql()`).
* Rebuilt in a patched throwaway copy after the fix: integration project 0 errors; full unit project 6133/6133. PostgreSQL: see the delta-7 LOCAL EVIDENCE run.
* N-3: m9 is a labelled documentation test and is NOT counted as a kill; 15 of the 16 mutants must flip (m1-m8, m10-m16); m9 must NOT flip.
* N-2: R5_57 stays the one missing case. The purchase skeleton composition registers only purchase document types and no sales type, so a sales invoice target cannot be approved there without a new composition (not invented here). The class of mutant that survives without it: a link trigger that also demands register rows for a NON-purchase (sales) target document; no rev6 mutant targets that scoping, and the other cases that exercise it (R5_58, a combined-mode purchase invoice, and R5_55/56) do not cover a sales target.

### 6.7 Line-by-line pinned-count table (review N-4; precedent commit 2082356a2, migration 71 -> 75)

Rule: a company built from the embedded set holds 76 journal rows (0001-0076); a company that also applied the injected extra holds 77 (extra number 0077; precedent: 0072 -> 0076 when the set grew). A failed or untouched company stays at 76.

| file:line | old | new | reason (precedent treatment) |
|---|---|---|---|
| BranchTests:79, 127 | 75L | 76L | journal count after migrating all embedded scripts (2082356a2: 71 -> 75) |
| BranchTests:105, 125 | list ending 75 | ending 76 | applied versions of a legacy company |
| ChartTests:65, CompanyConfigurationTests:99, FiscalTests:80, WarehouseTests:62 | 75L | 76L | same journal count |
| ChartTests:82, CompanyConfigurationTests:118, FiscalTests:96, CompanyRuntimeTests:272, ExecutionIntegrityTests:649, PurchaseFoundationTests (Applied list) | list ending 75 | ending 76 | applied-version lists |
| ExecutionIntegrityTests:650, PurchaseFoundationTests:500 | `... or 75` | `... or 75 or 76` | resolver script filter must include the new version |
| CompanyProvisioningTests:35 and CompanyRuntimeTests:18, 228 | `0076_extra.sql` | `0077_extra.sql` | the injected extra must stay the next number (2082356a2: 0072 -> 0076) |
| CompanyProvisioningTests:76 | applied list ending 75 | ending 76 | default provisioning applies 1-76 |
| CompanyProvisioningTests:83, 269 | 75L | 76L | default Provisioner without the extra: 76 rows |
| CompanyProvisioningTests:216 | `[76]` | `[77]` | retry applies only the extra, comment "migrations 1-76 already applied" (precedent [72] -> [76]) |
| CompanyRuntimeTests:257, 292, 349 | 75L | 76L | migrated legacy company, no extra |
| CompanyRuntimeTests:368 | `[76]` | `[77]` | extra applied once to the good company |
| CompanyRuntimeTests:372 | 76L (was wrong in the previous patch) | 77L | good company: 0001-0076 plus the extra 0077 (N-4; precedent 72 -> 76 for the same line) |
| CompanyRuntimeTests:373 | 75L | 76L | bad company: extra failed, 0001-0076 only (precedent 71 -> 75) |
| CompanyRuntimeIsolationTests:186, 611 | 75L | 76L | admin tool / migrate-companies on companies without the extra |
| CompanyRuntimeIsolationTests:586 | `... 0074, 0075` | `... 0074, 0075, 0076` | applied-migrations message text |
| MigrationAdminRefusalTests:121, CompanyBackupServiceTests:167, 370, MigrationGuardPostCheckTests (`Next`) | computed from the embedded set | unchanged | no literal; follows the set automatically |
| Drill classes pinned to an older max version (AccountingEventRecord, IssueLineRecord, Expiry, Tracking*, Stocktake, Revenue, Reversal drills; `<= 49..59`) | unchanged | unchanged | they migrate a company up to a fixed version; their placeholder tables come from `CommercialAccountingTestTables` (register table added to `Since0072`) |
| Drill SupplierInvoiceClearingGateDrillTests C34 | 75L | 75L | company migrated only to 0075 (N-1) |

Systematic pass done by listing every `MigrationJournalTable`, `Applied`, `AppliedMigrations`, `_extra`, `LoadEmbeddedCompany` and `7x`/`or 75` occurrence in the patched integration tests; only CompanyRuntimeTests:372 was wrong. Re-checked in the patched copy: `git apply --check` OK, integration build 0 errors, full unit project 6133/6133 (nice). PostgreSQL: see the delta-7 LOCAL EVIDENCE run.

### 6.8 First wrapper validation (LOCAL EVIDENCE, shard 1 of validation/s6-0076-delta4 @a145808b): 9 failures, all TEST/FIXTURE defects, none in the candidate SQL

529 of 538 passed. Classification and fix (SQL sha unchanged, 8effeff3...; re-run through the wrapper required):

| Case | Observed | Cause | Fix |
|---|---|---|---|
| R5_16 | FK violation on the journal entry table | tampered base currency `usd`; the currency catalog stores upper-case codes | tamper with `USD` |
| R5_30 | text "never reversed" not found; got `service:reversal_invalid` | the journal service maps any database refusal containing "revers" to `reversal_invalid` and hides the text | assert `service:reversal_invalid`; review M-1: plus a control that reverses an UNREGISTERED automatic journal successfully through the same service, so the refusal is not a general service refusal (the exact register text through raw SQL was not added) |
| R5_36 | Kind 1 link into the valued receipt refused (S5 guard: a valued receipt line takes no further fulfils link) | the ASSUME about the link guards was wrong | the Kind 1 link goes into a second, unvalued receipt (as R5_55) |
| R5_48 | `Conflict over_fulfilment` while building the second invoice | the document services refuse cumulative over-quantity before the register is reached (disabling the link row trigger does not help) | second invoice for the remaining 4, then the receipt line quantity is lowered to 8 by tampering; the register's own cap refuses (`quantity_exceeds_received`) |
| R5_59 | `link_exists` | `Two(...,lateSecond)` already creates the first link at approval | both invoice lines built without sources; both links written late after the rows |
| C38 | `Conflict invariant_violation` instead of the register text | the approval service maps the database refusal and hides the text | assert `invariant_violation` for the service path (control: C37 approves the same return document without rows) and the exact text `return_recorded_kind_not_enabled` through raw SQL |
| C39 variant | `invariant_violation` instead of the READ COMMITTED text | the link service (and the 0039 guard) refuse a non-READ COMMITTED writer before the register trigger | raw SQL Kind 3 insert at REPEATABLE READ with only the register's return-link trigger armed (`RawReturnLink`) |
| m15 | `invariant_violation` with the check removed | same cause as the C39 variant | same raw helper; with the isolation check removed it must commit |
| m7 | mutant text identical to the original | `Drop(NeedLink)` matched the RAISE text exactly, but the real text is longer ("... (receipt line to invoice line, same quantity)") | `Drop` now matches the message as a prefix (regex) |

Rebuilt in a patched throwaway copy: integration project 0 errors; equivalence verifier IDENTICAL. PostgreSQL NOT RUN by this agent (a clean full eight-shard run on the delta-7 bytes exists as LOCAL EVIDENCE).

### 6.9 Second wrapper validation (LOCAL EVIDENCE, validation/s6-0076-delta6 @e5455b3f): shard 1 538/538; one existing test broken by the migration

* `ReceiptValuationTests.T5_regression_of_round_one` (`TRUNCATE {RV.Table}`, asserts "append-only"): migration 0076 adds a foreign key from the register to the receipt valuation table (`k_7937a80b`), the first incoming foreign key of that table, so PostgreSQL refuses a plain TRUNCATE with "cannot truncate a table referenced in a foreign key constraint" before any trigger runs. NOT a SQL defect (the foreign key is part of the approved design).
* Fix (test only, in the patch): `TRUNCATE ... CASCADE` now asserts the table's OWN text "receipt valuation rows are append-only" (the explicit relation's BEFORE TRUNCATE trigger fires first; the register's trigger text is "supplier_invoice_clearing is append-only", so the assertion fails if the valuation table's trigger is removed), and the plain TRUNCATE is additionally asserted to stay refused by the foreign key.
* Search of all integration tests for the same class: the three other TRUNCATEs on the valuation table are run as the runtime role (permission denied first, unaffected). The other tables referenced by 0076 (commercial document line, journal entry, account) already had incoming foreign keys, so their existing TRUNCATE tests are unchanged by 0076. The generic `TRUNCATE {t}`/`{table}` loops in other files do not include the valuation table or the register. Shard 8 was not run: NOT VERIFIED beyond this source search.

## 7. Open risks and items needing a decision

1. Candidate SQL executed only as LOCAL EVIDENCE on the delta-7 bytes (clean full eight-shard run); delta-8 needs a re-run. All 113 PostgreSQL facts (10 + 101 + 2) are authored and compile (integration project builds with 0 errors in the patched throwaway copy) and ran clean as LOCAL EVIDENCE on delta-7; delta-8 needs a re-run through `cloud-validate.sh` after the owner authorizes the exact SHA-256. The registry total 3747 assumes the branch registry sums to 3634 and counts source facts only.
2. R5_57 (late Kind 2 link into a sales invoice) is NOT authored (section 6.6, N-2): the skeleton composition has no sales document type. DECISION NEEDED: extend the fixture or accept 76 of 77.
3. m9 does not flip under rev6 (the GRNI equality masks it); kept as a labelled documentation test, not counted as a kill (15 of 16 must flip).
4. Assumptions unverified until run: cases 17/18 distinguishing debit-side and credit-side shortfall by tampering posted journal lines (no CHECK refuses it); the 0030/0067/0045 guards accept the fixture's links; C39/m15 REPEATABLE READ variant assumes no snapshot is taken before `SET TRANSACTION`; case 29 assumes no other cancel guard refuses first; case 30 service-versus-database message; the valuation row is written directly with user triggers disabled.
5. Review L-1 (header sentence "approved" claim inside the hashed SQL) belongs to the lead; the SQL bytes are unchanged here (sha 8effeff3...). (Superseded by the header cleanup section at the end of this file: the sentence "not authorized until..." was removed from the hashed file.)
6. Review L-2 done: `CandidateSql()` reads the embedded migration first once installed (then `HASM_S6_CANDIDATE_SQL`, then the docs file); patch comments say "exact SQL to be authorized by the owner", never "owner-authorized".
7. Rev 6 findings carried unchanged from the draft: tax_debit is not re-derived (E-2), kind 2 and returns stay blocked, foreign currency refused, wiring obligation for lock order remains an application duty.
8. Numbering: 0076 only if no other company migration merges first.

## Header cleanup (OWNER-2026-12-15-L3-HEADER-CLEANUP, 2026-12-15; comment-only)
The leading comment lines 3 and 4 of the candidate SQL (and the same text in the generator template, the generator's JS header and the patch) lost the status text ("FINAL-CANDIDATE", "NOT AUTHORIZED until ...", "execution evidence is recorded outside this file"): status lives in documents, never in the SQL. The SQL statements are byte-identical (comment lines stripped). New hashes (old -> new): patch `13702109ccc2bec63ac48214922cb500f72d3f4a592ae2c66d45cd57e7ae5910` -> `985cde8c...` (see the r6 package for the full values), SQL `bb43eaf38fade7693d3c10bf56650dcc98285158491aadf22c6bf0e6c85daaa5` -> `3e079def...`, generator `a6f16463...` -> `515a425a...`; dictionary unchanged. The delta-8 byte-diff review record covers the old bytes and must be repeated for the new bytes (comment-only diff). Authorization remains PENDING.
