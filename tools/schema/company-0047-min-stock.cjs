#!/usr/bin/env node
// Deterministic generator for the company migration of "minimum stock level" (owner decision D-296 P3, backend slice; number 0047, allocated by merge order; to renumber, change MIGRATION below and rename the committed SQL file;
// the name seed does NOT contain the number, so a renumbering touches nothing else).
// SINGLE SOURCE: the SQL template below, written with LOGICAL tokens such as {{ItemMinStock.MinQuantity}}. Every opaque physical name (D-029) is derived as
//   prefix + first 8 hex digits of SHA-256("hasm.company.min-stock.v1:" + token)
// (same rules as tools/schema/company-0044-physical-event.cjs: a collision aborts the run; names are fixed once committed). References to names that already exist (migrations 0012 and 0005) are written
// [[Entity.Name]] and resolved from the committed generated dictionaries, never re-derived.
// Usage:  node tools/schema/company-0047-min-stock.cjs --write | --check
const fs = require("fs");
const path = require("path");
const crypto = require("crypto");

const root = path.resolve(__dirname, "..", "..");
const infra = path.join(root, "src", "backend", "Hasm.Infrastructure");
const MIGRATION = "0047";   // company migration number (merge order); also the file name
const outSql = path.join(infra, "CompanyDatabase", "Migrations", `${MIGRATION}_company_min_stock.sql`);
const outCs = path.join(infra, "CompanyDatabase", "CompanySchema.MinStock.cs");

function parseDictionary(file) {
  const text = fs.readFileSync(path.join(infra, "CompanyDatabase", file), "utf8");
  const map = new Map();
  for (const m of text.matchAll(/public static class (\w+)\s*\{([\s\S]*?)\n    \}/g))
    for (const c of m[2].matchAll(/public const string (\w+) = "([tcfkr]_[0-9a-f]{8})";/g)) map.set(`${m[1]}.${c[1]}`, c[2]);
  return map;
}
const EXISTING = new Map([...parseDictionary("CompanySchema.Inventory.cs"), ...parseDictionary("CompanySchema.Warehouses.cs")]);
const ext = (key) => { const v = EXISTING.get(key); if (!v) throw new Error("unknown existing name " + key); return v; };

// NOTE: like the 0044 and 0045 functions, the trigger functions of the template are NOT SECURITY DEFINER and set no search_path; their unqualified relation names are safe only because the runtime role holds
// no CREATE and no TEMP privilege (CompanyRuntimePrivileges reports a violation otherwise). This comment is outside the SQL template: the generated SQL is unchanged by it.
const TEMPLATE = `-- Migration ${MIGRATION}: minimum stock level per item and warehouse (owner decision D-296 P3, backend slice). Forward-only and ADDITIVE: ONE new table with ONE guard; no existing object is dropped or replaced, no
-- existing row is read or modified, nothing is seeded. Opaque physical names (D-029) generated deterministically by tools/schema/company-0047-min-stock.cjs (logical dictionary: CompanySchema.MinStock.cs).
-- Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS: the configurable minimum stock threshold of a stockable item in one warehouse, in the item's BASE unit. An UNSET threshold is the ABSENCE of a row, and an absent row disables the alert
-- (clearing a threshold deletes the row; the change is audited by the service). The table is configuration only: it is never read by posting, costing, valuation or the ledger, it holds no balance and no
-- reservation, and it creates no stock movement, journal entry or purchase document (owner decision: no automatic purchase order). Invariants enforced by PostgreSQL:
--   * one row per item and warehouse (the primary key); the quantity is positive and below 1000000000 (the range of every stock quantity), numeric(28,10) like every quantity of the costing ledger;
--   * only a GOODS item (item type 1) can have a threshold; the item and the warehouse never change on a row, and neither do the creation stamp and creator;
--   * the revision starts at 1 and rises by exactly one per change (optimistic concurrency); a row may be deleted (clear) but the table is never truncated.
-- The runtime role holds SELECT, INSERT, UPDATE and DELETE (grants are outside the migration, see CompanyRuntimePrivileges), never TRUNCATE.

CREATE TABLE {{ItemMinStock}} (
    {{ItemMinStock.ItemId}} uuid NOT NULL,
    {{ItemMinStock.WarehouseId}} uuid NOT NULL,
    {{ItemMinStock.MinQuantity}} numeric(28,10) NOT NULL,
    {{ItemMinStock.Revision}} bigint NOT NULL,
    {{ItemMinStock.CreatedBy}} uuid NOT NULL,
    {{ItemMinStock.CreatedAtUtc}} timestamptz NOT NULL,
    {{ItemMinStock.UpdatedBy}} uuid NOT NULL,
    {{ItemMinStock.UpdatedAtUtc}} timestamptz NOT NULL,
    CONSTRAINT {{ItemMinStock.Pk}} PRIMARY KEY ({{ItemMinStock.ItemId}}, {{ItemMinStock.WarehouseId}}),
    CONSTRAINT {{ItemMinStock.FkItem}} FOREIGN KEY ({{ItemMinStock.ItemId}}) REFERENCES [[Item.Table]] ([[Item.Id]]),
    CONSTRAINT {{ItemMinStock.FkWarehouse}} FOREIGN KEY ({{ItemMinStock.WarehouseId}}) REFERENCES [[Warehouse.Table]] ([[Warehouse.Id]]),
    CONSTRAINT {{ItemMinStock.CkValues}} CHECK ({{ItemMinStock.Revision}} >= 1 AND {{ItemMinStock.MinQuantity}} > 0 AND {{ItemMinStock.MinQuantity}} < 1000000000)
);
CREATE INDEX {{ItemMinStock.IxWarehouse}} ON {{ItemMinStock}} ({{ItemMinStock.WarehouseId}});

CREATE FUNCTION {{ItemMinStock.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    itype smallint;
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'minimum stock levels are never emptied as a whole'; END IF;
    IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;
    IF TG_OP = 'INSERT' THEN
        SELECT i.[[Item.ItemType]] INTO itype FROM [[Item.Table]] i WHERE i.[[Item.Id]] = NEW.{{ItemMinStock.ItemId}};
        IF itype IS DISTINCT FROM 1 THEN RAISE EXCEPTION 'a minimum stock level is set for a goods item only'; END IF;
        IF NEW.{{ItemMinStock.Revision}} <> 1 THEN RAISE EXCEPTION 'a new minimum stock level starts at revision 1'; END IF;
        RETURN NEW;
    END IF;
    IF NEW.{{ItemMinStock.ItemId}} <> OLD.{{ItemMinStock.ItemId}} OR NEW.{{ItemMinStock.WarehouseId}} <> OLD.{{ItemMinStock.WarehouseId}}
       OR NEW.{{ItemMinStock.CreatedBy}} <> OLD.{{ItemMinStock.CreatedBy}} OR NEW.{{ItemMinStock.CreatedAtUtc}} <> OLD.{{ItemMinStock.CreatedAtUtc}} THEN
        RAISE EXCEPTION 'the item, warehouse and creation stamp of a minimum stock level never change';
    END IF;
    IF NEW.{{ItemMinStock.Revision}} <> OLD.{{ItemMinStock.Revision}} + 1 THEN RAISE EXCEPTION 'the revision of a minimum stock level rises by exactly one'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{ItemMinStock.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{ItemMinStock}} FOR EACH ROW EXECUTE FUNCTION {{ItemMinStock.FnGuard}}();
CREATE TRIGGER {{ItemMinStock.TrTruncate}} BEFORE TRUNCATE ON {{ItemMinStock}} FOR EACH STATEMENT EXECUTE FUNCTION {{ItemMinStock.FnGuard}}();
REVOKE ALL ON TABLE {{ItemMinStock}} FROM PUBLIC;
`;

function prefixOf(token) {
  const last = token.split(".").pop();
  if (!token.includes(".")) return "t_";
  if (/^Fn[A-Z]/.test(last)) return "f_";
  if (/^Tr[A-Z]/.test(last)) return "r_";
  if (/^(Pk|Uq|Fk|Ck|Ix)([A-Z]|$)/.test(last)) return "k_";
  return "c_";
}
const physical = (token) => prefixOf(token) + crypto.createHash("sha256").update("hasm.company.min-stock.v1:" + token).digest("hex").slice(0, 8);

function existingNames() {
  const names = new Set();
  const scan = (dir) => {
    for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
      const p = path.join(dir, e.name);
      if (e.isDirectory()) { if (e.name !== "bin" && e.name !== "obj") scan(p); continue; }
      if (p === outSql || p === outCs) continue;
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
  let cs = "namespace Hasm.Infrastructure.CompanyDatabase;\n\n// GENERATED by tools/schema/company-0047-min-stock.cjs for the company migration of minimum stock level (owner decision D-296 P3). Do not edit: re-run the generator.\n" +
    "// Physical names are opaque (D-029), derived deterministically from the logical token, and fixed: changing one requires a new migration.\n// ItemMinStock names the new table together with its columns, constraints, index, function and triggers.\npublic static partial class CompanySchema\n{\n";
  for (const e of entities) {
    cs += `    public static class ${e}\n    {\n`;
    if (byToken.has(e)) cs += `        public const string Table = "${byToken.get(e)}";\n`;
    for (const t of tokens.filter((x) => x.startsWith(e + "."))) cs += `        public const string ${t.slice(e.length + 1)} = "${byToken.get(t)}";\n`;
    cs += "    }\n\n";
  }
  cs += "    private static IReadOnlyDictionary<string, string> MinStockMap { get; } = new Dictionary<string, string>\n    {\n";
  for (const t of tokens) cs += `        ["${t}"] = ${t.includes(".") ? t : t + ".Table"},\n`;
  cs += "    };\n}\n";
  return { sql, cs };
}

const { sql, cs } = generate();
const mode = process.argv[2];
if (mode === "--write") { fs.writeFileSync(outSql, sql); fs.writeFileSync(outCs, cs); console.log("written"); }
else if (mode === "--check") {
  const norm = (s) => s.replace(/\r\n/g, "\n");
  const ok = fs.existsSync(outSql) && fs.existsSync(outCs) && norm(fs.readFileSync(outSql, "utf8")) === sql && norm(fs.readFileSync(outCs, "utf8")) === cs;
  if (!ok) { console.error("generated min-stock schema differs from the committed files"); process.exit(1); }
  console.log("min-stock schema files match the generator");
} else { console.error("usage: --write | --check"); process.exit(2); }
