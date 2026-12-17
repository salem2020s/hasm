import { randomUUID } from "node:crypto";
import type { APIRequestContext, APIResponse } from "@playwright/test";
import { API_HEADERS, apiContext, apiUrl, expect, seedFixtureRolePermissions, selectCompany, signInApi, state, test } from "../support";

/**
 * E2E-LWV3-PRL (Q-L6, B1-1) real-backend API specs for two route groups the MASTER-04 specs do not reach: the print API beyond the R18/R19 reads (template get/version/check/publish/retire/reactivate, and
 * POST /api/v1/company/print/documents/{documentType}/{documentId}/print) and the entity lookup (GET /api/v1/company/lookup/{kind} and /{kind}/labels, N-4b).
 * Sources: src/backend/Hasm.Api/Company/{PrintSetup,PrintEndpoints,PrintTemplateEndpoints,EntityLookupEndpoints}.cs, Hasm.Infrastructure/Lookup/EntityLookupService.cs, docs/api-contracts/{print-templates,entity-lookup}.md.
 * NOT re-covered (already in e2e-lwv3-reports-denials DEN-04): the 401 and 403 of the R18 list and the R19 standard templates, and the print holder's 200 on the R18 list.
 * NOT COVERED (never claimed): a successful PDF print (needs a FINAL journal entry or cash voucher plus a published template; no published template exists in the disposable database and the design permission, which authorizes
 * writes, is not seedable), print template create/publish/retire success (company.printtemplates.design/.publish/.retire are not seedable), a 429 export_rate_limited/export_busy answer, a lookup 200 for a kind other than
 * branch/account. Real-backend behaviour is NOT VERIFIED until `scripts/e2e-fullstack/run.sh` runs (it needs root/unshare).
 * Reads only: no write is accepted (every write route here is refused before any state change), the identities created are new per run.
 */
const id = () => randomUUID();
const P = "/api/v1/company/print";
const L = "/api/v1/company/lookup";
const noStore = (r: APIResponse) => expect(r.headers()["cache-control"] ?? "").toContain("no-store");

async function signedAdmin(): Promise<APIRequestContext> {
  const api = await apiContext();
  await signInApi(api, "admin");
  expect((await selectCompany(api, state.companyA.id)).status(), "select company A").toBe(200);
  return api;
}

test.describe.serial("E2E-LWV3-PRL print API and entity lookup", () => {
  let admin: APIRequestContext, printer: APIRequestContext, nobody: APIRequestContext, noCompany: APIRequestContext;
  let mainBranchId = "";

  test.beforeAll(async () => {
    test.setTimeout(300_000);
    admin = await signedAdmin();
    const branches = await admin.get(apiUrl("/api/v1/company/branches"));
    expect(branches.status(), "list branches").toBe(200);
    const list = (await branches.json()).branches as { id: string; isMain: boolean }[];
    mainBranchId = (list.find((b) => b.isMain) ?? list[0])?.id ?? "";
    expect(mainBranchId, "fixture branch").toBeTruthy();
    // print holder: company.printtemplates.print is not privileged by resource (no authenticator); company scope (printtemplates is a COMPANY-scope resource). Same recipe as e2e-lwv3-reports-denials.
    const login = `lwv3-prl-${randomUUID().slice(0, 8)}`, password = `T5!${randomUUID()}Q`;
    const created = await admin.post(apiUrl("/api/v1/admin/users"), { headers: API_HEADERS, data: { login, password, displayName: "LWV3 print and lookup reader", isIdentityAdministrator: false } });
    expect(created.status(), "create print reader").toBe(201);
    const body = await created.json();
    expect((await admin.post(apiUrl("/api/v1/access/members"), { headers: API_HEADERS, data: { login } })).status()).toBe(201);
    const role = await admin.post(apiUrl("/api/v1/access/roles"), { headers: API_HEADERS, data: { name: `E2E LWV3 PRL ${randomUUID().slice(0, 8)}`, permissions: ["company.branches.view"] } });
    expect(role.status(), "create role").toBe(201);
    const { id: roleId } = await role.json() as { id: string };
    expect((await admin.post(apiUrl("/api/v1/access/assignments"), { headers: API_HEADERS, data: { userId: (body.user?.id ?? body.id) as string, roleId, scope: "company" } })).status(), "assign role").toBe(201);
    await seedFixtureRolePermissions(roleId, ["company.printtemplates.print"]);
    printer = await apiContext();
    expect((await printer.post(apiUrl("/api/v1/auth/login"), { headers: API_HEADERS, data: { login, password, client: "web" } })).status(), "print reader password step").toBe(200);
    expect((await selectCompany(printer, state.companyA.id)).status()).toBe(200);
    // the seeded member without any role, company A selected (every route answers its refusal) and one WITHOUT a company
    nobody = await apiContext();
    await signInApi(nobody, "nobody");
    expect((await selectCompany(nobody, state.companyA.id)).status(), "nobody selects company A").toBe(200);
    noCompany = await apiContext();
    await signInApi(noCompany, "nobody");
  });
  test.afterAll(async () => { await Promise.all([admin?.dispose(), printer?.dispose(), nobody?.dispose(), noCompany?.dispose()]); });

  /** [method, path] of every print route NOT already covered by the denials spec. */
  const writeRoutes = (): [string, string][] => {
    const t = id();
    return [
      ["POST", `${P}/templates`], ["GET", `${P}/templates/${t}`], ["GET", `${P}/templates/${t}/versions/1`], ["POST", `${P}/templates/${t}/check`], ["POST", `${P}/templates/${t}/versions`],
      ["POST", `${P}/templates/${t}/retire`], ["POST", `${P}/templates/${t}/reactivate`], ["POST", `${P}/documents/journal_entry/${id()}/print`],
    ];
  };
  const call = (api: APIRequestContext, [method, path]: [string, string]) =>
    method === "GET" ? api.get(apiUrl(path)) : api.post(apiUrl(path), { headers: API_HEADERS });

  test("E2E-LWV3-PRL-01 print template get/version/check/publish/retire/reactivate and the document print answer 401 without a session", async () => {
    const anon = await apiContext();
    try {
      for (const route of writeRoutes()) expect((await call(anon, route)).status(), route.join(" ")).toBe(401);
    } finally { await anon.dispose(); }
  });

  test("E2E-LWV3-PRL-02 the default Company Administrator and a role-less member get 403 forbidden on every one of them (no preset holds a printtemplates code); no company selected is 409", async () => {
    for (const route of writeRoutes()) {
      for (const [who, api] of [["administrator", admin], ["role-less member", nobody]] as const) {
        const r = await call(api, route);
        expect(r.status(), `${who} ${route.join(" ")}`).toBe(403);
        expect(await r.json(), `${who} ${route.join(" ")} body`).toMatchObject({ error: "forbidden" });
      }
      const none = await call(noCompany, route);
      expect(none.status(), `no company ${route.join(" ")}`).toBe(409);
      expect(await none.json()).toMatchObject({ error: "company_not_selected" });
    }
  });

  test("E2E-LWV3-PRL-03 print holder: template reads answer the documented not-found and validation answers (no-store); design, publish and retire routes stay 403", async () => {
    const t = await printer.get(apiUrl(`${P}/templates/${id()}`));
    expect(t.status(), "an unknown template").toBe(404);
    expect(await t.json()).toMatchObject({ error: "print_template_not_found" });
    noStore(t);
    const v = await printer.get(apiUrl(`${P}/templates/${id()}/versions/1`));
    expect(v.status()).toBe(404);
    expect(await v.json()).toMatchObject({ error: "print_template_version_not_found" });
    const v0 = await printer.get(apiUrl(`${P}/templates/${id()}/versions/0`));
    expect(v0.status()).toBe(400);
    expect(await v0.json()).toMatchObject({ error: "invalid_request", fields: [{ field: "version" }] });
    for (const path of [`${P}/templates/${id()}?bogus=1`, `${P}/templates/${id()}/versions/1?bogus=1`]) {
      const q = await printer.get(apiUrl(path));
      expect(q.status(), path).toBe(400);
      expect(await q.json(), path).toMatchObject({ error: "invalid_request", fields: [{ field: "bogus" }] });
    }
    const list = await printer.get(apiUrl(`${P}/templates?documentType=journal_entry`));
    expect(list.status(), "documentType filter").toBe(200);
    expect(Array.isArray((await list.json()).items)).toBe(true);
    const badType = await printer.get(apiUrl(`${P}/templates?documentType=Not-A-Path`));
    expect(badType.status()).toBe(400);
    expect(await badType.json()).toMatchObject({ error: "invalid_request", fields: [{ field: "documentType" }] });
    // a PRINT permission opens no write route: 403 before the body, the revision or the template is looked at
    const t2 = id();
    for (const path of [`${P}/templates`, `${P}/templates/${t2}/check`, `${P}/templates/${t2}/versions`, `${P}/templates/${t2}/retire`, `${P}/templates/${t2}/reactivate`]) {
      const r = await printer.post(apiUrl(path), { headers: API_HEADERS });
      expect(r.status(), `print holder POST ${path}`).toBe(403);
      expect(await r.json()).toMatchObject({ error: "forbidden" });
    }
  });

  test("E2E-LWV3-PRL-04 document print (print holder): strict query and body validation before any load, an unregistered type, and a document that does not exist; never a PDF for an unknown document", async () => {
    const p = (type: string, q = "") => `${P}/documents/${type}/${id()}/print${q}`;
    const cases: [string, string, string][] = [
      [p("journal_entry", "?bogus=1"), "bogus", "unknown query key"],
      [p("journal_entry", "?paper=a3"), "paper", "paper"],
      [p("journal_entry", "?language=fr"), "language", "language"],
      [p("journal_entry", "?thermalWidthMm=60"), "thermalWidthMm", "thermal width"],
      [p("Not-A-Path"), "documentType", "document type shape"],
    ];
    for (const [path, field, what] of cases) {
      const r = await printer.post(apiUrl(path), { headers: API_HEADERS });
      expect(r.status(), what).toBe(400);
      expect(await r.json(), what).toMatchObject({ error: "invalid_request", fields: [{ field }] });
      noStore(r);
    }
    const withBody = await printer.post(apiUrl(p("journal_entry")), { headers: API_HEADERS, data: { x: 1 } });
    expect(withBody.status(), "a print request carries no body").toBe(400);
    expect(await withBody.json()).toMatchObject({ error: "invalid_request", fields: [{ field: "body", code: "not_allowed" }] });
    const unregistered = await printer.post(apiUrl(p("unregistered_type")), { headers: API_HEADERS });
    expect(unregistered.status()).toBe(400);
    expect(await unregistered.json()).toMatchObject({ error: "document_type_not_registered" });
    const missing = await printer.post(apiUrl(p("journal_entry", "?paper=a4&language=en")), { headers: API_HEADERS });
    expect(missing.status(), "an unknown document is not found, whatever the caller may see").toBe(404);
    expect(await missing.json()).toMatchObject({ error: "print_document_not_found" });
    expect(missing.headers()["content-type"] ?? "").not.toContain("application/pdf");
  });

  test("E2E-LWV3-PRL-05 entity lookup: 401 without a session, 409 without a company, strict transport validation for every caller before authorization", async () => {
    const anon = await apiContext();
    try {
      for (const path of [`${L}/branch`, `${L}/branch/labels?ids=${id()}`]) expect((await anon.get(apiUrl(path))).status(), path).toBe(401);
    } finally { await anon.dispose(); }
    for (const path of [`${L}/branch`, `${L}/branch/labels?ids=${id()}`]) {
      const r = await noCompany.get(apiUrl(path));
      expect(r.status(), path).toBe(409);
      expect(await r.json()).toMatchObject({ error: "company_not_selected" });
    }
    // transport shape is judged for EVERY caller and every kind (even an unknown kind and a role-less member), before any permission
    const shape: [string, string][] = [
      [`${L}/bogus?bogus=1`, "bogus"], [`${L}/branch?limit=abc`, "limit"], [`${L}/branch?q=a&q=b`, "q"], [`${L}/branch?lang=en&lang=ar`, "lang"],
      [`${L}/bogus/labels?ids=not-a-guid`, "ids"], [`${L}/branch/labels?ids=${id()}&bogus=1`, "bogus"],
      [`${L}/branch/labels?ids=${Array.from({ length: 101 }, id).join("&ids=")}`, "ids"],
    ];
    for (const [path, field] of shape) {
      for (const [who, api] of [["administrator", admin], ["role-less member", nobody]] as const) {
        const r = await api.get(apiUrl(path));
        expect(r.status(), `${who} ${path.slice(0, 80)}`).toBe(400);
        expect(await r.json(), `${who} ${path.slice(0, 80)}`).toMatchObject({ error: "validation_failed", fields: [{ field }] });
        noStore(r);
      }
    }
  });

  test("E2E-LWV3-PRL-06 entity lookup refusals are one indistinguishable 403 forbidden: unknown, wrong-case and unsupported kinds, a foreign scope, and a caller without the permission", async () => {
    const refusals: [APIRequestContext, string, string][] = [
      [admin, `${L}/bogus`, "unknown kind"], [admin, `${L}/Branch`, "wrong-case kind"], [admin, `${L}/recurringTemplate`, "registered but unsupported kind"],
      [admin, `${L}/branch?scope=c:${id().replace(/-/g, "")}`, "another company in scope"], [admin, `${L}/branch?scope=not-a-scope`, "malformed scope"],
      [nobody, `${L}/branch`, "no permission: branch"], [nobody, `${L}/account`, "no permission: account"], [nobody, `${L}/party`, "no permission: party"],
      [nobody, `${L}/branch/labels?ids=${id()}`, "no permission: labels"], [admin, `${L}/bogus/labels?ids=${id()}`, "unknown kind: labels"],
    ];
    for (const [api, path, what] of refusals) {
      const r = await api.get(apiUrl(path));
      expect(r.status(), what).toBe(403);
      expect(await r.json(), what).toMatchObject({ error: "forbidden" });
      noStore(r);
    }
  });

  test("E2E-LWV3-PRL-07 entity lookup success (administrator): search and labels of the branch kind return the documented shape, the main branch is found, a hidden or unknown id is simply absent, input is judged after authorization", async () => {
    const companyScope = `c:${state.companyA.id.replace(/-/g, "").toLowerCase()}`;
    const search = await admin.get(apiUrl(`${L}/branch`));
    expect(search.status()).toBe(200);
    noStore(search);
    const page = await search.json() as { items: { id: string; label: string }[]; nextCursor: string | null; scope: string };
    expect(page.scope, "the canonical company scope is echoed").toBe(companyScope);
    expect(page.items.map((i) => i.id), "the main branch is visible").toContain(mainBranchId);
    for (const i of page.items) expect(typeof i.label === "string" && i.label.length > 0).toBe(true);
    // a numeric limit is clamped, never refused; the account kind answers the same shape
    expect((await admin.get(apiUrl(`${L}/branch?limit=1000`))).status()).toBe(200);
    const accounts = await admin.get(apiUrl(`${L}/account?limit=5&lang=ar`));
    expect(accounts.status()).toBe(200);
    const accountPage = await accounts.json() as { items: { id: string; label: string }[]; scope: string };
    expect(accountPage.items.length).toBeLessThanOrEqual(5);
    expect(accountPage.scope).toBe(companyScope);
    // input is judged only for an authorized caller: an invalid lang, cursor and an over-long text are 400 validation_failed
    for (const [q, field] of [["lang=fr", "lang"], ["cursor=not-a-cursor", "cursor"], [`q=${"x".repeat(101)}`, "q"]] as const) {
      const r = await admin.get(apiUrl(`${L}/branch?${q}`));
      expect(r.status(), q.slice(0, 40)).toBe(400);
      expect(await r.json()).toMatchObject({ error: "validation_failed", fields: [{ field }] });
    }
    // labels: the known id is labelled, the unknown id is absent exactly like a hidden one, no ids is an empty list
    const unknown = id();
    const labels = await admin.get(apiUrl(`${L}/branch/labels?ids=${mainBranchId}&ids=${unknown}`));
    expect(labels.status()).toBe(200);
    noStore(labels);
    const out = await labels.json() as { labels: { id: string; label: string }[] };
    expect(out.labels.map((l) => l.id)).toEqual([mainBranchId]);
    expect(out.labels[0]!.label).toBe(page.items.find((i) => i.id === mainBranchId)!.label);
    const none = await admin.get(apiUrl(`${L}/branch/labels`));
    expect(none.status()).toBe(200);
    expect(await none.json()).toEqual({ labels: [] });
    const badLang = await admin.get(apiUrl(`${L}/branch/labels?ids=${mainBranchId}&lang=fr`));
    expect(badLang.status()).toBe(400);
    expect(await badLang.json()).toMatchObject({ fields: [{ field: "lang" }] });
  });
});
