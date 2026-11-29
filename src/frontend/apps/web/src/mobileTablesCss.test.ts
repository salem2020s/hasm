import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { describe, expect, it } from "vitest";

/** Mobile web slice 4: structure of mobileTables.css (desktop and Tauri layout unchanged; logical properties; card, priority, hint and sticky rules present). */
const css = readFileSync(join(dirname(fileURLToPath(import.meta.url)), "mobileTables.css"), "utf8");
const open = css.indexOf("@media");
const outside = css.slice(0, open) + css.slice(css.lastIndexOf("}") + 1);
const inside = css.slice(css.indexOf("{", open) + 1, css.lastIndexOf("}"));

describe("slice 4 stylesheet contract", () => {
  it("has one media block at the shell breakpoint and only a focus ring outside it", () => {
    expect(css.match(/@media/g)).toHaveLength(1);
    expect(css).toContain("@media (max-width: 48rem)");
    const rules = outside.replace(/\/\*[\s\S]*?\*\//g, "").split("}").map((r) => r.trim()).filter(Boolean);
    expect(rules).toHaveLength(1);
    expect(rules[0]).toMatch(/^\.table-wrap:focus-visible/);
  });
  it("is opt-in: card, priority and sticky rules key off classes, never bare tables", () => {
    for (const sel of [".data-table--cards", ".data-table--priority", ".actions-sticky", '[data-scrollable="true"]']) expect(inside).toContain(sel);
    expect(inside).not.toMatch(/(^|\n)\s*(table|td|tr)\s*[{,]/);
  });
  it("card cells print the column header and the identifying cell is not sticky", () => {
    expect(inside).toContain("content: attr(data-label)");
    expect(inside).toMatch(/\.data-table--cards td:first-child \{ position: static/);
  });
  it("uses logical properties only", () => {
    expect(css).not.toMatch(/\b(margin|padding|border)-(left|right)\b|\b(left|right)\s*:/);
    expect(css).toContain("env(safe-area-inset-bottom)");
  });
});
