# Operational preset matrix (complete least-privilege proposal, 2026-12-18)

Status: PROPOSAL for the owner's exact-artifact authorization (D-677 L-1, D-254, Q-ADM-001). Supersedes the partial Part B of `PRESET-MATRIX.md` for the codes below; Part A of that file is unchanged. Nothing here is granted, seeded or activated.

Basis: the live catalogue of `feature/batch-1-2-cloud` (TAIL candidate cd7c4859 included): 245 permissions, 79 held by no preset (80 before system 0049 gives `company.migration.analyze` to `migration-analyst`). This matrix places 74 of the 79 in 32 presets; five codes stay in no preset (section "Codes kept in NO preset").

Rules applied (binding conditions of Q-ADM-001 and D-254): least privilege; ONE scope kind per preset (Branch, Warehouse or Company: the assignment's own scope then bounds every code of the role); preparer and approver codes never in the same preset; Company Administrator is NOT widened (every code stays in its exclusion list); nobody is granted a preset by the migration (assignment is offline, approval-routed when privileged, two identity administrators); a preset never activates a feature: D-214 posting gates, the closed cheque-write gate, the 501 stores, the scheduler and reopen switches stay as they are.

## Matrix

| Preset (proposed key) | Scope | Privileged (MFA) | Codes (all `company.` prefixed, all currently in no preset) | Existing view codes it needs (held through a companion assignment; not new) |
|---|---|---|---|---|
| `cashier` | Branch | yes | `cashvouchers.create`, `cashvouchers.update`, `cashvouchers.submit`, `cashvouchers.cancel`, `cashtransfers.create`, `cashtransfers.update`, `cashtransfers.submit`, `cashtransfers.cancel` | company.cashvouchers.view, company.cashtransfers.view, company.cashaccounts.view |
| `cheque-clerk` | Branch | no | `cheques.view`, `cheques.register` | company.cashaccounts.view, company.parties.view |
| `sales-clerk` | Branch | yes | `sales.view`, `sales.update`, `commercialdocs.flow` | company.commercialdocs.view, company.parties.view, company.items.view, company.pricing.view |
| `purchasing-clerk` | Branch | yes | `purchasing.view`, `purchasing.update` | company.commercialdocs.view, company.parties.view, company.items.view |
| `purchase-pricing-manager` | Branch | yes | `purchasing.pricing.update` | company.commercialdocs.view, company.pricing.view |
| `receivables-clerk` | Branch | no | `receivables.view`, `allocations.view`, `allocations.allocate`, `allocations.unallocate.request`, `documentreports.export` | company.commercialdocs.view, company.parties.view |
| `allocation-approver` | Branch | yes | `allocations.view`, `allocations.unallocate.approve` | company.commercialdocs.view |
| `stock-balance-exporter` | Warehouse | no | `stockbalance.export` | company.stockbalance.view (D-339: export is its own, explicitly assigned permission) |
| `storekeeper` | Warehouse | no | `reservations.view`, `reservations.create`, `reservations.release` | company.stockbalance.view, company.stockdocs.view, company.warehouses.view, company.items.view |
| `compensation-planner` | Warehouse | yes | `compensationplans.create`, `compensationplans.execute` | company.stockdocs.view |
| `compensation-approver` | Warehouse | yes | `compensationplans.approve` | company.stockdocs.view |
| `inventory-controller` | Company | yes | `stocktracking.view`, `stocktracking.configure`, `stocktracking.export`, `stockreassignment.view`, `stockreassignment.create`, `stockreassignment.submit` | company.items.view, company.inventorysettings.view |
| `stock-reassignment-approver` | Company | yes | `stockreassignment.view`, `stockreassignment.approve` | company.items.view |
| `purchase-mapping-configurer` | Company | yes | `purchasemappings.view`, `purchasemappings.configure` | company.accounts.view |
| `purchase-mapping-approver` | Company | yes | `purchasemappings.view`, `purchasemappings.approve` | company.accounts.view |
| `fx-accountant` | Company | no | `fxrevaluation.request` | company.exchangerates.view, company.currencies.view |
| `fx-approver` | Company | yes | `fxrevaluation.approve`, `exchangerates.closing.approve` | company.exchangerates.view |
| `reconciliation-preparer` | Company | yes | `reconciliation.view`, `reconciliation.import`, `reconciliation.match`, `reconciliation.export` | company.cashaccounts.view |
| `reconciliation-reviewer` | Company | yes | `reconciliation.view`, `reconciliation.review`, `reconciliation.acknowledge` | company.cashaccounts.view |
| `print-designer` | Company | no | `printtemplates.design` | none |
| `print-publisher` | Company | yes | `printtemplates.publish`, `printtemplates.retire` | none |
| `print-operator` | Company | no | `printtemplates.print` | the view code of each printed document family |
| `numbering-exporter` | Company | no | `numbering.export` | company.numbering.view |
| `report-designer` | Company | yes | `reportdesigner.design`, `reportdesigner.run`, `reportdesigner.share` | the base report view/export codes of each report it runs (not bundled, LW-M6) |
| `recurring-operator` | Company | yes | `recurring.view`, `recurring.create`, `recurring.update`, `recurring.retry`, `recurring.skip` | none |
| `migration-operator` | Company | yes | `migration.prepare`, `migration.apply`, `migration.profile.request` | none |
| `migration-approver` | Company | yes | `migration.approve`, `migration.accept`, `migration.profile.approve` | none |
| `commercial-accounting-configurer` | Company | yes | `commercialaccounting.view`, `commercialaccounting.configure` | company.accounts.view |
| `commercial-accounting-approver` | Company | yes | `commercialaccounting.view`, `commercialaccounting.approve` | company.accounts.view |
| `flow-mode-configurer` | Company | yes | `flowmode.view`, `flowmode.configure` | none |
| `flow-mode-approver` | Company | yes | `flowmode.view`, `flowmode.approve` | none |
| `attachment-quota-administrator` | Company | yes | `attachmentquota.configure` | none |

## Separation-of-duties pairs (no person should hold both; the grant tool and PostgreSQL already refuse self-approval where a document has a creator)

- `cashier` / `cash-approver (existing)`
- `purchasing-clerk` / `purchase-pricing-manager`
- `receivables-clerk` / `allocation-approver`
- `compensation-planner` / `compensation-approver`
- `inventory-controller` / `stock-reassignment-approver`
- `purchase-mapping-configurer` / `purchase-mapping-approver`
- `fx-accountant` / `fx-approver`
- holders of `company.exchangerates.create` / `fx-approver` (`exchangerates.closing.approve`)
- `reconciliation-preparer` / `reconciliation-reviewer`
- `print-designer` / `print-publisher`
- `migration-operator` / `migration-approver`
- `commercial-accounting-configurer` / `commercial-accounting-approver`
- `flow-mode-configurer` / `flow-mode-approver`

## Artifacts this needs (protected; Claude Local does NOT author them, CLAUDE.md: Cloud drafts migrations and generators)

1. `PresetRoles` ids (series `5c1b0f6e-0000-4a00-8000-0000000000NN`, next free after `0e` of system 0049; `09` stays reserved) and definitions in `PermissionCatalog.cs`; the Company-Administrator exclusion lists unchanged in content.
2. One system migration (next free number after 0049) with generator `tools/schema/system-00NN-operational-presets.cjs --check`, the MigrationGuard `ApprovedTriggerSwitches` entry bound to its checksum, the `backend.yml` generator-check step.
3. Offline grant path: `grant-<preset>`/`revoke-<preset>` in `Hasm.Admin` (or one generic `grant-preset --key`), `ApprovalRouting` (Routed for every privileged preset, `Ok` for `cheque-clerk`, `receivables-clerk`, `storekeeper`, `print-designer`, `print-operator`), `UpdateOpenMarkerGuard`, `PrivilegeRoutingTests`.
4. Tests: preset parity, Company-Administrator-equals-seed, catalogue pins, privileged classification per preset, scope-kind uniformity per preset, PostgreSQL seed test.
5. AR/EN role labels.

## Codes kept in NO preset until their independent approval exists (review P18-T2 M1/M2; D-677 (s2) "sensitive actions keep independent approval", (s4) FX duties separated, OQ-C5-4)

| Code | Why it stays in no preset | Prerequisite before a preset may hold it |
|---|---|---|
| `company.backdatedposting.override` | any grant is its own request (A10) | its own owner request |
| `company.fxclassification.configure` | privileged FX classification with no checker; D-677 (s4) requires a distinct classification-approval permission, dedicated FX read permissions and a spot/estimated-rate confirmation permission, none of which exists in the catalogue | the (s4) catalogue codes and their maker-checker store (FX candidate migration) |
| `company.cheques.transition` | a financial cheque transition (money effect) has no approve code; OQ-C5-4 puts financial transitions in the existing approval framework | an approval step for financial cheque transitions (Q-CASH-007), with the closed cheque-write gate still governing |
| `company.stockexpiry.correct` | an inventory correction without an independent approval | an approval code or approval plan for expiry corrections |
| `company.commercialaccounting.recreate` | re-creates commercial accounting output without an independent approval | an approval code or approval plan for recreation |

This matrix therefore places 74 of the 79 codes in 32 presets; 5 stay in no preset as listed (all fail closed: nobody holds them).

## Assignment scope rule (review P18-T2 L1)

Each preset is assigned ONLY at its own scope kind (a Branch preset to a branch, a Warehouse preset to a warehouse, a Company preset company-wide). A company-wide assignment of a Branch or Warehouse preset would cover every branch or warehouse, so the grant path for these presets must refuse any other scope kind; no preset is proposed for company-wide assignment unless its scope kind is Company.

## Open points (recorded, fail-closed)

- Whether a preset may hold view codes of another scope kind; until decided, the view prerequisites stay outside the preset (companion assignment).
- `cashier` holds the privileged `update` codes (editing a draft is privileged only because it is unclassified and D-096 fails closed, `PrivilegedAccess.cs:59-61`); a lead or owner classification of draft edits as ordinary would make `cashier` an ordinary role.
- `compensation-planner` executes an approved plan it created (execute after independent approval); the alternative puts `execute` with the approver.

