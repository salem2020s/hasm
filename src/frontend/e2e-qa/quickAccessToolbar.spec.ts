import AxeBuilder from "@axe-core/playwright";
import { expect, test } from "@playwright/test";
import { COMPANY, LOCALES, WORKSPACE_VIEWPORTS, tr } from "../e2e-geometry/harness";
import { MockApi, PASSWORD } from "../e2e/mockApi";
import { makeDeterministic, recorder } from "./capture";

for (const locale of LOCALES) for (const viewport of WORKSPACE_VIEWPORTS) {
  test(`R5-4a quick access ${locale} ${viewport.name}`, async ({ page }) => {
    await page.setViewportSize(viewport);
    await makeDeterministic(page);
    const t = tr(locale);
    const api = new MockApi("web");
    await api.install(page);
    await page.goto("/");
    await page.locator("input[name=login]").waitFor();
    if (locale === "en") await page.locator(".auth-lang button").click();
    await page.getByLabel(t("login.user")).fill("amal");
    await page.getByLabel(t("login.password")).fill(PASSWORD);
    await page.getByRole("button", { name: t("login.submit") }).click();
    await page.getByRole("button", { name: COMPANY[locale] }).click();
    const overflow = page.getByTestId("quick-access-button");
    const toolbar = page.getByRole("toolbar", { name: t("qa.toolbar") });
    const direct = viewport.width >= 1600;
    const find = page.getByTestId("quick-strip-find-commands");
    const calculator = page.getByTestId("quick-strip-calculator");
    if (direct) {
      await expect(toolbar.getByRole("button")).toHaveCount(3);
      await find.focus();
      await find.press(locale === "ar" ? "ArrowLeft" : "ArrowRight");
      await expect(calculator).toBeFocused();
      await calculator.press("Enter");
    } else {
      await expect(toolbar).toHaveCount(0);
      await overflow.press("Enter");
      const calcItem = page.getByTestId("quick-access").getByRole("menuitemcheckbox", { name: t("calc.title") });
      await expect(page.getByTestId("quick-access").locator("[role=menuitem], [role=menuitemcheckbox]").first()).toBeFocused();
      await calcItem.press("Enter");
    }
    await expect(page.getByTestId("calculator")).toBeVisible();
    await recorder(page, api, locale, viewport)("quick-access", "toolbar");

    await overflow.focus();
    await page.keyboard.press("ArrowDown");
    await expect(page.getByTestId("quick-access")).toBeVisible();
    await expect(page.getByTestId("quick-access").locator("[role=menuitem], [role=menuitemcheckbox]").first()).toBeFocused();
    await page.keyboard.press("End");
    await expect(page.getByTestId("quick-access-customize")).toBeFocused();
    await page.keyboard.press("Enter");
    const dialog = page.getByTestId("qa-dialog");
    await expect(dialog).toBeVisible();
    const violations = (await new AxeBuilder({ page }).include("[data-testid=qa-dialog]").withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze()).violations;
    expect(violations.filter(({ impact }) => impact === "serious" || impact === "critical")).toEqual([]);
    await dialog.getByRole("button", { name: t("qa.earlier").replace("{label}", t("calc.title")) }).press("Enter");
    await expect(dialog.locator(".pinned-order li").first()).toContainText(t("calc.title"));
    await recorder(page, api, locale, viewport)("quick-access", "customize");
    await dialog.getByTestId("qa-save").press("Enter");
    await expect(overflow).toBeFocused();
    if (direct) await expect(toolbar.getByRole("button").first()).toHaveAccessibleName(t("calc.title"));
    else {
      await overflow.press("Enter");
      await expect(page.getByTestId("quick-access").getByRole("menuitemcheckbox").first()).toHaveAccessibleName(t("calc.title"));
      await page.keyboard.press("Escape");
    }
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(viewport.width + 1);
  });
}
