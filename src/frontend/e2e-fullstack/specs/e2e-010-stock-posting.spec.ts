import { expect, test, signedInContext, API_HEADERS, apiUrl, apiContext, state, approvedAccessChange, openEnglish, go, E } from "../support";
import type { APIRequestContext } from "@playwright/test";

/**
 * E2E-010 stock posting through the REAL API (no mocked response). The administrator prepares the master data through supported routes (warehouse, unit, item group, item, inventory accounting
 * configuration, fiscal year 2032); two warehouse-scoped users (own roles, own assignments) do the document work, because separation of duties applies (the approver is never the submitter) and the
 * administrator holds no warehouse-scoped stock permission. A receipt of 10 is created, submitted, approved and posted; the balance read shows 10. An issue of 15 is approved and its posting is refused
 * with the documented `insufficient_stock` (409; the negative-stock exception is not enabled, the default refusal R18); balance, ledger and the issue document stay unchanged. The receipt posting is then
 * reversed (the documented rule allows it while the goods are untouched): balance back to 0, a second reversal with another reason is refused `already_reversed`. Nothing is written to the database
 * directly; company A is used with its own fiscal year 2032 (no other scenario uses it).
 */
const OPERATOR = { login: "e2e.stockop", password: "E2e-StockOp-Pw-2032!x", name: "E2E Stock Operator" };
const APPROVER = { login: "e2e.stockapp", password: "E2e-StockApp-Pw-2032!x", name: "E2E Stock Approver" };
const DAY = "2032-02-10";

const ifMatch = (rev: number | string) => ({ ...API_HEADERS, "if-match": `"${rev}"` });
const revOf = (r: { headers(): Record<string, string> }) => Number((r.headers()["etag"] ?? "").replace(/"/g, ""));

async function ok(r: Awaited<ReturnType<APIRequestContext["get"]>>, what: string, status = 200) {
  expect(r.status(), `${what}: ${await r.text()}`).toBe(status);
  return r;
}

test("E2E-010 a receipt is posted and read back; an issue above the stock is refused (insufficient_stock) with nothing changed; the receipt posting is reversed", async ({ context, browser }) => {
  test.setTimeout(300_000);   // two approvals of the independent-approval framework (audit 5.2 SA-01) each wait for fresh TOTP steps of two administrators
  await signedInContext(context);
  const admin = context.request;
  const get = (p: string) => admin.get(apiUrl(p));
  const post = (p: string, data?: unknown, headers = API_HEADERS) => admin.post(apiUrl(p), { headers, data });

  // ---- fixture 1: time zone, base currency, fiscal year 2032 (supported routes, as E2E-008)
  const settings = await (await ok(await get("/api/v1/company/settings"), "settings")).json();
  if (!settings.settings.timeZone) await ok(await admin.put(apiUrl("/api/v1/company/settings"), { headers: ifMatch(settings.revision), data: { ...settings.settings, timeZone: "UTC" } }), "set time zone");
  const cur = await (await ok(await get("/api/v1/company/currencies"), "currencies")).json();
  if (!cur.baseCurrencySelected) {
    const sar = (cur.currencies as { code: string; revision: number }[]).find((c) => c.code === "SAR");
    await ok(await admin.put(apiUrl("/api/v1/company/currencies/SAR"), { headers: ifMatch(sar?.revision ?? 0), data: { enabled: true, isBase: true } }), "set base currency");
  }
  await ok(await post("/api/v1/company/fiscal-years", { name: "FY2032", startDate: "2032-01-01", periodType: "monthly" }), "create fiscal year", 201);

  // ---- fixture 2: warehouse, unit, group (moving average), item, inventory accounting configuration
  const branches = (await (await ok(await get("/api/v1/company/branches"), "branches")).json()).branches as { id: string; isMain: boolean }[];
  const branchId = (branches.find((b) => b.isMain) ?? branches[0])!.id;
  const wh = await (await ok(await post("/api/v1/company/warehouses", { code: "E2E10W", branchId, nameEn: "E2E stock warehouse", nameAr: "مستودع اختبار" }), "warehouse", 201)).json();
  const warehouseId = (wh.id ?? wh.warehouse?.id) as string;
  expect(warehouseId, "warehouse id").toBeTruthy();
  const unitBody = await (await ok(await post("/api/v1/company/inventory/units", { code: "E2E10U", nameEn: "E2E piece", nameAr: "قطعة", decimals: 0 }), "unit", 201)).json();
  const unitId = (unitBody.id ?? unitBody.unit?.id) as string;
  const groupBody = await (await ok(await post("/api/v1/company/inventory/groups", { code: "E2E10G", nameEn: "E2E goods", nameAr: "بضاعة", valuation: 2 }), "group", 201)).json();
  const groupId = (groupBody.id ?? groupBody.group?.id) as string;
  const itemBody = await (await ok(await post("/api/v1/company/inventory/items", { code: "E2E10I", nameEn: "E2E item", nameAr: "صنف", itemType: 1, groupId, baseUnitId: unitId }), "item", 201)).json();
  const itemId = (itemBody.id ?? itemBody.item?.id) as string;
  expect([warehouseId, unitId, groupId, itemId].every(Boolean), "master data ids").toBe(true);

  const accounts = (await (await get("/api/v1/company/accounts")).json()).accounts as { id: string; type: string; isGroup: boolean; isActive?: boolean; currencyPolicy?: string }[];
  const postable = (type: string) => accounts.find((a) => a.type === type && !a.isGroup && a.isActive !== false && (a.currencyPolicy === undefined || ["base", "any"].includes(a.currencyPolicy)));
  const inventory = postable("asset"), receiptCounter = postable("liability"), issueCounter = postable("expense");
  expect(inventory && receiptCounter && issueCounter, "the generic chart offers a postable asset, liability and expense account").toBeTruthy();
  await ok(await admin.put(apiUrl("/api/v1/company/inventory/accounting"), { headers: ifMatch(0), data: { defaultInventoryAccountId: inventory!.id, receiptCounterAccountId: receiptCounter!.id, issueCounterAccountId: issueCounter!.id, groups: [], note: "E2E-010" } }), "inventory accounting");

  // ---- fixture 3: the operator (create, update, submit, post, reverse, balance view) and a separate approver, both scoped to this warehouse only
  // the approver role holds an approve permission, which is PRIVILEGED (D-096): creating it and assigning it consume an Approved request of the independent-approval framework (audit 5.2 SA-01, D-574),
  // obtained through the harness broker (first identity administrator files, the second approves) and bound to exactly the change made below
  const mkRole = async (name: string, permissions: string[], approvalRequestId?: string) =>
    (await (await ok(await post("/api/v1/access/roles", { name, permissions, approvalRequestId }), `role ${name}`, 201)).json()).id as string;
  const operatorRole = await mkRole("E2E Stock Operator", ["company.stockdocs.view", "company.stockdocs.create", "company.stockdocs.update", "company.stockdocs.submit", "company.stockdocs.post", "company.stockdocs.reverse", "company.stockbalance.view"]);
  const approverPermissions = ["company.stockdocs.view", "company.stockdocs.approve"];
  const approverRole = await mkRole("E2E Stock Approver", approverPermissions,
    await approvedAccessChange(["role-create", state.companyA.id, "--executor", state.admin.login, "--name", "E2E Stock Approver", "--permissions", approverPermissions.join(",")]));
  const mkUser = async (u: typeof OPERATOR, roleId: string, privileged = false) => {
    const body = await (await ok(await post("/api/v1/admin/users", { login: u.login, displayName: u.name, password: u.password, isIdentityAdministrator: false }), `user ${u.login}`, 201)).json();
    const userId = (body.user?.id ?? body.id) as string;
    await ok(await post("/api/v1/access/members", { login: u.login }), `membership ${u.login}`, 201);
    const approvalRequestId = privileged
      ? await approvedAccessChange(["role-assignment", state.companyA.id, "--executor", state.admin.login, "--user", u.login, "--role", roleId, "--scope", "warehouse", "--scope-id", warehouseId])
      : undefined;
    await ok(await post("/api/v1/access/assignments", { userId, roleId, scope: "warehouse", scopeId: warehouseId, approvalRequestId }), `assignment ${u.login}`, 201);
  };
  await mkUser(OPERATOR, operatorRole);
  await mkUser(APPROVER, approverRole, true);
  const signIn = async (u: typeof OPERATOR) => {
    const api = await apiContext();
    expect((await api.post(apiUrl("/api/v1/auth/login"), { headers: API_HEADERS, data: { login: u.login, password: u.password, client: "web" } })).status(), `${u.login} password step`).toBe(200);
    expect((await api.post(apiUrl("/api/v1/session/company"), { headers: API_HEADERS, data: { companyId: state.companyA.id } })).status(), `${u.login} selects company A`).toBe(200);
    return api;
  };
  const op = await signIn(OPERATOR), appr = await signIn(APPROVER);

  const balance = async () => {
    const rows = (await (await ok(await op.get(apiUrl(`/api/v1/company/stock-balances?warehouseId=${warehouseId}&itemId=${itemId}&includeZero=true`)), "balance")).json()).balances as { quantity: string | number }[];
    return rows.length === 0 ? 0 : Number(rows[0]!.quantity);
  };
  let approvedStatus = -1;
  const document = async (docType: 1 | 2, quantity: number, text: string) => {
    const lines = [{ itemId, unitId, quantity }];
    const created = await ok(await op.post(apiUrl("/api/v1/company/stock-documents"), { headers: API_HEADERS, data: { docType, [docType === 1 ? "targetWarehouseId" : "sourceWarehouseId"]: warehouseId, documentDate: DAY, reference: text, lines } }), `create ${text}`, 201);
    const id = (await created.json()).id as string;
    const sub = await ok(await op.post(apiUrl(`/api/v1/company/stock-documents/${id}/submit`), { headers: ifMatch(revOf(created)) }), `submit ${text}`);
    const app = await ok(await appr.post(apiUrl(`/api/v1/company/stock-documents/${id}/approve`), { headers: ifMatch(revOf(sub)) }), `approve ${text}`);
    expect((await app.json()).status, `${text} approved`).toBeTruthy();
    approvedStatus = (await app.json()).status as number;
    return { id, revision: revOf(app) };
  };

  // ---- (1) receipt of 10 at a cost of 100: post, read the balance
  expect(await balance(), "no stock before the receipt").toBe(0);
  const receipt = await document(1, 10, "E2E-010 receipt");
  const posted = await (await ok(await op.post(apiUrl(`/api/v1/company/stock-documents/${receipt.id}/posting`), { headers: ifMatch(receipt.revision), data: { lines: [{ lineNo: 1, amount: 100 }] } }), "post receipt")).json();
  expect(posted).toMatchObject({ documentId: receipt.id, docType: 1, replayed: false });
  expect(Number(posted.totalValue)).toBe(100);
  expect(posted.journalEntryId, "the posting created its journal entry").toBeTruthy();
  const rowAfterReceipt = (await (await ok(await op.get(apiUrl(`/api/v1/company/stock-balances?warehouseId=${warehouseId}&itemId=${itemId}`)), "balance")).json()).balances[0];
  expect(rowAfterReceipt).toMatchObject({ itemId, warehouseId });
  expect([Number(rowAfterReceipt.quantity), Number(rowAfterReceipt.value)]).toEqual([10, 100]);

  // The same warehouse-scoped session can render server subtotals on the existing Movement report.
  const movement = await (await ok(await op.get(apiUrl(`/api/v1/company/stock-balances/movement?from=${DAY}&to=${DAY}`)), "movement")).json();
  const subtotal = { code: expect.any(String), unitCode: "E2E10U", totals: expect.objectContaining({ closingQuantity: 10, closingValue: 100 }) };
  expect(movement.warehouses).toEqual([expect.objectContaining({ warehouseId, ...subtotal })]);
  expect(movement.items).toEqual([expect.objectContaining({ itemId, ...subtotal })]);
  const stockContext = await browser.newContext({ storageState: await op.storageState() });
  const stockPage = await stockContext.newPage();
  await openEnglish(stockPage);
  await go(stockPage, "#/inventory/stock-balances");
  await stockPage.getByRole("tab", { name: E("stockbal.tab.movement") }).click();
  await stockPage.locator("#mv-from").fill(DAY);
  await stockPage.locator("#mv-to").fill(DAY);
  await stockPage.getByRole("button", { name: E("stockbal.mv.run") }).click();
  await stockPage.getByRole("tab", { name: E("stockbal.mv.scope.warehouses") }).click();
  await expect(stockPage.getByTestId("mv-warehouse-E2E10W")).toContainText(/10(?:\.0+)? E2E10U/);
  await stockPage.getByRole("tab", { name: E("stockbal.mv.scope.items") }).click();
  await expect(stockPage.getByTestId("mv-item-E2E10I")).toContainText(/10(?:\.0+)? E2E10U/);
  await go(stockPage, `#/inventory/stock-documents/${receipt.id}`);
  const activity = stockPage.getByTestId("nc-activity");
  await activity.locator("summary").click();
  await expect(activity.getByRole("list").last()).toContainText("Approved");
  await stockContext.close();

  // ---- (2) an issue of 15 against 10: refused with the documented code, nothing changes
  const issue = await document(2, 15, "E2E-010 issue");
  const refused = await op.post(apiUrl(`/api/v1/company/stock-documents/${issue.id}/posting`), { headers: ifMatch(issue.revision) });
  expect(refused.status(), "refused with a conflict").toBe(409);
  expect(await refused.json()).toMatchObject({ error: "insufficient_stock" });
  expect(await balance(), "balance unchanged by the refusal").toBe(10);
  const noPosting = await op.get(apiUrl(`/api/v1/company/stock-documents/${issue.id}/posting`));
  expect(noPosting.status(), "the refused issue has no posting").toBe(404);
  expect(await noPosting.json()).toMatchObject({ error: "not_posted" });
  const issueAfter = await (await ok(await op.get(apiUrl(`/api/v1/company/stock-documents/${issue.id}`)), "read issue")).json();
  expect(issueAfter.status, "the issue document keeps the status it had before the refused posting").toBe(approvedStatus);
  const ledger = await (await ok(await op.get(apiUrl(`/api/v1/company/stock-balances/ledger?itemId=${itemId}&warehouseId=${warehouseId}`)), "ledger")).json();
  expect(ledger.total, "the ledger holds only the receipt movement").toBe(1);

  // ---- (3) the receipt posting is reversed (goods untouched: allowed); a second reversal with another reason is refused
  const rev = await (await ok(await op.post(apiUrl(`/api/v1/company/stock-documents/${receipt.id}/reversal`), { headers: API_HEADERS, data: { effectiveDate: DAY, reason: "E2E-010 reversal" } }), "reverse receipt")).json();
  expect(rev.reversal, "the reversal is recorded").toMatchObject({ reason: "E2E-010 reversal", effectiveDate: DAY });
  expect(await balance(), "stock back to zero after the reversal").toBe(0);
  const again = await op.post(apiUrl(`/api/v1/company/stock-documents/${receipt.id}/reversal`), { headers: API_HEADERS, data: { effectiveDate: DAY, reason: "another reason" } });
  expect(again.status()).toBe(409);
  expect(await again.json()).toMatchObject({ error: "already_reversed" });

  await op.dispose();
  await appr.dispose();
});
