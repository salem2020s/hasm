import { readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";

const PAGES = ["Parties", "PartyRoles", "PartyApprovals", "InventoryUnits", "StockBalances",
  "NegativeStock", "NegativeExceptionPanel", "StockAdjustmentPanel", "InventoryAccounting"];

const EXCEPTIONS = new Set(["neg-enabled", "neg-second"]);

function missingRoles(source: string, page: string) {
  const fields = [...source.matchAll(/<Field\s+(?:[^>{}]|\{(?:[^{}]|\{[^{}]*\})*\})*>/g)];
  const missing = fields.filter(([tag]) => !/\bsize="(?:XS|S|M|L|XL|Fluid)"/.test(tag))
    .filter(([tag]) => page !== "NegativeStock" || !EXCEPTIONS.has(/\bid="([^"]+)"/.exec(tag)?.[1] ?? ""));
  return { fields, missing: missing.map(([tag]) => tag) };
}

const read = (page: string) => readFileSync(join(process.cwd(), "src", "pages", `${page}.tsx`), "utf8");

describe("RM-7b semantic field roles", () => {
  it.each(PAGES)("%s declares a role for every eligible Field", (page) => {
    const source = read(page);
    const { fields, missing } = missingRoles(source, page);
    expect(fields.length).toBeGreaterThan(0);
    expect(fields.length).toBe([...source.matchAll(/<Field\s/g)].length);
    expect(missing).toEqual([]);

    if (page === "NegativeStock") for (const id of EXCEPTIONS) {
      expect(source).toMatch(new RegExp(`<Field id="${id}"[^\\n]*<input[^\\n]*type="checkbox"`));
    }
  });

  it("detects removal of a size from the representative code field", () => {
    const original = read("PartyRoles");
    const mutated = original.replace('<Field id="pr-rep-code" size="S"', '<Field id="pr-rep-code"');
    expect(mutated).not.toBe(original);
    expect(missingRoles(mutated, "PartyRoles").missing).toEqual([expect.stringContaining('id="pr-rep-code"')]);
  });
});
