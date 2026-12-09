// UI-LEARN-639 evidence capture (mock API, production CSS). Run by playwright.ev639.config.ts; copy kept in docs/QA/.../ui-learn-639/capture.spec.ts.
import { devices, expect, test, type Page } from "@playwright/test";
import { writeFileSync } from "node:fs";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "../e2e/mockApi";

const OUT = process.env.EV_OUT!;
const { defaultBrowserType: _d, ...desktop } = devices["Desktop Chrome"]!;
const E = (k: string) => catalog.en[k]!;
const PAGES: [string, string][] = [
  ["journal", "#/accounting/journal"], ["chart-of-accounts", "#/company/accounts"], ["ledger-reports", "#/accounting/reports"],
  ["financial-statements", "#/accounting/statements"], ["parties", "#/company/parties"], ["cash-vouchers", "#/accounting/cash-vouchers"],
  ["inventory-items", "#/inventory/items"], ["stock-documents", "#/inventory/stock-documents"],
];
const SIZES: [number, number][] = [[1920, 1080], [1366, 768], [960, 600]];
async function signedIn(page: Page) {
  const api = new MockApi("web");
  api.prefs.set("learningMode|", { value: true, revision: 1 });
  await api.install(page);
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  await page.locator(".auth-lang button").click();
  await page.getByLabel(E("login.user")).fill("amal");
  await page.getByLabel(E("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: E("login.submit") }).click();
  await page.getByRole("button", { name: "Amal Co" }).click();
  await expect(page.getByTestId("company-name")).toBeVisible();
}
test.use({ ...desktop, deviceScaleFactor: 2 });
const results: unknown[] = [];
for (const lang of ["en", "ar"] as const) for (const [w, h] of SIZES) {
  test(`${lang} ${w}x${h}`, async ({ page }) => {
    test.setTimeout(180_000);
    await page.setViewportSize({ width: w, height: h });
    await signedIn(page);
    if (lang === "ar") await page.getByRole("button", { name: "العربية" }).click();
    let opened = false;
    for (const [name, hash] of PAGES) {
      await page.evaluate((x) => { window.location.hash = x; }, hash);
      if (!opened) { await page.getByTestId("view-menu-button").click(); await page.getByTestId("view-menu-learning").click(); opened = true; }
      const panel = page.getByTestId("learning-panel");
      await expect(panel).toBeVisible();
      await expect(panel.locator("h3, h2, [data-testid=learning-what]").first()).toBeVisible();
      await page.waitForTimeout(300);
      await page.screenshot({ path: `${OUT}/${lang}-${w}x${h}-${name}.png` });
      const m = await page.evaluate(() => {
        const p = document.querySelector("[data-testid=learning-panel]") as HTMLElement;
        const de = document.documentElement;
        const hd = [...p.querySelectorAll("h1,h2,h3,h4,summary")].map((e) => (e.textContent ?? "").trim());
        return { dir: p.getAttribute("dir"), pageId: p.getAttribute("data-page-id"), panelScrollW: p.scrollWidth, panelClientW: p.clientWidth, panelScrollH: p.scrollHeight, panelClientH: p.clientHeight, docScrollW: de.scrollWidth, docClientW: de.clientWidth, headings: hd };
      });
      results.push({ lang, w, h, name, ...m });
    }
  });
}
test.afterAll(() => writeFileSync(`${OUT}/measurements.json`, JSON.stringify(results, null, 1)));
