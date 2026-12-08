#!/usr/bin/env node
// Deterministic generator for the company migration of the quantity-only tracking acknowledgement (Phase 3.8C, owner decision OQ-3 option (b) of 2026-12-08, D-485 (2), decision D-488; number 0062, allocated by the lead; to renumber,
// change MIGRATION below and rename the committed SQL file; the name seed does NOT contain the number).
// SINGLE SOURCE: the SQL template below, written with LOGICAL tokens such as {{TrackingQuantityOnlyAck.Reason}}. Every opaque physical name (D-029) is derived as
//   prefix + first 8 hex digits of SHA-256("hasm.company.tracking-ack.v1:" + token)
// (same rules as tools/schema/company-0056-tracking-ledger.cjs: a collision aborts the run; names are fixed once committed).
// Usage:  node tools/schema/company-0062-tracking-ack.cjs --write | --check
const fs = require("fs");
const path = require("path");
const crypto = require("crypto");

const root = path.resolve(__dirname, "..", "..");
const infra = path.join(root, "src", "backend", "Hasm.Infrastructure");
const MIGRATION = "0062";   // company migration number (allocated by the lead); also the file name
const outSql = path.join(infra, "CompanyDatabase", "Migrations", `${MIGRATION}_company_tracking_ack.sql`);
const outCs = path.join(infra, "CompanyDatabase", "CompanySchema.TrackingAck.cs");

// This migration references no existing physical name.
const ext = (key) => { throw new Error("unknown existing name " + key); };

// NOTE (outside the SQL template): like the 0044 to 0061 functions, the trigger function is NOT SECURITY DEFINER and sets no search_path; it reads no other relation and uses no dynamic SQL.
const TEMPLATE = `-- Migration ${MIGRATION}: the explicit, audited company acknowledgement that serial tracking is QUANTITY-ONLY (Phase 3.8C, owner decision OQ-3 option (b) of 2026-12-08, D-485 (2), decision D-488).
-- Forward-only and ADDITIVE: ONE new table with its structural guard (one new function, two new triggers). No existing function, trigger, constraint, table or row is replaced, dropped, read for change or modified; nothing is seeded
-- or backfilled: a company has NO acknowledgement until its operator records one.
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0062-tracking-ack.cjs (logical dictionary: CompanySchema.TrackingAck.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS: the record that the company knows that lot and serial tracking is a QUANTITY and IDENTITY register only and gives NO specific-identification costing (D-256 CQ-10/11): the cost of a serial item is still the cost
-- method of its item group, never the cost of the individual serial. Goods that need individual serial-specific costing stay unsupported (activation of tracked-item posting is refused until this acknowledgement exists). The row has
-- NO cost effect and no amount.
--
-- WHAT THE GUARD REFUSES, FOR EVERY WRITER (raw SQL and the owner connection included): any UPDATE, DELETE and TRUNCATE (append-only: the acknowledgement can be recorded once and never changed or withdrawn). The table allows ONE row
-- (the kind is the primary key and the only value allowed is 1), so a second acknowledgement is refused by PostgreSQL (the service reads first and treats it as idempotent). The time of the acknowledgement is assigned by the guard
-- itself (clock_timestamp()) and overwrites any value the writer supplied. The person (the responsible person named by the operator) and the reason are mandatory and trimmed. The audit event is written by the service in the
-- same transaction. The runtime role holds NO privilege on this table (it is read and written only by the offline Hasm.Admin command on the owner connection; see CompanyRuntimePrivileges: a table that is not listed is not accessible).

CREATE TABLE {{TrackingQuantityOnlyAck}} (
    {{TrackingQuantityOnlyAck.Kind}} smallint NOT NULL,
    {{TrackingQuantityOnlyAck.AcknowledgedBy}} varchar(200) NOT NULL,
    {{TrackingQuantityOnlyAck.Reason}} varchar(500) NOT NULL,
    {{TrackingQuantityOnlyAck.AcknowledgedAtUtc}} timestamptz NOT NULL,
    CONSTRAINT {{TrackingQuantityOnlyAck.Pk}} PRIMARY KEY ({{TrackingQuantityOnlyAck.Kind}}),
    CONSTRAINT {{TrackingQuantityOnlyAck.CkValues}} CHECK ({{TrackingQuantityOnlyAck.Kind}} = 1
        AND {{TrackingQuantityOnlyAck.AcknowledgedBy}} = btrim({{TrackingQuantityOnlyAck.AcknowledgedBy}}) AND char_length({{TrackingQuantityOnlyAck.AcknowledgedBy}}) >= 1
        AND {{TrackingQuantityOnlyAck.Reason}} = btrim({{TrackingQuantityOnlyAck.Reason}}) AND char_length({{TrackingQuantityOnlyAck.Reason}}) >= 1)
);

CREATE FUNCTION {{TrackingQuantityOnlyAck.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'the tracking acknowledgement is never emptied as a whole'; END IF;
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'the tracking acknowledgement is append-only'; END IF;
    NEW.{{TrackingQuantityOnlyAck.AcknowledgedAtUtc}} := clock_timestamp();
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{TrackingQuantityOnlyAck.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{TrackingQuantityOnlyAck}} FOR EACH ROW EXECUTE FUNCTION {{TrackingQuantityOnlyAck.FnGuard}}();
CREATE TRIGGER {{TrackingQuantityOnlyAck.TrTruncate}} BEFORE TRUNCATE ON {{TrackingQuantityOnlyAck}} FOR EACH STATEMENT EXECUTE FUNCTION {{TrackingQuantityOnlyAck.FnGuard}}();
`;

function prefixOf(token) {
  const last = token.split(".").pop();
  if (!token.includes(".")) return "t_";
  if (/^Fn[A-Z]/.test(last)) return "f_";
  if (/^Tr[A-Z]/.test(last)) return "r_";
  if (/^(Pk|Uq|Fk|Ck|Ix)([A-Z]|$)/.test(last)) return "k_";
  return "c_";
}
const physical = (token) => prefixOf(token) + crypto.createHash("sha256").update("hasm.company.tracking-ack.v1:" + token).digest("hex").slice(0, 8);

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
  let cs = "namespace Hasm.Infrastructure.CompanyDatabase;\n\n// GENERATED by tools/schema/company-0062-tracking-ack.cjs for the company migration of the quantity-only tracking acknowledgement (Phase 3.8C, OQ-3 (b), D-488). Do not edit: re-run the generator.\n" +
    "// Physical names are opaque (D-029), derived deterministically from the logical token, and fixed: changing one requires a new migration.\n// TrackingQuantityOnlyAck names the new table together with its columns, constraints, indexes, function and triggers.\npublic static partial class CompanySchema\n{\n";
  for (const e of entities) {
    cs += `    public static class ${e}\n    {\n`;
    if (byToken.has(e)) cs += `        public const string Table = "${byToken.get(e)}";\n`;
    for (const t of tokens.filter((x) => x.startsWith(e + "."))) cs += `        public const string ${t.slice(e.length + 1)} = "${byToken.get(t)}";\n`;
    cs += "    }\n\n";
  }
  cs += "    private static IReadOnlyDictionary<string, string> TrackingAckMap { get; } = new Dictionary<string, string>\n    {\n";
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
  if (!ok) { console.error("generated tracking-ack schema differs from the committed files"); process.exit(1); }
  console.log("tracking-ack schema files match the generator");
} else { console.error("usage: --write | --check"); process.exit(2); }
