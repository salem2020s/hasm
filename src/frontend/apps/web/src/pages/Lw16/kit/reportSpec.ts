import { ApiError } from "@hasm/api-client";
import type { ReactNode } from "react";

/** The transport a report screen reads through. Cloud wires it to the authenticated api-client (see CLOUD-REQUESTS.md); tests inject a fake. Errors must be `ApiError` instances. */
export interface ReportTransport {
  getJson<T>(path: string): Promise<T>;
  download?(path: string): Promise<Blob>;
  /**
   * Injected, scoped lookup for entity filters (`FilterDef.entity`). Cloud wires it to authorized, bounded search routes; none is invented here.
   * Absent: entity filters show "unavailable" and cannot be chosen (no raw-id input is offered). A 403 `ApiError` means refused.
   */
  lookup?: EntityLookup;
  /** Identity of the company/branch/user scope the lookup answers for. When it changes, chosen entity values and their labels are discarded. */
  lookupScope?: string;
}

export interface EntityOption { id: string; label: string }
/** Client-side guards for entity filters (no new contract): at most this many lookup options are rendered (the documented lookup default `limit` is 50, e.g. cash-accounts/gl-candidates), and at most this many ids may be selected in one repeatable filter, so the list, the URL and the request stay bounded. Cloud may tighten or replace these with a server contract. */
export const MAX_ENTITY_OPTIONS = 50;
export const MAX_ENTITY_SELECTED = 50;

export interface EntityLookup {
  /** One bounded page of authorized options for an entity kind and a (possibly empty) search text. The page size is the provider's; the screen never asks for "all". */
  search(entity: string, text: string): Promise<{ items: readonly EntityOption[] }>;
}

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
  /** The value is an entity id chosen through the injected lookup (kind of record, e.g. "party"). The id stays the wire value; it is never typed or displayed. Free-text filters leave this unset. */
  entity?: string;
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
  if (error.status === 403) return { kind: "forbidden", code: error.code };
  if (error.status === 501) return { kind: "gated", code: error.code };
  if (EXPORT_CODES.has(error.code)) return { kind: "export", code: error.code };
  const fields = error.details.fields;
  if (error.status === 400 && fields && fields.length > 0) return { kind: "validation", fields: Object.fromEntries(fields.map((f) => [f.field, f.code])) };
  return { kind: "other", code: error.code };
}
