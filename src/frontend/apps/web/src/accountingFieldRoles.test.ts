import { readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";

const PAGES = [
  "ChartOfAccounts", "CashAccounts", "CashTransfers", "CostCenters", "Currencies",
  "ExchangeRates", "FiscalYears", "Numbering", "Branches", "Warehouses", "CostCenterPolicies",
];
const ROLE = '"(?:XS|S|M|L|XL|Fluid)"';
const size = new RegExp(`\\bsize=(?:${ROLE}|\\{(?:[^{}?]*\\?\\s*${ROLE}\\s*:\\s*)+${ROLE}\\})`);

describe("RM-7a accounting field roles", () => {
  it.each(PAGES)("%s declares a role for each eligible field", (page) => {
    const file = join(process.cwd(), "src", "pages", `${page}.tsx`);
    const source = readFileSync(file, "utf8");
    // Match the opening tag, allowing comparisons and arrows inside prop expressions.
    const fields = [...source.matchAll(/<Field\s+(?:[^>{}]|\{(?:[^{}]|\{[^{}]*\})*\})*>/g)];
    expect(fields.length).toBeGreaterThan(0);
    expect(fields.length).toBe([...source.matchAll(/<Field\s/g)].length);
    expect(fields.filter(([tag]) => !size.test(tag)).map(([tag]) => tag)).toEqual([]);

    // Raw wrappers may group checkboxes and radio choices, but editable value controls use Field.
    const raw = [...source.matchAll(/<div\b[^>]*\bclassName="[^"]*\bfield\b[^"]*"[^>]*>([\s\S]*?)<\/div>/g)];
    const unwrapped = raw.flatMap(([, body]) => [...body!.replace(/<Field\b[\s\S]*?<\/Field>/g, "").matchAll(/<(?:input|select|textarea)\b[^>]*>/g)])
      .map(([tag]) => tag)
      .filter((tag) => !/\btype="(?:checkbox|radio|hidden)"/.test(tag));
    expect(unwrapped).toEqual([]);
  });
});
