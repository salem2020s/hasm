import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { describe, expect, it } from "vitest";

/** UI roadmap 1a stylesheet contract: table headings do not wrap awkwardly, and the rule is direction-neutral (EN LTR and AR RTL). jsdom has no layout engine, so the structure is pinned. */
const here = dirname(fileURLToPath(import.meta.url));
const css = readFileSync(join(here, "app.css"), "utf8").replace(/\/\*[\s\S]*?\*\//g, "");
const block = (selector: string): string => {
  const line = css.split("\n").find((l) => l.startsWith(`${selector} {`));
  if (!line) throw new Error(`rule not found: ${selector}`);
  return line.slice(line.indexOf("{") + 1, line.indexOf("}"));
};

describe("table heading no-wrap rule", () => {
  it("keeps data-table and journal-grid headings on one line", () => {
    for (const sel of [".data-table thead th, .jrn-grid thead th"]) {
      const b = block(sel);
      expect(b).toMatch(/white-space:\s*nowrap/);
      expect(b).toMatch(/word-break:\s*keep-all/);
      expect(b).toMatch(/overflow-wrap:\s*normal/);
    }
  });
  it("offers an explicit opt-in to wrap and uses no physical left/right properties", () => {
    expect(block(".data-table thead th.th-wrap, .jrn-grid thead th.th-wrap")).toMatch(/white-space:\s*normal/);
    expect(block(".data-table thead th, .jrn-grid thead th")).not.toMatch(/\b(left|right)\b/);
  });
  it("scrolls wide tables inside .table-wrap, never the page", () => {
    expect(block(".table-wrap")).toMatch(/overflow-x:\s*auto/);
  });
});
