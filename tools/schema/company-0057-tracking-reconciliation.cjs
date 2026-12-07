#!/usr/bin/env node
// Deterministic generator for the company migration of the tracking RECONCILIATION triggers and the flag-OFF rule (Phase 3.8C slice S2b, design docs/PHASE-3.8C-DESIGN.md 5.1, 5.2 and 11 (T1, T10), implementation plan
// docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md S2b, owner decisions D-219 and D-256, record D-470; number 0057, allocated by merge order; to renumber, change MIGRATION below and rename the committed SQL file; the name seed does NOT contain the number,
// so a renumbering touches nothing else).
// SINGLE SOURCE: the SQL template below, written with LOGICAL tokens such as {{TrackingReconcile.FnCore}}. Every opaque physical name (D-029) is derived as
//   prefix + first 8 hex digits of SHA-256("hasm.company.tracking-reconciliation.v1:" + token)
// (same rules as tools/schema/company-0056-tracking-ledger.cjs: a collision aborts the run; names are fixed once committed). References to names that already exist (migrations 0005, 0012, 0013, 0014, 0054, 0056 and others)
// are written [[Entity.Name]] and resolved from the committed generated dictionaries, never re-derived.
// Usage:  node tools/schema/company-0057-tracking-reconciliation.cjs --write | --check
const fs = require("fs");
const path = require("path");
const crypto = require("crypto");

const root = path.resolve(__dirname, "..", "..");
const infra = path.join(root, "src", "backend", "Hasm.Infrastructure");
const MIGRATION = "0057";   // company migration number (merge order); also the file name
const outSql = path.join(infra, "CompanyDatabase", "Migrations", `${MIGRATION}_company_tracking_reconciliation.sql`);
const outCs = path.join(infra, "CompanyDatabase", "CompanySchema.TrackingReconciliation.cs");

function parseDictionary(file) {
  const text = fs.readFileSync(path.join(infra, "CompanyDatabase", file), "utf8");
  const map = new Map();
  for (const m of text.matchAll(/public static class (\w+)\s*\{([\s\S]*?)\n    \}/g))
    for (const c of m[2].matchAll(/public const string (\w+) = "([tcfkr]_[0-9a-f]{8})";/g)) map.set(`${m[1]}.${c[1]}`, c[2]);
  return map;
}
const EXISTING = new Map(["CompanySchema.Inventory.cs", "CompanySchema.Costing.cs", "CompanySchema.LotSerialRegisters.cs", "CompanySchema.TrackingLedger.cs"].flatMap((f) => [...parseDictionary(f)]));
const ext = (key) => { const v = EXISTING.get(key); if (!v) throw new Error("unknown existing name " + key); return v; };

// NOTE: like the 0044 to 0056 functions, the trigger functions of the template are NOT SECURITY DEFINER and set no search_path; their unqualified relation names are safe only because the runtime role holds
// no CREATE and no TEMP privilege (CompanyRuntimePrivileges reports a violation otherwise). They use no dynamic SQL. They run with the privileges of the writer, who already holds SELECT on every table they read and UPDATE on the cost
// position (the row lock FOR NO KEY UPDATE needs it); no grant changes. This comment is outside the SQL template: the generated SQL is unchanged by it.
const TEMPLATE = `-- Migration ${MIGRATION}: the reconciliation of the tracking ledger with the cost position from BOTH sides, and the "no tracking balance" rule of switching a tracking flag OFF (Phase 3.8C slice S2b, design docs/PHASE-3.8C-DESIGN.md sections 5.1, 5.2 and 11 (T1, T9, T10), plan docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md S2b, owner decisions D-219 and D-256, record D-470).
-- Forward-only and ADDITIVE: NEW functions and NEW triggers only; no table is created, no column added, no row written, no grant changed. Three of the triggers sit on tables that already exist and are named here on purpose (plan section 3 rule 1): a deferred constraint trigger on the COST ENTRY table of
-- migration 0014 (the hot table: it runs after every cost entry), and a row trigger on the ITEM table (BEFORE UPDATE, only when a tracking flag goes from on to off). The triggers of the tracking tables of migration 0056 are new triggers on tables of the same phase.
-- No existing function, trigger, constraint, index, table or row is replaced, dropped, disabled, read for change or modified (the triggers of migrations 0020, 0054 and 0056 on the item, tracking and serial tables stay and keep their own refusals). NOTHING WRITES the tracking tables yet: the posting of tracked
-- items stays refused by the services (tracked_item_not_supported_yet) until slice S2c, so production behaviour is unchanged and every new trigger finds nothing to compare. Opaque physical names (D-029) generated deterministically by tools/schema/company-0057-tracking-reconciliation.cjs
-- (logical dictionary: CompanySchema.TrackingReconciliation.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS (1), T1 from the TRACKING side: at commit, for every item and warehouse that a tracking entry or a tracking balance touched in the transaction, the TRACKED QUANTITY (the sum of the lot balances plus the number of serial numbers in stock in that warehouse) must equal the
-- quantity of the cost position of the item and warehouse (no position row counts as zero). One shared comparison function is called by the three triggers. It takes the position row lock (FOR NO KEY UPDATE, the lock the costing engine's own update takes) BEFORE it reads the lot and serial figures, so two
-- concurrent transactions cannot both pass on a stale figure: the second waits for the first and then reads what it committed (under REPEATABLE READ the lock raises a serialization failure instead of passing on the old snapshot).
-- An item that carries BOTH a lot and a serial flag is counted as the sum of both ledgers (a serial entry names no lot): a writer that records the same unit as a lot entry AND as a serial entry double counts and aborts at commit (fail closed; recorded as a requirement of slice S2c in D-470).
--
-- WHAT THIS IS (2), T1 from the COST side: a deferred constraint trigger on every cost entry makes the same comparison, but only for an item that is tracked AT THAT MOMENT (the lot, serial or expiry flag on the item row). The first statement of the trigger is the primary-key lookup of the item row; an item that is not
-- tracked leaves at once, before any position, balance or serial figure is read, so the cost of an ordinary stock posting is one index lookup per cost entry at commit. A cost entry written for a tracked item with no tracking rows at all (another caller, a future path that forgets the tracking, raw SQL) therefore aborts at commit.
-- A tracked item that already holds stock with no tracking (a legacy item, frozen today, plan CQ-15) cannot be posted: the engine refuses it, and the commit check would too.
--
-- WHAT THIS IS (3), T10: switching a tracking flag (lot, serial or expiry) OFF is refused (tracking_change_item_has_tracking_balance) while the item has a tracking balance: a lot balance other than zero or a serial number in stock. The check is a NEW function and trigger (the S1b trigger of migration 0054
-- is untouched): it fires only when a flag goes from on to off, it runs while the item row is locked by the UPDATE (every stock path takes the item row FOR SHARE before it writes, so a flag change and a posting serialise), and it also locks the cost positions of the item (FOR NO KEY UPDATE) so that a posting
-- committed after the snapshot of a REPEATABLE READ transaction is seen as a serialization failure rather than missed. Switching a flag OFF for an item whose tracking history is fully consumed (all balances zero, no serial in stock) stays allowed; its history stays.

CREATE FUNCTION {{TrackingReconcile.FnCore}}(p_item uuid, p_warehouse uuid) RETURNS void LANGUAGE plpgsql AS $$
DECLARE
    pos numeric;
    lots numeric;
    serials bigint;
BEGIN
    SELECT p.[[CostPosition.Quantity]] INTO pos FROM [[CostPosition.Table]] p WHERE p.[[CostPosition.ItemId]] = p_item AND p.[[CostPosition.WarehouseId]] = p_warehouse FOR NO KEY UPDATE;
    SELECT COALESCE(SUM(b.[[ItemTrackingBalance.Quantity]]), 0) INTO lots FROM [[ItemTrackingBalance.Table]] b WHERE b.[[ItemTrackingBalance.ItemId]] = p_item AND b.[[ItemTrackingBalance.WarehouseId]] = p_warehouse;
    SELECT count(*) INTO serials FROM [[ItemSerial.Table]] s WHERE s.[[ItemSerial.ItemId]] = p_item AND s.[[ItemSerial.State]] = 1 AND s.[[ItemSerial.WarehouseId]] = p_warehouse;
    IF lots + serials <> COALESCE(pos, 0) THEN RAISE EXCEPTION 'the tracked quantity of an item in a warehouse equals its cost position'; END IF;
END;
$$;

CREATE FUNCTION {{TrackingReconcile.FnEntry}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    PERFORM {{TrackingReconcile.FnCore}}(NEW.[[ItemTrackingEntry.ItemId]], NEW.[[ItemTrackingEntry.WarehouseId]]);
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER {{TrackingReconcile.TrEntry}} AFTER INSERT ON [[ItemTrackingEntry.Table]] DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION {{TrackingReconcile.FnEntry}}();

CREATE FUNCTION {{TrackingReconcile.FnBalance}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    PERFORM {{TrackingReconcile.FnCore}}(NEW.[[ItemTrackingBalance.ItemId]], NEW.[[ItemTrackingBalance.WarehouseId]]);
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER {{TrackingReconcile.TrBalance}} AFTER INSERT OR UPDATE ON [[ItemTrackingBalance.Table]] DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION {{TrackingReconcile.FnBalance}}();

CREATE FUNCTION {{TrackingReconcile.FnCost}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    tracked boolean;
BEGIN
    SELECT (i.[[Item.IsLot]] OR i.[[Item.IsSerial]] OR i.[[Item.HasExpiry]]) INTO tracked FROM [[Item.Table]] i WHERE i.[[Item.Id]] = NEW.[[CostEntry.ItemId]];
    IF COALESCE(tracked, false) THEN PERFORM {{TrackingReconcile.FnCore}}(NEW.[[CostEntry.ItemId]], NEW.[[CostEntry.WarehouseId]]); END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER {{TrackingReconcile.TrCost}} AFTER INSERT ON [[CostEntry.Table]] DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION {{TrackingReconcile.FnCost}}();

CREATE FUNCTION {{ItemTrackingOff.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    PERFORM p.[[CostPosition.Id]] FROM [[CostPosition.Table]] p WHERE p.[[CostPosition.ItemId]] = NEW.[[Item.Id]] FOR NO KEY UPDATE;
    IF EXISTS (SELECT 1 FROM [[ItemTrackingBalance.Table]] b WHERE b.[[ItemTrackingBalance.ItemId]] = NEW.[[Item.Id]] AND b.[[ItemTrackingBalance.Quantity]] <> 0)
       OR EXISTS (SELECT 1 FROM [[ItemSerial.Table]] s WHERE s.[[ItemSerial.ItemId]] = NEW.[[Item.Id]] AND s.[[ItemSerial.State]] = 1) THEN
        RAISE EXCEPTION 'tracking_change_item_has_tracking_balance';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{ItemTrackingOff.TrGuard}} BEFORE UPDATE ON [[Item.Table]] FOR EACH ROW
    WHEN ((OLD.[[Item.IsLot]] AND NOT NEW.[[Item.IsLot]]) OR (OLD.[[Item.IsSerial]] AND NOT NEW.[[Item.IsSerial]]) OR (OLD.[[Item.HasExpiry]] AND NOT NEW.[[Item.HasExpiry]])) EXECUTE FUNCTION {{ItemTrackingOff.FnGuard}}();
`;

function prefixOf(token) {
  const last = token.split(".").pop();
  if (!token.includes(".")) return "t_";
  if (/^Fn[A-Z]/.test(last)) return "f_";
  if (/^Tr[A-Z]/.test(last)) return "r_";
  if (/^(Pk|Uq|Fk|Ck|Ix)([A-Z]|$)/.test(last)) return "k_";
  return "c_";
}
const physical = (token) => prefixOf(token) + crypto.createHash("sha256").update("hasm.company.tracking-reconciliation.v1:" + token).digest("hex").slice(0, 8);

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
  let cs = "namespace Hasm.Infrastructure.CompanyDatabase;\n\n// GENERATED by tools/schema/company-0057-tracking-reconciliation.cjs for the company migration of the tracking reconciliation triggers and the flag-OFF rule (Phase 3.8C slice S2b). Do not edit: re-run the generator.\n" +
    "// Physical names are opaque (D-029), derived deterministically from the logical token, and fixed: changing one requires a new migration.\n// TrackingReconcile names the shared comparison function and the three deferred constraint triggers (tracking entries, tracking balances, cost entries) with their trigger functions; ItemTrackingOff names the function and trigger that refuse switching a tracking flag OFF while a tracking balance exists.\npublic static partial class CompanySchema\n{\n";
  for (const e of entities) {
    cs += `    public static class ${e}\n    {\n`;
    if (byToken.has(e)) cs += `        public const string Table = "${byToken.get(e)}";\n`;
    for (const t of tokens.filter((x) => x.startsWith(e + "."))) cs += `        public const string ${t.slice(e.length + 1)} = "${byToken.get(t)}";\n`;
    cs += "    }\n\n";
  }
  cs += "    private static IReadOnlyDictionary<string, string> TrackingReconciliationMap { get; } = new Dictionary<string, string>\n    {\n";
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
  if (!ok) { console.error("generated tracking-reconciliation schema differs from the committed files"); process.exit(1); }
  console.log("tracking-reconciliation schema files match the generator");
} else { console.error("usage: --write | --check"); process.exit(2); }
