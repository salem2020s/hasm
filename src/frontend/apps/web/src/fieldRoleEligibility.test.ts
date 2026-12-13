import { readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";

/**
 * UI Wave 2 slice 4 (A5, gate G6 of docs/DESIGN-FIDELITY-DOD.md): every `<Field>` and every raw `div.field` of the production screens has a semantic size role
 * (`size=` / `fieldSizeAttrs(...)`, packages/ui/src/fieldSizing.ts) or is in the EXCEPTIONS register below with its reason. The register counts per file, so a NEW unroled
 * field fails until it gets a role or a reviewed entry, and a role added to a registered field fails until the entry is lowered (the register can only shrink).
 * Static source scan only (no browser): the rendered `unroledFields` metric of e2e-geometry stays the geometry evidence.
 */
interface Exception { file: string; kind: "Field" | "div.field"; count: number; reason: string }
const EXCEPTIONS: readonly Exception[] = [
  // Centred authentication and account cards (REMEDIATION-ROADMAP RM-7 exclusions): one-column cards whose width is the card, not a field role.
  { file: "pages/Login.tsx", kind: "Field", count: 2, reason: "centred sign-in card" },
  { file: "pages/MfaStep.tsx", kind: "Field", count: 3, reason: "centred second-step card" },
  { file: "pages/Security.tsx", kind: "Field", count: 2, reason: "account security card" },
  { file: "pages/Profile.tsx", kind: "Field", count: 2, reason: "account profile card" },
  { file: "stepUp.tsx", kind: "Field", count: 1, reason: "step-up confirmation dialog" },
  // A checkbox has no value width to size: the label text is its extent.
  { file: "pages/NegativeStock.tsx", kind: "Field", count: 2, reason: "two checkbox fields (no value width)" },
  { file: "pages/ApprovalPolicies.tsx", kind: "div.field", count: 1, reason: "one checkbox row (no value width); the stage row now carries the S role" },
  { file: "pages/AttachmentsPanel.tsx", kind: "div.field", count: 1, reason: "checkbox row" },
  { file: "pages/CashMovementReport.tsx", kind: "div.field", count: 1, reason: "checkbox row" },
  { file: "pages/CostCenterPolicies.tsx", kind: "div.field", count: 3, reason: "two checkbox rows and a plain wrapper of an already sized Field (size L)" },
  { file: "pages/CostCenters.tsx", kind: "div.field", count: 1, reason: "checkbox row" },
  { file: "pages/LedgerReports.tsx", kind: "div.field", count: 2, reason: "two checkbox rows" },
  { file: "pages/Numbering.tsx", kind: "div.field", count: 1, reason: "checkbox row" },
  { file: "pages/Taxes.tsx", kind: "div.field", count: 1, reason: "checkbox row" },
  // Read-only text blocks, not value inputs.
  { file: "pages/CashAccounts.tsx", kind: "div.field", count: 1, reason: "read-only masked-number text block" },
  { file: "pages/FiscalClosing.tsx", kind: "div.field", count: 1, reason: "read-only policy statement" },
  // Nested: the surrounding wrapper already carries the role (size L), the inner Field fills it.
  { file: "pages/CommercialDocuments.tsx", kind: "Field", count: 1, reason: "party search input inside the L-sized party wrapper" },
];

const SRC = join(__dirname);
const UI = join(__dirname, "../../../packages/ui/src");
const files = (dir: string, base = ""): string[] => readdirSync(join(dir, base), { withFileTypes: true }).flatMap((e) =>
  e.isDirectory() ? (e.name === "node_modules" ? [] : files(dir, join(base, e.name))) : /\.tsx$/.test(e.name) && !/\.test\./.test(e.name) ? [join(base, e.name)] : []);

const ROLED = /\bsize=["{]|\{\.\.\.fieldSizeAttrs\(|data-field-size=/;   // only an actual role counts: a size prop, the shared fieldSizeAttrs spread or a literal data-field-size; a spread of an unknown object does not
function unroled(src: string): { Field: number; "div.field": number } {
  let field = 0, div = 0, m: RegExpExecArray | null;
  const f = /<Field\b/g;
  while ((m = f.exec(src))) { const rest = src.slice(m.index), end = rest.indexOf("=>"); if (!ROLED.test(rest.slice(0, end < 0 ? 400 : end))) field++; }
  const d = /<div\s+className=(?:"field(?:\s[^"]*)?"|\{`field[^`]*`\})[^>]*>/g;
  while ((m = d.exec(src))) if (!ROLED.test(m[0])) div++;
  return { Field: field, "div.field": div };
}

describe("G6: every Field has a semantic size role or a recorded exception", () => {
  const found = new Map<string, { Field: number; "div.field": number }>();
  for (const f of files(SRC)) { const u = unroled(readFileSync(join(SRC, f), "utf8")); if (u.Field || u["div.field"]) found.set(f.replace(/\\/g, "/"), u); }
  for (const f of files(UI)) { if (f === "Field.tsx") continue; const u = unroled(readFileSync(join(UI, f), "utf8")); if (u.Field || u["div.field"]) found.set(`ui/${f.replace(/\\/g, "/")}`, u); }

  it("the scan sees the screens (positive control: a role-less Field and a roled one are told apart)", () => {
    expect(unroled('<Field id="a" label="x">{(p) => <input {...p} />}</Field>').Field).toBe(1);
    expect(unroled('<Field id="a" size="M" label="x">{(p) => <input {...p} />}</Field>').Field).toBe(0);
    expect(unroled('<div className="field"><label>x</label></div>')["div.field"]).toBe(1);
    expect(unroled('<div className="field" {...fieldSizeAttrs("L")}>')["div.field"]).toBe(0);
    expect(unroled('<div className="field" {...rest}>')["div.field"], "a spread of an unknown object is not a role").toBe(1);
    expect(unroled('<Field id="a" label="x" {...props}>{(p) => <input {...p} />}</Field>').Field, "a spread of an unknown object is not a role").toBe(1);
    expect(files(SRC).filter((f) => f.startsWith("pages")).length).toBeGreaterThan(40);
  });

  it("the shared list-search wrapper is the only package-level exception, sized by .lt-search", () => {
    expect([...found.keys()].filter((k) => k.startsWith("ui/"))).toEqual(["ui/ListToolbar.tsx"]);
  });

  it("every unroled Field and div.field is in the register, with an exact count", () => {
    const registered = new Map<string, number>();
    for (const e of EXCEPTIONS) registered.set(`${e.file}|${e.kind}`, (registered.get(`${e.file}|${e.kind}`) ?? 0) + e.count);
    registered.set("ui/ListToolbar.tsx|div.field", 1);   // the shared list search box: width comes from .lt-search (one search input per list, not a form field)
    const actual = new Map<string, number>();
    for (const [f, u] of found) for (const k of ["Field", "div.field"] as const) if (u[k]) actual.set(`${f}|${k}`, u[k]);
    expect(Object.fromEntries([...actual].sort())).toEqual(Object.fromEntries([...registered].sort()));
  });
});
