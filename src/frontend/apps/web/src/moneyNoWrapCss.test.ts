import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { describe, expect, it } from "vitest";

/** QA-023: jsdom has no layout, so the structure of the shared rule is pinned: the selectors, the declarations and that nothing clips digits. */
const here = dirname(fileURLToPath(import.meta.url));
const css = readFileSync(join(here, "../../../packages/ui/src/tokens.css"), "utf8").replace(/\/\*[\s\S]*?\*\//g, "");
const rules = [...css.matchAll(/([^{}]+)\{([^{}]*)\}/g)].map((m) => ({ sel: m[1]!.trim(), body: m[2]! }));

describe("shared monetary value rule (QA-023)", () => {
  const rule = rules.find((r) => r.sel.includes(".money") && r.body.includes("white-space: nowrap"));
  it("exists with nowrap, normal overflow wrapping and bidi isolation", () => {
    expect(rule).toBeDefined();
    for (const d of ["white-space: nowrap", "overflow-wrap: normal", "word-break: keep-all", "unicode-bidi: isolate"]) expect(rule!.body).toContain(d);
  });
  it("is scoped to money, amount, num and data-money only, with higher specificity than a plain class", () => {
    for (const c of [".money", ".num", ".amount", "[data-money]"]) expect(rule!.sel).toContain(c);
    expect(rule!.sel).toContain(":root");
  });
  it("does not apply to every left-to-right isolate (lists of codes, date ranges and quantity text may wrap)", () => {
    expect(css).not.toMatch(/bdi\[dir=["']?ltr["']?\][^{]*\{[^}]*white-space:\s*nowrap/);
    for (const c of [".info-panel", ".learning-panel", "dialog"]) expect(rule!.sel).not.toContain(c);
  });
  it("never clips: no overflow hidden or text-overflow in the shared rule", () => {
    expect(rule!.body).not.toMatch(/overflow\s*:\s*hidden|text-overflow/);
  });
});
