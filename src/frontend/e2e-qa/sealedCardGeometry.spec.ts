import { mkdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { expect, test, type Page, type Route } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { API, MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, makeDeterministic, settle, type Locale } from "./capture";

/**
 * UI Wave 2 follow-up L-10 (geometry probe): the card layout of a sealed document (the one-line table does not fit) must keep identical bounding boxes when the CSS is deduplicated. It records every cell, label and button
 * box of the lines wrapper per width and locale. Sealed commercial summary (Revision 4, slice R4-2): the server-sealed net, tax and gross stay visible from the Lines tab (zero return trips to Document) with the exact server values, a real minus sign and
 * every stored digit. Arabic RTL and English LTR at 1366x768 and 960x600. Evidence for a reviewer to LOOK at; it approves nothing. Screenshots are written outside qa-artifacts (R42_SHOTS overrides).
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;
const OUT_DIR = process.env.W2F_BOXES;   // set it to write the box dump (JSON) for a before/after diff; unset, the spec only asserts the layout mode per width
// Widths sweep the sealed card-layout band (lines wrapper 42.9rem..47.85rem) and its neighbours; 960x600, 1366x768 and 1920x1080 are the approved sizes.
const WIDTHS = [560, 640, 700, 760, 800, 860, 900, 960, 1000, 1100, 1366, 1920] as const;
const STAMP = "2026-03-05T08:00:00Z";
const DOC_ID = "00000004-2222-3333-4444-555555555555";
const DOC = { id: DOC_ID, docType: "commercial_test", branchId: "b1", partyId: "p1", currency: "USD", documentDate: "2026-03-05", mode: 1, status: 3, note: null, submittedBy: null, lastEditedBy: "u1", officialNumber: "2026-000004",
  approvedBy: "u2", approvedAtUtc: STAMP, sealedAtUtc: STAMP, exchangeRate: 1, totalNet: -1234.5, totalTax: -197.52, totalGross: -1432.02, revision: 3, createdBy: "u1", createdAtUtc: STAMP, updatedAtUtc: STAMP, replayed: false,
  lines: [{ lineNo: 1, itemId: "i1", unitId: "u1", quantity: 2, warehouseId: null, lineNet: -1234567.123456, pricingHash: "a".repeat(64) }], events: [{ kind: 1, fromStatus: null, toStatus: 1, revision: 1, actorUserId: "u1", reason: null, atUtc: STAMP }] };

async function enter(page: Page, locale: Locale, t: (k: string) => string, writes: string[]) {
  const api = new MockApi("web");
  api.extraPermissions = ["company.commercialdocs.view", "company.commercialdocs.update"];
  await makeDeterministic(page);
  await api.install(page);
  const cors = { "access-control-allow-origin": "http://127.0.0.1:4173", "access-control-allow-credentials": "true" };
  const ok = (route: Route, body: unknown) => route.fulfill({ status: 200, contentType: "application/json", headers: cors, body: JSON.stringify(body) });
  await page.route((u) => u.pathname.startsWith("/api/v1/company/commercial-documents"), (route) => {
    const req = route.request();
    if (req.method() !== "GET" && req.method() !== "OPTIONS") writes.push(`${req.method()} ${req.url()}`);
    const path = new URL(req.url()).pathname;
    if (path.endsWith("/types")) return ok(route, { types: ["commercial_test"], linkPairs: [], shortCloseTypes: [] });
    if (path.endsWith("/approvals")) return ok(route, { plan: [], decisions: [] });
    if (path.endsWith("/links")) return ok(route, { links: [] });
    if (path.endsWith("/short-closes")) return ok(route, { shortCloses: [] });
    if (path.endsWith("/line-quantities")) return ok(route, { lines: [] });
    return path.endsWith(DOC_ID) ? ok(route, DOC) : ok(route, { documents: [DOC], total: 1 });
  });
  await page.route(`${API}/api/v1/company/pricing/policy`, (route) => ok(route, { policy: { version: 1, isDefault: false, priceDecimals: 4, moneyDecimals: 2, minMarginPercent: null, marginAction: 1, listPrecedence: 1, discountPrecedence: 1, createdAtUtc: null }, can: { configure: false } }));
  await page.route(`${API}/api/v1/company/taxes/policy`, (route) => ok(route, { policy: { configured: true, version: 1, moneyDecimals: 4, mode: 1, level: 1 }, can: { configure: false } }));
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  if (locale === "en") { await page.locator(".auth-lang button").click(); await expect(page.locator("html")).toHaveAttribute("lang", "en"); }
  await page.getByLabel(t("login.user")).fill("amal");
  await page.getByLabel(t("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: t("login.submit") }).click();
  await page.getByRole("button", { name: COMPANY[locale] }).click();
  await expect(page.getByTestId("company-name")).toContainText(COMPANY[locale]);
  await page.evaluate(() => { window.location.hash = "#/commercial/documents"; });
  return api;
}


for (const locale of LOCALES) {
  const t = (k: string): string => { const v = catalog[locale][k]; if (v === undefined) throw new Error(`missing catalog key ${k}`); return v; };
  test.describe(`sealed card geometry ${locale}`, () => {
    test("F-5: quantities show all digits and the sign without page overflow", async ({ page }) => {
      const writes: string[] = [];
      await page.setViewportSize({ width: 1366, height: 768 });
      const api = await enter(page, locale, t, writes);
      await page.locator("table.data-table").getByRole("button", { name: t("commdoc.view") }).first().click();
      await page.getByRole("tab", { name: new RegExp(`^${t("commdoc.tab.lines")}`) }).click();
      await page.getByTestId("view-menu-button").click();
      await page.getByTestId("view-menu-calculator").click();
      await expect(page.getByTestId("calculator")).toBeVisible();
      const quantity = page.locator("#cd-qty-0");
      const measure = () => quantity.evaluate((node: HTMLInputElement) => {
        const style = getComputedStyle(node);
        const context = document.createElement("canvas").getContext("2d")!;
        context.font = `${style.fontSize} ${style.fontFamily}`;
        const textWidth = context.measureText(node.value).width;
        const padding = parseFloat(style.paddingLeft) + parseFloat(style.paddingRight);
        return { input: node.clientWidth, needed: textWidth + padding, direction: style.direction, horizontalScroll: node.scrollLeft };
      });
      const reads = [];
      for (const [width, height] of [[1920, 1080], [1366, 768], [960, 600]] as const) {
        await page.setViewportSize({ width, height });
        await settle(page, api);
        await quantity.fill("2.125");
        const short = await measure();
        expect(short.input).toBeGreaterThanOrEqual(short.needed);
        const value = "-123456789012.1234567890";
        await quantity.fill(value);
        await quantity.press("End");
        await expect(quantity).toBeFocused();
        await expect(quantity).toHaveValue(value);
        const long = await measure();
        expect(long.direction).toBe("ltr");
        expect(long.input).toBeGreaterThanOrEqual(long.needed);
        expect(long.horizontalScroll).toBe(0);
        expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(width + 1);
        reads.push({ width, height, short, long });
      }
      console.log("F5", JSON.stringify({ locale, reads }));
      expect(writes).toEqual([]);
    });

    for (const calc of [false, true]) test(`boxes of the sealed lines wrapper across widths${calc ? " with the calculator docked" : ""}`, async ({ page }) => {
      const dump: Record<string, unknown> = {};
      await page.setViewportSize({ width: 1366, height: 768 });
      const api = await enter(page, locale, t, []);
      await page.locator("table.data-table").getByRole("button", { name: t("commdoc.view") }).first().click();
      await page.getByRole("tab", { name: new RegExp(`^${t("commdoc.tab.lines")}`) }).click();
      await expect(page.getByTestId("line-0")).toBeVisible();
      if (calc) { await page.getByTestId("view-menu-button").click(); await page.getByTestId("view-menu-calculator").click(); await expect(page.getByTestId("calculator")).toBeVisible(); }
      for (const width of WIDTHS) {
        await page.setViewportSize({ width, height: 768 });
        await settle(page, api);
        const r = await page.evaluate(() => {
          const wrap = document.querySelector(".commercial-lines-wrap")!;
          const q = (e: Element) => { const b = e.getBoundingClientRect(); return [Math.round(b.x * 100) / 100, Math.round(b.y * 100) / 100, Math.round(b.width * 100) / 100, Math.round(b.height * 100) / 100]; };
          const boxes = [...wrap.querySelectorAll("table, thead, tbody, tr, th, td, label, button, input, select, .commercial-line-label")].map((e, i) => [`${i}:${e.tagName}.${(e as HTMLElement).className}`, q(e), getComputedStyle(e).display]);
          return { wrapWidth: wrap.getBoundingClientRect().width, rowDisplay: getComputedStyle(document.querySelector("[data-testid=line-0]")!).display, boxes };
        });
        dump[String(width)] = r;
        const rem = r.wrapWidth / 16;
        if (rem > 27 && rem < 42.9) expect(r.rowDisplay, `${locale} ${width} card layout below 42.9rem`).toBe("grid");
        if (rem > 42.95 && rem < 47.8) expect(r.rowDisplay, `${locale} ${width} sealed card layout inside the band`).toBe("grid");
        if (rem > 47.9) expect(r.rowDisplay, `${locale} ${width} table row above the band`).toBe("table-row");
      }
      if (OUT_DIR) { mkdirSync(OUT_DIR, { recursive: true }); writeFileSync(join(OUT_DIR, `${locale}${calc ? "-calc" : ""}.json`), JSON.stringify(dump, null, 1)); }
    });
  });
}
