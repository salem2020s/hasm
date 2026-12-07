import { mkdirSync } from "node:fs";
import { join } from "node:path";
import { expect, test, type Page, type Route } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { API, MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, makeDeterministic, settle, type Locale } from "./capture";

/**
 * Tab strip hardening (Revision 4, slice R4-6) on the real commercial document editor (Web build of the shared Tabs): a 170 px strip (300 px before R4-7a: the editor lost its Document tab, so three short tabs need a narrower strip to overflow), End reaches the last tab with its label visible, the focus ring stays inside the strip,
 * the selection and typed input survive a resize, one roving tab stop, and a long single label wraps inside the strip instead of being clipped. Arabic RTL and English LTR at three sizes. Evidence for a reviewer to LOOK at; it approves nothing.
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;
const OUT_DIR = process.env.R46_SHOTS ?? join(__dirname, "../qa-artifacts/r4-6");
const VIEWS = [{ name: "1920x1080", width: 1920, height: 1080 }, { name: "1366x768", width: 1366, height: 768 }, { name: "960x600", width: 960, height: 600 }] as const;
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
  test.describe(`tab strip ${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });

    test("170 px strip: End reaches the last tab with its label visible; ring inside; selection and input kept across resize; one roving stop", async ({ page }) => {
      const writes: string[] = [];
      await enter(page, locale, t, writes);
      await page.locator("table.data-table").getByRole("button", { name: t("commdoc.view") }).first().click();
      const list = page.getByRole("tablist").first();
      await expect(list).toBeVisible();
      const tabs = list.getByRole("tab");
      const count = await tabs.count();
      expect(count).toBeGreaterThan(2);
      await page.addStyleTag({ content: ".tabs-root:has(> .tabs-strip) { max-width: 170px; }" });
      await tabs.first().click();
      const field = page.locator(".tab-panel:not([hidden]) textarea, .tab-panel:not([hidden]) input:not([readonly]):not([disabled])").first();
      await field.fill("r46-typed");
      expect(await list.evaluate((el) => el.scrollWidth > el.clientWidth), "fixture really overflows").toBe(true);
      await tabs.first().focus();
      await page.keyboard.press("End");
      const last = tabs.nth(count - 1);
      await expect(last).toBeFocused();
      await expect(last).toHaveAttribute("aria-selected", "true");
      const geo = () => page.evaluate(() => {
        const l = document.querySelector(".tabs")!.getBoundingClientRect();
        const a = document.querySelector(".tab.is-active")!.getBoundingClientRect();
        return { l: l.left, r: l.right, a: a.left, b: a.right, w: a.width };
      });
      const check = async (label: string) => {
        const g = await geo();
        const visible = Math.min(g.b, g.r) - Math.max(g.a, g.l);
        console.log(`R4-6 ${locale} ${vp.name} ${label} strip=${Math.round(g.l)}..${Math.round(g.r)} active=${Math.round(g.a)}..${Math.round(g.b)} visible=${Math.round(visible)}/${Math.round(g.w)}`);
        expect(visible, `${label}: the active tab is (at least partly) visible`).toBeGreaterThan(Math.min(g.w, 40));
        expect(g.a, `${label}: inside the strip start`).toBeGreaterThanOrEqual(g.l - 1);
        expect(g.b, `${label}: inside the strip end`).toBeLessThanOrEqual(g.r + 1);
      };
      await check("after End");
      expect(await list.locator('[role=tab][tabindex="0"]').count()).toBe(1);
      // resize the strip: the selected tab is brought back into view and stays selected
      await page.addStyleTag({ content: ".tabs-root:has(> .tabs-strip) { max-width: 130px; }" });
      await expect.poll(async () => { const g = await geo(); return g.a >= g.l - 1 && g.b <= g.r + 1; }).toBe(true);
      await check("after shrinking to 130");
      await expect(last).toHaveAttribute("aria-selected", "true");
      expect(await list.locator('[role=tab][tabindex="0"]').count()).toBe(1);
      await tabs.first().click();
      await expect(field).toHaveValue("r46-typed"); // typed input survives tab switches and the resize
      await tabs.first().focus();
      await page.keyboard.press("End");
      await expect(last).toBeFocused();
      expect(writes, "tab switches and resizes send nothing").toEqual([]);
      await page.addStyleTag({ content: ".tabs .tab { font-size: 1.15rem; }" });
      await expect.poll(async () => { const g = await geo(); return g.a >= g.l - 1 && g.b <= g.r + 1; }).toBe(true);
      await check("after increasing text size");
      await page.getByRole("button", { name: locale === "ar" ? "English" : "العربية", exact: true }).click();
      await expect(page.locator("html")).toHaveAttribute("dir", locale === "ar" ? "ltr" : "rtl");
      await expect(last).toHaveAttribute("aria-selected", "true");
      await expect.poll(async () => { const g = await geo(); return g.a >= g.l - 1 && g.b <= g.r + 1; }).toBe(true);
      await check("after changing direction");
      expect(await list.locator('[role=tab][tabindex="0"]').count()).toBe(1);
      await last.focus();
      await expect(last).toBeFocused();
      const fy = await page.evaluate(() => { const a = document.querySelector(".tab.is-active")!; const l = document.querySelector(".tabs")!; return a.getBoundingClientRect().bottom <= l.getBoundingClientRect().bottom + 1 && a.getBoundingClientRect().top >= l.getBoundingClientRect().top - 1; });
      expect(fy, "focus ring box lies inside the strip vertically").toBe(true);
      await page.evaluate(() => document.fonts?.ready);
      mkdirSync(OUT_DIR, { recursive: true });
      await settle(page, new MockApi("web"));
      await page.screenshot({ path: join(OUT_DIR, `${locale}-${vp.name}-strip300.png`), animations: "disabled", caret: "hide" });
    });

    test("a long single label wraps inside a 160 px strip instead of being clipped", async ({ page }) => {
      await enter(page, locale, t, []);
      await page.locator("table.data-table").getByRole("button", { name: t("commdoc.view") }).first().click();
      await expect(page.getByRole("tablist").first()).toBeVisible();
      await page.addStyleTag({ content: ".tabs-root:has(> .tabs-strip) { max-width: 160px; }" });
      const long = locale === "ar" ? "اسم تبويب طويل جدا يتجاوز عرض الشريط بالكامل" : "A very long single tab label that exceeds the whole strip";
      await page.getByRole("tab").first().evaluate((el, text) => { el.firstChild!.textContent = text; }, long);
      const r = await page.evaluate(() => {
        const l = document.querySelector(".tabs")!, a = document.querySelector(".tab")!;
        const lr = l.getBoundingClientRect(), ar = a.getBoundingClientRect();
        return { strip: lr.width, tab: ar.width, h: ar.height, clipped: ar.left < lr.left - 1 || ar.right > lr.right + 1 };
      });
      console.log(`R4-6 ${locale} ${vp.name} long-label strip=${Math.round(r.strip)} tab=${Math.round(r.tab)} height=${Math.round(r.h)}`);
      expect(r.tab).toBeLessThanOrEqual(r.strip + 1);
      expect(r.h).toBeGreaterThan(44); // more than one line
      expect(r.clipped).toBe(false);
      mkdirSync(OUT_DIR, { recursive: true });
      await page.screenshot({ path: join(OUT_DIR, `${locale}-${vp.name}-longlabel.png`), animations: "disabled", caret: "hide" });
    });
  });
}
