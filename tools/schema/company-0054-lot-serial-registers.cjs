#!/usr/bin/env node
// Deterministic generator for the company migration of the lot and serial registers and the item tracking flag trigger (Phase 3.8C slice S1b, design docs/PHASE-3.8C-DESIGN.md 5.1 and 6, owner decisions D-219, D-256, record D-452; number 0054, allocated by merge order; to renumber, change MIGRATION below and rename the committed SQL file;
// the name seed does NOT contain the number, so a renumbering touches nothing else).
// SINGLE SOURCE: the SQL template below, written with LOGICAL tokens such as {{ItemLot.LotCode}}. Every opaque physical name (D-029) is derived as
//   prefix + first 8 hex digits of SHA-256("hasm.company.lot-serial-registers.v1:" + token)
// (same rules as tools/schema/company-0044-physical-event.cjs: a collision aborts the run; names are fixed once committed). References to names that already exist (migrations 0005, 0012, 0014, 0020, 0034 and later) are written
// [[Entity.Name]] and resolved from the committed generated dictionaries, never re-derived.
// Usage:  node tools/schema/company-0054-lot-serial-registers.cjs --write | --check
const fs = require("fs");
const path = require("path");
const crypto = require("crypto");

const root = path.resolve(__dirname, "..", "..");
const infra = path.join(root, "src", "backend", "Hasm.Infrastructure");
const MIGRATION = "0054";   // company migration number (merge order); also the file name
const outSql = path.join(infra, "CompanyDatabase", "Migrations", `${MIGRATION}_company_lot_serial_registers.sql`);
const outCs = path.join(infra, "CompanyDatabase", "CompanySchema.LotSerialRegisters.cs");

function parseDictionary(file) {
  const text = fs.readFileSync(path.join(infra, "CompanyDatabase", file), "utf8");
  const map = new Map();
  for (const m of text.matchAll(/public static class (\w+)\s*\{([\s\S]*?)\n    \}/g))
    for (const c of m[2].matchAll(/public const string (\w+) = "([tcfkr]_[0-9a-f]{8})";/g)) map.set(`${m[1]}.${c[1]}`, c[2]);
  return map;
}
const EXISTING = new Map(["CompanySchema.Inventory.cs", "CompanySchema.Warehouses.cs", "CompanySchema.StockDocuments.cs", "CompanySchema.StockPosting.cs", "CompanySchema.Costing.cs", "CompanySchema.Stocktake.cs", "CompanySchema.StockAdjustment.cs", "CompanySchema.NegativeStock.cs"].flatMap((f) => [...parseDictionary(f)]));
const ext = (key) => { const v = EXISTING.get(key); if (!v) throw new Error("unknown existing name " + key); return v; };

// NOTE: like the 0044 to 0053 functions, the trigger functions of the template are NOT SECURITY DEFINER and set no search_path; their unqualified relation names are safe only because the runtime role holds
// no CREATE and no TEMP privilege (CompanyRuntimePrivileges reports a violation otherwise). They use no dynamic SQL. This comment is outside the SQL template: the generated SQL is unchanged by it.
const TEMPLATE = `-- Migration ${MIGRATION}: the lot and serial registers and the item tracking flag trigger (Phase 3.8C slice S1b, design docs/PHASE-3.8C-DESIGN.md sections 5.1, 6 and 11 (T2, T6, T9, T10), owner decisions D-219 and D-256, record D-452).
-- Forward-only and ADDITIVE: TWO new tables with their structural guards and ONE new BEFORE INSERT OR UPDATE trigger on the item table (a NEW function). No existing function, trigger, constraint, table or row is replaced, dropped, read for
-- change or modified (the trigger of migration 0020 on the item table stays and keeps its own refusal); nothing is seeded or backfilled. NOTHING WRITES to the registers yet: the posting of tracked items stays refused by the services
-- (tracked_item_not_supported_yet) until slice S2, so production behaviour is unchanged. Opaque physical names (D-029) generated deterministically by tools/schema/company-0054-lot-serial-registers.cjs
-- (logical dictionary: CompanySchema.LotSerialRegisters.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS (1): the LOT REGISTER, one row per item and lot code for the whole company (CQ-2: the lot keeps its identity across warehouses), and the SERIAL REGISTER, one row per item and serial number for ALL TIME (CQ-1: a serial that has
-- left is never accepted as a new unit again). Both carry the source that first registered the lot or serial: exactly ONE of a stock document (a receipt) or a stock adjustment (a stocktake surplus, which posts without a stock document); at most one is enforced by the table CHECK, and exactly one by the INSERT guard of each register (a function, so a further source needs an approved function replacement). Whether a tracking reassignment (CQ-14 a) may introduce a NEW lot or serial is an OPEN question for slice S3 and is not decided here. A lot belongs to an item with the lot flag or the expiry flag (CQ-8: an expiry-only item is tracked by expiry batches, lots whose code
-- is the date); a serial belongs to an item with the serial flag; an item with the expiry flag needs an expiry date on its lot or serial; the manufacturing date is not after the expiry date. A serial may belong to a lot of the SAME item
-- (composite foreign key). A serial is in stock in exactly one warehouse (state 1 with a warehouse) or out (state 2 without); the only change a serial row ever allows is that state with its warehouse, written by the tracking ledger of
-- slice S2 (the runtime role is granted no UPDATE before that slice). Lot rows are append-only. Codes are stored normalised (trimmed, upper case, 1 to 50 and 1 to 100 characters).
-- Every row is refused DELETE and TRUNCATE; the lot register is refused every UPDATE.
--
-- WHAT THIS IS (2): the ITEM TRACKING FLAG TRIGGER (T6, T10), enforced for every writer including raw SQL (the services enforce the same rules first and map them to stable codes). It fires only when a tracking flag (lot, serial,
-- expiry) changes or a serial item is written. (a) A serial item needs a base unit without decimals; checked when the item is created, when the serial flag switches on or when the base unit changes (so a legacy serial item on a decimal unit can still be activated or deactivated). (b) Switching a flag ON is refused while the item holds a non-zero cost position in any warehouse (tracking_change_item_has_stock),
-- while it sits on a Draft or Submitted stock document, a Draft or Submitted stocktake, an Approved stock document that is not executed yet (no stock posting) or a generated stock adjustment that is not posted (tracking_change_item_in_use),
-- and while the latest row of its negative-stock eligibility history is set (tracking_change_item_negative_eligible). The trigger is NOT stricter than the service rule (the service also treats an approved stocktake with a non-zero
-- variance as open, which needs the current book quantity and stays a service rule). Switching a flag OFF is refused while the item has an open document of the kinds above (tracking_change_item_in_use); a tracking balance does not
-- exist before slice S2, which must add that check. Serialisation with postings: the UPDATE holds the item row lock, and every stock document, stocktake and adjustment path takes the item rows FOR SHARE before it writes.
-- The runtime role holds SELECT and INSERT on both registers (grants are outside the migration, see CompanyRuntimePrivileges), never UPDATE, DELETE or TRUNCATE.

CREATE TABLE {{ItemLot}} (
    {{ItemLot.Id}} uuid NOT NULL,
    {{ItemLot.ItemId}} uuid NOT NULL,
    {{ItemLot.LotCode}} varchar(50) NOT NULL,
    {{ItemLot.ManufacturedOn}} date NULL,
    {{ItemLot.ExpiresOn}} date NULL,
    {{ItemLot.FirstDocumentId}} uuid NULL,
    {{ItemLot.FirstAdjustmentId}} uuid NULL,
    {{ItemLot.CreatedAtUtc}} timestamptz NOT NULL,
    CONSTRAINT {{ItemLot.Pk}} PRIMARY KEY ({{ItemLot.Id}}),
    CONSTRAINT {{ItemLot.UqItemCode}} UNIQUE ({{ItemLot.ItemId}}, {{ItemLot.LotCode}}),
    CONSTRAINT {{ItemLot.UqIdItem}} UNIQUE ({{ItemLot.Id}}, {{ItemLot.ItemId}}),
    CONSTRAINT {{ItemLot.FkItem}} FOREIGN KEY ({{ItemLot.ItemId}}) REFERENCES [[Item.Table]] ([[Item.Id]]),
    CONSTRAINT {{ItemLot.FkDocument}} FOREIGN KEY ({{ItemLot.FirstDocumentId}}) REFERENCES [[StockDocument.Table]] ([[StockDocument.Id]]),
    CONSTRAINT {{ItemLot.FkAdjustment}} FOREIGN KEY ({{ItemLot.FirstAdjustmentId}}) REFERENCES [[StockAdjustment.Table]] ([[StockAdjustment.Id]]),
    CONSTRAINT {{ItemLot.CkValues}} CHECK ({{ItemLot.LotCode}} = upper(btrim({{ItemLot.LotCode}})) AND char_length({{ItemLot.LotCode}}) >= 1
        AND num_nonnulls({{ItemLot.FirstDocumentId}}, {{ItemLot.FirstAdjustmentId}}) <= 1
        AND ({{ItemLot.ManufacturedOn}} IS NULL OR {{ItemLot.ExpiresOn}} IS NULL OR {{ItemLot.ManufacturedOn}} <= {{ItemLot.ExpiresOn}}))
);
CREATE INDEX {{ItemLot.IxItem}} ON {{ItemLot}} ({{ItemLot.ItemId}}, {{ItemLot.ExpiresOn}});

CREATE TABLE {{ItemSerial}} (
    {{ItemSerial.Id}} uuid NOT NULL,
    {{ItemSerial.ItemId}} uuid NOT NULL,
    {{ItemSerial.SerialNo}} varchar(100) NOT NULL,
    {{ItemSerial.LotId}} uuid NULL,
    {{ItemSerial.ExpiresOn}} date NULL,
    {{ItemSerial.FirstDocumentId}} uuid NULL,
    {{ItemSerial.FirstAdjustmentId}} uuid NULL,
    {{ItemSerial.State}} smallint NOT NULL,
    {{ItemSerial.WarehouseId}} uuid NULL,
    {{ItemSerial.CreatedAtUtc}} timestamptz NOT NULL,
    CONSTRAINT {{ItemSerial.Pk}} PRIMARY KEY ({{ItemSerial.Id}}),
    CONSTRAINT {{ItemSerial.UqItemSerial}} UNIQUE ({{ItemSerial.ItemId}}, {{ItemSerial.SerialNo}}),
    CONSTRAINT {{ItemSerial.FkItem}} FOREIGN KEY ({{ItemSerial.ItemId}}) REFERENCES [[Item.Table]] ([[Item.Id]]),
    CONSTRAINT {{ItemSerial.FkLot}} FOREIGN KEY ({{ItemSerial.LotId}}, {{ItemSerial.ItemId}}) REFERENCES {{ItemLot}} ({{ItemLot.Id}}, {{ItemLot.ItemId}}),
    CONSTRAINT {{ItemSerial.FkDocument}} FOREIGN KEY ({{ItemSerial.FirstDocumentId}}) REFERENCES [[StockDocument.Table]] ([[StockDocument.Id]]),
    CONSTRAINT {{ItemSerial.FkAdjustment}} FOREIGN KEY ({{ItemSerial.FirstAdjustmentId}}) REFERENCES [[StockAdjustment.Table]] ([[StockAdjustment.Id]]),
    CONSTRAINT {{ItemSerial.FkWarehouse}} FOREIGN KEY ({{ItemSerial.WarehouseId}}) REFERENCES [[Warehouse.Table]] ([[Warehouse.Id]]),
    CONSTRAINT {{ItemSerial.CkValues}} CHECK ({{ItemSerial.SerialNo}} = upper(btrim({{ItemSerial.SerialNo}})) AND char_length({{ItemSerial.SerialNo}}) >= 1
        AND num_nonnulls({{ItemSerial.FirstDocumentId}}, {{ItemSerial.FirstAdjustmentId}}) <= 1
        AND {{ItemSerial.State}} IN (1, 2) AND (({{ItemSerial.State}} = 1) = ({{ItemSerial.WarehouseId}} IS NOT NULL)))
);
CREATE INDEX {{ItemSerial.IxItem}} ON {{ItemSerial}} ({{ItemSerial.ItemId}}, {{ItemSerial.State}});

CREATE FUNCTION {{ItemLot.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    islot boolean;
    isexp boolean;
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'the lot register is never emptied as a whole'; END IF;
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'the lot register is append-only'; END IF;
    SELECT i.[[Item.IsLot]], i.[[Item.HasExpiry]] INTO islot, isexp FROM [[Item.Table]] i WHERE i.[[Item.Id]] = NEW.{{ItemLot.ItemId}};
    IF num_nonnulls(NEW.{{ItemLot.FirstDocumentId}}, NEW.{{ItemLot.FirstAdjustmentId}}) <> 1 THEN RAISE EXCEPTION 'a lot is registered by exactly one source'; END IF;
    IF NOT (COALESCE(islot, false) OR COALESCE(isexp, false)) THEN RAISE EXCEPTION 'a lot belongs to an item with the lot or the expiry flag'; END IF;
    IF isexp AND NEW.{{ItemLot.ExpiresOn}} IS NULL THEN RAISE EXCEPTION 'a lot of an item with the expiry flag needs an expiry date'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{ItemLot.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{ItemLot}} FOR EACH ROW EXECUTE FUNCTION {{ItemLot.FnGuard}}();
CREATE TRIGGER {{ItemLot.TrTruncate}} BEFORE TRUNCATE ON {{ItemLot}} FOR EACH STATEMENT EXECUTE FUNCTION {{ItemLot.FnGuard}}();

CREATE FUNCTION {{ItemSerial.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    isserial boolean;
    isexp boolean;
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'the serial register is never emptied as a whole'; END IF;
    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'serial numbers are never deleted'; END IF;
    IF TG_OP = 'INSERT' THEN
        SELECT i.[[Item.IsSerial]], i.[[Item.HasExpiry]] INTO isserial, isexp FROM [[Item.Table]] i WHERE i.[[Item.Id]] = NEW.{{ItemSerial.ItemId}};
        IF num_nonnulls(NEW.{{ItemSerial.FirstDocumentId}}, NEW.{{ItemSerial.FirstAdjustmentId}}) <> 1 THEN RAISE EXCEPTION 'a serial number is registered by exactly one source'; END IF;
        IF NOT COALESCE(isserial, false) THEN RAISE EXCEPTION 'a serial number belongs to an item with the serial flag'; END IF;
        IF isexp AND NEW.{{ItemSerial.ExpiresOn}} IS NULL THEN RAISE EXCEPTION 'a serial of an item with the expiry flag needs an expiry date'; END IF;
        IF NEW.{{ItemSerial.State}} <> 1 THEN RAISE EXCEPTION 'a new serial number is in stock'; END IF;
        RETURN NEW;
    END IF;
    IF NEW.{{ItemSerial.Id}} <> OLD.{{ItemSerial.Id}} OR NEW.{{ItemSerial.ItemId}} <> OLD.{{ItemSerial.ItemId}} OR NEW.{{ItemSerial.SerialNo}} <> OLD.{{ItemSerial.SerialNo}}
       OR NEW.{{ItemSerial.LotId}} IS DISTINCT FROM OLD.{{ItemSerial.LotId}} OR NEW.{{ItemSerial.ExpiresOn}} IS DISTINCT FROM OLD.{{ItemSerial.ExpiresOn}}
       OR NEW.{{ItemSerial.FirstDocumentId}} IS DISTINCT FROM OLD.{{ItemSerial.FirstDocumentId}} OR NEW.{{ItemSerial.FirstAdjustmentId}} IS DISTINCT FROM OLD.{{ItemSerial.FirstAdjustmentId}} OR NEW.{{ItemSerial.CreatedAtUtc}} <> OLD.{{ItemSerial.CreatedAtUtc}} THEN
        RAISE EXCEPTION 'only the state and the warehouse of a serial number can change';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{ItemSerial.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{ItemSerial}} FOR EACH ROW EXECUTE FUNCTION {{ItemSerial.FnGuard}}();
CREATE TRIGGER {{ItemSerial.TrTruncate}} BEFORE TRUNCATE ON {{ItemSerial}} FOR EACH STATEMENT EXECUTE FUNCTION {{ItemSerial.FnGuard}}();

CREATE FUNCTION {{ItemTracking.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    decimals integer;
    switched_on boolean;
    switched_off boolean;
BEGIN
    IF NEW.[[Item.IsSerial]] AND (TG_OP = 'INSERT' OR NOT OLD.[[Item.IsSerial]] OR NEW.[[Item.BaseUnitId]] <> OLD.[[Item.BaseUnitId]]) THEN
        SELECT u.[[Unit.Decimals]] INTO decimals FROM [[Unit.Table]] u WHERE u.[[Unit.Id]] = NEW.[[Item.BaseUnitId]];
        IF COALESCE(decimals, 0) > 0 THEN RAISE EXCEPTION 'serial_item_needs_whole_unit'; END IF;
    END IF;
    IF TG_OP = 'INSERT' THEN RETURN NEW; END IF;
    switched_on := (NEW.[[Item.IsLot]] AND NOT OLD.[[Item.IsLot]]) OR (NEW.[[Item.IsSerial]] AND NOT OLD.[[Item.IsSerial]]) OR (NEW.[[Item.HasExpiry]] AND NOT OLD.[[Item.HasExpiry]]);
    switched_off := (OLD.[[Item.IsLot]] AND NOT NEW.[[Item.IsLot]]) OR (OLD.[[Item.IsSerial]] AND NOT NEW.[[Item.IsSerial]]) OR (OLD.[[Item.HasExpiry]] AND NOT NEW.[[Item.HasExpiry]]);
    IF NOT (switched_on OR switched_off) THEN RETURN NEW; END IF;
    IF switched_on THEN
        IF COALESCE((SELECT f.[[NegativeStockItemFlag.Eligible]] FROM [[NegativeStockItemFlag.Table]] f WHERE f.[[NegativeStockItemFlag.ItemId]] = NEW.[[Item.Id]] ORDER BY f.[[NegativeStockItemFlag.Id]] DESC LIMIT 1), false) THEN
            RAISE EXCEPTION 'tracking_change_item_negative_eligible';
        END IF;
        IF EXISTS (SELECT 1 FROM [[CostPosition.Table]] p WHERE p.[[CostPosition.ItemId]] = NEW.[[Item.Id]] AND p.[[CostPosition.Quantity]] <> 0) THEN RAISE EXCEPTION 'tracking_change_item_has_stock'; END IF;
    END IF;
    IF EXISTS (SELECT 1 FROM [[StockDocumentLine.Table]] l JOIN [[StockDocument.Table]] d ON d.[[StockDocument.Id]] = l.[[StockDocumentLine.DocumentId]]
               WHERE l.[[StockDocumentLine.ItemId]] = NEW.[[Item.Id]] AND (d.[[StockDocument.Status]] IN (1, 2)
                     OR (d.[[StockDocument.Status]] = 3 AND NOT EXISTS (SELECT 1 FROM [[StockPosting.Table]] p WHERE p.[[StockPosting.DocumentId]] = d.[[StockDocument.Id]]))))
       OR EXISTS (SELECT 1 FROM [[StocktakeLine.Table]] l JOIN [[Stocktake.Table]] s ON s.[[Stocktake.Id]] = l.[[StocktakeLine.StocktakeId]]
                  WHERE l.[[StocktakeLine.ItemId]] = NEW.[[Item.Id]] AND s.[[Stocktake.Status]] IN (1, 2))
       OR EXISTS (SELECT 1 FROM [[StockAdjustmentLine.Table]] l JOIN [[StockAdjustment.Table]] a ON a.[[StockAdjustment.Id]] = l.[[StockAdjustmentLine.AdjustmentId]]
                  WHERE l.[[StockAdjustmentLine.ItemId]] = NEW.[[Item.Id]] AND NOT EXISTS (SELECT 1 FROM [[StockAdjustmentPosting.Table]] p WHERE p.[[StockAdjustmentPosting.AdjustmentId]] = a.[[StockAdjustment.Id]])) THEN
        RAISE EXCEPTION 'tracking_change_item_in_use';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{ItemTracking.TrRow}} BEFORE INSERT OR UPDATE ON [[Item.Table]] FOR EACH ROW EXECUTE FUNCTION {{ItemTracking.FnGuard}}();
REVOKE ALL ON TABLE {{ItemLot}} FROM PUBLIC;
REVOKE ALL ON TABLE {{ItemSerial}} FROM PUBLIC;
`;

function prefixOf(token) {
  const last = token.split(".").pop();
  if (!token.includes(".")) return "t_";
  if (/^Fn[A-Z]/.test(last)) return "f_";
  if (/^Tr[A-Z]/.test(last)) return "r_";
  if (/^(Pk|Uq|Fk|Ck|Ix)([A-Z]|$)/.test(last)) return "k_";
  return "c_";
}
const physical = (token) => prefixOf(token) + crypto.createHash("sha256").update("hasm.company.lot-serial-registers.v1:" + token).digest("hex").slice(0, 8);

// Collision scan: every physical name used by an EARLIER migration (the numbered SQL files of both databases; every name a dictionary holds also appears in the SQL of its migration). Migrations of the same or a later number are
// NOT scanned: they may legitimately reference the names this migration creates (a later migration, or this one for names it reuses), and scanning them would break a merged generator's --check.
function existingNames() {
  const names = new Set();
  const scan = (dir, company) => {
    for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
      const p = path.join(dir, e.name);
      if (e.isDirectory()) { if (e.name !== "bin" && e.name !== "obj") scan(p, company); continue; }
      if (p === outSql || !/\.sql$/.test(e.name)) continue;
      const num = /^(\d{4})_/.exec(e.name);
      if (company && num && num[1] >= MIGRATION) continue;
      for (const m of fs.readFileSync(p, "utf8").matchAll(/\b[tcfkr]_[0-9a-f]{8}\b/g)) names.add(m[0]);
    }
  };
  scan(path.join(infra, "CompanyDatabase"), true); scan(path.join(infra, "SystemDatabase"), false);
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
  let cs = "namespace Hasm.Infrastructure.CompanyDatabase;\n\n// GENERATED by tools/schema/company-0054-lot-serial-registers.cjs for the company migration of the lot and serial registers and the item tracking flag trigger (Phase 3.8C slice S1b, D-452). Do not edit: re-run the generator.\n" +
    "// Physical names are opaque (D-029), derived deterministically from the logical token, and fixed: changing one requires a new migration.\n// ItemLot and ItemSerial name the new tables together with their columns, constraints, indexes, functions and triggers; ItemTracking names the trigger function and trigger on the item table.\npublic static partial class CompanySchema\n{\n";
  for (const e of entities) {
    cs += `    public static class ${e}\n    {\n`;
    if (byToken.has(e)) cs += `        public const string Table = "${byToken.get(e)}";\n`;
    for (const t of tokens.filter((x) => x.startsWith(e + "."))) cs += `        public const string ${t.slice(e.length + 1)} = "${byToken.get(t)}";\n`;
    cs += "    }\n\n";
  }
  cs += "    private static IReadOnlyDictionary<string, string> LotSerialRegistersMap { get; } = new Dictionary<string, string>\n    {\n";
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
  if (!ok) { console.error("generated lot-serial-registers schema differs from the committed files"); process.exit(1); }
  console.log("lot-serial-registers schema files match the generator");
} else { console.error("usage: --write | --check"); process.exit(2); }
