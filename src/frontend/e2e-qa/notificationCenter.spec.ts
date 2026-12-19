import AxeBuilder from "@axe-core/playwright";
import { expect, test, type Page, type Route } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { API, MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, WORKSPACE_VIEWPORTS, makeDeterministic, recorder } from "./capture";

const docId = "3b22b282-b0bc-43c5-abd8-c610176b325f";
const unavailableId = "be92fd92-1b4f-4e27-b23c-43bc7303a321";
const when = "2026-03-29T10:00:00Z";
const digest = "d".repeat(32);
const headers = {
  "access-control-allow-origin": "http://127.0.0.1:4173", "access-control-allow-credentials": "true",
  "access-control-allow-headers": "content-type,x-hasm-request,authorization,if-match,if-none-match,accept",
  "access-control-allow-methods": "GET,PUT,OPTIONS", "access-control-expose-headers": "ETag",
};
const approvals = { source: "journal", id: docId, kind: "normal", state: "pending", number: "JV-1048", documentDate: "2026-03-29",
  branchId: null, amount: "120.003", currency: "JOD", requestedBy: null, atUtc: when, stage: 1, note: null, revision: 2, link: `/accounting/journal/${docId}` };
const stock = { source: "low_stock", key: "apple:w1", link: "/inventory/stock-balances", fields: {
  itemId: "apple", itemCode: "APPLE", itemNameAr: "تفاح", itemNameEn: "Apple", warehouseId: "w1", warehouseCode: "W1",
  warehouseNameAr: "المستودع الأول", warehouseNameEn: "Main warehouse", baseUnitCode: "PCS", minQuantity: "10", onHandQuantity: "4", shortfall: "6",
} };
const chequeId = "77b51000-242f-4d01-91a6-2577bf390310";
const deniedChequeId = "77b51000-242f-4d01-91a6-2577bf390311";
const chequeDue = { source: "cheque_due", key: chequeId.replaceAll("-", ""), link: "/cheques", fields: {
  chequeId, status: "overdue", daysToDue: "-2", direction: "Incoming", state: "Portfolio", branchId: "main",
  bankName: "Sample Bank", chequeNumber: "CH-0001", partyId: null, currency: "JOD", amount: "123456789012345.123456", dueDate: "2026-03-29",
} };
const refusedChequeDue = { ...chequeDue, key: deniedChequeId.replaceAll("-", ""), fields: {
  ...chequeDue.fields, chequeId: deniedChequeId, chequeNumber: "CH-0002", status: "dueSoon", daysToDue: "2",
} };
const unsafeChequeDue = { ...chequeDue, key: "malformed", link: "https://example.test/cheques", fields: {
  ...chequeDue.fields, chequeNumber: "CH-INVALID", daysToDue: "0", status: "dueSoon",
} };
const pageOf = (items: unknown[]) => ({ items, offset: 0, limit: 50, total: items.length, unavailable: [], truncated: [] });
const amounts = { openingQuantity: 3, openingValue: 38, inQuantity: 1, inValue: 12, outQuantity: 0, outValue: 0, closingQuantity: 4, closingValue: 50 };
const ref = { ...stock.fields, baseUnitCode: "PCS", amounts, groupId: "g1", groupCode: "FRUIT" };
const records = {
  from: "2026-03-01", to: "2026-03-31", total: 1, totals: amounts, totalsUnitCode: "PCS", rows: [ref], groups: [],
  warehouses: [{ warehouseId: "w1", code: "W1", nameAr: "المستودع الأول", nameEn: "Main warehouse", totals: { ...amounts, closingValue: 142 }, unitCode: null }],
  items: [{ itemId: "apple", code: "APPLE", nameAr: "تفاح", nameEn: "Apple", totals: { ...amounts, closingValue: 75 }, unitCode: "PCS" }],
};

async function setup(page: Page, exposeMembers: boolean) {
  const mock = new MockApi("web");
  mock.extraPermissions = ["company.stockbalance.view", "company.cheques.view", ...(exposeMembers ? ["access.members.view"] : [])];
  await makeDeterministic(page);
  await mock.install(page);
  let etag = '"first"';
  let seen = false;
  let reportedCompany = "c1";
  let muted: string[] = [];
  let preferenceGets = 0;
  let revalidated = 0;
  let activityReads = 0;
  let memberReads = 0;
  let permissionBlockedActivityReads = 0;
  const putHeaders: { etag?: string; csrf?: string; company?: string | null }[] = [];
  const release = async (route: Route, body: unknown, status = 200, extra = {}) => {
    if (route.request().method() === "OPTIONS") { await route.fulfill({ status: 204, headers }); return; }
    await route.fulfill({ status, headers: { ...headers, ...extra }, ...(status !== 304 && { json: body }) });
  };
  await page.route(`${API}/api/v1/company/inbox/summary`, async (route) => {
    if (route.request().headers()["if-none-match"] === etag) {
      revalidated++;
      return release(route, null, 304, { ETag: etag });
    }
    const zero = seen ? 0 : 1;
    return release(route, { companyId: reportedCompany, approvals: { total: 1, unread: muted.includes("approvals") ? 0 : zero }, myRequests: { total: 1, unread: 0 },
      alerts: { total: 4, unread: muted.includes("alerts") ? 0 : zero }, unread: seen ? 0 : 2 - muted.length, alertsDigest: digest,
      seenAtUtc: seen ? when : null, muted, unavailable: [], truncated: [] }, 200, { ETag: etag });
  });
  await page.route(`${API}/api/v1/company/inbox?**`, (r) => release(r, pageOf([approvals, {
    ...approvals, id: "other", number: "unsafe-link", link: "https://example.test/escape",
  }])));
  await page.route(`${API}/api/v1/company/inbox/my-requests?**`, (r) => release(r, pageOf([{ ...approvals, state: "rejected", note: "Check reference" }])));
  await page.route(`${API}/api/v1/company/inbox/alerts?**`, (r) => release(r, { ...pageOf([stock, chequeDue, refusedChequeDue, unsafeChequeDue]), digest }));
  await page.route(`${API}/api/v1/me/inbox/companies`, (r) => release(r, { companies: [{ companyId: "c2", status: "mfa_required" }] }));
  await page.route(`${API}/api/v1/me/preferences/notifications*?**`, async (r) => {
    const request = r.request();
    if (request.method() === "OPTIONS") return release(r, null);
    const url = new URL(request.url());
    const mute = url.pathname.endsWith("notificationsMute");
    if (request.method() === "GET") {
      preferenceGets++;
      return mute ? release(r, { value: { categories: muted }, revision: 7 }) : release(r, { error: "not_found" }, 404);
    }
    putHeaders.push({ etag: request.headers()["if-match"], csrf: request.headers()["x-hasm-request"], company: url.searchParams.get("companyId") });
    if (mute) muted = request.postDataJSON().value.categories;
    else {
      expect(request.postDataJSON().value).toEqual({ seenAtUtc: when, alertsDigest: digest });   // the newest server item time, never the browser clock (2026-03-31T09:00:00Z in this run)
      seen = true;
    }
    etag = mute ? '"muted"' : '"seen"';
    return release(r, { revision: 8 });
  });
  await page.route(`${API}/api/v1/company/cheques?**`, (r) => release(r, pageOf([
    { ...chequeDue.fields, id: chequeId, direction: "incoming", state: "portfolio", issueDate: "2026-03-15" },
  ])));
  await page.route(`${API}/api/v1/company/cheques/${chequeId}`, (r) => release(r, {
    cheque: { ...chequeDue.fields, id: chequeId, direction: "incoming", state: "portfolio", issueDate: "2026-03-15" },
    transitions: [],
  }));
  await page.route(`${API}/api/v1/company/cheques/${deniedChequeId}`, (r) => release(r, { error: "cheque_not_found" }, 404));
  await page.route(`${API}/api/v1/company/stock-balances/warehouses`, (r) => release(r, { warehouses: [] }));
  await page.route(`${API}/api/v1/company/stock-balances?**`, (r) => release(r, { balances: [], total: 0, totalValue: 0 }));
  await page.route(`${API}/api/v1/company/stock-balances/movement?**`, (r) => release(r, records));
  await page.route(`${API}/api/v1/company/journal?**`, (r) => release(r, { entries: [], total: 0, can: { create: false } }));
  await page.route(`${API}/api/v1/company/journal/${docId}`, (r) => release(r, {
    entry: { id: docId, revision: 2, status: "approved", number: "JV-1048", entryDate: "2026-03-29", branchId: "main", description: "March" },
    lines: [], approvals: [], events: [], can: {}, plan: [], balanced: true, baseDebitTotal: "0", baseCreditTotal: "0",
  }));
  await page.route(`${API}/api/v1/company/journal/${unavailableId}`, (r) => release(r, { error: "journal_not_found" }, 404));
  await page.route(`${API}/api/v1/access/members`, (r) => {
    memberReads++;
    return release(r, { members: [{ userId: "known-only-to-server", displayName: "Independent reviewer" }] });
  });
  await page.route(`${API}/api/v1/company/documents/journal/${docId}/activity`, (r) => {
    activityReads++;
    return release(r, { docType: "journal", id: docId, status: "approved", number: "JV-1048", revision: 2, attachmentsSupported: false,
      plan: [{ stage: 1, required: 1, approved: 1, roleId: null }],
      decisions: [{ approver: "known-only-to-server", approved: true, atUtc: when, revision: 2, stage: 1, comment: "Checked" }],
      events: [{ atUtc: when, kind: "approved", actor: null, revision: 2, note: "Reviewed" }] });
  });
  await page.route(`${API}/api/v1/company/documents/journal/${unavailableId}/activity`, (r) => {
    permissionBlockedActivityReads++;
    return release(r, { error: "journal_not_found" }, 404);
  });
  return { mock, putHeaders, changeReportedCompany: () => { reportedCompany = "c2"; etag = '"other-company"'; }, preferenceGets: () => preferenceGets, revalidated: () => revalidated, activityReads: () => activityReads, blockedReads: () => permissionBlockedActivityReads, memberReads: () => memberReads };
}

for (const locale of LOCALES) for (const viewport of WORKSPACE_VIEWPORTS) {
  test(`Notification Center and stock scopes ${locale} ${viewport.name}`, async ({ page }) => {
    await page.setViewportSize(viewport);
    const t = (key: string) => catalog[locale][key]!;
    const fixtures = await setup(page, locale === "en");
    const shot = recorder(page, fixtures.mock, locale, viewport);
    await page.goto("/");
    if (locale === "en") await page.locator(".auth-lang button").click();
    await page.getByLabel(t("login.user")).fill("amal");
    await page.getByLabel(t("login.password")).fill(PASSWORD);
    await page.getByRole("button", { name: t("login.submit") }).click();
    // The selection page shows no notification counts: the bell appears beside the company name only once a company is active.
    await expect(page.getByTestId("nc-trigger")).toHaveCount(0);
    await page.getByRole("button", { name: locale === "ar" ? "شركة الأمل" : "Amal Co" }).click();
    await expect(page.locator("html")).toHaveAttribute("dir", locale === "ar" ? "rtl" : "ltr");
    const trigger = page.getByTestId("nc-trigger");
    await expect(trigger).toContainText("2");
    await page.evaluate(() => window.dispatchEvent(new Event("focus")));
    await expect.poll(fixtures.revalidated).toBeGreaterThan(0);
    await trigger.press("Enter");
    const dialog = page.getByTestId("nc-dialog");
    await expect(dialog.getByRole("heading", { name: t("nc.title") })).toBeFocused();
    const list = dialog.getByTestId("nc-list");
    await expect(list).toContainText("120.003");
    await expect(list.getByRole("row").filter({ hasText: "unsafe-link" }).getByRole("button")).toHaveCount(0);
    await shot("notification-center", "approvals", { evidence: [dialog, list] });
    const violations = (await new AxeBuilder({ page }).include(".nc-dialog").withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze()).violations;
    expect(violations.filter(({ impact }) => impact === "critical" || impact === "serious")).toEqual([]);

    const first = dialog.getByRole("tab", { name: new RegExp(t("nc.approvals")) });
    await first.press(locale === "ar" ? "ArrowLeft" : "ArrowRight");
    await expect(dialog.getByRole("tab", { name: t("nc.myRequests") })).toBeFocused();
    await expect(list).toContainText("Check reference");
    await dialog.getByRole("tab", { name: new RegExp(t("nc.alerts")) }).click();
    await expect(list).toContainText("6 PCS");
    const chequeRow = list.getByRole("row").filter({ hasText: "CH-0001" });
    await expect(chequeRow).toContainText(t("nc.source.cheque_due"));
    await expect(chequeRow).toContainText("123456");
    await expect(chequeRow).toContainText(t("cr.overdue").split("{days}")[0]!.trim());
    await expect(list.getByRole("row").filter({ hasText: "CH-0002" })).toContainText(t("cr.in_days").split("{days}")[0]!.trim());
    await expect(list.getByRole("row").filter({ hasText: "CH-INVALID" }).getByRole("button")).toHaveCount(0);
    await expect(trigger).toContainText("2");
    const alertViolations = (await new AxeBuilder({ page }).include("[data-testid=nc-dialog]").withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze()).violations;
    expect(alertViolations).toEqual([]);
    await shot("notification-center", "alerts", { evidence: [dialog, list] });
    expect(fixtures.preferenceGets()).toBe(0);
    await dialog.getByText(t("nc.preferences"), { exact: true }).click();
    await dialog.getByRole("checkbox").last().click();
    await expect.poll(() => fixtures.putHeaders.length).toBe(1);
    await expect(dialog.getByRole("checkbox").last()).toBeChecked();
    expect(fixtures.putHeaders[0]).toEqual({ etag: '"7"', csrf: "1", company: "c1" });
    await dialog.getByRole("button", { name: t("nc.markSeen") }).click();
    await expect(dialog.getByText(t("nc.seen"))).toBeVisible();
    expect(fixtures.putHeaders[1]).toEqual({ etag: '"0"', csrf: "1", company: "c1" });
    await page.keyboard.press("Escape");
    await expect(trigger).toBeFocused();
    await expect(dialog).toHaveCount(0);

    await trigger.press("Enter");
    await first.click();
    await list.getByRole("button", { name: t("nc.open") }).click();
    await expect(page).toHaveURL(new RegExp(`/accounting/journal/${docId}$`));
    const history = page.getByTestId("nc-activity");
    const editor = page.getByTestId("jrn-tabs").getByRole("tab", { name: t("nc.editor") });
    const historyTab = page.getByTestId("jrn-tabs").getByRole("tab", { name: t("jrn.history") });
    await expect(historyTab).toBeFocused();
    await expect(history).toBeVisible();
    expect(fixtures.activityReads()).toBe(0);
    await historyTab.press("Home");
    await expect(editor).toHaveAttribute("aria-selected", "true");
    await expect(history).toBeHidden();
    await editor.press("End");
    await expect(historyTab).toBeFocused();
    await expect(history).toBeVisible();
    expect(fixtures.activityReads()).toBe(0);
    await history.locator("summary").press("Enter");
    await expect(history).toContainText("Reviewed");
    await expect(history).not.toContainText("known-only-to-server");
    await expect(history).toContainText(locale === "en" ? "Independent reviewer" : t("nc.actor"));
    expect(fixtures.memberReads()).toBe(locale === "en" ? 1 : 0);
    await shot("notification-center", "activity", { evidence: [history] });
    await page.evaluate((id) => { window.location.hash = `#/accounting/journal/${id}`; }, unavailableId);
    await expect(page.getByTestId("nc-document-unavailable")).toContainText(t("nc.missing"));
    expect(fixtures.blockedReads()).toBe(0);

    await trigger.press("Enter");
    await dialog.getByRole("tab", { name: new RegExp(t("nc.alerts")) }).click();
    await chequeRow.getByRole("button", { name: t("nc.open") }).press("Enter");
    await expect(page).toHaveURL(new RegExp(`/accounting/cheques/${chequeId}$`));
    const chequeDetail = page.getByRole(viewport.width === 960 ? "dialog" : "complementary", { name: t("cr.detail") });
    await expect(chequeDetail.getByRole("button", { name: t("cr.close") })).toBeFocused();
    await expect(chequeDetail).toContainText("CH-0001");
    await shot("notification-center", "cheque-detail", { evidence: [chequeDetail] });
    await chequeDetail.getByRole("button", { name: t("cr.close") }).press("Enter");
    await expect(page).toHaveURL(/#\/accounting\/cheques$/);
    await trigger.press("Enter");
    await dialog.getByRole("tab", { name: new RegExp(t("nc.alerts")) }).click();
    await list.getByRole("row").filter({ hasText: "CH-0002" }).getByRole("button", { name: t("nc.open") }).press("Enter");
    await expect(page.getByTestId("nc-document-unavailable")).toContainText(t("nc.missing"));
    await expect(chequeDetail).not.toContainText("CH-0002");
    if (viewport.width > 960) {
      await page.getByTestId("cheques-register").getByRole("button", { name: /CH-0001/ }).press("Enter");
      await expect(page).toHaveURL(new RegExp(`/accounting/cheques/${chequeId}$`));
      await expect(chequeDetail).toContainText("CH-0001");
    }

    await page.evaluate(() => { window.location.hash = "#/inventory/stock-balances"; });
    await page.getByRole("tab", { name: t("stockbal.tab.movement") }).click();
    for (const selector of ["#mv-from", "#mv-to", "#mv-wh", "#mv-search"]) {
      const field = page.locator(selector);
      await expect(field).toBeVisible();
      expect((await field.boundingBox())!.width).toBeGreaterThanOrEqual(112);
    }
    await page.getByRole("button", { name: t("stockbal.mv.run") }).click();
    await page.getByRole("tab", { name: t("stockbal.mv.scope.warehouses") }).click();
    const warehouses = page.getByTestId("movement-warehouses");
    await expect(warehouses).toContainText("142");
    await expect(warehouses).not.toContainText("PCS");
    await expect(page.getByTestId("mv-mixed-hint")).toBeVisible();
    await shot("stock-subtotals", "warehouse", { evidence: [warehouses] });
    await page.getByRole("tab", { name: t("stockbal.mv.scope.items") }).click();
    const items = page.getByTestId("movement-items");
    await expect(items).toContainText("75");
    await expect(items).toContainText("4 PCS");
    await shot("stock-subtotals", "item", { evidence: [items] });
    const stockViolations = (await new AxeBuilder({ page }).include("[data-testid=movement-items]").withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze()).violations;
    expect(stockViolations.filter(({ impact }) => impact === "critical" || impact === "serious")).toEqual([]);
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(viewport.width + 1);
    if (viewport.width === 960) {
      await trigger.press("Enter");
      await expect(dialog).toBeVisible();
      fixtures.changeReportedCompany();
      await page.evaluate(() => window.dispatchEvent(new Event("focus")));
      await expect(dialog).toHaveCount(0);
      await expect(trigger).toBeDisabled();
      await expect(trigger).not.toContainText("2");
    }
  });
}
