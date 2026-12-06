import { expect, test, type Page } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, WORKSPACE_VIEWPORTS, makeDeterministic, recorder, type Locale } from "./capture";

/**
 * Journal guided procedure (UI roadmap slice 7b, docs/UI-SLICE-7B-JOURNAL-PILOT.md): the guide in the assistance panel beside the new-entry editor, Arabic RTL and English LTR at 1920x1080, 1366x768
 * and 960x600. Evidence for a reviewer to LOOK at against the package assistant screenshots; it asserts what each capture is named after (the step, the highlighted control still editable, the explanation
 * next to the form's own error, the verified completion) and approves nothing. Every action is the user's own (fill, choose, press Save); synthetic data only.
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;

async function enter(page: Page, locale: Locale, t: (k: string) => string, reject = false) {
  const api = new MockApi("web");
  api.prefs.set("learningGuided|", { value: true, revision: 1 });          // the user's own opt-in (slice 6a)
  // Synthetic chart for the office rent example: Rent expenses (debit) and Cash (credit). The mock's saved entry reports 125.500, so the example amount is 125.500 and the screenshot is consistent.
  const acc = (id: string, code: string, nameAr: string, nameEn: string, type: string, nature: string, statement: string) => ({ id, code, nameAr, nameEn, type, nature, statement, isGroup: false, isActive: true, postable: true, hasChildren: false, currencyPolicy: "any", currencyCode: null, template: null, revision: 1, createdAtUtc: "2026-01-01T00:00:00Z", updatedAtUtc: "2026-01-01T00:00:00Z", parentId: null });
  api.replaceAccounts([acc("a1", "1101", "الصندوق", "Cash", "asset", "debit", "balance_sheet"), acc("a5", "5101", "مصروف الإيجار", "Rent expenses", "expense", "debit", "profit_and_loss")]);
  await makeDeterministic(page);
  await api.install(page);
  if (reject) await page.route("**/api/v1/company/journal", (route) => route.request().method() === "POST" ? route.fulfill({ status: 400, contentType: "application/json", body: JSON.stringify({ error: "validation_failed", fields: [{ field: "lines[0].accountId", code: "account_not_postable" }] }) }) : route.fallback());
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  if (locale === "en") { await page.locator(".auth-lang button").click(); await expect(page.locator("html")).toHaveAttribute("lang", "en"); }
  await page.getByLabel(t("login.user")).fill("amal");
  await page.getByLabel(t("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: t("login.submit") }).click();
  await page.getByRole("button", { name: COMPANY[locale] }).click();
  await expect(page.getByTestId("company-name")).toContainText(COMPANY[locale]);
  await page.evaluate(() => { window.location.hash = "#/accounting/journal"; });
  await page.getByRole("button", { name: t("jrn.new") }).click();
  await expect(page.getByTestId("jrn-lines")).toBeVisible();
  await page.getByTestId("view-menu-button").click();
  await page.getByTestId("view-menu-learning").click();
  await expect(page.getByTestId("guide")).toBeVisible();
  return api;
}
const account = async (page: Page, t: (k: string) => string, index: number, text: string) => { const box = page.getByRole("combobox", { name: t("jrn.account") }).nth(index); await box.click(); await box.fill(text); await page.keyboard.press("Enter"); };

for (const locale of LOCALES) for (const vp of WORKSPACE_VIEWPORTS) {
  const t = (k: string): string => { const v = catalog[locale][k]; if (v === undefined) throw new Error(`missing catalog key ${k}`); return v; };
  test.describe(`journal guide ${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });

    test("offer, running step with the highlighted editable control, pause, and verified completion", async ({ page }) => {
      const api = await enter(page, locale, t);
      const shot = recorder(page, api, locale, vp);
      await expect(page.locator("html")).toHaveAttribute("dir", locale === "ar" ? "rtl" : "ltr");
      await expect(page.getByTestId("guide-primary")).toHaveText(t("guide.start"));
      await shot("journal-guide", "offer", { evidence: [page.getByTestId("guide-primary"), page.getByTestId("jrn-lines")] });

      await page.getByTestId("guide-primary").click();
      await expect(page.getByTestId("guide-progress")).toHaveText(t("guide.step_of").replace("{n}", "1").replace("{total}", "6"));
      await expect(page.locator("[data-assist-target]")).toHaveAttribute("data-tour", "journal.date");
      await page.locator("#jrn-date").fill("2026-03-11");
      await page.locator("#jrn-desc").fill(locale === "en" ? "Office rent paid for November 2026" : "دفع إيجار المكتب عن شهر نوفمبر 2026");
      await page.keyboard.press("Tab");
      await expect(page.getByTestId("guide-step")).toHaveAttribute("data-step", "account");
      const cell = page.locator("[data-assist-target]");
      await expect(cell).toHaveAttribute("data-tour", "journal.line-account");
      await expect(cell.getByRole("combobox")).toBeEnabled();              // the highlighted control stays editable
      await shot("journal-guide", "step-account", { evidence: [page.getByTestId("guide-step"), cell, page.getByRole("button", { name: t("jrn.save_draft") })] });

      await account(page, t, 0, "Rent");
      await page.getByLabel(t("jrn.debit")).first().fill("125.500");
      await page.keyboard.press("Tab");
      await expect(page.getByTestId("guide-step")).toHaveAttribute("data-step", "balance");
      await page.getByTestId("guide-primary").click();                       // Pause
      await expect(page.getByTestId("guide")).toHaveAttribute("data-phase", "paused");
      await shot("journal-guide", "paused", { evidence: [page.getByTestId("guide-live"), page.getByTestId("guide-primary")] });
      await page.getByTestId("guide-primary").click();                       // Resume
      await account(page, t, 1, "Cash");
      await page.getByLabel(t("jrn.credit")).nth(1).fill("125.500");
      await expect(page.getByTestId("guide-step")).toHaveAttribute("data-step", "save");
      await page.getByRole("button", { name: t("jrn.save_draft") }).click();
      await expect(page.getByTestId("guide-live")).toHaveText(t("guide.completed"));
      await shot("journal-guide", "completed", { evidence: [page.getByTestId("guide-live"), page.getByTestId("jrn-lines")] });
    });

    test("a refused save keeps the step, shows the explanation next to the form's own message", async ({ page }) => {
      const api = await enter(page, locale, t, true);
      const shot = recorder(page, api, locale, vp);
      await page.getByTestId("guide-primary").click();
      await page.getByTestId("guide-skip").click();
      await page.getByTestId("guide-skip").click();
      await account(page, t, 0, "Rent");
      await page.getByLabel(t("jrn.debit")).first().fill("125.500");
      await page.keyboard.press("Tab");
      await account(page, t, 1, "Cash");
      await page.getByLabel(t("jrn.credit")).nth(1).fill("125.500");
      await page.getByRole("button", { name: t("jrn.save_draft") }).click();
      await expect(page.getByTestId("guide-explain")).toHaveAttribute("data-code", "account_not_postable");
      await expect(page.getByTestId("jrn-error")).toBeVisible();
      await expect(page.getByTestId("guide-step")).toHaveAttribute("data-step", /balance|save/);
      await shot("journal-guide", "explanation", { evidence: [page.getByTestId("guide-explain"), page.getByTestId("jrn-error")] });
    });

    test("with the calculator docked every guide control is reachable and not covered, even with a long explanation", async ({ page }) => {
      const api = await enter(page, locale, t, true);
      const shot = recorder(page, api, locale, vp);
      await page.getByTestId("view-menu-button").click();
      await page.getByTestId("view-menu-calculator-bottom").click();
      const usesToolBay = vp.name === "960x600"; // RM-4 places the calculator at the inline end at this size.
      const dock = page.getByTestId(usesToolBay ? "workspace-toolbay" : "workspace-bottom");
      await expect(dock.getByTestId("calculator")).toBeVisible();
      await expect(page.getByTestId("guide")).toBeVisible();
      await page.getByTestId("guide-primary").click();
      await page.getByTestId("guide-skip").click();
      await page.getByTestId("guide-skip").click();
      await account(page, t, 0, "Rent");
      await page.getByLabel(t("jrn.debit")).first().fill("125.500");
      await page.keyboard.press("Tab");
      await account(page, t, 1, "Cash");
      await page.getByLabel(t("jrn.credit")).nth(1).fill("125.500");
      await page.getByRole("button", { name: t("jrn.save_draft") }).click();
      await expect(page.getByTestId("guide-explain")).toBeVisible();
      // Compare the guide's docked region to the calculator dock. In the inline-end column, both are children of the side region.
      const guideRegion = usesToolBay ? page.locator(".workspace-tabsection") : page.locator("#workspace-secondary");
      const [guideBounds, dockBounds] = await Promise.all([guideRegion.boundingBox(), dock.boundingBox()]);
      expect(guideBounds).not.toBeNull();
      expect(dockBounds).not.toBeNull();
      expect(guideBounds!.y + guideBounds!.height, "guide region ends above the calculator dock").toBeLessThanOrEqual(dockBounds!.y + 1);
      for (const id of ["guide-primary", "guide-skip", "guide-locate", "guide-restart", "guide-dismiss"]) {
        const c = page.getByTestId(id);
        await c.scrollIntoViewIfNeeded();
        const r = await c.evaluate((el) => {
          const b = el.getBoundingClientRect(), x = b.left + b.width / 2, y = b.top + b.height / 2, top = document.elementFromPoint(x, y);
          return { inside: b.top >= 0 && b.bottom <= innerHeight && b.left >= 0 && b.right <= innerWidth, own: !!top && (top === el || el.contains(top)) };
        });
        expect(r.inside, `${id} inside the viewport`).toBe(true);
        expect(r.own, `${id} not covered (elementFromPoint returns the control)`).toBe(true);
      }
      await shot("journal-guide", "calculator-docked", { evidence: [page.getByTestId("guide-dismiss")] });
    });
  });
}
