import { randomUUID } from "node:crypto";
import type { APIRequestContext, APIResponse } from "@playwright/test";
import { API_HEADERS, apiContext, apiUrl, createFixtureIdentity, expect, seedFixtureRolePermissions, selectCompany, signInApi, signInFixture, state, test } from "../support";

/**
 * E2E-LWV3 stock and receivables reports (readiness R11 stock tracking, R12 valuation export, R13 cheque report, R1 receivables statement, R2 ageing export, R22 open items / ageing / cheques, R14 bank reconciliation
 * report, R6 commercial reconciliation), through the REAL API. Every code below is held by NO preset (stockbalance.view excepted), so the default Company Administrator is asserted as 403 `forbidden` (the expected
 * answer) and the authorized half uses roles built per docs/strategy/v4/V4-E2E-TEST-ROLES-2026-12-15.md: real role + real assignment (scope rules: cheques/receivables BRANCH, stockbalance WAREHOUSE, stocktracking and
 * reconciliation COMPANY), then seedFixtureRolePermissions of ONLY allowlisted codes. stocktracking.* and reconciliation.* are privileged by resource: those readers are enrolled identities, created BEFORE the role is
 * assigned and seeded (createFixtureIdentity -> role -> assignment -> seed -> signInFixture with a real second factor). A 501 is asserted as the gated answer, never as success.
 * Not covered (needs data or a non-seedable code): file content of the ageing/cheque exports beyond type and headers, tracking rows, bank reconciliation exports (needs company.reconciliation.export plus a bank account),
 * statement data (no IStatementEntrySource in production). Real-backend behaviour is NOT VERIFIED until the owner-machine run.
 */
const FROM = "2026-01-01", TO = "2026-12-31";
const noStore = (r: APIResponse) => expect(r.headers()["cache-control"] ?? "").toContain("no-store");
const get = (api: APIRequestContext, path: string) => api.get(apiUrl(path));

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

/** Real role (codes the administrator holds) + real assignment, then the test-only seeding of the catalogue-only codes. Seed BEFORE the first authorized call. */
async function assignRole(admin: APIRequestContext, userId: string, tag: string, permissions: string[], seed: string[], scope: "company" | "branch" | "warehouse", scopeId?: string): Promise<string> {
  const role = await admin.post(apiUrl("/api/v1/access/roles"), { headers: API_HEADERS, data: { name: `E2E LWV3 ${tag} ${randomUUID().slice(0, 8)}`, permissions } });
  expect(role.status(), "create role").toBe(201);
  const { id: roleId } = await role.json() as { id: string };
  const assignment = await admin.post(apiUrl("/api/v1/access/assignments"), { headers: API_HEADERS, data: scopeId ? { userId, roleId, scope, scopeId } : { userId, roleId, scope } });
  expect(assignment.status(), "assign role").toBe(201);
  if (seed.length > 0) await seedFixtureRolePermissions(roleId, seed);
  return roleId;
}

async function signInReader(r: { login: string; password: string }): Promise<APIRequestContext> {
  const api = await apiContext();
  const login = await api.post(apiUrl("/api/v1/auth/login"), { headers: API_HEADERS, data: { login: r.login, password: r.password, client: "web" } });
  expect(login.status(), "reader password step").toBe(200);
  expect((await selectCompany(api, state.companyA.id)).status(), "select company A").toBe(200);
  return api;
}

/** An ENROLLED identity for a privileged-by-resource recipe: enrolment first (the user is not yet MFA-mandatory), then role, assignment, seeding, and a real second-factor sign-in. */
async function privilegedReader(admin: APIRequestContext, recipe: string, seed: string[]): Promise<APIRequestContext> {
  const identity = await createFixtureIdentity(admin, recipe);
  await assignRole(admin, identity.userId, `${recipe} reader`, ["company.branches.view"], seed, "company");
  const api = await apiContext();
  await signInFixture(api, identity);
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

test.describe.serial("E2E-LWV3-SR stock and receivables reports R1, R2, R6, R11-R14, R22", () => {
  let admin: APIRequestContext, ops: APIRequestContext, tracking: APIRequestContext, recon: APIRequestContext;

  test.beforeAll(async () => {
    test.setTimeout(420_000);   // two TOTP enrolments and two second-factor sign-ins (one 30 s step each at worst)
    admin = await signedAdmin();
    await ensureBaseCurrency(admin);
    const branches = await admin.get(apiUrl("/api/v1/company/branches"));
    expect(branches.status(), "list branches").toBe(200);
    const list = (await branches.json()).branches as { id: string; isMain: boolean }[];
    const branchId = (list.find((b) => b.isMain) ?? list[0])?.id ?? "";
    expect(branchId, "fixture branch").toBeTruthy();
    // a warehouse for the WAREHOUSE-scoped stockbalance grant: reuse an active one, else create one
    const warehouses = await admin.get(apiUrl("/api/v1/company/warehouses"));
    expect(warehouses.status(), "list warehouses").toBe(200);
    let warehouseId = ((await warehouses.json()).warehouses as { id: string; isActive: boolean }[]).find((w) => w.isActive)?.id ?? "";
    if (!warehouseId) {
      const made = await admin.post(apiUrl("/api/v1/company/warehouses"), { headers: API_HEADERS, data: { code: `LV3${randomUUID().replace(/-/g, "").slice(0, 4).toUpperCase()}`, branchId, nameEn: "LWV3 valuation warehouse", nameAr: "مستودع التقييم" } });
      expect(made.status(), `create warehouse: ${await made.text()}`).toBe(201);
      warehouseId = (await made.json()).id as string;
    }
    // ordinary reader: cheques + receivables at BRANCH scope, stockbalance view (real) + export (seeded) at WAREHOUSE scope; no authenticator needed (none of the codes is privileged)
    const reader = await createReader(admin, "stockrecv");
    await assignRole(admin, reader.userId, "Cheques and receivables reader", ["company.branches.view"], ["company.cheques.view", "company.receivables.view"], "branch", branchId);
    await assignRole(admin, reader.userId, "Stock valuation reader", ["company.stockbalance.view"], ["company.stockbalance.export"], "warehouse", warehouseId);
    ops = await signInReader(reader);
    tracking = await privilegedReader(admin, "stocktracking", ["company.stocktracking.view"]);
    recon = await privilegedReader(admin, "reconciliation", ["company.reconciliation.view"]);
  });
  test.afterAll(async () => { await Promise.all([admin?.dispose(), ops?.dispose(), tracking?.dispose(), recon?.dispose()]); });

  test("E2E-LWV3-SR-01 R11 stock tracking reports: 403 for the default administrator (even malformed), enrolled holder reads balances, expiry register and trace validation", async () => {
    const itemId = randomUUID();
    for (const p of ["balances", "expiry-register", `trace?kind=lot&itemId=${itemId}&lotCode=L1`, "balances?bogus=1", "balances?kind=bogus"]) {
      const r = await get(admin, `/api/v1/company/stock-tracking/reports/${p}`);
      expect(r.status(), `administrator ${p}`).toBe(403);
      expect(await r.json()).toMatchObject({ error: "forbidden" });
    }
    const balances = await get(tracking, "/api/v1/company/stock-tracking/reports/balances");
    expect(balances.status(), "enrolled holder of company.stocktracking.view").toBe(200);
    noStore(balances);
    const b = await balances.json() as { report: string; total: number; items: unknown[]; partialScope: boolean };
    expect(b).toMatchObject({ report: "balances", skip: 0, take: 50 });
    expect(typeof b.total).toBe("number");
    expect(Array.isArray(b.items) && typeof b.partialScope === "boolean").toBe(true);
    const register = await get(tracking, "/api/v1/company/stock-tracking/reports/expiry-register?state=expired");
    expect(register.status()).toBe(200);
    expect(await register.json()).toMatchObject({ report: "expiry_register" });

    const bad: [string, string, string][] = [
      ["balances?kind=bogus", "kind", "invalid_value"], ["balances?state=bogus", "state", "invalid_value"], ["balances?take=0", "take", "invalid_value"],
      ["balances?itemId=not-a-guid", "itemId", "invalid_value"], ["balances?bogus=1", "bogus", "invalid"],
      ["trace", "kind", "required"], [`trace?kind=lot`, "itemId", "required"], [`trace?kind=lot&itemId=${itemId}`, "lotCode", "required"],
      [`trace?kind=serial&itemId=${itemId}&lotCode=L1`, "lotCode", "not_applicable"],
    ];
    for (const [p, field, code] of bad) {
      const r = await get(tracking, `/api/v1/company/stock-tracking/reports/${p}`);
      expect(r.status(), p).toBe(400);
      expect(await r.json(), p).toMatchObject({ error: "validation_failed", fields: [{ field, code }] });
    }
    // a file also needs company.stockbalance.export per warehouse, which this identity lacks (none = 403)
    const csv = await get(tracking, "/api/v1/company/stock-tracking/reports/balances?format=csv");
    expect(csv.status(), "csv export without company.stockbalance.export").toBe(403);
  });

  test("E2E-LWV3-SR-02 R12 stock valuation export: 403 for the administrator (view without export), warehouse-scoped holder gets format_required, strict parameters and a csv file", async () => {
    for (const q of ["format=csv", "", "asOf=bogus"]) {
      const r = await get(admin, `/api/v1/company/stock-balances/valuation?${q}`);
      expect(r.status(), `administrator ?${q}`).toBe(403);
      expect(await r.json()).toMatchObject({ error: "forbidden" });
    }
    const noFormat = await get(ops, "/api/v1/company/stock-balances/valuation");
    expect(noFormat.status(), "the file-only route needs a format").toBe(400);
    expect(await noFormat.json()).toMatchObject({ error: "format_required" });
    const unknown = await get(ops, "/api/v1/company/stock-balances/valuation?format=csv&bogus=1");
    expect(unknown.status()).toBe(400);
    expect(await unknown.json()).toMatchObject({ error: "invalid_request", fields: [{ field: "bogus" }] });
    const badDate = await get(ops, "/api/v1/company/stock-balances/valuation?format=csv&asOf=2026-13-40");
    expect(badDate.status()).toBe(400);
    expect(await badDate.json()).toMatchObject({ error: "invalid_request", fields: [{ field: "asOf" }] });
    const csv = await get(ops, "/api/v1/company/stock-balances/valuation?format=csv");
    expect(csv.status(), "stockbalance.view + .export at warehouse scope").toBe(200);
    expect(csv.headers()["content-type"] ?? "").toContain("text/csv");
    noStore(csv);
    expect(csv.headers()["content-disposition"] ?? "").toContain("stock-valuation-");
  });

  test("E2E-LWV3-SR-03 R13 cheque report: 403 before 400 for a non-holder, holder gets format_required, strict state and a csv file", async () => {
    for (const q of ["format=csv", "", "state=bogus"]) {
      const r = await get(admin, `/api/v1/company/cheques/report?${q}`);
      expect(r.status(), `administrator ?${q}`).toBe(403);
      expect(await r.json()).toMatchObject({ error: "forbidden" });
    }
    const noFormat = await get(ops, "/api/v1/company/cheques/report");
    expect(noFormat.status()).toBe(400);
    expect(await noFormat.json()).toMatchObject({ error: "format_required" });
    const badState = await get(ops, "/api/v1/company/cheques/report?format=csv&state=bogus");
    expect(badState.status()).toBe(400);
    expect(await badState.json()).toMatchObject({ error: "invalid_request", fields: [{ field: "state" }] });
    expect((await get(ops, "/api/v1/company/cheques/report?format=csv&bogus=1")).status()).toBe(400);
    const csv = await get(ops, "/api/v1/company/cheques/report?format=csv&openOnly=true");
    expect(csv.status()).toBe(200);
    expect(csv.headers()["content-type"] ?? "").toContain("text/csv");
    noStore(csv);
    expect(csv.headers()["content-disposition"] ?? "").toContain("cheque-register-");
  });

  test("E2E-LWV3-SR-04 R1 receivables statement: the holder reaches the registration gate and gets 501 statement_source_not_registered (gated, NOT a success); non-holder 403; strict parameters", async () => {
    const party = randomUUID();
    const q = `kind=receivable&partyId=${party}&currency=USD&from=${FROM}&to=${TO}`;
    for (const extra of ["", "&format=csv", "bogus"]) {
      const r = await get(admin, `/api/v1/company/receivables/statement?${extra === "bogus" ? "kind=bogus" : q + extra}`);
      expect(r.status(), `administrator ${extra || "plain"}`).toBe(403);
    }
    // no statement entry source is registered in production (Q-PT-4): after permission and parameters the route answers 501 whatever the format
    for (const extra of ["", "&format=csv", "&format=xlsx"]) {
      const gated = await get(ops, `/api/v1/company/receivables/statement?${q}${extra}`);
      expect(gated.status(), `holder statement${extra}`).toBe(501);
      expect(await gated.json()).toMatchObject({ error: "statement_source_not_registered" });
    }
    const bad: [string, string][] = [
      [`kind=bogus&partyId=${party}&currency=USD&from=${FROM}&to=${TO}`, "kind"], [`kind=receivable&partyId=not-a-guid&currency=USD&from=${FROM}&to=${TO}`, "partyId"],
      [`kind=receivable&partyId=${party}&currency=US&from=${FROM}&to=${TO}`, "currency"], [`kind=receivable&partyId=${party}&from=${FROM}&to=${TO}`, "currency"],
      [`kind=receivable&partyId=${party}&currency=USD&to=${TO}`, "from"],
    ];
    for (const [query, field] of bad) {
      const r = await get(ops, `/api/v1/company/receivables/statement?${query}`);
      expect(r.status(), query).toBe(400);
      expect(await r.json(), query).toMatchObject({ error: "invalid_request", fields: [{ field }] });
    }
    expect((await get(ops, `/api/v1/company/receivables/statement?kind=receivable&partyId=${party}&currency=USD&from=${TO}&to=${FROM}`)).status(), "to before from").toBe(400);
    expect((await get(ops, `/api/v1/company/receivables/statement?${q}&bogus=1`)).status()).toBe(400);
  });

  test("E2E-LWV3-SR-05 R2 ageing export: 403 for the administrator, holder needs a format and a kind, csv file with the documented type", async () => {
    for (const q of ["kind=receivable&format=csv", "kind=bogus"]) {
      const r = await get(admin, `/api/v1/company/receivables/ageing/export?${q}`);
      expect(r.status(), `administrator ?${q}`).toBe(403);
    }
    const noFormat = await get(ops, "/api/v1/company/receivables/ageing/export?kind=receivable");
    expect(noFormat.status()).toBe(400);
    expect(await noFormat.json()).toMatchObject({ error: "format_required" });
    const noKind = await get(ops, "/api/v1/company/receivables/ageing/export?format=csv");
    expect(noKind.status()).toBe(400);
    expect(await noKind.json()).toMatchObject({ error: "invalid_request", fields: [{ field: "kind" }] });
    const badBuckets = await get(ops, "/api/v1/company/receivables/ageing/export?kind=payable&format=csv&buckets=a,b");
    expect(badBuckets.status()).toBe(400);
    expect(await badBuckets.json()).toMatchObject({ fields: [{ field: "buckets" }] });
    const csv = await get(ops, "/api/v1/company/receivables/ageing/export?kind=receivable&format=csv&asOf=2026-06-30");
    expect(csv.status()).toBe(200);
    expect(csv.headers()["content-type"] ?? "").toContain("text/csv");
    noStore(csv);
    expect(csv.headers()["content-disposition"] ?? "").toContain("receivable-ageing-2026-06-30");
  });

  test("E2E-LWV3-SR-06 R22 open items, ageing and cheques: the branch-scoped holder reads the documented shapes, the default administrator gets 403 on all of them", async () => {
    const paths = ["cheques", "cheques/due-soon", "receivables/open-items?kind=receivable", "receivables/ageing?kind=receivable", `cheques/${randomUUID()}`, "cheques?bogus=1", "receivables/open-items?limit=abc"];
    for (const p of paths) expect((await get(admin, `/api/v1/company/${p}`)).status(), `administrator ${p}`).toBe(403);

    const cheques = await get(ops, "/api/v1/company/cheques");
    expect(cheques.status()).toBe(200);
    noStore(cheques);
    const c = await cheques.json() as { items: unknown[]; total: number };
    expect(Array.isArray(c.items) && typeof c.total === "number").toBe(true);
    const due = await get(ops, "/api/v1/company/cheques/due-soon");
    expect(due.status()).toBe(200);
    expect(await due.json()).toMatchObject({ days: 7 });
    const detail = await get(ops, `/api/v1/company/cheques/${randomUUID()}`);
    expect(detail.status()).toBe(404);
    expect(await detail.json()).toMatchObject({ error: "cheque_not_found" });
    const open = await get(ops, "/api/v1/company/receivables/open-items?kind=receivable");
    expect(open.status()).toBe(200);
    expect(await open.json()).toMatchObject({ kind: "receivable" });
    const ageing = await get(ops, "/api/v1/company/receivables/ageing?kind=payable");
    expect(ageing.status()).toBe(200);
    const a = await ageing.json() as { kind: string; upperBoundsDays: number[]; rows: unknown[]; currencyTotals: unknown[] };
    expect(a).toMatchObject({ kind: "payable", upperBoundsDays: [30, 60, 90] });
    expect(Array.isArray(a.rows) && Array.isArray(a.currencyTotals)).toBe(true);
    for (const p of ["cheques?bogus=1", "cheques?state=bogus", "receivables/open-items?limit=abc"]) {
      const r = await get(ops, `/api/v1/company/${p}`);
      expect(r.status(), p).toBe(400);
      expect(await r.json(), p).toMatchObject({ error: "invalid_request" });
    }
  });

  test("E2E-LWV3-SR-07 R14 bank reconciliation report: 403 first for a non-holder, enrolled holder gets 404 bank_account_not_found for an unknown account, strict query, export 403 without company.reconciliation.export", async () => {
    const account = randomUUID();
    for (const q of ["", "?bogus=1", "?format=csv"]) {
      const r = await get(admin, `/api/v1/company/bank-reconciliation/accounts/${account}/report${q}`);
      expect(r.status(), `administrator ${q || "plain"}`).toBe(403);
      expect(await r.json()).toMatchObject({ error: "forbidden" });
    }
    const missing = await get(recon, `/api/v1/company/bank-reconciliation/accounts/${account}/report`);
    expect(missing.status(), "the disposable database holds no bank account").toBe(404);
    expect(await missing.json()).toMatchObject({ error: "bank_account_not_found" });
    noStore(missing);
    const unknown = await get(recon, `/api/v1/company/bank-reconciliation/accounts/${account}/report?bogus=1`);
    expect(unknown.status()).toBe(400);
    expect(await unknown.json()).toMatchObject({ error: "invalid_request", fields: [{ field: "bogus" }] });
    expect((await get(recon, `/api/v1/company/bank-reconciliation/accounts/${account}/report?sessionId=not-a-guid`)).status()).toBe(400);
    expect((await get(recon, `/api/v1/company/bank-reconciliation/accounts/${account}/report?format=zip`)).status()).toBe(400);
    const csv = await get(recon, `/api/v1/company/bank-reconciliation/accounts/${account}/report?format=csv`);
    expect(csv.status(), "view without the export code").toBe(403);
    expect(await csv.json()).toMatchObject({ error: "forbidden" });
  });

  test("E2E-LWV3-SR-08 R6 commercial reconciliation: 403 for the administrator even with a bad asOf, enrolled holder gets the section report and strict validation", async () => {
    for (const q of ["", "?asOf=2026-06-30", "?asOf=bogus", "?bogus=1"]) {
      const r = await get(admin, `/api/v1/company/commercial-reconciliation${q}`);
      expect(r.status(), `administrator ${q || "plain"}`).toBe(403);
      expect(await r.json()).toMatchObject({ error: "forbidden" });
    }
    const ok = await get(recon, "/api/v1/company/commercial-reconciliation?asOf=2026-06-30");
    expect(ok.status(), "company.reconciliation.view at company scope").toBe(200);
    noStore(ok);
    const body = await ok.json() as { asOf: string; complete: boolean; clean: boolean; sections: { name: string; implemented: boolean; findings: unknown[] }[] };
    expect(body.asOf).toBe("2026-06-30");
    expect(typeof body.complete === "boolean" && typeof body.clean === "boolean").toBe(true);
    expect(Array.isArray(body.sections)).toBe(true);
    for (const s of body.sections) { expect(typeof s.name).toBe("string"); expect(typeof s.implemented).toBe("boolean"); expect(Array.isArray(s.findings)).toBe(true); }
    const today = await get(recon, "/api/v1/company/commercial-reconciliation");
    expect(today.status(), "asOf defaults to today").toBe(200);
    const bad = await get(recon, "/api/v1/company/commercial-reconciliation?asOf=bogus");
    expect(bad.status()).toBe(400);
    expect(await bad.json()).toMatchObject({ error: "validation_failed", fields: [{ field: "asOf" }] });
    const unknown = await get(recon, "/api/v1/company/commercial-reconciliation?bogus=1");
    expect(unknown.status()).toBe(400);
    expect(await unknown.json()).toMatchObject({ error: "validation_failed", fields: [{ field: "bogus" }] });
  });
});
