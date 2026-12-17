import { randomUUID } from "node:crypto";
import type { APIRequestContext, APIResponse } from "@playwright/test";
import { API_HEADERS, apiContext, apiUrl, expect, seedFixtureRolePermissions, selectCompany, signInApi, state, test } from "../support";

/**
 * E2E-LWV3 document reports (readiness R3 document movement, R4 daily transactions, R5 document flow), through the REAL API.
 * Sources: V4-ENDPOINT-READINESS section 2/5, V4-E2E-TEST-ROLES (recipe: real role + assignment, then seedFixtureRolePermissions; company.documentreports.export is BRANCH scope, so the role is assigned at branch scope),
 * docs/api-contracts/{document-movement-report,daily-transaction-report,document-flow}.md and the endpoint source. Order of answers of R3/R4 (source): 401, 409 company_not_selected, strict 400 validation of the query,
 * THEN the export gate (403 for a csv/xlsx/pdf request without company.documentreports.export at any scope), then the authorized read (403 inside the engine for a caller without the view codes).
 * The default Company Administrator holds the view codes (commercialdocs, sales, purchasing) but NOT the export code: the administrator's export answer is 403, the expected result, never a success.
 * The disposable database may hold no document, so only shapes, content types and answers are asserted, never row contents. Real-backend behaviour is NOT VERIFIED until the owner-machine run.
 */
const FROM = "2026-01-01", TO = "2026-12-31";
const noStore = (r: APIResponse) => expect(r.headers()["cache-control"] ?? "").toContain("no-store");

async function signedAdmin(): Promise<APIRequestContext> {
  const api = await apiContext();
  await signInApi(api, "admin");
  expect((await selectCompany(api, state.companyA.id)).status(), "select company A").toBe(200);
  return api;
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

/** Creates a role through the real API with codes the administrator holds, assigns it, then seeds the catalogue-only codes (test-only broker; the order is mandatory: seed BEFORE the first authorized call). */
async function assignRole(admin: APIRequestContext, userId: string, tag: string, permissions: string[], seed: string[], scope: "company" | "branch", scopeId?: string): Promise<string> {
  const role = await admin.post(apiUrl("/api/v1/access/roles"), { headers: API_HEADERS, data: { name: `E2E LWV3 ${tag} ${randomUUID().slice(0, 8)}`, permissions } });
  expect(role.status(), "create role").toBe(201);
  const { id: roleId } = await role.json() as { id: string };
  const assignment = await admin.post(apiUrl("/api/v1/access/assignments"), { headers: API_HEADERS, data: scopeId ? { userId, roleId, scope, scopeId } : { userId, roleId, scope } });
  expect(assignment.status(), "assign role").toBe(201);
  if (seed.length > 0) await seedFixtureRolePermissions(roleId, seed);
  return roleId;
}

async function signInReader(r: { login: string; password: string }, selectCompanyA: boolean): Promise<APIRequestContext> {
  const api = await apiContext();
  const login = await api.post(apiUrl("/api/v1/auth/login"), { headers: API_HEADERS, data: { login: r.login, password: r.password, client: "web" } });
  expect(login.status(), "reader password step").toBe(200);
  if (selectCompanyA) expect((await selectCompany(api, state.companyA.id)).status(), "select company A").toBe(200);
  return api;
}

test.describe.serial("E2E-LWV3-DOC document reports R3-R5", () => {
  let admin: APIRequestContext, exporter: APIRequestContext, noCompany: APIRequestContext;

  test.beforeAll(async () => {
    test.setTimeout(180_000);
    admin = await signedAdmin();
    const branches = await admin.get(apiUrl("/api/v1/company/branches"));
    expect(branches.status(), "list branches").toBe(200);
    const list = (await branches.json()).branches as { id: string; isMain: boolean }[];
    const branchId = (list.find((b) => b.isMain) ?? list[0])?.id ?? "";
    expect(branchId, "fixture branch").toBeTruthy();
    // the export holder: the three view codes the administrator holds (so the real API can create the role) at BRANCH scope + the seeded export code (branch scope too)
    const reader = await createReader(admin, "docexport");
    await assignRole(admin, reader.userId, "Document export reader", ["company.commercialdocs.view", "company.sales.view", "company.purchasing.view"], ["company.documentreports.export"], "branch", branchId);
    exporter = await signInReader(reader, true);
    noCompany = await signInReader(reader, false);
  });
  test.afterAll(async () => { await Promise.all([admin?.dispose(), exporter?.dispose(), noCompany?.dispose()]); });

  const movement = (q: string) => apiUrl(`/api/v1/company/document-reports/movement?${q}`);
  const daily = (q: string) => apiUrl(`/api/v1/company/document-reports/daily-transactions?${q}`);

  test("E2E-LWV3-DOC-01 R3 document movement: 401 without a session, authorized JSON shape, strict validation, export 403 for the default administrator", async () => {
    const anon = await apiContext();
    try { expect((await anon.get(movement(`family=sales&from=${FROM}&to=${TO}`))).status()).toBe(401); } finally { await anon.dispose(); }

    const detail = await admin.get(movement(`family=sales&from=${FROM}&to=${TO}`));
    expect(detail.status()).toBe(200);
    noStore(detail);
    const body = await detail.json() as { rows: unknown[] | null; groups: unknown[] | null; totals: unknown[]; total: number; complete: boolean };
    expect(body).toMatchObject({ family: "sales", from: FROM, to: TO, periodBasis: "document_date", groupBy: "none", view: "detail", offset: 0, limit: 200 });
    expect(typeof body.total).toBe("number");
    expect(typeof body.complete).toBe("boolean");
    expect(Array.isArray(body.rows) && body.groups === null && Array.isArray(body.totals)).toBe(true);

    const summary = await admin.get(movement(`family=purchase&from=${FROM}&to=${TO}&view=summary&groupBy=party`));
    expect(summary.status()).toBe(200);
    const summaryBody = await summary.json() as { rows: unknown; groups: unknown };
    expect(summaryBody).toMatchObject({ family: "purchase", view: "summary", groupBy: "party", rows: null });
    expect(Array.isArray(summaryBody.groups)).toBe(true);

    const cases: [string, string, string][] = [
      [`from=${FROM}&to=${TO}`, "family", "required"],
      [`family=other&from=${FROM}&to=${TO}`, "family", "invalid_family"],
      [`family=sales&to=${TO}`, "from", "required"],
      [`family=sales&from=${FROM}`, "to", "required"],
      [`family=sales&from=${FROM}&to=2026-13-40`, "to", "invalid_date"],
      [`family=sales&from=${FROM}&to=${TO}&groupBy=bogus`, "groupBy", "invalid_group_by"],
      [`family=sales&from=${FROM}&to=${TO}&view=bogus`, "view", "invalid_view"],
      [`family=sales&from=${FROM}&to=${TO}&partyId=not-a-guid`, "partyId", "invalid"],
    ];
    for (const [q, field, code] of cases) {
      const r = await admin.get(movement(q));
      expect(r.status(), q).toBe(400);
      expect(await r.json(), q).toMatchObject({ error: "validation_failed", fields: [{ field, code }] });
    }
    const unknown = await admin.get(movement(`family=sales&from=${FROM}&to=${TO}&bogus=1`));
    expect(unknown.status()).toBe(400);
    expect(await unknown.json()).toMatchObject({ error: "validation_failed", fields: [{ field: "bogus" }] });
    const badFormat = await admin.get(movement(`family=sales&from=${FROM}&to=${TO}&format=zip`));
    expect(badFormat.status(), "an unknown format is refused before the export gate").toBe(400);
    expect(await badFormat.json()).toMatchObject({ fields: [{ field: "format" }] });
    const columnsWithoutExport = await admin.get(movement(`family=sales&from=${FROM}&to=${TO}&columns=a`));
    expect(columnsWithoutExport.status(), "columns is meaningful only for an export").toBe(400);

    // company.documentreports.export is in NO preset: the default Company Administrator is refused the file (expected answer, not a defect)
    for (const format of ["csv", "xlsx", "pdf"]) {
      const r = await admin.get(movement(`family=sales&from=${FROM}&to=${TO}&format=${format}`));
      expect(r.status(), `administrator ${format} export`).toBe(403);
      expect(await r.json()).toMatchObject({ error: "forbidden" });
      noStore(r);
    }
  });

  test("E2E-LWV3-DOC-02 R4 daily transactions: 401 without a session, authorized JSON shape, strict validation, export 403 for the default administrator", async () => {
    const anon = await apiContext();
    try { expect((await anon.get(daily(`from=${FROM}&to=${TO}`))).status()).toBe(401); } finally { await anon.dispose(); }

    const ok = await admin.get(daily(`from=${FROM}&to=${TO}`));
    expect(ok.status()).toBe(200);
    noStore(ok);
    const body = await ok.json() as { total: number; complete: boolean; documents: unknown[]; summary: unknown[]; unverifiedDocumentIds: unknown[] };
    expect(body).toMatchObject({ from: FROM, to: TO, periodBasis: "document_date", status: "approved", offset: 0, limit: 200 });
    expect(typeof body.total).toBe("number");
    expect(typeof body.complete).toBe("boolean");
    expect(Array.isArray(body.documents) && Array.isArray(body.summary) && Array.isArray(body.unverifiedDocumentIds)).toBe(true);
    const all = await admin.get(daily(`from=${FROM}&to=${TO}&status=all&limit=1000`));
    expect(all.status()).toBe(200);
    expect(await all.json()).toMatchObject({ status: "all", limit: 1000 });

    const cases: [string, string, string][] = [
      [`to=${TO}`, "from", "required"],
      [`from=${FROM}`, "to", "required"],
      [`from=bogus&to=${TO}`, "from", "invalid_date"],
      [`from=${FROM}&to=${TO}&status=bogus`, "status", "invalid_status"],
      [`from=${FROM}&to=${TO}&docType=bogus`, "docType", "invalid_doc_type"],
    ];
    for (const [q, field, code] of cases) {
      const r = await admin.get(daily(q));
      expect(r.status(), q).toBe(400);
      expect(await r.json(), q).toMatchObject({ error: "validation_failed", fields: [{ field, code }] });
    }
    expect((await admin.get(daily(`from=${FROM}&to=${TO}&limit=1001`))).status(), "limit above the documented maximum of 1000").toBe(400);
    expect((await admin.get(daily(`from=${FROM}&to=${TO}&bogus=1`))).status()).toBe(400);
    for (const format of ["csv", "xlsx", "pdf"]) {
      const r = await admin.get(daily(`from=${FROM}&to=${TO}&format=${format}`));
      expect(r.status(), `administrator ${format} export`).toBe(403);
      expect(await r.json()).toMatchObject({ error: "forbidden" });
    }
  });

  test("E2E-LWV3-DOC-03 R5 document flow: 401 without a session, 404 commercial_document_not_found for an unknown id, strict id and depth validation", async () => {
    const flow = (id: string, q = "") => apiUrl(`/api/v1/company/commercial-documents/${id}/flow${q}`);
    const anon = await apiContext();
    try { expect((await anon.get(flow(randomUUID()))).status()).toBe(401); } finally { await anon.dispose(); }
    const unknown = await admin.get(flow(randomUUID()));
    expect(unknown.status(), "an unknown id is indistinguishable from a document the caller may not view").toBe(404);
    expect(await unknown.json()).toMatchObject({ error: "commercial_document_not_found" });
    noStore(unknown);
    const badId = await admin.get(flow("not-a-guid"));
    expect(badId.status()).toBe(400);
    expect(await badId.json()).toMatchObject({ error: "validation_failed", fields: [{ field: "id" }] });
    const badDepth = await admin.get(flow(randomUUID(), "?depth=abc"));
    expect(badDepth.status()).toBe(400);
    expect(await badDepth.json()).toMatchObject({ fields: [{ field: "depth" }] });
    const unknownParam = await admin.get(flow(randomUUID(), "?bogus=1"));
    expect(unknownParam.status()).toBe(400);
  });

  test("E2E-LWV3-DOC-04 a role seeded with company.documentreports.export (branch scope) receives the R3 and R4 files with the documented content type and no-store", async () => {
    // the reader reads JSON as before (its view codes are branch scoped) and now also holds the export code
    const json = await exporter.get(movement(`family=sales&from=${FROM}&to=${TO}`));
    expect(json.status(), "branch-scoped reader, JSON").toBe(200);
    const jsonBody = await json.json() as { rows: unknown };
    expect(jsonBody).toMatchObject({ family: "sales" });
    expect(Array.isArray(jsonBody.rows)).toBe(true);

    const csv = await exporter.get(movement(`family=sales&from=${FROM}&to=${TO}&format=csv`));
    expect(csv.status(), "movement csv for the export holder").toBe(200);
    expect(csv.headers()["content-type"] ?? "").toContain("text/csv");
    noStore(csv);
    expect(csv.headers()["content-disposition"] ?? "").toContain("document-movement-sales-");
    expect((await csv.body()).length, "a csv file always carries at least its header").toBeGreaterThan(0);

    const xlsx = await exporter.get(movement(`family=purchase&from=${FROM}&to=${TO}&format=xlsx`));
    expect(xlsx.status(), "movement xlsx").toBe(200);
    expect(xlsx.headers()["content-type"] ?? "").toContain("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
    noStore(xlsx);

    const dailyCsv = await exporter.get(daily(`from=${FROM}&to=${TO}&format=csv`));
    expect(dailyCsv.status(), "daily transactions csv for the export holder").toBe(200);
    expect(dailyCsv.headers()["content-type"] ?? "").toContain("text/csv");
    noStore(dailyCsv);
    expect(dailyCsv.headers()["content-disposition"] ?? "").toContain("daily-transactions-");

    // the options of an export stay strict for the holder too
    expect((await exporter.get(movement(`family=sales&from=${FROM}&to=${TO}&format=csv&lang=fr`))).status()).toBe(400);
    expect((await exporter.get(daily(`from=${FROM}&to=${TO}&format=zip`))).status()).toBe(400);
  });

  test("E2E-LWV3-DOC-05 a session without a selected company is refused with 409 company_not_selected on R3, R4 and R5", async () => {
    for (const path of [`/api/v1/company/document-reports/movement?family=sales&from=${FROM}&to=${TO}`, `/api/v1/company/document-reports/daily-transactions?from=${FROM}&to=${TO}`, `/api/v1/company/commercial-documents/${randomUUID()}/flow`]) {
      const r = await noCompany.get(apiUrl(path));
      expect(r.status(), path).toBe(409);
      expect(await r.json(), path).toMatchObject({ error: "company_not_selected" });
    }
  });
});
