import { randomUUID } from "node:crypto";
import type { APIRequestContext, APIResponse } from "@playwright/test";
import { API_HEADERS, apiContext, apiUrl, expect, selectCompany, signInApi, state, test } from "../support";

/**
 * E2E-LWV3 operational reports (readiness R7 inter-branch clearing, R8 numbering register, R9 branch / cost-centre summary, R10 tax report), through the REAL API.
 * Sources: docs/strategy/v4/V4-ENDPOINT-READINESS-2026-12-15.md, docs/strategy/v4/V4-E2E-TEST-ROLES-2026-12-15.md, docs/api-contracts/{inter-branch-clearing-balance,numbering-register,operational-reports}.md and the endpoint source.
 * The default Company Administrator holds company.ledgerreports.view, company.tax.view and company.numbering.view (no seeding needed); company.numbering.export is held by NO preset, so the export answer for the
 * administrator is 403 (asserted as the EXPECTED answer). The branch-scoped half uses an ordinary reader whose role carries company.ledgerreports.view at BRANCH scope only (a code the administrator holds, so the
 * real API creates it; nothing is seeded). Real-backend behaviour is NOT VERIFIED until the owner-machine run; this spec asserts only what the contracts and the source document.
 */
const FROM = "2026-01-01", TO = "2026-12-31";
const MONEY = /^-?\d+\.\d{4}$/;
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

async function assignRole(admin: APIRequestContext, userId: string, tag: string, permissions: string[], scope: "company" | "branch", scopeId?: string): Promise<string> {
  const role = await admin.post(apiUrl("/api/v1/access/roles"), { headers: API_HEADERS, data: { name: `E2E LWV3 ${tag} ${randomUUID().slice(0, 8)}`, permissions } });
  expect(role.status(), "create role").toBe(201);
  const { id: roleId } = await role.json() as { id: string };
  const assignment = await admin.post(apiUrl("/api/v1/access/assignments"), { headers: API_HEADERS, data: scopeId ? { userId, roleId, scope, scopeId } : { userId, roleId, scope } });
  expect(assignment.status(), "assign role").toBe(201);
  return roleId;
}

/** Password sign-in of an ordinary (non-privileged, not MFA-mandatory) reader; the company is selected only when asked (a session starts without one: routes answer 409 company_not_selected). */
async function signInReader(r: { login: string; password: string }, selectCompanyA: boolean): Promise<APIRequestContext> {
  const api = await apiContext();
  const login = await api.post(apiUrl("/api/v1/auth/login"), { headers: API_HEADERS, data: { login: r.login, password: r.password, client: "web" } });
  expect(login.status(), "reader password step").toBe(200);
  if (selectCompanyA) expect((await selectCompany(api, state.companyA.id)).status(), "select company A").toBe(200);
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

test.describe.serial("E2E-LWV3-OP operational reports R7-R10", () => {
  let admin: APIRequestContext, branchReader: APIRequestContext, noCompany: APIRequestContext;
  let branchId = "", accountId = "";

  test.beforeAll(async () => {
    test.setTimeout(180_000);
    admin = await signedAdmin();
    await ensureBaseCurrency(admin);
    const branches = await admin.get(apiUrl("/api/v1/company/branches"));
    expect(branches.status(), "list branches").toBe(200);
    const list = (await branches.json()).branches as { id: string; isMain: boolean }[];
    branchId = (list.find((b) => b.isMain) ?? list[0])?.id ?? "";
    expect(branchId, "fixture branch").toBeTruthy();
    const accounts = await admin.get(apiUrl("/api/v1/company/accounts"));
    expect(accounts.status(), "list accounts").toBe(200);
    accountId = ((await accounts.json()).accounts as { id: string; isActive?: boolean }[]).find((a) => a.isActive !== false)?.id ?? "";
    expect(accountId, "fixture account").toBeTruthy();
    const reader = await createReader(admin, "ledger");
    await assignRole(admin, reader.userId, "Ledger branch reader", ["company.ledgerreports.view"], "branch", branchId);
    branchReader = await signInReader(reader, true);
    noCompany = await signInReader(reader, false);
  });
  test.afterAll(async () => { await Promise.all([admin?.dispose(), branchReader?.dispose(), noCompany?.dispose()]); });

  test("E2E-LWV3-OP-01 R7 inter-branch clearing balance: 401 without a session, strict validation, exact decimal strings for the administrator", async () => {
    const path = (q: string) => apiUrl(`/api/v1/company/inter-branch/clearing-balance?${q}`);
    const anon = await apiContext();
    try { expect((await anon.get(path(`from=${FROM}&to=${TO}&accountIds=${accountId}`))).status()).toBe(401); } finally { await anon.dispose(); }

    const unknownKey = await admin.get(path(`from=${FROM}&to=${TO}&accountIds=${accountId}&companyId=${state.companyA.id}`));
    expect(unknownKey.status(), "a client company is never authority (unknown key)").toBe(400);
    expect(await unknownKey.json()).toMatchObject({ error: "validation_failed", fields: [{ field: "query", code: "invalid" }] });
    const noAccounts = await admin.get(path(`from=${FROM}&to=${TO}`));
    expect(noAccounts.status()).toBe(400);
    expect(await noAccounts.json()).toMatchObject({ error: "validation_failed", fields: [{ field: "accountIds", code: "required" }] });
    const badId = await admin.get(path(`from=${FROM}&to=${TO}&accountIds=not-a-guid`));
    expect(badId.status()).toBe(400);
    expect(await badId.json()).toMatchObject({ fields: [{ field: "accountIds", code: "invalid" }] });
    const noFrom = await admin.get(path(`to=${TO}&accountIds=${accountId}`));
    expect(noFrom.status()).toBe(400);
    expect(await noFrom.json()).toMatchObject({ fields: [{ field: "from", code: "required" }] });
    const unknownAccount = await admin.get(path(`from=${FROM}&to=${TO}&accountIds=${randomUUID()}`));
    expect(unknownAccount.status(), "an unknown account is indistinguishable from an inactive or foreign one").toBe(400);
    expect(await unknownAccount.json()).toMatchObject({ fields: [{ field: "accountIds", code: "account_not_found" }] });

    const ok = await admin.get(path(`from=${FROM}&to=${TO}&accountIds=${accountId}`));
    expect(ok.status()).toBe(200);
    noStore(ok);
    const body = await ok.json() as { from: string; to: string; partialScope: boolean; accounts: { accountId: string; total: string; byBranch: { net: string }[] }[]; noActivityAccounts: string[] };
    expect(body).toMatchObject({ from: FROM, to: TO, partialScope: false });
    expect(Array.isArray(body.accounts) && Array.isArray(body.noActivityAccounts)).toBe(true);
    // every requested account appears either with activity (per currency) or as a no-activity account
    expect([...body.accounts.map((a) => a.accountId), ...body.noActivityAccounts]).toContain(accountId);
    for (const a of body.accounts) { expect(a.total).toMatch(MONEY); for (const b of a.byBranch) expect(b.net).toMatch(MONEY); }
  });

  test("E2E-LWV3-OP-02 R8 numbering register and continuity summary: shape, strict validation, export 403 without company.numbering.export", async () => {
    const reg = (q = "") => apiUrl(`/api/v1/company/numbering-register${q}`);
    const sum = (q = "") => apiUrl(`/api/v1/company/numbering-register/summary${q}`);
    const anon = await apiContext();
    try {
      expect((await anon.get(reg())).status()).toBe(401);
      expect((await anon.get(sum())).status()).toBe(401);
    } finally { await anon.dispose(); }

    const list = await admin.get(reg());
    expect(list.status()).toBe(200);
    noStore(list);
    const page = await list.json() as { total: number; offset: number; limit: number; items: unknown[] };
    expect(page).toMatchObject({ offset: 0, limit: 50 });
    expect(typeof page.total).toBe("number");
    expect(Array.isArray(page.items)).toBe(true);

    const summary = await admin.get(sum());
    expect(summary.status()).toBe(200);
    noStore(summary);
    const groups = await summary.json() as { missingCap: number; groups: { docType: string; issued: number; voided: number; firstValueIsOne: boolean | null; missingValues: number[] }[] };
    expect(typeof groups.missingCap).toBe("number");
    expect(Array.isArray(groups.groups)).toBe(true);

    for (const [route, label] of [[reg, "register"], [sum, "summary"]] as const) {
      const unknown = await admin.get(route("?bogus=1"));
      expect(unknown.status(), `${label}: an unknown parameter is refused`).toBe(400);
      expect(await unknown.json()).toMatchObject({ error: "validation_failed", fields: [{ field: "bogus" }] });
      const badBranch = await admin.get(route("?branchId=not-a-guid"));
      expect(badBranch.status()).toBe(400);
      expect(await badBranch.json()).toMatchObject({ error: "validation_failed", fields: [{ field: "branchId", code: "invalid_value" }] });
      const repeated = await admin.get(route("?docType=a&docType=b"));
      expect(repeated.status(), `${label}: a repeated single-valued parameter is refused`).toBe(400);
      // company.numbering.export is in NO preset: the default administrator is refused every export, the expected answer (never a success)
      const csv = await admin.get(route("?format=csv"));
      expect(csv.status(), `${label}: csv export without company.numbering.export`).toBe(403);
      expect(await csv.json()).toMatchObject({ error: "forbidden" });
    }
    const badLimit = await admin.get(reg("?limit=abc"));
    expect(badLimit.status()).toBe(400);
    expect(await badLimit.json()).toMatchObject({ fields: [{ field: "limit", code: "invalid_value" }] });
  });

  test("E2E-LWV3-OP-03 R9 branch and cost-centre summary: exact decimal totals, required range, strict parameters", async () => {
    for (const kind of ["branch-summary", "cost-center-summary"]) {
      const path = (q: string) => apiUrl(`/api/v1/company/reports/${kind}?${q}`);
      const anon = await apiContext();
      try { expect((await anon.get(path(`from=${FROM}&to=${TO}`))).status(), `${kind} without a session`).toBe(401); } finally { await anon.dispose(); }
      const ok = await admin.get(path(`from=${FROM}&to=${TO}`));
      expect(ok.status(), kind).toBe(200);
      noStore(ok);
      const body = await ok.json() as { dimension: string; from: string; to: string; baseCurrency: string; totals: Record<string, string>; rows: unknown[] };
      expect(body).toMatchObject({ from: FROM, to: TO });
      expect(typeof body.dimension).toBe("string");
      expect(typeof body.baseCurrency).toBe("string");
      for (const k of ["opening", "debit", "credit", "closing"]) expect(body.totals[k], `${kind} totals.${k}`).toMatch(MONEY);
      expect(Array.isArray(body.rows)).toBe(true);
      const noRange = await admin.get(path(`from=${FROM}`));
      expect(noRange.status()).toBe(400);
      expect(await noRange.json()).toMatchObject({ error: "invalid_range" });
      const unknown = await admin.get(path(`from=${FROM}&to=${TO}&bogus=1`));
      expect(unknown.status()).toBe(400);
      expect(await unknown.json()).toMatchObject({ error: "invalid_request", fields: [{ field: "bogus", code: "invalid" }] });
      const badDate = await admin.get(path(`from=2026-13-40&to=${TO}`));
      expect(badDate.status()).toBe(400);
      expect(await badDate.json()).toMatchObject({ error: "invalid_request", fields: [{ field: "from" }] });
    }
  });

  test("E2E-LWV3-OP-04 R10 tax report: shape, strict parameters, 401 without a session", async () => {
    const path = (q: string) => apiUrl(`/api/v1/company/reports/tax-report?${q}`);
    const anon = await apiContext();
    try { expect((await anon.get(path(`from=${FROM}&to=${TO}`))).status()).toBe(401); } finally { await anon.dispose(); }
    const ok = await admin.get(path(`from=${FROM}&to=${TO}`));
    expect(ok.status()).toBe(200);
    noStore(ok);
    const body = await ok.json() as { from: string; to: string; includedDocuments: number; excludedDocumentIds: string[]; rows: unknown[]; totals: unknown[] };
    expect(body).toMatchObject({ from: FROM, to: TO });
    expect(typeof body.includedDocuments).toBe("number");
    expect(Array.isArray(body.excludedDocumentIds) && Array.isArray(body.rows) && Array.isArray(body.totals)).toBe(true);
    const unknown = await admin.get(path(`from=${FROM}&to=${TO}&bogus=1`));
    expect(unknown.status()).toBe(400);
    expect(await unknown.json()).toMatchObject({ error: "invalid_request" });
    const badDocType = await admin.get(path(`from=${FROM}&to=${TO}&docType=BAD%20TYPE`));
    expect(badDocType.status()).toBe(400);
    expect(await badDocType.json()).toMatchObject({ fields: [{ field: "docType" }] });
    expect((await admin.get(path(`to=${TO}`))).status()).toBe(400);
  });

  test("E2E-LWV3-OP-05 a branch-scoped ledger reader sees the reports of its branch; reports whose code it lacks answer 403 before any parameter is judged", async () => {
    const branchSummary = await branchReader.get(apiUrl(`/api/v1/company/reports/branch-summary?from=${FROM}&to=${TO}&branchId=${branchId}`));
    expect(branchSummary.status(), "branch-scoped company.ledgerreports.view reads its own branch").toBe(200);
    expect(await branchSummary.json()).toMatchObject({ from: FROM, to: TO });
    const clearing = await branchReader.get(apiUrl(`/api/v1/company/inter-branch/clearing-balance?from=${FROM}&to=${TO}&accountIds=${accountId}`));
    expect(clearing.status()).toBe(200);
    expect(typeof (await clearing.json()).partialScope).toBe("boolean");   // the value depends on how many branches the company has; the contract flags a limited view
    // the reader holds neither company.tax.view nor company.numbering.view: 403 first, even for a malformed request (403 precedes 400)
    const tax = await branchReader.get(apiUrl("/api/v1/company/reports/tax-report?bogus=1"));
    expect(tax.status()).toBe(403);
    expect(await tax.json()).toMatchObject({ error: "forbidden" });
    expect((await branchReader.get(apiUrl("/api/v1/company/numbering-register?bogus=1"))).status()).toBe(403);
    expect((await branchReader.get(apiUrl("/api/v1/company/numbering-register/summary?bogus=1"))).status()).toBe(403);
  });

  test("E2E-LWV3-OP-06 a session without a selected company is refused with 409 company_not_selected on the operational reports", async () => {
    for (const path of [
      `/api/v1/company/inter-branch/clearing-balance?from=${FROM}&to=${TO}&accountIds=${accountId}`,
      "/api/v1/company/numbering-register", "/api/v1/company/numbering-register/summary",
      `/api/v1/company/reports/branch-summary?from=${FROM}&to=${TO}`, `/api/v1/company/reports/cost-center-summary?from=${FROM}&to=${TO}`,
      `/api/v1/company/reports/tax-report?from=${FROM}&to=${TO}`,
    ]) {
      const r = await noCompany.get(apiUrl(path));
      expect(r.status(), path).toBe(409);
      expect(await r.json(), path).toMatchObject({ error: "company_not_selected" });
    }
  });
});
