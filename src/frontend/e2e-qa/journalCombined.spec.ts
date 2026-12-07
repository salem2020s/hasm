import { mkdirSync } from "node:fs";
import { join } from "node:path";
import { expect, test } from "@playwright/test";
import { enter, LOCALES, measure, setState, tr, WORKSPACE_VIEWPORTS } from "../e2e-geometry/harness";
import { OUT } from "./capture";

for (const locale of LOCALES) for (const viewport of WORKSPACE_VIEWPORTS) {
  test(`RM-6b journal ${locale} ${viewport.name}`, async ({ page }) => {
    await page.setViewportSize(viewport);
    await enter(page, locale, "journal");
    const dir = join(OUT, "rm6b");
    mkdirSync(dir, { recursive: true });
    for (const state of ["none", "calc", "combined", "bottom"] as const) {
      if (state === "bottom") {
        for (const id of ["learning", "info", "calculator-bottom"]) {
          await page.getByTestId("view-menu-button").click();
          await page.getByTestId(`view-menu-${id}`).click();
        }
      } else {
        await setState(page, state);
      }
      await page.evaluate(() => { window.scrollTo(0, 0); });
      const g = await measure(page);
      const sizes = await page.evaluate(() => ({
        scroll: scrollY,
        header: document.querySelector(".jrn-card-header")!.getBoundingClientRect().height,
        date: document.querySelector("#jrn-date")!.getBoundingClientRect().width,
        account: document.querySelector(".jrn-col-acct input")!.getBoundingClientRect().width,
        rows: [...document.querySelectorAll(".jrn-grid tbody tr")].map((row) => row.getBoundingClientRect().bottom),
      }));
      console.log("RM6B", JSON.stringify({ locale, viewport: viewport.name, state, ...sizes, lines: g.jrnLinesAboveBar, save: g.actionsBar, bottom: g.bottom }));
      await page.screenshot({ path: join(dir, `${locale}-${viewport.name}-${state}.png`), animations: "disabled", caret: "hide" });
      if (process.env.RM6B_MEASURE_ONLY === "1") continue;
      expect(sizes.scroll).toBe(0);
      expect(g.jrnGridMinWidth).toBe("0px");
      expect(g.jrnWrapScrolls).toBe(false);
      expect(g.hScroll).toBe(false);
      expect(g.actionsInViewport).toBe(true);
      expect(g.jrnLinesAboveBar).toBeGreaterThanOrEqual(viewport.width === 960 ? 1 : 2);
      if (state === "combined" && viewport.width === 960) {
        expect(sizes.header).toBeLessThanOrEqual(locale === "ar" ? 138 : 134);
        expect(sizes.date).toBeGreaterThanOrEqual(166);
        expect(sizes.date).toBeLessThanOrEqual(170);
        const description = page.getByLabel(tr(locale)("jrn.description"), { exact: true });
        const value = "0123456789".repeat(50);
        await description.fill(value);
        await description.press("End");
        await expect(description).toHaveValue(value);
        await expect(description).toBeFocused();
        await description.fill("");
      }
    }
  });
}
