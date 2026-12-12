import { expect, test, type Page, type Route } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { API, MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, WORKSPACE_VIEWPORTS, makeDeterministic, recorder, type Locale, type Viewport } from "./capture";

/**
 * Revision 5, slice R5-B1 visual QA: the contextual "Import from a file" action on Parties and Chart of accounts and the shared import screen opened with the adapter preselected through a safe
 * deep link, in Arabic RTL and English LTR at 1920x1080, 1366x768, 960x600 and a 390 px phone. Evidence for a reviewer to LOOK at; it asserts the state each capture is named after and approves nothing.
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;
const VIEWPORTS: readonly Viewport[] = [...WORKSPACE_VIEWPORTS, { name: "390x844", width: 390, height: 844 }];
const stamp = "2026-03-01T10:00:00Z";
const CODES = ["chart-of-accounts", "parties", "inventory-units", "inventory-groups", "inventory-items"] as const;
const acc = (id: string, code: string, nameAr: string, nameEn: string, parentId: string | null, isGroup: boolean) => ({ id, code, nameAr, nameEn, parentId, type: "asset", nature: "debit", statement: "balance_sheet", isGroup, isActive: true, postable: !isGroup, hasChildren: isGroup, currencyPolicy: "base", currencyCode: null, template: null, revision: 1, createdAtUtc: stamp, updatedAtUtc: stamp });

async function enter(page: Page, locale: Locale, t: (k: string) => string, hash: string) {
  const api = new MockApi("web");
  api.extraPermissions = ["company.parties.view", "company.parties.create", "company.accounts.view", "company.accounts.create", "company.imports.view", "company.imports.upload"];
  await makeDeterministic(page);
  await api.install(page);
  const json = (body: unknown) => async (route: Route) => route.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify(body) });
  await page.route(`${API}/api/v1/company/parties?**`, json({ parties: [{ id: "p1", code: "C-0001", displayName: locale === "ar" ? "عميل تجريبي" : "Sample customer", isActive: true, linkState: 2, legalNameAr: null, legalNameEn: null, hasOpenRequest: false, revision: 1, createdAtUtc: stamp, updatedAtUtc: stamp }], total: 1 }));
  await page.route(`${API}/api/v1/company/parties/capabilities`, json({ view: true, create: true, update: true, submit: true, configure: true }));
  await page.route(`${API}/api/v1/company/accounts`, json({ accounts: [acc("a1", "1", "الأصول", "Assets", null, true), acc("a2", "1101", "الصندوق", "Cash", "a1", false)], settings: { segmentWidth: 2, autoCodes: true, revision: 0, configured: false }, templates: [], usageChecksImplemented: false, can: { create: true, update: true, activate: true, recode: true, restructure: true, configure: true } }));
  await page.route(`${API}/api/v1/company/imports/adapters`, json({ adapters: CODES.map((code, i) => ({ code, version: 1, nameAr: ["دليل الحسابات", "الأطراف", "وحدات القياس", "مجموعات المواد", "المواد والخدمات"][i], nameEn: ["Chart of accounts", "Parties", "Units of measure", "Item groups", "Items and services"][i], canUpload: true })), limits: { maxFileBytes: 10485760, maxRows: 50000, maxColumns: 50, formats: ["xlsx", "csv"], encodings: ["utf-8"] } }));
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
  await page.evaluate((h) => { window.location.hash = h; }, hash);
  return api;
}

for (const locale of LOCALES) for (const vp of VIEWPORTS) {
  const t = (k: string): string => { const v = catalog[locale][k]; if (v === undefined) throw new Error(`missing catalog key ${k}`); return v; };
  test.describe(`import deep links ${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });
    for (const [name, hash, button, code] of [["parties", "#/company/parties", "pty-import", "parties"], ["accounts", "#/company/accounts", "accounts-import", "chart-of-accounts"]] as const) {
      test(`${name}: the contextual action opens the import screen with the adapter preselected`, async ({ page }) => {
        const api = await enter(page, locale, t, hash);
        const shot = recorder(page, api, locale, vp);
        const action = page.getByTestId(button);
        await expect(action).toBeVisible();
        await expect(action).toHaveText(t("imp.contextual"));
        // Every header action (the primary one included) must stay reachable inside the viewport: five actions on Parties once clipped "New party" at phone width.
        for (const b of await page.locator(".page-actions button").all()) { const box = (await b.boundingBox())!; expect(box.x).toBeGreaterThanOrEqual(0); expect(box.x + box.width).toBeLessThanOrEqual(vp.width); }
        await shot(`import-action-${name}`, "contextual-action", { evidence: [action] });
        await action.click();
        const select = page.getByLabel(t("imp.adapter"));
        await expect(select).toHaveValue(code);
        await expect(page.locator("html")).toHaveAttribute("dir", locale === "ar" ? "rtl" : "ltr");
        expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth), "no horizontal page scroll").toBe(true);
        await shot(`import-action-${name}`, "import-screen-preselected", { evidence: [select] });
      });
    }
    test("an unknown adapter in the link is ignored", async ({ page }) => {
      const api = await enter(page, locale, t, "#/company/imports?adapter=not-an-adapter");
      await page.getByRole("button", { name: t("imp.new_title") }).click();
      const select = page.getByLabel(t("imp.adapter"));
      await expect(select).toHaveValue("chart-of-accounts");
      await recorder(page, api, locale, vp)("import-deep-link", "unknown-adapter-ignored", { evidence: [select] });
    });
  });
}
