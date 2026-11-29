import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { describe, expect, it } from "vitest";

/**
 * Mobile web slice 3 (docs/MOBILE-WEB.md): contract of the shared stylesheet for forms, tables and dialogs. jsdom has no layout engine, so the measured behaviour
 * (16px, 44px, sticky column, dialog fit) is asserted in the browser by e2e/mobile-forms.spec.ts; this test pins the STRUCTURE that keeps desktop and Tauri unchanged:
 * everything slice 3 adds sits inside a media query, uses logical properties, and never removes the 16px/44px guarantees.
 */
const css = readFileSync(join(dirname(fileURLToPath(import.meta.url)), "app.css"), "utf8");
const MARK = "/* ---- Mobile web slice 3";
const slice = css.slice(css.indexOf(MARK));

/** Splits the slice-3 block into its top-level @media blocks (the block is flat: no nesting beyond one level). */
function mediaBlocks(source: string): { query: string; body: string }[] {
  const out: { query: string; body: string }[] = [];
  let i = 0;
  while (true) {
    const at = source.indexOf("@media", i);
    if (at < 0) break;
    const open = source.indexOf("{", at);
    let depth = 1; let j = open + 1;
    while (depth > 0 && j < source.length) { if (source[j] === "{") depth++; else if (source[j] === "}") depth--; j++; }
    out.push({ query: source.slice(at + 6, open).trim(), body: source.slice(open + 1, j - 1) });
    i = j;
  }
  return out;
}
const blocks = mediaBlocks(slice);
const withQuery = (q: string) => blocks.find((b) => b.query === q)!;

describe("slice 3 stylesheet contract", () => {
  it("has the slice marker and exactly three media blocks", () => {
    expect(css.indexOf(MARK)).toBeGreaterThan(0);
    expect(blocks.map((b) => b.query)).toEqual(["(pointer: coarse) and (hover: none)", "(max-width: 48rem)", "(max-width: 48rem), (pointer: coarse) and (hover: none)"]);
  });

  it("adds no rule outside a media query (desktop and Tauri computed values stay as before)", () => {
    let rest = slice;
    for (const b of blocks) rest = rest.replace(`@media ${b.query} {${b.body}}`, "");
    const withoutComments = rest.replace(/\/\*[\s\S]*?\*\//g, "").trim();
    expect(withoutComments).toBe("");
  });

  it("touch devices: 16px text controls (selects and textareas included) and 44px targets, checkboxes and radios excluded from the font rule", () => {
    const b = withQuery("(pointer: coarse) and (hover: none)").body;
    expect(b).toMatch(/select, textarea, \.field select, \.field textarea \{ font-size: 1rem; \}/);
    expect(b).toMatch(/input:not\(\[type="checkbox"\]\):not\(\[type="radio"\]\)[^{]*\{ font-size: 1rem; \}/);
    expect(b).toMatch(/button:not\(\.link\), \.data-table button, \.banner button, \.tab \{ min-height: 2\.75rem; \}/);
    expect(b).toMatch(/\.field select[^{]*\{ min-height: 2\.75rem; \}/);
    expect(b).toMatch(/label:has\(> input\[type="checkbox"\]\)[^{]*\{[^}]*min-height: 2\.75rem/);
  });

  it("narrow windows: the identifying column is sticky at the inline-start edge (logical, so RTL works) and tables keep scrolling inside .table-wrap", () => {
    const b = withQuery("(max-width: 48rem)").body;
    expect(b).toMatch(/\.data-table th:first-child, \.data-table td:first-child \{[^}]*position: sticky; inset-inline-start: 0;/);
    expect(b).not.toMatch(/(^|[\s;{])(left|right)\s*:/);
  });

  it("dialogs: safe-area padding on all four physical sides and an own scroll area; no physical left/right offsets", () => {
    const b = withQuery("(max-width: 48rem), (pointer: coarse) and (hover: none)").body;
    for (const side of ["top", "right", "bottom", "left"]) expect(b).toContain(`env(safe-area-inset-${side})`);
    expect(b).toMatch(/\.dialog \{[^}]*max-height: 100%; overflow-y: auto;/);
    expect(b).not.toMatch(/(^|[\s;{])(margin|padding)-(left|right)\s*:/);
  });

  it("uses only logical properties in the added rules (slice 3 block)", () => {
    const body = blocks.map((b) => b.body).join("\n");
    expect(body).not.toMatch(/(^|[\s;{])(margin|padding|border)-(left|right)\s*:/);
    expect(body).not.toMatch(/text-align:\s*(left|right)/);
  });
});
