import { expect, test, type Page } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { API, MockApi, PASSWORD } from "./mockApi";

/**
 * UI remediation slice 7 (follow-ups of slices 5 and 6) in en and ar. Real production bundle and mock API; Chromium emulation only.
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

for (const lang of ["en", "ar"] as const) {
  test(`Tabs: every activated tab ends clear of the edge fade, only the tablist scrolls (${lang}, wide fonts)`, async ({ page }) => {
    await page.setViewportSize({ width: 1000, height: 700 });
    const api = new MockApi("web");
    api.extraPermissions = ["company.ledgerreports.view"];
    await enter(page, lang, api, true, "#/accounting/reports");
    await expect(page.getByRole("tab").first()).toBeVisible();
    await page.evaluate(() => {
      const strip = document.querySelector(".tabs-strip") as HTMLElement, list = strip.querySelector(".tabs") as HTMLElement;
      list.style.maxWidth = "240px"; strip.style.maxWidth = "240px";
      for (let i = 0; i < 5; i++) { const c = list.querySelector("[role=tab]")!.cloneNode(true) as HTMLElement; c.removeAttribute("id"); c.setAttribute("data-tab", `extra${i}`); c.setAttribute("aria-controls", ""); c.textContent = `Extra tab ${i}`; list.prepend(c); }
    });
    // The clones sit BEFORE the two real tabs (only for the overflow geometry), so each real tab starts off-screen; its activation (a dispatched click: no Playwright scrolling) must bring it clear of the fade.
    const check = async (label: string) => {
      const g = await page.evaluate(() => {
        const strip = document.querySelector(".tabs-strip") as HTMLElement, list = strip.querySelector(".tabs") as HTMLElement;
        const a = list.querySelector("[role=tab][aria-selected=true]:not([data-tab^=extra])") as HTMLElement;
        const l = list.getBoundingClientRect(), r = a.getBoundingClientRect();
        const pad = 1.75 * parseFloat(getComputedStyle(document.documentElement).fontSize);
        return { leftClear: r.left - l.left, rightClear: l.right - r.right, pad, moreStart: strip.hasAttribute("data-more-start"), moreEnd: strip.hasAttribute("data-more-end"), left: r.left >= l.left - 1, right: r.right <= l.right + 1, winY: window.scrollY, winX: window.scrollX };
      });
      expect(g.left && g.right, `${label}: fully visible`).toBe(true);
      // physical sides: the fade is on the side that has more tabs; in RTL the start side is the physical right
      const startLeft = lang === "en";
      const fadeLeft = startLeft ? g.moreStart : g.moreEnd, fadeRight = startLeft ? g.moreEnd : g.moreStart;
      if (fadeLeft) expect(g.leftClear, `${label}: clear of the left fade`).toBeGreaterThanOrEqual(g.pad - 1);
      if (fadeRight) expect(g.rightClear, `${label}: clear of the right fade`).toBeGreaterThanOrEqual(g.pad - 1);
      expect(g.winY).toBe(0);
      expect(g.winX).toBe(0);
    };
    const real = page.locator("[role=tab]:not([data-tab^=extra])");
    expect(await real.count()).toBe(2);
    for (const order of [1, 0, 1]) { await real.nth(order).dispatchEvent("click"); await page.waitForTimeout(80); await check(`real tab ${order}`); }
  });

  test(`busy Retry: muted colours, full-strength focus ring (${lang})`, async ({ page }) => {
    await page.setViewportSize({ width: 1366, height: 768 });
    const api = new MockApi("web");
    await enter(page, lang, api, false, "#/company/branches");
    await page.route(`${API}/api/v1/company/accounts`, (route) => route.fulfill({ status: 500, contentType: "application/json", headers: { "access-control-allow-origin": "http://127.0.0.1:4173", "access-control-allow-credentials": "true" }, body: JSON.stringify({ error: "internal_error" }) }));
    await page.evaluate(() => { window.location.hash = "#/company/accounts"; });
    const retry = page.getByTestId("error-retry");
    await expect(retry).toBeVisible();
    const normal = await retry.evaluate((b) => { const s = getComputedStyle(b); return { bg: s.backgroundColor, color: s.color }; });
    await page.unroute(`${API}/api/v1/company/accounts`);
    let release!: () => void;
    const gate = new Promise<void>((r) => { release = r; });
    await page.route(`${API}/api/v1/company/accounts`, async (route) => { await gate; await route.fallback(); });
    await page.keyboard.press("Tab");           // keyboard focus so :focus-visible applies
    await retry.focus();
    await retry.press("Enter");
    await expect(retry).toHaveAttribute("aria-busy", "true");
    await page.waitForTimeout(400);             // the colour transition (150ms) has finished
    const busy = await retry.evaluate((b) => { const s = getComputedStyle(b); return { bg: s.backgroundColor, color: s.color, opacity: s.opacity, outlineStyle: s.outlineStyle, outlineWidth: s.outlineWidth, outlineColor: s.outlineColor, focused: document.activeElement === b }; });
    expect(busy.opacity).toBe("1");
    expect(busy.focused).toBe(true);
    expect(busy.bg).not.toBe(normal.bg);
    expect(busy.color).not.toBe(normal.color);
    expect(busy.outlineStyle).not.toBe("none");
    expect(parseFloat(busy.outlineWidth)).toBeGreaterThan(0);
    expect(busy.outlineColor).not.toMatch(/rgba\(.*,\s*0(\.\d+)?\)$/);   // not transparent
    release();
  });

  for (const width of [320, 360, 390]) {
    test(`phone report tables: only the name cell is widened; other text cells keep the base wrapping (${lang} ${width}px, wide fonts)`, async ({ page }) => {
      await page.setViewportSize({ width, height: 800 });
      const api = new MockApi("web");
      api.extraPermissions = ["company.ledgerreports.view"];
      api.trialBalanceRows = TB_ROWS;
      await enter(page, lang, api, true, "#/accounting/reports");
      await page.getByTestId("rep-form").getByRole("button", { name: catalog[lang]["rep.show"]! }).click();
      await expect(page.getByTestId("rep-tb-1101")).toBeVisible();
      const m = await page.getByTestId("rep-tb-table").evaluate((table) => {
        const name = table.querySelector("tbody td.report-name") as HTMLElement;
        const other = document.createElement("td"); other.textContent = "x".repeat(60); table.querySelector("tbody tr")!.appendChild(other); // an unclassed text cell, like a GL description or reference
        const ns = getComputedStyle(name), os = getComputedStyle(other);
        return { nameMin: ns.minInlineSize, nameWrap: ns.overflowWrap, otherMin: os.minInlineSize, otherWrap: os.overflowWrap, page: document.documentElement.scrollWidth - document.documentElement.clientWidth };
      });
      expect(m.nameMin).toBe("112px");
      expect(m.nameWrap).toBe("break-word");
      expect(m.otherMin).toBe("0px");   // the computed value of min-inline-size: auto
      expect(m.otherWrap).toBe("anywhere");
      expect(m.page).toBeLessThanOrEqual(0);
    });
  }
}
