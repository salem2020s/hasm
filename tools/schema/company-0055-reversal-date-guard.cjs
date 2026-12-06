#!/usr/bin/env node
// Deterministic generator for the company migration of the year-end reversal date guard (PKG-FIN-01, findings F-330 and F-331, decision D-455; number 0055, allocated by merge order, it merges only after
// 0054 is on main; to renumber, change MIGRATION below and rename the committed SQL file; the name seed does NOT contain the number).
// SINGLE SOURCE: the SQL template below, written with LOGICAL tokens such as {{ReversalDateGuard.FnGuard}}. Every opaque physical name (D-029) is derived as
//   prefix + first 8 hex digits of SHA-256("hasm.company.reversal-date-guard.v1:" + token)
// (same rules as tools/schema/company-0050-commercial-issue-counter.cjs: a collision aborts the run; names are fixed once committed). References to names that already exist are written [[Entity.Name]] and
// resolved from the committed generated dictionaries, never re-derived.
// Usage:  node tools/schema/company-0055-reversal-date-guard.cjs --write | --check
const fs = require("fs");
const path = require("path");
const crypto = require("crypto");

const root = path.resolve(__dirname, "..", "..");
const infra = path.join(root, "src", "backend", "Hasm.Infrastructure");
const MIGRATION = "0055";   // company migration number (merge order); also the file name
const outSql = path.join(infra, "CompanyDatabase", "Migrations", `${MIGRATION}_company_reversal_date_guard.sql`);
const outCs = path.join(infra, "CompanyDatabase", "CompanySchema.ReversalDateGuard.cs");

function parseDictionary(file) {
  const text = fs.readFileSync(path.join(infra, "CompanyDatabase", file), "utf8");
  const map = new Map();
  for (const m of text.matchAll(/public static class (\w+)\s*\{([\s\S]*?)\n    \}/g))
    for (const c of m[2].matchAll(/public const string (\w+) = "([tcfkr]_[0-9a-f]{8})";/g)) map.set(`${m[1]}.${c[1]}`, c[2]);
  return map;
}
const EXISTING = new Map(["CompanySchema.LedgerJournal.cs", "CompanySchema.LedgerPolicies.cs"].flatMap((f) => [...parseDictionary(f)]));
const ext = (key) => { const v = EXISTING.get(key); if (!v) throw new Error("unknown existing name " + key); return v; };

// NOTE (outside the SQL template, the generated SQL is unchanged by it): like the 0044 to 0053 functions, the trigger function is NOT SECURITY DEFINER and sets no search_path; its unqualified relation names are
// safe only because the runtime role holds no CREATE and no TEMP privilege (CompanyRuntimePrivileges reports a violation otherwise). It uses no dynamic SQL.
const TEMPLATE = `-- Migration ${MIGRATION}: the date of the reversal of a year-end entry (PKG-FIN-01, findings F-330 and F-331, decision D-455).
-- Forward-only and ADDITIVE: ONE new function and ONE new trigger on the journal entry table. No existing function, trigger, constraint, table or row is replaced, read or modified (the year-end functions of
-- migration 0009 stay byte-identical, D-190 safeguard 1); nothing is seeded and no existing row is touched.
-- Opaque physical names (D-029) generated deterministically by tools/schema/company-0055-reversal-date-guard.cjs (logical dictionary: CompanySchema.ReversalDateGuard.cs). Do not edit by hand: re-run the generator.
--
-- WHAT THIS IS, FOR EVERY WRITER: the reversal of a year-end CLOSING entry is dated the date of the closing entry (R1: the last day of the fiscal year, which migration 0009 pins for the closing entry itself) and
-- the reversal of a year-end OPENING-balance entry is dated the date of the opening entry (R2: the first day of the next fiscal year). Any other date corrupts the closed year: a closing reversal dated after the
-- year end leaves the closing counted in the balance sheet of the year end while its reversal falls outside, and the next year inherits an unclosable profit-and-loss balance (F-330).
-- The rule "an ordinary reversal is not dated before its original" (R3) needs an owner decision (OD-FIN-A, OPEN) and is NOT part of this migration.
--
-- WHEN IT FIRES: a row of type 2 (reversal) that references an original, on INSERT, and on UPDATE of a row whose status is not yet Posted, Reversed or Cancelled (so a date edited on a draft, and the submit,
-- approve and post transitions, are judged). It is skipped for rows that are Posted (4), Reversed (5) or Cancelled (6) before the update: posted history is never re-evaluated, a wrong-dated draft that
-- already exists can still be cancelled (the new status 6 is not judged), and the status update of the ORIGINAL entry to Reversed is a different row. The refusals are stable codes (the exception messages):
-- closing_reversal_must_be_dated_year_end and opening_reversal_must_be_dated_opening_date.

CREATE FUNCTION {{ReversalDateGuard.FnGuard}}() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    original_date date;
BEGIN
    IF NEW.[[JournalEntry.Type]] <> 2 OR NEW.[[JournalEntry.Reverses]] IS NULL OR NEW.[[JournalEntry.Status]] NOT IN (1, 2, 3, 4) THEN RETURN NEW; END IF;
    IF TG_OP = 'UPDATE' AND OLD.[[JournalEntry.Status]] IN (4, 5, 6) THEN RETURN NEW; END IF;
    SELECT e.[[JournalEntry.Date]] INTO original_date FROM [[JournalEntry.Table]] e
     WHERE e.[[JournalEntry.Id]] = NEW.[[JournalEntry.Reverses]]
       AND EXISTS (SELECT 1 FROM [[FiscalYearClosing.Table]] c WHERE c.[[FiscalYearClosing.ClosingEntryId]] = e.[[JournalEntry.Id]]);
    IF FOUND THEN
        IF NEW.[[JournalEntry.Date]] IS DISTINCT FROM original_date THEN RAISE EXCEPTION 'closing_reversal_must_be_dated_year_end'; END IF;
        RETURN NEW;
    END IF;
    SELECT e.[[JournalEntry.Date]] INTO original_date FROM [[JournalEntry.Table]] e
     WHERE e.[[JournalEntry.Id]] = NEW.[[JournalEntry.Reverses]]
       AND EXISTS (SELECT 1 FROM [[FiscalYearCarryforward.Table]] k WHERE k.[[FiscalYearCarryforward.EntryId]] = e.[[JournalEntry.Id]]);
    IF FOUND AND NEW.[[JournalEntry.Date]] IS DISTINCT FROM original_date THEN RAISE EXCEPTION 'opening_reversal_must_be_dated_opening_date'; END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER {{ReversalDateGuard.TrGuard}} BEFORE INSERT OR UPDATE ON [[JournalEntry.Table]] FOR EACH ROW EXECUTE FUNCTION {{ReversalDateGuard.FnGuard}}();
`;

function prefixOf(token) {
  const last = token.split(".").pop();
  if (/^Fn[A-Z]/.test(last)) return "f_";
  if (/^Tr[A-Z]/.test(last)) return "r_";
  if (/^(Pk|Uq|Fk|Ck|Ix)([A-Z]|$)/.test(last)) return "k_";
  return "c_";
}
const physical = (token) => prefixOf(token) + crypto.createHash("sha256").update("hasm.company.reversal-date-guard.v1:" + token).digest("hex").slice(0, 8);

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
  let cs = "namespace Hasm.Infrastructure.CompanyDatabase;\n\n// GENERATED by tools/schema/company-0055-reversal-date-guard.cjs for the company migration of the year-end reversal date guard (PKG-FIN-01, F-330, F-331, D-455). Do not edit: re-run the generator.\n" +
    "// Physical names are opaque (D-029), derived deterministically from the logical token, and fixed: changing one requires a new migration.\n// The entity names the function and the trigger ADDED on the existing journal entry table (no new table, no new column).\npublic static partial class CompanySchema\n{\n";
  for (const e of entities) {
    cs += `    public static class ${e}\n    {\n`;
    for (const t of tokens.filter((x) => x.startsWith(e + "."))) cs += `        public const string ${t.slice(e.length + 1)} = "${byToken.get(t)}";\n`;
    cs += "    }\n\n";
  }
  cs += "    private static IReadOnlyDictionary<string, string> ReversalDateGuardMap { get; } = new Dictionary<string, string>\n    {\n";
  for (const t of tokens) cs += `        ["${t}"] = ${t},\n`;
  cs += "    };\n}\n";
  return { sql, cs };
}

const { sql, cs } = generate();
const mode = process.argv[2];
if (mode === "--write") { fs.writeFileSync(outSql, sql); fs.writeFileSync(outCs, cs); console.log("written"); }
else if (mode === "--check") {
  const norm = (s) => s.replace(/\r\n/g, "\n");
  const ok = fs.existsSync(outSql) && fs.existsSync(outCs) && norm(fs.readFileSync(outSql, "utf8")) === sql && norm(fs.readFileSync(outCs, "utf8")) === cs;
  if (!ok) { console.error("generated reversal-date-guard schema differs from the committed files"); process.exit(1); }
  console.log("reversal-date-guard schema files match the generator");
} else { console.error("usage: --write | --check"); process.exit(2); }
