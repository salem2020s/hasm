import AxeBuilder from "@axe-core/playwright";
import { expect, test, type Page } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, WORKSPACE_VIEWPORTS, makeDeterministic, recorder, type Locale } from "./capture";

/**
 * Professional Calculator visual QA (UI roadmap slice 5, docs/UI-SLICE-5-CALCULATOR.md): the journal entry screen with the calculator docked, floating (default place and moved) and after an
 * explicit insertion into a debit field, in Arabic RTL and English LTR at 1920x1080, 1366x768 and 960x600. Evidence for a reviewer to LOOK at against the package screenshots
 * (floating.png, bottom-dock.png). The floating overlay leaves the document width unchanged and can move over it when requested.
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

      await page.getByTestId("calc-mode").click();
      const win = page.getByTestId("calc-float");
      await expect(win).toBeVisible();
      await page.getByTestId("calc-display").focus();
      await page.keyboard.type("12.5+7.5");
      await page.keyboard.press("Enter");
      await expect(page.getByTestId("calc-display")).toHaveValue("20");
      await shot("calculator-journal", "floating", { evidence: [win] });

      const grip = page.getByTestId("calc-grip");
      await grip.focus();
      await page.keyboard.press("Shift+ArrowDown");
      await expect(grip).toBeFocused();
      await debit.focus();
      await page.getByTestId("calc-insert").focus();
      await expect(page.getByTestId("calc-insert")).toBeEnabled();
      await page.keyboard.press("Enter");
      await expect(debit).toHaveValue("20");
      await shot("calculator-journal", "floating-moved-inserted", { evidence: [win, debit] });
    });
  });
}

const CALCULATOR_VIEWS = [{ name: "2560x1440", width: 2560, height: 1440 }, ...WORKSPACE_VIEWPORTS] as const;
for (const locale of LOCALES) for (const vp of CALCULATOR_VIEWS) {
  test(`RM-8h calculator window ${locale} ${vp.name}`, async ({ page }) => {
    const t = (key: string) => catalog[locale][key]!;
    await page.setViewportSize(vp);
    const api = await enterJournal(page, locale, t);
    const shot = recorder(page, api, locale, vp);
    await page.getByRole("button", { name: t("jrn.new") }).click();
    const debit = page.getByLabel(t("jrn.debit")).first();
    await debit.fill("7");
    await page.locator("#jrn-desc").fill("Unsaved calculator window draft");
    await debit.focus();

    const geometry = () => page.evaluate(() => {
      const box = (selector: string) => {
        const r = document.querySelector(selector)?.getBoundingClientRect();
        return r ? { x: r.x, y: r.y, w: r.width, h: r.height, right: r.right, bottom: r.bottom } : null;
      };
      return { content: box("#content"), navArea: box(".app-main"),
        topbar: box(".app-topbar"), footer: box(".workspace-footer"), win: box(".calc-float"),
        keypad: box(".calc-pad"), display: box(".calc-display"), viewport: { w: document.documentElement.clientWidth, h: innerHeight } };
    });
    const checkInside = async () => {
      await expect.poll(async () => {
        const g = await geometry();
        return Math.max(Math.max(0, g.navArea!.x) - g.win!.x,
          g.win!.right - Math.min(g.navArea!.right, g.viewport.w),
          g.topbar!.bottom - g.win!.y, g.win!.bottom - (g.viewport.h - (g.footer?.h ?? 0)));
      }).toBeLessThanOrEqual(1);
      return geometry();
    };
    const drag = async (id: string, dx: number, dy: number) => {
      const box = (await page.getByTestId(id).boundingBox())!;
      await page.mouse.move(box.x + box.width / 2, box.y + box.height / 2);
      await page.mouse.down();
      await page.mouse.move(box.x + box.width / 2 + dx, box.y + box.height / 2 + dy, { steps: 4 });
      await page.mouse.up();
    };
    const before = await geometry();
    await page.getByTestId("view-menu-button").click();
    await page.getByTestId("view-menu-calculator-floating").click();
    const win = page.getByTestId("calc-float");
    await expect(win).toBeVisible();
    const opened = await checkInside();
    expect(before.content!.w).toBeGreaterThan(500);
    expect(opened.content!.w).toBeCloseTo(before.content!.w, 0);
    expect(opened.content!.h).toBeCloseTo(before.content!.h, 0);
    const defaultCoverage = await page.evaluate(() => {
      const w = document.querySelector(".calc-float")!.getBoundingClientRect();
      const main = document.querySelector(".app-main")!.getBoundingClientRect();
      const header = document.querySelector(".app-topbar")!.getBoundingClientRect();
      const rtl = document.documentElement.dir === "rtl";
      const preferredX = rtl ? main.left + 12 : Math.min(main.right, document.documentElement.clientWidth) - w.width - 12;
      const fields = [...document.querySelectorAll("#content :is(input:not([type=hidden]), select, textarea, button, .jrn-actions)")];
      const overlap = (x: number, y: number) => fields.reduce((total, el) => {
        const r = el.getBoundingClientRect();
        return total + Math.max(0, Math.min(x + w.width, r.right) - Math.max(x, r.left)) *
          Math.max(0, Math.min(y + w.height, r.bottom) - Math.max(y, r.top));
      }, 0);
      return { actual: overlap(w.x, w.y), previous: overlap(preferredX, header.bottom + 12) };
    });
    expect(defaultCoverage.actual).toBeLessThanOrEqual(defaultCoverage.previous + 1);
    // RM-8h-M2: the aggregate overlap metric alone can hide a regression on a
    // primary accounting field. Inspect the actual field rectangles separately.
    if (vp.width === 960 || vp.width === 1366) {
      const selector = vp.width === 960 ? "#jrn-branch" : ".jrn-col-amt input";
      const primary = await page.evaluate((selector) => {
        const overlay = document.querySelector(".calc-float")!.getBoundingClientRect();
        const top = document.querySelector(".app-topbar")!.getBoundingClientRect().bottom;
        const bottom = innerHeight - (document.querySelector(".workspace-footer")?.getBoundingClientRect().height ?? 0);
        const fields = [...document.querySelectorAll(selector)].map((field) => field.getBoundingClientRect())
          .filter((r) => r.width > 0 && r.height > 0 && r.bottom > top && r.top < bottom && r.right > 0 && r.left < innerWidth);
        return { count: fields.length, overlaps: fields.map((r) =>
          Math.max(0, Math.min(overlay.right, r.right) - Math.max(overlay.left, r.left)) *
          Math.max(0, Math.min(overlay.bottom, r.bottom) - Math.max(overlay.top, r.top))) };
      }, selector);
      expect(primary.count, "expected visible primary accounting fields").toBeGreaterThan(0);
      expect(Math.max(...primary.overlaps), "default floating calculator must not obscure primary entry fields").toBeLessThanOrEqual(1);
      console.log("RM8H-M2", JSON.stringify({ locale, viewport: vp.name, primary }));
    }
    const save = page.getByRole("button", { name: t("jrn.save_draft") });
    expect(await save.evaluate((button) => {
      const r = button.getBoundingClientRect();
      return button.contains(document.elementFromPoint(r.x + r.width / 2, r.y + r.height / 2));
    })).toBe(true);
    await shot("rm8h", "floating-default");

    const display = page.getByTestId("calc-display");
    await display.focus();
    await page.keyboard.type("0.1+0.2");
    await page.keyboard.press("Enter");
    await expect(display).toHaveValue("0.3");

    // Stage a centered window so the directional gestures have room even after automatic placement.
    const centerX = (opened.navArea!.x + opened.navArea!.right - opened.win!.w) / 2;
    const centerY = (opened.topbar!.bottom + opened.viewport.h - opened.win!.h) / 2;
    await drag("calc-grip", centerX - opened.win!.x, centerY - opened.win!.y);
    const centered = await checkInside();
    const grip = page.getByTestId("calc-grip");
    await grip.focus();
    const into = locale === "ar" ? "ArrowRight" : "ArrowLeft";
    await grip.press(`Shift+${into}`);
    await grip.press("Shift+ArrowDown");
    await expect(grip).toBeFocused();
    const moved = await checkInside();
    expect(Math.abs(moved.win!.x - centered.win!.x)).toBeGreaterThan(30);

    await drag("calc-grip", locale === "ar" ? 48 : -48, -42);
    const dragged = await checkInside();
    expect(Math.abs(dragged.win!.x - moved.win!.x)).toBeGreaterThan(30);
    await drag("calc-resize-se", 24, 26);
    const corner = await checkInside();
    expect(corner.win!.w).toBeGreaterThan(dragged.win!.w + 10);
    expect(corner.win!.h).toBeGreaterThan(dragged.win!.h + 10);
    await drag("calc-resize-n", 0, -16);
    const edged = await checkInside();
    expect(edged.win!.h).toBeGreaterThan(corner.win!.h + 8);

    const keyboardResize = page.getByTestId("calc-keyboard-resize");
    await keyboardResize.focus();
    await keyboardResize.press(into === "ArrowRight" ? "ArrowLeft" : "ArrowRight");
    await expect(keyboardResize).toBeFocused();
    const expanded = await checkInside();
    expect(expanded.win!.w).toBeGreaterThan(edged.win!.w + 8);
    expect(expanded.keypad!.bottom).toBeLessThanOrEqual(expanded.win!.bottom + 1);
    await shot("rm8h", "moved-resized");

    const toggle = page.getByTestId("calc-minimize");
    await toggle.click();
    await expect(toggle).toBeFocused();
    await expect(display).toBeHidden();
    const minimized = await checkInside();
    expect(minimized.win!.h).toBeLessThan(60);
    expect(minimized.content!.w).toBeCloseTo(before.content!.w, 0);
    expect(minimized.content!.h).toBeCloseTo(before.content!.h, 0);
    await shot("rm8h", "minimized");
    await toggle.click();
    await expect(display).toHaveValue("0.3");
    expect((await geometry()).win).toEqual(expanded.win);
    await page.getByTestId("calc-more").locator("summary").click();
    await expect(page.getByTestId("calc-history-0")).toContainText("0.3");
    await page.getByTestId("calc-more").locator("summary").click();

    await page.setViewportSize({ width: 960, height: 600 });
    await expect(win).toBeVisible();
    await checkInside();
    await page.setViewportSize({ width: 800, height: 460 });
    await expect(win).toBeVisible();
    await expect.poll(async () => (await geometry()).win!.h).toBeLessThan(expanded.win!.h);
    await checkInside();
    await page.getByTestId("calc-grip").focus();
    await page.setViewportSize({ width: 960, height: 350 });
    await expect(win).toHaveCount(0);
    await expect(page.getByTestId("calculator")).toHaveAttribute("data-mode", "side");
    await expect(page.getByTestId("calc-placement")).toBeFocused();
    await expect(display).toHaveValue("0.3");
    await page.setViewportSize(vp);
    await expect.poll(async () => {
      const current = (await geometry()).win;
      if (!current) return Number.POSITIVE_INFINITY;
      const original = expanded.win!;
      return Math.max(Math.abs(current.x - original.x), Math.abs(current.y - original.y),
        Math.abs(current.w - original.w), Math.abs(current.h - original.h));
    }).toBeLessThanOrEqual(1);
    await page.getByTestId("calc-placement").click();
    await expect(page.getByTestId("calculator")).toHaveAttribute("data-mode", "bottom");
    await expect(display).toHaveValue("0.3");
    await page.getByTestId("calc-placement").click();
    await expect(page.getByTestId("calculator")).toHaveAttribute("data-mode", "side");
    await page.getByTestId("calc-mode").click();
    await expect(display).toHaveValue("0.3");
    await expect(page.locator("#jrn-desc")).toHaveValue("Unsaved calculator window draft");
    await expect(debit).toHaveValue("7");
    await expect(page.getByTestId("calc-insert")).toBeEnabled();
    await page.getByTestId("calc-insert").press("Enter");
    await expect(debit).toHaveValue("0.3");

    await toggle.click();
    await page.reload();
    await expect(win).toBeVisible();
    await expect(toggle).toHaveAttribute("aria-expanded", "false");
    await toggle.click();
    await expect.poll(async () => {
      const current = (await geometry()).win;
      if (!current) return Number.POSITIVE_INFINITY;
      const original = expanded.win!;
      return Math.max(Math.abs(current.x - original.x), Math.abs(current.y - original.y),
        Math.abs(current.w - original.w), Math.abs(current.h - original.h));
    }).toBeLessThanOrEqual(1);
    await page.getByTestId("calc-reset").click();
    await expect.poll(async () => (await geometry()).win!.w).toBe(opened.win!.w);
    await expect.poll(async () => (await geometry()).win!.h).toBe(opened.win!.h);
    console.log("RM8H", JSON.stringify({ locale, viewport: vp.name, before, opened, expanded, minimized, defaultCoverage }));
  });
}

for (const locale of LOCALES) {
  test(`RM-8h touch drag and intentional overlap ${locale}`, async ({ page }) => {
    const t = (key: string) => catalog[locale][key]!;
    await page.setViewportSize({ width: 960, height: 600 });
    await enterJournal(page, locale, t);
    await page.getByRole("button", { name: t("jrn.new") }).click();
    await page.getByTestId("view-menu-button").click();
    await page.getByTestId("view-menu-calculator-floating").click();
    const win = page.getByTestId("calc-float");
    const grip = page.getByTestId("calc-grip");
    await expect(win).toBeVisible();
    const before = (await win.boundingBox())!;
    const handle = (await grip.boundingBox())!;
    const field = (await page.locator("#jrn-desc").boundingBox())!;
    const x = handle.x + handle.width / 2;
    const y = handle.y + handle.height / 2;
    const dx = field.x + field.width / 2 - before.x - before.width / 2;
    const dy = field.y + field.height / 2 - before.y - 54;
    const cdp = await page.context().newCDPSession(page);
    try {
      await cdp.send("Input.dispatchTouchEvent", { type: "touchStart", touchPoints: [{ x, y }] });
      await cdp.send("Input.dispatchTouchEvent", { type: "touchMove", touchPoints: [{ x: x + dx, y: y + dy }] });
      await cdp.send("Input.dispatchTouchEvent", { type: "touchEnd", touchPoints: [] });
    } finally { await cdp.detach(); }
    const after = (await win.boundingBox())!;
    expect(Math.abs(after.x - before.x) + Math.abs(after.y - before.y)).toBeGreaterThan(20);
    expect(after.x).toBeLessThan(field.x + field.width);
    expect(after.x + after.width).toBeGreaterThan(field.x);
    expect(after.y).toBeLessThan(field.y + field.height);
    expect(after.y + after.height).toBeGreaterThan(field.y);

    const axe = await new AxeBuilder({ page }).include("[data-testid=calc-float]")
      .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
    expect(axe.violations).toEqual([]);

    await page.getByTestId("calc-minimize").click();
    const minimized = (await win.boundingBox())!;
    await grip.focus();
    await grip.press("Shift+ArrowDown");
    await expect(grip).toBeFocused();
    expect((await win.boundingBox())!.y).toBeGreaterThan(minimized.y);
    await page.getByTestId("calc-close").click();
    await page.setViewportSize({ width: 1920, height: 1080 });
    await expect(win).toHaveCount(0);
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
