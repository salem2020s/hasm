import { expect, test, type Page } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { API, MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, WORKSPACE_VIEWPORTS, makeDeterministic, recorder, settle, type Locale } from "./capture";

/**
 * Journal entry editor, Option A (UI roadmap slice 3a, docs/UI-SLICE-3A-SHARED-TABLE-JOURNAL.md): the new-entry screen in Arabic RTL and English LTR at 1920x1080, 1366x768 and 960x600.
 * Evidence for a reviewer to LOOK at against the package screenshots (journal-0-closed); it asserts what the capture is named after (status chip, Add line in the lines card, difference bar,
 * sticky Save inside the viewport) and approves nothing.
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;

async function enterJournal(page: Page, locale: Locale, t: (k: string) => string, richLookups = false) {
  const api = new MockApi("web");
  await makeDeterministic(page);
  await api.install(page);
  if (richLookups) {
    api.seedManyAccounts(1);
    const branch = { id: "b1", code: "MAIN", nameAr: "الرئيسي", nameEn: "Main", isActive: true, isMain: true };
    const jod = { code: "JOD", nameEn: "Dinar", minorUnits: 3, isBase: true, enabled: true, revision: 1 };
    const lookups: Record<string, unknown> = {
      journal: { entries: [], total: 0, can: { create: true, rateOverride: true } },
      branches: { branches: [branch, { ...branch, id: "b2", code: "NORTH", nameAr: "الفرع الشمالي", nameEn: "Northern Operations Branch", isMain: false }] },
      currencies: { currencies: [jod, { ...jod, code: "USD", nameEn: "US Dollar", minorUnits: 2, isBase: false }], baseCurrency: "JOD" },
      "journal/cost-centers": { costCenters: [{ id: "cc1", code: "QA-10", nameAr: "مركز تجريبي", nameEn: "Synthetic cost center", branchId: null, parentId: null }] },
    };
    await page.route(`${API}/api/v1/company/**`, (route) => {
      const key = new URL(route.request().url()).pathname.replace("/api/v1/company/", "");
      if (route.request().method() !== "GET" || !Object.hasOwn(lookups, key)) return route.fallback();
      return route.fulfill({
        json: lookups[key],
        headers: { "access-control-allow-origin": "http://127.0.0.1:4173", "access-control-allow-credentials": "true" },
      });
    });
  }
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

    test("measures header and line overflow with two and fifty lines", async ({ page }) => {
      const api = await enterJournal(page, locale, t);
      await page.getByRole("button", { name: t("jrn.new") }).click();
      const measure = () => page.locator("[data-testid=jrn-form]").evaluate((form) => {
        const el = (selector: string) => form.querySelector<HTMLElement>(selector)!;
        const rect = (selector: string) => el(selector).getBoundingClientRect();
        const wrap = el(".jrn-grid-wrap");
        return {
          header: rect(".jrn-card-header").height, date: rect("#jrn-date").width,
          branch: rect("#jrn-branch").width, description: rect("#jrn-desc").width,
          oneRow: rect("#jrn-date").top === rect("#jrn-desc").top,
          account: rect("tbody .jrn-col-acct").width, descriptionCell: rect("tbody .jrn-col-desc").width,
          amount: rect(".jrn-col-amt input").width, wrapWidth: wrap.clientWidth,
          x: wrap.scrollWidth - wrap.clientWidth, y: wrap.scrollHeight - wrap.clientHeight,
          pageX: document.documentElement.scrollWidth - document.documentElement.clientWidth,
          rowHeight: rect("tbody tr").height, firstTop: rect("tbody tr").top,
          secondBottom: rect("tbody tr:nth-child(2)").bottom,
          barTop: rect(".jrn-actions").top, display: getComputedStyle(el("tbody tr")).display,
        };
      });
      await settle(page, api);
      const two = await measure();
      await recorder(page, api, locale, vp)("journal-editor", "rm6a-two-lines");
      const add = page.getByRole("button", { name: t("jrn.add_line") });
      for (let count = 2; count < 50; count++) await add.click();
      const lastLine = page.getByTestId("jrn-line-49");
      await lastLine.getByLabel(t("jrn.line_description"), { exact: true }).fill("Synthetic long document, line 50");
      await lastLine.getByLabel(t("jrn.debit"), { exact: true }).fill("825.125");
      const fifty = await measure();
      for (const sizes of [two, fifty]) {
        expect(sizes.x, "no horizontal line overflow").toBeLessThanOrEqual(1);
        expect(sizes.pageX, "no horizontal document overflow").toBe(0);
        expect(sizes.y, "the table itself does not become a second vertical scroller").toBe(0);
      }
      if (vp.width === 960) {
        expect(two.display).toBe("grid");
        expect(two.amount).toBeGreaterThanOrEqual(144);
        expect(two.account).toBeGreaterThan(two.wrapWidth * 0.9);
        expect(two.descriptionCell).toBeCloseTo(two.account);
      } else {
        expect(two.display).toBe("table-row");
        expect(Math.abs(two.date - 168)).toBeLessThanOrEqual(2);
        expect(Math.abs(two.branch - 256)).toBeLessThanOrEqual(2);
        expect(Math.abs(two.description - (vp.width === 1366 ? 670 : 1024))).toBeLessThanOrEqual(2);
        expect(two.header).toBeLessThanOrEqual(locale === "ar" ? 138 : 134);
        expect(two.oneRow).toBe(true);
      }
      const grid = page.getByTestId("jrn-lines");
      await expect(grid.getByRole("columnheader")).toHaveCount(8);
      await expect(grid.locator("tbody").getByRole("rowheader")).toHaveCount(50);
      const last = lastLine.getByLabel(t("jrn.credit"), { exact: true });
      await last.scrollIntoViewIfNeeded();
      await expect(last).toBeInViewport({ ratio: 1 });
      if (vp.width > 960) {
        const heading = grid.getByRole("columnheader", { name: t("jrn.currency") });
        await expect(heading).toBeInViewport({ ratio: 1 });
        await expect.poll(async () => (await heading.boundingBox())!.y).toBeCloseTo(0);
        const broken = await grid.getByRole("columnheader").evaluateAll((cells) => cells.flatMap((cell) => {
          const text = cell.firstChild!;
          const range = document.createRange();
          return [...(text.textContent ?? "").matchAll(/\S+/g)].flatMap((word) => {
            range.setStart(text, word.index);
            range.setEnd(text, word.index + word[0].length);
            return range.getClientRects().length > 1 ? [word[0]] : [];
          });
        }));
        expect(broken, "table heading words stay intact").toEqual([]);
      }
      console.log("RM6A", JSON.stringify({ locale, viewport: vp.name, two, fifty }));
    });

    if (vp.width === 960) test("resize keeps the edited line, caret, keyboard order and totals", async ({ page }) => {
      await enterJournal(page, locale, t);
      await page.getByRole("button", { name: t("jrn.new") }).click();
      const line = page.getByTestId("jrn-line-0");
      const desc = line.getByLabel(t("jrn.line_description"), { exact: true });
      const debit = line.getByLabel(t("jrn.debit"), { exact: true });
      const credit = line.getByLabel(t("jrn.credit"), { exact: true });
      await desc.fill("Synthetic journal line");
      await debit.fill("825.125");
      await desc.focus();
      await desc.evaluate((input: HTMLInputElement) => input.setSelectionRange(3, 10));
      const totals = await page.locator("[data-testid^=jrn-total-]").allTextContents();
      expect(totals.length).toBeGreaterThan(0);
      for (const size of [{ width: 1920, height: 1080 }, { width: 1280, height: 720 }, { width: 960, height: 600 }, { width: 800, height: 600 }]) {
        await page.setViewportSize(size);
        await expect(desc).toBeFocused();
        const gridFits = await line.evaluate((row) => {
          const wrap = row.closest(".jrn-grid-wrap")!;
          return wrap.scrollWidth - wrap.clientWidth;
        });
        expect(gridFits, `journal fits at ${size.width}×${size.height}`).toBeLessThanOrEqual(1);
        await expect(desc).toHaveValue("Synthetic journal line");
        expect(await desc.evaluate((input: HTMLInputElement) => [input.selectionStart, input.selectionEnd])).toEqual([3, 10]);
        await expect(debit).toHaveValue("825.125");
        expect(await page.locator("[data-testid^=jrn-total-]").allTextContents()).toEqual(totals);
        await debit.focus();
        await page.keyboard.press("Tab");
        await expect(credit).toBeFocused();
        await desc.focus();
      }
      await page.getByRole("button", { name: t("jrn.add_line") }).press("Enter");
      await expect(page.getByTestId("jrn-line-2")).toBeAttached();
    });

    if (vp.width === 960) test("long account, branch, currency, rate and allocation stay usable through reflow", async ({ page }) => {
      const api = await enterJournal(page, locale, t, true);
      await page.getByRole("button", { name: t("jrn.new") }).click();
      const line = page.getByTestId("jrn-line-0");
      const account = line.getByRole("combobox", { name: t("jrn.account"), exact: true });
      await account.fill("7000");
      await line.getByRole("option", { name: /7000/ }).click();
      const selected = await account.inputValue();
      expect(selected.length).toBeGreaterThan(50);
      const currency = line.getByLabel(t("jrn.currency"), { exact: true });
      const branch = line.getByLabel(t("jrn.branch"), { exact: true });
      await currency.selectOption("USD");
      await branch.selectOption("b2");
      const rate = line.getByLabel(t("jrn.rate_override"), { exact: true });
      const reason = line.getByLabel(t("jrn.rate_reason"), { exact: true });
      await rate.fill("0.709");
      await reason.fill("Synthetic rate");
      await line.getByRole("button", { name: t("jrn.add_allocation") }).click();
      const cost = line.getByLabel(t("jrn.cost_center"), { exact: true });
      await cost.selectOption("cc1");
      await reason.focus();
      for (const size of [{ width: 1366, height: 768 }, { width: 960, height: 600 }]) {
        await page.setViewportSize(size);
        await expect(reason).toBeFocused();
        await expect(reason).toHaveValue("Synthetic rate");
        await expect(rate).toHaveValue("0.709");
        await expect(account).toHaveValue(selected);
        await expect(branch).toHaveValue("b2");
        await expect(currency).toHaveValue("USD");
        await expect(cost).toHaveValue("cc1");
        expect(await line.evaluate((row) => {
          const wrapper = row.closest(".jrn-grid-wrap")!;
          return wrapper.scrollWidth - wrapper.clientWidth;
        })).toBeLessThanOrEqual(1);
      }
      expect(api.created.journal).toHaveLength(0);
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
