import { devices, expect, test } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "./mockApi";

/**
 * Revision 5 slice R5-1b (reviews F3 of PR 466): the phone header must not be taller than it was on main before the menu bar, at the documented mobile widths (360, 390, 412 px; docs/MOBILE-WEB.md), in
 * Arabic and English, on a page without the Help menu (home) and on pages with it (journal, chart of accounts: the widest header). Baselines measured on origin/main (`.app-topbar`, mock fixture, px):
 * 360 AR 146 (home) / 198 (Help), 360 EN 196, 390 AR 146 / 198, 390 EN 144, 412 AR 146 (both), 412 EN 144. The ceilings are the baseline plus 1 px of rounding. Browser emulation in Chromium, not a real phone.
 */
const { defaultBrowserType: _ignored, ...pixel } = devices["Pixel 7"]!;
test.use({ ...pixel });
type Hash = "" | "#/accounting/journal" | "#/company/accounts";
const CEILING: Record<number, Record<"ar" | "en", Record<Hash, number>>> = {
  360: { ar: { "": 147, "#/accounting/journal": 199, "#/company/accounts": 199 }, en: { "": 197, "#/accounting/journal": 197, "#/company/accounts": 197 } },
  390: { ar: { "": 147, "#/accounting/journal": 199, "#/company/accounts": 199 }, en: { "": 145, "#/accounting/journal": 145, "#/company/accounts": 145 } },
  412: { ar: { "": 147, "#/accounting/journal": 147, "#/company/accounts": 147 }, en: { "": 145, "#/accounting/journal": 145, "#/company/accounts": 145 } },
};

for (const width of [360, 390, 412]) for (const lang of ["ar", "en"] as const) for (const hash of ["", "#/accounting/journal", "#/company/accounts"] as const) {
  test(`phone header height ${width}px ${lang} ${hash || "home"} is not taller than before the menu bar`, async ({ page }) => {
    await page.setViewportSize({ width, height: 844 });
    const L = (k: string) => catalog[lang][k]!;
    const api = new MockApi("web");
    await api.install(page);
    await page.goto("/");
    if (lang === "en") await page.locator(".auth-lang button").click();
    await page.getByLabel(L("login.user")).fill("amal");
    await page.getByLabel(L("login.password")).fill(PASSWORD);
    await page.getByRole("button", { name: L("login.submit") }).click();
    await page.getByRole("button", { name: lang === "en" ? "Amal Co" : "شركة الأمل" }).click();
    await expect(page.getByTestId("company-name")).toBeVisible();
    if (hash) {
      await page.evaluate((h) => { window.location.hash = h; }, hash);
      await expect(page.getByTestId("help-menu-button")).toBeVisible();     // these pages carry the Help menu: the widest header
    }
    expect((await page.locator(".app-topbar").boundingBox())!.height).toBeLessThanOrEqual(CEILING[width]![lang][hash]);
    for (const b of await page.locator(".app-menu-bar button[aria-haspopup='menu']").all()) expect((await b.boundingBox())!.height, "bar button keeps the control height").toBeGreaterThanOrEqual(44);
  });
}
