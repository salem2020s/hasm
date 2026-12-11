#!/usr/bin/env node
// Deterministic generator for the company migration of Phase 3.13 slice S3b "physical event schema" (number 0044, allocated by merge order; to renumber, change MIGRATION below and
// rename the committed SQL file; the name seed does NOT contain the number, so a renumbering touches nothing else).
// SINGLE SOURCE: the SQL template below, written with LOGICAL tokens such as {{DocumentPhysicalEventLine.Quantity}}. Every opaque physical name (D-029) is derived as
//   prefix + first 8 hex digits of SHA-256("hasm.company.physical-event.v1:" + token)
// (same rules as tools/schema/company-0030-document-links.cjs: a collision aborts the run; names are fixed once committed). References to names that already exist (migrations 0028, 0013, 0014) are written
// [[Entity.Name]] and resolved from the committed generated dictionaries, never re-derived.
// Usage:  node tools/schema/company-0044-physical-event.cjs --write | --check
const fs = require("fs");
const path = require("path");
const crypto = require("crypto");

const root = path.resolve(__dirname, "..", "..");
const infra = path.join(root, "src", "backend", "Hasm.Infrastructure");
const MIGRATION = "0044";   // company migration number (merge order); also the file name
const outSql = path.join(infra, "CompanyDatabase", "Migrations", `${MIGRATION}_company_physical_events.sql`);
const outCs = path.join(infra, "CompanyDatabase", "CompanySchema.PhysicalEvent.cs");

function parseDictionary(file) {
  const text = fs.readFileSync(path.join(infra, "CompanyDatabase", file), "utf8");
  const map = new Map();
  for (const m of text.matchAll(/public static class (\w+)\s*\{([\s\S]*?)\n    \}/g))
    for (const c of m[2].matchAll(/public const string (\w+) = "([tcfkr]_[0-9a-f]{8})";/g)) map.set(`${m[1]}.${c[1]}`, c[2]);
  return map;
}
const EXISTING = new Map([...parseDictionary("CompanySchema.Commercial.cs"), ...parseDictionary("CompanySchema.CommercialApproval.cs"), ...parseDictionary("CompanySchema.DocumentLink.cs"), ...parseDictionary("CompanySchema.StockDocuments.cs"), ...parseDictionary("CompanySchema.Costing.cs")]);
const ext = (key) => { const v = EXISTING.get(key); if (!v) throw new Error("unknown existing name " + key); return v; };

// NOTE (review L5 of PR 258): the trigger functions of the template are NOT SECURITY DEFINER and set no search_path; their unqualified relation names are safe only because the runtime role holds no CREATE and no
// TEMP privilege (CompanyRuntimePrivileges reports a violation otherwise), so nothing in pg_temp or public can shadow them. This comment is outside the SQL template: the generated SQL is unchanged.
const TEMPLATE = `-- Migration ${MIGRATION}: physical events of commercial documents (Phase 3.13 slice S3b). Forward-only and ADDITIVE: TWO new append-only tables, ONE new guard on the commercial document table; no existing object is
-- dropped or replaced (the 0028, 0029, 0030 and 0039 functions are untouched), no existing row is read or modified, nothing is seeded. Opaque physical names (D-029) generated deterministically by
-- tools/schema/company-0044-physical-event.cjs (logical dictionary: CompanySchema.PhysicalEvent.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS (docs/PHASE-3.13.md "S3 breakdown", slice 3.13-S3b): the SCHEMA ONLY of the physical track. A physical event records that an APPROVED commercial document moved stock once (outbound, inbound, return-in or
-- return-out); its lines carry the quantity per document line. It stores the ids of the stock document and of the costing operation that carry the effect and NO cost, price or amount. NOTHING in the application writes
-- these tables yet (the slices that wire the effect to approval come later); the guards below make a direct statement refused exactly as the service will be.
-- Invariants enforced by PostgreSQL:
--   * a row is never changed or removed (no UPDATE, DELETE or TRUNCATE) in either table; the runtime role holds SELECT and INSERT only (grants are outside the migration, see CompanyRuntimePrivileges);
--   * the event key 'commdoc:<document id>:physical:<ordinal>' is unique per company and equals its document and ordinal (a CHECK), one ordinal per document, the kind is outbound 1, inbound 2, return-in 3 or return-out 4;
--   * an event is recorded only for an APPROVED document (the document row is share-locked FIRST, so a concurrent cancellation or re-approval waits and sees the event) and carries the mode OF its document: a document of
--     the direct mode (1) has exactly one event (ordinal 1), a document of the separate mode (2) may have several (TEAM reading, D-048: plan section 6.2, direct mode = ONE event with key ...:physical:1);
--   * the stock document and the costing operation are each used by at most one event (unique); an outbound or inbound event names its stock document; a costing operation is named only together with a stock document
--     (the return kinds may exist without either, because the quantity side of returns is recorded before their valuation, S3f1/S3f2);
--   * an event names the number of its lines (LineCount) and has exactly that many at commit (a DEFERRED constraint trigger), a line names a line of the event's own document and a position within LineCount, so the set
--     of lines of an event can never grow afterwards; one quantity per document line per event; quantities are positive;
--   * an approved document that has an event can NOT leave the approved status (no cancellation, no sending back to draft, D-051) and cannot change a material field (party, currency, date, mode); its lines are already
--     immutable outside draft (0028). The check of the status change reads the event table and is race-free only at READ COMMITTED, so it refuses any other level (as 0039); the application writes at READ COMMITTED only.

CREATE TABLE {{DocumentPhysicalEvent}} (
    {{DocumentPhysicalEvent.Id}} uuid NOT NULL,
    {{DocumentPhysicalEvent.DocumentId}} uuid NOT NULL,
    {{DocumentPhysicalEvent.Ordinal}} integer NOT NULL,
    {{DocumentPhysicalEvent.Kind}} smallint NOT NULL,
    {{DocumentPhysicalEvent.Mode}} smallint NOT NULL,
    {{DocumentPhysicalEvent.EventKey}} varchar(100) NOT NULL,
    {{DocumentPhysicalEvent.StockDocumentId}} uuid NULL,
    {{DocumentPhysicalEvent.CostOperationId}} uuid NULL,
    {{DocumentPhysicalEvent.LineCount}} integer NOT NULL,
    {{DocumentPhysicalEvent.CreatedBy}} uuid NOT NULL,
    {{DocumentPhysicalEvent.CreatedAtUtc}} timestamptz NOT NULL,
    CONSTRAINT {{DocumentPhysicalEvent.Pk}} PRIMARY KEY ({{DocumentPhysicalEvent.Id}}),
    CONSTRAINT {{DocumentPhysicalEvent.FkDocument}} FOREIGN KEY ({{DocumentPhysicalEvent.DocumentId}}) REFERENCES [[CommercialDocument.Table]] ([[CommercialDocument.Id]]),
    CONSTRAINT {{DocumentPhysicalEvent.FkStockDocument}} FOREIGN KEY ({{DocumentPhysicalEvent.StockDocumentId}}) REFERENCES [[StockDocument.Table]] ([[StockDocument.Id]]),
    CONSTRAINT {{DocumentPhysicalEvent.FkCostOperation}} FOREIGN KEY ({{DocumentPhysicalEvent.CostOperationId}}) REFERENCES [[CostOperation.Table]] ([[CostOperation.Id]]),
    CONSTRAINT {{DocumentPhysicalEvent.CkValues}} CHECK ({{DocumentPhysicalEvent.Ordinal}} BETWEEN 1 AND 1000000 AND {{DocumentPhysicalEvent.Kind}} IN (1, 2, 3, 4) AND {{DocumentPhysicalEvent.Mode}} IN (1, 2)
        AND {{DocumentPhysicalEvent.LineCount}} BETWEEN 1 AND 10000
        AND {{DocumentPhysicalEvent.EventKey}} = 'commdoc:' || {{DocumentPhysicalEvent.DocumentId}}::text || ':physical:' || {{DocumentPhysicalEvent.Ordinal}}::text
        AND ({{DocumentPhysicalEvent.Mode}} = 2 OR {{DocumentPhysicalEvent.Ordinal}} = 1)
        AND ({{DocumentPhysicalEvent.Kind}} NOT IN (1, 2) OR {{DocumentPhysicalEvent.StockDocumentId}} IS NOT NULL)
        AND ({{DocumentPhysicalEvent.CostOperationId}} IS NULL OR {{DocumentPhysicalEvent.StockDocumentId}} IS NOT NULL))
);
CREATE UNIQUE INDEX {{DocumentPhysicalEvent.UqEventKey}} ON {{DocumentPhysicalEvent}} ({{DocumentPhysicalEvent.EventKey}});
CREATE UNIQUE INDEX {{DocumentPhysicalEvent.UqOrdinal}} ON {{DocumentPhysicalEvent}} ({{DocumentPhysicalEvent.DocumentId}}, {{DocumentPhysicalEvent.Ordinal}});
CREATE UNIQUE INDEX {{DocumentPhysicalEvent.UqStockDocument}} ON {{DocumentPhysicalEvent}} ({{DocumentPhysicalEvent.StockDocumentId}});
CREATE UNIQUE INDEX {{DocumentPhysicalEvent.UqCostOperation}} ON {{DocumentPhysicalEvent}} ({{DocumentPhysicalEvent.CostOperationId}});

CREATE TABLE {{DocumentPhysicalEventLine}} (
    {{DocumentPhysicalEventLine.EventId}} uuid NOT NULL,
    {{DocumentPhysicalEventLine.LineNo}} integer NOT NULL,
    {{DocumentPhysicalEventLine.DocumentLineId}} uuid NOT NULL,
    {{DocumentPhysicalEventLine.Quantity}} numeric(28,10) NOT NULL,
    CONSTRAINT {{DocumentPhysicalEventLine.Pk}} PRIMARY KEY ({{DocumentPhysicalEventLine.EventId}}, {{DocumentPhysicalEventLine.LineNo}}),
    CONSTRAINT {{DocumentPhysicalEventLine.FkEvent}} FOREIGN KEY ({{DocumentPhysicalEventLine.EventId}}) REFERENCES {{DocumentPhysicalEvent}} ({{DocumentPhysicalEvent.Id}}),
    CONSTRAINT {{DocumentPhysicalEventLine.FkDocumentLine}} FOREIGN KEY ({{DocumentPhysicalEventLine.DocumentLineId}}) REFERENCES [[CommercialDocumentLine.Table]] ([[CommercialDocumentLine.Id]]),
    CONSTRAINT {{DocumentPhysicalEventLine.CkValues}} CHECK ({{DocumentPhysicalEventLine.LineNo}} BETWEEN 1 AND 10000 AND {{DocumentPhysicalEventLine.Quantity}} > 0 AND {{DocumentPhysicalEventLine.Quantity}} < 1000000000)
);
CREATE UNIQUE INDEX {{DocumentPhysicalEventLine.UqDocumentLine}} ON {{DocumentPhysicalEventLine}} ({{DocumentPhysicalEventLine.EventId}}, {{DocumentPhysicalEventLine.DocumentLineId}});
CREATE INDEX {{DocumentPhysicalEventLine.IxDocumentLine}} ON {{DocumentPhysicalEventLine}} ({{DocumentPhysicalEventLine.DocumentLineId}});

-- the event row: append-only, and recorded only for an APPROVED document of the same mode. The document is share-locked first (the order of a link, a short close and a document edit: the document row first), so a
-- concurrent cancellation or re-approval of it waits for this transaction and its guard then sees this event.
CREATE FUNCTION {{DocumentPhysicalEvent.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    dstatus smallint; dmode smallint;
BEGIN
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'physical event records are append-only'; END IF;
    PERFORM 1 FROM [[CommercialDocument.Table]] d WHERE d.[[CommercialDocument.Id]] = NEW.{{DocumentPhysicalEvent.DocumentId}} FOR SHARE;
    SELECT d.[[CommercialDocument.Status]], d.[[CommercialDocument.Mode]] INTO dstatus, dmode FROM [[CommercialDocument.Table]] d WHERE d.[[CommercialDocument.Id]] = NEW.{{DocumentPhysicalEvent.DocumentId}};
    IF dstatus IS DISTINCT FROM 3 THEN RAISE EXCEPTION 'a physical event is recorded only for an approved document'; END IF;
    IF dmode IS DISTINCT FROM NEW.{{DocumentPhysicalEvent.Mode}} THEN RAISE EXCEPTION 'a physical event carries the mode of its document'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{DocumentPhysicalEvent.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{DocumentPhysicalEvent}} FOR EACH ROW EXECUTE FUNCTION {{DocumentPhysicalEvent.FnGuard}}();
CREATE TRIGGER {{DocumentPhysicalEvent.TrTruncate}} BEFORE TRUNCATE ON {{DocumentPhysicalEvent}} FOR EACH STATEMENT EXECUTE FUNCTION {{DocumentPhysicalEvent.FnGuard}}();
REVOKE ALL ON TABLE {{DocumentPhysicalEvent}} FROM PUBLIC;

-- the line rows: append-only; a line names a line of the event's OWN document and a position within the number of lines the event announced
CREATE FUNCTION {{DocumentPhysicalEventLine.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    edoc uuid; ecount integer; ldoc uuid;
BEGIN
    IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'physical event line records are append-only'; END IF;
    SELECT e.{{DocumentPhysicalEvent.DocumentId}}, e.{{DocumentPhysicalEvent.LineCount}} INTO edoc, ecount FROM {{DocumentPhysicalEvent}} e WHERE e.{{DocumentPhysicalEvent.Id}} = NEW.{{DocumentPhysicalEventLine.EventId}};
    SELECT l.[[CommercialDocumentLine.DocumentId]] INTO ldoc FROM [[CommercialDocumentLine.Table]] l WHERE l.[[CommercialDocumentLine.Id]] = NEW.{{DocumentPhysicalEventLine.DocumentLineId}};
    IF edoc IS NULL THEN RAISE EXCEPTION 'a physical event line belongs to an existing event'; END IF;
    IF ldoc IS DISTINCT FROM edoc THEN RAISE EXCEPTION 'a physical event line names a line of the document of its event'; END IF;
    IF NEW.{{DocumentPhysicalEventLine.LineNo}} > ecount THEN RAISE EXCEPTION 'a physical event line stays within the line count of its event'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{DocumentPhysicalEventLine.TrRow}} BEFORE INSERT OR UPDATE OR DELETE ON {{DocumentPhysicalEventLine}} FOR EACH ROW EXECUTE FUNCTION {{DocumentPhysicalEventLine.FnGuard}}();
CREATE TRIGGER {{DocumentPhysicalEventLine.TrTruncate}} BEFORE TRUNCATE ON {{DocumentPhysicalEventLine}} FOR EACH STATEMENT EXECUTE FUNCTION {{DocumentPhysicalEventLine.FnGuard}}();
REVOKE ALL ON TABLE {{DocumentPhysicalEventLine}} FROM PUBLIC;

-- completeness at COMMIT: an event has exactly the number of lines it announced (positions 1..LineCount are unique by the primary key and bounded by the line guard), so a later transaction can never add a line
CREATE FUNCTION {{DocumentPhysicalEvent.FnComplete}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF (SELECT count(*) FROM {{DocumentPhysicalEventLine}} x WHERE x.{{DocumentPhysicalEventLine.EventId}} = NEW.{{DocumentPhysicalEvent.Id}}) <> NEW.{{DocumentPhysicalEvent.LineCount}} THEN
        RAISE EXCEPTION 'a physical event has exactly the number of lines it announced';
    END IF;
    RETURN NULL;
END;
$$;
CREATE CONSTRAINT TRIGGER {{DocumentPhysicalEvent.TrComplete}} AFTER INSERT ON {{DocumentPhysicalEvent}} DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION {{DocumentPhysicalEvent.FnComplete}}();

-- a document that has a physical event stays approved and keeps its material fields (D-051: no cancellation once a stock effect exists; no sending back to draft; no material edit). The event table is read, which is
-- race-free only at READ COMMITTED (the event insert holds the document row share-locked), so a change of status is refused at any other level.
CREATE FUNCTION {{DocumentPhysicalEvent.FnDocGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF OLD.[[CommercialDocument.Status]] = 3 AND (NEW.[[CommercialDocument.Status]] <> 3 OR NEW.[[CommercialDocument.PartyId]] IS DISTINCT FROM OLD.[[CommercialDocument.PartyId]]
       OR NEW.[[CommercialDocument.Currency]] IS DISTINCT FROM OLD.[[CommercialDocument.Currency]] OR NEW.[[CommercialDocument.DocumentDate]] IS DISTINCT FROM OLD.[[CommercialDocument.DocumentDate]]
       OR NEW.[[CommercialDocument.Mode]] IS DISTINCT FROM OLD.[[CommercialDocument.Mode]]) THEN
        IF NEW.[[CommercialDocument.Status]] <> 3 AND current_setting('transaction_isolation') <> 'read committed' THEN RAISE EXCEPTION 'a status change of an approved document is written at READ COMMITTED only'; END IF;
        IF EXISTS (SELECT 1 FROM {{DocumentPhysicalEvent}} e WHERE e.{{DocumentPhysicalEvent.DocumentId}} = OLD.[[CommercialDocument.Id]]) THEN
            RAISE EXCEPTION 'an approved document that has a physical event cannot leave the approved status or change a material field';
        END IF;
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{DocumentPhysicalEvent.TrDocGuard}} BEFORE UPDATE ON [[CommercialDocument.Table]] FOR EACH ROW EXECUTE FUNCTION {{DocumentPhysicalEvent.FnDocGuard}}();
`;

function prefixOf(token) {
  const last = token.split(".").pop();
  if (!token.includes(".")) return "t_";
  if (/^Fn[A-Z]/.test(last)) return "f_";
  if (/^Tr[A-Z]/.test(last)) return "r_";
  if (/^(Pk|Uq|Fk|Ck|Ix)([A-Z]|$)/.test(last)) return "k_";
  return "c_";
}
const physical = (token) => prefixOf(token) + crypto.createHash("sha256").update("hasm.company.physical-event.v1:" + token).digest("hex").slice(0, 8);

function existingNames() {
  const names = new Set();
  const scan = (dir) => {
    for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
      const p = path.join(dir, e.name);
      if (e.isDirectory()) { if (e.name !== "bin" && e.name !== "obj") scan(p); continue; }
      if (p === outSql || p === outCs) continue;
      if (/\d{4}_company_receipt_valuation\.sql$|CompanySchema\.ReceiptValuation\.cs$/.test(p)) continue;   // a later migration (Phase 3.15 S5, 0067): it REFERENCES the names of this one
      if (/\d{4}_company_accounting_event_record\.sql$/.test(p)) continue;   // a later migration (0052, S4d3-5g): it REFERENCES the names of this one
      if (/\d{4}_company_revenue_recognition_record\.sql$/.test(p)) continue;   // a later migration (0053, S4d-6c): it REFERENCES the names of this one
      if (/\d{4}_company_execution_integrity\.sql$|CompanySchema\.ExecutionIntegrity\.cs$|\d{4}_company_issue_line_record\.sql$/.test(p)) continue;   // a later migration: it REFERENCES the names of this one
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
  let cs = "namespace Hasm.Infrastructure.CompanyDatabase;\n\n// GENERATED by tools/schema/company-0044-physical-event.cjs for the company migration of Phase 3.13 slice S3b (physical event schema). Do not edit: re-run the generator.\n" +
    "// Physical names are opaque (D-029), derived deterministically from the logical token, and fixed: changing one requires a new migration.\n// DocumentPhysicalEvent and DocumentPhysicalEventLine name the new tables together with their columns, constraints, indexes, functions and triggers (the guard added to the document table is listed with the event).\npublic static partial class CompanySchema\n{\n";
  for (const e of entities) {
    cs += `    public static class ${e}\n    {\n`;
    if (byToken.has(e)) cs += `        public const string Table = "${byToken.get(e)}";\n`;
    for (const t of tokens.filter((x) => x.startsWith(e + "."))) cs += `        public const string ${t.slice(e.length + 1)} = "${byToken.get(t)}";\n`;
    cs += "    }\n\n";
  }
  cs += "    private static IReadOnlyDictionary<string, string> PhysicalEventMap { get; } = new Dictionary<string, string>\n    {\n";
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
  if (!ok) { console.error("generated physical-event schema differs from the committed files"); process.exit(1); }
  console.log("physical-event schema files match the generator");
} else { console.error("usage: --write | --check"); process.exit(2); }
