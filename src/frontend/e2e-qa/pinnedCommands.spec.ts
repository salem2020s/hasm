import { expect, test, type Page, type Route } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { API, MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, WORKSPACE_VIEWPORTS, makeDeterministic, recorder, type Locale, type Viewport } from "./capture";

/**
 * Revision 5, slice R5-4a visual QA: pinned commands (first and marked in the Command Palette, and the customize dialog), in Arabic RTL and English LTR at 1920x1080, 1366x768,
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
  test.describe(`pinned commands ${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });
    test("palette with pins, customize dialog, pin applied", async ({ page }) => {
      const api = await enter(page, locale, t);
      const shot = recorder(page, api, locale, vp);
      const openPalette = async () => { await page.getByTestId("view-menu-button").click(); await page.getByTestId("view-menu-find-commands").click(); await expect(page.getByTestId("command-palette")).toBeVisible(); };
      await openPalette();
      const dialog = page.getByTestId("command-palette");
      await expect(page.getByRole("option").first()).toContainText(t("qa.pinned_in").replace("{group}", t("cmd.menu.go")));
      await shot("pinned-commands", "palette", { evidence: [dialog] });
      await page.getByTestId("command-palette-customize").click();
      const dlg = page.getByTestId("qa-dialog");
      await expect(dlg).toBeVisible();
      await page.getByTestId("qa-opt-go-items").check();
      await expect(page.getByTestId("qa-count")).toContainText("3");
      const box = (await dlg.boundingBox())!;
      expect(box.y + box.height, "dialog inside the window").toBeLessThanOrEqual(vp.height + 0.5);
      expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth), "no horizontal page scroll").toBe(true);
      await expect(page.locator("html")).toHaveAttribute("dir", locale === "ar" ? "rtl" : "ltr");
      const save = page.getByTestId("qa-save");
      await expect(save).toBeInViewport({ ratio: 1 });
      if (vp.name === "960x600") {
        const lastCommand = dlg.getByRole("checkbox").last();
        await lastCommand.focus();
        await expect(lastCommand).toBeInViewport({ ratio: 1 });
        await expect(save).toBeInViewport({ ratio: 1 });
        await page.setViewportSize({ width: 1366, height: 768 });
        await page.setViewportSize({ width: vp.width, height: vp.height });
        await expect(lastCommand).toBeFocused();
        await expect(page.getByTestId("qa-opt-go-items")).toBeChecked();
        await expect(save).toBeInViewport({ ratio: 1 });
      }
      await shot("pinned-commands", "customize", { evidence: [dlg] });
      await save.click();
      await expect(dlg).toHaveCount(0);
      await openPalette();
      await shot("pinned-commands", "palette-after", { evidence: [dialog] });
    });
  });
}
