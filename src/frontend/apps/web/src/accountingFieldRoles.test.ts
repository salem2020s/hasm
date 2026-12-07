import { readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";

const PAGES = [
  "ChartOfAccounts", "CashAccounts", "CashTransfers", "CostCenters", "Currencies",
  "ExchangeRates", "FiscalYears", "Numbering", "Branches", "Warehouses", "CostCenterPolicies",
];

describe("RM-7a accounting field roles", () => {
  it.each(PAGES)("%s declares a role for each Field", (page) => {
    const file = join(process.cwd(), "src", "pages", `${page}.tsx`);
    const source = readFileSync(file, "utf8");
    // Restricted to our page Field markup. Check the attributes before the first label expression.
    const fields = [...source.matchAll(/<Field\s+([^]*?)(?=\slabel=)/g)];
    expect(fields.length).toBeGreaterThan(0);
    expect(fields.length).toBe([...source.matchAll(/<Field\s/g)].length);
    expect(fields.filter(([, props]) => !/\bsize=(?:"(?:XS|S|M|L|XL|Fluid)"|\{)/.test(props!)).map(([, props]) => props)).toEqual([]);
  });
});
