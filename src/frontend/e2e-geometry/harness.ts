import { expect, type Page, type Route } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "../e2e/mockApi";

/**
 * RM-2 geometry gate harness (docs/DESIGN-FIDELITY-DOD.md G2..G7). Same deterministic setup as the e2e-qa harness (MockApi, fixed clock, reduced motion, DPR 1); measures with getBoundingClientRect.
 * No pixel baselines. Browser numbers only (Chromium on Linux, mocked API): never native Windows/Tauri evidence (G8).
 */
const FIXED_NOW = new Date("2026-03-31T09:00:00Z");
const NO_MOTION = "*,*::before,*::after{animation:none!important;transition:none!important;scroll-behavior:auto!important;caret-color:transparent!important}";
/** Own pinned copy of the e2e-qa determinism helper (fixed clock, no animation): the unprotected e2e-qa/capture.ts must not be able to inject CSS or script into the gate (this file is SHA-256 pinned). */
async function makeDeterministic(page: Page): Promise<void> {
  await page.clock.setFixedTime(FIXED_NOW);
  await page.addInitScript((css) => {
    const add = () => { const s = document.createElement("style"); s.textContent = css; (document.head ?? document.documentElement).appendChild(s); };
    if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", add); else add();
  }, NO_MOTION);
}

/** Own copies (not imported from e2e-qa/capture.ts, which is not protected): tools/verify/tests/known-gaps.test.js freezes these exact sets, so coverage cannot shrink silently. */
export type Locale = "ar" | "en";
export const LOCALES: Locale[] = ["ar", "en"];
export const WORKSPACE_VIEWPORTS = [{ name: "1920x1080", width: 1920, height: 1080 }, { name: "1366x768", width: 1366, height: 768 }, { name: "960x600", width: 960, height: 600 }] as const;
export const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;
export const STATES = ["none", "calc", "combined"] as const;   // S0 no tools, S1 calculator only, S2 calculator + Learning Mode + Information Panel
export type State = (typeof STATES)[number];
export const SCREENS = {
  journal: { hash: "#/accounting/journal" },
  accounts: { hash: "#/company/accounts" },
  commercial: { hash: "#/commercial/documents" },
  settings: { hash: "#/company/numbering" },
} as const;
export type Screen = keyof typeof SCREENS;
export const tr = (locale: Locale) => (k: string): string => { const v = catalog[locale][k]; if (v === undefined) throw new Error(`missing catalog key ${k}`); return v; };

export async function enter(page: Page, locale: Locale, screen: Screen): Promise<void> {
  const t = tr(locale);
  const api = new MockApi("web");
  api.prefs.set("learningMode|", { value: true, revision: 1 });
  api.extraPermissions = ["company.numbering.view", "company.commercialdocs.view", "company.commercialdocs.update", "company.commercialdocs.create"];
  await makeDeterministic(page);
  await api.install(page);
  if (screen === "commercial") {   // synthetic list only (no document): the list screen is what is measured
    const cors = { "access-control-allow-origin": "http://127.0.0.1:4173", "access-control-allow-credentials": "true" };
    const ok = (route: Route, body: unknown) => route.fulfill({ status: 200, contentType: "application/json", headers: cors, body: JSON.stringify(body) });
    await page.route((u) => u.pathname.startsWith("/api/v1/company/commercial-documents"), (route) => {
      const path = new URL(route.request().url()).pathname;
      if (route.request().method() === "OPTIONS") return ok(route, {});
      if (path.endsWith("/types")) return ok(route, { types: ["commercial_test"], linkPairs: [], shortCloseTypes: [] });
      return ok(route, { documents: [], total: 0 });
    });
   
  }
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  if (locale === "en") { await page.locator(".auth-lang button").click(); await expect(page.locator("html")).toHaveAttribute("lang", "en"); }
  await expect(page.locator("html")).toHaveAttribute("dir", locale === "ar" ? "rtl" : "ltr");
  await page.getByLabel(t("login.user")).fill("amal");
  await page.getByLabel(t("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: t("login.submit") }).click();
  await page.getByRole("button", { name: COMPANY[locale] }).click();
  await expect(page.getByTestId("company-name")).toContainText(COMPANY[locale]);
  await page.evaluate((h) => { window.location.hash = h; }, SCREENS[screen].hash);
  if (screen === "journal") { await page.getByRole("button", { name: t("jrn.new") }).click(); await expect(page.getByTestId("jrn-lines")).toBeVisible(); }
  else await expect(page.locator("#content h1").first()).toBeVisible();
  if (screen === "accounts") await expect(page.locator("table tbody tr").first()).toBeVisible();
}

async function toggle(page: Page, id: string): Promise<void> {
  await page.getByTestId("view-menu-button").click();
  await page.getByTestId(`view-menu-${id}`).click();
  await page.waitForTimeout(300);
}

/** Advances the tools INCREMENTALLY; call in the order none, calc, combined on one page (calc opens the calculator, combined then adds Learning Mode and the Information Panel). */
export async function setState(page: Page, state: State): Promise<void> {
  if (state === "calc") { await toggle(page, "calculator"); await expect(page.getByTestId("calculator")).toBeVisible(); }
  if (state === "combined") { await toggle(page, "learning"); await toggle(page, "info"); await expect(page.getByTestId("secondary-tabs")).toBeVisible(); }
  await page.evaluate(() => document.fonts.ready.then(() => true));
  await page.waitForTimeout(200);
}

export interface Box { x: number; y: number; w: number; h: number; b: number }
export interface Geometry {
  vw: number; vh: number; navMode: string | null;
  nav: Box | null; appMain: Box | null; wsMain: Box | null; content: Box | null; secondary: Box | null; bottom: Box | null; footer: Box | null; calc: Box | null; calcFloat: Box | null;
  contentPct: number | null;
  floatAriaDisabled: boolean | null;
  jrnRows: number; jrnRowsAboveFooter: number; jrnGridMinWidth: string | null; jrnWrapScrolls: boolean | null; actionsBar: Box | null; actionsInViewport: boolean | null;
  secBottomOverlap: number; navOverlap: number;
  /** RM-4 (PR 546): the calculator sits in the tool bay of the inline-end column; its box lies inside the viewport; journal lines complete above the LOWER of the footer and the sticky Save bar (1 px tolerance). */
  calcInBay: boolean; calcWithinViewport: boolean | null; jrnLinesAboveBar: number;
  hScroll: boolean; unroledFields: number; roledFields: number;
}

/** In-page measurement (whole CSS px; layout-driven widths are asserted with the documented +-2 px platform tolerance). */
export const measure = (page: Page): Promise<Geometry> => page.evaluate(() => {
  const box = (el: Element | null) => { if (!el) return null; const b = el.getBoundingClientRect(); return { x: Math.round(b.x), y: Math.round(b.y), w: Math.round(b.width), h: Math.round(b.height), b: Math.round(b.bottom) }; };
  const q = (s: string) => document.querySelector(s);
  type B = { x: number; y: number; w: number; h: number } | null;
  /** Depth in px of the overlap of two regions (0 when they do not intersect or one is absent): min of the horizontal and vertical intersection. */
  const depth = (a: B, b: B) => { if (!a || !b || a.w <= 0 || b.w <= 0 || a.h <= 0 || b.h <= 0) return 0; const dx = Math.min(a.x + a.w, b.x + b.w) - Math.max(a.x, b.x), dy = Math.min(a.y + a.h, b.y + b.h) - Math.max(a.y, b.y); return dx > 0 && dy > 0 ? Math.min(dx, dy) : 0; };
  const vw = window.innerWidth, vh = window.innerHeight;
  const content = box(q(".app-main .content")), wsMain = box(q(".workspace-main")), appMain = box(q(".app-main"));
  const footer = q("[data-testid=workspace-footer]");
  const footerTop = footer ? footer.getBoundingClientRect().top : vh;
  const rows = Array.from(document.querySelectorAll("[data-testid=jrn-lines] tbody tr"));
  const grid = q("[data-testid=jrn-lines] table") ?? q(".jrn-grid");
  const wrap = grid?.closest(".table-wrap") ?? null;
  const actions = q(".jrn-actions");
  const ab = actions ? actions.getBoundingClientRect() : null;
  const avail = wsMain && wsMain.w > 0 ? wsMain : appMain;
  const fields = Array.from(document.querySelectorAll("#content .field"));
  return {
    vw, vh, navMode: q(".app-shell")?.getAttribute("data-nav-mode") ?? null,
    nav: box(q(".app-sidebar")), appMain, wsMain, content, secondary: box(q("[data-testid=workspace-secondary]") ?? q("#workspace-secondary")), bottom: box(q("[data-testid=workspace-bottom]")), footer: box(footer),
    calc: box(q("[data-testid=calculator]")), calcFloat: box(q("[data-testid=calc-float]")),
    contentPct: content && avail ? Math.round(1000 * content.w / avail.w) / 10 : null,
    floatAriaDisabled: q("[data-testid=calc-mode]") ? q("[data-testid=calc-mode]")!.getAttribute("aria-disabled") === "true" : null,
    jrnRows: rows.length, jrnRowsAboveFooter: rows.filter((e) => { const b = e.getBoundingClientRect(); return b.top >= 0 && b.bottom <= footerTop; }).length,
    jrnGridMinWidth: grid ? getComputedStyle(grid).minWidth : null, jrnWrapScrolls: wrap ? wrap.scrollWidth > wrap.clientWidth + 1 : null,
    actionsBar: box(actions), actionsInViewport: ab ? ab.width > 0 && ab.height > 0 && ab.top >= 0 && ab.bottom <= vh : null,
    calcInBay: !!q("[data-testid=workspace-toolbay] [data-testid=calculator]"),
    calcWithinViewport: (() => { const c = q("[data-testid=calculator]")?.getBoundingClientRect(); return c ? c.top >= 0 && c.bottom <= vh : null; })(),
    jrnLinesAboveBar: rows.filter((e) => { const b = e.getBoundingClientRect(); return b.top >= 0 && b.bottom <= Math.min(footerTop, ab ? ab.top : footerTop) + 1; }).length,
    secBottomOverlap: depth(box(q("[data-testid=workspace-secondary]") ?? q("#workspace-secondary")), box(q("[data-testid=workspace-bottom]"))),
    navOverlap: Math.max(depth(box(q(".app-sidebar")), box(q("[data-testid=workspace-secondary]") ?? q("#workspace-secondary"))), depth(box(q(".app-sidebar")), box(q("[data-testid=workspace-bottom]")))),
    hScroll: document.documentElement.scrollWidth > vw,
    unroledFields: fields.filter((f) => !f.hasAttribute("data-field-size")).length, roledFields: fields.filter((f) => f.hasAttribute("data-field-size")).length,
  };
});
