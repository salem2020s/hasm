import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { describe, expect, it } from "vitest";

/** Audit 001 F-108 / WCAG 1.4.11: pins the computed contrast ratios (from the hex values in tokens.css) of the control boundary and the read-only text pairs. A token change that drops below the threshold fails. */
const here = dirname(fileURLToPath(import.meta.url));
const css = readFileSync(join(here, "../../../packages/ui/src/tokens.css"), "utf8").replace(/\/\*[\s\S]*?\*\//g, "");
const token = (name: string): string => {
  const m = css.match(new RegExp(`${name}:\\s*(#[0-9a-fA-F]{6})\\s*;`));
  if (!m) throw new Error(`token not found: ${name}`);
  return m[1]!;
};
const lum = (hex: string): number => {
  const c = [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16) / 255).map((v) => (v <= 0.03928 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4));
  return 0.2126 * c[0]! + 0.7152 * c[1]! + 0.0722 * c[2]!;
};
const ratio = (a: string, b: string): number => { const x = lum(a), y = lum(b); return (Math.max(x, y) + 0.05) / (Math.min(x, y) + 0.05); };

describe("contrast of the design tokens (light theme)", () => {
  it("control boundary --color-control-border is at least 3:1 on card, surface and mint (WCAG 1.4.11)", () => {
    const b = token("--color-control-border");
    expect(b.toLowerCase()).toBe("#7f8c99");
    expect(ratio(b, token("--color-card"))).toBeGreaterThanOrEqual(3);
    expect(ratio(b, token("--color-surface"))).toBeGreaterThanOrEqual(3);
    expect(ratio(b, token("--color-mint"))).toBeGreaterThanOrEqual(3);
    expect(ratio(b, token("--color-card"))).toBeCloseTo(3.43, 2);
    expect(ratio(b, token("--color-surface"))).toBeCloseTo(3.16, 2);
  });
  it("the decorative --color-border-strong keeps the Revision 3 package value", () => {
    expect(token("--color-border-strong").toLowerCase()).toBe("#b6c0c9");
  });
  it("only the control selectors use --color-control-border", () => {
    const app = readFileSync(join(here, "app.css"), "utf8").replace(/\/\*[\s\S]*?\*\//g, "");
    const preview = readFileSync(join(here, "previews/preview.css"), "utf8").replace(/\/\*[\s\S]*?\*\//g, "");
    const sel = (css: string) => css.split("\n").filter((l) => l.includes("--color-control-border")).map((l) => l.trim().split("{")[0]!.trim()).filter(Boolean);
    expect(sel(app).length).toBeGreaterThanOrEqual(5);
    expect(app).toMatch(/\.tour-popover \{[^}]*--color-border-strong/);
    expect(app).toMatch(/\.combobox-list \{[^}]*--color-border-strong/);
    expect(app).toMatch(/\.jrn-grid tfoot th, \.jrn-grid tfoot td \{[^}]*--color-border-strong/);
    expect(preview).toMatch(/\.pv-search \{[^}]*--color-control-border/);
  });
  it("read-only and disabled values (text-muted on surface) stay above AA 4.5:1", () => {
    expect(ratio(token("--color-text-muted"), token("--color-surface"))).toBeCloseTo(6.96, 2);
    expect(ratio(token("--color-text-muted"), token("--color-card"))).toBeCloseTo(7.56, 2);
  });
  it("the decorative separator --color-border is unchanged", () => {
    expect(token("--color-border").toLowerCase()).toBe("#d6dde3");
  });
});
