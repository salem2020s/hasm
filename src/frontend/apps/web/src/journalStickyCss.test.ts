import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { describe, expect, it } from "vitest";

/** Slice 3a: the sticky journal action bar sits above the workspace footer and its measured height joins the document scroll padding (jsdom has no layout; e2e-qa/journalEditor.spec.ts measures it). */
const css = readFileSync(join(dirname(fileURLToPath(import.meta.url)), "app.css"), "utf8");
describe("journal sticky action bar CSS", () => {
  it("is sticky at the block end above the workspace footer, logical properties only", () => {
    const rule = css.match(/\.jrn-actions \{([^}]*)\}/)![1]!;
    expect(rule).toMatch(/position: sticky/);
    expect(rule).toMatch(/inset-block-end: var\(--workspace-footer-height, 0px\)/);
    expect(rule).toMatch(/z-index: 4/);
    expect(rule).not.toMatch(/\b(bottom|left|right):/);
  });
  it("adds the bar height to the root scroll padding", () => {
    expect(css).toMatch(/:root \{ scroll-padding-block-end: calc\(var\(--workspace-footer-height, 0px\) \+ var\(--sticky-bar-height, 0px\)\); \}/);
  });
});
