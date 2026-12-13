import { mkdirSync } from "node:fs";
import { join } from "node:path";
import { expect, test, type Page, type Route } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { API, MockApi, PASSWORD } from "../e2e/mockApi";
import { expectFirstLineAboveBar, expectLineRowFits } from "./workbookHeader";
import { LOCALES, makeDeterministic, settle, type Locale } from "./capture";

/**
 * Sealed commercial summary (Revision 4, slice R4-2): the server-sealed net, tax and gross stay visible from the Lines tab (zero return trips to Document) with the exact server values, a real minus sign and
 * every stored digit. Arabic RTL and English LTR at 1366x768 and 960x600. Evidence for a reviewer to LOOK at; it approves nothing. Screenshots are written outside qa-artifacts (R42_SHOTS overrides).
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;
const OUT_DIR = process.env.R42_SHOTS ?? join(__dirname, "../qa-artifacts/r4-2");
const VIEWS = [{ name: "1366x768", width: 1366, height: 768 }, { name: "960x600", width: 960, height: 600 }] as const;
const MINUS = "−";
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

for (const locale of LOCALES) for (const vp of VIEWS) {
  const t = (k: string): string => { const v = catalog[locale][k]; if (v === undefined) throw new Error(`missing catalog key ${k}`); return v; };
  test.describe(`sealed summary ${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });

    test("the sealed net, tax and gross are visible from Lines with the exact server values; tab switches send nothing", async ({ page }) => {
      const writes: string[] = [];
      const api = await enter(page, locale, t, writes);
      await page.locator("table.data-table").getByRole("button", { name: t("commdoc.view") }).first().click();
      const totals = page.getByTestId("totals");
      await expect(totals).toBeVisible();
      await page.getByRole("tab", { name: new RegExp(`^${t("commdoc.tab.lines")}`) }).click();
      await expect(page.getByRole("tab", { name: new RegExp(`^${t("commdoc.tab.lines")}`) })).toHaveAttribute("aria-selected", "true");
      await expect(totals).toBeInViewport();
      await expect(page.getByTestId("line-net-0")).toBeInViewport();
      await expect(page.getByTestId("total-net")).toHaveText(`${MINUS}1,234.5000`);
      await expect(page.getByTestId("total-tax")).toHaveText(`${MINUS}197.5200`);
      await expect(page.getByTestId("total-gross")).toHaveText(`${MINUS}1,432.0200`);
      await expect(page.getByTestId("line-net-0")).toHaveText(`${MINUS}1,234,567.123456`);
      await expect(totals).toContainText("USD");
      await expect(page.locator("html")).toHaveAttribute("dir", locale === "ar" ? "rtl" : "ltr");
      // the action row is sticky above the workspace footer (shared journal pattern): Save and Cancel are on screen from Lines at every size, next to the summary
      const box = async (id: string) => page.getByTestId(id).boundingBox();
      for (const name of [t("inv.cancel"), t("inv.save")]) await expect(page.getByTestId("commercial-actions").getByRole("button", { name })).toBeInViewport();
      await expect(page.getByTestId("totals-caption")).toBeVisible();
      const bar = (await box("totals"))!, actions = (await box("commercial-actions"))!;
      console.log(`R4-2 ${locale} ${vp.name} summary-height=${Math.round(bar.height)} actions-bottom=${Math.round(actions.y + actions.height)} window=${vp.height}`);
      expect(actions.y + actions.height).toBeLessThanOrEqual(vp.height);
      // A4 (RM-7c-7): at first paint (scroll 0) a COMPLETE first line row sits above the action bar at every size incl. 960x600, with the sealed summary still shown in full.
      expect(await page.evaluate(() => window.scrollY), "scroll 0").toBe(0);
      await expectFirstLineAboveBar(page, "line-0", "commercial-actions", `sealed ${locale} ${vp.name}`);
      // M-1: and horizontally complete (Remove and quantity inside the wrapper, no inner scroll); the wide layouts stay table rows, only 960x600 without tools uses the card row
      expect(await expectLineRowFits(page, "line-0", `sealed ${locale} ${vp.name}`, vp.height === 600 ? 192 : 60), "layout by size").toBe(vp.height === 600 ? "grid" : "table-row");
      await settle(page, api);
      mkdirSync(OUT_DIR, { recursive: true });
      await page.screenshot({ path: join(OUT_DIR, `${locale}-${vp.name}.png`), animations: "disabled", caret: "hide" });
      await page.getByRole("tab", { name: new RegExp(`^${t("commdoc.tab.history")}`) }).click();
      if (vp.height === 600) await page.getByTestId("record-head-toggle").click();
      await expect(page.locator("#cd-date")).toBeInViewport();   // R4-7a: the header (identity) stays on screen from every tab
      await page.getByRole("tab", { name: new RegExp(`^${t("commdoc.tab.lines")}`) }).click();
      await expect(page.getByTestId("total-gross")).toHaveText(`${MINUS}1,432.0200`);
      expect(writes, "tab switches send no write").toEqual([]);
    });

    test("M3: with the calculator docked, Tab from Document date to the opened Note leaves the focused Note above the sticky Save/Cancel row", async ({ page }) => {
      const writes: string[] = [];
      await enter(page, locale, t, writes);
      await page.locator("table.data-table").getByRole("button", { name: t("commdoc.view") }).first().click();
      await expect(page.getByTestId("totals")).toBeVisible();
      await page.getByTestId("view-menu-button").click();
      await page.getByTestId("view-menu-calculator").click();
      await expect(page.getByTestId("calculator")).toBeVisible();
      if (vp.height === 600) await page.getByTestId("record-head-toggle").click();
      await page.getByTestId("note-disclosure").locator("summary").click();   // the Note is a disclosure (R4-7a): open it, then reach its field by keyboard
      await page.locator("#cd-date").focus();
      for (let i = 0; i < 8 && (await page.evaluate(() => document.activeElement?.id)) !== "cd-note"; i++) await page.keyboard.press("Tab");
      expect(await page.evaluate(() => document.activeElement?.id)).toBe("cd-note");
      const r = await page.evaluate(() => {
        const f = document.activeElement!.getBoundingClientRect(), b = document.querySelector("[data-testid=commercial-actions]")!.getBoundingClientRect();
        return { bottom: f.bottom, barTop: b.top };
      });
      expect(r.bottom, "focused Note must end above the sticky action row").toBeLessThanOrEqual(r.barTop + 1);
      await expect(page.getByTestId("commercial-actions").getByRole("button", { name: t("inv.cancel") })).toBeInViewport();
    });
  });
}
