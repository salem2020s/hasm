import { mkdirSync } from "node:fs";
import { join } from "node:path";
import { expect, test, type Page, type Route } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, makeDeterministic, settle, type Locale } from "./capture";
import { expectChevronVertical, expectVisibleInForcedColors, expectFirstLineAboveBar, headerHeight, measureRestoredEditor } from "./workbookHeader";

/**
 * Workbook adoption of the stocktake editor (Revision 4, slice R4-7c): the Details tab is folded into a header above the tabs, so the warehouse, count date, reference, notes and Save/Cancel are on screen from every tab with zero tab changes; a NEW stocktake shows the header only. Arabic RTL and English LTR at 1920x1080, 1366x768 and 960x600. Evidence for a reviewer to LOOK at; it approves nothing. Screenshots are written outside qa-artifacts (R47C_SHOTS overrides).
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;
const OUT_DIR = process.env.R47C_SHOTS ?? join(__dirname, "../qa-artifacts/r4-7c");
const VIEWS = [{ name: "1920x1080", width: 1920, height: 1080 }, { name: "1366x768", width: 1366, height: 768 }, { name: "960x600", width: 960, height: 600 }] as const;
const STAMP = "2026-03-05T08:00:00Z";
const DOC_ID = "00000007-2222-3333-4444-555555555555";
const W = [{ id: "w1", branchId: "b", code: "W1", nameAr: "المستودع الأول", nameEn: "First warehouse", isActive: true }];
const DOC = { id: DOC_ID, status: 1, branchId: "b", warehouseId: "w1", countDate: "2026-03-05", reference: "CNT-2026-17", notes: null, number: null, fiscalYearId: null, snapshotAtUtc: STAMP, stale: false, createdBy: "u1", createdAtUtc: STAMP,
  submittedBy: null, submittedAtUtc: null, decidedBy: null, decidedAtUtc: null, decisionNote: null, cancelledBy: null, cancelledAtUtc: null, cancelReason: null, revision: 2, updatedAtUtc: STAMP,
  lines: [{ lineNo: 1, itemId: "i1", itemCode: "APPLE", itemNameAr: "تفاح", itemNameEn: "Apple", unitId: "u1", unitCode: "BOX", countedQuantity: 2, factor: 12, countedBaseQuantity: 24, bookQuantity: 30, variance: -6, baseUnitCode: "PCS", reason: null, currentBookQuantity: 30, stale: false,
    units: [{ id: "u1", code: "BOX", nameAr: null, nameEn: null, decimals: 0, factor: 12, isBase: false }, { id: "u0", code: "PCS", nameAr: null, nameEn: null, decimals: 0, factor: 1, isBase: true }] }],
  events: [{ id: 1, kind: 1, fromStatus: null, toStatus: 1, actorUserId: "u1", atUtc: STAMP, note: null }] };
const SUMMARY = { id: DOC_ID, status: 1, number: null, countDate: "2026-03-05", branchId: "b", warehouseId: "w1", reference: "CNT-2026-17", lineCount: 1, countedLines: 1, varianceLines: 1, revision: 2, createdAtUtc: STAMP, updatedAtUtc: STAMP };

const TRACKED_DOC = {
  ...DOC,
  lines: DOC.lines.map((line) => ({
    ...line, itemCode: "PHONE-X", isSerial: true, countedQuantity: null,
    tracking: Array.from({ length: 4 }, (_, i) => ({
      serialId: `serial-${i}`, serial: `SN-100${i}`, countedQuantity: 1, bookQuantity: 1, variance: 0,
    })),
  })),
};
async function enter(page: Page, locale: Locale, t: (k: string) => string, writes: string[], tracked = false) {
  const api = new MockApi("web");
  api.extraPermissions = ["company.stocktake.view", "company.stocktake.create"];
  await makeDeterministic(page);
  await api.install(page);
  const cors = { "access-control-allow-origin": "http://127.0.0.1:4173", "access-control-allow-credentials": "true" };
  const ok = (route: Route, body: unknown) => route.fulfill({ status: 200, contentType: "application/json", headers: cors, body: JSON.stringify(body) });
  await page.route((u) => u.pathname.startsWith("/api/v1/company/stocktakes"), (route) => {
    const req = route.request();
    if (req.method() !== "GET" && req.method() !== "OPTIONS") writes.push(`${req.method()} ${req.url()}`);
    const path = new URL(req.url()).pathname;
    if (path.endsWith("/capabilities")) return ok(route, { view: ["w1"], create: ["w1"], update: ["w1"], submit: ["w1"], approve: [], cancel: ["w1"] });
    if (path.endsWith("/warehouses")) return ok(route, { warehouses: W });
    if (path.endsWith("/items")) return ok(route, { items: [] });
    return path.endsWith(DOC_ID) ? ok(route, tracked ? TRACKED_DOC : DOC) : ok(route, { stocktakes: [SUMMARY], total: 1 });
  });
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  if (locale === "en") { await page.locator(".auth-lang button").click(); await expect(page.locator("html")).toHaveAttribute("lang", "en"); }
  await page.getByLabel(t("login.user")).fill("amal");
  await page.getByLabel(t("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: t("login.submit") }).click();
  await page.getByRole("button", { name: COMPANY[locale] }).click();
  await expect(page.getByTestId("company-name")).toContainText(COMPANY[locale]);
  await page.evaluate(() => { window.location.hash = "#/inventory/stocktakes"; });
  return api;
}

for (const locale of LOCALES) for (const vp of VIEWS) {
  const t = (k: string): string => { const v = catalog[locale][k]; if (v === undefined) throw new Error(`missing catalog key ${k}`); return v; };
  const REQUIRED = ["stk-wh", "stk-date", "stk-ref"];
  test.describe(`stocktake header ${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });
    const shot = async (page: Page, api: MockApi, name: string) => {
      await settle(page, api);
      mkdirSync(OUT_DIR, { recursive: true });
      await page.screenshot({ path: join(OUT_DIR, `${locale}-${vp.name}-${name}.png`), animations: "disabled", caret: "hide" });
    };
    const noOverflow = async (page: Page) => expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth + 1), "no horizontal page scroll").toBe(true);
    const openSaved = async (page: Page) => { await page.locator("table.data-table").getByRole("button", { name: t("inv.view") }).first().click(); await expect(page.getByTestId("stk-header")).toBeVisible(); };

    test("saved stocktake: the header fields and Save are on screen from every tab with zero tab changes; the first line row is complete above the bar", async ({ page }) => {
      const writes: string[] = [];
      const api = await enter(page, locale, t, writes);
      await openSaved(page);
      await expect(page.getByRole("tab", { name: new RegExp(`^${t("stk.tab.lines")}`) })).toHaveAttribute("aria-selected", "true");
      await expect(page.getByRole("tab"), "Lines and History only: the Details tab is folded into the header, no Adjustment tab without a linked adjustment").toHaveCount(2);
      for (const id of ["lines", "history"] as const) {
        await page.getByRole("tab", { name: new RegExp(`^${t(`stk.tab.${id}`)}`) }).click();
        for (const f of REQUIRED) { await expect(page.locator(`#${f}`), `${f} on ${id}`).toBeVisible(); if (vp.height >= 768) await expect(page.locator(`#${f}`), `${f} on ${id}`).toBeInViewport(); }
        for (const name of [t("inv.cancel"), t("inv.save")]) await expect(page.getByTestId("stk-actions").getByRole("button", { name, exact: true })).toBeInViewport();
        await noOverflow(page);
        console.log(`R4-7c stocktake ${locale} ${vp.name} ${id} header-height=${await headerHeight(page, "stk-header")}`);
        await shot(page, api, `saved-${id}`);
      }
      await page.getByRole("tab", { name: new RegExp(`^${t("stk.tab.lines")}`) }).click();
      if (vp.height >= 768) await expectFirstLineAboveBar(page, "stk-line-0", "stk-actions", `stocktake ${locale} ${vp.name}`);
      await expect(page.locator("html")).toHaveAttribute("dir", locale === "ar" ? "rtl" : "ltr");
      expect(writes, "tab switches send nothing").toEqual([]);
    });

    test("collapsed header: one summary line, the lines come up, Save stays, the header comes back with its input", async ({ page }) => {
      const writes: string[] = [];
      const api = await enter(page, locale, t, writes);
      await openSaved(page);
      await page.locator("#stk-ref").fill("CNT-KEEP");
      const before = await page.getByTestId("stk-line-0").boundingBox();
      await expectChevronVertical(page, false, `stocktake ${locale} ${vp.name} open`);
      await expectVisibleInForcedColors(page, `stocktake ${locale} ${vp.name} open`);
      await page.getByTestId("record-head-toggle").click();
      await expect(page.getByTestId("record-head-summary")).toBeVisible();
      await expectChevronVertical(page, true, `stocktake ${locale} ${vp.name} collapsed`);
      await expectVisibleInForcedColors(page, `stocktake ${locale} ${vp.name} collapsed`);
      await expect(page.locator("#stk-ref")).toBeHidden();
      const after = await page.getByTestId("stk-line-0").boundingBox();
      console.log(`R4-7c stocktake ${locale} ${vp.name} collapsed header=${await headerHeight(page, "stk-header")} line-0 top ${Math.round(before!.y)} -> ${Math.round(after!.y)}`);
      expect(after!.y, "collapsing moves the lines up").toBeLessThan(before!.y);
      for (const name of [t("inv.cancel"), t("inv.save")]) await expect(page.getByTestId("stk-actions").getByRole("button", { name, exact: true })).toBeInViewport();
      await noOverflow(page);
      await shot(page, api, "saved-collapsed");
      await page.emulateMedia({ forcedColors: "active" });
      await shot(page, api, "saved-collapsed-forced-colors");
      await page.emulateMedia({ forcedColors: "none" });
      await page.getByTestId("record-head-toggle").click();
      await expect(page.locator("#stk-ref")).toHaveValue("CNT-KEEP");
      expect(writes).toEqual([]);
    });

    test("all three tools docked (Learning Mode, Information Panel, Calculator): the header stays complete, Save/Cancel stay on screen, a focused line control is never under the bar", async ({ page }) => {
      const writes: string[] = [];
      const api = await enter(page, locale, t, writes);
      await openSaved(page);
      const sample = async (state: string) => {
        if (vp.height !== 600) { await shot(page, api, `rm8a-${state}`); return; }
        await measureRestoredEditor(page, "stocktake", locale, state, "stk-header", "stk-line-0", "stk-actions");
        expect(await page.evaluate(() => window.scrollY), `${state} stays at first paint`).toBe(0);
        await expect(page.getByTestId("stk-header")).toBeInViewport({ ratio: 1 });
        await expectFirstLineAboveBar(page, "stk-line-0", "stk-actions", `stocktake ${locale} ${state}`);
        await shot(page, api, `rm8a-${state}`);
      };
      const openTool = async (id: string) => {
        await page.getByTestId("view-menu-button").click();
        await page.getByTestId(`view-menu-${id}`).click();
      };
      await sample("S0");
      await openTool("calculator");
      await expect(page.getByTestId("calculator")).toBeVisible();
      await sample("S1");
      await openTool("learning");
      await openTool("info");
      await expect(page.getByTestId("secondary-tabs").getByRole("tab")).toHaveCount(2);
      await sample("S2");
      await expect(page.getByTestId("calculator")).toBeVisible();
      for (const f of REQUIRED) await expect(page.locator(`#${f}`), f).toBeVisible();
      for (const name of [t("inv.cancel"), t("inv.save")]) await expect(page.getByTestId("stk-actions").getByRole("button", { name, exact: true })).toBeInViewport();
      await noOverflow(page);
      console.log(`R4-7c stocktake ${locale} ${vp.name} tools-docked header-height=${await headerHeight(page, "stk-header")}`);
      await page.locator("#stk-qty-0").focus();
      const r = await page.evaluate(() => {
        const f = document.activeElement!.getBoundingClientRect(), b = document.querySelector("[data-testid=stk-actions]")!.getBoundingClientRect();
        return { bottom: f.bottom, barTop: b.top };
      });
      expect(r.bottom, "the focused line control ends above the sticky action row").toBeLessThanOrEqual(r.barTop + 1);
      await shot(page, api, "saved-tools");
      const tools = page.getByTestId("stk-line-tools");
      await tools.locator("summary").press("Enter");
      await expect(tools).toHaveAttribute("open", "");
      await expect(tools.getByTestId("generate")).toBeEnabled();
      const picker = tools.getByRole("searchbox");
      await picker.focus();
      await expect(picker).toBeFocused();
      const pickerBox = (await picker.boundingBox())!;
      const actionBox = (await page.getByTestId("stk-actions").boundingBox())!;
      expect(pickerBox.y + pickerBox.height).toBeLessThanOrEqual(actionBox.y + 1);
      expect(writes).toEqual([]);
    });

    if (vp.height <= 768) test("V-16: Tab reaches Add in the tracking panel above the action bar", async ({ page }) => {
      const writes: string[] = [];
      const api = await enter(page, locale, t, writes, true);
      await openSaved(page);
      await page.getByTestId("view-menu-button").click();
      await page.getByTestId("view-menu-calculator").click();
      await expect(page.getByTestId("calculator")).toBeVisible();
      await page.locator("#stk-tracking-0").press("Enter");
      const tracking = page.getByTestId("stk-tracking-panel");
      await expect(tracking.locator("h2")).toBeFocused();
      const lastRemove = tracking.getByRole("button", { name: `${t("stock.tracking_editor.remove")} 4`, exact: true });
      for (let i = 0; i < 12; i++) await page.keyboard.press("Tab");
      await expect(lastRemove).toBeFocused();
      await page.keyboard.press("Tab");

      const add = tracking.getByRole("button", { name: t("stock.tracking_editor.add"), exact: true });
      await expect(add).toBeFocused();
      await expect(add).toBeInViewport({ ratio: 1 });
      const measure = () => add.evaluate((node) => {
        const button = node.getBoundingClientRect();
        const bar = document.querySelector("[data-testid=stk-actions]")!.getBoundingClientRect();
        const x = button.left + button.width / 2;
        const hits = [button.top + 1, button.bottom - 1].every((y) => node.contains(document.elementFromPoint(x, y)));
        return { buttonBottom: button.bottom, barTop: bar.top, hits };
      });
      const geometry = await measure();
      expect(geometry.buttonBottom).toBeLessThanOrEqual(geometry.barTop + 1);
      expect(geometry.hits).toBe(true);
      console.log(`V-16 ${locale} ${vp.name}: ${JSON.stringify(geometry)}`);
      await noOverflow(page);
      await shot(page, api, "v16-add-focused");
      expect(writes).toEqual([]);
    });

    test("new stocktake: the header only (no tabs); Save with nothing entered lists the header error, the link focuses the warehouse; the count-date help opens by keyboard", async ({ page }) => {
      const writes: string[] = [];
      const api = await enter(page, locale, t, writes);
      await page.getByRole("button", { name: t("stk.new"), exact: true }).click();
      await expect(page.getByTestId("stk-header")).toBeVisible();
      await expect(page.getByRole("tab"), "header only until a saved count exists: no tab strip, no placeholder tab").toHaveCount(0);
      for (const f of REQUIRED) await expect(page.locator(`#${f}`), f).toBeInViewport();
      console.log(`R4-7c stocktake ${locale} ${vp.name} new header-height=${await headerHeight(page, "stk-header")}`);
      await shot(page, api, "new-empty");
      await page.getByTestId("stk-actions").getByRole("button", { name: t("stk.create") }).click();
      const summary = page.getByTestId("error-summary");
      await expect(summary).toBeVisible();
      await summary.getByRole("button", { name: new RegExp(t("stk.warehouse")) }).click();
      await expect(page.locator("#stk-wh")).toBeFocused();
      await expect(page.locator("#stk-wh")).toBeInViewport();
      await noOverflow(page);
      await shot(page, api, "new-errors");
      await page.getByRole("button", { name: t("form.help_for").replace("{label}", t("stk.count_date")) }).focus();
      await page.keyboard.press("Enter");
      await expect(page.getByTestId("stk-date-help")).toBeVisible();
      await page.getByTestId("note-disclosure").locator("summary").focus();
      await page.keyboard.press("Enter");
      await page.locator("#stk-notes").fill("typed note");
      await shot(page, api, "new-note-open");
      await page.emulateMedia({ forcedColors: "active" });
      await shot(page, api, "new-forced-colors");
      await page.emulateMedia({ forcedColors: "none" });
      expect(writes, "no write without a successful Save").toEqual([]);
    });
  });
}
