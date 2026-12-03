#!/usr/bin/env node
// Deterministic generator for the company migration of the "commercial issue counter" (KC) column and its K-class guard (Phase 3.13 S4d3-5c, plan docs/PHASE-3.13-S4D3-5-IMPLEMENTATION-PLAN.md, owner decisions
// D-336 OQ-1 and D-354; number 0050, allocated by merge order; to renumber, change MIGRATION below and rename the committed SQL file; the name seed does NOT contain the number).
// SINGLE SOURCE: the SQL template below, written with LOGICAL tokens such as {{CommercialIssueCounter.FnCommit}}. Every opaque physical name (D-029) is derived as
//   prefix + first 8 hex digits of SHA-256("hasm.company.commercial-issue-counter.v1:" + token)
// (same rules as tools/schema/company-0049-commercial-accounting.cjs: a collision aborts the run; names are fixed once committed). References to names that already exist are written [[Entity.Name]] and
// resolved from the committed generated dictionaries, never re-derived.
// Usage:  node tools/schema/company-0050-commercial-issue-counter.cjs --write | --check
const fs = require("fs");
const path = require("path");
const crypto = require("crypto");

const root = path.resolve(__dirname, "..", "..");
const infra = path.join(root, "src", "backend", "Hasm.Infrastructure");
const MIGRATION = "0050";   // company migration number (merge order); also the file name
const outSql = path.join(infra, "CompanyDatabase", "Migrations", `${MIGRATION}_company_commercial_issue_counter.sql`);
const outCs = path.join(infra, "CompanyDatabase", "CompanySchema.CommercialIssueCounter.cs");

function parseDictionary(file) {
  const text = fs.readFileSync(path.join(infra, "CompanyDatabase", file), "utf8");
  const map = new Map();
  for (const m of text.matchAll(/public static class (\w+)\s*\{([\s\S]*?)\n    \}/g))
    for (const c of m[2].matchAll(/public const string (\w+) = "([tcfkr]_[0-9a-f]{8})";/g)) map.set(`${m[1]}.${c[1]}`, c[2]);
  return map;
}
const EXISTING = new Map([...parseDictionary("CompanySchema.Accounts.cs"), ...parseDictionary("CompanySchema.InventoryAccounting.cs"), ...parseDictionary("CompanySchema.Configuration.cs")]);
const ext = (key) => { const v = EXISTING.get(key); if (!v) throw new Error("unknown existing name " + key); return v; };

// NOTE (outside the SQL template, the generated SQL is unchanged by it): like the 0044, 0045 and 0049 functions, the trigger function is NOT SECURITY DEFINER and sets no search_path; its unqualified relation
// names are safe only because the runtime role holds no CREATE and no TEMP privilege (CompanyRuntimePrivileges reports a violation otherwise). It uses no dynamic SQL.
const TEMPLATE = `-- Migration ${MIGRATION}: the commercial issue counter account KC of the inventory accounting configuration (Phase 3.13 S4d3-5c, plan docs/PHASE-3.13-S4D3-5-IMPLEMENTATION-PLAN.md, owner decisions D-336 OQ-1 and D-354).
-- Forward-only and ADDITIVE: ONE added nullable column with its foreign key on the inventory accounting version table, TWO new functions and TWO new DEFERRED constraint triggers (version row and group child row). No existing function, trigger,
-- constraint, table or row is replaced, read or modified; nothing is seeded and no existing version is backfilled. NO application path reads the column yet (slice S4d3-5d reads it, behind its own composition flag).
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0050-commercial-issue-counter.cjs (logical dictionary: CompanySchema.CommercialIssueCounter.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS: a version of the inventory accounting configuration may name a SEPARATE commercial issue counter account KC, the account a commercial issue (a delivery or a direct-mode invoice) is debited to once the
-- COGS clearing of slice S4d3-5 is active, so that the cost of issued, not yet recognised goods can be held apart from the stock issue counter account K. A version that names none (null: every version saved before
-- this migration, and every version saved while the feature is dormant) is NOT judged by anything new.
--
-- THE K-CLASS GUARD (a DEFERRED constraint trigger, judged at COMMIT, only for a row whose KC is set): the group inventory accounts of a version are written in CHILD rows AFTER the version row, so the guard runs at commit,
-- when the whole version exists. For a version whose KC is set:
--   * KC is an active, postable (non-group) ASSET-class account that is not a foreign-currency-only account (the same account suitability the service applies to the other asset accounts of this configuration);
--   * KC DIFFERS from the receipt counter account, from the issue counter account K and from every other account configured on the version row (the default inventory account, the adjustment counter account, the
--     obligation account O and the variance account V), and from EVERY group inventory account of the version's child rows.
-- The mapped COGS account C is judged elsewhere (at mapping time, slice S4d3-5k). The referenced KC account row is locked FOR SHARE so that it cannot be deactivated or reclassified between the check and the commit.
-- The refusals are stable codes (the exception messages) that the later service maps: kc_account_not_postable, kc_account_not_asset, kc_account_currency_not_base, kc_equals_issue_counter,
-- kc_equals_receipt_counter, kc_equals_configured_account, kc_equals_inventory_account. Versions stay append-only and immutable (the 0015 guard is untouched).

ALTER TABLE [[InventoryAccountingVersion.Table]] ADD COLUMN {{CommercialIssueCounter.AccountId}} uuid NULL;
ALTER TABLE [[InventoryAccountingVersion.Table]] ADD CONSTRAINT {{CommercialIssueCounter.FkAccount}} FOREIGN KEY ({{CommercialIssueCounter.AccountId}}) REFERENCES [[Account.Table]] ([[Account.Id]]);

CREATE FUNCTION {{CommercialIssueCounter.FnCommit}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    acct record;
    base_code text;
BEGIN
    IF NEW.{{CommercialIssueCounter.AccountId}} IS NULL THEN RETURN NULL; END IF;
    SELECT a.[[Account.Type]] AS cls, a.[[Account.IsGroup]] AS is_group, a.[[Account.IsActive]] AS is_active, a.[[Account.CurrencyPolicy]] AS policy, btrim(a.[[Account.CurrencyCode]]) AS code
      INTO acct FROM [[Account.Table]] a WHERE a.[[Account.Id]] = NEW.{{CommercialIssueCounter.AccountId}} FOR SHARE;
    IF NOT FOUND OR acct.is_group OR NOT acct.is_active THEN RAISE EXCEPTION 'kc_account_not_postable'; END IF;
    IF acct.cls <> 1 THEN RAISE EXCEPTION 'kc_account_not_asset'; END IF;
    IF acct.policy = 3 THEN
        SELECT btrim(c.[[CompanyCurrency.Code]]) INTO base_code FROM [[CompanyCurrency.Table]] c WHERE c.[[CompanyCurrency.IsBase]];
        IF acct.code IS DISTINCT FROM base_code THEN RAISE EXCEPTION 'kc_account_currency_not_base'; END IF;
    END IF;
    IF NEW.{{CommercialIssueCounter.AccountId}} = NEW.[[InventoryAccountingVersion.IssueCounterAccountId]] THEN RAISE EXCEPTION 'kc_equals_issue_counter'; END IF;
    IF NEW.{{CommercialIssueCounter.AccountId}} = NEW.[[InventoryAccountingVersion.ReceiptCounterAccountId]] THEN RAISE EXCEPTION 'kc_equals_receipt_counter'; END IF;
    IF NEW.{{CommercialIssueCounter.AccountId}} = NEW.[[InventoryAccountingVersion.DefaultAccountId]] OR NEW.{{CommercialIssueCounter.AccountId}} = NEW.[[InventoryAccountingVersion.AdjustmentCounterAccountId]]
       OR NEW.{{CommercialIssueCounter.AccountId}} = NEW.[[InventoryAccountingVersion.ObligationAccountId]] OR NEW.{{CommercialIssueCounter.AccountId}} = NEW.[[InventoryAccountingVersion.VarianceAccountId]] THEN
        RAISE EXCEPTION 'kc_equals_configured_account';
    END IF;
    IF EXISTS (SELECT 1 FROM [[InventoryAccountingGroup.Table]] g WHERE g.[[InventoryAccountingGroup.VersionId]] = NEW.[[InventoryAccountingVersion.Id]] AND g.[[InventoryAccountingGroup.AccountId]] = NEW.{{CommercialIssueCounter.AccountId}}) THEN
        RAISE EXCEPTION 'kc_equals_inventory_account';
    END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER {{CommercialIssueCounter.TrCommit}} AFTER INSERT ON [[InventoryAccountingVersion.Table]] DEFERRABLE INITIALLY DEFERRED FOR EACH ROW
    WHEN (NEW.{{CommercialIssueCounter.AccountId}} IS NOT NULL) EXECUTE FUNCTION {{CommercialIssueCounter.FnCommit}}();

-- The SAME rule from the CHILD side: the child table blocks UPDATE and DELETE but allows INSERT, so a group row equal to KC could be added to an already committed version, or after an early SET CONSTRAINTS ALL IMMEDIATE of the
-- version check. A DEFERRED constraint trigger AFTER INSERT on the child table refuses, at commit, a group inventory account equal to the KC of ITS version (when set); refusal code kc_equals_inventory_account.
CREATE FUNCTION {{CommercialIssueCounter.FnChildCommit}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF EXISTS (SELECT 1 FROM [[InventoryAccountingVersion.Table]] v WHERE v.[[InventoryAccountingVersion.Id]] = NEW.[[InventoryAccountingGroup.VersionId]] AND v.{{CommercialIssueCounter.AccountId}} = NEW.[[InventoryAccountingGroup.AccountId]]) THEN
        RAISE EXCEPTION 'kc_equals_inventory_account';
    END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER {{CommercialIssueCounter.TrChildCommit}} AFTER INSERT ON [[InventoryAccountingGroup.Table]] DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION {{CommercialIssueCounter.FnChildCommit}}();
`;

function prefixOf(token) {
  const last = token.split(".").pop();
  if (/^Fn[A-Z]/.test(last)) return "f_";
  if (/^Tr[A-Z]/.test(last)) return "r_";
  if (/^(Pk|Uq|Fk|Ck|Ix)([A-Z]|$)/.test(last)) return "k_";
  return "c_";
}
const physical = (token) => prefixOf(token) + crypto.createHash("sha256").update("hasm.company.commercial-issue-counter.v1:" + token).digest("hex").slice(0, 8);

function existingNames() {
  const names = new Set();
  const scan = (dir) => {
    for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
      const p = path.join(dir, e.name);
      if (e.isDirectory()) { if (e.name !== "bin" && e.name !== "obj") scan(p); continue; }
      if (p === outSql || p === outCs) continue;
      if (/\d{4}_company_issue_line_record\.sql$/.test(p)) continue;   // a later migration (0051, S4d3-5e): it REFERENCES the names of this one
      if (!/\.(sql|cs)$/.test(e.name)) continue;
      for (const m of fs.readFileSync(p, "utf8").matchAll(/\b[tcfkr]_[0-9a-f]{8}\b/g)) names.add(m[0]);
    }
  };
  scan(path.join(infra, "CompanyDatabase")); scan(path.join(infra, "SystemDatabase"));
  return names;
}

function generate() {
  const body = TEMPLATE.replace(/\[\[([A-Za-z0-9.]+)\]\]/g, (_, k) => ext(k));
  const tokens = [...new Set([...body.matchAll(/\{\{([A-Za-z0-9.]+)\}\}/g)].map((m) => m[1]))];
  const taken = existingNames();
  const byToken = new Map(), seen = new Map();
  for (const t of tokens) {
    const name = physical(t);
    if (taken.has(name)) throw new Error(`collision with an existing name: ${t} -> ${name}`);
    if (seen.has(name)) throw new Error(`collision inside the migration: ${t} and ${seen.get(name)} -> ${name}`);
    seen.set(name, t); byToken.set(t, name);
  }
  const sql = body.replace(/\{\{([A-Za-z0-9.]+)\}\}/g, (_, t) => byToken.get(t));
  const entities = [...new Set(tokens.map((t) => t.split(".")[0]))];
  let cs = "namespace Hasm.Infrastructure.CompanyDatabase;\n\n// GENERATED by tools/schema/company-0050-commercial-issue-counter.cjs for the company migration of the commercial issue counter account KC and its K-class guard (S4d3-5c, D-336, D-354). Do not edit: re-run the generator.\n" +
    "// Physical names are opaque (D-029), derived deterministically from the logical token, and fixed: changing one requires a new migration.\n// The entity names objects ADDED to the existing inventory accounting version table (no new table): the nullable column AccountId, its foreign key, and the deferred K-class guard.\npublic static partial class CompanySchema\n{\n";
  for (const e of entities) {
    cs += `    public static class ${e}\n    {\n`;
    for (const t of tokens.filter((x) => x.startsWith(e + "."))) cs += `        public const string ${t.slice(e.length + 1)} = "${byToken.get(t)}";\n`;
    cs += "    }\n\n";
  }
  cs += "    private static IReadOnlyDictionary<string, string> CommercialIssueCounterMap { get; } = new Dictionary<string, string>\n    {\n";
  for (const t of tokens) cs += `        ["${t}"] = ${t},\n`;
  cs += "    };\n}\n";
  return { sql, cs };
}

const { sql, cs } = generate();
const mode = process.argv[2];
if (mode === "--write") { fs.writeFileSync(outSql, sql); fs.writeFileSync(outCs, cs); console.log("written"); }
else if (mode === "--check") {
  const norm = (s) => s.replace(/\r\n/g, "\n");
  const ok = fs.existsSync(outSql) && fs.existsSync(outCs) && norm(fs.readFileSync(outSql, "utf8")) === sql && norm(fs.readFileSync(outCs, "utf8")) === cs;
  if (!ok) { console.error("generated commercial-issue-counter schema differs from the committed files"); process.exit(1); }
  console.log("commercial-issue-counter schema files match the generator");
} else { console.error("usage: --write | --check"); process.exit(2); }
