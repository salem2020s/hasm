import { randomUUID } from "node:crypto";
import type { APIRequestContext, APIResponse } from "@playwright/test";
import { API_HEADERS, apiContext, apiUrl, createFixtureIdentity, expect, seedFixtureRolePermissions, selectCompany, signInApi, signInFixture, state, test } from "../support";

/**
 * E2E-LWV3 denials across the whole read side of the V4 report routes R1-R22 plus the aggregation route, through the REAL API: 401 without a session, 403 `forbidden` for the default Company Administrator on every
 * route whose permission is held by NO preset (the expected, correct answer, never shown as success), 403 BEFORE 400 (a malformed request by a non-holder learns nothing about the validation), 409
 * company_not_selected without a selected company, the gated print library (R18, R19) and report designs (R20, 501 only AFTER the 403 check) and the aggregation route
 * docs/api-contracts/aggregation.md. Sources: V4-ENDPOINT-READINESS section 1/2, V4-E2E-TEST-ROLES, the contracts and the endpoint source. company.printtemplates.design is not allowlisted, so R19 is covered for denial
 * only. Real-backend behaviour is NOT VERIFIED until the owner-machine run.
 */
const FROM = "2026-01-01", TO = "2026-12-31";
const id = () => randomUUID();
const noStore = (r: APIResponse) => expect(r.headers()["cache-control"] ?? "").toContain("no-store");

/** Every GET route R1-R22 (read side) with a syntactically valid request. */
const READ_ROUTES: [string, string][] = [
  ["R1", `/api/v1/company/receivables/statement?kind=receivable&partyId=${id()}&currency=USD&from=${FROM}&to=${TO}`],
  ["R2", "/api/v1/company/receivables/ageing/export?kind=receivable&format=csv"],
  ["R3", `/api/v1/company/document-reports/movement?family=sales&from=${FROM}&to=${TO}`],
  ["R4", `/api/v1/company/document-reports/daily-transactions?from=${FROM}&to=${TO}`],
  ["R5", `/api/v1/company/commercial-documents/${id()}/flow`],
  ["R6", "/api/v1/company/commercial-reconciliation"],
  ["R7", `/api/v1/company/inter-branch/clearing-balance?from=${FROM}&to=${TO}&accountIds=${id()}`],
  ["R8", "/api/v1/company/numbering-register"],
  ["R8s", "/api/v1/company/numbering-register/summary"],
  ["R9", `/api/v1/company/reports/branch-summary?from=${FROM}&to=${TO}`],
  ["R9c", `/api/v1/company/reports/cost-center-summary?from=${FROM}&to=${TO}`],
  ["R10", `/api/v1/company/reports/tax-report?from=${FROM}&to=${TO}`],
  ["R11", "/api/v1/company/stock-tracking/reports/balances"],
  ["R11e", "/api/v1/company/stock-tracking/reports/expiry-register"],
  ["R11t", `/api/v1/company/stock-tracking/reports/trace?kind=lot&itemId=${id()}&lotCode=L1`],
  ["R12", "/api/v1/company/stock-balances/valuation?format=csv"],
  ["R13", "/api/v1/company/cheques/report?format=csv"],
  ["R14", `/api/v1/company/bank-reconciliation/accounts/${id()}/report`],
  ["R15", `/api/v1/company/receivables/documents/${id()}/allocations`],
  ["R15s", `/api/v1/company/receivables/allocation-suggestion?sourceKind=cash_voucher&sourceId=${id()}&sourceOpenAmount=1`],
  ["R15a", `/api/v1/company/receivables/allocations/${id()}`],
  ["R16u", `/api/v1/company/bank-reconciliation/accounts/${id()}/statement-lines/unmatched`],
  ["R16d", `/api/v1/company/bank-reconciliation/accounts/${id()}/difference`],
  ["R16s", `/api/v1/company/bank-reconciliation/accounts/${id()}/suggestions`],
  ["R16f", "/api/v1/company/bank-reconciliation/flags"],
  ["R16r", `/api/v1/company/bank-reconciliation/sessions/${id()}`],
  ["R17", `/api/v1/company/recurring/templates/${id()}/runs`],
  ["R17r", `/api/v1/company/recurring/runs/${id()}`],
  ["R18", "/api/v1/company/print/templates"],
  ["R19", "/api/v1/company/print/standard-templates"],
  ["R19t", "/api/v1/company/print/standard-templates/invoice/a4/en"],
  ["R20", "/api/v1/company/report-designer/designs"],
  ["R21", "/api/v1/company/inbox/alerts?source=cheque_due"],
  ["R22o", "/api/v1/company/receivables/open-items?kind=receivable"],
  ["R22a", "/api/v1/company/receivables/ageing?kind=receivable"],
  ["R22c", "/api/v1/company/cheques"],
  ["R22d", "/api/v1/company/cheques/due-soon"],
  ["R22g", `/api/v1/company/cheques/${id()}`],
];

/** Routes whose permission NO preset holds: the default Company Administrator is refused (R3, R4, R5, R7-R10 and R21 are held by the administrator and covered elsewhere; R3/R4/R8 exports are 403 in their own specs). */
const NO_PRESET = new Set(["R1", "R2", "R6", "R11", "R11e", "R11t", "R12", "R13", "R14", "R15", "R15s", "R15a", "R16u", "R16d", "R16s", "R16f", "R16r", "R17", "R17r", "R18", "R19", "R19t", "R20", "R22o", "R22a", "R22c", "R22d", "R22g"]);

/** The same routes, malformed: a non-holder must still get 403 (the permission is judged before any parameter). */
const MALFORMED: [string, string][] = [
  ["R1", "/api/v1/company/receivables/statement?kind=bogus"], ["R2", "/api/v1/company/receivables/ageing/export?kind=bogus&bogus=1"], ["R6", "/api/v1/company/commercial-reconciliation?asOf=bogus"],
  ["R11", "/api/v1/company/stock-tracking/reports/balances?kind=bogus"], ["R11t", "/api/v1/company/stock-tracking/reports/trace?kind=bogus"], ["R12", "/api/v1/company/stock-balances/valuation?asOf=bogus"],
  ["R13", "/api/v1/company/cheques/report?state=bogus"], ["R14", `/api/v1/company/bank-reconciliation/accounts/${id()}/report?bogus=1`],
  ["R15", "/api/v1/company/receivables/documents/not-a-guid/allocations"], ["R15a", "/api/v1/company/receivables/allocations/not-a-guid"],
  ["R16u", `/api/v1/company/bank-reconciliation/accounts/${id()}/statement-lines/unmatched?limit=0`], ["R16s", `/api/v1/company/bank-reconciliation/accounts/${id()}/suggestions?maxGroupSize=99`],
  ["R17", `/api/v1/company/recurring/templates/${id()}/runs?limit=0`], ["R18", "/api/v1/company/print/templates?bogus=1"], ["R19", "/api/v1/company/print/standard-templates?bogus=1"],
  ["R20", "/api/v1/company/report-designer/designs?bogus=1"], ["R22o", "/api/v1/company/receivables/open-items?limit=abc"], ["R22c", "/api/v1/company/cheques?bogus=1"],
];

/** The routes that resolve the actor first (ResolveActor): a session without a company answers 409 before any permission or parameter. */
const COMPANY_FIRST = ["R1", "R2", "R3", "R4", "R5", "R6", "R7", "R8", "R8s", "R9", "R9c", "R10", "R11", "R11e", "R11t", "R12", "R13", "R15", "R15s", "R15a", "R21", "R22o", "R22a", "R22c", "R22d", "R22g"];

async function signedAdmin(): Promise<APIRequestContext> {
  const api = await apiContext();
  await signInApi(api, "admin");
  expect((await selectCompany(api, state.companyA.id)).status(), "select company A").toBe(200);
  return api;
}

/** Idempotent, as e2e-010/e2e-013: the harness applies only the chart template, so a run of this file alone has no base currency (aggregation answers 409 base_currency_not_set). Same route, code and guard. */
async function ensureBaseCurrency(admin: APIRequestContext): Promise<void> {
  const listed = await admin.get(apiUrl("/api/v1/company/currencies"));
  expect(listed.status(), "list currencies").toBe(200);
  const cur = await listed.json() as { baseCurrencySelected: boolean; currencies: { code: string; revision: number }[] };
  if (cur.baseCurrencySelected) return;
  const sar = cur.currencies.find((c) => c.code === "SAR");
  const set = await admin.put(apiUrl("/api/v1/company/currencies/SAR"), { headers: { ...API_HEADERS, "if-match": `"${sar?.revision ?? 0}"` }, data: { enabled: true, isBase: true } });
  expect(set.status(), `set base currency: ${await set.text()}`).toBeLessThan(300);
}

test.describe.serial("E2E-LWV3-DEN denials of the V4 report routes and the aggregation route", () => {
  let admin: APIRequestContext, printer: APIRequestContext, designer: APIRequestContext, noCompany: APIRequestContext;

  test.beforeAll(async () => {
    test.setTimeout(300_000);   // one TOTP enrolment and one second-factor sign-in (report designer identity) plus the administrator sign-in
    admin = await signedAdmin();
    await ensureBaseCurrency(admin);
    const grant = async (userId: string, tag: string, seed: string[]) => {
      const role = await admin.post(apiUrl("/api/v1/access/roles"), { headers: API_HEADERS, data: { name: `E2E LWV3 ${tag} ${randomUUID().slice(0, 8)}`, permissions: ["company.branches.view"] } });
      expect(role.status(), "create role").toBe(201);
      const { id: roleId } = await role.json() as { id: string };
      expect((await admin.post(apiUrl("/api/v1/access/assignments"), { headers: API_HEADERS, data: { userId, roleId, scope: "company" } })).status(), "assign role").toBe(201);
      await seedFixtureRolePermissions(roleId, seed);   // company scope: printtemplates and reportdesigner are COMPANY-scope resources
    };
    // print library holder: company.printtemplates.print is not privileged by resource (no authenticator needed)
    const login = `lwv3-print-${randomUUID().slice(0, 8)}`, password = `T5!${randomUUID()}Q`;
    const created = await admin.post(apiUrl("/api/v1/admin/users"), { headers: API_HEADERS, data: { login, password, displayName: "LWV3 print reader", isIdentityAdministrator: false } });
    expect(created.status(), "create print reader").toBe(201);
    const createdBody = await created.json();
    expect((await admin.post(apiUrl("/api/v1/access/members"), { headers: API_HEADERS, data: { login } })).status()).toBe(201);
    await grant((createdBody.user?.id ?? createdBody.id) as string, "Print reader", ["company.printtemplates.print"]);
    printer = await apiContext();
    expect((await printer.post(apiUrl("/api/v1/auth/login"), { headers: API_HEADERS, data: { login, password, client: "web" } })).status(), "print reader password step").toBe(200);
    expect((await selectCompany(printer, state.companyA.id)).status()).toBe(200);
    // report designer holder: company.reportdesigner.run is privileged by resource: enrolled identity (order: enrol, role, assignment, seed, sign in)
    const identity = await createFixtureIdentity(admin, "reportdesigner");
    await grant(identity.userId, "Report designer runner", ["company.reportdesigner.run"]);
    designer = await apiContext();
    await signInFixture(designer, identity);
    expect((await selectCompany(designer, state.companyA.id)).status()).toBe(200);
    // a plain member signed in WITHOUT a company (the seeded "nobody": no role, no second factor)
    noCompany = await apiContext();
    await signInApi(noCompany, "nobody");
  });
  test.afterAll(async () => { await Promise.all([admin?.dispose(), printer?.dispose(), designer?.dispose(), noCompany?.dispose()]); });

  test("E2E-LWV3-DEN-01 every read route R1-R22 answers 401 without a session", async () => {
    const anon = await apiContext();
    try {
      for (const [rid, path] of READ_ROUTES) expect((await anon.get(apiUrl(path))).status(), `${rid} ${path}`).toBe(401);
    } finally { await anon.dispose(); }
  });

  test("E2E-LWV3-DEN-02 the default Company Administrator gets 403 forbidden on every route whose permission no preset holds (expected answer, not a defect)", async () => {
    for (const [rid, path] of READ_ROUTES.filter(([r]) => NO_PRESET.has(r))) {
      const r = await admin.get(apiUrl(path));
      expect(r.status(), `${rid} ${path}`).toBe(403);
      expect(await r.json(), `${rid} body`).toMatchObject({ error: "forbidden" });
    }
  });

  test("E2E-LWV3-DEN-03 403 precedes 400: a malformed request by a non-holder is refused with 403 and reveals nothing about the validation", async () => {
    for (const [rid, path] of MALFORMED) {
      const r = await admin.get(apiUrl(path));
      expect(r.status(), `${rid} ${path}`).toBe(403);
      expect(await r.json(), `${rid} body`).toMatchObject({ error: "forbidden" });
    }
  });

  test("E2E-LWV3-DEN-04 R18 print library and R19 standard templates: administrator 403, print holder reads R18 but R19 stays 403 (needs the non-seedable company.printtemplates.design)", async () => {
    const list = await printer.get(apiUrl("/api/v1/company/print/templates"));
    expect(list.status(), "company.printtemplates.print opens the library").toBe(200);
    expect(Array.isArray((await list.json()).items)).toBe(true);
    const bad = await printer.get(apiUrl("/api/v1/company/print/templates?bogus=1"));
    expect(bad.status()).toBe(400);
    // the standard templates need the DESIGN permission, which cannot be seeded (it authorizes writes): denial only
    for (const path of ["/api/v1/company/print/standard-templates", "/api/v1/company/print/standard-templates/invoice/a4/en", "/api/v1/company/print/standard-templates?bogus=1"]) {
      const r = await printer.get(apiUrl(path));
      expect(r.status(), `print holder ${path}`).toBe(403);
      expect(await r.json()).toMatchObject({ error: "forbidden" });
    }
  });

  test("E2E-LWV3-DEN-05 R20 report designs: 403 first for a non-holder, a seeded reportdesigner.run holder gets 501 report_designer_not_enabled (no design store registered; gated, NOT a success)", async () => {
    for (const path of ["/api/v1/company/report-designer/designs", "/api/v1/company/report-designer/designs?bogus=1"]) {
      const r = await admin.get(apiUrl(path));
      expect(r.status(), `administrator ${path}`).toBe(403);
      expect(await r.json()).toMatchObject({ error: "forbidden" });
    }
    const gated = await designer.get(apiUrl("/api/v1/company/report-designer/designs"));
    expect(gated.status(), "the holder passes the permission check and meets the missing design store").toBe(501);
    expect(await gated.json()).toMatchObject({ error: "report_designer_not_enabled" });
    noStore(gated);
    // a run permission does not open the print library or the receivables routes
    expect((await designer.get(apiUrl("/api/v1/company/print/templates"))).status()).toBe(403);
    expect((await designer.get(apiUrl("/api/v1/company/cheques"))).status()).toBe(403);
  });

  test("E2E-LWV3-DEN-06 a session without a selected company answers 409 company_not_selected before any permission or parameter check", async () => {
    for (const [rid, path] of READ_ROUTES.filter(([r]) => COMPANY_FIRST.includes(r))) {
      const r = await noCompany.get(apiUrl(path));
      expect(r.status(), `${rid} ${path}`).toBe(409);
      expect(await r.json(), `${rid} body`).toMatchObject({ error: "company_not_selected" });
    }
  });

  test("E2E-LWV3-DEN-07 aggregation trial balance: 401 without a session, strict validation order, exact decimal strings and hasPartialScope for the administrator, export not enabled", async () => {
    const path = (q: string) => apiUrl(`/api/v1/aggregation/trial-balance${q}`);
    const anon = await apiContext();
    try { expect((await anon.get(path(`?from=${FROM}&to=${TO}`))).status()).toBe(401); } finally { await anon.dispose(); }

    // a client-supplied company is never authority (unknown key), decided before the range
    const company = await admin.get(path(`?from=${FROM}&to=${TO}&companyId=${state.companyA.id}`));
    expect(company.status()).toBe(400);
    expect(await company.json()).toMatchObject({ error: "invalid_request" });
    for (const q of ["", `?from=${FROM}`, `?to=${TO}`]) {
      const r = await admin.get(path(q));
      expect(r.status(), `range ${q || "missing"}`).toBe(400);
      expect(await r.json()).toMatchObject({ error: "invalid_range" });
    }
    // the export of the aggregation is not enabled (DATA-04): fail closed BEFORE the range and before any company is read
    for (const q of [`?from=${FROM}&to=${TO}&format=csv`, "?format=xlsx", `?from=${FROM}&to=${TO}&lang=en`]) {
      const r = await admin.get(path(q));
      expect(r.status(), `export ${q}`).toBe(501);
      expect(await r.json()).toMatchObject({ error: "aggregation_export_not_enabled" });
    }

    const ok = await admin.get(path(`?from=${FROM}&to=${TO}`));
    expect(ok.status(), "the administrator holds company.ledgerreports.view in company A").toBe(200);
    noStore(ok);
    const body = await ok.json() as { from: string; to: string; baseCurrency: string; hasPartialScope: boolean; totals: Record<string, string>; companies: { companyId: string; baseCurrency: string; isPartialScope: boolean; totals: Record<string, string> }[] };
    expect(body).toMatchObject({ from: FROM, to: TO });
    expect(typeof body.hasPartialScope).toBe("boolean");
    expect(typeof body.baseCurrency).toBe("string");
    for (const k of ["opening", "debit", "credit", "closing"]) expect(body.totals[k], `totals.${k}`).toMatch(/^-?\d+\.\d{4}$/);
    expect(body.companies.map((c) => c.companyId)).toContain(state.companyA.id);
    for (const c of body.companies) { expect(typeof c.isPartialScope).toBe("boolean"); for (const k of ["opening", "debit", "credit", "closing"]) expect(c.totals[k]).toMatch(/^-?\d+\.\d{4}$/); }
  });
});
