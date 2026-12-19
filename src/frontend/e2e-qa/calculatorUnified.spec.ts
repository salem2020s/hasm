import AxeBuilder from "@axe-core/playwright";
import { expect, test, type Page } from "@playwright/test";
import { appendFileSync, mkdirSync } from "node:fs";
import { join, resolve } from "node:path";
import { enter, LOCALES, measure, tr, WORKSPACE_VIEWPORTS } from "../e2e-geometry/harness";

/**
 * Unified calculator (D-497, issue 631, RM-8h-M2 / RM-8g): the desktop calculator has ONLY the default side dock and the independent floating window.
 * Journal editor, Arabic RTL and English LTR, 1920x1080 / 1366x768 / 960x600, tool states S0 none, S1 side dock, S2 side dock + Learning Mode + Information Panel,
 * S3 floating (default position), plus the phone drawer path. Geometry is measured with getBoundingClientRect (no pixel baselines). When UNIFIED_OUT is set the
 * screenshots (use deviceScaleFactor 2 through UNIFIED_DSF) and the measurement lines are written there (evidence folder, never a baseline).
 */
const OUT = process.env.UNIFIED_OUT ? resolve(process.env.UNIFIED_OUT) : "";
const prefix = (locale: string, vp: string, state: string) => `${locale}-${vp}-${state}`;

async function toggle(page: Page, id: string) {
  await page.getByTestId("view-menu-button").click();
  await page.getByTestId(`view-menu-${id}`).click();
  await page.waitForTimeout(300);
}

async function snapshot(page: Page, locale: string, vp: string, state: string, extra: Record<string, unknown> = {}) {
  await page.evaluate(() => document.fonts.ready.then(() => true));
  const m = await page.evaluate(() => {
    const box = (sel: string) => { const r = document.querySelector(sel)?.getBoundingClientRect(); return r && r.width > 0 ? { x: r.x, y: r.y, w: r.width, h: r.height, r: r.right, b: r.bottom } : null; };
    const vh = innerHeight;
    return {
      viewport: { w: document.documentElement.clientWidth, h: vh },
      editor: box("#content"), column: box("#workspace-secondary"), toolbay: box("[data-testid=workspace-toolbay]"),
      calc: box("[data-testid=calculator]"), float: box("[data-testid=calc-float]"),
      bottomRegion: document.querySelector("[data-testid=workspace-bottom]") !== null,
      calcInBay: !!document.querySelector("[data-testid=workspace-toolbay] [data-testid=calculator]"),
      hScroll: document.documentElement.scrollWidth > document.documentElement.clientWidth,
      essentialVisible: ["calc-display", "calc-key-digit-7", "calc-key-equals", "calc-copy", "calc-insert"].map((id) => {
        const r = document.querySelector(`[data-testid=${id}]`)?.getBoundingClientRect();
        return !!r && r.top >= 0 && r.bottom <= vh && r.left >= 0 && r.right <= document.documentElement.clientWidth;
      }),
    };
  });
  const g = await measure(page);
  const line = { locale, viewportName: vp, state, ...m, jrnLinesAboveBar: g.jrnLinesAboveBar, actionsInViewport: g.actionsInViewport, ...extra };
  if (OUT) {
    mkdirSync(OUT, { recursive: true });
    appendFileSync(join(OUT, "measurements.jsonl"), JSON.stringify(line) + "\n");
    await page.screenshot({ path: join(OUT, `${prefix(locale, vp, state)}.png`), animations: "disabled", caret: "hide" });
  }
  return line;
}

for (const locale of LOCALES) for (const viewport of WORKSPACE_VIEWPORTS) {
  test(`unified calculator side dock, combined and floating default ${locale} ${viewport.name}`, async ({ page }) => {
    test.setTimeout(120_000);
    const t = tr(locale);
    await page.setViewportSize(viewport);
    await enter(page, locale, "journal");
    const rtl = locale === "ar";
    const none = await snapshot(page, locale, viewport.name, "s0-none");

    // S1: side dock (the default): inside the tool bay at the logical inline end; no bottom region.
    await toggle(page, "calculator");
    const side = await snapshot(page, locale, viewport.name, "s1-side");
    expect(side.calcInBay, "docked in the tool bay").toBe(true);
    expect(side.bottomRegion, "no bottom region").toBe(false);
    expect(side.hScroll).toBe(false);
    expect(side.essentialVisible.every(Boolean), `essential controls visible ${JSON.stringify(side.essentialVisible)}`).toBe(true);
    if (rtl) expect(Math.abs(side.calc!.x - side.column!.x), "AR: inline end is the left edge").toBeLessThanOrEqual(24);
    else expect(Math.abs(side.viewport.w - side.calc!.r), "EN: inline end is the right edge").toBeLessThanOrEqual(24);
    expect(side.calc!.w).toBeLessThanOrEqual(333);
    expect(side.jrnLinesAboveBar, "complete journal lines above the Save bar").toBeGreaterThanOrEqual(viewport.width === 960 ? 1 : 2);
    expect(side.actionsInViewport, "Save bar visible").toBe(true);
    expect(side.editor!.w, "editor is not narrowed below the side dock budget").toBeGreaterThan(viewport.width === 960 ? 556 : 780);
    for (const placement of ["bottom"]) await expect(page.getByTestId(`view-menu-calculator-${placement}`)).toHaveCount(0);

    // S2: combined with Learning Mode and the Information Panel: the calculator sits BELOW the Learning panel and stays fully usable.
    await toggle(page, "learning");
    await toggle(page, "info");
    await expect(page.getByTestId("secondary-tabs")).toBeVisible();
    const combined = await snapshot(page, locale, viewport.name, "s2-combined");
    expect(combined.calcInBay).toBe(true);
    expect(combined.bottomRegion).toBe(false);
    expect(combined.essentialVisible.every(Boolean), `combined essential controls visible ${JSON.stringify(combined.essentialVisible)}`).toBe(true);
    const tabs = (await page.getByTestId("workspace-tabsection").boundingBox())!;
    const bay = (await page.getByTestId("workspace-toolbay").boundingBox())!;
    expect(tabs.y + tabs.height, "the Learning panel is above the calculator").toBeLessThanOrEqual(bay.y + 1);
    expect(tabs.height, "the Learning section stays usable").toBeGreaterThanOrEqual(119);
    expect(combined.jrnLinesAboveBar).toBeGreaterThanOrEqual(1);
    expect(combined.actionsInViewport).toBe(true);
    expect(combined.hScroll).toBe(false);
    // QA-019: the panel width is changed with the splitter (drag, arrow keys, Home/End, double-click or Escape to reset); the old width slider no longer exists.
    await expect(page.getByRole("slider", { name: t("workspace.panel_width") })).toHaveCount(0);
    const splitter = page.getByTestId("workspace-splitter-secondary");
    await expect(splitter).toBeVisible();
    const toolsTitle = page.locator(".workspace-region-title").getByText(t("workspace.secondary"), { exact: true });
    await expect(toolsTitle).toBeVisible();
    expect(await toolsTitle.evaluate((el) => {
      const range = document.createRange();
      range.selectNodeContents(el);
      return new Set(Array.from(range.getClientRects(), (rect) => rect.y)).size;
    }), "the workspace tool title stays on one line").toBe(1);
    if (viewport.height === 600) {
      await page.getByTestId("secondary-tabs").getByRole("tab", { name: t("info.title") }).click();
      const section = page.getByTestId("workspace-tabsection");
      const date = page.getByTestId("info-date");
      await expect(date).toBeVisible();
      const bounds = (await section.boundingBox())!;
      const dateBounds = (await date.boundingBox())!;
      expect(dateBounds.y).toBeGreaterThanOrEqual(bounds.y);
      expect(dateBounds.y + dateBounds.height).toBeLessThanOrEqual(bounds.y + bounds.height);
      await section.focus();
      await page.keyboard.press("End");
      await expect.poll(() => section.evaluate((el) => el.scrollTop)).toBeGreaterThan(0);
      await page.keyboard.press("Home");
      await expect.poll(() => section.evaluate((el) => el.scrollTop)).toBe(0);
      await snapshot(page, locale, viewport.name, "s2-information");
      await page.getByTestId("secondary-tabs").getByRole("tab", { name: t("learning.title") }).click();
    }
    await splitter.focus();
    await expect(splitter).toBeFocused();
    await splitter.press("Home");
    const narrowest = Number(await splitter.getAttribute("aria-valuenow"));
    await splitter.press("End");
    const widest = Number(await splitter.getAttribute("aria-valuenow"));
    expect(widest, "End makes the panel at least as wide as Home").toBeGreaterThanOrEqual(narrowest);
    await splitter.press("Escape");
    expect(Number(await splitter.getAttribute("aria-valuenow")), "Escape resets to the default size (REGION_LIMITS.secondary.initial)").toBe(320);
    await splitter.press("End");
    expect(Number(await splitter.getAttribute("aria-valuenow")), "End moves away from the default again").toBe(widest);
    await splitter.dblclick();
    expect(Number(await splitter.getAttribute("aria-valuenow")), "double-click resets to the default size").toBe(320);
    await expect(page.getByTestId("calc-display")).toBeInViewport();

    const axe = await new AxeBuilder({ page }).include("[data-testid=calculator]").withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
    expect(axe.violations.filter((v) => v.impact === "critical" || v.impact === "serious")).toEqual([]);
    await toggle(page, "info");
    await toggle(page, "learning");

    // S3: floating window chosen explicitly (user choice): not over Branch/Debit/Credit/Save at its default position, the editor is unchanged.
    await page.getByTestId("calc-display").focus();
    await page.keyboard.type("0.1+0.2");
    await page.keyboard.press("Enter");
    await expect(page.getByTestId("calc-display")).toHaveValue("0.3");
    await page.getByTestId("calc-mode").click();
    await expect(page.getByTestId("calc-float")).toBeVisible();
    await expect(page.getByTestId("calc-display")).toHaveValue("0.3");   // the session survived the switch
    await expect(page.getByTestId("calc-mode")).toBeFocused();
    await expect.poll(() => page.evaluate(() => {   // the window is inside the workspace area (below the top bar, beside the navigation) once the layout has settled
      const w = document.querySelector(".calc-float")!.getBoundingClientRect(), m = document.querySelector(".app-main")!.getBoundingClientRect();
      const top = document.querySelector(".app-topbar")!.getBoundingClientRect().bottom;
      return Math.max(m.left - w.left, w.right - Math.min(m.right, document.documentElement.clientWidth), top - w.top, w.bottom - innerHeight);
    })).toBeLessThanOrEqual(1);
    const primary = await page.evaluate(() => {
      const w = document.querySelector(".calc-float")!.getBoundingClientRect();
      const top = document.querySelector(".app-topbar")!.getBoundingClientRect().bottom;
      const overlap = (sel: string) => [...document.querySelectorAll(sel)].map((e) => e.getBoundingClientRect())
        .filter((r) => r.width > 0 && r.height > 0 && r.bottom > top && r.top < innerHeight && r.right > 0 && r.left < innerWidth)
        .map((r) => Math.max(0, Math.min(w.right, r.right) - Math.max(w.left, r.left)) * Math.max(0, Math.min(w.bottom, r.bottom) - Math.max(w.top, r.top)));
      const rects = (sel: string) => [...document.querySelectorAll(sel)].map((e) => { const r = e.getBoundingClientRect(); return [Math.round(r.left), Math.round(r.top), Math.round(r.right), Math.round(r.bottom)]; });
      return { desc: overlap("#jrn-desc"), branch: overlap("#jrn-branch"), amounts: overlap(".jrn-col-amt input"), actions: overlap(".jrn-actions button"),
        rects: { float: rects(".calc-float"), bounds: rects(".app-main"), branch: rects("#jrn-branch"), amounts: rects(".jrn-col-amt input").slice(0, 4) } };
    });
    const floating = await snapshot(page, locale, viewport.name, "s3-floating-default", { primary });
    expect(floating.bottomRegion).toBe(false);
    expect(floating.hScroll).toBe(false);
    expect(floating.editor!.w, "the editor keeps its width while the window floats").toBeCloseTo(none.editor!.w, 0);
    expect(Math.max(0, ...primary.branch), "Branch is not covered by the default position").toBeLessThanOrEqual(1);
    expect(Math.max(0, ...primary.amounts), "Debit/Credit are not covered by the default position").toBeLessThanOrEqual(1);
    expect(Math.max(0, ...primary.actions), "Save and Cancel are not covered by the default position").toBeLessThanOrEqual(1);
    expect(floating.actionsInViewport).toBe(true);

    // Back to the dock: the calculation is intact and keyboard focus stays on the switch control.
    await page.getByTestId("calc-mode").click();
    await expect(page.getByTestId("calculator")).toHaveAttribute("data-mode", "side");
    await expect(page.getByTestId("calc-display")).toHaveValue("0.3");
    await expect(page.getByTestId("calc-mode")).toBeFocused();
    await expect(page.getByRole("button", { name: t("jrn.save_draft") })).toBeVisible();

    // S4: the AUTOMATIC floating default (stored floating placement restored after a reload, no saved position or size, D-498): it never covers Description, Branch, Debit/Credit or Save;
    // where no clear site exists (960x600 journal header row) the side dock opens instead.
    await toggle(page, "calculator-floating");
    await expect(page.getByTestId("calc-float")).toBeVisible();
    await page.reload();
    const newEntry = page.getByRole("button", { name: t("jrn.new") });   // the list view has no essential entry field, so the floating window may sit over this button: activate it by keyboard
    await newEntry.focus();
    await page.keyboard.press("Enter");
    await expect(page.locator("#jrn-desc")).toBeVisible();
    await page.waitForTimeout(500);
    if (viewport.width === 960) {
      await expect(page.getByTestId("calculator")).toHaveAttribute("data-mode", "side");
      await expect(page.getByTestId("calc-float")).toHaveCount(0);
      await expect(page.locator("[data-testid=workspace-toolbay] [data-testid=calculator]")).toBeVisible();
      await snapshot(page, locale, viewport.name, "s4-automatic-docked-fallback");
    } else {
      await expect(page.getByTestId("calc-float")).toBeVisible();
      const auto = await page.evaluate(() => {
        const w = document.querySelector(".calc-float")!.getBoundingClientRect();
        const top = document.querySelector(".app-topbar")!.getBoundingClientRect().bottom;
        const overlap = (sel: string) => [...document.querySelectorAll(sel)].map((e) => e.getBoundingClientRect())
          .filter((r) => r.width > 0 && r.height > 0 && r.bottom > top && r.top < innerHeight)
          .map((r) => Math.max(0, Math.min(w.right, r.right) - Math.max(w.left, r.left)) * Math.max(0, Math.min(w.bottom, r.bottom) - Math.max(w.top, r.top)));
        return { desc: overlap("#jrn-desc"), branch: overlap("#jrn-branch"), amounts: overlap(".jrn-col-amt input"), actions: overlap(".jrn-actions button") };
      });
      expect(auto.desc.length, "Description is on screen").toBeGreaterThan(0);
      expect(Math.max(0, ...auto.desc), "Description is not covered by the automatic default").toBeLessThanOrEqual(1);
      expect(Math.max(0, ...auto.branch), "Branch is not covered by the automatic default").toBeLessThanOrEqual(1);
      expect(Math.max(0, ...auto.amounts), "Debit/Credit are not covered by the automatic default").toBeLessThanOrEqual(1);
      expect(Math.max(0, ...auto.actions), "Save and Cancel are not covered by the automatic default").toBeLessThanOrEqual(1);
      await snapshot(page, locale, viewport.name, "s4-automatic-floating");
    }
  });
}

for (const locale of LOCALES) {
  test(`unified calculator phone drawer path ${locale}`, async ({ page }) => {
    test.setTimeout(120_000);
    await page.setViewportSize({ width: 390, height: 844 });
    await enter(page, locale, "journal");
    await page.getByTestId("view-menu-button").click();
    await expect(page.getByTestId("view-menu-calculator-floating")).toHaveCount(0);
    await expect(page.getByTestId("view-menu-calculator-bottom")).toHaveCount(0);
    await page.getByTestId("view-menu-calculator").click();
    const calc = page.getByTestId("calculator");
    await expect(calc).toBeVisible();
    await expect(calc).toHaveAttribute("data-mode", "mobile");
    await expect(page.getByTestId("calc-float")).toHaveCount(0);
    await page.getByTestId("calc-key-digit-7").click();
    await page.getByTestId("calc-key-op-add").click();
    await page.getByTestId("calc-key-digit-5").click();
    await page.getByTestId("calc-key-equals").click();
    await expect(page.getByTestId("calc-display")).toHaveValue("12");
    expect(await page.evaluate(() => document.documentElement.scrollWidth > document.documentElement.clientWidth)).toBe(false);
    await snapshot(page, locale, "390x844", "mobile-drawer");
  });
}
