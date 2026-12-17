import { randomUUID } from "node:crypto";
import type { APIRequestContext, APIResponse } from "@playwright/test";
import { API_HEADERS, apiContext, apiUrl, createFixtureIdentity, expect, seedFixtureRolePermissions, selectCompany, signInApi, signInFixture, state, test } from "../support";

/**
 * E2E-LWV3 operational routes (readiness R15 allocation read, R16 bank reconciliation workbench reads, R17 recurring runs read, R21 cheque due alerts) and the closed write routes next to them, through the REAL API.
 * Sources: V4-ENDPOINT-READINESS, V4-E2E-TEST-ROLES (recipes: reconciliation and recurring are enrolled identities because company.reconciliation.view and company.recurring.view are privileged by resource; receivables and
 * cheques are ordinary branch-scope codes), docs/api-contracts/{bank-reconciliation,recurring-documents,allocation-read,notification-center}.md and the endpoint source.
 * NOT COVERED HERE (component tests, never claimed): the statement import answers 200/201/409/413/415/501 (needs company.reconciliation.import, which is not seedable, and a configured statement store), the
 * workbench writes (open session, match, void, review, acknowledge), recurring retry 501 recurring_retry_not_available (needs company.recurring.retry, not seedable: this spec asserts the 403 a view-only caller gets)
 * and allocation write 501 allocation_writes_not_enabled (needs company.allocations.allocate, not seedable: this spec asserts the refusal of a caller without it). The disposable database holds no bank account, statement
 * line, recurring run or allocation, so the reads show the documented empty or not-found answers. Real-backend behaviour is NOT VERIFIED until the owner-machine run.
 */
const noStore = (r: APIResponse) => expect(r.headers()["cache-control"] ?? "").toContain("no-store");
const get = (api: APIRequestContext, path: string) => api.get(apiUrl(path));
const CSV = { ...API_HEADERS, "content-type": "text/csv" };

async function signedAdmin(): Promise<APIRequestContext> {
  const api = await apiContext();
  await signInApi(api, "admin");
  expect((await selectCompany(api, state.companyA.id)).status(), "select company A").toBe(200);
  return api;
}

/** Real role (a code the administrator holds) + real assignment, then the test-only seeding of the catalogue-only codes (before the first authorized call). */
async function assignRole(admin: APIRequestContext, userId: string, tag: string, seed: string[], scope: "company" | "branch", scopeId?: string): Promise<void> {
  const role = await admin.post(apiUrl("/api/v1/access/roles"), { headers: API_HEADERS, data: { name: `E2E LWV3 ${tag} ${randomUUID().slice(0, 8)}`, permissions: ["company.branches.view"] } });
  expect(role.status(), "create role").toBe(201);
  const { id: roleId } = await role.json() as { id: string };
  const assignment = await admin.post(apiUrl("/api/v1/access/assignments"), { headers: API_HEADERS, data: scopeId ? { userId, roleId, scope, scopeId } : { userId, roleId, scope } });
  expect(assignment.status(), "assign role").toBe(201);
  await seedFixtureRolePermissions(roleId, seed);
}

/** An ENROLLED identity (privileged-by-resource recipe): enrol first, then role, assignment, seeding and a real second-factor sign-in. */
async function privilegedReader(admin: APIRequestContext, recipe: string, seed: string[]): Promise<APIRequestContext> {
  const identity = await createFixtureIdentity(admin, recipe);
  await assignRole(admin, identity.userId, `${recipe} reader`, seed, "company");
  const api = await apiContext();
  await signInFixture(api, identity);
  expect((await selectCompany(api, state.companyA.id)).status(), "select company A").toBe(200);
  return api;
}

test.describe.serial("E2E-LWV3-OPS operational routes R15, R16, R17, R21 and the closed writes", () => {
  let admin: APIRequestContext, recon: APIRequestContext, recurring: APIRequestContext, ops: APIRequestContext;

  test.beforeAll(async () => {
    test.setTimeout(420_000);   // two TOTP enrolments and two second-factor sign-ins
    admin = await signedAdmin();
    const branches = await admin.get(apiUrl("/api/v1/company/branches"));
    expect(branches.status(), "list branches").toBe(200);
    const list = (await branches.json()).branches as { id: string; isMain: boolean }[];
    const branchId = (list.find((b) => b.isMain) ?? list[0])?.id ?? "";
    expect(branchId, "fixture branch").toBeTruthy();
    // ordinary reader: receivables and cheques view at BRANCH scope (not privileged: no authenticator)
    const login = `lwv3-ops-${randomUUID().slice(0, 8)}`, password = `T5!${randomUUID()}Q`;
    const created = await admin.post(apiUrl("/api/v1/admin/users"), { headers: API_HEADERS, data: { login, password, displayName: "LWV3 operations reader", isIdentityAdministrator: false } });
    expect(created.status(), "create reader").toBe(201);
    const body = await created.json();
    expect((await admin.post(apiUrl("/api/v1/access/members"), { headers: API_HEADERS, data: { login } })).status()).toBe(201);
    await assignRole(admin, (body.user?.id ?? body.id) as string, "Receivables and cheques reader", ["company.receivables.view", "company.cheques.view"], "branch", branchId);
    ops = await apiContext();
    expect((await ops.post(apiUrl("/api/v1/auth/login"), { headers: API_HEADERS, data: { login, password, client: "web" } })).status(), "reader password step").toBe(200);
    expect((await selectCompany(ops, state.companyA.id)).status()).toBe(200);
    recon = await privilegedReader(admin, "reconciliation", ["company.reconciliation.view"]);
    recurring = await privilegedReader(admin, "recurring", ["company.recurring.view"]);
  });
  test.afterAll(async () => { await Promise.all([admin?.dispose(), recon?.dispose(), recurring?.dispose(), ops?.dispose()]); });

  test("E2E-LWV3-OPS-01 statement import: 401 without a session, 403 for the administrator and for a view-only enrolled holder (company.reconciliation.import is not seedable); success answers are component-tested", async () => {
    const statements = (account: string) => apiUrl(`/api/v1/company/bank-reconciliation/accounts/${account}/statements`);
    const csv = "date,amount,reference\n2026-01-05,100.00,R1\n";
    const anon = await apiContext();
    try {
      const r = await anon.post(statements(randomUUID()), { headers: CSV, data: csv });
      expect(r.status(), "no session").toBe(401);
    } finally { await anon.dispose(); }
    // the permission is judged BEFORE the media type, the store probe and the body: a wrong content type and a malformed request still get 403 (never 415/413/501)
    for (const [who, api] of [["administrator", admin], ["view-only enrolled holder", recon]] as const) {
      const r = await api.post(statements(randomUUID()), { headers: CSV, data: csv });
      expect(r.status(), who).toBe(403);
      expect(await r.json(), who).toMatchObject({ error: "forbidden" });
      noStore(r);
      const wrongType = await api.post(statements(randomUUID()), { headers: { ...API_HEADERS, "content-type": "application/json" }, data: { rows: [] } });
      expect(wrongType.status(), `${who} with a wrong media type`).toBe(403);
      const withQuery = await api.post(`${statements(randomUUID())}?bogus=1`, { headers: CSV, data: csv });
      expect(withQuery.status(), `${who} with an unknown query key`).toBe(403);
    }
    // opening a session needs company.reconciliation.match (not seedable either): refused for the view-only holder
    const open = await recon.post(apiUrl(`/api/v1/company/bank-reconciliation/accounts/${randomUUID()}/sessions`), { headers: API_HEADERS });
    expect(open.status()).toBe(403);
  });

  test("E2E-LWV3-OPS-02 R16 workbench reads (enrolled company.reconciliation.view holder): unmatched lines, difference, suggestions, flags and session read show the documented empty and not-found answers", async () => {
    const account = randomUUID();
    const base = `/api/v1/company/bank-reconciliation/accounts/${account}`;
    const unmatched = await get(recon, `${base}/statement-lines/unmatched`);
    expect(unmatched.status(), "no statement lines exist for an unknown account").toBe(200);
    noStore(unmatched);
    expect(await unmatched.json()).toMatchObject({ items: [], total: 0, limit: 200, offset: 0 });
    const paged = await get(recon, `${base}/statement-lines/unmatched?limit=1000&offset=0`);
    expect(paged.status()).toBe(200);
    expect(await paged.json()).toMatchObject({ limit: 1000 });

    const difference = await get(recon, `${base}/difference`);
    expect(difference.status()).toBe(200);
    expect(Array.isArray((await difference.json()).items)).toBe(true);
    const suggestions = await get(recon, `${base}/suggestions?dateWindowDays=3&maxGroupSize=2&allowPartial=false`);
    expect(suggestions.status()).toBe(200);
    expect(Array.isArray((await suggestions.json()).items)).toBe(true);
    const flags = await get(recon, "/api/v1/company/bank-reconciliation/flags");
    expect(flags.status()).toBe(200);
    expect(await flags.json()).toMatchObject({ items: [], total: 0 });
    const flagsFor = await get(recon, `/api/v1/company/bank-reconciliation/flags?bankAccountId=${account}&onlyOpen=true`);
    expect(flagsFor.status()).toBe(200);

    const session = await get(recon, `/api/v1/company/bank-reconciliation/sessions/${randomUUID()}`);
    expect(session.status()).toBe(404);
    expect(await session.json()).toMatchObject({ error: "session_not_found" });

    const bad: [string, string][] = [
      [`${base}/statement-lines/unmatched?limit=0`, "limit"], [`${base}/statement-lines/unmatched?limit=1001`, "limit"], [`${base}/statement-lines/unmatched?offset=-1`, "limit"],
      [`${base}/statement-lines/unmatched?bogus=1`, "bogus"], [`${base}/difference?bogus=1`, "bogus"],
      [`${base}/suggestions?dateWindowDays=99`, "dateWindowDays"], [`${base}/suggestions?maxGroupSize=0`, "maxGroupSize"], [`${base}/suggestions?allowPartial=maybe`, "allowPartial"],
      ["/api/v1/company/bank-reconciliation/flags?bankAccountId=not-a-guid", "bankAccountId"], ["/api/v1/company/bank-reconciliation/flags?onlyOpen=maybe", "onlyOpen"],
    ];
    for (const [path, field] of bad) {
      const r = await get(recon, path);
      expect(r.status(), path).toBe(400);
      expect(await r.json(), path).toMatchObject({ error: "invalid_request", fields: [{ field }] });
    }
  });

  test("E2E-LWV3-OPS-03 R17 recurring runs read (enrolled company.recurring.view holder): empty ledger, run not found, strict query; the retry route refuses a view-only caller with 403 (501 recurring_retry_not_available needs the non-seedable retry code)", async () => {
    const runs = await get(recurring, `/api/v1/company/recurring/templates/${randomUUID()}/runs`);
    expect(runs.status()).toBe(200);
    noStore(runs);
    expect(await runs.json()).toMatchObject({ items: [], total: 0, limit: 50, offset: 0 });
    const filtered = await get(recurring, `/api/v1/company/recurring/templates/${randomUUID()}/runs?status=failed&limit=500&offset=0`);
    expect(filtered.status()).toBe(200);
    expect(await filtered.json()).toMatchObject({ limit: 500 });
    const run = await get(recurring, `/api/v1/company/recurring/runs/${randomUUID()}`);
    expect(run.status()).toBe(404);
    expect(await run.json()).toMatchObject({ error: "recurring_run_not_found" });
    for (const q of ["status=bogus", "limit=0", "limit=501", "offset=-1", "bogus=1"]) {
      const r = await get(recurring, `/api/v1/company/recurring/templates/${randomUUID()}/runs?${q}`);
      expect(r.status(), q).toBe(400);
      expect(await r.json(), q).toMatchObject({ error: "invalid_request" });
    }
    expect((await get(recurring, `/api/v1/company/recurring/runs/${randomUUID()}?bogus=1`)).status()).toBe(400);

    // retry: permission (company.recurring.retry, catalogue-only and not allowlisted) is judged first; the view-only holder and the administrator are refused, the answer is never a retry
    const retryPath = `/api/v1/company/recurring/runs/${randomUUID()}/retry`;
    const holder = await recurring.post(apiUrl(retryPath), { headers: API_HEADERS });
    expect(holder.status(), "view-only holder").toBe(403);
    expect(await holder.json()).toMatchObject({ error: "forbidden" });
    expect((await admin.post(apiUrl(retryPath), { headers: API_HEADERS })).status(), "default administrator").toBe(403);
    const anon = await apiContext();
    try { expect((await anon.post(apiUrl(retryPath), { headers: API_HEADERS })).status(), "no session").toBe(401); } finally { await anon.dispose(); }
  });

  test("E2E-LWV3-OPS-04 R15 allocation read (receivables.view holder): not-found and validation answers; the allocation write routes stay closed (refusal, never a success)", async () => {
    const documents = (id: string) => `/api/v1/company/receivables/documents/${id}/allocations`;
    const unknownDoc = await get(ops, documents(randomUUID()));
    expect(unknownDoc.status(), "an unknown document is indistinguishable from one the caller may not see").toBe(404);
    expect(await unknownDoc.json()).toMatchObject({ error: "not_found" });
    noStore(unknownDoc);
    const badDoc = await get(ops, documents("not-a-guid"));
    expect(badDoc.status()).toBe(400);
    expect(await badDoc.json()).toMatchObject({ error: "validation_failed", fields: [{ field: "documentId" }] });
    const one = await get(ops, `/api/v1/company/receivables/allocations/${randomUUID()}`);
    expect(one.status()).toBe(404);
    const badOne = await get(ops, "/api/v1/company/receivables/allocations/not-a-guid");
    expect(badOne.status()).toBe(400);
    expect(await badOne.json()).toMatchObject({ fields: [{ field: "id" }] });
    expect((await get(ops, `${documents(randomUUID())}?bogus=1`)).status()).toBe(400);
    const suggest: [string, string][] = [
      ["", "sourceKind"], ["?sourceKind=bogus", "sourceKind"], ["?sourceKind=cash_voucher", "sourceId"],
      [`?sourceKind=cash_voucher&sourceId=${randomUUID()}`, "sourceOpenAmount"], [`?sourceKind=cash_voucher&sourceId=${randomUUID()}&sourceOpenAmount=1&currency=US`, "currency"],
    ];
    for (const [q, field] of suggest) {
      const r = await get(ops, `/api/v1/company/receivables/allocation-suggestion${q}`);
      expect(r.status(), q).toBe(400);
      expect(await r.json(), q).toMatchObject({ error: "validation_failed", fields: [{ field }] });
    }

    // the four WRITE routes are closed (D-214): a caller without company.allocations.allocate / .unallocate.* (none is seedable) is refused with 403 or, for a target the caller cannot see, 404; 501
    // allocation_writes_not_enabled is reachable only past that guard and is component-tested
    const target = randomUUID();
    const writes: [string, unknown][] = [
      ["/api/v1/company/receivables/allocations", { direction: "receivable", sourceKind: "cash_voucher", sourceId: randomUUID(), targetDocumentId: target, amount: "1", idempotencyKey: `lwv3-${randomUUID()}` }],
      [`/api/v1/company/receivables/allocations/${randomUUID()}/approve`, undefined],
      [`/api/v1/company/receivables/allocations/${randomUUID()}/unallocation-requests`, { amount: "1", reason: "LWV3", idempotencyKey: `lwv3-${randomUUID()}` }],
      [`/api/v1/company/receivables/allocation-unallocations/${randomUUID()}/approve`, undefined],
    ];
    for (const [path, data] of writes) {
      for (const [who, api] of [["administrator", admin], ["receivables holder", ops]] as const) {
        const r = await api.post(apiUrl(path), { headers: API_HEADERS, ...(data === undefined ? {} : { data }) });
        expect([403, 404], `${who} ${path}`).toContain(r.status());
        expect(["forbidden", "not_found"], `${who} ${path} body`).toContain((await r.json()).error);
      }
      const anon = await apiContext();
      try { expect((await anon.post(apiUrl(path), { headers: API_HEADERS, ...(data === undefined ? {} : { data }) })).status(), `no session ${path}`).toBe(401); } finally { await anon.dispose(); }
    }
  });

  test("E2E-LWV3-OPS-05 R21 cheque due alerts: the administrator gets an empty 200 list (not 403), a cheques.view holder the documented shape, an unknown source or parameter is 400", async () => {
    const adminAlerts = await get(admin, "/api/v1/company/inbox/alerts?source=cheque_due");
    expect(adminAlerts.status(), "alerts never answer 403: a caller without the permission sees nothing").toBe(200);
    expect(await adminAlerts.json()).toMatchObject({ items: [], total: 0, offset: 0, limit: 50 });

    const holder = await get(ops, "/api/v1/company/inbox/alerts?source=cheque_due");
    expect(holder.status()).toBe(200);
    const body = await holder.json() as { items: { source: string; key: string; link: string; fields: Record<string, string> }[]; total: number; digest: string; unavailable: unknown[]; truncated: unknown[] };
    expect(Array.isArray(body.items) && typeof body.total === "number").toBe(true);
    expect(body.digest).toMatch(/^[0-9a-f]{32}$/);
    expect(Array.isArray(body.unavailable) && Array.isArray(body.truncated)).toBe(true);
    for (const a of body.items) expect(a.source).toBe("cheque_due");
    const receivable = await get(ops, "/api/v1/company/inbox/alerts?source=receivable_due&limit=200");
    expect(receivable.status()).toBe(200);
    expect(await receivable.json()).toMatchObject({ limit: 200 });

    for (const q of ["source=bogus", "source=cheque_due&bogus=1", "source=cheque_due&limit=201", "source=cheque_due&limit=0"]) {
      for (const [who, api] of [["administrator", admin], ["holder", ops]] as const) {
        const r = await get(api, `/api/v1/company/inbox/alerts?${q}`);
        expect(r.status(), `${who} ${q}`).toBe(400);
      }
    }
  });
});
