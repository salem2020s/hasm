import { appendFileSync, mkdirSync } from "node:fs";
import { expect, test, type Page } from "@playwright/test";
import { WORKSPACE_VIEWPORTS, enter, type Locale, type Screen } from "../e2e-geometry/harness";

/**
 * RM-4 adaptive workspace engine (docs/QA/design-fidelity-audit/RM-4-EVIDENCE.md): the inline-end tool column and the height-aware bottom region, measured with getBoundingClientRect on the
 * production bundle (Chromium on Linux, mocked API; browser numbers only, never native Windows/Tauri evidence).
 * Journal editor and chart of accounts, AR RTL and EN LTR, 1920x1080 / 1366x768 / 960x600, states: none, tools (Learning Mode + Information Panel), combined (tools + calculator in the side tool bay; the desktop bottom dock was removed, D-497).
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
    const EDITOR = { "1920x1080": 1412, "1366x768": 858, "960x600": 578 } as const;
    const NONE = { "1920x1080": 1738, "1366x768": 1184, "960x600": 778 } as const;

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

    await toggle(page, "calculator-side");
    await expect(page.getByTestId("calculator")).toBeVisible();
    const comb = await sample("combined");
    expect(Math.abs(comb.editor!.w - EDITOR[vp.name]), "combined editor width").toBeLessThanOrEqual(2);
    if (vp.name === "960x600") {
      expect(comb.bottom, "960x600: no docked bottom region").toBeNull();
      expect(comb.calcInBay, "960x600: the calculator is in the tool bay").toBe(true);
      // The column (not the page) scrolls when its tool is taller than the room: after scrolling the column body to its end the whole calculator is inside the viewport (RM-5 compacts the calculator so that no scroll is needed).
      expect(await page.evaluate(() => { const b = document.getElementById("workspace-secondary-body")!; return getComputedStyle(b).overflowY === "auto" || getComputedStyle(b).overflowY === "scroll"; }), "column body scrolls").toBe(true);
      await page.evaluate(() => { const b = document.getElementById("workspace-secondary-body")!; b.scrollTop = b.scrollHeight; });
      const calcEnd = await page.getByTestId("calculator").boundingBox();
      expect(calcEnd!.y + calcEnd!.height, "calculator reachable inside the viewport after scrolling the column").toBeLessThanOrEqual(comb.vh + 1);
      if (OUT) appendFileSync(`${OUT}/production-measurements.jsonl`, JSON.stringify({ locale, vp: vp.name, screen, state: "combined-scrolled-end", calcBottom: Math.round(calcEnd!.y + calcEnd!.height), calcFullyVisibleWithoutScroll: comb.calc!.b <= comb.vh }) + "\n");
      await page.evaluate(() => { document.getElementById("workspace-secondary-body")!.scrollTop = 0; });
      expect(comb.tabsection!.h, "tab section keeps a usable height when the bay needs room").toBeGreaterThanOrEqual(120);
      expect(comb.tabsection!.h, "600 px profile leaves room for the tool bay").toBeLessThanOrEqual(169);
      if (screen === "journal") { // RM-4 claim: moving the calculator into the bay costs the editor NO line compared with the column alone. RM-6a now provides one complete line in both locales.
        expect(comb.jrnRowsAboveBar, "journal: the bay costs no line versus the column alone").toBeGreaterThanOrEqual(tools.jrnRowsAboveBar);
        // Ratchet to the verified RM-6a target in both languages; the page must keep that line in the optional bottom fallback.
        expect(tools.jrnRowsAboveBar, "journal lines complete above the Save bar, column only").toBe(1);
        expect(comb.jrnRowsAboveBar, "journal lines complete above the Save bar, column + calculator in the bay").toBe(1); expect(comb.actionsInViewport, "Save bar fully visible").toBe(true); }
    } else {
      expect(comb.bottom, `${vp.name}: no bottom region (the calculator never docks at the bottom)`).toBeNull();
      expect(comb.calcInBay, `${vp.name}: the calculator is in the tool bay`).toBe(true);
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
    await toggle(page, "calculator-side");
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
  await toggle(page, "calculator-side");
  await expect(page.locator("[data-testid=workspace-toolbay] [data-testid=calculator]")).toBeVisible();
  const editor = (await page.locator(".workspace-main").boundingBox())!;
  expect(editor.width, "editor keeps >= 560").toBeGreaterThanOrEqual(558);
});

test("RM-4 M2 a calculator-only column has no inert collapse control, a close control, and leaves no folded state behind", async ({ page }) => {
  test.setTimeout(120_000);
  await page.setViewportSize({ width: 960, height: 600 });
  await enter(page, "en", "journal");
  await toggle(page, "calculator-side");
  await expect(page.locator("[data-testid=workspace-toolbay] [data-testid=calculator]")).toBeVisible();
  await expect(page.getByTestId("workspace-collapse-secondary")).toHaveCount(0);
  await page.getByTestId("workspace-toolbay-close-tool").click();            // closes the calculator
  await expect(page.getByTestId("calculator")).toHaveCount(0);
  await expect(page.getByTestId("workspace-secondary")).toHaveCount(0);
  await toggle(page, "learning");                                               // opens an UNFOLDED column
  const col = (await page.getByTestId("workspace-secondary").boundingBox())!;
  expect(col.width).toBeGreaterThanOrEqual(318);
  await toggle(page, "calculator-side");
  await expect(page.locator("[data-testid=workspace-toolbay] [data-testid=calculator]")).toBeVisible();
});

test("RM-4 state kept across the move into the bay: typed journal text, calculator display and focus", async ({ page }) => {
  test.setTimeout(120_000);
  await page.setViewportSize({ width: 1366, height: 768 });
  await enter(page, "en", "journal");
  await toggle(page, "calculator-side");
  await expect(page.locator("[data-testid=workspace-toolbay] [data-testid=calculator]")).toBeVisible();
  await expect(page.getByTestId("workspace-bottom")).toHaveCount(0);
  const desc = page.locator("#jrn-desc");
  await desc.fill("keep this description");
  await page.getByTestId("calculator").getByRole("button", { name: "7", exact: true }).click();
  const display = page.getByTestId("calc-display");
  await expect(display).toHaveValue("7");
  await page.setViewportSize({ width: 960, height: 600 });               // the same side dock at the smallest size
  await expect(page.locator("[data-testid=workspace-toolbay] [data-testid=calculator]")).toBeVisible();
  await expect(desc).toHaveValue("keep this description");
  await expect(display).toHaveValue("7");
  await page.setViewportSize({ width: 1366, height: 768 });              // and back
  await expect(page.locator("[data-testid=workspace-toolbay] [data-testid=calculator]")).toBeVisible();
  await expect(page.getByTestId("workspace-bottom")).toHaveCount(0);
  await expect(desc).toHaveValue("keep this description");
  await expect(display).toHaveValue("7");
});

/**
 * L3-CLIP (UI Wave 2 slice 2): the Information Panel inside the tab section must never show a half-cut last line at rest. Either the whole content fits (scrollHeight <= clientHeight + 1),
 * or the section is a keyboard-reachable scroll region and, scrolled to its end, the last line is fully inside it (nothing is overlaid by the Panel width row or the bay divider).
 */
const tabState = (page: Page) => page.evaluate(() => {
  const t = document.querySelector<HTMLElement>("[data-testid=workspace-tabsection]")!;
  const hdr = document.querySelector<HTMLElement>(".workspace-secondary .workspace-region-header")!.getBoundingClientRect();
  const tb = t.getBoundingClientRect();
  const bay = document.querySelector("[data-testid=workspace-toolbay]")?.getBoundingClientRect();
  const column = t.closest(".workspace-secondary")!;
  const rootStyle = getComputedStyle(document.documentElement);
  const reserved = Math.ceil(hdr.height + (bay?.height ?? 0) + 2);
  const dockedRoom = window.innerHeight - (parseFloat(rootStyle.getPropertyValue("--workspace-top")) || 0)
    - (parseFloat(rootStyle.getPropertyValue("--workspace-footer-height")) || 0);
  const room = column.classList.contains("is-drawer") ? window.innerHeight : dockedRoom;
  const rem = parseFloat(rootStyle.fontSize);
  const budget = Math.min(room, Math.max(Math.min(8 * rem, room), room - reserved));
  const leaves = Array.from(t.querySelectorAll<HTMLElement>(".info-row, .info-panel p, .info-panel li, .info-panel dd")).filter((e) => e.getBoundingClientRect().height > 0);
  const last = leaves[leaves.length - 1]?.getBoundingClientRect();
  return { budget, room, reserved, sh: t.scrollHeight, ch: t.clientHeight, top: Math.round(tb.top), bottom: Math.round(tb.bottom), hdrBottom: Math.round(hdr.bottom), bayTop: bay ? Math.round(bay.top) : null, lastBottom: last ? Math.round(last.bottom) : null, lastTop: last ? Math.round(last.top) : null, tabIndex: t.tabIndex, label: t.getAttribute("aria-label"), role: t.getAttribute("role"), vh: window.innerHeight };
});
/** F-A: with the Calculator docked, the Accounts empty-state Information Panel (a short paragraph) must show every line whole at rest: no text leaf may straddle the section's bottom edge. */
for (const locale of ["ar", "en"] as const) for (const vp of WORKSPACE_VIEWPORTS) {
  test(`L3-CLIP accounts panel shows no line cut through its text at rest ${locale} ${vp.name}`, async ({ page }) => {
    test.setTimeout(120_000);
    await page.setViewportSize({ width: vp.width, height: vp.height });
    await enter(page, locale, "accounts");
    await toggle(page, "learning"); await toggle(page, "info"); await toggle(page, "calculator-side");
    await expect(page.getByTestId("calculator")).toBeVisible();
    await page.evaluate(() => document.fonts.ready.then(() => true)); await page.waitForTimeout(250);
    const cut = await page.evaluate(() => {
      const t = document.querySelector<HTMLElement>("[data-testid=workspace-tabsection]")!;
      const edge = t.getBoundingClientRect().bottom;
      return { scrollTop: t.scrollTop, edge, cut: Array.from(t.querySelectorAll<HTMLElement>(".info-row, .info-panel p, .info-panel li, .info-panel dd, .info-panel dt, .info-heading"))
        .map((e) => e.getBoundingClientRect()).filter((r) => r.height > 0 && r.top < edge - 1 && r.bottom > edge + 1).length };
    });
    expect(cut.scrollTop, "at rest").toBe(0);
    expect(cut.cut, "no text line is cut by the section's bottom edge at rest").toBe(0);
  });
}
for (const locale of ["ar", "en"] as const) for (const vp of WORKSPACE_VIEWPORTS) for (const screen of ["journal", "accounts"] as const satisfies readonly Screen[]) {
  test(`L3-CLIP information panel last line not clipped ${screen} ${locale} ${vp.name}`, async ({ page }) => {
    test.setTimeout(120_000);
    await page.setViewportSize({ width: vp.width, height: vp.height });
    await enter(page, locale, screen);
    await toggle(page, "learning"); await toggle(page, "info"); await toggle(page, "calculator-side");
    await expect(page.getByTestId("calculator")).toBeVisible();
    await page.evaluate(() => document.fonts.ready.then(() => true)); await page.waitForTimeout(250);
    const s = await tabState(page);
    console.log("L3M", JSON.stringify({ screen, locale, vp: vp.name, ...s }));
    expect(s.tabIndex, "scroll region is keyboard reachable").toBe(0); expect(s.label, "accessible name").toBeTruthy();
    expect(s.top, "tab section starts below the header (incl. Panel width row)").toBeGreaterThanOrEqual(s.hdrBottom - 1);
    if (s.bayTop !== null) expect(s.bottom, "tab section ends above the bay").toBeLessThanOrEqual(s.bayTop + 1);
    // Scrolled to the end, the last line is entirely inside the section.
    const section = page.getByTestId("workspace-tabsection");
    const start = () => section.evaluate((element) => element.scrollTop);
    if (s.sh > s.ch) {
      await section.focus();
      await section.press("End");
      await expect.poll(start).toBeGreaterThanOrEqual(s.sh - s.ch - 1);
    }
    const e = await tabState(page);
    if (e.lastBottom !== null) { expect(e.lastBottom, "last line bottom inside the section after scrolling to the end").toBeLessThanOrEqual(e.bottom + 1); expect(e.lastTop, "last line top inside the section").toBeGreaterThanOrEqual(e.top - 1); }
    // At rest (scrolled to the start) a cut last line is only allowed if the region visibly scrolls: it must then really overflow.
    if (s.sh > s.ch) {
      await section.press("Home");
      await expect.poll(start).toBe(0);
    }
    const r = await tabState(page);
    if (r.lastBottom !== null && r.lastBottom > r.bottom + 1) {
      expect(r.sh, "a cut line means a scroll region that overflows").toBeGreaterThan(r.ch);
      expect(await page.evaluate(() => getComputedStyle(document.querySelector("[data-testid=workspace-tabsection]")!).backgroundImage.split("linear-gradient").length - 1), "scroll-edge cue (4 gradient layers) marks the cut edge").toBe(4);
    }
    expect(r.ch, "the inspector preserves the measured tool reserve").toBeLessThanOrEqual(r.budget + 1);
    if (r.sh <= r.budget) expect(r.ch, "the complete panel fits whenever there is room").toBeGreaterThanOrEqual(r.sh - 1);
    if (r.sh > r.ch) expect(r.ch, "overflow uses the available inspector budget").toBeGreaterThanOrEqual(r.budget - 1);
    if (OUT) {
      const tag = `f3-${screen}-${locale}-${vp.name}`;
      mkdirSync(OUT, { recursive: true });
      appendFileSync(`${OUT}/f3-measurements.jsonl`, JSON.stringify({ screen, locale, viewport: vp.name, start: r, end: e }) + "\n");
      await page.screenshot({ path: `${OUT}/${tag}.png`, animations: "disabled" });
    }
  });
}

for (const locale of ["ar", "en"] as const) {
  test(`F-3 panel uses the height freed when tools close and follows a live resize · ${locale}`, async ({ page }) => {
    await page.setViewportSize(WORKSPACE_VIEWPORTS[0]);
    await enter(page, locale, "journal");
    await toggle(page, "info");
    const panel = page.getByTestId("workspace-tabsection");
    await expect(panel).toBeVisible();
    await expect(panel).toHaveAttribute("tabindex", "0");
    const solo = await tabState(page);
    expect(solo.sh).toBeLessThanOrEqual(solo.ch + 1);
    await toggle(page, "calculator-side");
    await expect(page.getByTestId("calculator")).toBeVisible();
    await page.setViewportSize(WORKSPACE_VIEWPORTS[2]);
    await expect.poll(async () => (await tabState(page)).ch).toBeLessThan(solo.ch);
    const short = await tabState(page);
    if (short.sh > short.ch) {
      await panel.focus();
      await panel.press("End");
      await expect.poll(() => panel.evaluate((element) => element.scrollTop)).toBeGreaterThanOrEqual(short.sh - short.ch - 1);
    }
    await page.getByTestId("workspace-toolbay-close-tool").press("Enter");
    await expect(page.getByTestId("calculator")).toHaveCount(0);
    await expect.poll(async () => (await tabState(page)).ch).toBeGreaterThan(short.ch);
    await page.setViewportSize(WORKSPACE_VIEWPORTS[0]);
    await expect.poll(async () => { const layout = await tabState(page); return layout.sh - layout.ch; }).toBeLessThanOrEqual(1);
  });
}

for (const locale of ["ar", "en"] as const) {
  test(`workspace tool column is content-sized and keeps its selected width · ${locale}`, async ({ page }) => {
    await page.setViewportSize({ width: 1920, height: 1080 });
    await enter(page, locale, "journal");
    await toggle(page, "calculator-side");
    await toggle(page, "learning");
    await toggle(page, "info");

    const column = page.getByTestId("workspace-secondary");
    const slider = column.getByRole("slider");
    await expect(column.getByTestId("calculator")).toBeVisible();
    const geometry = await column.evaluate((element) => {
      const header = element.querySelector(".workspace-region-header")!;
      const body = element.querySelector("#workspace-secondary-body")!;
      return {
        column: element.getBoundingClientRect().height,
        header: header.getBoundingClientRect().height,
        body: body.getBoundingClientRect().height,
        bottom: element.getBoundingClientRect().bottom,
        viewport: window.innerHeight,
      };
    });
    expect(Math.abs(geometry.column - geometry.header - geometry.body), "column ends with its contents").toBeLessThanOrEqual(2);
    expect(geometry.bottom, "column does not stretch to the tall viewport").toBeLessThan(geometry.viewport);

    await slider.fill("384");
    await expect(slider).toHaveValue("384");
    await expect.poll(() => page.evaluate(() => JSON.parse(localStorage.getItem("hasm.pref.v1.workspace.layout") ?? "{}").secondary?.size)).toBe(384);
    await page.reload();
    await expect(slider).toHaveValue("384");
    await expect(column.getByTestId("calculator")).toBeVisible();
    console.log("TOOL-COLUMN", JSON.stringify({ locale, ...geometry, restoredWidth: 384 }));
  });
}

for (const locale of ["ar", "en"] as const) for (const vp of WORKSPACE_VIEWPORTS) {
  test(`approved navigation and tool widths ${locale} ${vp.name}`, async ({ page }) => {
    await page.setViewportSize(vp);
    await enter(page, locale, "journal");
    await toggle(page, "learning");
    await toggle(page, "info");
    await toggle(page, "calculator-side");
    await expect(page.getByTestId("calculator")).toBeVisible();

    const compact = vp.width === 960;
    const nav = await measure(page);
    expect(nav.navMode).toBe(compact ? "compact" : "full");
    expect(nav.nav?.w).toBe(compact ? 56 : 182);
    expect(nav.secondary?.w).toBe(320);
    expect(nav.editor?.w).toBeGreaterThanOrEqual(560);
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(vp.width + 1);
    if (OUT) {
      const tag = `f1-${locale}-${vp.name}`;
      mkdirSync(OUT, { recursive: true });
      appendFileSync(`${OUT}/f1-measurements.jsonl`, JSON.stringify({ locale, viewport: vp.name, ...nav }) + "\n");
      await page.screenshot({ path: `${OUT}/${tag}.png`, animations: "disabled" });
    }
  });
}
