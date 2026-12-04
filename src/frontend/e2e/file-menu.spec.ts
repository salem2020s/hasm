import { expect, test, type Page } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "./mockApi";

/** Revision 5 slice R5-B2: the File menu (one entry, Import data) in the application menu bar. Identical on Web and the Windows client (shared frontend). */
async function enter(page: Page, lang: "en" | "ar", permissions: string[]) {
  const L = (k: string) => catalog[lang][k]!;
  const api = new MockApi("web");
  api.extraPermissions = permissions;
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
  test.describe(`File menu ${lang}`, () => {
    test("File is the first menu of the bar and lists Import data; choosing it opens the import screen", async ({ page }) => {
      await enter(page, lang, ["company.imports.view"]);
      const buttons = page.locator("[data-testid=app-menu-bar] button[aria-haspopup='menu']");
      await expect(buttons.first()).toHaveAttribute("data-testid", "file-menu-button");
      await expect(buttons.first()).toHaveText(new RegExp(catalog[lang]["cmd.menu.file"]!));
      await page.getByTestId("file-menu-button").click();
      await expect(page.getByTestId("file-menu").getByRole("menuitem")).toHaveText([catalog[lang]["cmd.file.import"]!]);
      await page.getByTestId("file-import").click();
      await expect(page).toHaveURL(/#\/company\/imports$/);
      await expect(page.locator("#content")).toBeFocused();
    });

    test("without the import permission the File menu is absent", async ({ page }) => {
      await enter(page, lang, []);
      await expect(page.getByTestId("file-menu-button")).toHaveCount(0);
      await expect(page.getByTestId("go-menu-button")).toBeVisible();
    });

    test("keyboard: ArrowDown opens, Escape closes and returns focus; the arrow in the reading direction moves to the next menu", async ({ page }) => {
      await enter(page, lang, ["company.imports.view"]);
      await page.getByTestId("file-menu-button").focus();
      await page.keyboard.press("ArrowDown");
      await expect(page.getByTestId("file-import")).toBeFocused();
      await page.keyboard.press("Escape");
      await expect(page.getByTestId("file-menu-button")).toBeFocused();
      await page.keyboard.press(lang === "ar" ? "ArrowLeft" : "ArrowRight");
      await expect(page.locator("[data-testid=app-menu-bar] button[aria-haspopup='menu']").nth(1)).toBeFocused();
    });

    test("the open menu stays inside the window at 960 and at phone width", async ({ page }) => {
      await enter(page, lang, ["company.imports.view"]);
      for (const width of [960, 390]) {
        await page.setViewportSize({ width, height: 700 });
        await page.getByTestId("file-menu-button").click();
        const box = (await page.getByTestId("file-menu").boundingBox())!;
        expect(box.x).toBeGreaterThanOrEqual(0);
        expect(box.x + box.width).toBeLessThanOrEqual(width + 0.5);
        await page.keyboard.press("Escape");
      }
    });
  });
}
