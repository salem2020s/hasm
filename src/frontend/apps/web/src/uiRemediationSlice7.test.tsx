import { readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";

/** UI remediation slice 7 (recorded follow-ups of slices 5 and 6): frontend only. Behavioural cases are in packages/ui Tabs.test.tsx, pricing.test.tsx and e2e/mobile-slice7.spec.ts. */
const css = (f: string) => readFileSync(join(__dirname, f), "utf8");
const sources = import.meta.glob<string>(["./pages/*.tsx", "!./**/*.test.tsx"], { eager: true, query: "?raw", import: "default" });
const page = (n: string) => sources[`./pages/${n}.tsx`]!;

describe("PR-397 L1: the busy Retry is muted by colour, not opacity", () => {
  const rule = () => { const c = css("app.css"); const i = c.indexOf('button[aria-busy="true"][aria-disabled="true"],'); expect(i).toBeGreaterThan(-1); return c.slice(i, c.indexOf("}", i) + 1); };
  it("sets fill, border and label colour from tokens and never opacity (the focus ring keeps full strength)", () => {
    const r = rule();
    expect(r).toContain("background: var(--color-surface)");
    expect(r).toContain("color: var(--color-text-muted)");
    expect(r).toContain("border-color: var(--color-border)");
    expect(r).toContain("cursor: progress");
    expect(r).not.toMatch(/opacity/);
    expect(r).not.toMatch(/outline/);
  });
  it("covers base, primary, danger and ghost, each with its hover, and stays scoped to busy buttons", () => {
    const r = rule();
    for (const v of ["button", "button.primary", "button.danger", "button.ghost"]) for (const h of ["", ":hover"]) expect(r).toContain(`${v}[aria-busy="true"][aria-disabled="true"]${h}`);
    expect(css("app.css")).not.toMatch(/(^|\n)\s*(\[aria-disabled|button\[aria-disabled)/);
  });
  it("the label keeps a readable contrast on the muted fill (token pair #4b5563 on #f3f6f8, WCAG AA)", () => {
    const tokens = readFileSync(join(__dirname, "../../../packages/ui/src/tokens.css"), "utf8");
    const hex = (n: string) => tokens.match(new RegExp(`--${n}:\\s*(#[0-9a-fA-F]{6})`))![1]!;
    const lum = (h: string) => { const c = [1, 3, 5].map((i) => parseInt(h.slice(i, i + 2), 16) / 255).map((v) => (v <= 0.03928 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4)); return 0.2126 * c[0]! + 0.7152 * c[1]! + 0.0722 * c[2]!; };
    const [a, b] = [lum(hex("color-text-muted")), lum(hex("color-surface"))].sort((x, y) => y - x);
    expect((a! + 0.05) / (b! + 0.05)).toBeGreaterThanOrEqual(4.5);
  });
});

describe("PR-397 L2: the phone minimum width is for the name/label cell only", () => {
  it("the 7rem rule targets td.report-name, no broader selector", () => {
    const c = css("reportDesign.css");
    expect(c).toMatch(/@media \(max-width: 48rem\) \{[^@]*\.report-table td\.report-name \{ min-inline-size: 7rem; overflow-wrap: break-word; \}/);
    expect(c).not.toContain("td:not(.num):not(.report-code) { min-inline-size");
    expect(c.match(/min-inline-size: 7rem/g)).toHaveLength(1);
    expect(c).toContain(".report-table td:not(.num) { padding-inline-end: var(--space-4); overflow-wrap: anywhere; }"); // the base rule that long GL descriptions and references keep
  });
  it("only the trial balance name and the statement item cells carry report-name; the GL description, reference and date cells do not", () => {
    expect(page("LedgerReports")).toMatch(/k === "name" \? <td key=\{k\} className="report-name">/);
    expect(page("FinancialStatements")).toMatch(/<td className="report-name">\{l\.accountId/);
    const gl = page("LedgerReports").split("rep-gl-table")[1]!;
    expect(gl).not.toContain("report-name");
    expect(page("LedgerReports").match(/report-name/g)).toHaveLength(1);
  });
});

describe("remaining plain view/open buttons adopt the shared RowAction (pure markup swap)", () => {
  const cases: [string, number][] = [["CashVouchers", 1], ["CashTransfers", 1], ["Imports", 1], ["StockBalances", 2], ["PartyApprovals", 1]];
  for (const [name, n] of cases) {
    it(`${name}: ${n} row action(s) use RowAction and no plain table-cell button remains for view/open`, () => {
      const s = page(name);
      expect(s).toMatch(/import \{[^}]*\bRowAction\b[^}]*\} from "\.\.\/components"/);
      expect(s.match(/<td><RowAction /g)).toHaveLength(n);
      expect(s.match(/<\/RowAction><\/td>/g)).toHaveLength(n);
      const plain = (s.match(/<td[^>]*><button type="button"[^>]*>(?!×)/g) ?? []).filter((x) => !x.includes("aria-label"));
      expect(plain).toEqual([]);
    });
  }
  it("no list table cell anywhere holds a plain unclassed type=button text button except the recorded link-styled and icon cases", () => {
    const bad = Object.entries(sources).filter(([, s]) => /<td[^>]*><button type="button" onClick/.test(s)).map(([f]) => f);
    expect(bad).toEqual([]);
  });
});

describe("PR-389 L6 / PR-388 N1 doc follow-ups", () => {
  it("the number policy lists Q-4 before Q-6", () => {
    const d = readFileSync(join(__dirname, "../../../../../docs/NUMBER-FORMATTING-POLICY.md"), "utf8");
    expect(d.indexOf("* Q-4:")).toBeGreaterThan(-1);
    expect(d.indexOf("* Q-4:")).toBeLessThan(d.indexOf("* Q-6 "));
  });
});
