import { expect, test } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { API, MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, makeDeterministic, recorder } from "./capture";

for (const locale of LOCALES) {
  test(`wide populated commercial table stays scrollable on both axes (${locale})`, async ({ page }) => {
    const t = (key: string) => catalog[locale][key]!;
    const size = { width: 960, height: 600, name: "960x600" };
    await page.setViewportSize(size);
    await makeDeterministic(page);
    const api = new MockApi("web");
    api.extraPermissions = ["company.commercialdocs.view", "company.commercialdocs.update", "company.commercialdocs.create"];
    await api.install(page);

    const type = "commercial_test_" + "regional_warehouse_consolidation_".repeat(4);
    const documents = Array.from({ length: 50 }, (_, index) => ({
      id: `scroll-${index}`, docType: type, officialNumber: `SYN-2026-${index + 1}`,
      documentDate: "2026-03-05", branchId: "b1", partyId: "p1", status: 1,
      currency: "JOD", totalGross: 125.125 + index
    }));
    const prefix = `${API}/api/v1/company/commercial-documents`;
    await page.route((url) => url.href.startsWith(prefix), async (route) => {
      if (route.request().method() !== "GET") return route.fallback();
      const p = new URL(route.request().url()).pathname;
      return route.fulfill({
        json: p.endsWith("/types") ? { types: [type] } : { documents, total: documents.length },
        headers: { "access-control-allow-origin": "http://127.0.0.1:4173", "access-control-allow-credentials": "true" },
      });
    });
    await page.goto("/");
    await page.locator("input[name=login]").waitFor();
    if (locale === "en") await page.locator(".auth-lang button").click();
    await expect(page.locator("html")).toHaveAttribute("lang", locale);
    await page.getByLabel(t("login.user")).fill("amal");
    await page.getByLabel(t("login.password")).fill(PASSWORD);
    await page.getByRole("button", { name: t("login.submit") }).click();
    await page.getByRole("button", { name: locale === "ar" ? "شركة الأمل" : "Amal Co" }).click();
    await expect(page.getByTestId("company-name")).toBeVisible();
    await page.evaluate(() => { location.hash = "#/commercial/documents"; });
    const table = page.getByTestId("commdocs-table");
    await expect(table.locator("tbody tr")).toHaveCount(50);
    for (const id of ["status", "calculator", "learning", "info"]) {
      await page.getByTestId("view-menu-button").click();
      await page.getByTestId(`view-menu-${id}`).click();
    }
    await expect(page.getByTestId("workspace-footer")).toBeVisible();
    const viewport = page.getByRole("group", { name: t("commdoc.list"), exact: true });
    const rail = page.locator(".workspace-table-scroll").getByRole("region", { name: t("commdoc.list"), exact: true });
    // Open the table in the workspace without scrolling its rows or traversing the document.
    await viewport.evaluate((el) => el.scrollIntoView({ block: "start" }));
    expect(await viewport.evaluate((el) => el.scrollTop)).toBe(0);
    await expect(rail).toBeInViewport({ ratio: 1 });
    await expect.poll(async () => {
      const railBox = (await rail.boundingBox())!;
      const footer = (await page.getByTestId("workspace-footer").boundingBox())!;
      return railBox.y + railBox.height - footer.y;
    }, { message: "the rail stays above the status footer" }).toBeLessThanOrEqual(1);
    const sign = locale === "ar" ? -1 : 1;
    const range = () => viewport.evaluate((el) => el.scrollWidth - el.clientWidth);
    const max = await range();
    expect(max).toBeGreaterThan(100);
    await rail.focus();
    await page.keyboard.press("End");
    await expect.poll(() => viewport.evaluate((el) => el.scrollLeft)).toBe(sign * max);
    await expect.poll(() => rail.evaluate((el) => el.scrollLeft)).toBe(sign * max);

    await viewport.focus();
    await page.keyboard.press("PageDown");
    await expect.poll(() => viewport.evaluate((el) => el.scrollTop)).toBeGreaterThan(0);
    const last = table.locator("tbody tr").last().getByRole("button");
    await last.scrollIntoViewIfNeeded();
    await expect(last).toBeInViewport({ ratio: 1 });
    await expect(rail).toBeInViewport({ ratio: 1 });
    await rail.focus();
    await page.keyboard.press("Home");
    await expect.poll(() => viewport.evaluate((el) => el.scrollLeft)).toBe(0);
    await rail.hover();
    await page.mouse.wheel(sign * 120, 0);
    await expect.poll(() => viewport.evaluate((el) => Math.abs(el.scrollLeft))).toBeGreaterThan(0);
    await page.keyboard.press("End");
    await expect.poll(() => viewport.evaluate((el) => el.scrollLeft)).toBe(sign * max);
    await recorder(page, api, locale, size)("workspace-scroll", "both-axes");
    await rail.focus();
    await page.setViewportSize({ width: 2560, height: 1440 });
    await expect(rail).toHaveCount(0);
    await expect(viewport).toBeFocused();
    await expect(table.locator("tbody tr")).toHaveCount(50);
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(2560);
    console.log("SCROLL551", JSON.stringify({ locale, range: max, rows: documents.length }));
  });
}
