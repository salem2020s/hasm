import { describe, expect, it } from "vitest";

// Guard (UI remediation slice 2, F-028): `className="table"` has no style rule. Every page table uses the shared `data-table` inside a `table-wrap`.
const sources = import.meta.glob<string>(["./**/*.tsx", "!./**/*.test.tsx"], { eager: true, query: "?raw", import: "default" });

describe("shared table style", () => {
  it("scans the sources", () => expect(Object.keys(sources).length).toBeGreaterThan(20));
  it("never uses the undefined className=\"table\"", () => {
    const bad = Object.entries(sources).filter(([, s]) => /className=["']table["']/.test(s)).map(([f]) => f);
    expect(bad).toEqual([]);
  });
  it("every page table is data-table directly inside a table-wrap", () => {
    const bad: string[] = [];
    for (const [f, s] of Object.entries(sources)) {
      if (!f.startsWith("./pages/")) continue;
      for (const m of s.matchAll(/<table\b[^>]*>/g)) {
        if (!m[0].includes("data-table")) { bad.push(`${f}: ${m[0]}`); continue; }
        const before = s.slice(Math.max(0, m.index! - 200), m.index!);
        const nativeWrapper = /<div\b(?=[^>]*\bclassName="(?:[^"]*\s)?table-wrap(?:\s[^"]*)?")[^>]*>\s*$/.test(before);
        const sharedWrapper = /<TableViewport\b(?=[^>]*\blabel=)[^>]*>\s*$/.test(before);
        if (!nativeWrapper && !sharedWrapper) bad.push(`${f}: no table-wrap or TableViewport directly before ${m[0]}`);
      }
    }
    expect(bad).toEqual([]);
  });
});
