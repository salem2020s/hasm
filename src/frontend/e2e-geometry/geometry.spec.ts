import { mkdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { expect, test } from "@playwright/test";
import { LOCALES, SCREENS, STATES, WORKSPACE_VIEWPORTS, enter, measure, setState, type Geometry, type Locale, type Screen, type State } from "./harness";

/**
 * RM-2 geometry gate (ui-geometry; docs/DESIGN-FIDELITY-DOD.md G2..G7). Journal entry, chart of accounts (list), commercial documents (list) and a settings page (numbering), AR RTL and EN LTR,
 * 1920x1080 / 1366x768 / 960x600, states S0 no tools, S1 calculator, S2 calculator + Learning Mode + Information Panel. Measured with getBoundingClientRect; NO pixel baselines.
 *  - HARD assertions: what already holds (no page-level horizontal scroll, Save bar visible, journal lines visible with no tools, no region overlap, bounded settings page).
 *  - KNOWN GAPS (known-gaps.json): each open DF gap asserts its CURRENT MEASURED bad value, not an expected-failure marker, which would pass on any failure: a crash, a missing element, an unrelated regression or a fix all turn this red. The fixing
 *    slice replaces the entry (and, where a hard assertion below exempts it, the exemption) by the target assertion of its acceptance table in the same PR.
 * DF-05 pins (self-measured on 2026-12-05, not in the audit evidence tables): fields in #content without data-field-size at 1920x1080 S0: chart of accounts 4, commercial documents list 3 (journal 0, numbering 0).
 * Imported unpinned code: only e2e/mockApi.ts (MockApi), guarded by static checks in tools/verify/tests/known-gaps.test.js; residual risk recorded in D-448.
 * Browser numbers on Linux with a mocked API (G8): never native Windows/Tauri evidence. Screenshots go to qa-artifacts/geometry (CI artifact for reviewers; not baselines).
 */
interface GapCase { screens: Screen[]; locale?: Locale; viewport: string; state: State; metric: string; expected: number | string | boolean | null; tolerance?: number }
interface Gap { id: string; df: string; cases: GapCase[] }
const GAPS: Gap[] = (JSON.parse(readFileSync(join(__dirname, "known-gaps.json"), "utf8")) as { gaps: Gap[] }).gaps;
const SHOTS = join(__dirname, "../qa-artifacts/geometry");

const read = (g: Geometry, metric: string): unknown => metric.split(".").reduce<unknown>((o, k) => (o === null || o === undefined ? o : (o as Record<string, unknown>)[k]), g);
const isGap = (screen: Screen, locale: Locale, vp: string, state: State, metric: string): boolean =>
  GAPS.some((g) => g.cases.some((c) => c.metric === metric && c.screens.includes(screen) && c.viewport === vp && c.state === state && (!c.locale || c.locale === locale)));

for (const locale of LOCALES) for (const vp of WORKSPACE_VIEWPORTS) for (const screen of Object.keys(SCREENS) as Screen[]) {
  test(`geometry ${locale} ${vp.name} ${screen}`, async ({ page }) => {
    await page.setViewportSize({ width: vp.width, height: vp.height });
    await enter(page, locale, screen);
    mkdirSync(join(SHOTS, locale, vp.name), { recursive: true });
    for (const state of STATES) {
      await setState(page, state);
      const g = await measure(page);
      await page.screenshot({ path: join(SHOTS, locale, vp.name, `${screen}--${state}.png`) });
      const at = `${screen} ${locale} ${vp.name} ${state}`;
      expect(g.vw, at).toBe(vp.width);

      // ---- hard assertions (already true today) ----
      expect.soft(g.hScroll, `${at}: no page-level horizontal scroll`).toBe(false);
      expect.soft(g.navOverlap, `${at}: navigation does not overlap the tool regions`).toBe(0);
      if (!isGap(screen, locale, vp.name, state, "secBottomOverlap")) expect.soft(g.secBottomOverlap, `${at}: Information Panel and bottom region do not overlap`).toBe(0);
      if (state === "none") expect.soft(g.calc, `${at}: no calculator without tools`).toBeNull();
      if (screen === "journal") {
        expect.soft(g.jrnRows, `${at}: journal lines are rendered`).toBe(2);
        expect.soft(g.actionsInViewport, `${at}: Save bar fully inside the viewport`).toBe(true);
        if (vp.name === "960x600" && (state === "calc" || state === "combined")) expect.soft(g.jrnLinesAboveBar, `${at}: exactly one complete journal line above Save and footer (DF-04)`).toBe(1);
        if (state === "none") expect.soft(g.jrnRowsAboveFooter, `${at}: both lines visible with no tools`).toBe(2);
      }
      if (screen === "settings") expect.soft(g.content!.w, `${at}: a settings page stays bounded (D-447)`).toBeLessThanOrEqual(1154);

      // ---- known gaps: the CURRENT MEASURED bad value ----
      for (const gap of GAPS) for (const c of gap.cases) {
        if (c.state !== state || c.viewport !== vp.name || !c.screens.includes(screen) || (c.locale && c.locale !== locale)) continue;
        const v = read(g, c.metric);
        const label = `${gap.id} (${gap.df}) ${at}: ${c.metric} pinned at ${JSON.stringify(c.expected)}`;
        if (typeof c.expected === "number") { expect.soft(typeof v, label).toBe("number"); expect.soft(Math.abs((v as number) - c.expected), `${label}, measured ${String(v)}`).toBeLessThanOrEqual(c.tolerance ?? 0); }
        else expect.soft(v, label).toEqual(c.expected);
      }
    }
  });
}
