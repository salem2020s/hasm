#!/usr/bin/env node
// Deterministic generator for the company migration of the tracking settings singleton (the "expiring soon" window; Phase 3.8C slice S3a, plan docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md S3a and OQ-6, decision D-486;
// number 0060, allocated by the lead; to renumber, change MIGRATION below and rename the committed SQL file; the name seed does NOT contain the number).
// SINGLE SOURCE: the SQL template below, written with LOGICAL tokens such as {{TrackingSettings.ExpiringSoonDays}}. Every opaque physical name (D-029) is derived as
//   prefix + first 8 hex digits of SHA-256("hasm.company.tracking-settings.v1:" + token)
// (same rules as tools/schema/company-0056-tracking-ledger.cjs: a collision aborts the run; names are fixed once committed). References to names that already exist are written [[Entity.Name]] and resolved from the
// committed generated dictionaries, never re-derived.
// Usage:  node tools/schema/company-0060-tracking-settings.cjs --write | --check
const fs = require("fs");
const path = require("path");
const crypto = require("crypto");

const root = path.resolve(__dirname, "..", "..");
const infra = path.join(root, "src", "backend", "Hasm.Infrastructure");
const MIGRATION = "0060";   // company migration number (allocated by the lead); also the file name
const outSql = path.join(infra, "CompanyDatabase", "Migrations", `${MIGRATION}_company_tracking_settings.sql`);
const outCs = path.join(infra, "CompanyDatabase", "CompanySchema.TrackingSettings.cs");

function parseDictionary(file) {
  const text = fs.readFileSync(path.join(infra, "CompanyDatabase", file), "utf8");
  const map = new Map();
  for (const m of text.matchAll(/public static class (\w+)\s*\{([\s\S]*?)\n    \}/g))
    for (const c of m[2].matchAll(/public const string (\w+) = "([tcfkr]_[0-9a-f]{8})";/g)) map.set(`${m[1]}.${c[1]}`, c[2]);
  return map;
}
const EXISTING = new Map(["CompanySchema.Inventory.cs", "CompanySchema.LotSerialRegisters.cs"].flatMap((f) => [...parseDictionary(f)]));
const ext = (key) => { const v = EXISTING.get(key); if (!v) throw new Error("unknown existing name " + key); return v; };

// NOTE (outside the SQL template, the generated SQL is unchanged by it): like the 0044 to 0058 functions, the trigger function is NOT SECURITY DEFINER and sets no search_path; its unqualified relation names are
// safe only because the runtime role holds no CREATE and no TEMP privilege (CompanyRuntimePrivileges reports a violation otherwise). It uses no dynamic SQL.
const TEMPLATE = `-- Migration ${MIGRATION}: the per-company tracking settings singleton holding the "expiring soon" window (Phase 3.8C slice S3a, plan docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md S3a and OQ-6, decision D-486).
-- Forward-only and ADDITIVE: ONE new table with its structural guard (one new function, two new triggers on the NEW table) and ONE seeded row (the default of 30 days, OQ-6). No existing function, trigger, constraint, table or row is replaced, dropped or modified.
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0060-tracking-settings.cjs (logical dictionary: CompanySchema.TrackingSettings.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS: the number of days before the effective expiry date within which a lot or serial is shown as "expiring soon". It is DISPLAY ONLY: it never affects a posting or a refusal (only expired stock is refused, D-481); the derived expiry state is never stored.
-- Zero switches the "expiring soon" state off. The row is a permanent singleton (id 1, seeded); the guard refuses INSERT, DELETE and TRUNCATE and lets an UPDATE through only as a counted (+1) and dated revision with the id unchanged.
-- The runtime role holds SELECT and UPDATE (the change is audited by the service in the same transaction), never INSERT, DELETE or TRUNCATE (see CompanyRuntimePrivileges).

CREATE TABLE {{TrackingSettings}} (
    {{TrackingSettings.Id}} smallint NOT NULL,
    {{TrackingSettings.ExpiringSoonDays}} integer NOT NULL,
    {{TrackingSettings.Revision}} bigint NOT NULL DEFAULT 0,
    {{TrackingSettings.UpdatedBy}} uuid NULL,
    {{TrackingSettings.UpdatedAtUtc}} timestamptz NULL,
    CONSTRAINT {{TrackingSettings.Pk}} PRIMARY KEY ({{TrackingSettings.Id}}),
    CONSTRAINT {{TrackingSettings.CkSingle}} CHECK ({{TrackingSettings.Id}} = 1),
    CONSTRAINT {{TrackingSettings.CkDays}} CHECK ({{TrackingSettings.ExpiringSoonDays}} BETWEEN 0 AND 365)
);
INSERT INTO {{TrackingSettings}} ({{TrackingSettings.Id}}, {{TrackingSettings.ExpiringSoonDays}}) VALUES (1, 30);

CREATE FUNCTION {{TrackingSettings.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'the tracking settings are never emptied'; END IF;
    IF TG_OP <> 'UPDATE' THEN RAISE EXCEPTION 'the tracking settings row is permanent'; END IF;
    IF NEW.{{TrackingSettings.Id}} <> OLD.{{TrackingSettings.Id}} THEN RAISE EXCEPTION 'the tracking settings row is permanent'; END IF;
    IF NEW.{{TrackingSettings.Revision}} <> OLD.{{TrackingSettings.Revision}} + 1 OR NEW.{{TrackingSettings.UpdatedAtUtc}} IS NULL OR NEW.{{TrackingSettings.UpdatedBy}} IS NULL THEN RAISE EXCEPTION 'the tracking settings change only as a counted, dated and attributed revision'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{TrackingSettings.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{TrackingSettings}} FOR EACH ROW EXECUTE FUNCTION {{TrackingSettings.FnGuard}}();
CREATE TRIGGER {{TrackingSettings.TrTruncate}} BEFORE TRUNCATE ON {{TrackingSettings}} FOR EACH STATEMENT EXECUTE FUNCTION {{TrackingSettings.FnGuard}}();
`;

function prefixOf(token) {
  const last = token.split(".").pop();
  if (!token.includes(".")) return "t_";
  if (/^Fn[A-Z]/.test(last)) return "f_";
  if (/^Tr[A-Z]/.test(last)) return "r_";
  if (/^(Pk|Uq|Fk|Ck|Ix)([A-Z]|$)/.test(last)) return "k_";
  return "c_";
}
const physical = (token) => prefixOf(token) + crypto.createHash("sha256").update("hasm.company.tracking-settings.v1:" + token).digest("hex").slice(0, 8);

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
  let cs = "namespace Hasm.Infrastructure.CompanyDatabase;\n\n// GENERATED by tools/schema/company-0060-tracking-settings.cjs for the company migration of the tracking settings singleton (Phase 3.8C slice S3a, D-486). Do not edit: re-run the generator.\n" +
    "// Physical names are opaque (D-029), derived deterministically from the logical token, and fixed: changing one requires a new migration.\n// TrackingSettings names the new table together with its columns, constraints, function and triggers.\npublic static partial class CompanySchema\n{\n";
  for (const e of entities) {
    cs += `    public static class ${e}\n    {\n`;
    if (byToken.has(e)) cs += `        public const string Table = "${byToken.get(e)}";\n`;
    for (const t of tokens.filter((x) => x.startsWith(e + "."))) cs += `        public const string ${t.slice(e.length + 1)} = "${byToken.get(t)}";\n`;
    cs += "    }\n\n";
  }
  cs += "    private static IReadOnlyDictionary<string, string> TrackingSettingsMap { get; } = new Dictionary<string, string>\n    {\n";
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
  if (!ok) { console.error("generated tracking-settings schema differs from the committed files"); process.exit(1); }
  console.log("tracking-settings schema files match the generator");
} else { console.error("usage: --write | --check"); process.exit(2); }
