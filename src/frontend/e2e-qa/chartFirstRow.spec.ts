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
    console.log("RM8B", JSON.stringify({ locale, viewport: viewport.name, top: Math.round(row.y), bottom: Math.round(bottom), scrollY }));
    expect(scrollY).toBe(0);
    expect(row.y).toBeGreaterThanOrEqual(0);
    expect(bottom, "complete first row visible at first paint").toBeLessThanOrEqual(height);
    await recorder(page, api, locale, viewport)("rm8b", "first-row");

    await page.getByTestId("account-list-notes").locator("summary").press("Enter");
    await expect(page.getByTestId("outstanding")).toBeInViewport();
    await expect(page.getByTestId("usage-unverified")).toBeVisible();

    if (height === 600) {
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
