import { devices, expect, test, type Page } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "./mockApi";

/**
 * View menu and Focus Mode (W1-S2) in the REAL production CSS and layout: keyboard operation, Focus Mode hides the sidebar and the Learning panel and
 * restores the exact previous layout, typed input survives, AR RTL / EN LTR, persistence across a reload (device-local preference adapter).
 */
const { defaultBrowserType: _d, ...desktop } = devices["Desktop Chrome"]!;
const E = (k: string) => catalog.en[k]!;
const A = (k: string) => catalog.ar[k]!;

async function signedIn(page: Page) {
  const api = new MockApi("web");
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
const go = (page: Page, hash: string) => page.evaluate((h) => { window.location.hash = h; }, hash);
const choose = async (page: Page, id: string) => { await page.getByTestId("view-menu-button").click(); await page.getByTestId(`view-menu-${id}`).click(); };

test.describe("View menu and Focus Mode (real layout)", () => {
  test.use({ ...desktop, viewport: { width: 1280, height: 800 } });

  test("keyboard-operable menu; Focus Mode hides sidebar and Learning panel, keeps typed input, restores the layout, stores the flags", async ({ page }) => {
    await signedIn(page);
    await go(page, "#/accounting/journal");
    const btn = page.getByTestId("view-menu-button");
    // keyboard: ArrowDown opens on the first entry, Escape closes and returns focus to the button
    await btn.focus();
    await page.keyboard.press("ArrowDown");
    await expect(page.getByTestId("view-menu-learning")).toBeFocused();
    await page.keyboard.press("Escape");
    await expect(page.getByTestId("view-menu")).toHaveCount(0);
    await expect(btn).toBeFocused();

    await choose(page, "learning");
    await expect(page.getByTestId("workspace-secondary")).toBeVisible();
    await page.getByRole("button", { name: E("jrn.new") }).click();
    const debit = page.getByLabel(E("jrn.debit")).first();
    await debit.fill("77.25");
    const sidebarBox = await page.getByTestId("sidebar").boundingBox();
    expect(sidebarBox!.width).toBeGreaterThan(100);
    const contentBefore = await page.locator("#content").boundingBox();

    await choose(page, "focus");
    await expect(page.getByTestId("sidebar")).toBeHidden();
    await expect(page.getByTestId("workspace-secondary")).toHaveCount(0);
    await expect(page.getByTestId("company-name")).toBeVisible(); // top bar stays
    await expect(page.getByLabel(E("jrn.debit")).first()).toHaveValue("77.25");
    const contentFocus = await page.locator("#content").boundingBox();
    expect(contentFocus!.width).toBeGreaterThan(contentBefore!.width);

    // persisted by the device-local adapter (a reload would end the mock session, so the stored flags are checked)
    const stored = await page.evaluate(() => [localStorage.getItem("hasm.pref.v1.workspace.focus"), localStorage.getItem("hasm.pref.v1.workspace.layout")]);
    expect(stored[0]).toBe("true");
    expect(JSON.parse(stored[1]!).secondary.visible).toBe(true);

    await page.getByTestId("view-menu-button").click();
    await expect(page.getByTestId("view-menu-focus")).toHaveAttribute("aria-checked", "true");
    await page.getByTestId("view-menu-focus").click();
    await expect(page.getByTestId("sidebar")).toBeVisible();
    await expect(page.getByTestId("workspace-secondary")).toBeVisible();
    await expect(page.getByLabel(E("jrn.debit")).first()).toHaveValue("77.25");
    expect(await page.evaluate(() => localStorage.getItem("hasm.pref.v1.workspace.focus"))).toBeNull();
  });

  test("Arabic RTL: menu mirrors to the inline-end edge, labels are Arabic, Reset Workspace Layout restores the defaults", async ({ page }) => {
    await signedIn(page);
    await go(page, "#/accounting/journal");
    await page.getByRole("button", { name: "العربية" }).click();
    await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
    await page.getByTestId("view-menu-button").click();
    await expect(page.getByTestId("view-menu-focus")).toHaveText(new RegExp(A("view.focus")));
    const [b, m] = await Promise.all([page.getByTestId("view-menu-button").boundingBox(), page.getByTestId("view-menu").boundingBox()]);
    expect(Math.abs(m!.x - b!.x)).toBeLessThan(m!.width); // anchored to the button, aligned to the inline-end (left in RTL)
    expect(m!.x).toBeLessThanOrEqual(b!.x + 1);
    await page.getByTestId("view-menu-learning").click();
    await expect(page.getByTestId("workspace-secondary")).toBeVisible();
    await choose(page, "focus");
    await expect(page.getByTestId("sidebar")).toBeHidden();
    await choose(page, "reset");
    await expect(page.getByTestId("sidebar")).toBeVisible();
    await expect(page.getByTestId("workspace-secondary")).toHaveCount(0);
  });

  test("choosing Learning Mode while Focus Mode is on leaves Focus Mode and shows the panel", async ({ page }) => {
    await signedIn(page);
    await go(page, "#/accounting/journal");
    await choose(page, "learning");
    await choose(page, "focus");
    await expect(page.getByTestId("workspace-secondary")).toHaveCount(0);
    await page.getByTestId("view-menu-button").click();
    await expect(page.getByTestId("view-menu-learning")).toHaveAttribute("aria-checked", "false");
    await page.getByTestId("view-menu-learning").click();
    await expect(page.getByTestId("workspace-secondary")).toBeVisible();
    await expect(page.getByTestId("sidebar")).toBeVisible();
    await page.getByTestId("view-menu-button").click();
    await expect(page.getByTestId("view-menu-focus")).toHaveAttribute("aria-checked", "false");
    await expect(page.getByTestId("view-menu-learning")).toHaveAttribute("aria-checked", "true");
  });

  test("Calculator: View entry opens it in the bottom region; keyboard 0.1 + 0.2 = 0.3; typed input survives Focus Mode; copy; Arabic RTL keeps digits left-to-right", async ({ page, context }) => {
    await context.grantPermissions(["clipboard-read", "clipboard-write"]);
    await signedIn(page);
    await go(page, "#/accounting/journal");
    await expect(page.getByTestId("calculator")).toHaveCount(0);
    await choose(page, "calculator");
    await expect(page.getByTestId("workspace-bottom")).toBeVisible();
    const display = page.getByTestId("calc-display");
    await display.focus();
    await page.keyboard.type("0.1+0.2");
    await expect(page.getByTestId("calc-trace")).toContainText("0.1 +");
    await choose(page, "focus");
    await expect(page.getByTestId("calculator")).toHaveCount(0);
    await choose(page, "focus");
    await expect(page.getByTestId("calculator")).toBeVisible();
    await page.getByTestId("calc-display").focus();
    await page.keyboard.press("Enter");
    await expect(page.getByTestId("calc-display")).toHaveValue("0.3");
    await page.getByTestId("calc-copy").click();
    await expect(page.getByTestId("calc-message")).toHaveText(E("calc.copied"));
    expect(await page.evaluate(() => navigator.clipboard.readText())).toBe("0.3");
    await page.getByTestId("calc-display").focus();
    await page.keyboard.type("/0");
    await page.keyboard.press("Enter");
    await expect(page.getByTestId("calc-message")).toHaveText(E("calc.error.div0"));
    await page.getByRole("button", { name: "العربية" }).click();
    await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
    await expect(page.getByTestId("calculator")).toHaveAttribute("aria-label", A("calc.title"));
    await expect(page.getByTestId("calc-display")).toHaveCSS("direction", "ltr");
    await expect(page.getByTestId("calc-key-equals")).toHaveAttribute("aria-label", A("calc.equals"));
  });
});
