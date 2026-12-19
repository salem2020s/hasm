import { randomUUID } from "node:crypto";
import type { APIRequestContext } from "@playwright/test";
import { API_HEADERS, apiContext, apiUrl, expect, selectCompany, signInApi, state, test } from "../support";

/**
 * E2E-LWV3-WG (Q-L6, B1-1) real-backend API specs for the CLOSED write gates: the cheque register write routes (POST /api/v1/company/cheques and /{id}/transitions, MapChequeWriteEndpoints, FIN-11) and the
 * request-level order of the four allocation write routes (MapAllocationEndpoints, FIN-02). Both answer 501 (cheque_writes_not_enabled, allocation_writes_not_enabled) ONLY to a caller who holds the write permission
 * (company.cheques.register / .transition, company.allocations.allocate / .unallocate.*); those codes are catalogue-only and in no preset, and they cannot be seeded (the harness allowlist is view/export/print/run only), so the
 * 501 itself cannot be reached from this harness: it is component-tested, and these specs NEVER claim it. What IS asserted here is the documented order BEFORE the gate: 401, the canonical-id filter (400), 409
 * company_not_selected, the syntactic input rules the endpoint source documents as answered before the guard, and 403 forbidden for the administrator and a role-less member. Nothing is written: every call is refused
 * before any state change (the endpoints say "A refused write changes nothing").
 * Sources: src/backend/Hasm.Api/Company/ChequeWriteEndpoints.cs, src/backend/Hasm.Api/LocalWork/AllocationEndpoints.cs. Already covered and NOT repeated: the 401 and the administrator and receivables-holder 403/404 of the four allocation
 * writes (e2e-lwv3-operations OPS-04). A Cloud harness allowlist addition would be needed to reach the 501 (recorded as a Cloud request). Real-backend behaviour is NOT VERIFIED until `scripts/e2e-fullstack/run.sh` runs.
 */
const id = () => randomUUID();
const CHQ = "/api/v1/company/cheques";
const REC = "/api/v1/company/receivables";
const IF_MATCH = { ...API_HEADERS, "if-match": '"1"' };

test.describe.serial("E2E-LWV3-WG closed write gates: cheque writes and allocation writes", () => {
  let admin: APIRequestContext, nobody: APIRequestContext, noCompany: APIRequestContext;
  let branchId = "";

  test.beforeAll(async () => {
    test.setTimeout(180_000);
    admin = await apiContext();
    await signInApi(admin, "admin");
    expect((await selectCompany(admin, state.companyA.id)).status(), "select company A").toBe(200);
    const branches = await admin.get(apiUrl("/api/v1/company/branches"));
    expect(branches.status(), "list branches").toBe(200);
    const list = (await branches.json()).branches as { id: string; isMain: boolean }[];
    branchId = (list.find((b) => b.isMain) ?? list[0])?.id ?? "";
    expect(branchId, "fixture branch").toBeTruthy();
    nobody = await apiContext();
    await signInApi(nobody, "nobody");
    expect((await selectCompany(nobody, state.companyA.id)).status(), "nobody selects company A").toBe(200);
    noCompany = await apiContext();
    await signInApi(noCompany, "nobody");
  });
  test.afterAll(async () => { await Promise.all([admin?.dispose(), nobody?.dispose(), noCompany?.dispose()]); });

  /** Every closed write route with a syntactically valid request. */
  const routes = (): [string, string, Record<string, unknown> | undefined, Record<string, string>][] => [
    ["cheque register", `${CHQ}`, { direction: "incoming", branchId, bankName: "E2E Bank", chequeNumber: "WG-1", partyId: id(), currencyCode: "USD", amount: "10.00", issueDate: "2026-01-01", dueDate: "2026-02-01", idempotencyKey: `wg-${id()}` }, API_HEADERS],
    ["cheque transition", `${CHQ}/${id()}/transitions`, { toState: "settled", note: "E2E", idempotencyKey: `wg-${id()}` }, IF_MATCH],
    ["allocation request", `${REC}/allocations`, { direction: "receivable", sourceKind: "cash_voucher", sourceId: id(), targetDocumentId: id(), amount: "1", idempotencyKey: `wg-${id()}` }, API_HEADERS],
    ["allocation approve", `${REC}/allocations/${id()}/approve`, undefined, API_HEADERS],
    ["unallocation request", `${REC}/allocations/${id()}/unallocation-requests`, { amount: "1", reason: "E2E", idempotencyKey: `wg-${id()}` }, API_HEADERS],
    ["unallocation approve", `${REC}/allocation-unallocations/${id()}/approve`, undefined, API_HEADERS],
  ];
  const post = (api: APIRequestContext, path: string, data: Record<string, unknown> | undefined, headers: Record<string, string>) =>
    api.post(apiUrl(path), { headers, ...(data === undefined ? {} : { data }) });

  test("E2E-LWV3-WG-01 cheque register and transition: 401 without a session, 409 company_not_selected, 403 forbidden for the administrator and a role-less member (the write codes are held by no preset); never a success, never 501", async () => {
    for (const [what, path, data, headers] of routes().slice(0, 2)) {
      const anon = await apiContext();
      try { expect((await post(anon, path, data, headers)).status(), `${what} no session`).toBe(401); } finally { await anon.dispose(); }
      const none = await post(noCompany, path, data, headers);
      expect(none.status(), `${what} no company`).toBe(409);
      expect(await none.json(), what).toMatchObject({ error: "company_not_selected" });
      for (const [who, api] of [["administrator", admin], ["role-less member", nobody]] as const) {
        const r = await post(api, path, data, headers);
        expect(r.status(), `${what} ${who}: the code is held nowhere, so the guard refuses before the (closed) gate`).toBe(403);
        expect(await r.json(), `${what} ${who}`).toMatchObject({ error: "forbidden" });
        expect(r.headers()["cache-control"] ?? "", `${what} ${who}`).toContain("no-store");
      }
    }
  });

  test("E2E-LWV3-WG-02 cheque writes: a malformed cheque id is refused with the canonical-id 400 before the session company or the permission is judged", async () => {
    for (const bad of ["not-a-guid", "00000000-0000-0000-0000-000000000000x", id().toUpperCase().replace(/-/g, "")]) {
      const r = await post(admin, `${CHQ}/${bad}/transitions`, { toState: "settled", idempotencyKey: `wg-${id()}` }, IF_MATCH);
      expect(r.status(), bad).toBe(400);
      expect(await r.json(), bad).toMatchObject({ error: "validation_failed", fields: [{ field: "id" }] });
    }
  });

  test("E2E-LWV3-WG-03 allocation writes: 409 company_not_selected for a role-less session without a company; 403/404 never a success for a role-less member; a malformed id (canonical-id filter) and a malformed or missing amount are 400 before the guard", async () => {
    for (const [what, path, data, headers] of routes().slice(2)) {
      const none = await post(noCompany, path, data, headers);
      expect(none.status(), `${what} no company`).toBe(409);
      expect(await none.json(), what).toMatchObject({ error: "company_not_selected" });
      const r = await post(nobody, path, data, headers);
      expect([403, 404], `${what} role-less member`).toContain(r.status());
      expect(["forbidden", "not_found"], `${what} role-less member body`).toContain((await r.json()).error);
    }
    for (const path of [`${REC}/allocations/not-a-guid/approve`, `${REC}/allocations/not-a-guid/unallocation-requests`, `${REC}/allocation-unallocations/not-a-guid/approve`]) {
      const r = await post(admin, path, path.endsWith("unallocation-requests") ? { amount: "1", reason: "E2E", idempotencyKey: `wg-${id()}` } : undefined, API_HEADERS);
      expect(r.status(), path).toBe(400);
      expect(await r.json(), path).toMatchObject({ error: "validation_failed", fields: [{ field: "id" }] });
    }
    // the amount is judged syntactically before the guard (it names no resource): malformed, missing and too long are 400 for the administrator
    for (const amount of ["abc", "1e3", "", "9".repeat(41)] as const) {
      const r = await post(admin, `${REC}/allocations`, { direction: "receivable", sourceKind: "cash_voucher", sourceId: id(), targetDocumentId: id(), amount, idempotencyKey: `wg-${id()}` }, API_HEADERS);
      expect(r.status(), `amount "${amount.slice(0, 12)}"`).toBe(400);
      expect(await r.json()).toMatchObject({ error: "validation_failed", fields: [{ field: "amount" }] });
    }
    const missing = await post(admin, `${REC}/allocations`, { direction: "receivable", sourceKind: "cash_voucher", sourceId: id(), targetDocumentId: id(), idempotencyKey: `wg-${id()}` }, API_HEADERS);
    expect(missing.status(), "missing amount").toBe(400);
    expect(await missing.json()).toMatchObject({ fields: [{ field: "amount" }] });
    const badUnallocAmount = await post(admin, `${REC}/allocations/${id()}/unallocation-requests`, { amount: "abc", reason: "E2E", idempotencyKey: `wg-${id()}` }, API_HEADERS);
    expect(badUnallocAmount.status()).toBe(400);
    expect(await badUnallocAmount.json()).toMatchObject({ fields: [{ field: "amount" }] });
  });
});
