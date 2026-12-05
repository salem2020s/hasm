import { expect, test, type Page, type Route } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { API, MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, WORKSPACE_VIEWPORTS, makeDeterministic, recorder, type Locale, type Viewport } from "./capture";

/**
 * Revision 5, slice R5-3c visual QA: the Command Palette listing many screens (scrollable list) and filtered to a screen found by its sidebar name, in Arabic RTL and English LTR at 1920x1080, 1366x768,
 * 960x600 and a 390 px phone. Evidence for a reviewer to LOOK at; it asserts the state each capture is named after (dialog inside the window, no horizontal scroll) and approves nothing.
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;
const VIEWPORTS: readonly Viewport[] = [...WORKSPACE_VIEWPORTS, { name: "390x844", width: 390, height: 844 }];
const CODES = ["chart-of-accounts", "parties", "inventory-units", "inventory-groups", "inventory-items"] as const;

async function enter(page: Page, locale: Locale, t: (k: string) => string) {
  const api = new MockApi("web");
  api.extraPermissions = ["company.currencies.view", "company.tax.view", "company.pricing.view", "company.numbering.view", "company.fiscalyears.view", "company.parties.view", "company.config.view", "company.imports.view", "company.imports.upload", "company.items.view", "company.ledgerreports.view"];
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
  test.describe(`palette screens ${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });
    test("many screens listed, then one found by its sidebar name and opened", async ({ page }) => {
      const api = await enter(page, locale, t);
      const shot = recorder(page, api, locale, vp);
      await page.getByTestId("view-menu-button").click();
      await page.getByTestId("view-menu-find-commands").click();
      const dialog = page.getByTestId("command-palette");
      await expect(dialog).toBeVisible();
      expect(await page.getByRole("option").count()).toBeGreaterThan(8);
      const box = (await dialog.boundingBox())!;
      expect(box.y + box.height, "dialog inside the window").toBeLessThanOrEqual(vp.height + 0.5);
      expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth), "no horizontal page scroll").toBe(true);
      await shot("palette-screens", "many", { evidence: [dialog] });
      await page.getByTestId("command-palette-input").fill(t("nav.currencies"));
      await expect(page.getByTestId("palette-go.currencies")).toBeVisible();
      await expect(page.getByRole("option")).toHaveCount(1);
      await shot("palette-screens", "found", { evidence: [dialog] });
      await page.getByTestId("command-palette-input").fill(t("nav.currencies"));      // the capture may have moved focus: type again, then Enter
      await page.keyboard.press("Enter");
      await expect(page).toHaveURL(/#\/company\/currencies$/);
    });
  });
}
