import { expect, test, type Page } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "./mockApi";

/** Revision 5 slice R5-1b: the application menu bar. Go opens five existing screens through the normal navigation; keyboard moves between the bar's menus in both directions. */
async function enter(page: Page, lang: "en" | "ar") {
  const L = (k: string) => catalog[lang][k]!;
  const api = new MockApi("web");
  api.extraPermissions = ["company.items.view", "company.ledgerreports.view"];   // the fixture's default grants cover three of the five destinations
  await api.install(page);
  await page.goto("/");
  if (lang === "en") await page.locator(".auth-lang button").click();
  await page.getByLabel(L("login.user")).fill("amal");
  await page.getByLabel(L("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: L("login.submit") }).click();
  await page.getByRole("button", { name: lang === "en" ? "Amal Co" : "شركة الأمل" }).click();
  await expect(page.getByTestId("company-name")).toBeVisible();
}

for (const lang of ["ar", "en"] as const) {
  test.describe(`menu bar ${lang}`, () => {
    test("Go lists the five destinations and opens one; focus lands on the new page content", async ({ page }) => {
      await enter(page, lang);
      await page.getByTestId("go-menu-button").click();
      await expect(page.getByTestId("go-menu").getByRole("menuitem")).toHaveCount(5);
      await page.getByTestId("go-accounting-journal").click();
      await expect(page).toHaveURL(/#\/accounting\/journal$/);
      await page.getByTestId("go-menu-button").click();
      await expect(page.getByTestId("go-accounting-journal")).toHaveAttribute("aria-current", "page");
    });

    test("sidebar geometry is untouched by the header bar: every top-level entry is as wide as its list and not centred (review F1 of PR 466)", async ({ page }) => {
      await enter(page, lang);
      const g = await page.locator(".cascading-menu-vertical > ul.menu-bar").evaluate((ul) => {
        const l = ul.getBoundingClientRect();
        const cs = getComputedStyle(ul);
        return { alignItems: cs.alignItems, widths: Array.from(ul.children).map((c) => Math.round(c.getBoundingClientRect().width)), list: Math.round(l.width), headerBarClass: document.querySelector("[data-testid=app-menu-bar]")!.className };
      });
      expect(g.headerBarClass).toBe("app-menu-bar");
      expect(g.alignItems).not.toBe("center");
      expect(g.widths.length).toBeGreaterThan(3);
      for (const w of g.widths) expect(w).toBe(g.list);
    });

    test("keyboard: the arrow in the reading direction moves from View to Go; ArrowDown opens Go; Escape returns focus", async ({ page }) => {
      await enter(page, lang);
      await page.getByTestId("view-menu-button").focus();
      await page.keyboard.press(lang === "ar" ? "ArrowLeft" : "ArrowRight");
      await expect(page.getByTestId("go-menu-button")).toBeFocused();
      await page.keyboard.press(lang === "ar" ? "ArrowRight" : "ArrowLeft");
      await expect(page.getByTestId("view-menu-button")).toBeFocused();
      await page.keyboard.press(lang === "ar" ? "ArrowLeft" : "ArrowRight");
      await expect(page.getByTestId("go-menu-button")).toBeFocused();
      await page.keyboard.press("ArrowDown");
      await expect(page.getByTestId("go-home")).toBeFocused();
      await page.keyboard.press("Escape");
      await expect(page.getByTestId("go-menu-button")).toBeFocused();
    });
  });
}
