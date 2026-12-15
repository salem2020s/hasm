#!/usr/bin/env node
// Deterministic generator for the company migration of Phase 3.15 slice S1 "purchase foundation" (number 0046, allocated by merge order; to renumber, change MIGRATION below and rename the committed SQL file;
// the name seed does NOT contain the number, so a renumbering touches nothing else).
// SINGLE SOURCE: the SQL template below, written with LOGICAL tokens such as {{PurchaseDocumentLine.UnitPrice}}. Every opaque physical name (D-029) is derived as
//   prefix + first 8 hex digits of SHA-256("hasm.company.purchase-foundation.v1:" + token)
// (same rules as tools/schema/company-0044-physical-event.cjs: a collision aborts the run; names are fixed once committed). References to names that already exist (migration 0028) are written
// [[Entity.Name]] and resolved from the committed generated dictionaries, never re-derived.
// Usage:  node tools/schema/company-0046-purchase-foundation.cjs --write | --check
const fs = require("fs");
const path = require("path");
const crypto = require("crypto");

const root = path.resolve(__dirname, "..", "..");
const infra = path.join(root, "src", "backend", "Hasm.Infrastructure");
const MIGRATION = "0046";   // company migration number (merge order); also the file name
const outSql = path.join(infra, "CompanyDatabase", "Migrations", `${MIGRATION}_company_purchase_foundation.sql`);
const outCs = path.join(infra, "CompanyDatabase", "CompanySchema.PurchaseFoundation.cs");

function parseDictionary(file) {
  const text = fs.readFileSync(path.join(infra, "CompanyDatabase", file), "utf8");
  const map = new Map();
  for (const m of text.matchAll(/public static class (\w+)\s*\{([\s\S]*?)\n    \}/g))
    for (const c of m[2].matchAll(/public const string (\w+) = "([tcfkr]_[0-9a-f]{8})";/g)) map.set(`${m[1]}.${c[1]}`, c[2]);
  return map;
}
const EXISTING = new Map([...parseDictionary("CompanySchema.Commercial.cs"), ...parseDictionary("CompanySchema.Parties.cs")]);
const ext = (key) => { const v = EXISTING.get(key); if (!v) throw new Error("unknown existing name " + key); return v; };

// NOTE: like the 0044 and 0045 functions, the trigger functions of the template are NOT SECURITY DEFINER and set no search_path; their unqualified relation names are safe only because the runtime role holds
// no CREATE and no TEMP privilege (CompanyRuntimePrivileges reports a violation otherwise). This comment is outside the SQL template: the generated SQL is unchanged by it.
const TEMPLATE = `-- Migration ${MIGRATION}: purchase foundation (Phase 3.15 slice S1). Forward-only and ADDITIVE: TWO new tables and ONE new guard on the commercial document table; no existing object is dropped or replaced, no existing row
-- is read or modified, nothing is seeded. Opaque physical names (D-029) generated deterministically by tools/schema/company-0046-purchase-foundation.cjs (logical dictionary: CompanySchema.PurchaseFoundation.cs).
-- Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS (docs/PHASE-3.15.md section 4 and slice S1): the PURCHASE-SPECIFIC data of a purchase commercial document, as side tables, so the merged 3.13 tables and guards stay untouched. The header carries the supplier's own
-- document number and date and a reference text; a line carries the ENTERED unit price, discount percent, expected date and the server-sealed purchase price snapshot (source 'entered'). It carries NO journal, stock,
-- GRNI, payable or cash effect and nothing in the application activates a purchase document type (production registers none; nobody holds the permission codes), so the tables stay empty in production.
-- Invariants enforced by PostgreSQL:
--   * a header is written only for a DRAFT document of a purchase type (purchase_order, goods_receipt, supplier_invoice, purchase_return); it is never removed; its revision rises by exactly one per change; after the
--     document leaves the draft status the header and its lines can no longer be changed or removed;
--   * the supplier document number is stored with its comparison key (upper case); for a supplier_invoice the key is unique per supplier among the NON-CANCELLED invoices (Q-P6, the duplicate-invoice guard), serialized by a
--     row lock on the supplier party (FOR NO KEY UPDATE; the service holds only KEY SHARE, so concurrent saves do not deadlock), and a change of the supplier of a draft invoice re-checks it; both checks read after a lock, so they refuse any isolation level other than READ COMMITTED (as 0039 and 0044);
--   * a line is written only for a line of the same document that exists with the same item, unit and quantity, in the document's currency and priced for the document's supplier; a line is never updated (the draft replaces the set: DELETE then INSERT, draft only);
--     the price, discount, net and hash have fixed ranges and the snapshot version and source are the only ones this slice defines;
--   * no TRUNCATE on either table. The runtime role holds SELECT, INSERT and UPDATE on the header and SELECT, INSERT and DELETE on the lines (grants are outside the migration, see CompanyRuntimePrivileges), never TRUNCATE.

CREATE TABLE {{PurchaseDocumentHeader}} (
    {{PurchaseDocumentHeader.DocumentId}} uuid NOT NULL,
    {{PurchaseDocumentHeader.SupplierDocumentNumber}} varchar(64) NULL,
    {{PurchaseDocumentHeader.SupplierDocumentKey}} varchar(64) NULL,
    {{PurchaseDocumentHeader.SupplierDocumentDate}} date NULL,
    {{PurchaseDocumentHeader.Reference}} varchar(200) NULL,
    {{PurchaseDocumentHeader.Revision}} bigint NOT NULL,
    {{PurchaseDocumentHeader.CreatedBy}} uuid NOT NULL,
    {{PurchaseDocumentHeader.CreatedAtUtc}} timestamptz NOT NULL,
    {{PurchaseDocumentHeader.UpdatedBy}} uuid NOT NULL,
    {{PurchaseDocumentHeader.UpdatedAtUtc}} timestamptz NOT NULL,
    CONSTRAINT {{PurchaseDocumentHeader.Pk}} PRIMARY KEY ({{PurchaseDocumentHeader.DocumentId}}),
    CONSTRAINT {{PurchaseDocumentHeader.FkDocument}} FOREIGN KEY ({{PurchaseDocumentHeader.DocumentId}}) REFERENCES [[CommercialDocument.Table]] ([[CommercialDocument.Id]]),
    CONSTRAINT {{PurchaseDocumentHeader.CkValues}} CHECK ({{PurchaseDocumentHeader.Revision}} >= 1
        AND ({{PurchaseDocumentHeader.SupplierDocumentNumber}} IS NULL) = ({{PurchaseDocumentHeader.SupplierDocumentKey}} IS NULL)
        AND ({{PurchaseDocumentHeader.SupplierDocumentNumber}} IS NULL OR (char_length({{PurchaseDocumentHeader.SupplierDocumentNumber}}) BETWEEN 1 AND 64
            AND {{PurchaseDocumentHeader.SupplierDocumentNumber}} = btrim({{PurchaseDocumentHeader.SupplierDocumentNumber}})
            AND {{PurchaseDocumentHeader.SupplierDocumentKey}} = upper({{PurchaseDocumentHeader.SupplierDocumentNumber}})))
        AND ({{PurchaseDocumentHeader.Reference}} IS NULL OR (char_length({{PurchaseDocumentHeader.Reference}}) BETWEEN 1 AND 200 AND {{PurchaseDocumentHeader.Reference}} = btrim({{PurchaseDocumentHeader.Reference}}))))
);
CREATE INDEX {{PurchaseDocumentHeader.IxKey}} ON {{PurchaseDocumentHeader}} ({{PurchaseDocumentHeader.SupplierDocumentKey}}) WHERE {{PurchaseDocumentHeader.SupplierDocumentKey}} IS NOT NULL;

CREATE TABLE {{PurchaseDocumentLine}} (
    {{PurchaseDocumentLine.DocumentId}} uuid NOT NULL,
    {{PurchaseDocumentLine.LineNo}} integer NOT NULL,
    {{PurchaseDocumentLine.ItemId}} uuid NOT NULL,
    {{PurchaseDocumentLine.UnitId}} uuid NOT NULL,
    {{PurchaseDocumentLine.PartyId}} uuid NOT NULL,
    {{PurchaseDocumentLine.Quantity}} numeric(28,10) NOT NULL,
    {{PurchaseDocumentLine.Currency}} char(3) NOT NULL,
    {{PurchaseDocumentLine.UnitPrice}} numeric(28,6) NOT NULL,
    {{PurchaseDocumentLine.DiscountPercent}} numeric(7,4) NOT NULL,
    {{PurchaseDocumentLine.ExpectedDate}} date NULL,
    {{PurchaseDocumentLine.NetUnitPrice}} numeric(28,6) NOT NULL,
    {{PurchaseDocumentLine.LineNet}} numeric(28,6) NOT NULL,
    {{PurchaseDocumentLine.PriceSource}} smallint NOT NULL,
    {{PurchaseDocumentLine.EvidenceReference}} varchar(200) NOT NULL,
    {{PurchaseDocumentLine.SnapshotVersion}} varchar(40) NOT NULL,
    {{PurchaseDocumentLine.Snapshot}} text NOT NULL,
    {{PurchaseDocumentLine.SnapshotHash}} varchar(64) NOT NULL,
    {{PurchaseDocumentLine.SealedBy}} uuid NOT NULL,
    {{PurchaseDocumentLine.SealedAtUtc}} timestamptz NOT NULL,
    CONSTRAINT {{PurchaseDocumentLine.Pk}} PRIMARY KEY ({{PurchaseDocumentLine.DocumentId}}, {{PurchaseDocumentLine.LineNo}}),
    CONSTRAINT {{PurchaseDocumentLine.FkHeader}} FOREIGN KEY ({{PurchaseDocumentLine.DocumentId}}) REFERENCES {{PurchaseDocumentHeader}} ({{PurchaseDocumentHeader.DocumentId}}),
    CONSTRAINT {{PurchaseDocumentLine.CkValues}} CHECK ({{PurchaseDocumentLine.LineNo}} BETWEEN 1 AND 5000
        AND {{PurchaseDocumentLine.Quantity}} > 0 AND {{PurchaseDocumentLine.Quantity}} < 1000000000
        AND {{PurchaseDocumentLine.UnitPrice}} BETWEEN 0 AND 1000000000000 AND {{PurchaseDocumentLine.DiscountPercent}} BETWEEN 0 AND 100
        AND {{PurchaseDocumentLine.NetUnitPrice}} BETWEEN 0 AND 1000000000000 AND {{PurchaseDocumentLine.NetUnitPrice}} <= {{PurchaseDocumentLine.UnitPrice}}
        AND {{PurchaseDocumentLine.LineNet}} >= 0
        AND {{PurchaseDocumentLine.PriceSource}} = 1
        AND {{PurchaseDocumentLine.SnapshotVersion}} = 'purchase-pricing-snapshot-v1'
        AND {{PurchaseDocumentLine.SnapshotHash}} ~ '^[0-9a-f]{64}$'
        AND char_length({{PurchaseDocumentLine.EvidenceReference}}) BETWEEN 1 AND 200 AND {{PurchaseDocumentLine.EvidenceReference}} = btrim({{PurchaseDocumentLine.EvidenceReference}}))
);

-- the header: written only for a DRAFT document of a purchase type, never removed, one revision step per change. The document row is share-locked FIRST (the order of a link, a short close and a document edit: the document
-- row first), so a concurrent submission or cancellation waits for this transaction and the header is then frozen with the document.
CREATE FUNCTION {{PurchaseDocumentHeader.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    dstatus smallint; dtype varchar; dparty uuid;
BEGIN
    IF TG_OP NOT IN ('INSERT', 'UPDATE') THEN RAISE EXCEPTION 'purchase header records are never removed'; END IF;
    PERFORM 1 FROM [[CommercialDocument.Table]] d WHERE d.[[CommercialDocument.Id]] = NEW.{{PurchaseDocumentHeader.DocumentId}} FOR SHARE;
    SELECT d.[[CommercialDocument.Status]], d.[[CommercialDocument.DocType]], d.[[CommercialDocument.PartyId]] INTO dstatus, dtype, dparty FROM [[CommercialDocument.Table]] d WHERE d.[[CommercialDocument.Id]] = NEW.{{PurchaseDocumentHeader.DocumentId}};
    IF dstatus IS DISTINCT FROM 1 THEN RAISE EXCEPTION 'a purchase header is written only while its document is a draft'; END IF;
    IF dtype NOT IN ('purchase_order', 'goods_receipt', 'supplier_invoice', 'purchase_return') THEN RAISE EXCEPTION 'a purchase header belongs to a document of a purchase type'; END IF;
    IF TG_OP = 'UPDATE' THEN
        IF NEW.{{PurchaseDocumentHeader.DocumentId}} IS DISTINCT FROM OLD.{{PurchaseDocumentHeader.DocumentId}} OR NEW.{{PurchaseDocumentHeader.CreatedBy}} IS DISTINCT FROM OLD.{{PurchaseDocumentHeader.CreatedBy}}
           OR NEW.{{PurchaseDocumentHeader.CreatedAtUtc}} IS DISTINCT FROM OLD.{{PurchaseDocumentHeader.CreatedAtUtc}} THEN RAISE EXCEPTION 'the identity of a purchase header never changes'; END IF;
        IF NEW.{{PurchaseDocumentHeader.Revision}} <> OLD.{{PurchaseDocumentHeader.Revision}} + 1 THEN RAISE EXCEPTION 'a purchase header changes by one revision step'; END IF;
    ELSIF NEW.{{PurchaseDocumentHeader.Revision}} <> 1 THEN RAISE EXCEPTION 'a purchase header starts at revision 1';
    END IF;
    IF NEW.{{PurchaseDocumentHeader.SupplierDocumentKey}} IS NOT NULL AND dtype = 'supplier_invoice' THEN
        IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'a supplier document number is written at READ COMMITTED only'; END IF;
        PERFORM 1 FROM [[LocalParty.Table]] p WHERE p.[[LocalParty.Id]] = dparty FOR NO KEY UPDATE;
        IF EXISTS (SELECT 1 FROM {{PurchaseDocumentHeader}} h JOIN [[CommercialDocument.Table]] d ON d.[[CommercialDocument.Id]] = h.{{PurchaseDocumentHeader.DocumentId}}
                   WHERE d.[[CommercialDocument.PartyId]] = dparty AND d.[[CommercialDocument.DocType]] = 'supplier_invoice' AND d.[[CommercialDocument.Status]] <> 5
                     AND h.{{PurchaseDocumentHeader.SupplierDocumentKey}} = NEW.{{PurchaseDocumentHeader.SupplierDocumentKey}} AND h.{{PurchaseDocumentHeader.DocumentId}} <> NEW.{{PurchaseDocumentHeader.DocumentId}}) THEN
            RAISE EXCEPTION 'this supplier already has a non-cancelled invoice with this document number' USING ERRCODE = 'unique_violation';
        END IF;
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{PurchaseDocumentHeader.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{PurchaseDocumentHeader}} FOR EACH ROW EXECUTE FUNCTION {{PurchaseDocumentHeader.FnGuard}}();
CREATE TRIGGER {{PurchaseDocumentHeader.TrTruncate}} BEFORE TRUNCATE ON {{PurchaseDocumentHeader}} FOR EACH STATEMENT EXECUTE FUNCTION {{PurchaseDocumentHeader.FnGuard}}();
REVOKE ALL ON TABLE {{PurchaseDocumentHeader}} FROM PUBLIC;

-- the line rows: never updated; inserted or removed only while the document is a draft; an inserted row names a line of its own document that exists with the same item, unit and quantity, in the document's currency and for the supplier of the document
CREATE FUNCTION {{PurchaseDocumentLine.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    docid uuid; dstatus smallint; dcur varchar; dparty uuid; litem uuid; lunit uuid; lqty numeric;
BEGIN
    IF TG_OP NOT IN ('INSERT', 'DELETE') THEN RAISE EXCEPTION 'purchase line records are replaced as a set while the document is a draft, never updated or truncated'; END IF;
    docid := CASE WHEN TG_OP = 'INSERT' THEN NEW.{{PurchaseDocumentLine.DocumentId}} ELSE OLD.{{PurchaseDocumentLine.DocumentId}} END;
    PERFORM 1 FROM [[CommercialDocument.Table]] d WHERE d.[[CommercialDocument.Id]] = docid FOR SHARE;
    SELECT d.[[CommercialDocument.Status]], d.[[CommercialDocument.Currency]], d.[[CommercialDocument.PartyId]] INTO dstatus, dcur, dparty FROM [[CommercialDocument.Table]] d WHERE d.[[CommercialDocument.Id]] = docid;
    IF dstatus IS DISTINCT FROM 1 THEN RAISE EXCEPTION 'purchase lines are written or removed only while their document is a draft'; END IF;
    IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;
    SELECT l.[[CommercialDocumentLine.ItemId]], l.[[CommercialDocumentLine.UnitId]], l.[[CommercialDocumentLine.Quantity]] INTO litem, lunit, lqty FROM [[CommercialDocumentLine.Table]] l
        WHERE l.[[CommercialDocumentLine.DocumentId]] = docid AND l.[[CommercialDocumentLine.LineNo]] = NEW.{{PurchaseDocumentLine.LineNo}};
    IF NOT FOUND THEN RAISE EXCEPTION 'a purchase line names a line of its document'; END IF;
    IF litem IS DISTINCT FROM NEW.{{PurchaseDocumentLine.ItemId}} OR lunit IS DISTINCT FROM NEW.{{PurchaseDocumentLine.UnitId}} OR lqty IS DISTINCT FROM NEW.{{PurchaseDocumentLine.Quantity}} THEN
        RAISE EXCEPTION 'a purchase line carries the item, unit and quantity of its document line';
    END IF;
    IF btrim(dcur) IS DISTINCT FROM btrim(NEW.{{PurchaseDocumentLine.Currency}}) THEN RAISE EXCEPTION 'a purchase line is in the currency of its document'; END IF;
    IF dparty IS DISTINCT FROM NEW.{{PurchaseDocumentLine.PartyId}} THEN RAISE EXCEPTION 'a purchase line is priced for the supplier of its document'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{PurchaseDocumentLine.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{PurchaseDocumentLine}} FOR EACH ROW EXECUTE FUNCTION {{PurchaseDocumentLine.FnGuard}}();
CREATE TRIGGER {{PurchaseDocumentLine.TrTruncate}} BEFORE TRUNCATE ON {{PurchaseDocumentLine}} FOR EACH STATEMENT EXECUTE FUNCTION {{PurchaseDocumentLine.FnGuard}}();
REVOKE ALL ON TABLE {{PurchaseDocumentLine}} FROM PUBLIC;

-- the supplier of a draft supplier_invoice that already has a document number cannot move to a supplier that holds the same number on another non-cancelled invoice (same lock and the same check as the header guard)
CREATE FUNCTION {{PurchaseDuplicateGuard.FnDocGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    hkey varchar;
BEGIN
    IF NEW.[[CommercialDocument.PartyId]] IS DISTINCT FROM OLD.[[CommercialDocument.PartyId]] AND NEW.[[CommercialDocument.DocType]] = 'supplier_invoice' THEN
        SELECT h.{{PurchaseDocumentHeader.SupplierDocumentKey}} INTO hkey FROM {{PurchaseDocumentHeader}} h WHERE h.{{PurchaseDocumentHeader.DocumentId}} = NEW.[[CommercialDocument.Id]];
        IF hkey IS NOT NULL THEN
            IF current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'a supplier document number is written at READ COMMITTED only'; END IF;
            PERFORM 1 FROM [[LocalParty.Table]] p WHERE p.[[LocalParty.Id]] = NEW.[[CommercialDocument.PartyId]] FOR NO KEY UPDATE;
            IF EXISTS (SELECT 1 FROM {{PurchaseDocumentHeader}} h JOIN [[CommercialDocument.Table]] d ON d.[[CommercialDocument.Id]] = h.{{PurchaseDocumentHeader.DocumentId}}
                       WHERE d.[[CommercialDocument.PartyId]] = NEW.[[CommercialDocument.PartyId]] AND d.[[CommercialDocument.DocType]] = 'supplier_invoice' AND d.[[CommercialDocument.Status]] <> 5
                         AND h.{{PurchaseDocumentHeader.SupplierDocumentKey}} = hkey AND h.{{PurchaseDocumentHeader.DocumentId}} <> NEW.[[CommercialDocument.Id]]) THEN
                RAISE EXCEPTION 'this supplier already has a non-cancelled invoice with this document number' USING ERRCODE = 'unique_violation';
            END IF;
        END IF;
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{PurchaseDuplicateGuard.TrDocGuard}} BEFORE UPDATE ON [[CommercialDocument.Table]] FOR EACH ROW EXECUTE FUNCTION {{PurchaseDuplicateGuard.FnDocGuard}}();
`;

function prefixOf(token) {
  const last = token.split(".").pop();
  if (!token.includes(".")) return "t_";
  if (/^Fn[A-Z]/.test(last)) return "f_";
  if (/^Tr[A-Z]/.test(last)) return "r_";
  if (/^(Pk|Uq|Fk|Ck|Ix)([A-Z]|$)/.test(last)) return "k_";
  return "c_";
}
const physical = (token) => prefixOf(token) + crypto.createHash("sha256").update("hasm.company.purchase-foundation.v1:" + token).digest("hex").slice(0, 8);

function existingNames() {
  const names = new Set();
  const scan = (dir) => {
    for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
      const p = path.join(dir, e.name);
      if (e.isDirectory()) { if (e.name !== "bin" && e.name !== "obj") scan(p); continue; }
      if (p === outSql || p === outCs) continue;
      if (/\d{4}_company_receipt_valuation\.sql$|CompanySchema\.ReceiptValuation\.cs$/.test(p)) continue;   // a later migration (Phase 3.15 S5, 0067): it REFERENCES the names of this one
      if (/\d{4}_company_supplier_invoice_clearing_register\.sql$|CompanySchema\.SupplierInvoiceClearing\.cs$/.test(p)) continue;   // a later migration (0076 S6): it REFERENCES the names of this one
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
  let cs = "namespace Hasm.Infrastructure.CompanyDatabase;\n\n// GENERATED by tools/schema/company-0046-purchase-foundation.cjs for the company migration of Phase 3.15 slice S1 (purchase foundation). Do not edit: re-run the generator.\n" +
    "// Physical names are opaque (D-029), derived deterministically from the logical token, and fixed: changing one requires a new migration.\n// PurchaseDocumentHeader and PurchaseDocumentLine name the new tables together with their columns, constraints, indexes, functions and triggers; PurchaseDuplicateGuard names the guard added to the commercial document table.\npublic static partial class CompanySchema\n{\n";
  for (const e of entities) {
    cs += `    public static class ${e}\n    {\n`;
    if (byToken.has(e)) cs += `        public const string Table = "${byToken.get(e)}";\n`;
    for (const t of tokens.filter((x) => x.startsWith(e + "."))) cs += `        public const string ${t.slice(e.length + 1)} = "${byToken.get(t)}";\n`;
    cs += "    }\n\n";
  }
  cs += "    private static IReadOnlyDictionary<string, string> PurchaseFoundationMap { get; } = new Dictionary<string, string>\n    {\n";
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
  if (!ok) { console.error("generated purchase-foundation schema differs from the committed files"); process.exit(1); }
  console.log("purchase-foundation schema files match the generator");
} else { console.error("usage: --write | --check"); process.exit(2); }
