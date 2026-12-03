import { mkdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { expect, test, type Page } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, OUT, WORKSPACE_VIEWPORTS, makeDeterministic, settle, type Locale } from "./capture";

/**
 * Field size roles (Revision 4, slice R4-1): geometry of the journal header (date S, branch M, description Fluid) in Arabic RTL and English LTR at 1920x1080, 1366x768 and 960x600,
 * with the tools closed and with the calculator and the learning panel open. It MEASURES (qa-artifacts/r4-1/<R4_LABEL>-<locale>-<viewport>-<state>.json, plus a viewport PNG) and asserts the
 * contract of the design: one row where it fits, date 168 CSS px and description 612 px (+/- 2) at 1366x768 tools closed, no width change per keystroke, the full long value editable.
 * R4_LABEL=before is used to record the pre-change layout, where the geometry assertions do not apply (R4_MEASURE_ONLY=1).
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;
const LABEL = process.env.R4_LABEL ?? "after";
const MEASURE_ONLY = process.env.R4_MEASURE_ONLY === "1";
const STATES = ["closed", "calculator", "learning", "combined"] as const;

async function enterJournal(page: Page, locale: Locale, t: (k: string) => string) {
  const api = new MockApi("web");
  await makeDeterministic(page);
  await api.install(page);
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  if (locale === "en") { await page.locator(".auth-lang button").click(); await expect(page.locator("html")).toHaveAttribute("lang", "en"); }
  await page.getByLabel(t("login.user")).fill("amal");
  await page.getByLabel(t("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: t("login.submit") }).click();
  await page.getByRole("button", { name: COMPANY[locale] }).click();
  await expect(page.getByTestId("company-name")).toContainText(COMPANY[locale]);
  await page.evaluate(() => { window.location.hash = "#/accounting/journal"; });
  return api;
}

const geometry = (page: Page) => page.evaluate(() => {
  const box = (e: Element | null) => { const r = e?.getBoundingClientRect(); return r ? { x: r.x, y: r.y, w: r.width, h: r.height, b: r.bottom } : null; };
  const wrap = (id: string) => box(document.getElementById(id)!.closest(".field"));
  const ctl = (id: string) => box(document.getElementById(id));
  const rows = [...document.querySelectorAll('[data-testid="jrn-lines"] tbody tr')];
  const footer = document.querySelector(".workspace-footer, [data-workspace-footer]");
  const limit = footer ? footer.getBoundingClientRect().top : window.innerHeight;
  return {
    header: box(document.querySelector(".jrn-card-header")),
    date: wrap("jrn-date"), branch: wrap("jrn-branch"), desc: wrap("jrn-desc"),
    dateInput: ctl("jrn-date"), descInput: ctl("jrn-desc"),
    rowsTotal: rows.length, rowsVisible: rows.filter((r) => r.getBoundingClientRect().bottom <= limit && r.getBoundingClientRect().top >= 0).length,
    viewport: { w: window.innerWidth, h: window.innerHeight }, scrollW: document.documentElement.scrollWidth,
  };
});

for (const locale of LOCALES) for (const vp of WORKSPACE_VIEWPORTS) {
  const t = (k: string): string => { const v = catalog[locale][k]; if (v === undefined) throw new Error(`missing catalog key ${k}`); return v; };
  test.describe(`field sizing ${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });

    for (const state of STATES) test(`journal header geometry, ${state}`, async ({ page }) => {
      const api = await enterJournal(page, locale, t);
      await page.getByRole("button", { name: t("jrn.new") }).click();
      await expect(page.getByTestId("jrn-lines")).toBeVisible();
      const openTool = async (id: string) => { await page.getByTestId("view-menu-button").click(); await page.getByTestId(id).click(); };
      if (state === "calculator" || state === "combined") { await openTool("view-menu-calculator"); await expect(page.getByTestId("calculator")).toBeVisible(); }
      if (state === "learning" || state === "combined") { await openTool("view-menu-learning"); }
      await settle(page, api);
      const g = await geometry(page);
      const dir = join(OUT, "r4-1");
      mkdirSync(dir, { recursive: true });
      const stem = `${LABEL}-${locale}-${vp.name}-${state}`;
      writeFileSync(join(dir, `${stem}.json`), JSON.stringify({ label: LABEL, locale, vpName: vp.name, state, ...g }));
      await page.evaluate(() => { const a = document.activeElement; if (a instanceof HTMLElement && a !== document.body) a.blur(); });
      await page.screenshot({ path: join(dir, `${stem}.png`), animations: "disabled", caret: "hide" });
      expect(g.scrollW, "no horizontal page scroll").toBeLessThanOrEqual(g.viewport.w);
      if (MEASURE_ONLY) return;

      const { date, branch, desc } = g;
      expect(date && branch && desc).toBeTruthy();
      if (state === "closed" && vp.name === "1366x768") {
        expect(Math.abs(date!.w - 168), `date ${date!.w}`).toBeLessThanOrEqual(2);
        expect(Math.abs(desc!.w - 612), `description ${desc!.w}`).toBeLessThanOrEqual(2);
      }
      if (state === "closed") {   // date, branch and description in one row (same top within a pixel)
        expect(Math.abs(date!.y - branch!.y)).toBeLessThan(1);
        expect(Math.abs(date!.y - desc!.y)).toBeLessThan(1);
      }
      // the wrappers stay inside the 16 / 9 rem floor and the role maxima whatever the row width (rem = 16 px at the reference fixture)
      expect(date!.w).toBeLessThanOrEqual(13 * 16 + 1);
      expect(branch!.w).toBeLessThanOrEqual(22 * 16 + 1);
      expect(desc!.w).toBeLessThanOrEqual(64 * 16 + 1);
    });
  });

  test.describe(`field sizing values ${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });
    test("a 500-character description keeps every wrapper width while typing and stays editable end to end; Tab from the branch reaches the description", async ({ page }) => {
      await enterJournal(page, locale, t);
      await page.getByRole("button", { name: t("jrn.new") }).click();
      await expect(page.getByTestId("jrn-lines")).toBeVisible();
      const desc = page.getByLabel(t("jrn.description"), { exact: true });
      const widths = () => page.evaluate(() => ["jrn-date", "jrn-branch", "jrn-desc"].map((id) => document.getElementById(id)!.closest(".field")!.getBoundingClientRect().width));
      const before = await widths();
      await page.getByLabel(t("jrn.branch"), { exact: false }).first().focus();
      await page.keyboard.press("Tab");
      await expect(desc).toBeFocused();
      const text = Array.from({ length: 500 }, (_, i) => (i % 10 === 9 ? " " : String.fromCharCode(0x0627 + (i % 20)))).join("");
      let maxDelta = 0;
      for (let i = 0; i < 500; i += 50) {
        await page.keyboard.insertText(text.slice(i, i + 50));
        const now = await widths();
        maxDelta = Math.max(maxDelta, ...now.map((w, k) => Math.abs(w - before[k]!)));
      }
      expect(maxDelta, "no keystroke changes a wrapper width").toBe(0);
      await expect(desc).toHaveValue(text);
      await page.keyboard.press("End");
      await page.keyboard.press("Backspace");   // at the existing 500 limit: make room first
      await page.keyboard.press("Home");
      await page.keyboard.insertText("X");
      await expect(desc).toHaveValue(`X${text.slice(0, -1)}`);   // edited at both ends: nothing was cut at the wrapper edge
    });
  });
}

// Phone width (review M1): every header field fills its own line, as before roles.
for (const locale of LOCALES) {
  const t = (k: string): string => { const v = catalog[locale][k]; if (v === undefined) throw new Error(`missing catalog key ${k}`); return v; };
  test.describe(`field sizing phone ${locale}`, () => {
    test.use({ viewport: { width: 390, height: 844 } });
    test("date, branch and description stack at the full width of the row", async ({ page }) => {
      const api = await enterJournal(page, locale, t);
      await page.getByRole("button", { name: t("jrn.new") }).click();
      await expect(page.getByTestId("jrn-lines")).toBeVisible();
      await settle(page, api);
      const g = await page.evaluate(() => {
        const r = (id: string) => document.getElementById(id)!.closest(".field")!.getBoundingClientRect();
        const row = document.getElementById("jrn-date")!.closest(".field-row")!.getBoundingClientRect();
        const d = r("jrn-date"), b = r("jrn-branch"), c = r("jrn-desc");
        return { row: { x: row.x, w: row.width }, d: { x: d.x, w: d.width, y: d.y }, b: { x: b.x, w: b.width, y: b.y }, c: { x: c.x, w: c.width, y: c.y }, scrollW: document.documentElement.scrollWidth };
      });
      mkdirSync(join(OUT, "r4-1"), { recursive: true });
      writeFileSync(join(OUT, "r4-1", `phone-${locale}.json`), JSON.stringify(g));
      await page.evaluate(() => { const a = document.activeElement; if (a instanceof HTMLElement && a !== document.body) a.blur(); });
      await page.screenshot({ path: join(OUT, "r4-1", `phone-${locale}.png`), animations: "disabled", caret: "hide" });
      for (const f of [g.d, g.b, g.c]) { expect(Math.abs(f.w - g.row.w), "full row width").toBeLessThanOrEqual(1); expect(Math.abs(f.x - g.row.x)).toBeLessThanOrEqual(1); }
      expect(g.b.y).toBeGreaterThan(g.d.y); expect(g.c.y).toBeGreaterThan(g.b.y);
      expect(g.scrollW).toBeLessThanOrEqual(390);
    });
  });
}
