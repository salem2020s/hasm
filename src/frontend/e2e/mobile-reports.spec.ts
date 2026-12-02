import { expect, test } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "./mockApi";

/**
 * Trial-balance report on phones (PR 378, D-333): account codes never break, the hierarchy indent and the code width are capped below 48rem, and the sticky first
 * (code) column stays about half of the scroll area or less, so names and amounts stay reachable. Real production bundle and mock API; Chromium emulation only.
 * Native fonts and wide fonts (DejaVu Sans + 0.04em letter-spacing, standing in for the wider fonts of the CI runner).
 */
const LONG = "ACC-REV-2026-DOMESTIC-SALES01"; // 29 characters (codes allow 30)
const row = (id: string, code: string, level: number) => ({ accountId: id, code, nameAr: "حساب", nameEn: "Account", parentId: null, level, isGroup: false, opening: "0.000", debit: "1500.000", credit: "300.000", closing: "1200.000", comparative: null, change: null });
const ROWS = [row("a0", "1", 0), row("a1", "11", 1), row("a2", "1101", 2), row("a3", "110101", 3), row("a4", "11010101", 4), row("a5", "1101010101", 5), row("a6", "110101010101", 6), row("a7", LONG, 6), row("a8", "12345678", 0)];

for (const lang of ["en", "ar"] as const) for (const width of [320, 360, 390]) for (const wide of [false, true]) {
  test(`trial balance code column on a phone: ${lang} ${width}px ${wide ? "wide fonts" : "native fonts"}`, async ({ page }) => {
    const L = (k: string) => catalog[lang][k]!;
    await page.setViewportSize({ width, height: 800 });
    const api = new MockApi("web");
    api.extraPermissions = ["company.ledgerreports.view"];
    api.trialBalanceRows = ROWS;
    await api.install(page);
    await page.goto("/");
    await page.locator("input[name=login]").waitFor();
    if (lang === "en") await page.locator(".auth-lang button").click();
    if (wide) await page.addStyleTag({ content: "* { font-family: 'DejaVu Sans' !important; letter-spacing: 0.04em !important; }" });
    await page.getByLabel(L("login.user")).fill("amal");
    await page.getByLabel(L("login.password")).fill(PASSWORD);
    await page.getByRole("button", { name: L("login.submit") }).click();
    await page.getByRole("button", { name: lang === "en" ? "Amal Co" : "شركة الأمل" }).click();
    await page.evaluate(() => { window.location.hash = "#/accounting/reports"; });
    await page.getByTestId("rep-form").getByRole("button", { name: L("rep.show") }).click();
    await expect(page.getByTestId("rep-tb-110101")).toBeVisible();
    const m = await page.getByTestId("rep-tb-table").evaluate((table) => {
      const wrap = table.closest(".table-wrap") as HTMLElement;
      const cells = Array.from(table.querySelectorAll("tbody td.report-code")) as HTMLElement[];
      const lines = (el: HTMLElement) => { const r = document.createRange(); r.selectNodeContents(el); return new Set(Array.from(r.getClientRects()).map((x) => Math.round(x.top))).size; };
      const head = table.querySelector("thead th") as HTMLElement;
      return {
        scroll: wrap.clientWidth,
        column: Math.max(head.getBoundingClientRect().width, ...cells.map((c) => c.getBoundingClientRect().width)),
        lines: cells.map((c) => lines(c.querySelector("bdi") as HTMLElement)),
        codes: cells.map((c) => (c.querySelector("bdi") as HTMLElement).textContent ?? ""),
        // fits its box: the capped inline-block never overflows its own box (scroll size) nor sticks out of its cell (bounding boxes)
        overflow: cells.map((c) => { const b = c.querySelector("bdi") as HTMLElement; return b.scrollWidth - b.clientWidth; }),
        outside: cells.map((c) => { const b = c.querySelector("bdi")!.getBoundingClientRect(), t = c.getBoundingClientRect(); return Math.max(t.left - b.left, b.right - t.right); }),
        page: document.documentElement.scrollWidth - document.documentElement.clientWidth,
      };
    });
    expect(m.page).toBeLessThanOrEqual(0);
    expect(m.column).toBeLessThanOrEqual(m.scroll * 0.6);
    for (const n of m.lines.slice(0, 4)) expect(n).toBe(1); // 1, 11, 1101, 110101 never break (the 29-character code may wrap inside the cap)
    for (const code of ["11010101", "12345678"]) expect(m.lines[m.codes.indexOf(code)], `8-digit code ${code} stays on one line`).toBe(1); // F-035: an 8-digit code (also at level 0, no indent) never wraps
    for (const o of m.overflow) expect(o).toBeLessThanOrEqual(0); // F-035: every code (the 29-character one included) fits inside its box
    for (const o of m.outside) expect(o).toBeLessThanOrEqual(1);
  });
}
