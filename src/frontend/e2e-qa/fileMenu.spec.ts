import { expect, test, type Page, type Route } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { API, MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, WORKSPACE_VIEWPORTS, makeDeterministic, recorder, type Locale, type Viewport } from "./capture";

/**
 * Revision 5, slice R5-B2 visual QA: the File menu (Import data) open in the application menu bar, and the shared import screen it opens, in Arabic RTL and English LTR at 1920x1080, 1366x768,
 * 960x600 and a 390 px phone. Evidence for a reviewer to LOOK at; it asserts the state each capture is named after (menu inside the window, no horizontal scroll; the phone header height against main is asserted by e2e/mobile-header.spec.ts) and approves nothing.
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;
const VIEWPORTS: readonly Viewport[] = [...WORKSPACE_VIEWPORTS, { name: "390x844", width: 390, height: 844 }];
const CODES = ["chart-of-accounts", "parties", "inventory-units", "inventory-groups", "inventory-items"] as const;

async function enter(page: Page, locale: Locale, t: (k: string) => string) {
  const api = new MockApi("web");
  api.extraPermissions = ["company.imports.view", "company.imports.upload", "company.items.view", "company.ledgerreports.view"];
  await makeDeterministic(page);
  await api.install(page);
  const json = (body: unknown) => async (route: Route) => route.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify(body) });
  await page.route(`${API}/api/v1/company/imports/adapters`, json({ adapters: CODES.map((code, i) => ({ code, version: 1, nameAr: ["دليل الحسابات", "الأطراف", "وحدات القياس", "مجموعات الأصناف", "الأصناف"][i], nameEn: ["Chart of accounts", "Parties", "Units", "Item groups", "Items"][i], canUpload: true })), limits: { maxFileBytes: 10485760, maxRows: 50000, maxColumns: 50, formats: ["xlsx", "csv"], encodings: ["utf-8"] } }));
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
  test.describe(`file menu ${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });
    test("File > Import data: the open menu, then the import screen", async ({ page }) => {
      const api = await enter(page, locale, t);
      const shot = recorder(page, api, locale, vp);
      const button = page.getByTestId("file-menu-button");
      await expect(button).toBeVisible();
      await expect(button).toHaveText(new RegExp(t("cmd.menu.file")));
      await button.click();
      const item = page.getByTestId("file-import");
      await expect(item).toHaveText(t("cmd.file.import"));
      const box = (await page.getByTestId("file-menu").boundingBox())!;
      expect(box.x, "menu starts inside the window").toBeGreaterThanOrEqual(0);
      expect(box.x + box.width, "menu ends inside the window").toBeLessThanOrEqual(vp.width + 0.5);
      await shot("file-menu", "open", { evidence: [item] });
      await item.click();
      await expect(page).toHaveURL(/#\/company\/imports$/);
      await page.getByRole("button", { name: t("imp.new_title"), exact: true }).click();
      const select = page.getByLabel(t("imp.adapter"));
      await expect(select).toBeVisible();
      await expect(page.locator("html")).toHaveAttribute("dir", locale === "ar" ? "rtl" : "ltr");
      expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth), "no horizontal page scroll").toBe(true);
      await shot("file-menu", "import-screen-opened", { evidence: [select] });
    });
  });
}
