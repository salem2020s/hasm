import { readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { parseAst } from "rolldown/parseAst";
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
  { file: "PinnedCommandsDialog.tsx", kind: "div.field", count: 1, reason: "checkbox row per pin candidate (one JSX element, rendered per command; `key` before `className` hid it from the earlier text scan, L-8)" },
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

/**
 * Role detection on the parsed syntax tree (rolldown's oxc parser, already a build dependency of vite; the TypeScript 7 package has no JS compiler API), not on text: only the attributes of the real element count,
 * in any order and across lines. A role is a `size` prop (Field only) whose value is not the literal undefined/null/empty, a `{...fieldSizeAttrs(x)}` spread with an x that is not undefined/null (anywhere inside the spread
 * expression), or a `data-field-size` attribute with a non-empty value (div.field only). `data-size`, `size={undefined}`, a spread of an unknown object and a role on a CHILD element never count.
 */
type Node = { type: string; [k: string]: any };   // eslint-disable-line @typescript-eslint/no-explicit-any -- ESTree/JSX nodes are walked structurally
const unwrap = (e: Node | null | undefined): Node | null | undefined => { while (e && (e.type === "ParenthesizedExpression" || e.type === "TSAsExpression" || e.type === "TSNonNullExpression" || e.type === "TSSatisfiesExpression")) e = e.expression; return e; };
const isEmptyValue = (e0: Node | null | undefined): boolean => {
  const e = unwrap(e0);
  if (!e) return false;
  return (e.type === "Identifier" && e.name === "undefined") || (e.type === "Literal" && (e.value === null || (typeof e.value === "string" && e.value.trim() === "")))
    || (e.type === "TemplateLiteral" && e.expressions.length === 0 && e.quasis.every((q: Node) => q.value.cooked.trim() === ""));
};
/** The value expression of a JSX attribute: undefined = bare attribute (`<x size>`), else the literal or the `{expression}` content. */
const attrValue = (a: Node): Node | undefined => (a.value?.type === "JSXExpressionContainer" ? a.value.expression : a.value ?? undefined);
const hasFieldSizeCall = (n: unknown): boolean => {
  if (Array.isArray(n)) return n.some(hasFieldSizeCall);
  if (!n || typeof n !== "object") return false;
  const x = n as Node;
  if (x.type === "CallExpression" && x.callee?.type === "Identifier" && x.callee.name === "fieldSizeAttrs" && x.arguments.length > 0 && !isEmptyValue(x.arguments[0])) return true;
  return Object.values(x).some((v) => v && typeof v === "object" && hasFieldSizeCall(v));
};
function hasRole(el: Node, kind: "Field" | "div.field"): boolean {
  return (el.attributes as Node[]).some((p) => {
    if (p.type === "JSXSpreadAttribute") return hasFieldSizeCall(p.argument);
    if (p.name.type !== "JSXIdentifier") return false;      // namespaced names (a:b) are never a role
    const v = attrValue(p);
    if (!v) return false;                                    // a bare `size` / `data-field-size` carries no role value
    if (kind === "Field" && p.name.name === "size") return !isEmptyValue(v);
    if (kind === "div.field" && p.name.name === "data-field-size") return !isEmptyValue(v);
    return false;
  });
}
/** Static class tokens of a className value: string literals, template heads/spans, branches of a conditional, both sides of a `+` or `||`. A dynamic substitution contributes nothing. */
function classTokens(e0: Node | null | undefined): string[] {
  const e = unwrap(e0);
  if (!e) return [];
  const split = (t: string) => t.split(/\s+/).filter(Boolean);
  if (e.type === "Literal") return typeof e.value === "string" ? split(e.value) : [];
  if (e.type === "TemplateLiteral") return e.quasis.flatMap((q: Node) => split(q.value.cooked ?? ""));
  if (e.type === "ConditionalExpression") return [...classTokens(e.consequent), ...classTokens(e.alternate)];
  if (e.type === "BinaryExpression" || e.type === "LogicalExpression") return [...classTokens(e.left), ...classTokens(e.right)];
  return [];
}
function unroled(src: string): { Field: number; "div.field": number } {
  const ast = parseAst(src, { lang: "tsx" }, "x.tsx") as unknown as Node;
  let field = 0, div = 0;
  const visit = (n: unknown): void => {
    if (Array.isArray(n)) { n.forEach(visit); return; }
    if (!n || typeof n !== "object") return;
    const x = n as Node;
    if (x.type === "JSXOpeningElement" && x.name.type === "JSXIdentifier") {
      if (x.name.name === "Field" && !hasRole(x, "Field")) field++;
      if (x.name.name === "div") {
        const cn = (x.attributes as Node[]).find((p) => p.type === "JSXAttribute" && p.name.type === "JSXIdentifier" && p.name.name === "className");
        if (cn && classTokens(attrValue(cn)).includes("field") && !hasRole(x, "div.field")) div++;
      }
    }
    for (const v of Object.values(x)) if (v && typeof v === "object") visit(v);
  };
  visit(ast);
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
    expect(unroled('<div className="field" {...fieldSizeAttrs("L")}></div>')["div.field"]).toBe(0);
    expect(unroled('<div className="field" {...rest}></div>')["div.field"], "a spread of an unknown object is not a role").toBe(1);
    expect(unroled('<Field id="a" label="x" {...props}>{(p) => <input {...p} />}</Field>').Field, "a spread of an unknown object is not a role").toBe(1);
    expect(files(SRC).filter((f) => f.startsWith("pages")).length).toBeGreaterThan(40);
  });

  it("adversarial controls, no role: look-alike attributes, empty values, wrong element, child-only roles", () => {
    const none = (src: string, kind: "Field" | "div.field" = "Field") => unroled(src)[kind];
    expect(none('<Field id="a" label="x" data-size="m">{(p) => <input {...p} />}</Field>'), "data-size is not a role").toBe(1);
    expect(none('<Field id="a" label="x" size={undefined}>{(p) => <input {...p} />}</Field>'), "size={undefined}").toBe(1);
    expect(none('<Field id="a" label="x" size={null}>{(p) => <input {...p} />}</Field>'), "size={null}").toBe(1);
    expect(none('<Field id="a" label="x" size="">{(p) => <input {...p} />}</Field>'), "empty size").toBe(1);
    expect(none('<Field id="a" label="x" size>{(p) => <input {...p} />}</Field>'), "bare size").toBe(1);
    expect(none('<Field id="a" label="x" {...fieldSizeAttrs(undefined)}>{(p) => <input {...p} />}</Field>'), "fieldSizeAttrs(undefined)").toBe(1);
    expect(none('<Field id="a" label="x">{(p) => <input size="40" {...p} />}</Field>'), "size on the CHILD input is not a role of the Field").toBe(1);
    expect(none('<Field id="a" label="x">{(p) => <div data-field-size="m"><input {...p} /></div>}</Field>'), "a role on a child element").toBe(1);
    expect(none('<div className="field" data-size="m"></div>', "div.field"), "data-size on a div.field").toBe(1);
    expect(none('<div className="field" size="M"></div>', "div.field"), "a size attribute is not a role on a div").toBe(1);
    expect(none('<div className="field" data-field-size=""></div>', "div.field"), "empty data-field-size").toBe(1);
    expect(none('<div className="field" data-field-size={undefined}></div>', "div.field"), "data-field-size={undefined}").toBe(1);
    expect(none('<div className="field" {...fieldSizeAttrs(undefined)}></div>', "div.field")).toBe(1);
    expect(none('<div className="field"><span data-field-size="m" /></div>', "div.field"), "a role on a child element").toBe(1);
    expect(none('<span className="field"></span>', "div.field"), "only div counts").toBe(0);
    expect(none('<div className="field-row"></div>', "div.field"), "field-row is another class").toBe(0);
    expect(none('<div className="fields"></div>', "div.field"), "fields is another class").toBe(0);
  });

  it("adversarial controls, found: attribute order, spacing, template and multi-line forms", () => {
    const n = (src: string) => unroled(src)["div.field"];
    expect(n('<div key={c.id} className="field"><label>x</label></div>'), "className not the first attribute (PinnedCommandsDialog)").toBe(1);
    expect(n('<div data-testid="x" onClick={f} className="check field"></div>'), "className last, field among several classes").toBe(1);
    expect(n('<div\n  id="a"\n  className={`field${error ? " field-invalid" : ""}`}\n></div>'), "template literal over several lines").toBe(1);
    expect(n('<div className={error ? "field field-invalid" : "field"}></div>'), "conditional class").toBe(1);
    expect(n('<div className={"field"} data-x="1"></div>'), "className as an expression container").toBe(1);
    expect(n('<div id="a" className="field" {...fieldSizeAttrs("M")}></div>'), "spread role is found anywhere").toBe(0);
    expect(n('<div className="field" id="a" data-field-size="m"></div>'), "a literal data-field-size is a role").toBe(0);
    expect(n('<div id="a" {...fieldSizeAttrs(size)} className="field"></div>'), "spread before className").toBe(0);
    expect(n('<div className="field" {...(wide ? fieldSizeAttrs("L") : {})}></div>'), "conditional spread containing fieldSizeAttrs").toBe(0);
    expect(unroled('<Field\n  label="x"\n  id="a"\n  size="S"\n>{(p) => <input {...p} />}</Field>').Field, "size on a later line").toBe(0);
    expect(unroled('<Field id="a" size={wide ? "L" : "M"} label="x">{(p) => <input {...p} />}</Field>').Field, "a dynamic size is a role").toBe(0);
    expect(unroled('<><Field id="a" label="x">{(p) => <input {...p} />}</Field><Field id="b" size="M" label="y">{(p) => <input {...p} />}</Field></>').Field, "only the role-less sibling counts").toBe(1);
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
