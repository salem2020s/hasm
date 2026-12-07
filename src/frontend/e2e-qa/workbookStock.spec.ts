import { mkdirSync } from "node:fs";
import { join } from "node:path";
import { expect, test, type Page, type Route } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, makeDeterministic, settle, type Locale } from "./capture";
import { expectChevronVertical, expectVisibleInForcedColors, expectFirstLineAboveBar, headerHeight, measureRestoredEditor } from "./workbookHeader";

/**
 * Workbook adoption of the stock document editor (Revision 4, slice R4-7b): the General tab is folded into a header above the tabs, so the type, warehouses, date, reference, notes and Save/Cancel are on screen from every
 * tab with zero tab changes. Arabic RTL and English LTR at 1920x1080, 1366x768 and 960x600. Evidence for a reviewer to LOOK at; it approves nothing. Screenshots are written outside qa-artifacts (R47B_SHOTS overrides).
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;
const OUT_DIR = process.env.R47B_SHOTS ?? join(__dirname, "../qa-artifacts/r4-7b");
const VIEWS = [{ name: "1920x1080", width: 1920, height: 1080 }, { name: "1366x768", width: 1366, height: 768 }, { name: "960x600", width: 960, height: 600 }] as const;
const STAMP = "2026-03-05T08:00:00Z";
const DOC_ID = "00000005-2222-3333-4444-555555555555";
const W = [{ id: "w1", branchId: "b", code: "W1", nameAr: "المستودع الأول", nameEn: "First warehouse", isActive: true }, { id: "w2", branchId: "b", code: "W2", nameAr: "المستودع الثاني", nameEn: "Second warehouse", isActive: true }];
const DOC = { id: DOC_ID, docType: 3, status: 1, branchId: "b", sourceWarehouseId: "w1", targetWarehouseId: "w2", documentDate: "2026-03-05", reference: "TR-2026-17", notes: null, number: null, fiscalYearId: null, createdBy: "u1", createdAtUtc: STAMP,
  submittedBy: null, submittedAtUtc: null, decidedBy: null, decidedAtUtc: null, decisionNote: null, cancelledBy: null, cancelledAtUtc: null, cancelReason: null, revision: 2, updatedAtUtc: STAMP,
  lines: [{ lineNo: 1, itemId: "i1", itemCode: "APPLE", itemNameAr: "تفاح", itemNameEn: "Apple", unitId: "u1", unitCode: "BOX", quantity: 2, factor: 12, baseQuantity: 24, baseUnitCode: "PCS", notes: null }],
  events: [{ id: "e1", kind: 1, fromStatus: null, toStatus: 1, atUtc: STAMP, note: null }] };
const SUMMARY = { id: DOC_ID, docType: 3, status: 1, number: null, documentDate: "2026-03-05", branchId: "b", sourceWarehouseId: "w1", targetWarehouseId: "w2", reference: "TR-2026-17", lineCount: 1, revision: 2, createdAtUtc: STAMP, updatedAtUtc: STAMP };

async function enter(page: Page, locale: Locale, t: (k: string) => string, writes: string[]) {
  const api = new MockApi("web");
  api.extraPermissions = ["company.stockdocs.view", "company.stockdocs.create", "company.stockdocs.update"];
  await makeDeterministic(page);
  await api.install(page);
  const cors = { "access-control-allow-origin": "http://127.0.0.1:4173", "access-control-allow-credentials": "true" };
  const ok = (route: Route, body: unknown) => route.fulfill({ status: 200, contentType: "application/json", headers: cors, body: JSON.stringify(body) });
  await page.route((u) => u.pathname.startsWith("/api/v1/company/stock-documents"), (route) => {
    const req = route.request();
    if (req.method() !== "GET" && req.method() !== "OPTIONS") writes.push(`${req.method()} ${req.url()}`);
    const path = new URL(req.url()).pathname;
    if (path.endsWith("/capabilities")) return ok(route, { view: ["w1", "w2"], create: ["w1", "w2"], update: ["w1", "w2"], submit: ["w1", "w2"], approve: [], cancel: ["w1", "w2"], post: [], reverse: [] });
    if (path.endsWith("/warehouses")) return ok(route, { warehouses: W });
    if (path.endsWith("/items")) return ok(route, { items: [] });
    return path.endsWith(DOC_ID) ? ok(route, DOC) : ok(route, { documents: [SUMMARY], total: 1 });
  });
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  if (locale === "en") { await page.locator(".auth-lang button").click(); await expect(page.locator("html")).toHaveAttribute("lang", "en"); }
  await page.getByLabel(t("login.user")).fill("amal");
  await page.getByLabel(t("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: t("login.submit") }).click();
  await page.getByRole("button", { name: COMPANY[locale] }).click();
  await expect(page.getByTestId("company-name")).toContainText(COMPANY[locale]);
  await page.evaluate(() => { window.location.hash = "#/inventory/stock-documents"; });
  return api;
}

for (const locale of LOCALES) for (const vp of VIEWS) {
  const t = (k: string): string => { const v = catalog[locale][k]; if (v === undefined) throw new Error(`missing catalog key ${k}`); return v; };
  const REQUIRED = ["sd-doctype", "sd-source", "sd-target", "sd-date", "sd-reference"];
  test.describe(`stock header ${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });
    const shot = async (page: Page, api: MockApi, name: string) => {
      await settle(page, api);
      mkdirSync(OUT_DIR, { recursive: true });
      await page.screenshot({ path: join(OUT_DIR, `${locale}-${vp.name}-${name}.png`), animations: "disabled", caret: "hide" });
    };
    const noOverflow = async (page: Page) => expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth + 1), "no horizontal page scroll").toBe(true);

    test("saved transfer: the header fields and Save are on screen from every tab with zero tab changes; the first line row is complete above the bar", async ({ page }) => {
      const writes: string[] = [];
      const api = await enter(page, locale, t, writes);
      await page.locator("table.data-table").getByRole("button", { name: t("inv.view") }).first().click();
      await expect(page.getByTestId("sd-header")).toBeVisible();
      await expect(page.getByRole("tab", { name: new RegExp(`^${t("stock.tab.lines")}`) })).toHaveAttribute("aria-selected", "true");
      await expect(page.getByRole("tab"), "Lines and History only: the General tab is folded into the header").toHaveCount(2);
      for (const id of ["lines", "history"] as const) {
        await page.getByRole("tab", { name: new RegExp(`^${t(`stock.tab.${id}`)}`) }).click();
        for (const f of REQUIRED) { await expect(page.locator(`#${f}`), `${f} on ${id}`).toBeVisible(); if (vp.height >= 768) await expect(page.locator(`#${f}`), `${f} on ${id}`).toBeInViewport(); }
        for (const name of [t("inv.cancel"), t("inv.save")]) await expect(page.getByTestId("stock-actions").getByRole("button", { name, exact: true })).toBeInViewport();
        await noOverflow(page);
        console.log(`R4-7b stock ${locale} ${vp.name} ${id} header-height=${await headerHeight(page, "sd-header")}`);
        await shot(page, api, `saved-${id}`);
      }
      await page.getByRole("tab", { name: new RegExp(`^${t("stock.tab.lines")}`) }).click();
      if (vp.height >= 768) await expectFirstLineAboveBar(page, "line-0", "stock-actions", `stock ${locale} ${vp.name}`);
      await expect(page.locator("html")).toHaveAttribute("dir", locale === "ar" ? "rtl" : "ltr");
      expect(writes, "tab switches send nothing").toEqual([]);
    });

    test("collapsed header: one summary line, the lines come up, Save stays, the header comes back with its input", async ({ page }) => {
      const writes: string[] = [];
      const api = await enter(page, locale, t, writes);
      await page.locator("table.data-table").getByRole("button", { name: t("inv.view") }).first().click();
      await page.locator("#sd-reference").fill("TR-KEEP");
      const before = await page.getByTestId("line-0").boundingBox();
      await expectChevronVertical(page, false, `stock ${locale} ${vp.name} open`);
      await expectVisibleInForcedColors(page, `stock ${locale} ${vp.name} open`);
      await page.getByTestId("record-head-toggle").click();
      await expect(page.getByTestId("record-head-summary")).toBeVisible();
      await expectChevronVertical(page, true, `stock ${locale} ${vp.name} collapsed`);
      await expectVisibleInForcedColors(page, `stock ${locale} ${vp.name} collapsed`);
      await expect(page.locator("#sd-reference")).toBeHidden();
      const after = await page.getByTestId("line-0").boundingBox();
      console.log(`R4-7b stock ${locale} ${vp.name} collapsed header=${await headerHeight(page, "sd-header")} line-0 top ${Math.round(before!.y)} -> ${Math.round(after!.y)}`);
      expect(after!.y, "collapsing moves the lines up").toBeLessThan(before!.y);
      for (const name of [t("inv.cancel"), t("inv.save")]) await expect(page.getByTestId("stock-actions").getByRole("button", { name, exact: true })).toBeInViewport();
      await noOverflow(page);
      await shot(page, api, "saved-collapsed");
      await page.getByTestId("record-head-toggle").click();
      await expect(page.locator("#sd-reference")).toHaveValue("TR-KEEP");
      expect(writes).toEqual([]);
    });

    test("all three tools docked (Learning Mode, Information Panel, Calculator): the header stays complete, Save/Cancel stay on screen, a focused line control is never under the bar", async ({ page }) => {
      const writes: string[] = [];
      const api = await enter(page, locale, t, writes);
      await page.locator("table.data-table").getByRole("button", { name: t("inv.view") }).first().click();
      await expect(page.getByTestId("sd-header")).toBeVisible();
      const sample = async (state: string) => {
        if (vp.height !== 600) return;
        await measureRestoredEditor(page, "stock", locale, state, "sd-header", "line-0", "stock-actions");
        expect(await page.evaluate(() => window.scrollY), `${state} stays at first paint`).toBe(0);
        await expect(page.getByTestId("sd-header")).toBeInViewport({ ratio: 1 });
        await expectFirstLineAboveBar(page, "line-0", "stock-actions", `stock ${locale} ${state}`);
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
      if (vp.height === 600) {
        const grid = page.getByRole("group", { name: t("stock.tab.lines"), exact: true });
        const rail = grid.locator("..").locator(".horizontal-scroll-rail");
        await expect(rail).toBeInViewport();
        await rail.focus();
        await page.keyboard.press("End");
        await expect.poll(() => grid.evaluate((element) => Math.abs(element.scrollLeft))).toBeGreaterThan(0);
        await rail.press("Home");
        await expect.poll(() => grid.evaluate((element) => Math.abs(element.scrollLeft))).toBe(0);
        const quantity = await page.locator("#sd-qty-0").boundingBox();
        expect(quantity!.width).toBeGreaterThanOrEqual(72);
      }
      await expect(page.getByTestId("calculator")).toBeVisible();
      for (const f of REQUIRED) await expect(page.locator(`#${f}`), f).toBeVisible();
      for (const name of [t("inv.cancel"), t("inv.save")]) await expect(page.getByTestId("stock-actions").getByRole("button", { name, exact: true })).toBeInViewport();
      await noOverflow(page);
      console.log(`R4-7b stock ${locale} ${vp.name} tools-docked header-height=${await headerHeight(page, "sd-header")}`);
      await page.locator("#sd-qty-0").focus();
      const r = await page.evaluate(() => {
        const f = document.activeElement!.getBoundingClientRect(), b = document.querySelector("[data-testid=stock-actions]")!.getBoundingClientRect();
        return { bottom: f.bottom, barTop: b.top };
      });
      expect(r.bottom, "the focused line control ends above the sticky action row").toBeLessThanOrEqual(r.barTop + 1);
      await shot(page, api, "saved-tools");
      const addLine = page.getByRole("button", { name: t("stock.add_line"), exact: true });
      const addBox = (await addLine.boundingBox())!;
      const actionBox = (await page.getByTestId("stock-actions").boundingBox())!;
      expect(addBox.y + addBox.height).toBeLessThanOrEqual(actionBox.y + 1);
      await addLine.press("Enter");
      await expect(page.getByTestId("line-1")).toBeVisible();
      expect(writes).toEqual([]);
    });

    test("new transfer: Save with nothing entered lists the header errors, the link focuses a header field with no tab change; the date help opens by keyboard", async ({ page }) => {
      const writes: string[] = [];
      const api = await enter(page, locale, t, writes);
      await page.getByRole("button", { name: t("stock.new.3") }).click();
      await expect(page.getByTestId("sd-header")).toBeVisible();
      for (const f of REQUIRED) await expect(page.locator(`#${f}`), f).toBeInViewport();
      console.log(`R4-7b stock ${locale} ${vp.name} new header-height=${await headerHeight(page, "sd-header")}`);
      await shot(page, api, "new-empty");
      await page.getByTestId("stock-actions").getByRole("button", { name: t("inv.save") }).click();
      const summary = page.getByTestId("error-summary");
      await expect(summary).toBeVisible();
      await expect(page.getByRole("tab", { name: new RegExp(`^${t("stock.tab.lines")}`) })).toHaveAttribute("aria-selected", "true");
      await summary.getByRole("button", { name: new RegExp(t("stock.source")) }).click();
      await expect(page.locator("#sd-source")).toBeFocused();
      await expect(page.locator("#sd-source")).toBeInViewport();
      await noOverflow(page);
      await shot(page, api, "new-errors");
      await page.getByRole("button", { name: t("form.help_for").replace("{label}", t("stock.date")) }).focus();
      await page.keyboard.press("Enter");
      await expect(page.getByTestId("sd-date-help")).toBeVisible();
      await page.getByTestId("note-disclosure").locator("summary").focus();
      await page.keyboard.press("Enter");
      await page.locator("#sd-notes").fill("typed note");
      await page.getByRole("tab", { name: new RegExp(`^${t("stock.tab.lines")}`) }).click();
      await expect(page.locator("#sd-notes")).toHaveValue("typed note");
      await shot(page, api, "new-note-open");
      expect(writes, "no write without a successful Save").toEqual([]);
    });
  });
}
