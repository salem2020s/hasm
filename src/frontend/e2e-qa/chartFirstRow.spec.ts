import { expect, test } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, makeDeterministic, recorder } from "./capture";

const viewports = [[2560, 1440], [1920, 1080], [1600, 900], [1366, 768], [1280, 720], [1024, 768], [960, 600]] as const;

for (const locale of LOCALES) for (const [width, height] of viewports) {
  test(`RM-8b chart of accounts ${locale} ${width}x${height}`, async ({ page }) => {
    const viewport = { width, height, name: `${width}x${height}` };
    const t = (key: string) => catalog[locale][key]!;
    await page.setViewportSize(viewport);
    await makeDeterministic(page);
    const api = new MockApi("web");
    api.seedManyAccounts(35);
    await api.install(page);
    await page.goto("/");
    await page.locator("input[name=login]").waitFor();
    if (locale === "en") await page.locator(".auth-lang button").click();
    await expect(page.locator("html")).toHaveAttribute("dir", locale === "ar" ? "rtl" : "ltr");
    await page.getByLabel(t("login.user")).fill("amal");
    await page.getByLabel(t("login.password")).fill(PASSWORD);
    await page.getByRole("button", { name: t("login.submit") }).click();
    await page.getByRole("button", { name: locale === "ar" ? "شركة الأمل" : "Amal Co" }).click();
    await expect(page.getByTestId("company-name")).toBeVisible();
    await page.evaluate(() => { location.hash = "#/company/accounts"; });

    const table = page.getByRole("table", { name: t("accounts.tree") });
    const first = table.locator("tbody tr").first();
    await expect(first).toBeVisible();
    const row = (await first.boundingBox())!;
    const bottom = row.y + row.height;
    const scrollY = await page.evaluate(() => window.scrollY);
    const completeRows = await table.locator("tbody tr").evaluateAll((rows) => rows.filter((entry) => {
      const rect = entry.getBoundingClientRect();
      return rect.top >= 0 && rect.bottom <= window.innerHeight;
    }).length);
    console.log("RM8B", JSON.stringify({ locale, viewport: viewport.name, top: Math.round(row.y), bottom: Math.round(bottom), scrollY, completeRows }));
    expect(scrollY).toBe(0);
    expect(row.y).toBeGreaterThanOrEqual(0);
    expect(bottom, "complete first row visible at first paint").toBeLessThanOrEqual(height);
    await recorder(page, api, locale, viewport)("rm8b", "first-row");

    await expect(page.getByTestId("usage-unverified")).toBeInViewport();
    if (height === 600) await page.getByTestId("account-list-notes").locator("summary").press("Enter");
    await expect(page.getByTestId("outstanding")).toBeInViewport();
    await expect(page.getByTestId("usage-unverified")).toBeVisible();

    if (height === 600) {
      await page.getByTestId("account-list-notes").locator("summary").press("Enter");
      for (const id of ["calculator", "learning", "info"]) {
        await page.getByTestId("view-menu-button").click();
        await page.getByTestId(`view-menu-${id}`).click();
      }
      await expect(page.getByTestId("calculator")).toBeVisible();
      await expect(page.getByTestId("secondary-tabs").getByRole("tab")).toHaveCount(2);
      const combinedRow = (await first.boundingBox())!;
      expect(combinedRow.y).toBeGreaterThanOrEqual(0);
      expect(combinedRow.y + combinedRow.height, "the first row fits vertically with all tools").toBeLessThanOrEqual(height);
      const scrollport = page.getByRole("group", { name: t("accounts.tree"), exact: true });
      const overflow = await scrollport.evaluate((element) => element.scrollWidth - element.clientWidth);
      if (overflow > 1) {
        const rail = page.getByRole("region", { name: t("workspace.table_scroll").replace("{table}", t("accounts.tree")) });
        await expect(rail).toBeInViewport();
        await rail.press("End");
        await expect.poll(() => scrollport.evaluate((element) => Math.abs(element.scrollLeft))).toBeGreaterThan(0);
        await rail.press("Home");
        await expect.poll(() => scrollport.evaluate((element) => Math.abs(element.scrollLeft))).toBe(0);
      }
      console.log("RM8B-COMBINED", JSON.stringify({ locale, top: combinedRow.y, bottom: combinedRow.y + combinedRow.height, overflow }));
      await expect(page.getByTestId("usage-unverified")).toBeInViewport();
      await recorder(page, api, locale, viewport)("rm8b", "combined");
      const toggle = page.getByTestId("report-filters-toggle");
      await expect(toggle).toHaveAttribute("aria-expanded", "false");
      await toggle.press("Enter");
      const search = page.getByLabel(t("accounts.search"));
      await search.fill("7000");
      await search.focus();
      await page.setViewportSize({ width: 1366, height: 768 });
      await page.setViewportSize({ width, height });
      await expect(search).toBeFocused();
      await expect(search).toHaveValue("7000");
      await expect(toggle).toHaveAttribute("aria-expanded", "true");
      await expect(table.locator("tbody tr")).toHaveCount(1);
    }
  });
}
