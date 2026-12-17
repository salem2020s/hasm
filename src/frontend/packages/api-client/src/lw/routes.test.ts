import { describe, expect, it } from "vitest";
import { LW_ROUTES, LW_ROUTE_GROUPS, RouteBuildError, buildLwPath, matchLwPath, type LwRouteDef } from "./routes";

const G = "11111111-2222-3333-4444-555555555555";
const reason = (f: () => unknown) => { try { f(); } catch (e) { return e instanceof RouteBuildError ? e.reason : `other:${String(e)}`; } return "no-error"; };

describe("LW-V4 route table", () => {
  it("covers exactly the 22 readiness groups R1-R22 plus the aggregation route", () => {
    const expected = [...Array.from({ length: 22 }, (_, i) => `R${i + 1}`), "AGG"];
    expect([...LW_ROUTE_GROUPS].sort()).toEqual([...expected].sort());
  });

  it("every company route is under /api/v1/company and only the aggregation route is not", () => {
    for (const def of Object.values(LW_ROUTES) as LwRouteDef[]) {
      if (def.group === "AGG") expect(def.path).toBe("/api/v1/aggregation/trial-balance");
      else expect(def.path.startsWith("/api/v1/company/")).toBe(true);
    }
  });

  it("no route table entry lists format, columns or lang as an ordinary key, and every required key is a documented key", () => {
    for (const def of Object.values(LW_ROUTES) as LwRouteDef[]) {
      for (const k of ["format", "columns", "lang", "companyId"]) expect(def.query).not.toContain(k);
      for (const k of def.required ?? []) expect(def.query).toContain(k);
      for (const k of def.repeatable ?? []) expect(def.query).toContain(k);
    }
  });
});

describe("buildLwPath", () => {
  it("builds query strings with documented keys only and omits empty values", () => {
    expect(buildLwPath("taxReport", { query: { from: "2026-01-01", to: "2026-12-31", branchId: "", docType: undefined } })).toBe("/api/v1/company/reports/tax-report?from=2026-01-01&to=2026-12-31");
    expect(buildLwPath("aggregationTrialBalance", { query: { from: "2026-01-01", to: "2026-03-31" } })).toBe("/api/v1/aggregation/trial-balance?from=2026-01-01&to=2026-03-31");
  });

  it("rejects an unknown query key (including companyId on the aggregation route)", () => {
    expect(reason(() => buildLwPath("aggregationTrialBalance", { query: { from: "2026-01-01", to: "2026-01-31", companyId: G } }))).toBe("unknown_query_key");
    expect(reason(() => buildLwPath("interBranchClearing", { query: { from: "a", to: "b", accountIds: [G], branchId: G } }))).toBe("unknown_query_key");
  });

  it("requires the documented required keys", () => {
    expect(reason(() => buildLwPath("aggregationTrialBalance", { query: { from: "2026-01-01" } }))).toBe("missing_required");
    expect(reason(() => buildLwPath("receivablesOpenItems", {}))).toBe("missing_required");
  });

  it("repeats repeatable keys and refuses to repeat a single-valued key", () => {
    expect(buildLwPath("interBranchClearing", { query: { from: "2026-01-01", to: "2026-01-31", accountIds: ["a", "b"] } })).toBe("/api/v1/company/inter-branch/clearing-balance?from=2026-01-01&to=2026-01-31&accountIds=a&accountIds=b");
    expect(reason(() => buildLwPath("taxReport", { query: { from: ["2026-01-01", "2026-02-01"], to: "2026-12-31" } }))).toBe("repeated_query_key");
  });

  it("file routes require format; JSON-only routes refuse it; export options need a format", () => {
    expect(reason(() => buildLwPath("chequeReport", {}))).toBe("format_required");
    expect(reason(() => buildLwPath("stockValuation", { query: { asOf: "2026-01-01" } }))).toBe("format_required");
    expect(reason(() => buildLwPath("receivablesAgeingExport", { query: { kind: "receivable" } }))).toBe("format_required");
    expect(buildLwPath("chequeReport", { format: "pdf", lang: "ar", query: { openOnly: true } })).toBe("/api/v1/company/cheques/report?openOnly=true&format=pdf&lang=ar");
    expect(reason(() => buildLwPath("reportDesigns", { format: "csv" }))).toBe("format_not_allowed");
    // aggregation export is gated by the server (501 aggregation_export_not_enabled): the request is built so that the real answer reaches the screen
    expect(buildLwPath("aggregationTrialBalance", { query: { from: "a", to: "b" }, format: "csv", lang: "en" })).toBe("/api/v1/aggregation/trial-balance?from=a&to=b&format=csv&lang=en");
    expect(reason(() => buildLwPath("taxReport", { query: { from: "a", to: "b" }, lang: "en" }))).toBe("export_option_without_format");
    expect(reason(() => buildLwPath("taxReport", { query: { from: "a", to: "b", format: "csv" } }))).toBe("reserved_query_key");
    expect(buildLwPath("taxReport", { query: { from: "a", to: "b" }, format: "xlsx", columns: ["code", "amount"] })).toBe("/api/v1/company/reports/tax-report?from=a&to=b&format=xlsx&columns=code%2Camount");
  });

  it("fills and encodes path parameters and refuses a missing one", () => {
    expect(buildLwPath("bankReconciliationReport", { path: { bankAccountId: G } })).toBe(`/api/v1/company/bank-reconciliation/accounts/${G}/report`);
    expect(buildLwPath("documentFlow", { path: { id: "a/b" }, query: { depth: 2 } })).toBe("/api/v1/company/commercial-documents/a%2Fb/flow?depth=2");
    expect(reason(() => buildLwPath("recurringRuns", {}))).toBe("missing_path_parameter");
  });

  it("the cheque-due alert route always carries source=cheque_due and the caller cannot change it", () => {
    expect(buildLwPath("chequeDueAlerts", { query: { limit: 50 } })).toBe("/api/v1/company/inbox/alerts?source=cheque_due&limit=50");
    expect(reason(() => buildLwPath("chequeDueAlerts", { query: { source: "low_stock" } }))).toBe("reserved_query_key");
  });

  it("an unknown route id is refused", () => {
    expect(reason(() => buildLwPath("nope" as never))).toBe("unknown_route");
  });
});

describe("matchLwPath", () => {
  it("accepts every path the builder produces", () => {
    const samples = [
      buildLwPath("documentMovement", { query: { family: "sales", from: "2026-01-01", to: "2026-01-31", warehouseId: ["w1", "w2"], offset: 0, limit: 200 } }),
      buildLwPath("chequeReport", { format: "csv" }),
      buildLwPath("reconSuggestions", { path: { bankAccountId: G }, query: { dateWindowDays: 3, maxGroupSize: 2, allowPartial: false } }),
      buildLwPath("chequeDueAlerts", {}),
      buildLwPath("aggregationTrialBalance", { query: { from: "2026-01-01", to: "2026-01-31" } }),
    ];
    for (const s of samples) expect(matchLwPath(s), s).not.toBeNull();
  });

  it("refuses unknown routes, unknown keys, repeated single keys, dot segments and a changed fixed value", () => {
    expect(matchLwPath("/api/v1/company/journal")).toBeNull();
    expect(matchLwPath("/api/v1/aggregation/trial-balance?from=a&to=b&companyId=x")).toBeNull();
    expect(matchLwPath("/api/v1/company/reports/tax-report?from=a&from=b")).toBeNull();
    expect(matchLwPath("/api/v1/company/cheques/../journal")).toBeNull();
    expect(matchLwPath("/api/v1/company/cheques/%2e%2e")).toBeNull();
    expect(matchLwPath("/api/v1/company/receivables/%2E%2E/allocations")).toBeNull();
    expect(matchLwPath("/api/v1/company/inbox/alerts?source=low_stock")).toBeNull();
    expect(matchLwPath("/api/v1/company/inbox/alerts")).toBeNull();
    expect(matchLwPath("/api/v1/company/report-designer/designs?format=csv")).toBeNull();
    expect(matchLwPath("/api/v1/company/reports/tax-report?from=a&to=b&format=html")).toBeNull();
    expect(matchLwPath("https://evil.example/api/v1/company/cheques")).toBeNull();
    expect(matchLwPath("/api/v1/company/cheques report")).toBeNull();
    expect(matchLwPath("/api/v1/aggregation/trial-balance?from=a?&companyId=X")).toBeNull();   // review M1: a second "?" must not hide a key
    expect(matchLwPath("/api/v1/company/reports/tax-report?from=a&to=b?&format=html")).toBeNull();
  });

  it("lets a file-only route without format through (the server answers 400 format_required, the contract's own answer)", () => {
    expect(matchLwPath("/api/v1/company/cheques/report")?.id).toBe("chequeReport");
  });
});
