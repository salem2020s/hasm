import { describe, expect, it } from "vitest";
import { buildRunInput, buildSaveBody, canGroupBy, canSubtotal, cellView, chartHints, classifyRow, designCounters, effectiveLimits, groupableColumns, isNumericType, subtotalColumns } from "./reportDesignModel";
import type { ReportDesignInput } from "./reportDesigns";

const col = (key: string, type: string) => ({ key, type });
const base: ReportDesignInput = { schemaVersion: 1, baseDefinitionId: "x", nameAr: "ا", nameEn: "A", columns: [{ key: "account" }, { key: "debit", subtotal: true }, { key: "credit" }] };

describe("limits and counters (40 / 10 / 3 / 4 / 4)", () => {
  it("uses the contract defaults and replaces three of them by the served limits", () => {
    expect(effectiveLimits()).toMatchObject({ maxColumns: 40, maxFormulas: 10, maxGroupBy: 3, maxSort: 4, maxSeries: 4, maxFormulaLength: 500, maxBodyBytes: 65536 });
    expect(effectiveLimits({ maxColumns: 12, maxFormulas: 2, maxGroupBy: 1, maxRows: 5 })).toMatchObject({ maxColumns: 12, maxFormulas: 2, maxGroupBy: 1, maxSort: 4 });
    expect(effectiveLimits({ maxColumns: 0, maxFormulas: -1, maxGroupBy: 1.5 as number })).toMatchObject({ maxColumns: 40, maxFormulas: 10, maxGroupBy: 3 });
  });
  it("counts used, remaining and whether one more may be added", () => {
    const c = designCounters({ ...base, formulas: [{ name: "f", titleAr: "ا", titleEn: "F", expression: "debit" }], groupBy: ["a", "b", "c"], sort: [{ key: "a" }], chart: { type: "bar", category: "a", series: ["x", "y", "z", "w"] } });
    expect(c.columns).toEqual({ used: 3, max: 40, remaining: 37, canAdd: true });
    expect(c.formulas.canAdd).toBe(true);
    expect(c.groupBy).toEqual({ used: 3, max: 3, remaining: 0, canAdd: false });
    expect(c.series.canAdd).toBe(false);
    expect(c.sort.remaining).toBe(3);
    const full = designCounters({ columns: Array.from({ length: 40 }, (_, i) => ({ key: `k${i}` })) });
    expect(full.columns.canAdd).toBe(false);
    expect(full.formulas.used).toBe(0);
  });
});

describe("eligibility by column type (served lower case and capitalised both accepted; unknown is never eligible)", () => {
  it("subtotal: money, integer, exact only", () => {
    for (const t of ["money", "Money", "integer", "Exact"]) expect(canSubtotal(t), t).toBe(true);
    for (const t of ["percent", "rate", "text", "code", "date", "boolean", "", "mystery"]) expect(canSubtotal(t), t).toBe(false);
  });
  it("group by: text, code, date, boolean, integer only", () => {
    for (const t of ["text", "Code", "date", "boolean", "Integer"]) expect(canGroupBy(t), t).toBe(true);
    for (const t of ["money", "percent", "rate", "exact", "", "mystery"]) expect(canGroupBy(t), t).toBe(false);
  });
  it("numeric: money, integer, percent, rate, exact", () => {
    for (const t of ["money", "integer", "percent", "rate", "exact"]) expect(isNumericType(t), t).toBe(true);
    for (const t of ["text", "date", "boolean", "code", "", undefined as never]) expect(isNumericType(t), String(t)).toBe(false);
  });
  it("filters served columns in the served order", () => {
    const cols = [col("a", "text"), col("b", "money"), col("c", "integer"), col("d", "percent")];
    expect(groupableColumns(cols).map((c) => c.key)).toEqual(["a", "c"]);
    expect(subtotalColumns(cols).map((c) => c.key)).toEqual(["b", "c"]);
  });
});

describe("chart hints (hints only, the server decides)", () => {
  const typeOf = (k: string) => ({ debit: "money", credit: "money", account: "text", pct: "percent" } as Record<string, string>)[k];
  it("no chart, no hints", () => expect(chartHints(base, typeOf)).toEqual([]));
  it("a pie needs exactly one series; others 1..4", () => {
    expect(chartHints({ ...base, chart: { type: "pie", category: "account", series: ["debit", "credit"] } }, typeOf).map((h) => h.code)).toContain("pie_needs_one_series");
    expect(chartHints({ ...base, chart: { type: "bar", category: "account", series: [] } }, typeOf).map((h) => h.code)).toContain("series_count");
    expect(chartHints({ ...base, chart: { type: "bar", category: "account", series: ["debit", "credit", "debit", "credit", "debit"] } }, typeOf).map((h) => h.code)).toContain("series_count");
    expect(chartHints({ ...base, chart: { type: "pie", category: "account", series: ["debit"] } }, typeOf)).toEqual([]);
  });
  it("grouped: category must equal groupBy[0] and every series needs subtotal", () => {
    const d: ReportDesignInput = { ...base, groupBy: ["account"], chart: { type: "bar", category: "credit", series: ["debit", "credit"] } };
    const hints = chartHints(d, typeOf);
    expect(hints).toContainEqual({ code: "grouped_category_must_be_first_group", expected: "account" });
    expect(hints).toContainEqual({ code: "grouped_series_needs_subtotal", columns: ["credit"] });
    expect(chartHints({ ...base, groupBy: ["account"], chart: { type: "bar", category: "account", series: ["debit"] } }, typeOf)).toEqual([]);
  });
  it("series must be numeric output columns; an unknown column counts as not numeric", () => {
    expect(chartHints({ ...base, chart: { type: "bar", category: "account", series: ["account", "ghost", "pct"] } }, typeOf)).toContainEqual({ code: "series_not_numeric", columns: ["account", "ghost"] });
  });
});

describe("request builders", () => {
  it("buildSaveBody drops empty optional parts, keeps every value untouched and does not alias the input", () => {
    const d: ReportDesignInput = { ...base, filters: {}, formulas: [], groupBy: [], sort: [] };
    const b = buildSaveBody(d);
    expect(Object.keys(b).sort()).toEqual(["baseDefinitionId", "columns", "nameAr", "nameEn", "schemaVersion"]);
    const full = buildSaveBody({ ...base, filters: { from: "2026-01-01", flag: false }, formulas: [{ name: "f", titleAr: "ا", titleEn: "F", expression: "debit - credit" }], groupBy: ["account"], sort: [{ key: "debit", descending: true }], chart: { type: "bar", category: "account", series: ["debit"] } });
    expect(full.filters).toEqual({ from: "2026-01-01", flag: false });
    expect(full.formulas![0]!.expression).toBe("debit - credit");
    expect(full.sort).toEqual([{ key: "debit", descending: true }]);
    full.columns[0]!.key = "changed";
    expect(base.columns[0]!.key).toBe("account");
  });
  it("buildRunInput is undefined when nothing is overridden", () => {
    expect(buildRunInput(undefined, undefined)).toBeUndefined();
    expect(buildRunInput(undefined, {})).toBeUndefined();
    expect(buildRunInput(3, undefined)).toEqual({ version: 3 });
    expect(buildRunInput(undefined, { a: "1" })).toEqual({ filters: { a: "1" } });
  });
});

describe("run result rows and cells", () => {
  it("classifies row kinds; an unknown kind is unknown, a bad level is 0", () => {
    expect(classifyRow({ kind: "subtotal", level: 2, cells: [] })).toMatchObject({ kind: "subtotal", level: 2 });
    expect(classifyRow({ kind: "total", level: 0, cells: [] }).kind).toBe("total");
    expect(classifyRow({ kind: "weird", level: -1, cells: [] })).toMatchObject({ kind: "unknown", level: 0 });
    expect(classifyRow({ kind: "detail", level: 1.5, cells: [] }).level).toBe(0);
  });
  it("cellView keeps strings exactly (amounts), booleans, null and labels by locale with fallback", () => {
    expect(cellView("0.1", "en")).toEqual({ kind: "text", text: "0.1" });
    expect(cellView("0.123456", "ar")).toEqual({ kind: "text", text: "0.123456" });
    expect(cellView("", "en")).toEqual({ kind: "text", text: "" });
    expect(cellView(null, "en")).toEqual({ kind: "absent" });
    expect(cellView(false, "en")).toEqual({ kind: "boolean", value: false });
    expect(cellView({ ar: "أ", en: "a" }, "ar")).toEqual({ kind: "text", text: "أ" });
    expect(cellView({ ar: "", en: "a" }, "ar")).toEqual({ kind: "text", text: "a" });
    expect(cellView({ ar: "", en: "" }, "en")).toEqual({ kind: "absent" });
  });
});
