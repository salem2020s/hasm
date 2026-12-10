// 3.8C S5 tracking UI evidence capture (issue 628). Mock API (e2e/mockApi.ts + the stock/tracking routes below), production bundle and CSS, synthetic data only.
// Run by playwright.ev628.config.ts; a copy is kept in docs/QA/design-fidelity-audit/evidence/s5-tracking-ui/.
import { devices, expect, test, type Page, type Route } from "@playwright/test";
import { writeFileSync } from "node:fs";
import { catalog } from "../apps/web/src/messages";
import { API, MockApi, PASSWORD } from "../e2e/mockApi";

const OUT = process.env.EV_OUT!;
const { defaultBrowserType: _d, ...desktop } = devices["Desktop Chrome"]!;
const E = (k: string) => catalog.en[k]!;
const SIZES: [number, number][] = [[1920, 1080], [1366, 768], [960, 600]];
const unit = { id: "un1", code: "PCS", nameAr: "قطعة", nameEn: "Piece", decimals: 3, factor: 1, isBase: true };
const mk = (id: string, code: string, ar: string, en: string, f: object = {}) => ({ id, code, nameAr: ar, nameEn: en, units: [unit], ...f });
const ITEM_PLAIN = mk("i0", "WIDGET", "ودجت", "Widget");
const ITEM_LOT = mk("i1", "MILK-1L", "حليب لتر", "Milk 1 L", { isLot: true, hasExpiry: true });
const ITEM_SER = mk("i2", "PHONE-X", "هاتف إكس", "Phone X", { isSerial: true });
const WH = [{ id: "w1", branchId: "b1", code: "MAIN", nameAr: "المخزن الرئيسي", nameEn: "Main warehouse", isActive: true }, { id: "w2", branchId: "b1", code: "COLD", nameAr: "مخزن التبريد", nameEn: "Cold store", isActive: true }];
const caps = { view: ["w1", "w2"], create: ["w1", "w2"], update: ["w1", "w2"], submit: ["w1", "w2"], approve: ["w1", "w2"], cancel: ["w1", "w2"], post: [], reverse: [] };
const line = (n: number, it: ReturnType<typeof mk>, q: number, tracking: object[]) => ({ lineNo: n, itemId: it.id, itemCode: it.code, itemNameAr: it.nameAr, itemNameEn: it.nameEn, unitId: "un1", unitCode: "PCS", quantity: q, factor: 1, baseQuantity: q, baseUnitCode: "PCS", notes: null, isLot: !!(it as any).isLot, isSerial: !!(it as any).isSerial, hasExpiry: !!(it as any).hasExpiry, tracking });
const lotRows = [{ lotCode: "LOT-2026-001", baseQuantity: 40, expiryDate: "2027-03-31", manufacturingDate: "2026-11-01", serial: null }, { lotCode: "LOT-2026-002", baseQuantity: 20, expiryDate: "2027-06-30", manufacturingDate: "2026-11-15", serial: null }];
const serRows = ["SN-000123", "SN-000124", "SN-000125"].map((s) => ({ lotCode: null, baseQuantity: 1, expiryDate: null, manufacturingDate: null, serial: s }));
const ev = [{ id: 1, kind: 1, fromStatus: null, toStatus: 1, actorUserId: "u1", atUtc: "2026-12-01T09:00:00Z", note: null }];
const doc = (gate: boolean) => ({ id: "d1", docType: 1, status: 1, branchId: "b1", sourceWarehouseId: null, targetWarehouseId: "w1", documentDate: "2026-12-01", reference: "PO-5521", notes: null, number: null, fiscalYearId: null, createdBy: "u1", createdAtUtc: "2026-12-01T09:00:00Z", submittedBy: null, submittedAtUtc: null, decidedBy: null, decidedAtUtc: null, decisionNote: null, cancelledBy: null, cancelledAtUtc: null, cancelReason: null, revision: 1, updatedAtUtc: "2026-12-01T09:00:00Z", events: ev,
  lines: gate ? [line(1, ITEM_LOT, 60, lotRows), line(2, ITEM_SER, 3, serRows), line(3, ITEM_PLAIN, 5, [])] : [line(1, ITEM_PLAIN, 5, [])] });
const stk = (gate: boolean) => ({ id: "s1", status: 1, branchId: "b1", warehouseId: "w1", countDate: "2026-12-01", reference: "CNT-12", notes: null, number: null, fiscalYearId: null, snapshotAtUtc: "2026-12-01T08:00:00Z", stale: false, createdBy: "u1", createdAtUtc: "2026-12-01T08:00:00Z", submittedBy: null, submittedAtUtc: null, decidedBy: null, decidedAtUtc: null, decisionNote: null, cancelledBy: null, cancelledAtUtc: null, cancelReason: null, revision: 1, updatedAtUtc: "2026-12-01T08:00:00Z", events: ev,
  lines: gate ? [
    { ...line(1, ITEM_LOT, 0, []), countedQuantity: null, countedBaseQuantity: null, bookQuantity: 60, variance: null, reason: null, currentBookQuantity: 60, stale: false, units: [unit], tracking: [{ rowNo: 1, lotId: "l1", lotCode: "LOT-2026-001", serialId: null, serial: null, manufacturingDate: "2026-11-01", expiryDate: "2027-03-31", countedQuantity: 38, bookQuantity: 40, variance: -2, registered: true }, { rowNo: 2, lotId: "l2", lotCode: "LOT-2026-002", serialId: null, serial: null, manufacturingDate: "2026-11-15", expiryDate: "2027-06-30", countedQuantity: 20, bookQuantity: 20, variance: 0, registered: true }] },
    { ...line(2, ITEM_SER, 0, []), countedQuantity: null, countedBaseQuantity: null, bookQuantity: 3, variance: null, reason: null, currentBookQuantity: 3, stale: false, units: [unit], tracking: ["SN-000123", "SN-000124"].map((s, i) => ({ rowNo: i + 1, lotId: null, lotCode: null, serialId: `sr${i}`, serial: s, manufacturingDate: null, expiryDate: null, countedQuantity: 1, bookQuantity: 1, variance: 0, registered: true })) }]
    : [{ ...line(1, ITEM_PLAIN, 0, []), countedQuantity: 11, countedBaseQuantity: 11, bookQuantity: 12, variance: -1, reason: "Breakage", currentBookQuantity: 12, stale: false, units: [unit] }] });
const bal = [
  { kind: "lot", itemId: "i1", itemCode: "MILK-1L", warehouseId: "w1", warehouseCode: "MAIN", lotCode: "LOT-2026-001", quantity: 40, manufacturedOn: "2026-11-01", expiresOn: "2026-12-20", registeredExpiresOn: "2026-12-20", expiryCorrected: false, state: "expiring_soon", daysToExpiry: 11 },
  { kind: "lot", itemId: "i1", itemCode: "MILK-1L", warehouseId: "w2", warehouseCode: "COLD", lotCode: "LOT-2026-002", quantity: 20.5, manufacturedOn: "2026-11-15", expiresOn: "2027-06-30", registeredExpiresOn: "2027-07-15", expiryCorrected: true, state: "valid", daysToExpiry: 203 },
  { kind: "lot", itemId: "i1", itemCode: "MILK-1L", warehouseId: "w1", warehouseCode: "MAIN", lotCode: "LOT-2026-000", quantity: 6, manufacturedOn: "2026-09-01", expiresOn: "2026-12-01", registeredExpiresOn: "2026-12-01", expiryCorrected: false, state: "expired", daysToExpiry: -8 },
  { kind: "serial", itemId: "i2", itemCode: "PHONE-X", warehouseId: "w1", warehouseCode: "MAIN", serial: "SN-000123", quantity: 1, expiryCorrected: false, state: "valid" },
  { kind: "serial", itemId: "i2", itemCode: "PHONE-X", warehouseId: "w1", warehouseCode: "MAIN", serial: "SN-000124", quantity: 1, expiryCorrected: false, state: "valid" },
];
const trace = { subject: { kind: "lot", id: "l1", itemId: "i1", itemCode: "MILK-1L", lotCode: "LOT-2026-001", manufacturedOn: "2026-11-01", expiresOn: "2026-12-20", registeredExpiresOn: "2026-12-20", expiryCorrected: false }, total: 3, items: [
  { entryId: "e1", sourceKind: "stock_document", sourceId: "d1", sourceNumber: "SR-0007", docType: 1, lineNo: 1, warehouseId: "w1", warehouseCode: "MAIN", direction: "in", quantity: 60, effectiveDate: "2026-11-20", recordedAtUtc: "2026-11-20T08:00:00Z", isReversal: false, sourceReversed: false },
  { entryId: "e2", sourceKind: "stock_document", sourceId: "d2", sourceNumber: "TR-0003", docType: 3, lineNo: 1, warehouseId: "w1", warehouseCode: "MAIN", direction: "out", quantity: 20.5, effectiveDate: "2026-11-25", recordedAtUtc: "2026-11-25T08:00:00Z", isReversal: false, sourceReversed: false },
  { entryId: "e3", sourceKind: "stock_document", sourceId: "d2", sourceNumber: "TR-0003", docType: 3, lineNo: 1, warehouseId: "w2", warehouseCode: "COLD", direction: "in", quantity: 20.5, effectiveDate: "2026-11-25", recordedAtUtc: "2026-11-25T08:00:00Z", isReversal: false, sourceReversed: false }] };

function install(page: Page, gate: boolean) {
  const ok = (r: Route, b: unknown, h: Record<string, string> = {}) => r.fulfill({ status: 200, contentType: "application/json", headers: { "access-control-allow-origin": "http://127.0.0.1:4173", "access-control-allow-credentials": "true", ...h }, body: JSON.stringify(b) });
  const items = gate ? [ITEM_PLAIN, ITEM_LOT, ITEM_SER] : [ITEM_PLAIN];
  return page.route(`${API}/**`, async (route) => {
    const u = new URL(route.request().url()); const p = u.pathname; const m = route.request().method();
    if (m !== "GET") return route.fallback();
    if (p === "/api/v1/company/stock-documents/capabilities" || p === "/api/v1/company/stocktakes/capabilities") return ok(route, caps);
    if (/\/(stock-documents|stocktakes|stock-balances)\/warehouses$/.test(p)) return ok(route, { warehouses: WH });
    if (/\/(stock-documents|stocktakes)\/items$/.test(p)) return ok(route, { items });
    if (p === "/api/v1/company/stock-balances/items") return ok(route, { items: [] });
    if (p === "/api/v1/company/stock-documents") return ok(route, { documents: [{ id: "d1", docType: 1, status: 1, number: null, documentDate: "2026-12-01", branchId: "b1", sourceWarehouseId: null, targetWarehouseId: "w1", reference: "PO-5521", lineCount: doc(gate).lines.length, revision: 1, createdAtUtc: "", updatedAtUtc: "" }], total: 1 });
    if (p === "/api/v1/company/stock-documents/d1") return ok(route, doc(gate));
    if (p === "/api/v1/company/stocktakes") return ok(route, { stocktakes: [{ id: "s1", status: 1, number: null, countDate: "2026-12-01", branchId: "b1", warehouseId: "w1", reference: "CNT-12", lineCount: stk(gate).lines.length, countedLines: 1, varianceLines: 1, revision: 1, createdAtUtc: "", updatedAtUtc: "" }], total: 1 });
    if (p === "/api/v1/company/stocktakes/s1") return ok(route, stk(gate));
    if (p === "/api/v1/company/stock-balances") return ok(route, { balances: [{ itemId: "i0", itemCode: "WIDGET", itemNameAr: "ودجت", itemNameEn: "Widget", groupId: "g", warehouseId: "w1", warehouseCode: "MAIN", warehouseNameAr: null, warehouseNameEn: null, baseUnitCode: "PCS", method: 1, quantity: 12, value: 120, averageUnitCost: 10 }], total: 1, totalValue: 120, asOf: null });
    if (p === "/api/v1/company/stock-tracking/settings") return ok(route, { expiringSoonDays: 30, revision: 2, isDefault: false }, { etag: '"2"' });
    if (p === "/api/v1/company/stock-tracking/balances") { const k = u.searchParams.get("kind"); const rows = k ? bal.filter((r) => r.kind === k) : bal; return ok(route, { items: rows, total: rows.length, expiringSoonDays: 30, operativeDate: "2026-12-09" }); }
    if (p === "/api/v1/company/stock-tracking/trace/lot") return ok(route, trace);
    return route.fallback();
  });
}
async function signedIn(page: Page, gate: boolean, perms: string[], lang: "en" | "ar") {
  const api = new MockApi("web");
  api.extraPermissions = perms;
  await api.install(page);
  await install(page, gate);
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  await page.locator(".auth-lang button").click();
  await page.getByLabel(E("login.user")).fill("amal");
  await page.getByLabel(E("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: E("login.submit") }).click();
  await page.getByRole("button", { name: "Amal Co" }).click();
  await expect(page.getByTestId("company-name")).toBeVisible();
  if (lang === "ar") await page.getByRole("button", { name: "العربية" }).click();
  await expect(page.locator("html")).toHaveAttribute("lang", lang);
  return api;
}
const BASE = ["company.stockdocs.view", "company.stocktake.view", "company.stockbalance.view"];
const TRACK = ["company.stocktracking.view", "company.stocktracking.configure"];
const results: unknown[] = [];
async function shot(page: Page, lang: string, w: number, h: number, name: string) {
  await page.waitForTimeout(300);
  await page.screenshot({ path: `${OUT}/${lang}-${w}x${h}-${name}.png` });
  const m = await page.evaluate(() => { const de = document.documentElement; const wide = [...document.querySelectorAll("main *")].filter((e) => { const r = e.getBoundingClientRect(); return r.width > 0 && (r.right > de.clientWidth + 1 || r.left < -1); }).length; return { htmlLang: de.lang, htmlDir: de.dir, dir: de.dir || document.body.dir, docScrollW: de.scrollWidth, docClientW: de.clientWidth, outsideViewport: wide }; });
  expect(m.htmlLang.slice(0, 2)).toBe(lang);
  expect(m.htmlDir).toBe(lang === "ar" ? "rtl" : "ltr");
  results.push({ lang, w, h, name, ...m });
}
for (const lang of ["en", "ar"] as const) for (const [w, h] of SIZES) for (const gate of [true, false]) {
  test(`${lang} ${w}x${h} ${gate ? "gate-on" : "gate-off"}`, async ({ browser }) => {
    test.setTimeout(240_000);
    const ctx = await browser.newContext({ ...desktop, deviceScaleFactor: 2, locale: "en-US", timezoneId: "UTC", reducedMotion: "reduce", viewport: { width: w, height: h } });
    const page = await ctx.newPage();
    const label = gate ? "gate-on" : "gate-off";
    await signedIn(page, gate, gate ? [...BASE, ...TRACK] : BASE, lang);
    const go = (hash: string) => page.evaluate((x) => { window.location.hash = x; }, hash);
    await go("#/inventory/stock-balances");
    if (gate) {
      await page.getByRole("tab", { name: catalog[lang]["stock.tracking_read.balances"]! }).click();
      await expect(page.getByTestId("stock-tracking-balances")).toBeVisible();
      await expect(page.getByTestId("tracking-expiry-settings").locator("input")).toBeVisible();
      await shot(page, lang, w, h, `balances-tracking-${label}`);
      await page.getByRole("button", { name: catalog[lang]["stock.tracking_read.trace"]! }).first().click();
      await expect(page.getByTestId("stock-tracking-trace")).toBeVisible();
      await shot(page, lang, w, h, `balances-trace-${label}`);
    } else {
      await expect(page.getByTestId("stockbal-tabs")).toBeVisible();
      await expect(page.getByRole("tab", { name: catalog[lang]["stock.tracking_read.balances"]! })).toHaveCount(0);
      await shot(page, lang, w, h, `balances-${label}`);
    }
    await go("#/inventory/stock-documents");
    await page.getByTestId("doc-d1").getByRole("button").first().click();
    await expect(page.getByTestId("stock-editor")).toBeVisible();
    if (gate) { await page.locator("#sd-tracking-0").click(); await expect(page.getByTestId("stock-tracking-row").first()).toBeVisible(); }
    await shot(page, lang, w, h, `stock-document-editor-${label}`);
    if (gate) { await page.locator("#sd-tracking-1").click(); await shot(page, lang, w, h, `stock-document-editor-serial-${label}`); }
    // keyboard reach of any horizontally scrolling region in the editor
    const scrollers = await page.evaluate(() => [...document.querySelectorAll("main *")].filter((e) => { const c = getComputedStyle(e); return (c.overflowX === "auto" || c.overflowX === "scroll") && e.scrollWidth > e.clientWidth + 1; }).map((e) => ({ tab: e.getAttribute("tabindex"), name: e.getAttribute("aria-label") ?? e.getAttribute("aria-labelledby"), cls: e.className })));
    results.push({ lang, w, h, name: `stock-document-editor-${label}-hscroll-regions`, scrollers });
    await go("#/inventory/stocktakes");
    await page.locator("tr").filter({ hasText: "CNT-12" }).getByRole("button").first().click();
    if (gate) { await page.locator("#stk-tracking-0").click(); await expect(page.locator("#stk-tracking-0")).toHaveAttribute("aria-expanded", "true");
      // D8: the stocktake panel sits below the table, inside the viewport, not clipped at the inline start
      const box = await page.getByTestId("stk-tracking-panel").boundingBox(); expect(box).not.toBeNull();
      expect(box!.x).toBeGreaterThanOrEqual(0); expect(box!.x + box!.width).toBeLessThanOrEqual(w + 1); results.push({ lang, w, h, name: "stocktake-panel-box", x: box!.x, width: box!.width });
      await page.getByTestId("stk-tracking-panel").scrollIntoViewIfNeeded(); await page.screenshot({ path: `${OUT}/${lang}-${w}x${h}-stocktake-panel-gate-on.png` }); }
    await shot(page, lang, w, h, `stocktake-editor-${label}`);
    await ctx.close();
  });
}
test.afterAll(() => writeFileSync(`${OUT}/measurements.json`, JSON.stringify(results, null, 1)));
