#!/usr/bin/env node
// Deterministic generator for the company migration of the privileged expiry correction register (Phase 3.8C slice S3b, plan docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md S3b, design docs/PHASE-3.8C-DESIGN.md 5.3, owner decisions
// D-219 and D-256 CQ-5 and CQ-17, decision D-483; number 0059, allocated by the lead; to renumber, change MIGRATION below and rename the committed SQL file; the name seed does NOT contain the number).
// SINGLE SOURCE: the SQL template below, written with LOGICAL tokens such as {{ItemExpiryCorrection.NewExpiresOn}}. Every opaque physical name (D-029) is derived as
//   prefix + first 8 hex digits of SHA-256("hasm.company.expiry-correction.v1:" + token)
// (same rules as tools/schema/company-0056-tracking-ledger.cjs: a collision aborts the run; names are fixed once committed). References to names that already exist are written [[Entity.Name]] and resolved from the
// committed generated dictionaries, never re-derived.
// Usage:  node tools/schema/company-0059-expiry-correction.cjs --write | --check
const fs = require("fs");
const path = require("path");
const crypto = require("crypto");

const root = path.resolve(__dirname, "..", "..");
const infra = path.join(root, "src", "backend", "Hasm.Infrastructure");
const MIGRATION = "0059";   // company migration number (allocated by the lead); also the file name
const outSql = path.join(infra, "CompanyDatabase", "Migrations", `${MIGRATION}_company_expiry_correction.sql`);
const outCs = path.join(infra, "CompanyDatabase", "CompanySchema.ExpiryCorrection.cs");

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
const TEMPLATE = `-- Migration ${MIGRATION}: the privileged expiry correction register (Phase 3.8C slice S3b, plan docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md S3b, design docs/PHASE-3.8C-DESIGN.md 5.3, owner decisions D-219 and D-256 (CQ-5, CQ-17), decision D-483).
-- Forward-only and ADDITIVE: ONE new table with its structural guard (one new function, two new triggers and two unique indexes on the NEW table). No existing function, trigger, constraint, table or row is replaced, dropped, read for change or
-- modified: the lot register and the serial register of migration 0054 stay byte-identical and the lot register stays APPEND-ONLY (its guard refuses every UPDATE, D-452); nothing is seeded or backfilled.
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0059-expiry-correction.cjs (logical dictionary: CompanySchema.ExpiryCorrection.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS: the ONE allowed change of an expiry date (CQ-5 as interpreted by the owner: no override of any kind, only a privileged, reasoned, audited correction). The expiry date stored in the lot and serial registers
-- NEVER changes. A correction is a NEW APPEND-ONLY ROW naming the lot OR the serial, the date that was effective when it was made and the new date, a mandatory reason and the user. The EFFECTIVE expiry of a lot or serial is the
-- new date of its latest correction (highest sequence number) and otherwise the register date; every expiry decision (the refusal of an expired dispatch, the receipt of an existing lot) reads the effective date.
-- The history is never rewritten: every correction stays, so the register date, every intermediate date and the final one can be listed.
--
-- WHAT THE GUARD REFUSES, FOR EVERY WRITER (raw SQL included): any UPDATE, DELETE and TRUNCATE (append-only); a correction of an item without the expiry flag; a lot or serial that does not exist or belongs to another item; a
-- lot or serial that has no expiry date to correct; an old date that is not the date effective at that moment (a lost update or a repeated correction); a new date before the manufacturing date of the lot. Corrections of one
-- target form a CHAIN: the guard sets the previous-correction column itself (the sequence number of the correction that was latest when this one was made, none for the first) and a UNIQUE index per target on that column lets exactly one of
-- two concurrent corrections of the same target commit (the second waits for the first and then fails the unique index, which the service reports as expiry_correction_stale). No advisory lock and no table lock is used: the runtime role
-- holds neither the privilege to lock the table nor to update the registers. The table itself refuses an old date equal to the new date, a row that names both or neither of lot and serial,
-- and a reason that is empty, not trimmed or longer than 500 characters. The reason and the user are mandatory; the audit event (old and new date) is written by the service in the same transaction.
-- The runtime role holds SELECT and INSERT only (grants are outside the migration, see CompanyRuntimePrivileges), never UPDATE, DELETE or TRUNCATE.

CREATE TABLE {{ItemExpiryCorrection}} (
    {{ItemExpiryCorrection.Id}} uuid NOT NULL,
    {{ItemExpiryCorrection.Seq}} bigint GENERATED ALWAYS AS IDENTITY,
    {{ItemExpiryCorrection.PrevSeq}} bigint NULL,
    {{ItemExpiryCorrection.ItemId}} uuid NOT NULL,
    {{ItemExpiryCorrection.LotId}} uuid NULL,
    {{ItemExpiryCorrection.SerialId}} uuid NULL,
    {{ItemExpiryCorrection.OldExpiresOn}} date NOT NULL,
    {{ItemExpiryCorrection.NewExpiresOn}} date NOT NULL,
    {{ItemExpiryCorrection.Reason}} varchar(500) NOT NULL,
    {{ItemExpiryCorrection.CorrectedBy}} uuid NOT NULL,
    {{ItemExpiryCorrection.CreatedAtUtc}} timestamptz NOT NULL,
    CONSTRAINT {{ItemExpiryCorrection.Pk}} PRIMARY KEY ({{ItemExpiryCorrection.Id}}),
    CONSTRAINT {{ItemExpiryCorrection.UqSeq}} UNIQUE ({{ItemExpiryCorrection.Seq}}),
    CONSTRAINT {{ItemExpiryCorrection.FkItem}} FOREIGN KEY ({{ItemExpiryCorrection.ItemId}}) REFERENCES [[Item.Table]] ([[Item.Id]]),
    CONSTRAINT {{ItemExpiryCorrection.FkLot}} FOREIGN KEY ({{ItemExpiryCorrection.LotId}}, {{ItemExpiryCorrection.ItemId}}) REFERENCES [[ItemLot.Table]] ([[ItemLot.Id]], [[ItemLot.ItemId]]),
    CONSTRAINT {{ItemExpiryCorrection.FkSerial}} FOREIGN KEY ({{ItemExpiryCorrection.SerialId}}) REFERENCES [[ItemSerial.Table]] ([[ItemSerial.Id]]),
    CONSTRAINT {{ItemExpiryCorrection.CkValues}} CHECK (num_nonnulls({{ItemExpiryCorrection.LotId}}, {{ItemExpiryCorrection.SerialId}}) = 1
        AND {{ItemExpiryCorrection.OldExpiresOn}} <> {{ItemExpiryCorrection.NewExpiresOn}}
        AND {{ItemExpiryCorrection.Reason}} = btrim({{ItemExpiryCorrection.Reason}}) AND char_length({{ItemExpiryCorrection.Reason}}) >= 1)
);
CREATE INDEX {{ItemExpiryCorrection.IxLot}} ON {{ItemExpiryCorrection}} ({{ItemExpiryCorrection.LotId}}, {{ItemExpiryCorrection.Seq}});
CREATE INDEX {{ItemExpiryCorrection.IxSerial}} ON {{ItemExpiryCorrection}} ({{ItemExpiryCorrection.SerialId}}, {{ItemExpiryCorrection.Seq}});
CREATE UNIQUE INDEX {{ItemExpiryCorrection.UqLotChain}} ON {{ItemExpiryCorrection}} ({{ItemExpiryCorrection.LotId}}, COALESCE({{ItemExpiryCorrection.PrevSeq}}, 0)) WHERE {{ItemExpiryCorrection.LotId}} IS NOT NULL;
CREATE UNIQUE INDEX {{ItemExpiryCorrection.UqSerialChain}} ON {{ItemExpiryCorrection}} ({{ItemExpiryCorrection.SerialId}}, COALESCE({{ItemExpiryCorrection.PrevSeq}}, 0)) WHERE {{ItemExpiryCorrection.SerialId}} IS NOT NULL;

CREATE FUNCTION {{ItemExpiryCorrection.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    isexp boolean;
    reg_item uuid;
    reg_exp date;
    reg_mfg date;
    current_exp date;
    prev_seq bigint;
BEGIN
    IF TG_LEVEL = 'STATEMENT' THEN RAISE EXCEPTION 'the expiry correction register is never emptied as a whole'; END IF;
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'the expiry correction register is append-only'; END IF;
    SELECT i.[[Item.HasExpiry]] INTO isexp FROM [[Item.Table]] i WHERE i.[[Item.Id]] = NEW.{{ItemExpiryCorrection.ItemId}};
    IF NOT COALESCE(isexp, false) THEN RAISE EXCEPTION 'expiry_correction_item_not_expiry'; END IF;
    IF NEW.{{ItemExpiryCorrection.LotId}} IS NOT NULL THEN
        SELECT l.[[ItemLot.ItemId]], l.[[ItemLot.ExpiresOn]], l.[[ItemLot.ManufacturedOn]] INTO reg_item, reg_exp, reg_mfg FROM [[ItemLot.Table]] l WHERE l.[[ItemLot.Id]] = NEW.{{ItemExpiryCorrection.LotId}};
        IF NOT FOUND OR reg_item <> NEW.{{ItemExpiryCorrection.ItemId}} THEN RAISE EXCEPTION 'expiry_correction_target_mismatch'; END IF;
        SELECT c.{{ItemExpiryCorrection.Seq}}, c.{{ItemExpiryCorrection.NewExpiresOn}} INTO prev_seq, current_exp FROM {{ItemExpiryCorrection}} c WHERE c.{{ItemExpiryCorrection.LotId}} = NEW.{{ItemExpiryCorrection.LotId}} ORDER BY c.{{ItemExpiryCorrection.Seq}} DESC LIMIT 1;
    ELSE
        SELECT s.[[ItemSerial.ItemId]], s.[[ItemSerial.ExpiresOn]] INTO reg_item, reg_exp FROM [[ItemSerial.Table]] s WHERE s.[[ItemSerial.Id]] = NEW.{{ItemExpiryCorrection.SerialId}};
        IF NOT FOUND OR reg_item <> NEW.{{ItemExpiryCorrection.ItemId}} THEN RAISE EXCEPTION 'expiry_correction_target_mismatch'; END IF;
        SELECT c.{{ItemExpiryCorrection.Seq}}, c.{{ItemExpiryCorrection.NewExpiresOn}} INTO prev_seq, current_exp FROM {{ItemExpiryCorrection}} c WHERE c.{{ItemExpiryCorrection.SerialId}} = NEW.{{ItemExpiryCorrection.SerialId}} ORDER BY c.{{ItemExpiryCorrection.Seq}} DESC LIMIT 1;
    END IF;
    IF reg_exp IS NULL THEN RAISE EXCEPTION 'expiry_correction_no_expiry'; END IF;
    IF NEW.{{ItemExpiryCorrection.OldExpiresOn}} <> COALESCE(current_exp, reg_exp) THEN RAISE EXCEPTION 'expiry_correction_stale'; END IF;
    IF reg_mfg IS NOT NULL AND NEW.{{ItemExpiryCorrection.NewExpiresOn}} < reg_mfg THEN RAISE EXCEPTION 'expiry_correction_before_manufacture'; END IF;
    NEW.{{ItemExpiryCorrection.PrevSeq}} := prev_seq;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{ItemExpiryCorrection.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{ItemExpiryCorrection}} FOR EACH ROW EXECUTE FUNCTION {{ItemExpiryCorrection.FnGuard}}();
CREATE TRIGGER {{ItemExpiryCorrection.TrTruncate}} BEFORE TRUNCATE ON {{ItemExpiryCorrection}} FOR EACH STATEMENT EXECUTE FUNCTION {{ItemExpiryCorrection.FnGuard}}();
`;

function prefixOf(token) {
  const last = token.split(".").pop();
  if (!token.includes(".")) return "t_";
  if (/^Fn[A-Z]/.test(last)) return "f_";
  if (/^Tr[A-Z]/.test(last)) return "r_";
  if (/^(Pk|Uq|Fk|Ck|Ix)([A-Z]|$)/.test(last)) return "k_";
  return "c_";
}
const physical = (token) => prefixOf(token) + crypto.createHash("sha256").update("hasm.company.expiry-correction.v1:" + token).digest("hex").slice(0, 8);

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
  let cs = "namespace Hasm.Infrastructure.CompanyDatabase;\n\n// GENERATED by tools/schema/company-0059-expiry-correction.cjs for the company migration of the privileged expiry correction register (Phase 3.8C slice S3b, D-483). Do not edit: re-run the generator.\n" +
    "// Physical names are opaque (D-029), derived deterministically from the logical token, and fixed: changing one requires a new migration.\n// ItemExpiryCorrection names the new table together with its columns, constraints, indexes, function and triggers.\npublic static partial class CompanySchema\n{\n";
  for (const e of entities) {
    cs += `    public static class ${e}\n    {\n`;
    if (byToken.has(e)) cs += `        public const string Table = "${byToken.get(e)}";\n`;
    for (const t of tokens.filter((x) => x.startsWith(e + "."))) cs += `        public const string ${t.slice(e.length + 1)} = "${byToken.get(t)}";\n`;
    cs += "    }\n\n";
  }
  cs += "    private static IReadOnlyDictionary<string, string> ExpiryCorrectionMap { get; } = new Dictionary<string, string>\n    {\n";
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
  if (!ok) { console.error("generated expiry-correction schema differs from the committed files"); process.exit(1); }
  console.log("expiry-correction schema files match the generator");
} else { console.error("usage: --write | --check"); process.exit(2); }
