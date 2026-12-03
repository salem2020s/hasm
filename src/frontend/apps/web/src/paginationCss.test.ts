import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { describe, expect, it } from "vitest";

/** Stylesheet pin (UI slice 4c): the pagination arrows are drawn for LTR and mirrored in RTL by exactly one rule. jsdom has no layout, so the real computed transform is asserted in e2e-qa/pagination.spec.ts. */
const css = readFileSync(join(dirname(fileURLToPath(import.meta.url)), "app.css"), "utf8").replace(/\/\*[\s\S]*?\*\//g, "");
describe("pagination arrow mirroring", () => {
  it("mirrors .pg-arrow horizontally only under [dir=rtl], and never in the base rule", () => {
    expect(css).toMatch(/\[dir="rtl"\] \.pagebar \.pg-arrow \{ transform: scaleX\(-1\); \}/);
    expect(css).not.toMatch(/(^|\n)\.pagebar \.pg-arrow\s*\{[^}]*transform/);
  });
});
