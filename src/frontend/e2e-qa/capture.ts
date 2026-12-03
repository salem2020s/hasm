import { mkdirSync, writeFileSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { expect, type Locator, type Page } from "@playwright/test";
import type { MockApi } from "../e2e/mockApi";

export const OUT = resolve(__dirname, "../qa-artifacts");
export const FRAGMENTS = join(OUT, ".fragments");
export type Locale = "ar" | "en";
export const LOCALES: Locale[] = ["ar", "en"];
export const VIEWPORTS = [{ name: "1920x1080", width: 1920, height: 1080 }, { name: "1366x768", width: 1366, height: 768 }] as const;
/** Adaptive Workspace screens (UI roadmap slice 2) are also captured at 960x600, the Tauri minimum window; every other screen keeps the two sizes above. */
export const WORKSPACE_VIEWPORTS = [...VIEWPORTS, { name: "960x600", width: 960, height: 600 }] as const;
export interface Viewport { readonly name: string; readonly width: number; readonly height: number }
/** The clock every run uses, so dates ("today") are identical in every run. */
export const FIXED_NOW = new Date("2026-03-31T09:00:00Z");

export interface ManifestEntry { screen: string; state: string; locale: Locale; viewport: string; route: string; permissions: string[]; file: string }

const NO_MOTION = "*,*::before,*::after{animation:none!important;transition:none!important;scroll-behavior:auto!important;caret-color:transparent!important}";

/** Fixes the clock and disables animations in every document of the page. Call before the first navigation. */
export async function makeDeterministic(page: Page): Promise<void> {
  await page.clock.setFixedTime(FIXED_NOW);
  await page.addInitScript((css) => {
    const add = () => { const s = document.createElement("style"); s.textContent = css; (document.head ?? document.documentElement).appendChild(s); };
    if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", add); else add();
  }, NO_MOTION);
}

/** Ready = fonts loaded, no mock request in flight, network idle (best effort: the status bar may poll). */
export async function settle(page: Page, api: MockApi): Promise<void> {
  await page.evaluate(() => document.fonts.ready.then(() => true));
  await expect.poll(() => api.inflight, { timeout: 20_000, message: "mock requests still in flight" }).toBe(0);
  await page.waitForLoadState("networkidle", { timeout: 5_000 }).catch(() => undefined);
  await page.evaluate(() => new Promise<void>((r) => requestAnimationFrame(() => requestAnimationFrame(() => r()))));
}

export function recorder(page: Page, api: MockApi, locale: Locale, vp: Viewport) {
  /**
   * `busy: true` is for the loading state only: a request is in flight by design, so the in-flight wait is skipped (fonts and two frames are still awaited).
   * `evidence`: the element(s) that PROVE the state the capture is named after. It is asserted visible and, in a viewport capture, scrolled into view and asserted inside the viewport (a viewport
   * shot that shows only filler would mislead the auditor). `fullPage: true` captures the whole scrollable document, used for long lists and forms whose evidence sits below the fold.
   */
  return async function shot(screen: string, state: string, opts: { busy?: boolean; fullPage?: boolean; evidence?: Locator[] } = {}): Promise<void> {
    for (const ev of opts.evidence ?? []) {
      await expect(ev, `evidence of ${screen}--${state} must be visible`).toBeVisible();
      if (!opts.fullPage) { await ev.scrollIntoViewIfNeeded(); await expect(ev, `evidence of ${screen}--${state} must be inside the viewport`).toBeInViewport(); }
    }
    if (opts.busy) { await page.evaluate(() => document.fonts.ready.then(() => true)); await page.evaluate(() => new Promise<void>((r) => requestAnimationFrame(() => requestAnimationFrame(() => r())))); }
    else await settle(page, api);
    // Focus rings come and go with load timing (autofocus races), which made ~7% of images differ by a few anti-aliased pixels between runs: the focus is cleared so a run is reproducible.
    await page.evaluate(() => { const a = document.activeElement; if (a instanceof HTMLElement && a !== document.body) a.blur(); });
    await page.mouse.move(1, 1);                                     // a pointer left over a button from the previous click changes its hover border by a few pixels
    const rel = join(locale, vp.name, `${screen}--${state}.png`);
    const file = join(OUT, rel);
    mkdirSync(dirname(file), { recursive: true });
    await page.screenshot({ path: file, animations: "disabled", caret: "hide", fullPage: opts.fullPage === true });
    const entry: ManifestEntry = { screen, state, locale, viewport: vp.name, route: await page.evaluate(() => window.location.hash || "/"), permissions: api.grantedPermissions, file: rel.split("\\").join("/") };
    mkdirSync(FRAGMENTS, { recursive: true });
    writeFileSync(join(FRAGMENTS, `${locale}-${vp.name}-${screen}--${state}.json`), JSON.stringify(entry));
  };
}
