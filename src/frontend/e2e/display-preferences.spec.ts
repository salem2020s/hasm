import { devices, expect, test, type Page } from "@playwright/test";
import { MockApi, PASSWORD } from "./mockApi";

/** Text size and density (W1-S5, D-309) in the REAL production CSS: tokens re-defined per step, no overflow, AR RTL and EN LTR, persistence, keyboard. */
const { defaultBrowserType: _d, ...desktop } = devices["Desktop Chrome"]!;

async function signedIn(page: Page) {
  const api = new MockApi("web");
  api.seedJournalEntry();
  await api.install(page);
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  await page.locator(".auth-lang button").click();
  await page.locator("input[name=login]").fill("amal");
  await page.locator("input[name=password]").fill(PASSWORD);
  await page.locator("form button[type=submit]").first().click();
  await page.getByRole("button", { name: "Amal Co" }).click();
  await expect(page.getByTestId("company-name")).toBeVisible();
}
const choose = async (page: Page, id: string) => { await page.getByTestId("view-menu-button").click(); await page.getByTestId(`view-menu-${id}`).click(); await page.keyboard.press("Escape"); };
const px = (page: Page, sel: string, prop: string) => page.locator(sel).first().evaluate((el, p) => parseFloat(getComputedStyle(el).getPropertyValue(p)), prop);
const noHScroll = (page: Page) => page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth + 1);

test.describe("Display preferences (real layout)", () => {
  test.use({ ...desktop, viewport: { width: 1280, height: 800 } });

  for (const arabic of [false, true]) {
    test(`text size and density change tokens, never overflow, persist across reload (${arabic ? "AR RTL" : "EN LTR"})`, async ({ page }) => {
      await signedIn(page);
      await page.evaluate(() => { window.location.hash = "#/company/accounts"; });
      if (arabic) await page.getByRole("button", { name: "العربية" }).click();
      await expect(page.locator(".data-table").first()).toBeVisible();
      const root = page.locator("html");
      await expect(root).toHaveAttribute("dir", arabic ? "rtl" : "ltr");
      const cell0 = await px(page, ".data-table td", "font-size");
      const btn0 = await px(page, "button[data-testid=view-menu-button]", "min-height");
      await choose(page, "text-xlarge");
      await expect(root).toHaveAttribute("data-text-size", "xlarge");
      expect(await px(page, ".data-table td", "font-size")).toBe(cell0 + 2);
      await choose(page, "density-comfortable");
      await expect(root).toHaveAttribute("data-density", "comfortable");
      expect(await px(page, "button[data-testid=view-menu-button]", "min-height")).toBeGreaterThan(btn0);
      expect(await noHScroll(page)).toBe(true);
      await page.reload();
      await expect(page.locator(".data-table").first()).toBeVisible();
      await expect(root).toHaveAttribute("data-text-size", "xlarge");
      await expect(root).toHaveAttribute("data-density", "comfortable");
      await choose(page, "text-default");
      await choose(page, "density-compact");
      await expect(root).not.toHaveAttribute("data-text-size", /.*/);
      await expect(root).not.toHaveAttribute("data-density", /.*/);
      expect(await px(page, ".data-table td", "font-size")).toBe(cell0);
    });
  }

  test("the menu radios are keyboard operable and expose the current choice", async ({ page }) => {
    await signedIn(page);
    await page.getByTestId("view-menu-button").focus();
    await page.keyboard.press("ArrowUp"); // last entry: Reset
    await expect(page.getByTestId("view-menu-reset")).toBeFocused();
    await page.keyboard.press("ArrowUp"); // separator is skipped: last density radio
    await expect(page.getByTestId("view-menu-density-comfortable")).toBeFocused();
    await page.keyboard.press("Enter");
    await expect(page.getByTestId("view-menu-density-comfortable")).toHaveAttribute("aria-checked", "true");
    await expect(page.getByTestId("view-menu-density-compact")).toHaveAttribute("aria-checked", "false");
    await expect(page.locator("html")).toHaveAttribute("data-density", "comfortable");
  });

  for (const vp of [{ width: 390, height: 667 }, { width: 844, height: 390 }]) {
    test(`the View menu at extra large + comfortable stays inside a ${vp.width}x${vp.height} viewport and every entry is reachable by keyboard`, async ({ page }) => {
      await page.setViewportSize(vp);
      await signedIn(page);
      await choose(page, "text-xlarge");
      await choose(page, "density-comfortable");
      await page.getByTestId("view-menu-button").click();
      const menu = page.getByTestId("view-menu");
      const box = (await menu.boundingBox())!;
      expect(box.y + box.height).toBeLessThanOrEqual(vp.height + 1);
      await page.getByTestId("view-menu-reset").focus();
      await expect(page.getByTestId("view-menu-reset")).toBeInViewport();
      await page.getByTestId("view-menu-focus").focus();
      await expect(page.getByTestId("view-menu-focus")).toBeInViewport();
      await page.keyboard.press("Escape");
      await expect(menu).toHaveCount(0);
    });
  }
});
