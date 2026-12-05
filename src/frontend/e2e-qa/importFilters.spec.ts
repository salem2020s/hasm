import { expect, test, type Page, type Route } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { API, MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, WORKSPACE_VIEWPORTS, makeDeterministic, recorder, type Locale, type Viewport } from "./capture";

/**
 * Revision 5, slice R5-B3 visual QA: the adapter and status filters of the shared import list (with and without a filter applied, and a filtered result with no match), in Arabic RTL and
 * English LTR at 1920x1080, 1366x768, 960x600 and a 390 px phone. Evidence for a reviewer to LOOK at; it asserts the state each capture is named after and approves nothing.
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;
const VIEWPORTS: readonly Viewport[] = [...WORKSPACE_VIEWPORTS, { name: "390x844", width: 390, height: 844 }];
const stamp = "2026-03-01T10:00:00Z";
const CODES = ["chart-of-accounts", "parties", "inventory-units", "inventory-groups", "inventory-items"] as const;
const batch = (id: string, adapter: string, fileName: string, status: string) => ({
  id, adapter, adapterVersion: 1, status, fileName, fileKind: "csv", fileSize: 120, fileSha256: "abcdef", keyId: "k1", options: { headers: [], headerRow: 1, encoding: "utf-8", delimiter: ",", sheet: 0 }, sheets: [],
  rowCount: 12, rowsHash: "r", planHash: null, revision: 1, createdBy: "u1", createdAtUtc: stamp, updatedAtUtc: stamp, submittedBy: null, submittedAtUtc: null, expiresAtUtc: "2026-04-01T10:00:00Z", terminalAtUtc: null,
  originalAvailable: true, rowsAvailable: true, purgeAfterUtc: null, mapping: null, plan: null, result: null,
});
const ALL = [batch("b1", "chart-of-accounts", "accounts.csv", "validated"), batch("b2", "parties", "customers.csv", "submitted"), batch("b3", "parties", "suppliers.csv", "applied")];

async function enter(page: Page, locale: Locale, t: (k: string) => string) {
  const api = new MockApi("web");
  api.extraPermissions = ["company.imports.view", "company.imports.upload"];
  await makeDeterministic(page);
  await api.install(page);
  const json = (body: unknown) => async (route: Route) => route.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify(body) });
  await page.route(`${API}/api/v1/company/imports/adapters`, json({ adapters: CODES.map((code, i) => ({ code, version: 1, nameAr: ["دليل الحسابات", "الأطراف", "وحدات القياس", "مجموعات المواد", "المواد والخدمات"][i], nameEn: ["Chart of accounts", "Parties", "Units of measure", "Item groups", "Items and services"][i], canUpload: true })), limits: { maxFileBytes: 10485760, maxRows: 50000, maxColumns: 50, formats: ["xlsx", "csv"], encodings: ["utf-8"] } }));
  await page.route(`${API}/api/v1/company/imports/settings`, json({ settings: { retentionDays: 30, pendingExpiryDays: 30, revision: 1, configured: true }, can: { configure: false } }));
  await page.route(`${API}/api/v1/company/imports/?**`, async (route) => {
    const q = new URL(route.request().url()).searchParams;
    const rows = ALL.filter((b) => (!q.get("adapter") || b.adapter === q.get("adapter")) && (!q.get("status") || b.status === q.get("status")));
    await json({ imports: rows })(route);
  });
  await page.route(`${API}/api/v1/company/imports/`, json({ imports: ALL }));
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  if (locale === "en") { await page.locator(".auth-lang button").click(); await expect(page.locator("html")).toHaveAttribute("lang", "en"); }
  await page.getByLabel(t("login.user")).fill("amal");
  await page.getByLabel(t("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: t("login.submit") }).click();
  await page.getByRole("button", { name: COMPANY[locale] }).click();
  await expect(page.getByTestId("company-name")).toContainText(COMPANY[locale]);
  await page.evaluate(() => { window.location.hash = "#/company/imports"; });
  await expect(page.getByTestId("imp-filters")).toBeVisible();
  return api;
}

for (const locale of LOCALES) for (const vp of VIEWPORTS) {
  const t = (k: string): string => { const v = catalog[locale][k]; if (v === undefined) throw new Error(`missing catalog key ${k}`); return v; };
  test.describe(`import filters ${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });
    test("unfiltered, adapter-filtered and no-match states", async ({ page }) => {
      const api = await enter(page, locale, t);
      const shot = recorder(page, api, locale, vp);
      const filters = page.getByTestId("imp-filters");
      await expect(page.getByTestId("imp-list").locator("tbody tr")).toHaveCount(3);
      await shot("import-filters", "unfiltered", { evidence: [filters] });
      await page.getByLabel(t("imp.col.adapter"), { exact: true }).selectOption("parties");
      await expect(page.getByTestId("imp-list").locator("tbody tr")).toHaveCount(2);
      await expect(page.getByTestId("imp-filter-clear")).toBeVisible();
      await shot("import-filters", "adapter-filtered", { evidence: [filters] });
      await page.getByLabel(t("imp.filter_status"), { exact: true }).selectOption("rejected");
      await expect(page.getByTestId("imp-none")).toHaveText(t("imp.none_filtered"));
      await expect(page.locator("html")).toHaveAttribute("dir", locale === "ar" ? "rtl" : "ltr");
      expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth), "no horizontal page scroll").toBe(true);
      await shot("import-filters", "no-match", { evidence: [filters, page.getByTestId("imp-none")] });
      await page.getByTestId("imp-filter-clear").click();
      await expect(page.getByTestId("imp-list").locator("tbody tr")).toHaveCount(3);
    });
  });
}
