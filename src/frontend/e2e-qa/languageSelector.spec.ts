import { mkdirSync } from "node:fs";
import { join } from "node:path";
import { expect, test, type Page } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, OUT, WORKSPACE_VIEWPORTS, makeDeterministic, type Locale } from "./capture";

/**
 * Interface language group of the User Preferences dialog (Revision 6): only BUNDLED languages (Arabic, English) are offered, the current one is checked, a device-requested German shows the
 * requested-versus-effective line. At 1920x1080, 1366x768 and 960x600 in Arabic RTL and English LTR: the dialog stays inside the window, every control is reachable (the dialog scrolls when the window
 * is short), no page-level horizontal scroll. Screenshots go to qa-artifacts/<locale>/<viewport>/language-selector--*.png (synthetic mock data; not an approved baseline).
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;

async function enter(page: Page, locale: Locale, t: (k: string) => string, deviceKey?: string) {
  const api = new MockApi("web");
  await makeDeterministic(page);
  if (deviceKey) await page.addInitScript((k) => { try { localStorage.setItem("hasm.locale", k); } catch { /* none */ } }, deviceKey);
  await api.install(page);
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  if (!deviceKey && locale === "en") { await page.locator(".auth-lang button").click(); await expect(page.locator("html")).toHaveAttribute("lang", "en"); }
  await page.getByLabel(t("login.user")).fill("amal");
  await page.getByLabel(t("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: t("login.submit") }).click();
  await page.getByRole("button", { name: /Amal Co|شركة الأمل/ }).click();
  await expect(page.getByTestId("company-name")).toContainText(COMPANY[locale]);
}

for (const locale of LOCALES) for (const vp of WORKSPACE_VIEWPORTS) {
  const t = (k: string): string => { const v = catalog[locale][k]; if (v === undefined) throw new Error(`missing catalog key ${k}`); return v; };
  test.describe(`language selector ${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });
    const snap = async (page: Page, name: string) => {
      await page.evaluate(() => document.fonts.ready.then(() => true));
      mkdirSync(join(OUT, locale, vp.name), { recursive: true });
      await page.screenshot({ path: join(OUT, locale, vp.name, `language-selector--${name}.png`), animations: "disabled", caret: "hide" });
    };
    const open = async (page: Page) => {
      await page.getByTestId("view-menu-button").click();
      await page.getByTestId("view-menu-user-prefs").click();
      await page.getByTestId("user-preferences").waitFor();
    };
    const fits = async (page: Page) => {
      const g = await page.evaluate(() => {
        const d = document.querySelector("[data-testid=user-preferences]")!.getBoundingClientRect();
        const r = document.querySelector("[data-testid=language-preferences]")!.getBoundingClientRect();
        return { x: d.x, right: d.right, vw: window.innerWidth, scroll: document.documentElement.scrollWidth <= document.documentElement.clientWidth + 1, rw: r.width };
      });
      expect(g.x, "dialog starts inside the window").toBeGreaterThanOrEqual(-0.5);
      expect(g.right, "dialog ends inside the window").toBeLessThanOrEqual(g.vw + 0.5);
      expect(g.scroll, "no horizontal page scroll").toBe(true);
      expect(g.rw, "language group not collapsed").toBeGreaterThan(150);
    };

    test("bundled languages only, switch both ways", async ({ page }) => {
      await enter(page, locale, t);
      await open(page);
      const group = page.getByTestId("language-preferences");
      await group.scrollIntoViewIfNeeded();
      await fits(page);
      await expect(group.getByRole("radio")).toHaveCount(2);
      await expect(page.getByTestId("language-option-de")).toHaveCount(0);
      await expect(page.getByTestId(`language-option-${locale}`)).toBeChecked();
      await snap(page, "dialog");
      const other: Locale = locale === "ar" ? "en" : "ar";
      await page.getByTestId(`language-option-${other}`).check();
      await expect(page.locator("html")).toHaveAttribute("lang", other);
      await expect(page.locator("html")).toHaveAttribute("dir", other === "ar" ? "rtl" : "ltr");
      await page.getByTestId("language-preferences").scrollIntoViewIfNeeded();
      await fits(page);
      await snap(page, `after-switch-to-${other}`);
    });

    test("device-requested German: requested versus effective line", async ({ page }) => {
      test.skip(locale === "ar", "a device-requested German always renders English; covered once, in the English run");
      await enter(page, "en", (k) => catalog.en[k]!, "de");
      await open(page);
      const note = page.getByTestId("language-fallback");
      await note.scrollIntoViewIfNeeded();
      await expect(note).toContainText("Deutsch");
      await expect(page.locator("html")).toHaveAttribute("dir", "ltr");
      await fits(page);
      await snap(page, "requested-german");
    });
  });
}
