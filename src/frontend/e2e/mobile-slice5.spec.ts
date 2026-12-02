import { expect, test, type Page } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "./mockApi";

/**
 * UI remediation slice 5 (F-010, F-011, F-032): journal list columns, journal line grid reachability, and the shared Tabs strip, in en and ar.
 * Real production bundle and mock API; Chromium emulation only. Wide fonts (DejaVu Sans + 0.04em letter-spacing) stand in for the wider fonts of the CI runner.
 */
type Lang = "en" | "ar";
async function enter(page: Page, lang: Lang, api: MockApi, wide: boolean, hash: string) {
  const L = (k: string) => catalog[lang][k]!;
  await api.install(page);
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  if (lang === "en") await page.locator(".auth-lang button").click();
  if (wide) await page.addStyleTag({ content: "* { font-family: 'DejaVu Sans' !important; letter-spacing: 0.04em !important; }" });
  await page.getByLabel(L("login.user")).fill("amal");
  await page.getByLabel(L("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: L("login.submit") }).click();
  await page.getByRole("button", { name: lang === "en" ? "Amal Co" : "شركة الأمل" }).click();
  await page.evaluate((h) => { window.location.hash = h; }, hash);
}

for (const lang of ["en", "ar"] as const) {
  test(`journal line grid at 1366: every column header is inside the card without scrolling (${lang})`, async ({ page }) => {
    await page.setViewportSize({ width: 1366, height: 768 });
    const api = new MockApi("web");
    await enter(page, lang, api, false, "#/accounting/journal");
    await page.getByRole("button", { name: catalog[lang]["jrn.new"]! }).click();
    const grid = page.getByTestId("jrn-lines");
    await expect(grid).toBeVisible();
    const m = await grid.evaluate((table) => {
      const wrap = table.closest(".table-wrap") as HTMLElement;
      const w = wrap.getBoundingClientRect();
      const heads = Array.from(table.querySelectorAll("thead th")) as HTMLElement[];
      return { clipped: wrap.scrollWidth - wrap.clientWidth, outside: heads.map((h) => { const r = h.getBoundingClientRect(); return Math.max(w.left - r.left, r.right - w.right); }), count: heads.length };
    });
    expect(m.count).toBe(8);
    expect(m.clipped).toBeLessThanOrEqual(1);
    for (const o of m.outside) expect(o).toBeLessThanOrEqual(1);
  });

  for (const width of [320, 360, 390]) {
    test(`journal on a phone: the last grid column is reachable and the list stays readable (${lang} ${width}px, wide fonts)`, async ({ page }) => {
      await page.setViewportSize({ width, height: 800 });
      const api = new MockApi("web");
      api.seedJournalEntry();
      await enter(page, lang, api, true, "#/accounting/journal");
      await expect(page.getByTestId("jrn-table")).toBeVisible();
      const list = await page.getByTestId("jrn-table").evaluate((table) => {
        const row = table.querySelector("tbody tr") as HTMLElement;
        const type = row.querySelector(".jrn-col-type") as HTMLElement;
        const chip = row.querySelector(".chip") as HTMLElement;
        const a = type.getBoundingClientRect(), b = chip.getBoundingClientRect();
        const lines = (el: HTMLElement) => new Set(Array.from((() => { const r = document.createRange(); r.selectNodeContents(el); return r.getClientRects(); })()).map((x) => Math.round(x.top))).size;
        return { gap: Math.max(b.left - a.right, a.left - b.right), chipLines: lines(chip), typeLines: lines(type), page: document.documentElement.scrollWidth - document.documentElement.clientWidth };
      });
      expect(list.page).toBeLessThanOrEqual(0);
      expect(list.gap).toBeGreaterThanOrEqual(4); // type and status never touch
      expect(list.chipLines).toBe(1);
      expect(list.typeLines).toBe(1);
      await page.getByRole("button", { name: catalog[lang]["jrn.new"]! }).click();
      const grid = page.getByTestId("jrn-lines");
      await expect(grid).toBeVisible();
      const m = await grid.evaluate(async (table) => {
        const wrap = table.closest(".table-wrap") as HTMLElement;
        const heads = Array.from(table.querySelectorAll("thead th")) as HTMLElement[];
        const last = heads[heads.length - 1]!;
        wrap.scrollLeft = wrap.dir === "rtl" || getComputedStyle(wrap).direction === "rtl" ? -wrap.scrollWidth : wrap.scrollWidth; // the far inline-end
        await new Promise((r) => requestAnimationFrame(() => r(null)));
        const w = wrap.getBoundingClientRect(), r = last.getBoundingClientRect();
        return { scrollable: wrap.scrollWidth > wrap.clientWidth, inside: Math.max(w.left - r.left, r.right - w.right), page: document.documentElement.scrollWidth - document.documentElement.clientWidth };
      });
      expect(m.scrollable).toBe(true); // a phone scrolls the grid inside its card, never the page
      expect(m.inside).toBeLessThanOrEqual(1);
      expect(m.page).toBeLessThanOrEqual(0);
    });

    test(`shared Tabs on a phone: every tab is on screen, none is hidden behind a scroll (${lang} ${width}px, wide fonts)`, async ({ page }) => {
      await page.setViewportSize({ width, height: 800 });
      const api = new MockApi("web");
      api.extraPermissions = ["company.ledgerreports.view"];
      await enter(page, lang, api, true, "#/accounting/reports");
      const tabs = page.getByRole("tab");
      await expect(tabs.first()).toBeVisible();
      const m = await page.evaluate(() => {
        const vw = document.documentElement.clientWidth;
        const list = document.querySelector("[role=tablist]") as HTMLElement;
        for (let i = 0; i < 5; i++) list.appendChild(list.querySelector("[role=tab]")!.cloneNode(true)); // more tabs than any screen has: they must wrap, not hide
        const items = Array.from(list.querySelectorAll("[role=tab]")) as HTMLElement[];
        return { n: items.length, outside: items.map((t) => { const r = t.getBoundingClientRect(); return Math.max(-r.left, r.right - vw); }), scroll: list.scrollWidth - list.clientWidth, page: document.documentElement.scrollWidth - vw };
      });
      expect(m.n).toBeGreaterThanOrEqual(7);
      for (const o of m.outside) expect(o).toBeLessThanOrEqual(1);
      expect(m.scroll).toBeLessThanOrEqual(1);
      expect(m.page).toBeLessThanOrEqual(0);
    });
  }
}

for (const lang of ["en", "ar"] as const) {
  test(`Tabs: opening a screen with tabs in a short window never scrolls the page, and the overflow cue is a mask, not a painted colour (${lang})`, async ({ page }) => {
    await page.setViewportSize({ width: 1366, height: 120 });
    const api = new MockApi("web");
    api.extraPermissions = ["company.ledgerreports.view"];
    await page.addInitScript(() => { (window as unknown as { __siv: number }).__siv = 0; const orig = Element.prototype.scrollIntoView; Element.prototype.scrollIntoView = function (...a) { (window as unknown as { __siv: number }).__siv += 1; return orig.apply(this, a as []); }; });
    await enter(page, lang, api, false, "#/accounting/reports");
    await expect(page.getByRole("tab").first()).toBeVisible();
    await page.waitForTimeout(300);
    // the tab strip never uses scrollIntoView (it scrolls the page in a short window); other page-level scrolling (heading focus) is not this component's
    expect(await page.evaluate(() => (window as unknown as { __siv: number }).__siv)).toBe(0);
    await page.setViewportSize({ width: 1000, height: 700 });
    const m = await page.evaluate(() => {
      const strip = document.querySelector(".tabs-strip") as HTMLElement, list = strip.querySelector(".tabs") as HTMLElement;
      list.style.maxWidth = "150px"; strip.style.maxWidth = "150px";
      for (let i = 0; i < 4; i++) list.appendChild(list.querySelector("[role=tab]")!.cloneNode(true));
      list.dispatchEvent(new Event("scroll"));
      return new Promise<{ mask: string; before: string; after: string; end: boolean }>((resolve) => requestAnimationFrame(() => requestAnimationFrame(() => resolve({
        mask: getComputedStyle(list).maskImage, before: getComputedStyle(strip, "::before").content, after: getComputedStyle(strip, "::after").content, end: strip.hasAttribute("data-more-end") }))));
    });
    expect(m.mask).toContain("linear-gradient");
    expect(m.before).toBe("none");
    expect(m.after).toBe("none");
    expect(m.end).toBe(true);
  });
}
