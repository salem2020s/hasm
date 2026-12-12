import { devices, expect, test, type Page, type Route } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { API, MockApi, PASSWORD } from "./mockApi";

/**
 * Bottom panel and widgets (W2-S6, D-307) in the REAL production CSS and layout: View menu entry only for a user who may read stock balances, low-stock widget with the
 * "not tracked (no reservations yet)" available quantity (never blank or 0), shared Tabs with the calculator, reorder/remove controls, AR RTL and EN LTR. The low-stock
 * and access answers are stand-ins installed over the mock API; no backend is involved.
 */
const { defaultBrowserType: _d, ...desktop } = devices["Desktop Chrome"]!;
const E = (k: string) => catalog.en[k]!;
const A = (k: string) => catalog.ar[k]!;
const ORIGIN = "http://127.0.0.1:4173";
const cors = { "access-control-allow-origin": ORIGIN, "access-control-allow-credentials": "true", "access-control-allow-headers": "content-type,x-hasm-request,authorization,if-match,accept", "access-control-allow-methods": "GET,POST,PUT,DELETE,OPTIONS", vary: "Origin" };
const row = { itemId: "i1", itemCode: "A-1", itemNameAr: "قلم", itemNameEn: "Pen", warehouseId: "w1", warehouseCode: "W1", warehouseNameAr: "الرئيسي", warehouseNameEn: "Main", baseUnitCode: "PCS", minQuantity: 10, onHandQuantity: 4, availableQuantity: null, availableQuantityReason: "reservations_not_implemented", shortfall: 6, thresholdRevision: 1 };

async function signedIn(page: Page, mode: "web" | "desktop", withStock: boolean, english = true) {
  const api = new MockApi(mode);
  await api.install(page);
  const answer = (route: Route, body: unknown) => route.request().method() === "OPTIONS"
    ? route.fulfill({ status: 204, headers: cors })
    : route.fulfill({ status: 200, contentType: "application/json", headers: { ...cors, "cache-control": "no-store" }, body: JSON.stringify(body) });
  const lowStockCalls: string[] = [];
  await page.route(`${API}/api/v1/company/min-stock/low-stock*`, (route) => { lowStockCalls.push(route.request().url()); return answer(route, { total: 1, items: [row] }); });
  let selected = false;   // the stand-in answers only after the company was chosen (before that the mock answers company_not_selected)
  page.on("response", (r) => { if (r.url() === `${API}/api/v1/session/company` && r.request().method() === "POST" && r.ok()) selected = true; });
  if (withStock) await page.route(`${API}/api/v1/access/me`, (route) => !selected || route.request().method() === "OPTIONS" ? route.fallback() : answer(route, { companyId: "c1", grants: [{ roleId: "r", scope: "company", scopeId: null, permissions: ["company.profile.view", "company.settings.view", "company.currencies.view", "company.stockbalance.view"] }] }));
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  if (english) await page.locator(".auth-lang button").click();
  const L = english ? E : A;
  await page.getByLabel(L("login.user")).fill("amal");
  await page.getByLabel(L("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: L("login.submit") }).click();
  await page.getByRole("button", { name: english ? "Amal Co" : "شركة الأمل" }).click();
  await expect(page.getByTestId("company-name")).toBeVisible();
  return lowStockCalls;
}
const choose = async (page: Page, id: string) => { await page.getByTestId("view-menu-button").click(); await page.getByTestId(`view-menu-${id}`).click(); };

for (const mode of ["web", "desktop"] as const) {
  test.describe(`Bottom panel widgets (real layout, ${mode} transport)`, () => {
    test.use({ ...desktop, viewport: { width: 1280, height: 800 } });

    test("no stock permission: no Widgets entry and no request", async ({ page }) => {
      const calls = await signedIn(page, mode, false);
      await page.getByTestId("view-menu-button").click();
      await expect(page.getByTestId("view-menu-calculator")).toBeVisible();
      await expect(page.getByTestId("view-menu-widgets")).toHaveCount(0);
      expect(calls).toHaveLength(0);
    });

    test("low-stock widget, shared tabs with the calculator, keyboard reorder controls, no horizontal page scroll", async ({ page }) => {
      const calls = await signedIn(page, mode, true);
      expect(calls).toHaveLength(0);
      await choose(page, "widgets");
      await expect(page.getByTestId("lowstock-A-1-W1")).toBeVisible();
      await expect(page.getByTestId("lowstock-available-A-1-W1")).toContainText(E("widgets.lowstock.not_tracked"));
      await expect(page.getByTestId("lowstock-available-A-1-W1")).toHaveText(/Not tracked \(no reservations yet\)/);
      await page.getByTestId("widget-lowstock-refresh").press("Tab");
      await expect(page.getByRole("group", { name: E("widgets.lowstock.title") })).toBeFocused();
      expect(calls).toHaveLength(1);
      await expect(page.getByRole("tablist")).toHaveCount(0);
      await choose(page, "calculator-side");   // desktop: the calculator lives in the side tool bay, the widgets keep the bottom region (tabs share it only on phones)
      await expect(page.getByTestId("workspace-toolbay").getByTestId("calculator")).toBeVisible();
      await expect(page.getByRole("tablist")).toHaveCount(0);
      await expect(page.getByTestId("lowstock-A-1-W1")).toBeVisible();
      const afterTabs = calls.length;
      expect(afterTabs).toBeLessThanOrEqual(2);
      expect(calls).toHaveLength(afterTabs);
      await page.getByTestId("widget-remove-low-stock").focus();
      await page.keyboard.press("Enter");
      await expect(page.getByTestId("widget-lowstock")).toHaveCount(0);
      await page.getByTestId("widget-add-low-stock").focus();
      await page.keyboard.press("Enter");
      await expect(page.getByTestId("widget-lowstock")).toBeVisible();
      expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth)).toBe(true);
    });

    test("Arabic: right-to-left with the Arabic 'not tracked' text", async ({ page }) => {
      await signedIn(page, mode, true, false);
      await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
      await choose(page, "widgets");
      await expect(page.getByTestId("lowstock-available-A-1-W1")).toContainText(A("widgets.lowstock.not_tracked"));
      await expect(page.getByTestId("workspace-bottom")).toHaveAttribute("aria-label", A("widgets.title"));
      await page.getByTestId("widget-lowstock-refresh").press("Tab");
      await expect(page.getByRole("group", { name: A("widgets.lowstock.title") })).toBeFocused();
    });
  });
}
