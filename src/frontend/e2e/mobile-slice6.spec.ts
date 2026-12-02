import { expect, test, type Page } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { API, MockApi, PASSWORD } from "./mockApi";

/**
 * UI remediation slice 6 (F-014, F-016, F-018, F-036, F-037) in en and ar. Real production bundle and mock API; Chromium emulation only.
 * Wide fonts (DejaVu Sans + 0.04em letter-spacing) stand in for the wider fonts of the CI runner.
 */
type Lang = "en" | "ar";
const WIDE = "* { font-family: 'DejaVu Sans' !important; letter-spacing: 0.04em !important; }";
const TB_ROWS = [
  { accountId: "a1", code: "1", nameAr: "الأصول", nameEn: "Assets", parentId: null, level: 0, isGroup: true, opening: "0.000", debit: "1500.000", credit: "300.000", closing: "1200.000", comparative: null, change: null },
  { accountId: "a2", code: "1101", nameAr: "الصندوق", nameEn: "Cash", parentId: "a1", level: 1, isGroup: false, opening: "0.000", debit: "1500.000", credit: "300.000", closing: "1200.000", comparative: null, change: null },
];
async function enter(page: Page, lang: Lang, api: MockApi, wide: boolean, hash: string) {
  const L = (k: string) => catalog[lang][k]!;
  await api.install(page);
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  if (lang === "en") await page.locator(".auth-lang button").click();
  if (wide) await page.addStyleTag({ content: WIDE });
  await page.getByLabel(L("login.user")).fill("amal");
  await page.getByLabel(L("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: L("login.submit") }).click();
  await page.getByRole("button", { name: lang === "en" ? "Amal Co" : "شركة الأمل" }).click();
  await page.evaluate((h) => { window.location.hash = h; }, hash);
}
/** Geometry of the open filter body: one row count, widest field, and whether every field sits inside the card. */
const filterGeometry = (page: Page) => page.locator(".report-filters-body").first().evaluate((body) => {
  const card = body.closest(".card") as HTMLElement;
  const c = card.getBoundingClientRect();
  const fields = Array.from(body.children) as HTMLElement[];
  const rects = fields.map((f) => f.getBoundingClientRect());
  return {
    count: fields.length,
    rows: new Set(rects.map((r) => Math.round(r.top))).size,
    widest: Math.max(...rects.map((r) => r.width)),
    outside: Math.max(...rects.map((r) => Math.max(c.left - r.left, r.right - c.right))),
    page: document.documentElement.scrollWidth - document.documentElement.clientWidth,
    bodyDisplay: getComputedStyle(body).display,
  };
});

for (const lang of ["en", "ar"] as const) {
  for (const size of [{ width: 1366, height: 768 }, { width: 1920, height: 1080 }]) for (const hash of ["#/company/accounts", "#/accounting/journal", "#/accounting/reports"]) {
    test(`filters are one grid at ${size.width}: ${hash} (${lang})`, async ({ page }) => {
      await page.setViewportSize(size);
      const api = new MockApi("web");
      api.extraPermissions = ["company.ledgerreports.view"];
      if (hash.endsWith("reports")) api.trialBalanceRows = TB_ROWS;
      await enter(page, lang, api, false, hash);
      await expect(page.getByTestId("report-filters-toggle").first()).toBeVisible();
      const g = await filterGeometry(page);
      expect(g.bodyDisplay).toBe("grid");
      expect(g.widest, "no field is stretched across the card").toBeLessThanOrEqual(420);
      expect(g.outside).toBeLessThanOrEqual(1);
      expect(g.page).toBeLessThanOrEqual(0);
      if (g.count >= 3) expect(g.rows, "three or more fields share a row").toBeLessThan(g.count);
    });
  }

  for (const width of [320, 360, 390]) {
    test(`filters on a phone: one column inside the card, no page scroll (${lang} ${width}px, wide fonts)`, async ({ page }) => {
      await page.setViewportSize({ width, height: 800 });
      const api = new MockApi("web");
      api.extraPermissions = ["company.ledgerreports.view"];
      await enter(page, lang, api, true, "#/accounting/journal");
      await expect(page.getByTestId("report-filters-toggle")).toBeVisible();
      const g = await filterGeometry(page);
      expect(g.rows).toBe(g.count);       // each field on its own row
      expect(g.outside).toBeLessThanOrEqual(1);
      expect(g.page).toBeLessThanOrEqual(0);
    });

    test(`trial balance names keep a readable width and never break mid-word (${lang} ${width}px, wide fonts; F-037)`, async ({ page }) => {
      await page.setViewportSize({ width, height: 800 });
      const api = new MockApi("web");
      api.extraPermissions = ["company.ledgerreports.view"];
      api.trialBalanceRows = TB_ROWS;
      await enter(page, lang, api, true, "#/accounting/reports");
      await page.getByTestId("rep-form").getByRole("button", { name: catalog[lang]["rep.show"]! }).click();
      await expect(page.getByTestId("rep-tb-1101")).toBeVisible();
      const m = await page.getByTestId("rep-tb-table").evaluate((table) => {
        const cell = table.querySelector('tbody td.report-name') as HTMLElement;
        const r = document.createRange(); r.selectNodeContents(cell);
        return { width: cell.getBoundingClientRect().width, lines: new Set(Array.from(r.getClientRects()).map((x) => Math.round(x.top))).size, page: document.documentElement.scrollWidth - document.documentElement.clientWidth };
      });
      expect(m.width).toBeGreaterThanOrEqual(110);   // 7rem
      expect(m.lines).toBe(1);
      expect(m.page).toBeLessThanOrEqual(0);
    });
  }

  test(`the row action is the same button in the chart of accounts and the journal list (${lang})`, async ({ page }) => {
    await page.setViewportSize({ width: 1366, height: 768 });
    const api = new MockApi("web");
    api.seedJournalEntry();
    await enter(page, lang, api, false, "#/company/accounts");
    await page.getByTestId("report-filters-toggle").waitFor();
    const chart = await page.locator("tbody .row-action").first().evaluate((b) => { const s = getComputedStyle(b); return { cls: b.className, h: Math.round(b.getBoundingClientRect().height), bg: s.backgroundColor, border: s.borderTopColor, color: s.color }; });
    await page.evaluate(() => { window.location.hash = "#/accounting/journal"; });
    await expect(page.getByTestId("jrn-table")).toBeVisible();
    const journal = await page.locator("tbody .row-action").first().evaluate((b) => { const s = getComputedStyle(b); return { cls: b.className, h: Math.round(b.getBoundingClientRect().height), bg: s.backgroundColor, border: s.borderTopColor, color: s.color }; });
    expect(journal).toEqual(chart);
    expect(journal.cls).toBe("row-action");
  });

  test(`loading keeps the page header above a spinner; the busy Retry looks unavailable (${lang})`, async ({ page }) => {
    await page.setViewportSize({ width: 1366, height: 768 });
    const api = new MockApi("web");
    let release!: () => void;
    const gate = new Promise<void>((r) => { release = r; });
    await enter(page, lang, api, false, "#/company/branches");
    await page.route(`${API}/api/v1/company/accounts`, async (route) => { await gate; await route.fulfill({ status: 500, contentType: "application/json", headers: { "access-control-allow-origin": "http://127.0.0.1:4173", "access-control-allow-credentials": "true" }, body: JSON.stringify({ error: "internal_error" }) }); });
    await page.evaluate(() => { window.location.hash = "#/company/accounts"; });
    await expect(page.getByRole("heading", { level: 1, name: catalog[lang]["accounts.title"]! })).toBeVisible();
    await expect(page.locator(".loading .loading-spinner")).toBeVisible();
    release();
    const retry = page.getByTestId("error-retry");
    await expect(retry).toBeVisible();
    await page.unroute(`${API}/api/v1/company/accounts`);
    let release2!: () => void;
    const gate2 = new Promise<void>((r) => { release2 = r; });
    await page.route(`${API}/api/v1/company/accounts`, async (route) => { await gate2; await route.fallback(); });
    await expect(retry).toHaveCSS("opacity", "1");
    await retry.click();
    await expect(retry).toHaveAttribute("aria-busy", "true");
    await expect(retry).toHaveCSS("opacity", "1");     // slice 7: muted colours, not opacity (the focus ring stays at full strength)
    await page.waitForTimeout(400);                                                                   // the colour transition (150ms) has finished (slice 7: the busy look is a colour change, not opacity)
    const before = await retry.evaluate((b) => getComputedStyle(b).backgroundColor);
    await page.mouse.move(0, 0);
    await retry.hover();
    await page.waitForTimeout(400);
    expect(await retry.evaluate((b) => getComputedStyle(b).backgroundColor)).toBe(before);      // no hover highlight while busy
    release2();
  });
}
