import AxeBuilder from "@axe-core/playwright";
import { expect, test, type Page } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, WORKSPACE_VIEWPORTS, makeDeterministic, recorder, type Locale, type Viewport } from "./capture";

/**
 * Phase 3.14 S5 visual QA: the cash account movement screen (filters, a cashbox result, a bank result with the MASKED number, and an empty result) in Arabic RTL and English LTR at 1920x1080, 1366x768, 960x600 and a 390 px
 * phone. Evidence for a reviewer to LOOK at; it asserts the state each capture is named after (no horizontal scroll, the full bank number nowhere in the page, the non-voucher label on every line) and approves nothing.
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;
const VIEWPORTS: readonly Viewport[] = [...WORKSPACE_VIEWPORTS, { name: "390x844", width: 390, height: 844 }];
const FULL_NUMBER = "SA0380000000608010167519";

async function enter(page: Page, locale: Locale, t: (k: string) => string) {
  const api = new MockApi("web");
  api.extraPermissions = ["company.cashaccounts.view", "company.ledgerreports.view", "company.ledgerreports.export", "company.journal.view"];
  api.seedCashAccount({ id: "ca1", kind: "cashbox", code: "BOX", nameAr: "الصندوق الرئيسي", nameEn: "Main cashbox", accountId: "a1" });
  api.seedCashAccount({ id: "ca2", kind: "bank", code: "BK1", nameAr: "البنك الأهلي", nameEn: "National bank", accountId: "a1", bankName: "National Bank", bankBranchName: "Amman", number: FULL_NUMBER });
  api.cashMovementTotals = { opening: "1000.0000", debit: "250.0000", credit: "300.0000", closing: "950.0000" };
  api.cashMovementLines = [
    { entryId: "j1", number: "JV-2026-000001", entryDate: "2026-03-05", description: "Rent March", debit: "0.0000", credit: "300.0000", running: "700.0000" },
    { entryId: "j2", number: "JV-2026-000002", entryDate: "2026-03-12", description: "Cash sale", debit: "250.0000", credit: "0.0000", running: "950.0000" },
  ];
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
  return api;
}

for (const locale of LOCALES) for (const vp of VIEWPORTS) {
  const t = (k: string): string => { const v = catalog[locale][k]; if (v === undefined) throw new Error(`missing catalog key ${k}`); return v; };
  test.describe(`cash movement ${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });
    test("filters, cashbox result, bank result with the masked number, empty result", async ({ page }) => {
      const api = await enter(page, locale, t);
      const shot = recorder(page, api, locale, vp);
      const noScroll = async () => expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth), "no horizontal page scroll").toBe(true);
      await page.evaluate(() => { window.location.hash = "#/accounting/cash-movement"; });
      const account = page.locator("#cashmov-account");
      await expect(account).toBeVisible();
      await expect(page.locator("html")).toHaveAttribute("dir", locale === "ar" ? "rtl" : "ltr");
      await noScroll();
      await shot("cash-movement", "filters", { evidence: [account] });

      const choose = async (code: string) => { await account.click(); await page.getByRole("option").filter({ hasText: new RegExp(`^${code}`) }).click(); };
      await choose("BOX");
      await page.getByTestId("cashmov-form").getByRole("button", { name: t("rep.show"), exact: true }).click();
      const report = page.getByTestId("cashmov-report");
      await expect(report).toBeVisible();
      await expect(page.getByTestId("cashmov-source-0")).toHaveText(t("cashmov.source.non_voucher"));
      await expect(page.getByTestId("cashmov-source-1")).toHaveText(t("cashmov.source.non_voucher"));
      await expect(page.getByTestId("cashmov-closing")).toContainText("950.000");
      await expect(page.getByTestId("cashmov-number-masked")).toHaveCount(0);
      await noScroll();
      // RM-7c-8: before any scrolling, the debit, credit and running balance of the first row are fully inside the wrapper (at 960x600 the table scrolls, the amounts must not be what hides), and the wrapper is a keyboard-reachable named region
      const amounts = await page.evaluate(() => {
        const wrap = document.querySelector(".report-table-wrap") as HTMLElement; wrap.scrollLeft = 0;
        const w = wrap.getBoundingClientRect();
        const cells = [...document.querySelectorAll("[data-testid=cashmov-row-0] td.num")].map((c) => c.getBoundingClientRect());
        return { n: cells.length, inside: cells.every((c) => c.left >= w.left - 1 && c.right <= w.right + 1), scrolls: wrap.scrollWidth > wrap.clientWidth, tabindex: wrap.getAttribute("tabindex") };
      });
      expect(amounts.n, "debit, credit and running balance cells").toBe(3);
      if (vp.width >= 960) expect(amounts.inside, "the three amount cells are visible without scrolling").toBe(true);   // a 390 px phone scrolls by design
      if (amounts.scrolls) expect(amounts.tabindex).toBe("0");
      if (amounts.scrolls) {
        await page.locator(".report-table-wrap").evaluate((el) => el.scrollIntoView({ block: "start" }));
        const rail = page.getByRole("region", { name: t("workspace.table_scroll").replace("{table}", t("cashmov.title")), exact: true });
        await expect(rail).toBeInViewport();
        await rail.focus();
        await page.keyboard.press("End");
        const distanceFromEnd = () => page.locator(".report-table-wrap").evaluate((el) => Math.abs(Math.abs(el.scrollLeft) - (el.scrollWidth - el.clientWidth)));
        await expect.poll(distanceFromEnd).toBeLessThanOrEqual(1);
        await page.keyboard.press("Home");
        await expect.poll(() => page.locator(".report-table-wrap").evaluate((el) => el.scrollLeft)).toBe(0);
      }
      // layout (PR 495 review M2 and L1): the description keeps a readable width (the table scrolls instead of breaking words), the running balance is reachable by scrolling the wrapper, and a scrolling wrapper is keyboard-focusable
      const layout = await page.evaluate(() => {
        const wrap = document.querySelector(".report-table-wrap") as HTMLElement;
        const desc = document.querySelector("[data-testid=cashmov-row-0] td.cell-text") as HTMLElement;
        const rtl = getComputedStyle(wrap).direction === "rtl";
        wrap.scrollLeft = rtl ? -wrap.scrollWidth : wrap.scrollWidth;
        const last = document.querySelector("[data-testid=cashmov-row-0] td:last-child") as HTMLElement;
        const w = wrap.getBoundingClientRect(), l = last.getBoundingClientRect();
        return { descWidth: desc.getBoundingClientRect().width, descBroken: desc.scrollWidth > desc.clientWidth + 1, scrolls: wrap.scrollWidth > wrap.clientWidth, lastVisible: l.left >= w.left - 1 && l.right <= w.right + 1, tabindex: wrap.getAttribute("tabindex"), role: wrap.getAttribute("role"), name: wrap.getAttribute("aria-label") };
      });
      expect(layout.descWidth, "description keeps a readable width").toBeGreaterThanOrEqual(150);
      expect(layout.descBroken, "description text is not clipped").toBe(false);
      expect(layout.lastVisible, "the last column (description) is reachable by scrolling").toBe(true);
      if (layout.scrolls) { expect(layout.tabindex).toBe("0"); expect(layout.role).toBe("region"); expect(layout.name).toBe(t("cashmov.title")); }
      await page.evaluate(() => { (document.querySelector(".report-table-wrap") as HTMLElement).scrollLeft = 0; });
      const axe = await new AxeBuilder({ page }).withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa"]).analyze();
      expect(axe.violations.filter((v) => v.impact === "serious" || v.impact === "critical").map((v) => `${v.id}: ${v.nodes[0]?.target.join(" ")}`), "serious/critical axe violations").toEqual([]);
      await shot("cash-movement", "cashbox-result", { evidence: [report], fullPage: true });
      await page.locator(".report-table-wrap").evaluate((el) => el.scrollTo({ left: 0, behavior: "instant" }));
      await shot("cash-movement", "cashbox-viewport", { evidence: [page.getByTestId("cashmov-row-0").locator("td").first()] });

      await choose("BK1");
      await page.getByTestId("cashmov-form").getByRole("button", { name: t("rep.show"), exact: true }).click();
      await expect(page.getByTestId("cashmov-number-masked")).toContainText("****7519");
      const text = await page.locator("body").innerText();
      expect(text).not.toContain(FULL_NUMBER);
      expect(text).not.toContain(FULL_NUMBER.slice(-6));
      await noScroll();
      await shot("cash-movement", "bank-result-masked-number", { evidence: [page.getByTestId("cashmov-number-masked")], fullPage: true });

      api.cashMovementLines = []; api.cashMovementTotals = { opening: "0.0000", debit: "0.0000", credit: "0.0000", closing: "0.0000" };
      await page.getByTestId("cashmov-form").getByRole("button", { name: t("rep.show"), exact: true }).click();
      await expect(page.getByTestId("cashmov-empty")).toBeVisible();
      await shot("cash-movement", "empty-result", { evidence: [page.getByTestId("cashmov-empty")], fullPage: true });
    });
  });
}
