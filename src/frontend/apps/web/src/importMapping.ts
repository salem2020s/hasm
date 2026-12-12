import type { ImportFieldDef } from "@hasm/api-client";

/** R5-B7 mapping aids: pure helpers, presentation only. They never change what is saved (`toMapping` in Imports.tsx is untouched). */

/** Longest sample cell shown; the full value stays on the server. */
export const SAMPLE_CELL_MAX = 40;
/** Rows fetched for the opt-in sample. */
export const SAMPLE_ROWS = 3;

/** Field keys that share one source column, per column index (only columns used by two or more fields). */
export function duplicateColumns(cols: Record<string, string>, fields: ImportFieldDef[]): Map<string, string[]> {
  const byCol = new Map<string, string[]>();
  for (const f of fields) {
    const c = cols[f.key] ?? "";
    if (c === "") continue;
    byCol.set(c, [...(byCol.get(c) ?? []), f.key]);
  }
  for (const [c, keys] of [...byCol]) if (keys.length < 2) byCol.delete(c);
  return byCol;
}

/** Required fields that have neither a source column nor a default value. */
export function unmappedRequired(cols: Record<string, string>, defaults: Record<string, string>, fields: ImportFieldDef[]): string[] {
  return fields.filter((f) => f.required && (cols[f.key] ?? "") === "" && (defaults[f.key] ?? "").trim() === "").map((f) => f.key);
}

export function sampleText(value: string): string {
  return value.length > SAMPLE_CELL_MAX ? `${value.slice(0, SAMPLE_CELL_MAX)}…` : value;
}

/** Sample values of one source column: non-empty cells, truncated, as plain text (the caller renders them as text, never as markup or a formula). */
export function sampleCells(rows: { cells: (string | null)[] }[], column: string): string[] {
  if (column === "") return [];
  const i = Number(column);
  const out: string[] = [];
  for (const r of rows) {
    const v = r.cells[i];
    if (v === null || v === undefined || v.trim() === "") continue;
    out.push(sampleText(v));
  }
  return out;
}
