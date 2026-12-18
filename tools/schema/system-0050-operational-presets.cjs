#!/usr/bin/env node
// Deterministic generator for SYSTEM migration 0050, the operational preset roles (D-677 L-1, D-254 Option A, Q-ADM-001; docs/strategy/c0/OPERATIONAL-PRESET-MATRIX-2026-12-18.md): 32 least-privilege roles covering 74 of the 79
// permissions that no preset held. Five codes are deliberately in NO preset (reviewed matrix @ 06ff735b, P18-T2 M1/M2): backdatedposting.override, fxclassification.configure, cheques.transition, stockexpiry.correct, commercialaccounting.recreate.
// Pattern: tools/schema/system-0049-migration-analyst-preset.cjs and system-0046-cash-approver-preset.cjs. SINGLE SOURCE of the migration bytes: the SQL template below plus the PRESETS table. The migration creates NO new physical names
// (role rows and role-permission rows in the existing role tables), so names are the existing dictionary entries of SystemSchema.cs, written [[Entity.Name]] and resolved here; no C# dictionary file is generated.
// Usage:  node system-0050-operational-presets.cjs --write | --check | --print   (--print writes the bytes to stdout)
const fs = require("fs");
const path = require("path");

const MIGRATION_FILE = "0050_operational_presets.sql";
// Role ids: series 5c1b0f6e-0000-4a00-8000-0000000000NN; 01-08 presets, 09 reserved, 0a/0b cash accounts, 0c short-close, 0d cash approver, 0e migration analyst (system 0049); 0f..2f are this migration (32 roles; 11 was the pre-review cheque-controller, removed by the reviewed matrix and never to be reused); 30 is the next free id.
const PRESETS = [
  { id: "5c1b0f6e-0000-4a00-8000-00000000000f", key: "cashier", name: "Cashier", codes: ["company.cashtransfers.cancel", "company.cashtransfers.create", "company.cashtransfers.submit", "company.cashtransfers.update", "company.cashvouchers.cancel", "company.cashvouchers.create", "company.cashvouchers.submit", "company.cashvouchers.update"] },
  { id: "5c1b0f6e-0000-4a00-8000-000000000010", key: "cheque-clerk", name: "Cheque Clerk", codes: ["company.cheques.register", "company.cheques.view"] },
  { id: "5c1b0f6e-0000-4a00-8000-000000000012", key: "sales-clerk", name: "Sales Clerk", codes: ["company.commercialdocs.flow", "company.sales.update", "company.sales.view"] },
  { id: "5c1b0f6e-0000-4a00-8000-000000000013", key: "purchasing-clerk", name: "Purchasing Clerk", codes: ["company.purchasing.update", "company.purchasing.view"] },
  { id: "5c1b0f6e-0000-4a00-8000-000000000014", key: "purchase-pricing-manager", name: "Purchase Pricing Manager", codes: ["company.purchasing.pricing.update"] },
  { id: "5c1b0f6e-0000-4a00-8000-000000000015", key: "receivables-clerk", name: "Receivables Clerk", codes: ["company.allocations.allocate", "company.allocations.unallocate.request", "company.allocations.view", "company.documentreports.export", "company.receivables.view"] },
  { id: "5c1b0f6e-0000-4a00-8000-000000000016", key: "allocation-approver", name: "Allocation Approver", codes: ["company.allocations.unallocate.approve", "company.allocations.view"] },
  { id: "5c1b0f6e-0000-4a00-8000-000000000017", key: "storekeeper", name: "Storekeeper", codes: ["company.reservations.create", "company.reservations.release", "company.reservations.view"] },
  { id: "5c1b0f6e-0000-4a00-8000-000000000018", key: "compensation-planner", name: "Compensation Planner", codes: ["company.compensationplans.create", "company.compensationplans.execute"] },
  { id: "5c1b0f6e-0000-4a00-8000-000000000019", key: "compensation-approver", name: "Compensation Approver", codes: ["company.compensationplans.approve"] },
  { id: "5c1b0f6e-0000-4a00-8000-00000000001a", key: "inventory-controller", name: "Inventory Controller", codes: ["company.stockreassignment.create", "company.stockreassignment.submit", "company.stockreassignment.view", "company.stocktracking.configure", "company.stocktracking.export", "company.stocktracking.view"] },
  { id: "5c1b0f6e-0000-4a00-8000-00000000001b", key: "stock-reassignment-approver", name: "Stock Reassignment Approver", codes: ["company.stockreassignment.approve", "company.stockreassignment.view"] },
  { id: "5c1b0f6e-0000-4a00-8000-00000000001c", key: "purchase-mapping-configurer", name: "Purchase Mapping Configurer", codes: ["company.purchasemappings.configure", "company.purchasemappings.view"] },
  { id: "5c1b0f6e-0000-4a00-8000-00000000001d", key: "purchase-mapping-approver", name: "Purchase Mapping Approver", codes: ["company.purchasemappings.approve", "company.purchasemappings.view"] },
  { id: "5c1b0f6e-0000-4a00-8000-00000000001e", key: "fx-accountant", name: "FX Accountant", codes: ["company.fxrevaluation.request"] },
  { id: "5c1b0f6e-0000-4a00-8000-00000000001f", key: "fx-approver", name: "FX Approver", codes: ["company.exchangerates.closing.approve", "company.fxrevaluation.approve"] },
  { id: "5c1b0f6e-0000-4a00-8000-000000000020", key: "reconciliation-preparer", name: "Reconciliation Preparer", codes: ["company.reconciliation.export", "company.reconciliation.import", "company.reconciliation.match", "company.reconciliation.view"] },
  { id: "5c1b0f6e-0000-4a00-8000-000000000021", key: "reconciliation-reviewer", name: "Reconciliation Reviewer", codes: ["company.reconciliation.acknowledge", "company.reconciliation.review", "company.reconciliation.view"] },
  { id: "5c1b0f6e-0000-4a00-8000-000000000022", key: "print-designer", name: "Print Designer", codes: ["company.printtemplates.design"] },
  { id: "5c1b0f6e-0000-4a00-8000-000000000023", key: "print-publisher", name: "Print Publisher", codes: ["company.printtemplates.publish", "company.printtemplates.retire"] },
  { id: "5c1b0f6e-0000-4a00-8000-000000000024", key: "print-operator", name: "Print Operator", codes: ["company.printtemplates.print"] },
  { id: "5c1b0f6e-0000-4a00-8000-000000000025", key: "report-designer", name: "Report Designer", codes: ["company.reportdesigner.design", "company.reportdesigner.run", "company.reportdesigner.share"] },
  { id: "5c1b0f6e-0000-4a00-8000-000000000026", key: "recurring-operator", name: "Recurring Operator", codes: ["company.recurring.create", "company.recurring.retry", "company.recurring.skip", "company.recurring.update", "company.recurring.view"] },
  { id: "5c1b0f6e-0000-4a00-8000-000000000027", key: "migration-operator", name: "Migration Operator", codes: ["company.migration.apply", "company.migration.prepare", "company.migration.profile.request"] },
  { id: "5c1b0f6e-0000-4a00-8000-000000000028", key: "migration-approver", name: "Migration Approver", codes: ["company.migration.accept", "company.migration.approve", "company.migration.profile.approve"] },
  { id: "5c1b0f6e-0000-4a00-8000-000000000029", key: "commercial-accounting-configurer", name: "Commercial Accounting Configurer", codes: ["company.commercialaccounting.configure", "company.commercialaccounting.view"] },
  { id: "5c1b0f6e-0000-4a00-8000-00000000002a", key: "commercial-accounting-approver", name: "Commercial Accounting Approver", codes: ["company.commercialaccounting.approve", "company.commercialaccounting.view"] },
  { id: "5c1b0f6e-0000-4a00-8000-00000000002b", key: "flow-mode-configurer", name: "Flow Mode Configurer", codes: ["company.flowmode.configure", "company.flowmode.view"] },
  { id: "5c1b0f6e-0000-4a00-8000-00000000002c", key: "flow-mode-approver", name: "Flow Mode Approver", codes: ["company.flowmode.approve", "company.flowmode.view"] },
  { id: "5c1b0f6e-0000-4a00-8000-00000000002d", key: "attachment-quota-administrator", name: "Attachment Quota Administrator", codes: ["company.attachmentquota.configure"] },
  { id: "5c1b0f6e-0000-4a00-8000-00000000002e", key: "stock-balance-exporter", name: "Stock Balance Exporter", codes: ["company.stockbalance.export"] },
  { id: "5c1b0f6e-0000-4a00-8000-00000000002f", key: "numbering-exporter", name: "Numbering Exporter", codes: ["company.numbering.export"] },
];
let root = __dirname;
while (!fs.existsSync(path.join(root, "src", "backend")) && path.dirname(root) !== root) root = path.dirname(root);
const infra = path.join(root, "src", "backend", "Hasm.Infrastructure");
const outSql = path.join(infra, "SystemDatabase", "Migrations", MIGRATION_FILE);

const text = fs.readFileSync(path.join(infra, "SystemDatabase", "SystemSchema.cs"), "utf8");
const EXISTING = new Map();
for (const m of text.matchAll(/public static class (\w+)\s*\{([\s\S]*?)\n    \}/g))
  for (const c of m[2].matchAll(/public const string (\w+) = "([tcfkr]_[0-9a-f]{8})";/g)) EXISTING.set(`${m[1]}.${c[1]}`, c[2]);
const ext = (key) => { const v = EXISTING.get(key); if (!v) throw new Error("unknown existing name " + key); return v; };

const roleRows = PRESETS.map((p) => `    ('${p.id}', NULL, '${p.key}', '${p.name}', true, now(), NULL, now())`).join(",\n");
const permRows = PRESETS.flatMap((p) => p.codes.map((c) => `    ('${p.id}', '${c}')`)).join(",\n");

const TEMPLATE = `-- Migration 0050 (CANDIDATE, NOT authorized, NOT applied; any renumbering changes this text and therefore its hash): the operational preset roles (D-677 L-1, D-254 Option A, Q-ADM-001).
-- 32 dedicated least-privilege preset roles holding 74 permissions that no preset held; each preset uses ONE scope kind (Branch, Warehouse or Company) so the assignment scope bounds every code of the role; preparer and approver duties are in separate presets.
-- Company Administrator is NOT widened (every code stays in its exclusion list) and NOTHING is assigned to anybody by this migration: no existing role and no existing user gains a permission. Five codes (backdatedposting.override, fxclassification.configure, cheques.transition, stockexpiry.correct, commercialaccounting.recreate) are in no preset.
-- INERT: a preset never activates a feature (D-214 and the other activation gates are untouched); assignment is offline and approval-routed for the privileged presets.
-- Preset roles and their permissions are immutable through the application, so BOTH immutability triggers are paused for exactly this versioned change (role rows and role-permission rows are inserted), inside this transaction, and re-enabled before it ends
-- (an entry of MigrationGuard.ApprovedTriggerSwitches binds this exact file by number, name and checksum). Forward-only: the loader refuses DROP. Generated by tools/schema/system-0050-operational-presets.cjs; do not edit by hand.
ALTER TABLE [[Role.Table]] DISABLE TRIGGER [[Role.GuardTrigger]];
ALTER TABLE [[RolePermission.Table]] DISABLE TRIGGER [[RolePermission.GuardTrigger]];

INSERT INTO [[Role.Table]] ([[Role.Id]], [[Role.CompanyId]], [[Role.PresetKey]], [[Role.Name]], [[Role.IsActive]], [[Role.CreatedAtUtc]], [[Role.CreatedBy]], [[Role.UpdatedAtUtc]]) VALUES
${roleRows};

INSERT INTO [[RolePermission.Table]] ([[RolePermission.RoleId]], [[RolePermission.Permission]]) VALUES
${permRows};

ALTER TABLE [[Role.Table]] ENABLE TRIGGER [[Role.GuardTrigger]];
ALTER TABLE [[RolePermission.Table]] ENABLE TRIGGER [[RolePermission.GuardTrigger]];
`;

const sql = TEMPLATE.replace(/\[\[([A-Za-z0-9.]+)\]\]/g, (_, k) => ext(k));
const mode = process.argv[2];
if (mode === "--print") { process.stdout.write(sql); }
else if (mode === "--write") { fs.writeFileSync(outSql, sql); console.log("written"); }
else if (mode === "--check") {
  const ok = fs.existsSync(outSql) && fs.readFileSync(outSql, "utf8").replace(/\r\n/g, "\n") === sql;
  if (!ok) { console.error("generated operational presets migration differs from the committed file"); process.exit(1); }
  console.log("operational presets migration matches the generator");
} else { console.error("usage: --print | --write | --check"); process.exit(2); }
