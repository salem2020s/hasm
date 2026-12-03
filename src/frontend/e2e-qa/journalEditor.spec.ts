import { expect, test, type Page } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, WORKSPACE_VIEWPORTS, makeDeterministic, recorder, type Locale } from "./capture";

/**
 * Journal entry editor, Option A (UI roadmap slice 3a, docs/UI-SLICE-3A-SHARED-TABLE-JOURNAL.md): the new-entry screen in Arabic RTL and English LTR at 1920x1080, 1366x768 and 960x600.
 * Evidence for a reviewer to LOOK at against the package screenshots (journal-0-closed); it asserts what the capture is named after (status chip, Add line in the lines card, difference bar,
 * sticky Save inside the viewport) and approves nothing.
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;

async function enterJournal(page: Page, locale: Locale, t: (k: string) => string) {
  const api = new MockApi("web");
  await makeDeterministic(page);
  await api.install(page);
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  if (locale === "en") { await page.locator(".auth-lang button").click(); await expect(page.locator("html")).toHaveAttribute("lang", "en"); }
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
  test.describe(`journal editor ${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });

    test("new entry (Option A): header card, lines table, difference bar, sticky Save", async ({ page }) => {
      const api = await enterJournal(page, locale, t);
      const shot = recorder(page, api, locale, vp);
      await page.getByRole("button", { name: t("jrn.new") }).click();
      await expect(page.getByTestId("jrn-lines")).toBeVisible();
      await page.getByLabel(t("jrn.debit")).first().fill("825");
      const save = page.getByRole("button", { name: t("jrn.save_draft") });
      await expect(page.getByTestId("jrn-status-chip")).toBeVisible();
      await expect(page.getByRole("button", { name: t("jrn.add_line") })).toBeVisible();
      await expect(page.getByTestId("jrn-metrics")).toBeVisible();
      await expect(save, "Save stays inside the viewport without scrolling").toBeInViewport();
      await expect(page.locator("html")).toHaveAttribute("dir", locale === "ar" ? "rtl" : "ltr");
      await shot("journal-editor", "option-a", { evidence: [page.getByTestId("jrn-status-chip"), page.getByRole("button", { name: t("jrn.add_line") }), save] });
    });

    test("keyboard Tab through the lines never leaves a focused input under the sticky Save bar", async ({ page }) => {
      await enterJournal(page, locale, t);
      await page.getByRole("button", { name: t("jrn.new") }).click();
      await expect(page.getByTestId("jrn-lines")).toBeVisible();
      for (let n = 0; n < 4; n++) await page.getByRole("button", { name: t("jrn.add_line") }).click();   // six lines: the later ones sit below the fold and need scrolling into view
      await page.getByRole("combobox", { name: t("jrn.account") }).first().focus();
      const bar = page.locator(".jrn-actions");
      let checked = 0;
      for (let i = 0; i < 36; i++) {
        await page.keyboard.press("Tab");
        const r = await page.evaluate(() => {
          const a = document.activeElement as HTMLElement | null, bar = document.querySelector(".jrn-actions");
          if (!a || !bar || !a.closest("[data-testid=jrn-lines]")) return null;
          const f = a.getBoundingClientRect(), b = bar.getBoundingClientRect();
          return { bottom: f.bottom, barTop: b.top };
        });
        if (r) checked++;
        if (r) expect(r.bottom, "focused line control must end above the sticky bar").toBeLessThanOrEqual(r.barTop + 1);
      }
      expect(checked, "line controls were actually measured").toBeGreaterThanOrEqual(20);
      await expect(bar).toBeVisible();
    });
  });
}
