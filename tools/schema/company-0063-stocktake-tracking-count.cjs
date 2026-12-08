#!/usr/bin/env node
// Deterministic generator for the company migration of the per-lot / per-serial STOCKTAKE COUNT rows (Phase 3.8C slice S4a, CQ-14, plan S4a, owner decision D-490 (OQ-2 option (b)), agent decision D-491; number 0063, allocated by the lead; to renumber,
// change MIGRATION below and rename the committed SQL file; the name seed does NOT contain the number).
// SINGLE SOURCE: the SQL template below, written with LOGICAL tokens such as {{TrackingQuantityOnlyAck.Reason}}. Every opaque physical name (D-029) is derived as
//   prefix + first 8 hex digits of SHA-256("hasm.company.stocktake-tracking-count.v1:" + token)
// (same rules as tools/schema/company-0056-tracking-ledger.cjs: a collision aborts the run; names are fixed once committed).
// Usage:  node tools/schema/company-0063-stocktake-tracking-count.cjs --write | --check
const fs = require("fs");
const path = require("path");
const crypto = require("crypto");

const root = path.resolve(__dirname, "..", "..");
const infra = path.join(root, "src", "backend", "Hasm.Infrastructure");
const MIGRATION = "0063";   // company migration number (allocated by the lead); also the file name
const outSql = path.join(infra, "CompanyDatabase", "Migrations", `${MIGRATION}_company_stocktake_tracking_count.sql`);
const outCs = path.join(infra, "CompanyDatabase", "CompanySchema.StocktakeTrackingCount.cs");

function parseDictionary(file) {
  const text = fs.readFileSync(path.join(infra, "CompanyDatabase", file), "utf8");
  const map = new Map();
  for (const m of text.matchAll(/public static class (\w+)\s*\{([\s\S]*?)\n    \}/g))
    for (const c of m[2].matchAll(/public const string (\w+) = "([tcfkr]_[0-9a-f]{8})";/g)) map.set(`${m[1]}.${c[1]}`, c[2]);
  return map;
}
const EXISTING = new Map(["CompanySchema.Inventory.cs", "CompanySchema.Stocktake.cs", "CompanySchema.LotSerialRegisters.cs", "CompanySchema.TrackingLedger.cs", "CompanySchema.ExpiryCorrection.cs", "CompanySchema.Fiscal.cs"].flatMap((f) => [...parseDictionary(f)]));
const ext = (key) => { const v = EXISTING.get(key.includes(".") ? key : key + ".Table"); if (!v) throw new Error("unknown existing name " + key); return v; };

// NOTE (outside the SQL template): like the 0044 to 0061 functions, the trigger function is NOT SECURITY DEFINER and sets no search_path; it reads no other relation and uses no dynamic SQL.
const TEMPLATE = `-- Migration ${MIGRATION}: the per-lot and per-serial COUNT rows of a stocktake line (Phase 3.8C slice S4a, CQ-14, plan docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md S4a, owner decision D-490 (OQ-2 option (b)), agent decision D-491).
-- Forward-only and ADDITIVE: ONE new table with its structural guards (three new functions, four new triggers; ONE of the triggers is a new deferred check ON the stocktake line table of migration 0018, whose own function, triggers, constraints and columns stay untouched). No existing function, trigger, constraint, table or row is replaced, dropped, read for change or modified; nothing is seeded or
-- backfilled; no ALTER of any earlier table; no grant here (grants are outside the migration, see CompanyRuntimePrivileges); no migration-guard allowlist entry is needed. Opaque physical names (D-029) generated deterministically by
-- tools/schema/company-0063-stocktake-tracking-count.cjs (logical dictionary: CompanySchema.StocktakeTrackingCount.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS: the physical count of a tracked item of a stocktake sheet, entered PER LOT or PER SERIAL (CQ-14): one row names a REGISTERED lot or serial (by its register id) or a lot or serial NOT YET REGISTERED (by its normalised code
-- with its dates, the surplus case: the register row of such a lot is created only by the stock adjustment that books it, S1b source rule, and nothing here creates one) and carries the counted quantity and the BOOK quantity the service read
-- from the tracking ledger as of the count date (a snapshot like the line's own, 0 for an unregistered lot or serial). The variance of a row is counted minus book and is DERIVED, never stored. Only the NET variance of the item and warehouse
-- is ever booked (costing path unchanged); the per-lot differences that net out are moved by a tracking reassignment (S4b). THIS TABLE HAS NO COST, JOURNAL OR STOCK EFFECT.
--
-- WHAT THE GUARD REFUSES, FOR EVERY WRITER (raw SQL and the owner connection included): any UPDATE and TRUNCATE; an INSERT or DELETE while the stocktake is not a DRAFT (the same rule as the lines of migration 0018, a submitted, approved,
-- rejected or cancelled sheet never changes: a draft save replaces the rows, like it replaces the lines); a row whose item is not the item of its line; a serial row for an item without the serial flag and a lot row for a serial item or an item
-- without the lot or expiry flag; a serial row whose registered serial belongs to another item; a code row whose lot or serial is already REGISTERED for the item (it is counted by its register id). A deferred check at commit requires that the
-- rows of a line add up EXACTLY to the counted base quantity of the line. The runtime role holds SELECT and INSERT and DELETE on the table, never UPDATE or TRUNCATE (see CompanyRuntimePrivileges). NOTHING WRITES this table unless the per-company
-- tracking gate is ON: production behaviour is unchanged.

CREATE TABLE {{StocktakeTrackingCount}} (
    {{StocktakeTrackingCount.StocktakeId}} uuid NOT NULL,
    {{StocktakeTrackingCount.LineNo}} integer NOT NULL,
    {{StocktakeTrackingCount.RowNo}} integer NOT NULL,
    {{StocktakeTrackingCount.ItemId}} uuid NOT NULL,
    {{StocktakeTrackingCount.LotId}} uuid NULL,
    {{StocktakeTrackingCount.SerialId}} uuid NULL,
    {{StocktakeTrackingCount.LotCode}} varchar(50) NULL,
    {{StocktakeTrackingCount.SerialNo}} varchar(100) NULL,
    {{StocktakeTrackingCount.ManufacturedOn}} date NULL,
    {{StocktakeTrackingCount.ExpiresOn}} date NULL,
    {{StocktakeTrackingCount.CountedQuantity}} numeric(28,10) NOT NULL,
    {{StocktakeTrackingCount.BookQuantity}} numeric(28,10) NOT NULL,
    CONSTRAINT {{StocktakeTrackingCount.Pk}} PRIMARY KEY ({{StocktakeTrackingCount.StocktakeId}}, {{StocktakeTrackingCount.LineNo}}, {{StocktakeTrackingCount.RowNo}}),
    CONSTRAINT {{StocktakeTrackingCount.FkLine}} FOREIGN KEY ({{StocktakeTrackingCount.StocktakeId}}, {{StocktakeTrackingCount.LineNo}}) REFERENCES [[StocktakeLine]] ([[StocktakeLine.StocktakeId]], [[StocktakeLine.LineNo]]),
    CONSTRAINT {{StocktakeTrackingCount.FkItem}} FOREIGN KEY ({{StocktakeTrackingCount.ItemId}}) REFERENCES [[Item]] ([[Item.Id]]),
    CONSTRAINT {{StocktakeTrackingCount.FkLot}} FOREIGN KEY ({{StocktakeTrackingCount.LotId}}, {{StocktakeTrackingCount.ItemId}}) REFERENCES [[ItemLot]] ([[ItemLot.Id]], [[ItemLot.ItemId]]),
    CONSTRAINT {{StocktakeTrackingCount.FkSerial}} FOREIGN KEY ({{StocktakeTrackingCount.SerialId}}) REFERENCES [[ItemSerial]] ([[ItemSerial.Id]]),
    CONSTRAINT {{StocktakeTrackingCount.CkValues}} CHECK ({{StocktakeTrackingCount.RowNo}} > 0
        AND num_nonnulls({{StocktakeTrackingCount.LotId}}, {{StocktakeTrackingCount.SerialId}}, {{StocktakeTrackingCount.LotCode}}, {{StocktakeTrackingCount.SerialNo}}) = 1
        AND {{StocktakeTrackingCount.CountedQuantity}} >= 0 AND {{StocktakeTrackingCount.BookQuantity}} >= 0
        AND (({{StocktakeTrackingCount.SerialId}} IS NULL AND {{StocktakeTrackingCount.SerialNo}} IS NULL) OR ({{StocktakeTrackingCount.CountedQuantity}} IN (0, 1) AND {{StocktakeTrackingCount.BookQuantity}} IN (0, 1)))
        AND ({{StocktakeTrackingCount.LotCode}} IS NULL OR ({{StocktakeTrackingCount.LotCode}} = upper(btrim({{StocktakeTrackingCount.LotCode}})) AND char_length({{StocktakeTrackingCount.LotCode}}) >= 1))
        AND ({{StocktakeTrackingCount.SerialNo}} IS NULL OR ({{StocktakeTrackingCount.SerialNo}} = upper(btrim({{StocktakeTrackingCount.SerialNo}})) AND char_length({{StocktakeTrackingCount.SerialNo}}) >= 1))
        AND (({{StocktakeTrackingCount.LotCode}} IS NULL AND {{StocktakeTrackingCount.SerialNo}} IS NULL) OR {{StocktakeTrackingCount.BookQuantity}} = 0)
        AND ({{StocktakeTrackingCount.ManufacturedOn}} IS NULL OR {{StocktakeTrackingCount.LotCode}} IS NOT NULL)
        AND ({{StocktakeTrackingCount.ExpiresOn}} IS NULL OR {{StocktakeTrackingCount.LotCode}} IS NOT NULL OR {{StocktakeTrackingCount.SerialNo}} IS NOT NULL)
        AND ({{StocktakeTrackingCount.ManufacturedOn}} IS NULL OR {{StocktakeTrackingCount.ExpiresOn}} IS NULL OR {{StocktakeTrackingCount.ManufacturedOn}} <= {{StocktakeTrackingCount.ExpiresOn}}))
);
CREATE UNIQUE INDEX {{StocktakeTrackingCount.UqLotId}} ON {{StocktakeTrackingCount}} ({{StocktakeTrackingCount.StocktakeId}}, {{StocktakeTrackingCount.LineNo}}, {{StocktakeTrackingCount.LotId}}) WHERE {{StocktakeTrackingCount.LotId}} IS NOT NULL;
CREATE UNIQUE INDEX {{StocktakeTrackingCount.UqSerialId}} ON {{StocktakeTrackingCount}} ({{StocktakeTrackingCount.StocktakeId}}, {{StocktakeTrackingCount.LineNo}}, {{StocktakeTrackingCount.SerialId}}) WHERE {{StocktakeTrackingCount.SerialId}} IS NOT NULL;
CREATE UNIQUE INDEX {{StocktakeTrackingCount.UqLotCode}} ON {{StocktakeTrackingCount}} ({{StocktakeTrackingCount.StocktakeId}}, {{StocktakeTrackingCount.LineNo}}, {{StocktakeTrackingCount.LotCode}}) WHERE {{StocktakeTrackingCount.LotCode}} IS NOT NULL;
CREATE UNIQUE INDEX {{StocktakeTrackingCount.UqSerialNo}} ON {{StocktakeTrackingCount}} ({{StocktakeTrackingCount.StocktakeId}}, {{StocktakeTrackingCount.LineNo}}, {{StocktakeTrackingCount.SerialNo}}) WHERE {{StocktakeTrackingCount.SerialNo}} IS NOT NULL;

CREATE FUNCTION {{StocktakeTrackingCount.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    st smallint;
    line_item uuid;
    islot boolean;
    isexp boolean;
    isserial boolean;
    reg_item uuid;
    next_row integer;
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'the tracking counts of stocktakes are never emptied as a whole'; END IF;
    IF TG_OP = 'UPDATE' THEN RAISE EXCEPTION 'a tracking count row is never changed (a draft save replaces the rows)'; END IF;
    IF TG_OP = 'DELETE' THEN
        SELECT s.[[Stocktake.Status]] INTO st FROM [[Stocktake]] s WHERE s.[[Stocktake.Id]] = OLD.{{StocktakeTrackingCount.StocktakeId}} FOR SHARE;
        IF st IS DISTINCT FROM 1 THEN RAISE EXCEPTION 'the tracking counts of a stocktake that is not a draft cannot change'; END IF;
        -- the same lock, in the same order (stocktake, then line), as an insert: a delete of rows and a concurrent update of the line plus an insert serialise (no write skew on the sum)
        PERFORM 1 FROM [[StocktakeLine]] l WHERE l.[[StocktakeLine.StocktakeId]] = OLD.{{StocktakeTrackingCount.StocktakeId}} AND l.[[StocktakeLine.LineNo]] = OLD.{{StocktakeTrackingCount.LineNo}} FOR NO KEY UPDATE;
        RETURN OLD;
    END IF;
    SELECT s.[[Stocktake.Status]] INTO st FROM [[Stocktake]] s WHERE s.[[Stocktake.Id]] = NEW.{{StocktakeTrackingCount.StocktakeId}} FOR SHARE;
    IF st IS DISTINCT FROM 1 THEN RAISE EXCEPTION 'the tracking counts of a stocktake that is not a draft cannot change'; END IF;
    SELECT l.[[StocktakeLine.ItemId]] INTO line_item FROM [[StocktakeLine]] l WHERE l.[[StocktakeLine.StocktakeId]] = NEW.{{StocktakeTrackingCount.StocktakeId}} AND l.[[StocktakeLine.LineNo]] = NEW.{{StocktakeTrackingCount.LineNo}} FOR NO KEY UPDATE;
    IF line_item IS DISTINCT FROM NEW.{{StocktakeTrackingCount.ItemId}} THEN RAISE EXCEPTION 'a tracking count row names the item of its stocktake line'; END IF;
    SELECT i.[[Item.IsLot]], i.[[Item.HasExpiry]], i.[[Item.IsSerial]] INTO islot, isexp, isserial FROM [[Item]] i WHERE i.[[Item.Id]] = NEW.{{StocktakeTrackingCount.ItemId}};
    IF NEW.{{StocktakeTrackingCount.SerialId}} IS NOT NULL OR NEW.{{StocktakeTrackingCount.SerialNo}} IS NOT NULL THEN
        IF NOT COALESCE(isserial, false) THEN RAISE EXCEPTION 'a serial count row needs an item with the serial flag'; END IF;
    ELSE
        IF COALESCE(isserial, false) OR NOT (COALESCE(islot, false) OR COALESCE(isexp, false)) THEN RAISE EXCEPTION 'a lot count row needs a lot or expiry item without the serial flag'; END IF;
    END IF;
    IF NEW.{{StocktakeTrackingCount.SerialId}} IS NOT NULL THEN
        SELECT s2.[[ItemSerial.ItemId]] INTO reg_item FROM [[ItemSerial]] s2 WHERE s2.[[ItemSerial.Id]] = NEW.{{StocktakeTrackingCount.SerialId}};
        IF reg_item IS DISTINCT FROM NEW.{{StocktakeTrackingCount.ItemId}} THEN RAISE EXCEPTION 'a serial count row names a serial number of its item'; END IF;
    END IF;
    IF NEW.{{StocktakeTrackingCount.LotCode}} IS NOT NULL AND EXISTS (SELECT 1 FROM [[ItemLot]] t WHERE t.[[ItemLot.ItemId]] = NEW.{{StocktakeTrackingCount.ItemId}} AND t.[[ItemLot.LotCode]] = NEW.{{StocktakeTrackingCount.LotCode}}) THEN
        RAISE EXCEPTION 'a registered lot is counted by its register id';
    END IF;
    IF NEW.{{StocktakeTrackingCount.SerialNo}} IS NOT NULL AND EXISTS (SELECT 1 FROM [[ItemSerial]] t WHERE t.[[ItemSerial.ItemId]] = NEW.{{StocktakeTrackingCount.ItemId}} AND t.[[ItemSerial.SerialNo]] = NEW.{{StocktakeTrackingCount.SerialNo}}) THEN
        RAISE EXCEPTION 'a registered serial number is counted by its register id';
    END IF;
    -- the row number is assigned HERE (no caller-controlled ordering): the next free number of the line, whatever the writer supplied
    SELECT COALESCE(max(c.{{StocktakeTrackingCount.RowNo}}), 0) + 1 INTO next_row FROM {{StocktakeTrackingCount}} c
        WHERE c.{{StocktakeTrackingCount.StocktakeId}} = NEW.{{StocktakeTrackingCount.StocktakeId}} AND c.{{StocktakeTrackingCount.LineNo}} = NEW.{{StocktakeTrackingCount.LineNo}};
    NEW.{{StocktakeTrackingCount.RowNo}} := next_row;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{StocktakeTrackingCount.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{StocktakeTrackingCount}} FOR EACH ROW EXECUTE FUNCTION {{StocktakeTrackingCount.FnGuard}}();
CREATE TRIGGER {{StocktakeTrackingCount.TrTruncate}} BEFORE TRUNCATE ON {{StocktakeTrackingCount}} FOR EACH STATEMENT EXECUTE FUNCTION {{StocktakeTrackingCount.FnGuard}}();

-- Commit-time agreement of the rows of a line with the counted base quantity of the line: when a line has rows, they add up EXACTLY to its counted base quantity (checked after every insert AND delete of a row, so a changed or removed row aborts the commit).
CREATE FUNCTION {{StocktakeTrackingCount.FnCheck}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    st uuid;
    ln integer;
    counted numeric;
    total numeric;
    n bigint;
BEGIN
    IF TG_OP = 'DELETE' THEN st := OLD.{{StocktakeTrackingCount.StocktakeId}}; ln := OLD.{{StocktakeTrackingCount.LineNo}};
    ELSE st := NEW.{{StocktakeTrackingCount.StocktakeId}}; ln := NEW.{{StocktakeTrackingCount.LineNo}}; END IF;
    SELECT l.[[StocktakeLine.CountedBaseQuantity]] INTO counted FROM [[StocktakeLine]] l WHERE l.[[StocktakeLine.StocktakeId]] = st AND l.[[StocktakeLine.LineNo]] = ln;
    IF NOT FOUND THEN RETURN NULL; END IF;
    SELECT COALESCE(SUM(c.{{StocktakeTrackingCount.CountedQuantity}}), 0), count(*) INTO total, n FROM {{StocktakeTrackingCount}} c
        WHERE c.{{StocktakeTrackingCount.StocktakeId}} = st AND c.{{StocktakeTrackingCount.LineNo}} = ln;
    IF n > 0 AND counted IS DISTINCT FROM total THEN RAISE EXCEPTION 'the per-lot and per-serial counts of a line add up exactly to its counted base quantity'; END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER {{StocktakeTrackingCount.TrCheck}} AFTER INSERT OR DELETE ON {{StocktakeTrackingCount}} DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION {{StocktakeTrackingCount.FnCheck}}();

-- The same invariants from the LINE side (a draft line can still be updated): when a line has count rows, a change of its counted base quantity or of its item must keep (at commit) the rows adding up EXACTLY to the counted base quantity and naming the item of the line.
-- One NEW function and one NEW trigger ON the stocktake line table of migration 0018; its own function, triggers, constraints and columns are untouched.
CREATE FUNCTION {{StocktakeTrackingCount.FnLineCheck}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    cur_item uuid;
    cur_counted numeric;
    total numeric;
    n bigint;
    other bigint;
BEGIN
    -- the line as it is NOW, at commit (a line updated and updated back within one transaction is judged by its final state, never by the intermediate version of this event)
    SELECT l.[[StocktakeLine.ItemId]], l.[[StocktakeLine.CountedBaseQuantity]] INTO cur_item, cur_counted FROM [[StocktakeLine]] l
        WHERE l.[[StocktakeLine.StocktakeId]] = NEW.[[StocktakeLine.StocktakeId]] AND l.[[StocktakeLine.LineNo]] = NEW.[[StocktakeLine.LineNo]];
    IF NOT FOUND THEN RETURN NULL; END IF;
    SELECT COALESCE(SUM(c.{{StocktakeTrackingCount.CountedQuantity}}), 0), count(*), count(*) FILTER (WHERE c.{{StocktakeTrackingCount.ItemId}} <> cur_item) INTO total, n, other
        FROM {{StocktakeTrackingCount}} c WHERE c.{{StocktakeTrackingCount.StocktakeId}} = NEW.[[StocktakeLine.StocktakeId]] AND c.{{StocktakeTrackingCount.LineNo}} = NEW.[[StocktakeLine.LineNo]];
    IF n > 0 AND other > 0 THEN RAISE EXCEPTION 'a tracking count row names the item of its stocktake line'; END IF;
    IF n > 0 AND cur_counted IS DISTINCT FROM total THEN RAISE EXCEPTION 'the per-lot and per-serial counts of a line add up exactly to its counted base quantity'; END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER {{StocktakeTrackingCount.TrLineCheck}} AFTER UPDATE OF [[StocktakeLine.ItemId]], [[StocktakeLine.CountedBaseQuantity]] ON [[StocktakeLine]] DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION {{StocktakeTrackingCount.FnLineCheck}}();

REVOKE ALL ON TABLE {{StocktakeTrackingCount}} FROM PUBLIC;
`;

function prefixOf(token) {
  const last = token.split(".").pop();
  if (!token.includes(".")) return "t_";
  if (/^Fn[A-Z]/.test(last)) return "f_";
  if (/^Tr[A-Z]/.test(last)) return "r_";
  if (/^(Pk|Uq|Fk|Ck|Ix)([A-Z]|$)/.test(last)) return "k_";
  return "c_";
}
const physical = (token) => prefixOf(token) + crypto.createHash("sha256").update("hasm.company.stocktake-tracking-count.v1:" + token).digest("hex").slice(0, 8);

// Collision scan: every physical name used by an EARLIER migration (the numbered SQL files of both databases). Migrations of the same or a later number are NOT scanned (they may legitimately reference the names this
// migration creates, and scanning them would break a merged generator's --check).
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
  let cs = "namespace Hasm.Infrastructure.CompanyDatabase;\n\n// GENERATED by tools/schema/company-0063-stocktake-tracking-count.cjs for the company migration of the per-lot and per-serial stocktake counts (Phase 3.8C S4a, D-491). Do not edit: re-run the generator.\n" +
    "// Physical names are opaque (D-029), derived deterministically from the logical token, and fixed: changing one requires a new migration.\n// StocktakeTrackingCount names the new table together with its columns, constraints, indexes, function and triggers.\npublic static partial class CompanySchema\n{\n";
  for (const e of entities) {
    cs += `    public static class ${e}\n    {\n`;
    if (byToken.has(e)) cs += `        public const string Table = "${byToken.get(e)}";\n`;
    for (const t of tokens.filter((x) => x.startsWith(e + "."))) cs += `        public const string ${t.slice(e.length + 1)} = "${byToken.get(t)}";\n`;
    cs += "    }\n\n";
  }
  cs += "    private static IReadOnlyDictionary<string, string> StocktakeTrackingCountMap { get; } = new Dictionary<string, string>\n    {\n";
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
  if (!ok) { console.error("generated stocktake-tracking-count schema differs from the committed files"); process.exit(1); }
  console.log("stocktake-tracking-count schema files match the generator");
} else { console.error("usage: --write | --check"); process.exit(2); }
