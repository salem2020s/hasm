import { randomUUID } from "node:crypto";
import { API_HEADERS, E, apiUrl, expect, go, openEnglish, selectCompany, seedChequesReceivablesViewPermissions, signedInContext, state, test } from "../support";

test("E2E-017 a branch-scoped read grant enables cheque and receivables views", async ({ context, browser }) => {
  await signedInContext(context);
  const admin = context.request;
  const branchResponse = await admin.get(apiUrl("/api/v1/company/branches"));
  expect(branchResponse.status()).toBe(200);
  const { branches } = await branchResponse.json() as { branches: { id: string; isMain: boolean }[] };
  const branchId = (branches.find((branch) => branch.isMain) ?? branches[0])?.id;
  expect(branchId, "fixture branch").toBeTruthy();

  const login = "cheque-receivables-reader";
  const password = `T5!${randomUUID()}Q`;
  const created = await admin.post(apiUrl("/api/v1/admin/users"), {
    headers: API_HEADERS, data: { login, password, displayName: "Cheque and receivables reader", isIdentityAdministrator: false },
  });
  expect(created.status()).toBe(201);
  const user = await created.json();
  const userId = user.user?.id ?? user.id;
  const member = await admin.post(apiUrl("/api/v1/access/members"), { headers: API_HEADERS, data: { login } });
  expect(member.status()).toBe(201);

  const reader = await browser.newContext();
  try {
    const signIn = await reader.request.post(apiUrl("/api/v1/auth/login"), {
      headers: API_HEADERS, data: { login, password, client: "web" },
    });
    expect(signIn.status()).toBe(200);
    expect((await selectCompany(reader.request, state.companyA.id)).status()).toBe(200);
    const get = (path: string) => reader.request.get(apiUrl(`/api/v1/company/${path}`));
    for (const path of ["cheques", "cheques/due-soon", "receivables/open-items?kind=receivable", "receivables/ageing?kind=receivable"]) {
      expect((await get(path)).status(), `ungranted ${path}`).toBe(403);
    }

    // The two view permissions are in no preset and the API refuses any role carrying a permission its creator does not hold company-wide, so the role is created and assigned through the real API
    // with a permission the administrator holds, and the harness (test-only seeding, the disposable-database owner) then adds exactly the two view permissions to that role.
    const role = await admin.post(apiUrl("/api/v1/access/roles"), {
      headers: API_HEADERS, data: { name: "E2E Cheques and Receivables Reader", permissions: ["company.branches.view"] },
    });
    expect(role.status()).toBe(201);
    const { id: roleId } = await role.json();
    const assignment = await admin.post(apiUrl("/api/v1/access/assignments"), {
      headers: API_HEADERS, data: { userId, roleId, scope: "branch", scopeId: branchId },
    });
    expect(assignment.status()).toBe(201);
    await seedChequesReceivablesViewPermissions(roleId);

    const list = await get("cheques");
    expect(list.status()).toBe(200);
    expect(list.headers()["cache-control"]).toContain("no-store");
    expect(await list.json()).toMatchObject({ items: [], total: 0 });
    const detail = await get(`cheques/${randomUUID()}`);
    expect(detail.status()).toBe(404);
    expect(await detail.json()).toMatchObject({ error: "cheque_not_found" });
    const due = await get("cheques/due-soon");
    expect(due.status()).toBe(200);
    expect(await due.json()).toMatchObject({ days: 7, items: [], total: 0 });
    const open = await get("receivables/open-items?kind=receivable");
    expect(open.status()).toBe(200);
    expect(await open.json()).toMatchObject({ items: [], total: 0, kind: "receivable" });
    const ageing = await get("receivables/ageing?kind=payable");
    expect(ageing.status()).toBe(200);
    expect(await ageing.json()).toMatchObject({ kind: "payable", upperBoundsDays: [30, 60, 90], rows: [], currencyTotals: [] });

    const page = await reader.newPage();
    await openEnglish(page);
    await go(page, "#/accounting/cheques");
    await expect(page.getByTestId("cheques-register")).toContainText(E("cr.empty"));
    await page.getByRole("tab", { name: E("cr.due_soon") }).click();
    await expect(page.getByTestId("cheques-due_soon")).toContainText(E("cr.empty"));
    await go(page, "#/accounting/receivables");
    await expect(page.getByTestId("receivables-open-items")).toContainText(E("cr.empty"));
    await page.getByRole("tab", { name: E("cr.ageing") }).click();
    await expect(page.getByTestId("receivables-ageing")).toContainText(E("cr.empty"));
  } finally {
    await reader.close();
  }
});
