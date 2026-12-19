import { ApiError } from "@hasm/api-client";
import type { ReactNode } from "react";

/** The transport a report screen reads through. Cloud wires it to the authenticated api-client (see CLOUD-REQUESTS.md); tests inject a fake. Errors must be `ApiError` instances. */
export interface ReportTransport {
  getJson<T>(path: string): Promise<T>;
  download?(path: string): Promise<Blob>;
}

export type EntityKind = "party" | "branch" | "warehouse" | "item" | "costCenter";
export type FilterKind = "text" | "date" | "select" | "checkbox" | "number";

export interface FilterDef {
  key: string;
  labelKey: string;
  kind: FilterKind;
  /** Query parameter name when it differs from `key`. */
  param?: string;
  options?: readonly string[];
  optionKeyPrefix?: string;
  required?: boolean;
  maxLength?: number;
  /** The value replaces `{key}` in the route path instead of being a query parameter. */
  inPath?: boolean;
  /** Comma-separated input becomes one repeated query key per value (for example several warehouses). */
  repeatable?: boolean;
  defaultValue?: string;
  /** QA-L34-M5: a text filter that holds a record id is offered as a searchable picker when the host supplies lookups (`EntityLookupProvider`); without lookups it stays a plain id field. */
  entity?: EntityKind;
}

export type FilterValues = Record<string, string>;

export interface CellContext { t: (key: string, params?: Record<string, string | number>) => string; locale: string }

export interface ColumnDef<Row> { key: string; headerKey: string; numeric?: boolean; cell(row: Row, ctx: CellContext): ReactNode }

export interface SummaryItem { labelKey: string; value: string }

export interface ExtraTable { titleKey: string; columns: { key: string; headerKey: string; numeric?: boolean }[]; rows: ReactNode[][] }

export interface ReportSpec<Resp, Row> {
  id: string;
  titleKey: string;
  descriptionKey?: string;
  /** A fixed note shown above the filters (for example a documented limitation). */
  preludeKey?: string;
  /** Route path; `{name}` placeholders are filled from filters flagged `inPath`. */
  path: string;
  filters: readonly FilterDef[];
  /** Display-only permission probe (the server decides). */
  permission?: string;
  /** The route delivers a FILE only (no screen JSON): the screen offers the filters and the export buttons, nothing is read. */
  exportOnly?: boolean;
  /** False: nothing is requested until the user presses Run (also the case whenever a required filter is empty). */
  autoRun?: boolean;
  paging?: { offsetParam: "offset" | "skip"; limitParam: "limit" | "take" };
  columns: readonly ColumnDef<Row>[];
  rowsOf(resp: Resp): readonly Row[];
  totalOf?(resp: Resp): number;
  rowKey(row: Row, index: number): string;
  summaryOf?(resp: Resp): SummaryItem[];
  /** Message keys of notices that belong to the answer (an incomplete report, a truncated list). */
  noticesOf?(resp: Resp): string[];
  extraTablesOf?(resp: Resp, ctx: CellContext): ExtraTable[];
  exports?: { path?: string; formats: readonly ("csv" | "xlsx" | "pdf")[] };
}

export const emptyValues = (filters: readonly FilterDef[]): FilterValues => Object.fromEntries(filters.map((f) => [f.key, f.defaultValue ?? ""]));

export const missingRequired = (filters: readonly FilterDef[], values: FilterValues): string[] => filters.filter((f) => f.required && !(values[f.key] ?? "").trim()).map((f) => f.key);

/** True for a real calendar date in the ISO form `yyyy-MM-dd` (no time zone maths; leap years honoured). */
export function isIsoDate(text: string): boolean {
  const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(text);
  if (!m) return false;
  const y = Number(m[1]), mo = Number(m[2]), d = Number(m[3]);
  if (y < 1 || mo < 1 || mo > 12 || d < 1) return false;
  const days = [31, (y % 4 === 0 && y % 100 !== 0) || y % 400 === 0 ? 29 : 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31][mo - 1]!;
  return d <= days;
}

/** QA-025 for screens with one from/to pair: catalogue keys of the field errors. A malformed or partial non-empty date is "invalid"; the range error needs BOTH to be complete valid dates. */
export function dateRangeErrors(from: string, to: string): { from?: string; to?: string } {
  const out: { from?: string; to?: string } = {};
  const f = from.trim(), t = to.trim();
  if (f && !isIsoDate(f)) out.from = "u19rep.date.invalid";
  if (t && !isIsoDate(t)) out.to = "u19rep.date.invalid";
  if (!out.from && !out.to && f && t && f > t) out.to = "u19rep.date.range";
  return out;
}

const RANGE_PAIRS: readonly (readonly [string, string])[] = [["from", "to"], ["dueFrom", "dueTo"], ["fromDate", "toDate"]];

/** QA-025: client-side date checks (format, then start <= end for the known range pairs). Returns filter key -> catalogue key. The server stays the validator; this only stops an obviously wrong request and keeps the user's input. */
export function invalidDates(filters: readonly FilterDef[], values: FilterValues): Record<string, string> {
  const out: Record<string, string> = {};
  for (const f of filters) {
    if (f.kind !== "date") continue;
    const v = (values[f.key] ?? "").trim();
    if (v && !isIsoDate(v)) out[f.key] = "u19rep.date.invalid";
  }
  for (const [a, b] of RANGE_PAIRS) {
    const fa = filters.find((f) => f.key === a && f.kind === "date"), fb = filters.find((f) => f.key === b && f.kind === "date");
    if (!fa || !fb || out[a] || out[b]) continue;
    const va = (values[a] ?? "").trim(), vb = (values[b] ?? "").trim();
    if (va && vb && va > vb) out[b] = "u19rep.date.range";
  }
  return out;
}

/** Builds the request path: placeholders, filters (empty ones omitted, repeatable ones repeated), paging, and for an export the format and language. */
export function buildQuery<Resp, Row>(spec: ReportSpec<Resp, Row>, values: FilterValues, paging?: { offset: number; limit: number }, exp?: { path: string; format: string; lang: string }): string {
  let path = exp?.path ?? spec.path;
  const params = new URLSearchParams();
  for (const f of spec.filters) {
    const raw = (values[f.key] ?? "").trim();
    if (f.inPath) { path = path.replace(`{${f.key}}`, encodeURIComponent(raw)); continue; }
    if (!raw) continue;
    const name = f.param ?? f.key;
    if (f.kind === "checkbox") { if (raw === "true") params.append(name, "true"); continue; }
    if (f.repeatable) { for (const part of raw.split(",").map((p) => p.trim()).filter(Boolean)) params.append(name, part); continue; }
    params.append(name, raw);
  }
  if (paging && spec.paging) { params.set(spec.paging.offsetParam, String(paging.offset)); params.set(spec.paging.limitParam, String(paging.limit)); }
  if (exp) { params.set("format", exp.format); params.set("lang", exp.lang); }
  const q = params.toString();
  return q ? `${path}?${q}` : path;
}

export type Failure =
  | { kind: "forbidden"; code: string }
  | { kind: "gated"; code: string }
  | { kind: "validation"; fields: Record<string, string> }
  | { kind: "export"; code: string }
  | { kind: "other"; code: string };

const EXPORT_CODES = new Set(["export_busy", "export_rate_limited", "export_too_large", "unsupported_format", "invalid_columns", "format_required"]);

export function classify(error: unknown): Failure {
  if (!(error instanceof ApiError)) return { kind: "other", code: "network" };
  // 403 mfa_enrolment_required is NOT a missing permission: the selected company's MFA policy applies and the user has no authenticator (the shared client's onEnrolmentRequired hook opens the prompt); the screen says so.
  if (error.status === 403 && error.code === "mfa_enrolment_required") return { kind: "other", code: error.code };
  if (error.status === 403) return { kind: "forbidden", code: error.code };
  if (error.status === 501) return { kind: "gated", code: error.code };
  if (EXPORT_CODES.has(error.code)) return { kind: "export", code: error.code };
  const fields = error.details.fields;
  if (error.status === 400 && fields && fields.length > 0) return { kind: "validation", fields: Object.fromEntries(fields.map((f) => [f.field, f.code])) };
  return { kind: "other", code: error.code };
}
