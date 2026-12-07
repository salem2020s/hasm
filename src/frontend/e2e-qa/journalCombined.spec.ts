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
        await page.getByTestId("view-menu-button").click();
        await page.getByTestId("view-menu-calculator-bottom").click();
        const calculator = page.getByTestId("calculator");
        if (viewport.height >= 768) {
          await expect(page.locator(".workspace-bottom").getByTestId("calculator")).toBeVisible();
        } else {
          await expect(calculator).toBeVisible();
          await expect(page.locator(".workspace-bottom").getByTestId("calculator")).toHaveCount(0);
        }
        await expect(page.getByTestId("secondary-tabs").getByRole("tab")).toHaveCount(2);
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
      if (state === "bottom" && viewport.width === 1366) {
        const firstRow = page.getByTestId("jrn-lines").locator("tbody tr").first();
        const memo = (await firstRow.locator(".jrn-col-desc input").boundingBox())!;
        expect(memo.width, "the line memo keeps its usable minimum").toBeGreaterThanOrEqual(144);
        const totals = page.getByTestId("jrn-metrics");
        await totals.evaluate((element) => element.scrollIntoView({ block: "center" }));
        await expect(totals).toBeInViewport({ ratio: 1 });
        const afterScroll = await measure(page);
        const box = (await totals.boundingBox())!;
        expect(box.y + box.height).toBeLessThanOrEqual(afterScroll.actionsBar!.y + 1);
      }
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
