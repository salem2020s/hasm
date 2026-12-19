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
  it("covers cells, amounts, info/learning panels, tables and dialogs, and has higher specificity than a plain class", () => {
    for (const c of [".num", ".amount", ".info-panel", ".learning-panel", ".data-table", ".report-table", "dialog"]) expect(rule!.sel).toContain(c);
    expect(rule!.sel).toContain(":root");
  });
  it("never clips: no overflow hidden or text-overflow in the shared rule", () => {
    expect(rule!.body).not.toMatch(/overflow\s*:\s*hidden|text-overflow/);
  });
});
