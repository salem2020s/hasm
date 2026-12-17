import type { DesignDefinitionColumn, DesignLimits, DesignRunRow, ReportCell, ReportDesignChart, ReportDesignInput, RunInput } from "./reportDesigns";

/**
 * C6 WP-C6-2 (docs/evidence/design/CLEARANCE-C6-*.md section 11): pure helpers of the report designer workbench. NO formula parsing or evaluation, no type rule beyond the
 * eligibility TABLES stated in the contract, no money arithmetic; the server (`save`, `run`) is the only authority and every refusal is the server's. All functions are pure and
 * immutable. The numbers are the contract's defaults, replaced by the served `limits` when the caller passes them.
 */
export const DEFAULT_DESIGN_LIMITS = { maxColumns: 40, maxFormulas: 10, maxGroupBy: 3, maxSort: 4, maxSeries: 4, maxFormulaLength: 500, maxBodyBytes: 65_536 } as const;
export interface EffectiveLimits { maxColumns: number; maxFormulas: number; maxGroupBy: number; maxSort: number; maxSeries: number; maxFormulaLength: number; maxBodyBytes: number }
/** The served limits where present, the contract defaults otherwise (sort 4 and series 4 are not served). */
export function effectiveLimits(served?: Partial<DesignLimits>): EffectiveLimits {
  const pick = (v: unknown, d: number): number => (typeof v === "number" && Number.isSafeInteger(v) && v > 0 ? v : d);
  return {
    maxColumns: pick(served?.maxColumns, DEFAULT_DESIGN_LIMITS.maxColumns), maxFormulas: pick(served?.maxFormulas, DEFAULT_DESIGN_LIMITS.maxFormulas),
    maxGroupBy: pick(served?.maxGroupBy, DEFAULT_DESIGN_LIMITS.maxGroupBy), maxSort: DEFAULT_DESIGN_LIMITS.maxSort, maxSeries: DEFAULT_DESIGN_LIMITS.maxSeries,
    maxFormulaLength: pick(served?.maxFormulaLength, DEFAULT_DESIGN_LIMITS.maxFormulaLength), maxBodyBytes: pick(served?.maxBodyBytes, DEFAULT_DESIGN_LIMITS.maxBodyBytes),
  };
}

export interface LimitCounter { readonly used: number; readonly max: number; readonly remaining: number; /** True when one more item may still be added. */ readonly canAdd: boolean }
const counter = (used: number, max: number): LimitCounter => ({ used, max, remaining: Math.max(0, max - used), canAdd: used < max });
export interface DesignCounters { columns: LimitCounter; formulas: LimitCounter; groupBy: LimitCounter; sort: LimitCounter; series: LimitCounter }

/** Counts against the limits. Columns count every output column (base columns and formula names alike), as the server's maximum of 40 does. */
export function designCounters(d: Pick<ReportDesignInput, "columns" | "formulas" | "groupBy" | "sort" | "chart">, limits: EffectiveLimits = effectiveLimits()): DesignCounters {
  return {
    columns: counter(d.columns.length, limits.maxColumns), formulas: counter(d.formulas?.length ?? 0, limits.maxFormulas), groupBy: counter(d.groupBy?.length ?? 0, limits.maxGroupBy),
    sort: counter(d.sort?.length ?? 0, limits.maxSort), series: counter(d.chart?.series.length ?? 0, limits.maxSeries),
  };
}

// ---- eligibility by column type (contract "Concepts"); an unknown type is NOT eligible for anything (fail closed) -------------------------------------------------
const SUBTOTAL_TYPES = new Set(["money", "integer", "exact"]);
const GROUP_TYPES = new Set(["text", "code", "date", "boolean", "integer"]);
const NUMERIC_TYPES = new Set(["money", "integer", "percent", "rate", "exact"]);
/** The server serves column types in lower case; the contract names them capitalised. Both spellings are accepted. */
const norm = (type: string): string => (typeof type === "string" ? type.toLowerCase() : "");
/** `subtotal` is offered only for Money, Integer and Exact columns. */
export const canSubtotal = (type: string): boolean => SUBTOTAL_TYPES.has(norm(type));
/** `groupBy` is offered only for Text, Code, Date, Boolean and Integer columns. */
export const canGroupBy = (type: string): boolean => GROUP_TYPES.has(norm(type));
/** Formula operands and chart series are numeric columns: Money, Integer, Percent, Rate, Exact. */
export const isNumericType = (type: string): boolean => NUMERIC_TYPES.has(norm(type));

/** Base columns offered for grouping, in the served order. */
export const groupableColumns = (cols: readonly DesignDefinitionColumn[]): DesignDefinitionColumn[] => cols.filter((c) => canGroupBy(c.type));
export const subtotalColumns = (cols: readonly DesignDefinitionColumn[]): DesignDefinitionColumn[] => cols.filter((c) => canSubtotal(c.type));

// ---- chart rules shown as HINTS (the server decides; these never block a save) -----------------------------------------------------------------------------------
export type ChartHint =
  | { readonly code: "pie_needs_one_series" }
  | { readonly code: "series_count"; readonly max: number }
  | { readonly code: "grouped_category_must_be_first_group"; readonly expected: string | undefined }
  | { readonly code: "grouped_series_needs_subtotal"; readonly columns: readonly string[] }
  | { readonly code: "series_not_numeric"; readonly columns: readonly string[] };

/** Hints from the contract's chart rules. `typeOf(key)` is the column type of an output column (base type or formula result type), undefined when unknown. */
export function chartHints(d: Pick<ReportDesignInput, "columns" | "groupBy" | "chart">, typeOf: (key: string) => string | undefined, limits: EffectiveLimits = effectiveLimits()): ChartHint[] {
  const c: ReportDesignChart | undefined = d.chart;
  if (c === undefined) return [];
  const out: ChartHint[] = [];
  if (c.type === "pie" && c.series.length !== 1) out.push({ code: "pie_needs_one_series" });
  if (c.type !== "pie" && (c.series.length < 1 || c.series.length > limits.maxSeries)) out.push({ code: "series_count", max: limits.maxSeries });
  const grouped = (d.groupBy?.length ?? 0) > 0;
  if (grouped) {
    if (c.category !== d.groupBy![0]) out.push({ code: "grouped_category_must_be_first_group", expected: d.groupBy![0] });
    const noSub = c.series.filter((s) => d.columns.find((col) => col.key === s)?.subtotal !== true);
    if (noSub.length > 0) out.push({ code: "grouped_series_needs_subtotal", columns: noSub });
  }
  const nonNumeric = c.series.filter((s) => { const t = typeOf(s); return t === undefined || !isNumericType(t); });
  if (nonNumeric.length > 0) out.push({ code: "series_not_numeric", columns: nonNumeric });
  return out;
}

// ---- request builders ------------------------------------------------------------------------------------------------------------------------------------------
/** The SAVE body: the design with empty optional parts dropped (`filters`, `formulas`, `groupBy`, `sort`, `chart`), never altering a value. */
export function buildSaveBody(d: ReportDesignInput): ReportDesignInput {
  const out: ReportDesignInput = { schemaVersion: 1, baseDefinitionId: d.baseDefinitionId, nameAr: d.nameAr, nameEn: d.nameEn, columns: d.columns.map((c) => ({ ...c })) };
  if (d.filters !== undefined && Object.keys(d.filters).length > 0) out.filters = { ...d.filters };
  if (d.formulas !== undefined && d.formulas.length > 0) out.formulas = d.formulas.map((f) => ({ ...f }));
  if (d.groupBy !== undefined && d.groupBy.length > 0) out.groupBy = [...d.groupBy];
  if (d.sort !== undefined && d.sort.length > 0) out.sort = d.sort.map((s) => ({ ...s }));
  if (d.chart !== undefined) out.chart = { ...d.chart, series: [...d.chart.series] };
  return out;
}
/** The RUN body: undefined (no body) when nothing is overridden, else only the given parts. Empty filters are dropped. */
export function buildRunInput(version: number | undefined, filters: Record<string, string | boolean> | undefined): RunInput | undefined {
  const r: RunInput = {};
  if (version !== undefined) r.version = version;
  if (filters !== undefined && Object.keys(filters).length > 0) r.filters = { ...filters };
  return Object.keys(r).length === 0 ? undefined : r;
}

// ---- run result rows --------------------------------------------------------------------------------------------------------------------------------------------
export type RowKind = "detail" | "subtotal" | "total" | "unknown";
export interface ClassifiedRow { readonly kind: RowKind; /** Group level (0 when absent or invalid); the screen indents by it. */ readonly level: number; readonly cells: readonly ReportCell[] }
export const classifyRow = (row: DesignRunRow): ClassifiedRow => ({
  kind: row.kind === "detail" || row.kind === "subtotal" || row.kind === "total" ? row.kind : "unknown",
  level: Number.isSafeInteger(row.level) && row.level >= 0 ? row.level : 0,
  cells: row.cells,
});

export type CellView = { readonly kind: "text"; readonly text: string } | { readonly kind: "boolean"; readonly value: boolean } | { readonly kind: "absent" };
/** A served cell as the screen needs it: strings untouched (amounts are never converted), booleans kept, `{ar,en}` labels selected by locale with fallback, null is absent. */
export function cellView(cell: ReportCell, locale: "ar" | "en"): CellView {
  if (cell === null || cell === undefined) return { kind: "absent" };
  if (typeof cell === "string") return { kind: "text", text: cell };
  if (typeof cell === "boolean") return { kind: "boolean", value: cell };
  const primary = cell[locale], other = cell[locale === "ar" ? "en" : "ar"];
  const text = typeof primary === "string" && primary !== "" ? primary : typeof other === "string" ? other : "";
  return text === "" ? { kind: "absent" } : { kind: "text", text };
}
