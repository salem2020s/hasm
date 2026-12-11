#!/usr/bin/env node
// Deterministic generator for the company migration of Phase 3.16 slice S1 "sales foundation" (DRAFT number 0068, NOT AUTHORIZED, branch only; to renumber, change MIGRATION below and rename the committed SQL file;
// the name seed does NOT contain the number, so a renumbering touches nothing else).
// SINGLE SOURCE: the SQL template below, written with LOGICAL tokens such as {{SalesDocumentHeader.Reference}}. Every opaque physical name (D-029) is derived as
//   prefix + first 8 hex digits of SHA-256("hasm.company.sales-foundation.v1:" + token)
// (same rules as tools/schema/company-0044-physical-event.cjs: a collision aborts the run; names are fixed once committed). References to names that already exist (migration 0028) are written
// [[Entity.Name]] and resolved from the committed generated dictionaries, never re-derived.
// Usage:  node tools/schema/company-0068-sales-foundation.cjs --write | --check
const fs = require("fs");
const path = require("path");
const crypto = require("crypto");

const root = path.resolve(__dirname, "..", "..");
const infra = path.join(root, "src", "backend", "Hasm.Infrastructure");
const MIGRATION = "0068";   // company migration number (merge order); also the file name
const outSql = path.join(infra, "CompanyDatabase", "Migrations", `${MIGRATION}_company_sales_foundation.sql`);
const outCs = path.join(infra, "CompanyDatabase", "CompanySchema.SalesFoundation.cs");

function parseDictionary(file) {
  const text = fs.readFileSync(path.join(infra, "CompanyDatabase", file), "utf8");
  const map = new Map();
  for (const m of text.matchAll(/public static class (\w+)\s*\{([\s\S]*?)\n    \}/g))
    for (const c of m[2].matchAll(/public const string (\w+) = "([tcfkr]_[0-9a-f]{8})";/g)) map.set(`${m[1]}.${c[1]}`, c[2]);
  return map;
}
const EXISTING = new Map([...parseDictionary("CompanySchema.Commercial.cs"), ...parseDictionary("CompanySchema.Parties.cs"), ...parseDictionary("CompanySchema.PartyRoles.cs")]);
const ext = (key) => { const v = EXISTING.get(key); if (!v) throw new Error("unknown existing name " + key); return v; };

// NOTE: like the 0044 and 0045 functions, the trigger functions of the template are NOT SECURITY DEFINER and set no search_path; their unqualified relation names are safe only because the runtime role holds
// no CREATE and no TEMP privilege (CompanyRuntimePrivileges reports a violation otherwise). This comment is outside the SQL template: the generated SQL is unchanged by it.
const TEMPLATE = `-- Migration ${MIGRATION}: sales foundation (Phase 3.16 slice S1). Forward-only and ADDITIVE: ONE new table with its guard; no existing object is dropped, replaced or modified, no existing row is read or modified, nothing is seeded.
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0068-sales-foundation.cjs (logical dictionary: CompanySchema.SalesFoundation.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS (docs/PHASE-3.16.md section 4 and slice S1): the SALES-SPECIFIC data of a sales commercial document (quotation, sales_order, delivery_note, sales_invoice, sales_return), as a side table, so the merged 3.13 tables and
-- guards stay untouched. The header carries a reference text, the customer's own document reference and the sales representative reference. It carries NO price, discount, tax, total or cost (the client sends none; prices come from the
-- existing server-side quote path and are sealed by the commercial document), NO journal, stock, receivable, cash or commission effect, and nothing in the application activates a sales document type or grants the permission codes
-- (production registers no sales type before its activation; no preset holds the codes), so the table stays empty in production.
-- Invariants enforced by PostgreSQL:
--   * a header is written only for a DRAFT document of a sales type; it is never removed; its revision rises by exactly one per change; once the document leaves the draft status the header can no longer be changed (the
--     representative is therefore sealed with the document, Q-S6 default: reference only, no change after approval);
--   * the party of the document is an ACTIVE party holding an ACTIVE Customer role (read under a share lock, so a concurrent deactivation waits);
--   * a representative reference names an ACTIVE sales representative (share-locked while the header is written);
--   * the texts are trimmed and have fixed lengths; no TRUNCATE. The runtime role holds SELECT, INSERT and UPDATE (grants are outside the migration, see CompanyRuntimePrivileges), never DELETE or TRUNCATE.

CREATE TABLE {{SalesDocumentHeader}} (
    {{SalesDocumentHeader.DocumentId}} uuid NOT NULL,
    {{SalesDocumentHeader.Reference}} varchar(200) NULL,
    {{SalesDocumentHeader.CustomerReference}} varchar(64) NULL,
    {{SalesDocumentHeader.RepresentativeId}} uuid NULL,
    {{SalesDocumentHeader.Revision}} bigint NOT NULL,
    {{SalesDocumentHeader.CreatedBy}} uuid NOT NULL,
    {{SalesDocumentHeader.CreatedAtUtc}} timestamptz NOT NULL,
    {{SalesDocumentHeader.UpdatedBy}} uuid NOT NULL,
    {{SalesDocumentHeader.UpdatedAtUtc}} timestamptz NOT NULL,
    CONSTRAINT {{SalesDocumentHeader.Pk}} PRIMARY KEY ({{SalesDocumentHeader.DocumentId}}),
    CONSTRAINT {{SalesDocumentHeader.FkDocument}} FOREIGN KEY ({{SalesDocumentHeader.DocumentId}}) REFERENCES [[CommercialDocument.Table]] ([[CommercialDocument.Id]]),
    CONSTRAINT {{SalesDocumentHeader.FkRepresentative}} FOREIGN KEY ({{SalesDocumentHeader.RepresentativeId}}) REFERENCES [[SalesRepresentative.Table]] ([[SalesRepresentative.Id]]),
    CONSTRAINT {{SalesDocumentHeader.CkValues}} CHECK ({{SalesDocumentHeader.Revision}} >= 1
        AND ({{SalesDocumentHeader.Reference}} IS NULL OR (char_length({{SalesDocumentHeader.Reference}}) BETWEEN 1 AND 200 AND {{SalesDocumentHeader.Reference}} = btrim({{SalesDocumentHeader.Reference}})))
        AND ({{SalesDocumentHeader.CustomerReference}} IS NULL OR (char_length({{SalesDocumentHeader.CustomerReference}}) BETWEEN 1 AND 64 AND {{SalesDocumentHeader.CustomerReference}} = btrim({{SalesDocumentHeader.CustomerReference}}))))
);
CREATE INDEX {{SalesDocumentHeader.IxRepresentative}} ON {{SalesDocumentHeader}} ({{SalesDocumentHeader.RepresentativeId}}) WHERE {{SalesDocumentHeader.RepresentativeId}} IS NOT NULL;

-- the header: written only for a DRAFT document of a sales type, never removed, one revision step per change. The document row is share-locked FIRST (the order of a link, a short close and a document edit: the document row
-- first), so a concurrent submission or cancellation waits for this transaction and the header is then frozen with the document.
CREATE FUNCTION {{SalesDocumentHeader.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    dstatus smallint; dtype varchar; dparty uuid; ok boolean;
BEGIN
    IF TG_OP NOT IN ('INSERT', 'UPDATE') THEN RAISE EXCEPTION 'sales header records are never removed'; END IF;
    PERFORM 1 FROM [[CommercialDocument.Table]] d WHERE d.[[CommercialDocument.Id]] = NEW.{{SalesDocumentHeader.DocumentId}} FOR SHARE;
    SELECT d.[[CommercialDocument.Status]], d.[[CommercialDocument.DocType]], d.[[CommercialDocument.PartyId]] INTO dstatus, dtype, dparty FROM [[CommercialDocument.Table]] d WHERE d.[[CommercialDocument.Id]] = NEW.{{SalesDocumentHeader.DocumentId}};
    IF dstatus IS DISTINCT FROM 1 THEN RAISE EXCEPTION 'a sales header is written only while its document is a draft'; END IF;
    IF dtype NOT IN ('quotation', 'sales_order', 'delivery_note', 'sales_invoice', 'sales_return') THEN RAISE EXCEPTION 'a sales header belongs to a document of a sales type'; END IF;
    IF TG_OP = 'UPDATE' THEN
        IF NEW.{{SalesDocumentHeader.DocumentId}} IS DISTINCT FROM OLD.{{SalesDocumentHeader.DocumentId}} OR NEW.{{SalesDocumentHeader.CreatedBy}} IS DISTINCT FROM OLD.{{SalesDocumentHeader.CreatedBy}}
           OR NEW.{{SalesDocumentHeader.CreatedAtUtc}} IS DISTINCT FROM OLD.{{SalesDocumentHeader.CreatedAtUtc}} THEN RAISE EXCEPTION 'the identity of a sales header never changes'; END IF;
        IF NEW.{{SalesDocumentHeader.Revision}} <> OLD.{{SalesDocumentHeader.Revision}} + 1 THEN RAISE EXCEPTION 'a sales header changes by one revision step'; END IF;
    ELSIF NEW.{{SalesDocumentHeader.Revision}} <> 1 THEN RAISE EXCEPTION 'a sales header starts at revision 1';
    END IF;
    SELECT true INTO ok FROM [[LocalParty.Table]] p JOIN [[PartyRole.Table]] r ON r.[[PartyRole.PartyId]] = p.[[LocalParty.Id]]
        WHERE p.[[LocalParty.Id]] = dparty AND p.[[LocalParty.IsActive]] AND r.[[PartyRole.Role]] = 1 AND r.[[PartyRole.IsActive]] FOR SHARE OF p, r;
    IF ok IS NOT TRUE THEN RAISE EXCEPTION 'a sales document belongs to an active customer'; END IF;
    IF NEW.{{SalesDocumentHeader.RepresentativeId}} IS NOT NULL THEN
        SELECT true INTO ok FROM [[SalesRepresentative.Table]] s WHERE s.[[SalesRepresentative.Id]] = NEW.{{SalesDocumentHeader.RepresentativeId}} AND s.[[SalesRepresentative.IsActive]] FOR SHARE;
        IF ok IS NOT TRUE THEN RAISE EXCEPTION 'a sales header names an active sales representative'; END IF;
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{SalesDocumentHeader.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{SalesDocumentHeader}} FOR EACH ROW EXECUTE FUNCTION {{SalesDocumentHeader.FnGuard}}();
CREATE TRIGGER {{SalesDocumentHeader.TrTruncate}} BEFORE TRUNCATE ON {{SalesDocumentHeader}} FOR EACH STATEMENT EXECUTE FUNCTION {{SalesDocumentHeader.FnGuard}}();
REVOKE ALL ON TABLE {{SalesDocumentHeader}} FROM PUBLIC;
`;

function prefixOf(token) {
  const last = token.split(".").pop();
  if (!token.includes(".")) return "t_";
  if (/^Fn[A-Z]/.test(last)) return "f_";
  if (/^Tr[A-Z]/.test(last)) return "r_";
  if (/^(Pk|Uq|Fk|Ck|Ix)([A-Z]|$)/.test(last)) return "k_";
  return "c_";
}
const physical = (token) => prefixOf(token) + crypto.createHash("sha256").update("hasm.company.sales-foundation.v1:" + token).digest("hex").slice(0, 8);

function existingNames() {
  const names = new Set();
  const scan = (dir) => {
    for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
      const p = path.join(dir, e.name);
      if (e.isDirectory()) { if (e.name !== "bin" && e.name !== "obj") scan(p); continue; }
      if (p === outSql || p === outCs) continue;
      if (/\d{4}_company_receipt_valuation\.sql$|CompanySchema\.ReceiptValuation\.cs$/.test(p)) continue;   // a later migration (Phase 3.15 S5, 0067): it REFERENCES the names of this one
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
  let cs = "namespace Hasm.Infrastructure.CompanyDatabase;\n\n// GENERATED by tools/schema/company-0068-sales-foundation.cjs for the company migration of Phase 3.16 slice S1 (sales foundation). Do not edit: re-run the generator.\n" +
    "// Physical names are opaque (D-029), derived deterministically from the logical token, and fixed: changing one requires a new migration.\n// SalesDocumentHeader names the new table together with its columns, constraints, index, function and triggers.\npublic static partial class CompanySchema\n{\n";
  for (const e of entities) {
    cs += `    public static class ${e}\n    {\n`;
    if (byToken.has(e)) cs += `        public const string Table = "${byToken.get(e)}";\n`;
    for (const t of tokens.filter((x) => x.startsWith(e + "."))) cs += `        public const string ${t.slice(e.length + 1)} = "${byToken.get(t)}";\n`;
    cs += "    }\n\n";
  }
  cs += "    private static IReadOnlyDictionary<string, string> SalesFoundationMap { get; } = new Dictionary<string, string>\n    {\n";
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
  if (!ok) { console.error("generated sales-foundation schema differs from the committed files"); process.exit(1); }
  console.log("sales-foundation schema files match the generator");
} else { console.error("usage: --write | --check"); process.exit(2); }
