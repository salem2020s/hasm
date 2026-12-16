/**
 * LW-V4 (P-M4-1) typed route builders for the 22 mapped report and read route groups R1-R22 of docs/strategy/v4/V4-ENDPOINT-READINESS-2026-12-15.md
 * plus the aggregation trial balance (docs/api-contracts/aggregation.md). Each entry lists the query keys its contract documents; any other key is
 * refused BEFORE a request is built (the server would answer 400 anyway; a client-side refusal keeps a typo from ever reaching it). Nothing here
 * decides authorization, computes money or picks a default the server owns: absent values are simply not sent.
 *
 * `file`: "none" = JSON only (a `format` key is refused); "optional" = JSON without `format`, a file with `format=csv|xlsx|pdf`; "required" = file-only
 * route, `format` must be present (the server answers 400 `format_required` otherwise). `columns`/`lang` are export options: they are accepted only
 * together with a file format. A mapped route is not proof of readiness: see the readiness table for the 403/501 answers.
 */
export type FileMode = "none" | "optional" | "required";
export type ExportFormat = "csv" | "xlsx" | "pdf";
export const EXPORT_FORMATS: readonly ExportFormat[] = ["csv", "xlsx", "pdf"];

export interface LwRouteDef {
  /** Readiness group (R1..R22) or AGG for the aggregation route. */
  readonly group: string;
  /** Path template; `{name}` segments are filled from `path` parameters (URI-encoded). */
  readonly path: string;
  /** Contract query keys, without `format`, `columns`, `lang` (governed by `file`). */
  readonly query: readonly string[];
  /** Keys that may repeat (one key per value). */
  readonly repeatable?: readonly string[];
  /** Keys the contract marks required (checked here so an incomplete request is never sent). */
  readonly required?: readonly string[];
  readonly file: FileMode;
  /** Fixed query values the route always carries (for example `source=cheque_due`); the caller cannot override them. */
  readonly fixed?: Readonly<Record<string, string>>;
}

const C = "/api/v1/company";
const PAGE = ["offset", "limit"] as const;

export const LW_ROUTES = {
  // R1, R2 receivables-statement.md, lw-open-items-export.md
  receivablesStatement: { group: "R1", path: `${C}/receivables/statement`, query: ["kind", "partyId", "currency", "from", "to"], required: ["kind", "partyId", "currency", "from", "to"], file: "optional" },
  receivablesAgeingExport: { group: "R2", path: `${C}/receivables/ageing/export`, query: ["kind", "asOf", "buckets", "partyId", "branchId"], required: ["kind"], file: "required" },
  receivablesOpenItemsExport: { group: "R2", path: `${C}/receivables/open-items/export`, query: ["kind", "asOf", "partyId", "branchId"], required: ["kind"], file: "required" },
  // R3 document-movement-report.md
  documentMovement: { group: "R3", path: `${C}/document-reports/movement`, query: ["family", "docType", "partyId", "itemId", "itemGroupId", "warehouseId", "branchId", "from", "to", "groupBy", "view", ...PAGE], repeatable: ["warehouseId"], required: ["family", "from", "to"], file: "optional" },
  // R4 daily-transaction-report.md
  dailyTransactions: { group: "R4", path: `${C}/document-reports/daily-transactions`, query: ["from", "to", "partyId", "representativeId", "warehouseId", "branchId", "docType", "status", ...PAGE], repeatable: ["warehouseId"], required: ["from", "to"], file: "optional" },
  // R5 document-flow.md
  documentFlow: { group: "R5", path: `${C}/commercial-documents/{id}/flow`, query: ["depth"], file: "none" },
  // R6 commercial-reconciliation.md
  commercialReconciliation: { group: "R6", path: `${C}/commercial-reconciliation`, query: ["asOf"], file: "none" },
  // R7 inter-branch-clearing-balance.md
  interBranchClearing: { group: "R7", path: `${C}/inter-branch/clearing-balance`, query: ["from", "to", "accountIds"], repeatable: ["accountIds"], required: ["from", "to", "accountIds"], file: "none" },
  // R8 numbering-register.md
  numberingRegister: { group: "R8", path: `${C}/numbering-register`, query: ["docType", "branchId", "fiscalYearId", "state", ...PAGE], file: "optional" },
  numberingSummary: { group: "R8", path: `${C}/numbering-register/summary`, query: ["docType", "branchId", "fiscalYearId"], file: "optional" },
  // R9, R10 operational-reports.md
  branchSummary: { group: "R9", path: `${C}/reports/branch-summary`, query: ["from", "to", "branchId", "excludeClosing"], required: ["from", "to"], file: "optional" },
  costCenterSummary: { group: "R9", path: `${C}/reports/cost-center-summary`, query: ["from", "to", "branchId", "costCenterId", "excludeClosing"], required: ["from", "to"], file: "optional" },
  taxReport: { group: "R10", path: `${C}/reports/tax-report`, query: ["from", "to", "branchId", "docType"], required: ["from", "to"], file: "optional" },
  // R11 tracking-reports.md
  trackingBalances: { group: "R11", path: `${C}/stock-tracking/reports/balances`, query: ["itemId", "warehouseId", "kind", "state", "asOf", "skip", "take"], file: "optional" },
  trackingExpiryRegister: { group: "R11", path: `${C}/stock-tracking/reports/expiry-register`, query: ["itemId", "warehouseId", "kind", "state", "asOf", "skip", "take"], file: "optional" },
  trackingTrace: { group: "R11", path: `${C}/stock-tracking/reports/trace`, query: ["kind", "itemId", "lotCode", "serial", "skip", "take"], required: ["kind", "itemId"], file: "optional" },
  // R12 stock-valuation-export.md
  stockValuation: { group: "R12", path: `${C}/stock-balances/valuation`, query: ["asOf", "itemId", "groupId", "warehouseId", "search", "includeZero"], file: "required" },
  // R13 cheque-report.md
  chequeReport: { group: "R13", path: `${C}/cheques/report`, query: ["state", "direction", "branchId", "partyId", "dueFrom", "dueTo", "openOnly"], file: "required" },
  // R14 bank-reconciliation-report.md
  bankReconciliationReport: { group: "R14", path: `${C}/bank-reconciliation/accounts/{bankAccountId}/report`, query: ["sessionId"], file: "optional" },
  // R15 allocation-read.md (read only; write routes stay closed, D-214)
  documentAllocations: { group: "R15", path: `${C}/receivables/documents/{documentId}/allocations`, query: [], file: "none" },
  allocationSuggestion: { group: "R15", path: `${C}/receivables/allocation-suggestion`, query: ["sourceKind", "sourceId", "sourceOpenAmount", "partyId", "currency"], required: ["sourceKind", "sourceId", "sourceOpenAmount"], file: "none" },
  allocationRecord: { group: "R15", path: `${C}/receivables/allocations/{id}`, query: [], file: "none" },
  // R16 bank-reconciliation.md (reads only)
  reconUnmatchedLines: { group: "R16", path: `${C}/bank-reconciliation/accounts/{bankAccountId}/statement-lines/unmatched`, query: [...PAGE], file: "none" },
  reconDifference: { group: "R16", path: `${C}/bank-reconciliation/accounts/{bankAccountId}/difference`, query: [], file: "none" },
  reconSuggestions: { group: "R16", path: `${C}/bank-reconciliation/accounts/{bankAccountId}/suggestions`, query: ["dateWindowDays", "maxGroupSize", "allowPartial"], file: "none" },
  reconFlags: { group: "R16", path: `${C}/bank-reconciliation/flags`, query: ["bankAccountId", "onlyOpen"], file: "none" },
  reconSession: { group: "R16", path: `${C}/bank-reconciliation/sessions/{sessionId}`, query: [], file: "none" },
  // R17 recurring-documents.md (reads; retry stays 501 and is not a read)
  recurringRuns: { group: "R17", path: `${C}/recurring/templates/{templateId}/runs`, query: ["status", ...PAGE], file: "none" },
  recurringRun: { group: "R17", path: `${C}/recurring/runs/{runId}`, query: [], file: "none" },
  // R18, R19 print-templates.md
  printTemplates: { group: "R18", path: `${C}/print/templates`, query: ["documentType"], file: "none" },
  printTemplate: { group: "R18", path: `${C}/print/templates/{id}`, query: [], file: "none" },
  printStandardTemplates: { group: "R19", path: `${C}/print/standard-templates`, query: [], file: "none" },
  printStandardTemplate: { group: "R19", path: `${C}/print/standard-templates/{documentType}/{paper}/{language}`, query: [], file: "none" },
  // R20 report-designer.md
  reportDesigns: { group: "R20", path: `${C}/report-designer/designs`, query: [], file: "none" },
  // R21 notification-center.md (the cheque-due source only)
  chequeDueAlerts: { group: "R21", path: `${C}/inbox/alerts`, query: [...PAGE], fixed: { source: "cheque_due" }, file: "none" },
  // R22 cheques-receivables-read.md
  receivablesOpenItems: { group: "R22", path: `${C}/receivables/open-items`, query: ["kind", "partyId", "branchId", ...PAGE], required: ["kind"], file: "none" },
  receivablesAgeing: { group: "R22", path: `${C}/receivables/ageing`, query: ["kind", "asOf", "buckets", "partyId", "branchId"], required: ["kind"], file: "none" },
  cheques: { group: "R22", path: `${C}/cheques`, query: ["state", "direction", "branchId", "partyId", "dueFrom", "dueTo", "openOnly", ...PAGE], file: "none" },
  chequesDueSoon: { group: "R22", path: `${C}/cheques/due-soon`, query: ["asOf", "days", "branchId", "direction", ...PAGE], file: "none" },
  cheque: { group: "R22", path: `${C}/cheques/{id}`, query: [], file: "none" },
  // aggregation.md: NOT a company route (no company parameter exists; the server resolves the companies). Export is GATED on the server: `format`/`columns`/`lang` answer
  // 501 aggregation_export_not_enabled before any company is read (AggregationEndpoints.cs ExportNotEnabledCode); the route is modelled as export-capable so that the real 501 reaches the screen.
  aggregationTrialBalance: { group: "AGG", path: "/api/v1/aggregation/trial-balance", query: ["from", "to"], required: ["from", "to"], file: "optional" },
} as const satisfies Record<string, LwRouteDef>;

export type LwRouteId = keyof typeof LW_ROUTES;
export const LW_ROUTE_GROUPS: readonly string[] = [...new Set(Object.values(LW_ROUTES).map((r: LwRouteDef) => r.group))];

export type QueryValue = string | number | boolean | readonly string[] | null | undefined;
export interface BuildInput {
  path?: Readonly<Record<string, string>>;
  query?: Readonly<Record<string, QueryValue>>;
  /** A file export: csv, xlsx or pdf (refused on JSON-only routes; mandatory on file-only routes). */
  format?: ExportFormat;
  columns?: readonly string[];
  lang?: "ar" | "en";
}

export type RouteBuildReason = "unknown_route" | "unknown_query_key" | "repeated_query_key" | "missing_required" | "missing_path_parameter" | "format_required" | "format_not_allowed" | "export_option_without_format" | "reserved_query_key";

/** A request that the contract would refuse, caught before it is built. Not a server answer: `reason` is a client-side programming signal only. */
export class RouteBuildError extends Error {
  readonly reason: RouteBuildReason;
  readonly key: string | undefined;
  constructor(reason: RouteBuildReason, key?: string) {
    super(key ? `${reason}: ${key}` : reason);
    this.name = "RouteBuildError";
    this.reason = reason;
    this.key = key;
  }
}

const isEmpty = (v: QueryValue): boolean => v === undefined || v === null || v === "" || (Array.isArray(v) && v.length === 0);

/** Builds `path?query` for a route of the table. Empty values are omitted (the server applies its own documented default). */
export function buildLwPath(id: LwRouteId, input: BuildInput = {}): string {
  const def: LwRouteDef | undefined = (LW_ROUTES as Record<string, LwRouteDef>)[id];
  if (!def) throw new RouteBuildError("unknown_route", String(id));
  let path = def.path;
  for (const name of placeholders(def.path)) {
    const value = input.path?.[name];
    if (value === undefined || value === "") throw new RouteBuildError("missing_path_parameter", name);
    path = path.replace(`{${name}}`, encodeURIComponent(value));
  }
  const params = new URLSearchParams();
  for (const [k, v] of Object.entries(def.fixed ?? {})) params.append(k, v);
  const query = input.query ?? {};
  for (const [key, value] of Object.entries(query)) {
    if (key === "format" || key === "columns" || key === "lang" || (def.fixed && key in def.fixed)) throw new RouteBuildError("reserved_query_key", key);
    if (!def.query.includes(key)) throw new RouteBuildError("unknown_query_key", key);
    if (isEmpty(value)) continue;
    if (Array.isArray(value)) {
      if (!def.repeatable?.includes(key) && value.length > 1) throw new RouteBuildError("repeated_query_key", key);
      for (const part of value) if (part !== "") params.append(key, part);
    } else params.append(key, String(value));
  }
  for (const key of def.required ?? []) if (isEmpty(query[key])) throw new RouteBuildError("missing_required", key);
  if (input.format === undefined) {
    if (def.file === "required") throw new RouteBuildError("format_required");
    if (input.columns !== undefined || input.lang !== undefined) throw new RouteBuildError("export_option_without_format");
  } else {
    if (def.file === "none") throw new RouteBuildError("format_not_allowed");
    if (!EXPORT_FORMATS.includes(input.format)) throw new RouteBuildError("format_not_allowed", input.format);
    params.set("format", input.format);
    if (input.columns && input.columns.length > 0) params.set("columns", input.columns.join(","));
    if (input.lang) params.set("lang", input.lang);
  }
  const q = params.toString();
  return q ? `${path}?${q}` : path;
}

function placeholders(template: string): string[] {
  return [...template.matchAll(/\{([A-Za-z]+)\}/g)].map((m) => m[1]!);
}

export interface MatchedLwPath { id: LwRouteId; def: LwRouteDef; format: string | null }

/**
 * Checks an already built path (for example one the Lw16 kit's `buildQuery` produced) against the table: the route must be known, every query key must be
 * documented for it, a single-valued key may not repeat, a fixed value may not change, `format` must suit the route. Returns null when the path is not allowed.
 * Path segments that fill a placeholder must be one non-empty segment without dot segments.
 */
export function matchLwPath(full: string): MatchedLwPath | null {
  if (/[\s\\#]/.test(full)) return null;
  const q = full.indexOf("?");
  if (q !== -1 && full.indexOf("?", q + 1) !== -1) return null;   // a second "?" would hide keys from the check below
  const rawPath = q === -1 ? full : full.slice(0, q);
  const rawQuery = q === -1 ? "" : full.slice(q + 1);
  const segments = rawPath.split("/");
  if (segments.some((s) => s === "." || s === ".." || /^%2e(%2e)?$/i.test(s))) return null;
  for (const [id, def] of Object.entries(LW_ROUTES) as [LwRouteId, LwRouteDef][]) {
    const tpl = def.path.split("/");
    if (tpl.length !== segments.length) continue;
    if (!tpl.every((t, i) => (/^\{[A-Za-z]+\}$/.test(t) ? segments[i] !== "" : t === segments[i]))) continue;
    const params = new URLSearchParams(rawQuery);
    const seen = new Map<string, number>();
    for (const key of params.keys()) seen.set(key, (seen.get(key) ?? 0) + 1);
    let format: string | null = null;
    let ok = true;
    for (const [key, count] of seen) {
      if (def.fixed && key in def.fixed) { if (count !== 1 || params.get(key) !== def.fixed[key]) ok = false; continue; }
      if (key === "format") { format = params.get("format"); if (count !== 1) ok = false; continue; }
      if (key === "columns" || key === "lang") { if (count !== 1) ok = false; continue; }
      if (!def.query.includes(key)) { ok = false; continue; }
      if (count > 1 && !def.repeatable?.includes(key)) ok = false;
    }
    if (def.fixed) for (const key of Object.keys(def.fixed)) if (!seen.has(key)) ok = false;
    if (!ok) return null;
    if (format !== null && format !== "json" && !EXPORT_FORMATS.includes(format as ExportFormat)) return null;
    if (def.file === "none" && format !== null) return null;
    if (def.file === "required" && (format === null || format === "json")) return { id, def, format };   // let the server answer 400 format_required: it is the contract's answer
    return { id, def, format };
  }
  return null;
}
