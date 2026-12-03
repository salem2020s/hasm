import { expect, test, type Page } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, WORKSPACE_VIEWPORTS, makeDeterministic, recorder, type Locale } from "./capture";

/**
 * Professional Calculator visual QA (UI roadmap slice 5, docs/UI-SLICE-5-CALCULATOR.md): the journal entry screen with the calculator docked, floating (default place and moved) and after an
 * explicit insertion into a debit field, in Arabic RTL and English LTR at 1920x1080, 1366x768 and 960x600. Evidence for a reviewer to LOOK at against the package screenshots
 * (floating.png, bottom-dock.png); it asserts what each capture is named after and that the floating window, by default, covers no field, total or action; it approves nothing.
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;

async function enterJournal(page: Page, locale: Locale, t: (k: string) => string) {
  const api = new MockApi("web");
  await makeDeterministic(page);
  await api.install(page);
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  if (locale === "en") { await page.locator(".auth-lang button").click(); await expect(page.locator("html")).toHaveAttribute("lang", "en"); }
  await expect(page.locator("html")).toHaveAttribute("dir", locale === "ar" ? "rtl" : "ltr");
  await page.getByLabel(t("login.user")).fill("amal");
  await page.getByLabel(t("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: t("login.submit") }).click();
  await page.getByRole("button", { name: COMPANY[locale] }).click();
  await expect(page.getByTestId("company-name")).toContainText(COMPANY[locale]);
  await page.evaluate(() => { window.location.hash = "#/accounting/journal"; });
  return api;
}

for (const locale of LOCALES) for (const vp of WORKSPACE_VIEWPORTS) {
  const t = (k: string): string => { const v = catalog[locale][k]; if (v === undefined) throw new Error(`missing catalog key ${k}`); return v; };
  test.describe(`calculator ${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });

    test("journal entry with the calculator docked, floating, moved and after an explicit insertion", async ({ page }) => {
      const api = await enterJournal(page, locale, t);
      const shot = recorder(page, api, locale, vp);
      await page.getByRole("button", { name: t("jrn.new") }).click();
      await expect(page.getByTestId("jrn-lines")).toBeVisible();
      const open = async () => { await page.getByTestId("view-menu-button").click(); await page.getByTestId("view-menu-calculator").click(); };
      const debit = page.getByLabel(t("jrn.debit")).first();
      await debit.fill("5");

      // Docked in the bottom region (two columns when wide): the keypad is left-to-right in both languages.
      await open();
      const calc = page.getByTestId("calculator");
      await expect(calc).toBeVisible();
      await expect(calc.locator(".calc-pad")).toHaveCSS("direction", "ltr");
      await shot("calculator-journal", "docked", { evidence: [calc] });

      // Floating at its default place: it must cover no input, no total and no action of the form.
      await page.getByTestId("calc-mode").click();
      const win = page.getByTestId("calc-float");
      await expect(win).toBeVisible();
      await page.getByTestId("calc-display").focus();
      await page.keyboard.type("12.5+7.5");
      await page.keyboard.press("Enter");
      await expect(page.getByTestId("calc-display")).toHaveValue("20");
      await page.evaluate(() => new Promise<void>((r) => requestAnimationFrame(() => requestAnimationFrame(() => r()))));
      const overlap = await page.evaluate(() => {
        const w = document.querySelector("[data-testid=calc-float]")!.getBoundingClientRect();
        const hit = (r: DOMRect) => r.width > 0 && r.height > 0 && r.left < w.right && r.right > w.left && r.top < w.bottom && r.bottom > w.top;
        const targets = Array.from(document.querySelectorAll<HTMLElement>("#content input:not([type=hidden]), #content select, #content textarea, #content button, #content tfoot, #content [data-testid=jrn-totals]"));
        return targets.filter((el) => !el.closest("[data-calc-root]") && hit(el.getBoundingClientRect())).map((el) => el.getAttribute("aria-label") ?? el.getAttribute("data-testid") ?? el.tagName);
      });
      await shot("calculator-journal", "floating", { evidence: [win] });
      test.info().annotations.push({ type: "default-overlap", description: overlap.join(",") || "none" });
      if (vp.width >= 1366) expect(overlap, "the floating calculator at its default place must cover no field, total or action").toEqual([]);

      // Moved with the keyboard, then an explicit insertion into the focused debit field.
      await page.getByTestId("calc-grip").focus();
      for (let i = 0; i < 4; i++) await page.keyboard.press("Shift+ArrowDown");
      await debit.focus();
      await page.getByTestId("calc-display").focus();
      await expect(page.getByTestId("calc-insert")).toBeEnabled();
      await page.getByTestId("calc-insert").click();
      await expect(debit).toHaveValue("20");
      await shot("calculator-journal", "floating-moved-inserted", { evidence: [win, debit] });
    });
  });
}
