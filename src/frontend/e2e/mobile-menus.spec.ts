import { devices, expect, test, type Page } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "./mockApi";

/**
 * Revision 5 slice R5-1a review F1/F2: the header popup menus (user menu, View, Favorites) stay fully inside the window at phone and small-tablet widths, in Arabic RTL and
 * English LTR, so every entry is visible and reachable. Browser emulation in Chromium (see mobile-shell.spec.ts); not certification on real devices.
 */
const { defaultBrowserType: _ignored, ...pixel } = devices["Pixel 7"]!;
test.use({ ...pixel });

async function signedIn(page: Page, lang: "en" | "ar", company: string) {
  const L = (k: string) => catalog[lang][k]!;
  const api = new MockApi("web");
  await api.install(page);
  await page.goto("/");
  if (lang === "en") await page.locator(".auth-lang button").click();
  await page.getByLabel(L("login.user")).fill("amal");
  await page.getByLabel(L("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: L("login.submit") }).click();
  await page.getByRole("button", { name: company }).click();
  await expect(page.getByTestId("company-name")).toContainText(company);
}

for (const width of [360, 412, 600]) for (const lang of ["ar", "en"] as const) {
  test.describe(`header menus ${lang} ${width}px`, () => {
    test.use({ viewport: { width, height: 800 } });
    for (const [name, button, menu] of [["user menu", "user-menu-button", "user-menu"], ["Go menu", "go-menu-button", "go-menu"], ["View menu", "view-menu-button", "view-menu"], ["Favorites menu", "fav-button", "fav-menu"]] as const) {
      test(`${name}: every entry is fully inside the window and focusable`, async ({ page }) => {
        await signedIn(page, lang, lang === "en" ? "Amal Co" : "شركة الأمل");
        await page.getByTestId(button).click();
        const popup = page.getByTestId(menu);
        await expect(popup).toBeVisible();
        const box = (await popup.boundingBox())!;
        expect(box.x, "popup left edge").toBeGreaterThanOrEqual(-0.5);
        expect(box.x + box.width, "popup right edge").toBeLessThanOrEqual(width + 0.5);
        const items = popup.getByRole("menuitem");
        const checkboxes = popup.getByRole("menuitemcheckbox");
        const all = [...(await items.all()), ...(await checkboxes.all())];
        expect(all.length).toBeGreaterThan(0);
        for (const it of all) {
          await it.scrollIntoViewIfNeeded();
          const b = (await it.boundingBox())!;
          expect(b.x, "entry left edge").toBeGreaterThanOrEqual(-0.5);
          expect(b.x + b.width, "entry right edge").toBeLessThanOrEqual(width + 0.5);
          if (await it.getAttribute("aria-disabled") === "true") continue;   // the empty-state line is informative, not focusable by design
          await it.focus();
          await expect(it).toBeFocused();
        }
        expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth)).toBe(true);
      });
    }
  });
}
