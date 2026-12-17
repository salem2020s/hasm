import { randomUUID } from "node:crypto";
import type { APIRequestContext, APIResponse } from "@playwright/test";
import { API_HEADERS, apiContext, apiUrl, expect, seedFixtureRolePermissions, selectCompany, signInApi, state, test } from "../support";

/**
 * E2E-LWV3-DISC (Q-L15) real-backend API spec for GET /api/v1/company/reports/discovery.
 * Sources (all assertions come from these and nothing else): src/backend/Hasm.Api/Company/ReportDiscoveryEndpoints.cs (route, no-store, response shape, "a caller without any grant gets an empty list"),
 * src/backend/Hasm.Infrastructure/Reporting/ReportDiscoveryService.cs (ledger definitions first, then the B-1 families; a report is listed only when the caller holds its view code; canExport false when the report has no export code of its own),
 * ReceivablesReportDefinitions.cs (family "receivables", view code company.receivables.view, no export code). There is no api-contracts document for discovery.
 * Role recipe as e2e-lwv3-reports-stock-receivables.spec.ts and docs/strategy/v4/V4-E2E-TEST-ROLES-2026-12-15.md: real role + real branch assignment, then seedFixtureRolePermissions of the ALREADY allowlisted
 * company.receivables.view (not privileged: plain password sign-in). No harness allowlist edit.
 * NOT covered (never claimed): exact report ids and counts (not stated by a contract), export flag true cases (needs view+export on one target), other B-1 families, cross-company isolation.
 * Real-backend behaviour is NOT VERIFIED until `scripts/e2e-fullstack/run.sh` runs (needs root/unshare); this file is only typechecked and listed.
 */
const ROUTE = "/api/v1/company/reports/discovery";
const noStore = (r: APIResponse) => expect(r.headers()["cache-control"] ?? "").toContain("no-store");

interface Param { name: string; kind: string; required: boolean; titleAr: string; titleEn: string }
interface Col { key: string; titleAr: string; titleEn: string; type: string }
interface Report { family: string; id: string; titleAr: string; titleEn: string; canExport: boolean; formats: string[]; parameters: Param[]; columns: Col[] }

async function discover(api: APIRequestContext): Promise<{ status: number; reports: Report[]; res: APIResponse }> {
  const res = await api.get(apiUrl(ROUTE));
  const status = res.status();
  return { status, reports: status === 200 ? ((await res.json()).reports as Report[]) : [], res };
}

async function createReader(admin: APIRequestContext, tag: string) {
  const login = `lwv3-${tag}-${randomUUID().slice(0, 8)}`, password = `T5!${randomUUID()}Q`;
  const created = await admin.post(apiUrl("/api/v1/admin/users"), { headers: API_HEADERS, data: { login, password, displayName: `LWV3 ${tag}`, isIdentityAdministrator: false } });
  expect(created.status(), "create reader").toBe(201);
  const body = await created.json();
  const userId = (body.user?.id ?? body.id) as string;
  expect((await admin.post(apiUrl("/api/v1/access/members"), { headers: API_HEADERS, data: { login } })).status(), "add reader member").toBe(201);
  return { login, password, userId };
}

async function signInReader(r: { login: string; password: string }): Promise<APIRequestContext> {
  const api = await apiContext();
  const login = await api.post(apiUrl("/api/v1/auth/login"), { headers: API_HEADERS, data: { login: r.login, password: r.password, client: "web" } });
  expect(login.status(), "reader password step").toBe(200);
  expect((await selectCompany(api, state.companyA.id)).status(), "select company A").toBe(200);
  return api;
}

test.describe.serial("E2E-LWV3-DISC report discovery", () => {
  let admin: APIRequestContext, nobody: APIRequestContext, receivablesReader: APIRequestContext, anonymous: APIRequestContext;

  test.beforeAll(async () => {
    test.setTimeout(240_000);
    admin = await apiContext();
    await signInApi(admin, "admin");
    expect((await selectCompany(admin, state.companyA.id)).status(), "select company A").toBe(200);
    const branches = await admin.get(apiUrl("/api/v1/company/branches"));
    expect(branches.status(), "list branches").toBe(200);
    const list = (await branches.json()).branches as { id: string; isMain: boolean }[];
    const branchId = (list.find((b) => b.isMain) ?? list[0])?.id ?? "";
    expect(branchId, "fixture branch").toBeTruthy();
    // a member WITHOUT any role
    nobody = await signInReader(await createReader(admin, "discnone"));
    // a member whose only report grant is company.receivables.view at BRANCH scope (real role + assignment, then the allowlisted seed)
    const reader = await createReader(admin, "discrecv");
    const role = await admin.post(apiUrl("/api/v1/access/roles"), { headers: API_HEADERS, data: { name: `E2E LWV3 discovery ${randomUUID().slice(0, 8)}`, permissions: ["company.branches.view"] } });
    expect(role.status(), "create role").toBe(201);
    const { id: roleId } = await role.json() as { id: string };
    expect((await admin.post(apiUrl("/api/v1/access/assignments"), { headers: API_HEADERS, data: { userId: reader.userId, roleId, scope: "branch", scopeId: branchId } })).status(), "assign role").toBe(201);
    await seedFixtureRolePermissions(roleId, ["company.receivables.view"]);
    receivablesReader = await signInReader(reader);
    anonymous = await apiContext();
  });
  test.afterAll(async () => { await Promise.all([admin?.dispose(), nobody?.dispose(), receivablesReader?.dispose(), anonymous?.dispose()]); });

  test("E2E-LWV3-DISC-01 an unauthenticated caller is refused 401", async () => {
    expect((await anonymous.get(apiUrl(ROUTE))).status()).toBe(401);
  });

  test("E2E-LWV3-DISC-02 a member with no grant gets 200, no-store and an empty list", async () => {
    const { status, reports, res } = await discover(nobody);
    expect(status).toBe(200);
    noStore(res);
    expect(reports).toEqual([]);
  });

  test("E2E-LWV3-DISC-03 the administrator's list has the documented shape per report, unique ids and the ledger family before any other family", async () => {
    const { status, reports, res } = await discover(admin);
    expect(status).toBe(200);
    noStore(res);
    expect(reports.length, "the administrator holds ledger report codes").toBeGreaterThan(0);
    for (const r of reports) {
      expect(typeof r.family).toBe("string");
      expect(r.id).toBeTruthy();
      expect(r.titleAr).toBeTruthy();
      expect(r.titleEn).toBeTruthy();
      expect(typeof r.canExport).toBe("boolean");
      expect(Array.isArray(r.formats)).toBe(true);
      expect(Array.isArray(r.parameters)).toBe(true);
      expect(Array.isArray(r.columns)).toBe(true);
      for (const p of r.parameters) { expect(p.name).toBeTruthy(); expect(typeof p.required).toBe("boolean"); }
      for (const c of r.columns) { expect(c.key).toBeTruthy(); expect(c.type).toBe(c.type.toLowerCase()); }
    }
    expect(new Set(reports.map((r) => `${r.family}:${r.id}`)).size, "no report listed twice").toBe(reports.length);
    const firstNonLedger = reports.findIndex((r) => r.family !== "ledger");
    if (firstNonLedger >= 0) expect(reports.slice(firstNonLedger).every((r) => r.family !== "ledger"), "ledger entries come first").toBe(true);
    expect(reports[0].family).toBe("ledger");
  });

  test("E2E-LWV3-DISC-04 a receivables.view holder sees receivables reports (none export-capable: the family has no export code) and no ledger report", async () => {
    const { status, reports, res } = await discover(receivablesReader);
    expect(status).toBe(200);
    noStore(res);
    expect(reports.length).toBeGreaterThan(0);
    expect(reports.some((r) => r.family === "receivables")).toBe(true);
    expect(reports.every((r) => r.family !== "ledger")).toBe(true);
    for (const r of reports.filter((x) => x.family === "receivables")) expect(r.canExport, `${r.id} has no export code of its own`).toBe(false);
  });

  test("E2E-LWV3-DISC-05 discovery is read only: two consecutive calls return the same list", async () => {
    const a = await discover(admin), b = await discover(admin);
    expect(b.reports.map((r) => `${r.family}:${r.id}`)).toEqual(a.reports.map((r) => `${r.family}:${r.id}`));
  });
});
