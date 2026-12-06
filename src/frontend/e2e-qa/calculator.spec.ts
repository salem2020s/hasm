import AxeBuilder from "@axe-core/playwright";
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

      // Default side dock: the keypad is left-to-right in both languages.
      await open();
      const calc = page.getByTestId("calculator");
      await expect(calc).toBeVisible();
      await expect(calc.locator(".calc-pad")).toHaveCSS("direction", "ltr");
      await expect(page.getByTestId("workspace-toolbay").getByTestId("calculator")).toBeVisible();
      const bounds = (await calc.boundingBox())!;
      expect(bounds.width).toBeGreaterThanOrEqual(vp.width === 960 ? 240 : 273);
      expect(bounds.width).toBeLessThanOrEqual(320);
      expect(bounds.height).toBeLessThanOrEqual(vp.width === 960 ? 360 : 415);
      expect(Math.abs((await page.locator(".workspace-main").boundingBox())!.width - (vp.width === 1920 ? 1354 : vp.width === 1366 ? 800 : 578))).toBeLessThanOrEqual(2);
      console.log("RM5", JSON.stringify({ locale, viewport: vp.name, placement: "side", bounds }));

      await shot("calculator-journal", "docked", { evidence: [calc] });

      const menu = async (id: string) => {
        await page.getByTestId("view-menu-button").click();
        await page.getByTestId(`view-menu-${id}`).click();
      };
      await menu("learning");
      await menu("info");
      await expect(page.getByTestId("workspace-tabsection")).toBeVisible();
      const tools = (await page.getByTestId("workspace-tabsection").boundingBox())!;
      expect(tools.height).toBeGreaterThanOrEqual(119);
      for (const id of ["calc-display", "calc-key-digit-7", "calc-key-equals", "calc-copy", "calc-insert"]) {
        await expect(page.getByTestId(id), `combined: ${id} is fully visible`).toBeInViewport({ ratio: 1 });
      }
      await shot("calculator-journal", "combined");
      await menu("info");
      await menu("learning");

      await menu("calculator-bottom");
      await expect(calc).toHaveAttribute("data-mode", "bottom");
      if (vp.width === 960) {
        await expect(page.getByTestId("workspace-bottom")).toHaveCount(0);
        await expect(page.getByTestId("workspace-toolbay").getByRole("status").filter({ hasText: t("calc.bottom_no_room") })).toBeVisible();
      } else {
        const bottom = page.getByTestId("workspace-bottom");
        await expect(bottom.getByTestId("calculator")).toBeVisible();
        const sizes = await bottom.evaluate((region) => {
          const box = region.getBoundingClientRect();
          const calc = region.querySelector(".calc")!.getBoundingClientRect();
          const limit = document.querySelector(".jrn-actions")!.getBoundingClientRect().top;
          const rows = [...document.querySelectorAll(".jrn-grid tbody tr")].filter((r) => r.getBoundingClientRect().bottom <= limit + 1).length;
          return { viewportHeight: innerHeight, regionBottom: box.bottom, calcBottom: calc.bottom, unused: 1 - calc.width / box.width, rows };
        });
        expect(sizes.regionBottom).toBeLessThanOrEqual(sizes.viewportHeight + 1);
        expect(sizes.calcBottom).toBeLessThanOrEqual(sizes.regionBottom + 1);
        expect(sizes.unused).toBeLessThanOrEqual(0.25);
        expect(sizes.rows).toBeGreaterThanOrEqual(vp.width === 1920 ? 2 : 1);
        console.log("RM5", JSON.stringify({ locale, viewport: vp.name, placement: "bottom", ...sizes }));
      }
      await shot("calculator-journal", "bottom");
      await menu("calculator-side");
      await expect(calc).toHaveAttribute("data-mode", "side");

      // Safe placement. With free room beside the editor (>= 50rem after the window's strip) Float opens the window beside the form; without it Float is unavailable and the calculator stays docked.
      // Either way nothing may be covered by default: asserted with bounding boxes against every field, total and button of the form, and the lines grid must not scroll sideways.
      const floatBtn = page.getByTestId("calc-mode");
      const canFloat = (await floatBtn.getAttribute("aria-disabled")) !== "true";
      expect(canFloat, "Float is offered exactly when the editor keeps its room (1920 and 1366 yes; 960 no)").toBe(vp.width >= 1366);
      const win = page.getByTestId("calc-float");
      if (canFloat) { await floatBtn.click(); await expect(win).toBeVisible(); }
      else { await floatBtn.click({ force: true }); await expect(page.getByTestId("calc-message")).toHaveText(t("calc.float_no_room")); await expect(win).toHaveCount(0); await shot("calculator-journal", "float-unavailable-docked", { evidence: [calc] }); }
      await page.getByTestId("calc-display").focus();
      await page.keyboard.type("12.5+7.5");
      await page.keyboard.press("Enter");
      await expect(page.getByTestId("calc-display")).toHaveValue("20");
      await page.evaluate(() => new Promise<void>((r) => requestAnimationFrame(() => requestAnimationFrame(() => r()))));
      const geometry = await page.evaluate(() => {
        const calcEl = document.querySelector("[data-testid=calc-float]") ?? document.querySelector("[data-testid=workspace-bottom]") ?? document.querySelector("[data-testid=workspace-toolbay]")!;   // RM-4: at 960x600 the height rule moves the docked calculator into the tool bay of the inline-end column
        const w = calcEl.getBoundingClientRect();
        const floating = calcEl.getAttribute("data-testid") === "calc-float";
        const hit = (r: DOMRect) => r.width > 0 && r.height > 0 && r.left < w.right && r.right > w.left && r.top < w.bottom && r.bottom > w.top;
        const targets = Array.from(document.querySelectorAll<HTMLElement>("#content input:not([type=hidden]), #content select, #content textarea, #content button, #content tfoot th, #content tfoot td, #content [data-testid=jrn-totals]"));
        const wraps = Array.from(document.querySelectorAll<HTMLElement>("#content .table-wrap"));
        return {
          floating,
          overlap: floating ? targets.filter((el) => !el.closest("[data-calc-root]") && hit(el.getBoundingClientRect())).map((el) => el.getAttribute("aria-label") ?? el.getAttribute("data-testid") ?? el.tagName) : [],
          sideways: wraps.filter((el) => el.scrollWidth > el.clientWidth + 1).length,
          saveChecked: targets.length,
        };
      });
      expect(geometry.saveChecked).toBeGreaterThan(5);
      expect(geometry.floating).toBe(canFloat);
      expect(geometry.overlap, "the calculator at its default place must cover no field, total or action").toEqual([]);
      if (canFloat) expect(geometry.sideways, "the journal lines grid must stay fully visible beside the floating calculator").toBe(0);
      await shot("calculator-journal", canFloat ? "floating" : "docked-result", { evidence: [canFloat ? win : calc] });

      // Explicit insertion into the focused debit field (moved with the keyboard first when floating).
      if (canFloat) {
        await page.getByTestId("calc-grip").focus();
        for (let i = 0; i < 4; i++) await page.keyboard.press("Shift+ArrowDown");
        await expect(win, "moving with the keyboard keeps the window floating").toBeVisible();
        await expect(page.getByTestId("calc-grip")).toBeFocused();
      }
      await debit.focus();
      await page.getByTestId("calc-display").focus();
      await expect(page.getByTestId("calc-insert")).toBeEnabled();
      await page.getByTestId("calc-insert").click();
      await expect(debit).toHaveValue("20");
      await shot("calculator-journal", canFloat ? "floating-moved-inserted" : "docked-inserted", { evidence: canFloat ? [win, debit] : [debit] });
      if (canFloat) await expect(win, "the floating-moved-inserted capture is of the FLOATING state").toBeVisible();
    });
  });
}

// Review 2 M1 in a real browser: a floating calculator that auto-docks when the window shrinks is closed by the bottom region's own close button and stays closed.
for (const locale of LOCALES) {
  const t = (k: string): string => { const v = catalog[locale][k]; if (v === undefined) throw new Error(`missing catalog key ${k}`); return v; };
  test.describe(`calculator auto-dock close ${locale}`, () => {
    test.use({ viewport: { width: 1920, height: 1080 } });
    test("shrinking docks the floating calculator; the side bay's close button closes it for good", async ({ page }) => {
      await enterJournal(page, locale, t);
      await page.getByTestId("view-menu-button").click(); await page.getByTestId("view-menu-calculator").click();
      await page.getByTestId("calc-mode").click();
      await expect(page.getByTestId("calc-float")).toBeVisible();
      await page.setViewportSize({ width: 960, height: 600 });
      await expect(page.getByTestId("calc-float")).toHaveCount(0);
      await expect(page.getByTestId("workspace-toolbay")).toBeVisible();
      await page.getByTestId("workspace-toolbay-close-tool").click();
      await page.waitForTimeout(400);
      await expect(page.getByTestId("workspace-bottom")).toHaveCount(0);
      await expect(page.getByTestId("calculator")).toHaveCount(0);
      await page.setViewportSize({ width: 1920, height: 1080 });
      await page.waitForTimeout(400);
      await expect(page.getByTestId("calc-float")).toHaveCount(0);
      await expect(page.getByTestId("calculator")).toHaveCount(0);
    });
  });
}

// Review 3 H1: keyboard movement must keep the window floating and keep focus on the grip, and a move toward the form stops at the edge of the reserved strip (nothing is covered).
async function coveredByWindow(page: Page): Promise<string[]> {
  return page.evaluate(() => {
    const w = document.querySelector("[data-testid=calc-float]")!.getBoundingClientRect();
    const hit = (r: DOMRect) => r.width > 0 && r.height > 0 && r.left < w.right && r.right > w.left && r.top < w.bottom && r.bottom > w.top;
    return Array.from(document.querySelectorAll<HTMLElement>("#content input:not([type=hidden]), #content select, #content textarea, #content button, #content tfoot th, #content tfoot td"))
      .filter((el) => !el.closest("[data-calc-root]") && hit(el.getBoundingClientRect())).map((el) => el.getAttribute("aria-label") ?? el.getAttribute("data-testid") ?? el.tagName);
  });
}
for (const locale of LOCALES) {
  const t = (k: string): string => { const v = catalog[locale][k]; if (v === undefined) throw new Error(`missing catalog key ${k}`); return v; };
  test.describe(`calculator keyboard movement ${locale}`, () => {
    test.use({ viewport: { width: 1920, height: 1080 } });
    test("arrow keys keep it floating with focus on the grip and never cover the form; a move toward the form clamps at the strip", async ({ page }) => {
      await enterJournal(page, locale, t);
      await page.getByRole("button", { name: t("jrn.new") }).click();
      await expect(page.getByTestId("jrn-lines")).toBeVisible();
      await page.getByTestId("view-menu-button").click(); await page.getByTestId("view-menu-calculator").click();
      await page.getByTestId("calc-mode").click();
      const win = page.getByTestId("calc-float");
      await expect(win).toBeVisible();
      const grip = page.getByTestId("calc-grip");
      await grip.focus();
      const toForm = locale === "ar" ? "ArrowRight" : "ArrowLeft";
      const away = locale === "ar" ? "ArrowLeft" : "ArrowRight";
      for (const key of ["ArrowDown", "ArrowDown", "ArrowDown", "Shift+ArrowDown", away, "ArrowUp"]) {
        await page.keyboard.press(key);
        await page.waitForTimeout(80);
        await expect(win, `still floating after ${key}`).toBeVisible();
        await expect(grip, `focus stays on the grip after ${key}`).toBeFocused();
        expect(await coveredByWindow(page)).toEqual([]);
      }
      for (let i = 0; i < 60; i++) await page.keyboard.press(toForm);
      await page.waitForTimeout(150);
      await expect(win, "a move toward the form stops at the strip: still floating").toBeVisible();
      await expect(grip).toBeFocused();
      expect(await coveredByWindow(page)).toEqual([]);
      const stopped = await win.boundingBox();
      for (let i = 0; i < 5; i++) await page.keyboard.press(toForm);
      await page.waitForTimeout(100);
      expect((await win.boundingBox())?.x, "it stopped at the edge of the form: more presses do not move it").toBe(stopped?.x);
    });
  });
}

// Review 3 M1: with a 20px root font the minimum editor width scales with the font: floating is offered only when the journal grid stays fully visible beside it (else docked).
for (const width of [1700, 1800, 2200]) {
  const t = (k: string): string => { const v = catalog.en[k]; if (v === undefined) throw new Error(`missing catalog key ${k}`); return v; };
  test.describe(`calculator with a 20px root font at ${width}px`, () => {
    test.use({ viewport: { width, height: 1000 } });
    test("floats only when the lines grid does not scroll sideways, otherwise stays docked", async ({ page }) => {
      await enterJournal(page, "en", t);
      await page.getByRole("button", { name: t("jrn.new") }).click();
      await expect(page.getByTestId("jrn-lines")).toBeVisible();
      await page.evaluate(() => { document.documentElement.style.fontSize = "20px"; });
      await page.getByTestId("view-menu-button").click(); await page.getByTestId("view-menu-calculator").click();
      await page.getByTestId("calc-mode").click({ force: true });
      await page.waitForTimeout(300);
      const floating = (await page.getByTestId("calc-float").count()) > 0;
      const sideways = await page.evaluate(() => Array.from(document.querySelectorAll<HTMLElement>("#content .table-wrap")).filter((el) => el.scrollWidth > el.clientWidth + 1).length);
      if (floating) expect(sideways, "floating beside the grid must not push it into sideways scroll").toBe(0);
      else await expect(page.getByTestId("workspace-toolbay")).toBeVisible();
      expect(floating, "1700 and 1800 do not have the room at a 20px font; 2200 does").toBe(width >= 2200);
    });
  });
}

for (const locale of LOCALES) {
  const t = (key: string) => catalog[locale][key]!;
  test(`all six calculator placement transitions preserve the session (${locale})`, async ({ page }) => {
    const vp = WORKSPACE_VIEWPORTS[1];
    await page.setViewportSize(vp);
    const api = await enterJournal(page, locale, t);
    await page.getByRole("button", { name: t("jrn.new") }).click();
    const debit = page.getByLabel(t("jrn.debit")).first();
    await debit.fill("7");
    await page.locator("#jrn-desc").fill("Unsaved RM-5 draft");
    await debit.focus();
    await page.getByTestId("view-menu-button").click();
    await page.getByTestId("view-menu-calculator").click();
    const calculator = page.getByTestId("calculator");
    const display = page.getByTestId("calc-display");
    await display.focus();
    await page.keyboard.type("8.125+2");
    await page.keyboard.press("Enter");
    await page.getByTestId("calc-more").locator("summary").click();
    await page.getByTestId("calc-precision").selectOption("3");
    await page.getByTestId("calc-more").locator("summary").click();
    const entries = await page.getByTestId("calc-history").textContent();
    const target = await page.getByTestId("calc-target").textContent();
    const shot = recorder(page, api, locale, vp);
    for (const [button, placement] of [["calc-placement", "bottom"], ["calc-mode", "floating"], ["calc-mode", "side"], ["calc-mode", "floating"], ["calc-placement", "bottom"], ["calc-placement", "side"]]) {
      await page.getByTestId(button!).click();
      await expect(calculator).toHaveAttribute("data-mode", placement!);
      await expect(page.getByTestId(button!)).toBeFocused();
      await expect(display).toHaveValue("10.125");
      await expect(page.getByTestId("calc-history")).toHaveText(entries!);
      await expect(page.getByTestId("calc-precision")).toHaveValue("3");
      await expect(page.getByTestId("calc-target")).toHaveText(target!);
      await expect(page.locator("#jrn-desc")).toHaveValue("Unsaved RM-5 draft");
      await expect(debit).toHaveValue("7");
      if (placement === "bottom") await expect(page.getByTestId("workspace-bottom").getByTestId("calculator")).toBeVisible();
    }
    for (const placement of ["side", "floating", "bottom"]) {
      await page.getByTestId("view-menu-button").click();
      await page.getByTestId(`view-menu-calculator-${placement}`).click();
      await expect(calculator).toHaveAttribute("data-mode", placement);
      for (const id of ["calc-display", "calc-key-digit-7", "calc-key-equals", "calc-copy", "calc-insert"]) {
        await expect(page.getByTestId(id)).toBeInViewport({ ratio: 1 });
      }
      const result = await new AxeBuilder({ page }).include("[data-testid=calculator]").withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
      expect(result.violations.filter((item) => item.impact === "critical" || item.impact === "serious")).toEqual([]);
      await shot("calculator-placement", placement);
    }
    expect(api.created.journal).toHaveLength(0);
  });
}
