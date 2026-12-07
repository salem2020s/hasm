import { expect, test } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { API, MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, WORKSPACE_VIEWPORTS, makeDeterministic, recorder } from "./capture";

// Chromium's Playwright default hides native scrollbars in headless captures.
test.use({ launchOptions: {
  executablePath: process.env.QA_CHROMIUM_PATH,
  ignoreDefaultArgs: ["--hide-scrollbars"],
} });

for (const locale of LOCALES) for (const size of WORKSPACE_VIEWPORTS) for (const screen of ["commercial", "stock"] as const) {
  test(`wide populated ${screen} table stays scrollable on both axes (${locale}, ${size.name})`, async ({ page }) => {
    const t = (key: string) => catalog[locale][key]!;
    await page.setViewportSize(size);
    await makeDeterministic(page);
    const api = new MockApi("web");
    api.extraPermissions = ["company.stockdocs.view", "company.commercialdocs.view", "company.commercialdocs.update", "company.commercialdocs.create"];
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
    const stockPrefix = `${API}/api/v1/company/stock-documents`;
    await page.route((url) => url.href.startsWith(stockPrefix), async (route) => {
      const path = new URL(route.request().url()).pathname;
      const stock = documents.map((doc) => ({
        ...doc, docType: 1, number: doc.officialNumber, targetWarehouseId: "w1",
        reference: "SYN-REGIONAL-WAREHOUSE-TRANSFER-".repeat(4) + doc.id, lineCount: 2, revision: 1,
      }));
      const json = path.endsWith("/capabilities") ? { view: ["w1"], create: ["w1"], update: [], submit: [], approve: [], cancel: [], post: [], reverse: [] }
        : path.endsWith("/warehouses") ? { warehouses: [{ id: "w1", code: "W1", nameAr: "مستودع تجريبي", nameEn: "Sample warehouse" }] }
        : { documents: stock, total: stock.length };
      await route.fulfill({ json, headers: { "access-control-allow-origin": "http://127.0.0.1:4173", "access-control-allow-credentials": "true" } });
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
    await page.evaluate((path) => { location.hash = path; }, screen === "commercial" ? "#/commercial/documents" : "#/inventory/stock-documents");
    const table = page.getByTestId(screen === "commercial" ? "commdocs-table" : "stockdocs-table");
    const label = t(screen === "commercial" ? "commdoc.list" : "stock.list");
    await expect(table.locator("tbody tr")).toHaveCount(50);
    for (const id of ["status", "calculator", "learning", "info"]) {
      await page.getByTestId("view-menu-button").click();
      await page.getByTestId(`view-menu-${id}`).click();
    }
    await expect(page.getByTestId("workspace-footer")).toBeVisible();
    const viewport = page.getByRole("group", { name: label, exact: true });
    const rail = page.locator(".workspace-table-scroll").getByRole("region", { name: t("workspace.table_scroll").replace("{table}", label), exact: true });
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
    expect(max).toBeGreaterThan(0);
    const verticalRange = await viewport.evaluate((el) => el.scrollHeight - el.clientHeight);
    expect(verticalRange).toBeGreaterThan(0);
    const scrollbars = await viewport.evaluate((el) => {
      const owner = el as HTMLDivElement;
      const css = getComputedStyle(owner);
      return {
        horizontal: owner.offsetHeight - owner.clientHeight - parseFloat(css.borderTopWidth) - parseFloat(css.borderBottomWidth),
        vertical: owner.offsetWidth - owner.clientWidth - parseFloat(css.borderLeftWidth) - parseFloat(css.borderRightWidth),
      };
    });
    expect(scrollbars.horizontal, "only the rail occupies horizontal scrollbar space").toBeLessThanOrEqual(1);
    expect(scrollbars.vertical, "the table retains its native vertical scrollbar").toBeGreaterThan(1);
    const railHeight = await rail.evaluate((el) => el.getBoundingClientRect().height);
    expect(railHeight).toBeGreaterThan(0);
    const expectEnd = async (target: typeof rail) => {
      await expect.poll(() => target.evaluate((el, end) => Math.abs(el.scrollLeft - end), sign * max)).toBeLessThanOrEqual(1);
    };
    await rail.focus();
    await page.keyboard.press("End");
    await expectEnd(viewport);
    await expectEnd(rail);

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
    await expectEnd(viewport);
    await recorder(page, api, locale, size)(`workspace-scroll-${screen}`, "both-axes");
    await rail.focus();
    await page.setViewportSize({ width: 2560, height: 1440 });
    await expect.poll(async () => {
      const overflowing = await range() > 0;
      const railVisible = await rail.isVisible();
      const viewportFocused = await viewport.and(page.locator(":focus")).count() === 1;
      const railFocused = overflowing && await rail.and(page.locator(":focus")).count() === 1;
      return railVisible === overflowing && (viewportFocused || railFocused);
    }, { message: "resize matches measured horizontal overflow and keeps focus in the table or rail" }).toBe(true);
    const resizedRange = await range();
    await expect(table.locator("tbody tr")).toHaveCount(50);
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(2560);
    console.log("SCROLL551", JSON.stringify({ locale, screen, size: size.name, railHeight, verticalRange, range: max, resizedRange, rows: documents.length }));
  });
}
