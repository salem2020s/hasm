import { devices, expect, test } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "./mockApi";

/**
 * Revision 5 slice R5-1b (review F3 of PR 466): the phone header (390x844) must not be taller than it was on main before the menu bar, on a page without the Help menu (home) and on
 * pages with it (journal, chart of accounts). Baselines measured on origin/main (`.app-topbar`, mock fixture): Arabic home 146 px, Arabic with Help 198 px, English 144 px everywhere.
 * The ceilings add 1 px of rounding. Browser emulation in Chromium, not a real phone.
 */
const { defaultBrowserType: _ignored, ...pixel } = devices["Pixel 7"]!;
test.use({ ...pixel, viewport: { width: 390, height: 844 } });
const CEILING = { ar: { "": 147, "#/accounting/journal": 199, "#/company/accounts": 199 }, en: { "": 145, "#/accounting/journal": 145, "#/company/accounts": 145 } } as const;

for (const lang of ["ar", "en"] as const) for (const hash of ["", "#/accounting/journal", "#/company/accounts"] as const) {
  test(`phone header height ${lang} ${hash || "home"} is not taller than before the menu bar`, async ({ page }) => {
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
    expect((await page.locator(".app-topbar").boundingBox())!.height).toBeLessThanOrEqual(CEILING[lang][hash]);
  });
}
