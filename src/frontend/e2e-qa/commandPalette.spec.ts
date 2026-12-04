import { expect, test, type Page, type Route } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { API, MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, WORKSPACE_VIEWPORTS, makeDeterministic, recorder, type Locale, type Viewport } from "./capture";

/**
 * Revision 5, slice R5-5a visual QA: the Command Palette opened from the View menu (empty, filtered by a typed word, and with no match), and the import screen it opens, in Arabic RTL and English LTR at 1920x1080, 1366x768,
 * 960x600 and a 390 px phone. Evidence for a reviewer to LOOK at; it asserts the state each capture is named after (dialog inside the window, no horizontal scroll) and approves nothing.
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
  test.describe(`command palette ${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });
    test("Find commands: open, filtered, no match, then run a command", async ({ page }) => {
      const api = await enter(page, locale, t);
      const shot = recorder(page, api, locale, vp);
      await page.getByTestId("view-menu-button").click();
      await page.getByTestId("view-menu-find-commands").click();
      const dialog = page.getByTestId("command-palette");
      const input = page.getByTestId("command-palette-input");
      await expect(dialog).toBeVisible();
      await expect(input).toBeFocused();
      const box = (await dialog.boundingBox())!;
      expect(box.x, "dialog starts inside the window").toBeGreaterThanOrEqual(0);
      expect(box.x + box.width, "dialog ends inside the window").toBeLessThanOrEqual(vp.width + 0.5);
      expect(box.y + box.height, "dialog ends inside the window").toBeLessThanOrEqual(vp.height + 0.5);
      await shot("command-palette", "open", { evidence: [dialog] });
      // the user's text-size preference (D-309) must reach the palette: label, status, menu name and option height scale with the shared tokens
      const measure = () => page.evaluate(() => {
        const px = (sel: string) => { const el = document.querySelector(sel) as HTMLElement; const cs = getComputedStyle(el); return { font: parseFloat(cs.fontSize), height: el.getBoundingClientRect().height }; };
        return { label: px(".palette-label"), status: px(".palette-status"), group: px(".palette-option-group"), option: px(".palette-option"), input: px(".palette-input") };
      });
      const normal = await measure();
      await page.evaluate(() => document.documentElement.setAttribute("data-text-size", "xlarge"));
      const big = await measure();
      expect(big.label.font, "label scales").toBeGreaterThan(normal.label.font);
      expect(big.status.font, "status scales").toBeGreaterThan(normal.status.font);
      expect(big.group.font, "menu name scales").toBeGreaterThan(normal.group.font);
      expect(big.option.height, "option height scales").toBeGreaterThan(normal.option.height);
      expect(big.input.height, "input scales").toBeGreaterThanOrEqual(normal.input.height);
      const bigBox = (await dialog.boundingBox())!;
      expect(bigBox.y + bigBox.height, "still inside the window at xlarge").toBeLessThanOrEqual(vp.height + 0.5);
      expect(bigBox.x + bigBox.width).toBeLessThanOrEqual(vp.width + 0.5);
      await shot("command-palette", "open-xlarge", { evidence: [dialog] });
      await page.evaluate(() => document.documentElement.removeAttribute("data-text-size"));
      await input.fill(t("cmd.file.import").slice(0, 4));
      await expect(page.getByRole("option")).toHaveCount(1);
      await shot("command-palette", "filtered", { evidence: [dialog] });
      await input.fill("zzzz");
      await expect(page.getByRole("option")).toHaveCount(0);
      await expect(page.getByTestId("command-palette-status")).toHaveText(t("cmd.palette.none"));
      await shot("command-palette", "no-match", { evidence: [dialog] });
      await input.fill(t("cmd.file.import").slice(0, 4));
      await page.keyboard.press("Enter");
      await expect(page).toHaveURL(/#\/company\/imports$/);
      await expect(dialog).toHaveCount(0);
      await expect(page.locator("html")).toHaveAttribute("dir", locale === "ar" ? "rtl" : "ltr");
      expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth), "no horizontal page scroll").toBe(true);
    });
  });
}
