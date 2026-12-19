import { OpsBuildError, guid, revision, send, type CallOptions, type OpsRequest, type OpsTransport } from "./transport";

/**
 * C6 WP-C6-1 (docs/evidence/design/CLEARANCE-C6-*.md sections 1A and 11; docs/api-contracts/report-designer.md): typed adapter of the report designer routes under
 * `/api/v1/company/report-designer`: eight JSON routes and ONE request DESCRIPTOR for `/export` (the transport resolves JSON only; executing a file download waits for R-C6-3).
 * Mirror of `printTemplates.ts`: request builders only, no authorization, no formula parsing, no type rule, no money arithmetic. Cells and amounts stay exactly as served (strings,
 * null, booleans or `{ar,en}`), there is no `Number` conversion anywhere. `If-Match` is sent on versions, share and disable. The path prefix is NOT yet in `OPS_ROUTE_PREFIXES`
 * and the `ops` source is not wired: both are HELD requests (the route is a request row), consumers import this file by path.
 */
const BASE = "/api/v1/company/report-designer";
/** Handler limit of a design body (`413 payload_too_large`); the contract states about 74 KB as the server ceiling. */
export const DESIGN_BODY_MAX_BYTES = 70_000;
/** Every other body (share, disable, run, export) is limited to 16 KiB. */
export const OTHER_BODY_MAX_BYTES = 16 * 1024;

export type ReportCell = string | boolean | null | { ar: string; en: string };
export interface ReportDesignColumn { key: string; titleAr?: string; titleEn?: string; subtotal?: boolean }
export interface ReportDesignFormula { name: string; titleAr: string; titleEn: string; expression: string }
export interface ReportDesignSort { key: string; descending?: boolean }
export interface ReportDesignChart { type: "bar" | "line" | "pie"; category: string; series: string[]; titleAr?: string; titleEn?: string }
/** The design as stored and as the save routes expect it (contract "Concepts"). Filter values stay strings or booleans as typed by the user. */
export interface ReportDesignInput {
  schemaVersion: 1;
  baseDefinitionId: string;
  nameAr: string;
  nameEn: string;
  filters?: Record<string, string | boolean>;
  columns: ReportDesignColumn[];
  formulas?: ReportDesignFormula[];
  groupBy?: string[];
  sort?: ReportDesignSort[];
  chart?: ReportDesignChart;
}

export interface ReportDesignVersionView { number: number; schemaVersion: number; sha256: string; authorUserId: string; createdAtUtc: string; body: ReportDesignInput }
/** The design header as served (`ReportDesignerEndpoints.Header`); the single-design and save routes add `version`. `visibility` is `private` or `company`. */
export interface ReportDesignHeader {
  id: string; nameAr: string | null; nameEn: string | null; baseDefinitionId: string; visibility: string; disabled: boolean;
  currentVersion: number; revision: number; ownerUserId: string; version?: ReportDesignVersionView | null;
}
export interface DesignParameter { name: string; kind: string; required: boolean; titleAr?: string; titleEn?: string }
/** `type` is served in LOWER case (`money`, `text`, ...): `Type.ToString().ToLowerInvariant()` in the endpoint. */
export interface DesignDefinitionColumn { key: string; titleAr?: string; titleEn?: string; type: string; default?: boolean }
export interface DesignDefinition { id: string; titleAr?: string; titleEn?: string; formats?: string[]; parameters: DesignParameter[]; columns: DesignDefinitionColumn[] }
export interface DesignLimits {
  maxBodyBytes: number; maxColumns: number; maxFormulas: number; maxGroupBy: number; maxRows: number; maxFormulaLength: number; functions?: string[]; chartTypes?: string[];
}
export interface DesignDefinitionsResponse { reports: DesignDefinition[]; limits: DesignLimits }
export type ReportDesignDetail = ReportDesignHeader;
export interface DesignRunColumn { key: string; titleAr: string; titleEn: string; type: string }
export interface DesignRunRow { kind: string; level: number; cells: ReportCell[] }
export interface DesignRunResult {
  design: ReportDesignHeader; versionNumber: number; baseReport: string; sourceRows: number; columns: DesignRunColumn[]; rows: DesignRunRow[]; notices: unknown[]; chart?: unknown;
}

export interface RunInput { version?: number; filters?: Record<string, string | boolean> }
export type ExportFormat = "csv" | "xlsx" | "pdf";
export const EXPORT_FORMATS: readonly ExportFormat[] = ["csv", "xlsx", "pdf"];

/** Codes named in the contract's "Error codes" section (the `formula_*` family is open-ended there, so it is matched by prefix in `isDesignerRefusal`). */
export const REPORT_DESIGN_REFUSAL_CODES = [
  "report_designer_not_enabled", "design_not_found", "design_version_not_found", "forbidden", "revision_conflict", "design_invalid_json", "design_too_large", "design_unsupported_schema",
  "design_unknown_base_report", "design_unknown_filter", "design_invalid_filter", "design_unknown_column", "design_duplicate_column", "design_invalid_name", "design_invalid_formula_name",
  "design_too_many_formulas", "design_too_many_columns", "design_too_many_groups", "design_too_many_sorts", "design_invalid_group_column", "design_duplicate_group", "design_duplicate_sort",
  "design_no_columns", "design_subtotal_not_additive", "design_unused_formula", "design_invalid_chart", "design_chart_series_needs_subtotal", "design_chart_category_must_be_first_group",
  "design_disabled", "design_corrupt", "design_stale_definition", "design_base_report_unavailable", "design_base_report_immutable", "report_too_large", "design_mixed_currency",
  "formula_division_by_zero", "formula_overflow", "chart_too_many_points", "chart_negative_value", "design_filter_required",
  "payload_too_large", "invalid_if_match", "precondition_required", "format_required", "export_busy", "export_rate_limited", "export_too_large", "invalid_request",
] as const;
/** True for a code of the list above or of the `formula_*` family. */
export const isDesignerRefusal = (code: string): boolean => (REPORT_DESIGN_REFUSAL_CODES as readonly string[]).includes(code) || /^formula_[a-z_]+$/.test(code);

export interface ReportDesignAdapter {
  definitions(o?: CallOptions): Promise<DesignDefinitionsResponse>;
  listDesigns(o?: CallOptions): Promise<{ designs: ReportDesignHeader[] }>;
  /** `?version=n` when a version is named (n >= 1). */
  getDesign(id: string, version?: number, o?: CallOptions): Promise<ReportDesignDetail>;
  /** POST /designs (design permission) -> 201. */
  createDesign(design: ReportDesignInput, o?: CallOptions): Promise<ReportDesignDetail>;
  /** POST /designs/{id}/versions with `If-Match` = design revision (owner only). */
  newVersion(id: string, designRevision: number, design: ReportDesignInput, o?: CallOptions): Promise<ReportDesignDetail>;
  /** POST /designs/{id}/share `{shared}` with `If-Match`. */
  share(id: string, designRevision: number, shared: boolean, o?: CallOptions): Promise<ReportDesignHeader>;
  /** POST /designs/{id}/disable `{disabled}` with `If-Match`. */
  disable(id: string, designRevision: number, disabled: boolean, o?: CallOptions): Promise<ReportDesignHeader>;
  /** POST /designs/{id}/run, optional body `{version?, filters?}`. */
  run(id: string, input?: RunInput, o?: CallOptions): Promise<DesignRunResult>;
  /** DESCRIPTOR ONLY: the request a file-capable transport must execute for POST /designs/{id}/export (R-C6-3). Nothing is sent. */
  exportRequest(id: string, q: { format: ExportFormat; lang?: "ar" | "en"; columns?: readonly string[] }, input?: RunInput): OpsRequest;
}

const byteLength = (v: unknown): number => new TextEncoder().encode(JSON.stringify(v)).length;

function designBody(design: unknown): ReportDesignInput {
  if (typeof design !== "object" || design === null || Array.isArray(design)) throw new OpsBuildError("invalid_field", "design");
  if (byteLength(design) > DESIGN_BODY_MAX_BYTES) throw new OpsBuildError("invalid_field", "design");
  return design as ReportDesignInput;
}
function runBody(input: RunInput | undefined): Record<string, unknown> | undefined {
  if (input === undefined) return undefined;
  const b: Record<string, unknown> = {};
  if (input.version !== undefined) {
    if (!Number.isSafeInteger(input.version) || input.version < 1) throw new OpsBuildError("invalid_field", "version");
    b.version = input.version;
  }
  if (input.filters !== undefined) b.filters = input.filters;
  if (byteLength(b) > OTHER_BODY_MAX_BYTES) throw new OpsBuildError("invalid_field", "body");
  return b;
}
const flag = (v: boolean, field: string): boolean => { if (typeof v !== "boolean") throw new OpsBuildError("invalid_field", field); return v; };

export function createReportDesignAdapter(transport: OpsTransport): ReportDesignAdapter {
  return {
    definitions: async (o) => send(transport, { method: "GET", path: `${BASE}/definitions`, signal: o?.signal }),
    listDesigns: async (o) => send(transport, { method: "GET", path: `${BASE}/designs`, signal: o?.signal }),
    async getDesign(id, version, o) {
      if (version !== undefined && (!Number.isSafeInteger(version) || version < 1)) throw new OpsBuildError("invalid_field", "version");
      return send(transport, { method: "GET", path: `${BASE}/designs/${guid(id, "id")}${version === undefined ? "" : `?version=${version}`}`, signal: o?.signal });
    },
    createDesign: async (design, o) => send(transport, { method: "POST", path: `${BASE}/designs`, body: designBody(design), signal: o?.signal }),
    newVersion: async (id, rev, design, o) => send(transport, { method: "POST", path: `${BASE}/designs/${guid(id, "id")}/versions`, body: designBody(design), ifMatch: revision(rev), signal: o?.signal }),
    share: async (id, rev, shared, o) => send(transport, { method: "POST", path: `${BASE}/designs/${guid(id, "id")}/share`, body: { shared: flag(shared, "shared") }, ifMatch: revision(rev), signal: o?.signal }),
    disable: async (id, rev, disabled, o) => send(transport, { method: "POST", path: `${BASE}/designs/${guid(id, "id")}/disable`, body: { disabled: flag(disabled, "disabled") }, ifMatch: revision(rev), signal: o?.signal }),
    run: async (id, input, o) => send(transport, { method: "POST", path: `${BASE}/designs/${guid(id, "id")}/run`, body: runBody(input), signal: o?.signal }),
    exportRequest(id, q, input) {
      if (!EXPORT_FORMATS.includes(q.format)) throw new OpsBuildError("invalid_field", "format");
      if (q.lang !== undefined && q.lang !== "ar" && q.lang !== "en") throw new OpsBuildError("invalid_field", "lang");
      const params = [`format=${q.format}`];
      if (q.lang !== undefined) params.push(`lang=${q.lang}`);
      if (q.columns !== undefined && q.columns.length > 0) {
        if (q.columns.some((c) => typeof c !== "string" || c === "")) throw new OpsBuildError("invalid_field", "columns");
        params.push(`columns=${q.columns.map(encodeURIComponent).join(",")}`);
      }
      return { method: "POST", path: `${BASE}/designs/${guid(id, "id")}/export?${params.join("&")}`, body: runBody(input) };
    },
  };
}
