import { expect, test } from "@playwright/test";
import { COMPANY, LOCALES, WORKSPACE_VIEWPORTS, tr } from "../e2e-geometry/harness";
import { API, MockApi, PASSWORD } from "../e2e/mockApi";
import { makeDeterministic, recorder } from "./capture";

const stamp = "2026-03-15T10:00:00Z";
const fixtures: Record<string, unknown> = {
  "/parties": { parties: [{ id: "p1", code: "P01", displayName: "Sample Trading", linkState: 1 }], total: 1 },
  "/parties/capabilities": { view: true, create: true, update: true, submit: true, configure: true },
  "/stock-balances": { balances: [{ itemId: "i1", itemCode: "I1", warehouseId: "w1", warehouseCode: "W1", baseUnitCode: "EA", quantity: 3, value: 4, averageUnitCost: 1, method: 1 }], total: 1, totalValue: 4 },
  "/stock-balances/warehouses": { warehouses: [] },
  "/cheques": { items: [{ id: "ch1", direction: "incoming", state: "portfolio", branchId: "b1", partyId: "p1", bankName: "Sample Bank", chequeNumber: "CH-0001", currency: "JOD", amount: "12.345", issueDate: "2026-03-15", dueDate: "2026-03-28", revision: 1, createdAtUtc: stamp, updatedAtUtc: stamp }], total: 1 },
  "/imports": { imports: [{ id: "i1", fileName: "sample.csv", adapter: "parties", status: "uploaded", rowCount: 1, createdAtUtc: stamp, expiresAtUtc: stamp }] },
  "/imports/adapters": { adapters: [{ code: "parties", nameAr: "الأطراف", nameEn: "Parties", version: 1, canUpload: true }], limits: { maxFileBytes: 10485760, maxRows: 50000, maxColumns: 50, formats: ["csv"], encodings: ["utf-8"] } },
  "/imports/settings": { settings: { retentionDays: 30, pendingExpiryDays: 30, revision: 1, configured: true }, can: { configure: false } },
};
const screens = [
  ["parties", "/company/parties", "[data-testid=pty-p1]"],
  ["stock-balances", "/inventory/stock-balances", "[data-testid=bal-I1-W1]"],
  ["cheques", "/accounting/cheques", '[data-testid=cheques-register] tbody tr:has-text("CH-0001")'],
  ["imports", "/company/imports", "[data-testid=imp-row-i1]"],
] as const;

for (const locale of LOCALES) for (const viewport of WORKSPACE_VIEWPORTS) for (const [screen, path, selector] of screens) {
  test(`RM-8b ${screen} ${locale} ${viewport.name}`, async ({ page }) => {
    await page.setViewportSize(viewport);
    await makeDeterministic(page);
    const t = tr(locale);
    const api = new MockApi("web");
    api.extraPermissions = ["company.parties.view", "company.stockbalance.view", "company.cheques.view", "company.imports.view", "company.imports.upload"];
    await api.install(page);
    await page.route((url) => url.origin === API && Object.hasOwn(fixtures, url.pathname.replace("/api/v1/company", "").replace(/\/$/, "")), (route) => route.fulfill({
      json: fixtures[new URL(route.request().url()).pathname.replace("/api/v1/company", "").replace(/\/$/, "")],
      headers: { "access-control-allow-origin": "http://127.0.0.1:4173", "access-control-allow-credentials": "true" },
    }));
    await page.goto("/");
    await page.locator("input[name=login]").waitFor();
    if (locale === "en") await page.locator(".auth-lang button").click();
    await expect(page.locator("html")).toHaveAttribute("dir", locale === "ar" ? "rtl" : "ltr");
    await page.getByLabel(t("login.user")).fill("amal");
    await page.getByLabel(t("login.password")).fill(PASSWORD);
    await page.getByRole("button", { name: t("login.submit") }).click();
    await page.getByRole("button", { name: COMPANY[locale] }).click();
    await expect(page.getByTestId("company-name")).toBeVisible();
    await page.evaluate((route) => { location.hash = route; }, path);
    const row = page.locator(selector).first();
    await expect(row).toBeVisible();
    await expect(row).toBeInViewport();
    const shot = recorder(page, api, locale, viewport);
    for (const state of ["S0", "S2"]) {
      if (state === "S2") {
        for (const id of ["calculator", "learning", "info"]) {
          await page.getByTestId("view-menu-button").click();
          await page.getByTestId(`view-menu-${id}`).click();
        }
        await expect(page.getByTestId("calculator")).toBeVisible();
        await expect(page.getByTestId("secondary-tabs").getByRole("tab")).toHaveCount(2);
      }
      const result = await row.evaluate((element) => {
        const { top, bottom } = element.getBoundingClientRect();
        return { top, bottom, scroll: window.scrollY, overflow: document.documentElement.scrollWidth - innerWidth };
      });
      console.log("RM8B_LIST", JSON.stringify({ screen, locale, viewport: viewport.name, state, ...result }));
      expect.soft(result.scroll).toBe(0);
      expect.soft(result.top).toBeGreaterThanOrEqual(0);
      expect.soft(result.bottom).toBeGreaterThan(result.top);
      expect.soft(result.bottom, `${state} first row fully visible`).toBeLessThanOrEqual(viewport.height + 1);
      expect.soft(result.overflow).toBeLessThanOrEqual(1);
      await shot(`rm8b-${screen}`, state.toLowerCase(), { evidence: [row] });
    }
  });
}
