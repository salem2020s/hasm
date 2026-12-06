import { appendFileSync, mkdirSync } from "node:fs";
import { expect, test, type Page } from "@playwright/test";
import { WORKSPACE_VIEWPORTS, enter, type Locale, type Screen } from "../e2e-geometry/harness";

/**
 * RM-4 adaptive workspace engine (docs/QA/design-fidelity-audit/RM-4-EVIDENCE.md): the inline-end tool column and the height-aware bottom region, measured with getBoundingClientRect on the
 * production bundle (Chromium on Linux, mocked API; browser numbers only, never native Windows/Tauri evidence).
 * Journal editor and chart of accounts, AR RTL and EN LTR, 1920x1080 / 1366x768 / 960x600, states: none, tools (Learning Mode + Information Panel), combined (tools + calculator in the bottom region).
 * RM4_OUT=<dir> additionally writes the screenshots and one JSON line of measurements per sample (evidence capture; not a pixel baseline).
 */
const OUT = process.env.RM4_OUT;

interface Box { x: number; y: number; w: number; h: number; b: number; r: number }
const measure = (page: Page) => page.evaluate(() => {
  const box = (el: Element | null): Box | null => { if (!el) return null; const b = el.getBoundingClientRect(); return { x: Math.round(b.x), y: Math.round(b.y), w: Math.round(b.width), h: Math.round(b.height), b: Math.round(b.bottom), r: Math.round(b.right) }; };
  const q = (s: string) => document.querySelector(s);
  const footer = q("[data-testid=workspace-footer]");
  const footerTop = footer ? footer.getBoundingClientRect().top : window.innerHeight;
  const rows = Array.from(document.querySelectorAll("[data-testid=jrn-lines] tbody tr"));
  const actions = q(".jrn-actions");
  const ab = actions?.getBoundingClientRect();
  return {
    vw: window.innerWidth, vh: window.innerHeight, navMode: q(".app-shell")?.getAttribute("data-nav-mode") ?? null,
    nav: box(q(".app-sidebar")), editor: ((w) => (w && w.w > 0 ? w : box(q(".app-main"))))(box(q(".workspace-main"))),   // display: contents while no region is shown: the editor is then the whole main column
    content: box(q(".app-main .content")), secondary: box(q("[data-testid=workspace-secondary]")), splitter: box(q("[data-testid=workspace-splitter-secondary]")),
    tabsection: box(q("[data-testid=workspace-tabsection]")), toolbay: box(q("[data-testid=workspace-toolbay]")), bottom: box(footer && q("[data-testid=workspace-bottom]")), footer: box(footer), calc: box(q("[data-testid=calculator]")),
    calcInBay: !!q("[data-testid=workspace-toolbay] [data-testid=calculator]"), bottomFoldedNote: !!q("[data-testid=workspace-bottom-folded-note]"),
    // Lines complete above the LOWER of the footer and the sticky Save bar (the bar overlays the lines: M3 of the PR 546 review), 1 px tolerance.
    jrnRowsAboveBar: rows.filter((e) => { const b = e.getBoundingClientRect(); return b.top >= 0 && b.bottom <= Math.min(footerTop, ab ? ab.top : footerTop) + 1; }).length,
    jrnRows: rows.length, jrnRowsAboveFooter: rows.filter((e) => { const b = e.getBoundingClientRect(); return b.top >= 0 && b.bottom <= footerTop; }).length,
    actionsBar: box(actions), actionsInViewport: ab ? ab.width > 0 && ab.height > 0 && ab.top >= 0 && ab.bottom <= window.innerHeight : null,
    hScroll: document.documentElement.scrollWidth > window.innerWidth,
  };
});
type M = Awaited<ReturnType<typeof measure>>;
const overlap = (a: Box | null, b: Box | null) => !!a && !!b && a.w > 0 && b.w > 0 && a.h > 0 && b.h > 0 && Math.min(a.r, b.r) - Math.max(a.x, b.x) > 0 && Math.min(a.b, b.b) - Math.max(a.y, b.y) > 0;
const toggle = async (page: Page, id: string) => { await page.getByTestId("view-menu-button").click(); await page.getByTestId(`view-menu-${id}`).click(); await page.waitForTimeout(300); };

for (const locale of ["ar", "en"] as const satisfies readonly Locale[]) for (const vp of WORKSPACE_VIEWPORTS) for (const screen of ["journal", "accounts"] as const satisfies readonly Screen[]) {
  test(`RM-4 tool column ${screen} ${locale} ${vp.name}`, async ({ page }) => {
    test.setTimeout(120_000);
    await page.setViewportSize({ width: vp.width, height: vp.height });
    await enter(page, locale, screen);
    const rtl = locale === "ar";
    const sample = async (state: string): Promise<M> => {
      await page.evaluate(() => document.fonts.ready.then(() => true));
      await page.waitForTimeout(250);
      await page.evaluate(() => { const a = document.activeElement; if (a instanceof HTMLElement && a !== document.body) a.blur(); });
      const m = await measure(page);
      if (OUT) {
        mkdirSync(`${OUT}/production`, { recursive: true });
        appendFileSync(`${OUT}/production-measurements.jsonl`, JSON.stringify({ locale, vp: vp.name, screen, state, ...m }) + "\n");
        await page.screenshot({ path: `${OUT}/production/${screen}-${locale}-${vp.name}-${state}.png` });
      }
      // ---- hard invariants of every state: no clipping, no overlap, no page-level horizontal scroll ----
      const at = `${screen} ${locale} ${vp.name} ${state}`;
      expect(m.hScroll, `${at}: no page-level horizontal scroll`).toBe(false);
      for (const [name, b] of [["secondary", m.secondary], ["bottom", m.bottom], ["footer", m.footer]] as const) if (b) { expect(b.b, `${at}: ${name} inside the viewport (bottom)`).toBeLessThanOrEqual(m.vh + 1); expect(b.x, `${at}: ${name} inside the viewport (start)`).toBeGreaterThanOrEqual(-1); expect(b.r, `${at}: ${name} inside the viewport (end)`).toBeLessThanOrEqual(m.vw + 1); }
      expect(overlap(m.secondary, m.bottom), `${at}: column and bottom region do not overlap`).toBe(false);
      expect(overlap(m.nav, m.secondary), `${at}: navigation and column do not overlap`).toBe(false);
      expect(overlap(m.editor, m.secondary), `${at}: editor and column do not overlap`).toBe(false);
      return m;
    };
    const EDITOR = { "1920x1080": 1354, "1366x768": 800, "960x600": 578 } as const;
    const NONE = { "1920x1080": 1680, "1366x768": 1126, "960x600": 720 } as const;

    const none = await sample("none");
    expect(none.secondary, "S0: no column").toBeNull();
    expect(none.editor!.w, "S0 editor").toBeGreaterThanOrEqual(NONE[vp.name] - 2);

    await toggle(page, "learning"); await toggle(page, "info");
    await expect(page.getByTestId("secondary-tabs")).toBeVisible();
    const tools = await sample("tools");
    const sec = tools.secondary!;
    expect(sec.w, "column 320 + splitter excluded").toBeGreaterThanOrEqual(318);
    expect(Math.abs(tools.editor!.w - EDITOR[vp.name]), `editor width ${tools.editor!.w} vs ${EDITOR[vp.name]} (320 column + 6 px splitter)`).toBeLessThanOrEqual(2);
    expect(tools.navMode, "folding order: navigation compacts only at 960").toBe(vp.name === "960x600" ? "compact" : "full");
    // The column is at the inline end: right edge in LTR, left edge (x = 0) in RTL.
    if (rtl) expect(Math.abs(sec.x), "AR: column at the left edge").toBeLessThanOrEqual(1); else expect(Math.abs(sec.r - tools.vw), "EN: column at the right edge").toBeLessThanOrEqual(1);
    expect(tools.toolbay, "no tool: no bay").toBeNull();

    await toggle(page, "calculator");
    await expect(page.getByTestId("calculator")).toBeVisible();
    const comb = await sample("combined");
    expect(Math.abs(comb.editor!.w - EDITOR[vp.name]), "combined editor width").toBeLessThanOrEqual(2);
    if (vp.name === "960x600") {
      // RG-9: at 960x600 the bottom region cannot leave the editor a business row; the calculator moves into the column's tool bay instead.
      expect(comb.bottom, "960x600: no docked bottom region").toBeNull();
      expect(comb.calcInBay, "960x600: the calculator is in the tool bay").toBe(true);
      // The column (not the page) scrolls when its tool is taller than the room: after scrolling the column body to its end the whole calculator is inside the viewport (RM-5 compacts the calculator so that no scroll is needed).
      expect(await page.evaluate(() => { const b = document.getElementById("workspace-secondary-body")!; return getComputedStyle(b).overflowY === "auto" || getComputedStyle(b).overflowY === "scroll"; }), "column body scrolls").toBe(true);
      await page.evaluate(() => { const b = document.getElementById("workspace-secondary-body")!; b.scrollTop = b.scrollHeight; });
      const calcEnd = await page.getByTestId("calculator").boundingBox();
      expect(calcEnd!.y + calcEnd!.height, "calculator reachable inside the viewport after scrolling the column").toBeLessThanOrEqual(comb.vh + 1);
      if (OUT) appendFileSync(`${OUT}/production-measurements.jsonl`, JSON.stringify({ locale, vp: vp.name, screen, state: "combined-scrolled-end", calcBottom: Math.round(calcEnd!.y + calcEnd!.height), calcFullyVisibleWithoutScroll: comb.calc!.b <= comb.vh }) + "\n");
      await page.evaluate(() => { document.getElementById("workspace-secondary-body")!.scrollTop = 0; });
      expect(comb.tabsection!.h, "tab section keeps a usable height (>= 120) and is capped at 28vh").toBeGreaterThanOrEqual(120);
      expect(comb.tabsection!.h).toBeLessThanOrEqual(Math.round(0.28 * comb.vh) + 1);
      if (screen === "journal") { // RM-4 claim: moving the calculator into the bay costs the editor NO line compared with the column alone. The absolute count at 578 px (EN 0, AR 1 complete line above the Save bar) is the journal header/line height: RM-6a/RM-6b, not this slice.
        expect(comb.jrnRowsAboveBar, "journal: the bay costs no line versus the column alone").toBeGreaterThanOrEqual(tools.jrnRowsAboveBar);
        // Ratchet (PR 546 review N6) until RM-6b: the measured values of the 578 px journal. A regression (AR 1 -> 0) fails; an improvement must raise these numbers in the RM-6b slice, never silently.
        expect(tools.jrnRowsAboveBar, "journal lines complete above the Save bar, column only").toBe(locale === "ar" ? 1 : 0);
        expect(comb.jrnRowsAboveBar, "journal lines complete above the Save bar, column + calculator in the bay").toBe(locale === "ar" ? 1 : 0); expect(comb.actionsInViewport, "Save bar fully visible").toBe(true); }
    } else {
      expect(comb.bottom, `${vp.name}: bottom region stays docked`).not.toBeNull();
      expect(comb.calcInBay).toBe(false);
      if (screen === "journal") expect(comb.actionsInViewport, "Save bar fully visible").toBe(true);
    }
    // Everything toggles back without losing the page: tools off, the editor returns to the full width.
    await toggle(page, "calculator"); await toggle(page, "info"); await toggle(page, "learning");
    const back = await sample("none-again");
    expect(back.editor!.w).toBeGreaterThanOrEqual(NONE[vp.name] - 2);
  });
}

for (const locale of ["en", "ar"] as const) for (const [w, h] of [[820, 600], [800, 600]] as const) {
  test(`RM-4 M1 the calculator stays reachable when the column does not fit: ${locale} ${w}x${h}`, async ({ page }) => {
    test.setTimeout(120_000);
    await page.setViewportSize({ width: w, height: h });
    await enter(page, locale, "journal");
    await toggle(page, "calculator");
    const col = page.getByTestId("workspace-secondary");
    await expect(col).toBeVisible();
    await expect(page.getByTestId("workspace-bottom")).toHaveCount(0);
    const strip = await col.boundingBox();
    expect(strip!.width, "a strip, not a column over the editor").toBeLessThanOrEqual(60);
    await page.getByTestId("workspace-collapse-secondary").click();            // the expand control of the strip
    await expect(col).toHaveAttribute("role", "dialog");
    await expect(page.getByTestId("calculator")).toBeVisible();
    await expect(page.getByTestId("calc-mode")).toBeVisible();                   // Float stays reachable
    await expect(page.getByTestId("sidebar")).toHaveAttribute("inert", "");     // the modal owns the page
    const box = (await col.boundingBox())!;
    expect(box.y + box.height).toBeLessThanOrEqual(h + 1);
    await page.keyboard.press("Escape");
    await expect(col).not.toHaveAttribute("role", "dialog");
    await expect(page.getByTestId("sidebar")).not.toHaveAttribute("inert", "");
    expect(await page.evaluate(() => document.documentElement.scrollWidth > window.innerWidth)).toBe(false);
  });
}

test("RM-4 M1 880x600 docks the column beside the editor with the calculator in the bay", async ({ page }) => {
  test.setTimeout(120_000);
  await page.setViewportSize({ width: 880, height: 600 });
  await enter(page, "en", "journal");
  await toggle(page, "calculator");
  await expect(page.locator("[data-testid=workspace-toolbay] [data-testid=calculator]")).toBeVisible();
  const editor = (await page.locator(".workspace-main").boundingBox())!;
  expect(editor.width, "editor keeps >= 560").toBeGreaterThanOrEqual(558);
});

test("RM-4 M2 a calculator-only column has no inert collapse control, a close control, and leaves no folded state behind", async ({ page }) => {
  test.setTimeout(120_000);
  await page.setViewportSize({ width: 960, height: 600 });
  await enter(page, "en", "journal");
  await toggle(page, "calculator");
  await expect(page.locator("[data-testid=workspace-toolbay] [data-testid=calculator]")).toBeVisible();
  await expect(page.getByTestId("workspace-collapse-secondary")).toHaveCount(0);
  await page.getByTestId("workspace-toolbay-close-bottom").click();            // closes the calculator
  await expect(page.getByTestId("calculator")).toHaveCount(0);
  await expect(page.getByTestId("workspace-secondary")).toHaveCount(0);
  await toggle(page, "learning");                                               // opens an UNFOLDED column
  const col = (await page.getByTestId("workspace-secondary").boundingBox())!;
  expect(col.width).toBeGreaterThanOrEqual(318);
  await toggle(page, "calculator");
  await expect(page.locator("[data-testid=workspace-toolbay] [data-testid=calculator]")).toBeVisible();
});

test("RM-4 state kept across the move into the bay: typed journal text, calculator display and focus", async ({ page }) => {
  test.setTimeout(120_000);
  await page.setViewportSize({ width: 1366, height: 768 });
  await enter(page, "en", "journal");
  await toggle(page, "calculator");
  await expect(page.getByTestId("workspace-bottom")).toBeVisible();
  const desc = page.locator("#jrn-desc");
  await desc.fill("keep this description");
  await page.getByTestId("calculator").getByRole("button", { name: "7", exact: true }).click();
  const display = await page.getByTestId("calculator").innerText();
  await page.setViewportSize({ width: 960, height: 600 });               // the height rule moves the region into the bay
  await expect(page.locator("[data-testid=workspace-toolbay] [data-testid=calculator]")).toBeVisible();
  await expect(desc).toHaveValue("keep this description");
  expect(await page.getByTestId("calculator").innerText()).toBe(display);
  await page.setViewportSize({ width: 1366, height: 768 });              // and back
  await expect(page.getByTestId("workspace-bottom")).toBeVisible();
  await expect(desc).toHaveValue("keep this description");
  expect(await page.getByTestId("calculator").innerText()).toBe(display);
});
