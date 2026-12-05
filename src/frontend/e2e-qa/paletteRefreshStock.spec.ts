import { expect, test, type Page, type Route } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { API, MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, WORKSPACE_VIEWPORTS, makeDeterministic, recorder, type Locale, type Viewport } from "./capture";

/**
 * Revision 5, slice R5-3b batch 2 visual QA: the Command Palette offering "Refresh this list" on a list screen (Stock documents) and running it, in Arabic RTL and English LTR at 1920x1080, 1366x768,
 * 960x600 and a 390 px phone. Evidence for a reviewer to LOOK at; it asserts the state each capture is named after (dialog inside the window, no horizontal scroll) and approves nothing.
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;
const VIEWPORTS: readonly Viewport[] = [...WORKSPACE_VIEWPORTS, { name: "390x844", width: 390, height: 844 }];
const CODES = ["chart-of-accounts", "parties", "inventory-units", "inventory-groups", "inventory-items"] as const;

async function enter(page: Page, locale: Locale, t: (k: string) => string) {
  const api = new MockApi("web");
  api.extraPermissions = ["company.stockdocs.view", "company.imports.view", "company.imports.upload", "company.items.view", "company.ledgerreports.view"];
  await makeDeterministic(page);
  await api.install(page);
  const json = (body: unknown) => async (route: Route) => route.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify(body) });
  await page.route(`${API}/api/v1/company/imports/adapters`, json({ adapters: CODES.map((code, i) => ({ code, version: 1, nameAr: ["دليل الحسابات", "الأطراف", "وحدات القياس", "مجموعات الأصناف", "الأصناف"][i], nameEn: ["Chart of accounts", "Parties", "Units", "Item groups", "Items"][i], canUpload: true })), limits: { maxFileBytes: 10485760, maxRows: 50000, maxColumns: 50, formats: ["xlsx", "csv"], encodings: ["utf-8"] } }));
  let lists = 0;
  await page.route(`${API}/api/v1/company/stock-documents/capabilities`, json({ view: ["w1"], create: [], update: [], submit: [], approve: [], cancel: [] }));
  await page.route(`${API}/api/v1/company/stock-documents/warehouses`, json({ warehouses: [{ id: "w1", code: "W1", nameAr: "المخزن الرئيسي", nameEn: "Main store", isActive: true }] }));
  await page.route(`${API}/api/v1/company/stock-documents?**`, async (route) => { lists++; await json({ documents: [], total: 0 })(route); });
  await page.route(`${API}/api/v1/company/stock-documents`, async (route) => { lists++; await json({ documents: [], total: 0 })(route); });
  (page as unknown as { lists: () => number }).lists = () => lists;
  await page.route(`${API}/api/v1/company/imports/?**`, json({ imports: [] }));
  await page.route(`${API}/api/v1/company/imports/`, json({ imports: [] }));
  await page.route(`${API}/api/v1/company/imports/settings`, json({ settings: { retentionDays: 30, pendingExpiryDays: 30, revision: 1, configured: true }, can: { configure: false } }));
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  if (locale === "en") { await page.locator(".auth-lang button").click(); await expect(page.locator("html")).toHaveAttribute("lang", "en"); }
  await page.getByLabel(t("login.user")).fill("amal");
  await page.getByLabel(t("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: t("login.submit") }).click();
  await page.getByRole("button", { name: COMPANY[locale] }).click();
  await expect(page.getByTestId("company-name")).toContainText(COMPANY[locale]);
  return api;
}

for (const locale of LOCALES) for (const vp of VIEWPORTS) {
  const t = (k: string): string => { const v = catalog[locale][k]; if (v === undefined) throw new Error(`missing catalog key ${k}`); return v; };
  test.describe(`palette refresh stock ${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });
    test("Refresh this list is offered on the list screen and reloads it", async ({ page }) => {
      const api = await enter(page, locale, t);
      const shot = recorder(page, api, locale, vp);
      await page.evaluate(() => { window.location.hash = "#/inventory/stock-documents"; });
      await expect(page.getByTestId("stockdocs-toolbar")).toBeVisible();
      const lists = (page as unknown as { lists: () => number }).lists;
      const before = lists();
      await page.getByTestId("view-menu-button").click();
      await page.getByTestId("view-menu-find-commands").click();
      const dialog = page.getByTestId("command-palette");
      await expect(dialog).toBeVisible();
      await page.getByTestId("command-palette-input").fill(t("cmd.view.refresh"));
      await expect(page.getByTestId("palette-view.refresh")).toBeVisible();
      const box = (await dialog.boundingBox())!;
      expect(box.y + box.height, "dialog inside the window").toBeLessThanOrEqual(vp.height + 0.5);
      expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth), "no horizontal page scroll").toBe(true);
      await shot("palette-refresh-stock", "offered", { evidence: [dialog, page.getByTestId("palette-view.refresh")] });
      await page.getByTestId("command-palette-input").fill(t("cmd.view.refresh"));
      await page.keyboard.press("Enter");
      await expect.poll(() => lists()).toBeGreaterThan(before);
      await expect(page.getByTestId("stockdocs-toolbar")).toBeVisible();
    });
  });
}
