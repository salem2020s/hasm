import type { APIRequestContext, APIResponse } from "@playwright/test";
import { apiContext, apiUrl, expect, selectCompany, signInApi, state, test } from "../support";

/**
 * E2E-LWV3-MIG (Q-L6, B1-1) real-backend API specs for the data-migration canonical template download: GET /api/v1/company/data-migration/templates and GET .../templates/{code}?format=csv|xlsx.
 * Sources: src/backend/Hasm.Api/Company/MigrationTemplateEndpoints.cs, Hasm.Infrastructure/DataMigration/{MigrationTemplates,MigrationTemplateWriter}.cs, docs/api-contracts/data-migration-templates.md.
 * Permission: company.imports.upload at company scope, which the default Company Administrator holds (e2e-005 uploads as the administrator); a member without a role is refused. The routes are static and read-only:
 * no company data is read and nothing is written.
 * REPORT DISCOVERY is deliberately NOT covered: the report discovery endpoints (MapReportDiscoveryEndpoints) are not mapped in Hasm.Api/Program.cs of this base (grep of the whole backend finds no such class),
 * so there is no route whose behaviour could be asserted; recorded in docs/evidence/queue/Q-L6-STATUS.md. NOT COVERED either (never claimed): the 405 answer for other methods (framework routing, contract only).
 * Real-backend behaviour is NOT VERIFIED until `scripts/e2e-fullstack/run.sh` runs (it needs root/unshare).
 */
const R = "/api/v1/company/data-migration/templates";
const CODES = ["opening_trial_balance", "opening_receivables", "opening_payables", "opening_stock"];
const KINDS: Record<string, string> = { opening_trial_balance: "opening_trial_balance", opening_receivables: "opening_receivables", opening_payables: "opening_payables", opening_stock: "opening_stock" };
const CSV_TYPE = "text/csv; charset=utf-8";
const XLSX_TYPE = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

interface Column { name: string; type: string; required: boolean; help: { en: string; ar: string } }
interface Template { code: string; version: number; kind: string; formats: string[]; columns: Column[] }

const hardened = (r: APIResponse) => {
  expect(r.headers()["cache-control"] ?? "").toContain("no-store");
  expect(r.headers()["x-content-type-options"] ?? "").toBe("nosniff");
};

test.describe.serial("E2E-LWV3-MIG data-migration template download", () => {
  let admin: APIRequestContext, nobody: APIRequestContext, noCompany: APIRequestContext;
  let templates: Template[] = [];

  test.beforeAll(async () => {
    test.setTimeout(180_000);
    admin = await apiContext();
    await signInApi(admin, "admin");
    expect((await selectCompany(admin, state.companyA.id)).status(), "select company A").toBe(200);
    nobody = await apiContext();
    await signInApi(nobody, "nobody");
    expect((await selectCompany(nobody, state.companyA.id)).status(), "nobody selects company A").toBe(200);
    noCompany = await apiContext();
    await signInApi(noCompany, "nobody");
  });
  test.afterAll(async () => { await Promise.all([admin?.dispose(), nobody?.dispose(), noCompany?.dispose()]); });

  test("E2E-LWV3-MIG-01 401 without a session, 409 without a company, 403 forbidden for a member without company.imports.upload (the permission is judged before the template code)", async () => {
    const paths = [R, `${R}/opening_stock`, `${R}/not_a_template`];
    const anon = await apiContext();
    try {
      for (const p of paths) expect((await anon.get(apiUrl(p))).status(), p).toBe(401);
    } finally { await anon.dispose(); }
    for (const p of paths) {
      const none = await noCompany.get(apiUrl(p));
      expect(none.status(), `no company ${p}`).toBe(409);
      expect(await none.json()).toMatchObject({ error: "company_not_selected" });
      const denied = await nobody.get(apiUrl(p));
      expect(denied.status(), `role-less ${p}`).toBe(403);
      expect(await denied.json()).toMatchObject({ error: "forbidden" });
      hardened(denied);
    }
  });

  test("E2E-LWV3-MIG-02 list (administrator): the four v1 templates in catalogue order with bilingual column help; any query is 400 validation_failed field query", async () => {
    const r = await admin.get(apiUrl(R));
    expect(r.status()).toBe(200);
    hardened(r);
    templates = (await r.json() as { templates: Template[] }).templates;
    expect(templates.map((t) => t.code)).toEqual(CODES);
    for (const t of templates) {
      expect(t.version, t.code).toBe(1);
      expect(t.kind, t.code).toBe(KINDS[t.code]);
      expect(t.formats, t.code).toEqual(["csv", "xlsx"]);
      expect(t.columns.length, t.code).toBeGreaterThan(0);
      expect(new Set(t.columns.map((c) => c.name)).size, `${t.code} column names are unique`).toBe(t.columns.length);
      for (const c of t.columns) {
        expect(c.name, t.code).toMatch(/^[a-z][a-z0-9_]*$/);
        expect(typeof c.type === "string" && c.type.length > 0 && c.type === c.type.toLowerCase(), `${t.code}.${c.name} type`).toBe(true);
        expect(typeof c.required, `${t.code}.${c.name} required`).toBe("boolean");
        expect(c.help.en.length, `${t.code}.${c.name} help.en`).toBeGreaterThan(0);
        expect(c.help.ar.length, `${t.code}.${c.name} help.ar`).toBeGreaterThan(0);
      }
      expect(t.columns.some((c) => c.required), `${t.code} has required columns`).toBe(true);
    }
    for (const q of ["?format=csv", "?bogus=1"]) {
      const bad = await admin.get(apiUrl(`${R}${q}`));
      expect(bad.status(), q).toBe(400);
      expect(await bad.json(), q).toMatchObject({ error: "validation_failed", fields: [{ field: "query" }] });
    }
  });

  test("E2E-LWV3-MIG-03 download csv (default and format=csv) and xlsx of every template: fixed ASCII file name, content types, header-only content that matches the list", async () => {
    expect(templates.length, "MIG-02 ran first (serial)").toBe(CODES.length);
    for (const t of templates) {
      const header = t.columns.map((c) => c.name).join(",") + "\n";
      for (const q of ["", "?format=csv"]) {
        const r = await admin.get(apiUrl(`${R}/${t.code}${q}`));
        expect(r.status(), `${t.code}${q}`).toBe(200);
        hardened(r);
        expect(r.headers()["content-type"], `${t.code}${q}`).toBe(CSV_TYPE);
        expect(r.headers()["content-disposition"], `${t.code}${q}`).toBe(`attachment; filename="${t.code}-v${t.version}.csv"`);
        const body = await r.body();
        expect(body.subarray(0, 3).equals(Buffer.from([0xef, 0xbb, 0xbf])), `${t.code} csv has no BOM`).toBe(false);
        expect(body.toString("utf8"), `${t.code} csv is the header line only`).toBe(header);
      }
      const x = await admin.get(apiUrl(`${R}/${t.code}?format=xlsx`));
      expect(x.status(), `${t.code} xlsx`).toBe(200);
      hardened(x);
      expect(x.headers()["content-type"]).toBe(XLSX_TYPE);
      expect(x.headers()["content-disposition"]).toBe(`attachment; filename="${t.code}-v${t.version}.xlsx"`);
      const bytes = await x.body();
      expect(bytes.length, `${t.code} xlsx size`).toBeGreaterThan(100);
      expect(bytes.subarray(0, 2).toString("latin1"), `${t.code} xlsx is a zip package`).toBe("PK");
    }
  });

  test("E2E-LWV3-MIG-04 download refusals: an unknown, wrong-case or over-long code is 404 template_not_found and is never echoed; a bad, empty, wrong-case or repeated format and any other query key is 400", async () => {
    const notFound = ["not_a_template", "OPENING_STOCK", "Opening_Stock", "opening_stock%20", "x".repeat(300)];
    for (const code of notFound) {
      const r = await admin.get(apiUrl(`${R}/${code}`));
      expect(r.status(), code.slice(0, 40)).toBe(404);
      const text = await r.text();
      expect(JSON.parse(text), code.slice(0, 40)).toMatchObject({ error: "template_not_found" });
      expect(text.toLowerCase(), "the code is never echoed").not.toContain(code.toLowerCase().replace("%20", " ").trim());
    }
    // an unknown code is judged before the format (404 wins over 400)
    expect((await admin.get(apiUrl(`${R}/not_a_template?format=pdf`))).status()).toBe(404);
    for (const q of ["format=pdf", "format=", "format=CSV", "format=csv&format=xlsx"]) {
      const r = await admin.get(apiUrl(`${R}/opening_stock?${q}`));
      expect(r.status(), q).toBe(400);
      expect(await r.json(), q).toMatchObject({ error: "validation_failed", fields: [{ field: "format" }] });
      hardened(r);
    }
    for (const q of ["bogus=1", "format=csv&bogus=1"]) {
      const r = await admin.get(apiUrl(`${R}/opening_stock?${q}`));
      expect(r.status(), q).toBe(400);
      expect(await r.json(), q).toMatchObject({ error: "validation_failed", fields: [{ field: "query" }] });
    }
  });
});
