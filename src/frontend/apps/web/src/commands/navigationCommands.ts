import type { CommandDefinition } from "./types";

/**
 * Navigation commands for the other screens of the sidebar (Revision 5 slice R5-3c, D-430): each is a plain `navigate` command over an EXISTING route, so the Command Palette finds every screen
 * the user may open by name. The access rule is copied from the route table in App.tsx and the label is the sidebar's own label (the parity tests in `pilot.test.ts` read both and fail on drift),
 * so no new catalog text is needed. The Go MENU is unchanged: it keeps its own five destinations (`GoMenu.tsx`); these commands only add palette search entries. Imports is absent on purpose
 * (File > Import already opens it), and the dev previews are never registered. No effect other than navigation, so nothing here can save, post or change a document.
 */
export const NAVIGATION_COMMANDS: readonly CommandDefinition[] = [
  { id: "go.details", menu: "go", order: 60, labelKey: "nav.details", access: { anyOf: ["company.profile.view", "company.settings.view"] }, effect: { type: "navigate", path: "/company/details" } },
  { id: "go.currencies", menu: "go", order: 70, labelKey: "nav.currencies", access: { permission: "company.currencies.view" }, effect: { type: "navigate", path: "/company/currencies" } },
  { id: "go.branches", menu: "go", order: 80, labelKey: "nav.branches", access: { anyScope: "company.branches.view" }, effect: { type: "navigate", path: "/company/branches" } },
  { id: "go.warehouses", menu: "go", order: 90, labelKey: "nav.warehouse_mgmt", access: { anyScope: "company.warehouses.view" }, effect: { type: "navigate", path: "/company/warehouses" } },
  { id: "go.cash-accounts", menu: "go", order: 100, labelKey: "nav.cash_accounts", access: { anyScope: "company.cashaccounts.view" }, effect: { type: "navigate", path: "/company/cash-accounts" } },
  { id: "go.fiscal-years", menu: "go", order: 110, labelKey: "nav.fiscal", access: { permission: "company.fiscalyears.view" }, effect: { type: "navigate", path: "/company/fiscal-years" } },
  { id: "go.numbering", menu: "go", order: 120, labelKey: "nav.numbering", access: { permission: "company.numbering.view" }, effect: { type: "navigate", path: "/company/numbering" } },
  { id: "go.exchange-rates", menu: "go", order: 130, labelKey: "nav.exchange_rates", access: { permission: "company.exchangerates.view" }, effect: { type: "navigate", path: "/company/exchange-rates" } },
  { id: "go.cost-centers", menu: "go", order: 140, labelKey: "nav.cost_centers", access: { permission: "company.costcenters.view" }, effect: { type: "navigate", path: "/company/cost-centers" } },
  { id: "go.cost-center-policies", menu: "go", order: 150, labelKey: "nav.cost_center_policies", access: { permission: "company.costcenterpolicies.view" }, effect: { type: "navigate", path: "/company/cost-center-policies" } },
  { id: "go.party-roles", menu: "go", order: 160, labelKey: "nav.party_roles", access: { anyOf: ["company.partyroles.view", "company.salesreps.view"] }, effect: { type: "navigate", path: "/company/party-roles" } },
  { id: "go.taxes", menu: "go", order: 170, labelKey: "nav.taxes", access: { permission: "company.tax.view" }, effect: { type: "navigate", path: "/company/taxes" } },
  { id: "go.pricing", menu: "go", order: 180, labelKey: "nav.pricing", access: { permission: "company.pricing.view" }, effect: { type: "navigate", path: "/company/pricing" } },
  { id: "go.attachment-retention", menu: "go", order: 190, labelKey: "nav.attachment_retention", access: { permission: "company.attachmentretention.view" }, effect: { type: "navigate", path: "/company/attachment-retention" } },
  { id: "go.fiscal-closing", menu: "go", order: 200, labelKey: "nav.fiscal_closing", access: { permission: "company.fiscalclosing.view" }, effect: { type: "navigate", path: "/company/fiscal-closing" } },
  { id: "go.approval-policies", menu: "go", order: 210, labelKey: "nav.approval_policies", access: { permission: "company.approvalpolicies.view" }, effect: { type: "navigate", path: "/company/approval-policies" } },
  { id: "go.flow-mode", menu: "go", order: 220, labelKey: "nav.flow_mode", access: { permission: "company.flowmode.view" }, effect: { type: "navigate", path: "/company/flow-mode" } },
  { id: "go.mfa-policy", menu: "go", order: 230, labelKey: "nav.mfa_policy", access: { permission: "access.mfapolicy.view" }, effect: { type: "navigate", path: "/company/mfa-policy" } },
  { id: "go.parties", menu: "go", order: 240, labelKey: "nav.parties", access: { permission: "company.parties.view" }, effect: { type: "navigate", path: "/company/parties" } },
  { id: "go.history", menu: "go", order: 250, labelKey: "nav.history", access: { permission: "company.config.view" }, effect: { type: "navigate", path: "/company/history" } },
  { id: "go.party-proposals", menu: "go", order: 260, labelKey: "nav.party_approvals", access: { centralAdmin: true }, effect: { type: "navigate", path: "/admin/party-proposals" } },
  { id: "go.cash-vouchers", menu: "go", order: 270, labelKey: "nav.cash_vouchers", access: { anyScope: "company.cashvouchers.view" }, effect: { type: "navigate", path: "/accounting/cash-vouchers" } },
  { id: "go.cash-movement", menu: "go", order: 280, labelKey: "nav.cash_movement", access: { anyScope: "company.cashaccounts.view" }, effect: { type: "navigate", path: "/accounting/cash-movement" } },
  { id: "go.cash-transfers", menu: "go", order: 290, labelKey: "nav.cash_transfers", access: { anyScope: "company.cashtransfers.view" }, effect: { type: "navigate", path: "/accounting/cash-transfers" } },
  { id: "go.cheques", menu: "go", order: 292, labelKey: "nav.cheques", access: { anyScope: "company.cheques.view" }, effect: { type: "navigate", path: "/accounting/cheques" } },
  { id: "go.receivables", menu: "go", order: 294, labelKey: "nav.receivables", access: { anyScope: "company.receivables.view" }, effect: { type: "navigate", path: "/accounting/receivables" } },
  { id: "go.report-center", menu: "go", order: 300, labelKey: "nav.report_center", access: { anyScope: "company.ledgerreports.view" }, effect: { type: "navigate", path: "/accounting/report-center" } },
  { id: "go.statements", menu: "go", order: 310, labelKey: "nav.statements", access: { anyScope: "company.financialstatements.view" }, effect: { type: "navigate", path: "/accounting/statements" } },
  { id: "go.statement-mapping", menu: "go", order: 320, labelKey: "nav.statement_mapping", access: { permission: "company.statementmapping.view" }, effect: { type: "navigate", path: "/accounting/statement-mapping" } },
  { id: "go.groups", menu: "go", order: 330, labelKey: "nav.inventory_groups", access: { anyOf: ["company.itemgroups.view", "company.items.view"] }, effect: { type: "navigate", path: "/inventory/groups" } },
  { id: "go.units", menu: "go", order: 340, labelKey: "nav.inventory_units", access: { anyOf: ["company.units.view", "company.items.view"] }, effect: { type: "navigate", path: "/inventory/units" } },
  { id: "go.accounting", menu: "go", order: 350, labelKey: "nav.inventory_accounting", access: { permission: "company.inventoryaccounting.view" }, effect: { type: "navigate", path: "/inventory/accounting" } },
  { id: "go.stock-documents", menu: "go", order: 360, labelKey: "nav.stock_documents", access: { anyScope: "company.stockdocs.view" }, effect: { type: "navigate", path: "/inventory/stock-documents" } },
  { id: "go.stock-balances", menu: "go", order: 370, labelKey: "nav.stock_balances", access: { anyScope: "company.stockbalance.view" }, effect: { type: "navigate", path: "/inventory/stock-balances" } },
  { id: "go.stocktakes", menu: "go", order: 380, labelKey: "nav.stocktakes", access: { anyScope: "company.stocktake.view" }, effect: { type: "navigate", path: "/inventory/stocktakes" } },
  { id: "go.negative-stock", menu: "go", order: 390, labelKey: "nav.negative_stock", access: { anyScope: "company.stockdocs.view" }, effect: { type: "navigate", path: "/inventory/negative-stock" } },
  { id: "go.documents", menu: "go", order: 400, labelKey: "nav.commercial_documents", access: { anyScope: "company.commercialdocs.view" }, effect: { type: "navigate", path: "/commercial/documents" } },
];
