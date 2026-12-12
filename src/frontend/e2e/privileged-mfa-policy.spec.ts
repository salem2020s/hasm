import AxeBuilder from "@axe-core/playwright";
import { expect, test } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "./mockApi";

for (const locale of ["ar", "en"] as const) for (const width of [390, 960]) {
  test(`privileged MFA confirmation at ${width}px, ${locale}`, async ({ page }) => {
    await page.setViewportSize({ width, height: 600 });
    const t = (key: string) => catalog[locale][key]!;
    const api = new MockApi("web");
    await api.install(page);
    await page.goto("/");
    if (locale === "en") await page.getByRole("button", { name: "English" }).click();
    await page.getByLabel(t("login.user")).fill("amal");
    await page.getByLabel(t("login.password")).fill(PASSWORD);
    await page.getByRole("button", { name: t("login.submit") }).click();
    await page.getByRole("button", { name: locale === "ar" ? "شركة الأمل" : "Amal Co" }).click();
    await expect(page.getByTestId("company-name")).toBeVisible();
    await page.evaluate(() => { window.location.hash = "#/company/mfa-policy"; });
    await page.getByTestId("mfapolicy-kind-all").getByRole("radio").check();
    const save = page.getByTestId("mfapolicy-save");
    await save.press("Enter");
    const dialog = page.getByRole("dialog");
    await expect(dialog.getByRole("button", { name: t("cancel"), exact: true })).toBeFocused();
    const id = dialog.getByLabel(t("mfapolicy.approval.label"));
    const confirm = dialog.getByRole("button", { name: t("mfapolicy.confirm"), exact: true });
    await expect(id).toBeInViewport();
    await expect(confirm).toBeInViewport();
    await expect(page.locator("html")).toHaveAttribute("dir", locale === "ar" ? "rtl" : "ltr");
    await expect(id).toHaveAttribute("dir", "ltr");
    await expect(id).toHaveAttribute("autocomplete", "off");
    await id.fill("invalid");
    await expect(id).toHaveAttribute("aria-invalid", "true");
    await expect(confirm).toBeDisabled();
    const { violations } = await new AxeBuilder({ page }).include("[role=dialog]")
      .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa"]).analyze();
    expect(violations.filter(({ impact }) => impact === "serious" || impact === "critical")).toEqual([]);
    await id.press("Escape");
    await expect(dialog).toHaveCount(0);
    await expect(save).toBeFocused();
    await expect(page.getByTestId("mfapolicy-kind-all").getByRole("radio")).toBeChecked();
  });
}
