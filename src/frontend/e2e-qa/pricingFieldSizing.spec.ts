import { mkdirSync } from "node:fs";
import { join } from "node:path";
import { expect, test, type Page, type Route } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, OUT, WORKSPACE_VIEWPORTS, makeDeterministic, type Locale } from "./capture";

/**
 * Field size roles adopted on the pricing forms (Revision 4, R4-1 follow-up): rounding/margin policy, new price list and new customer group. Every select is checked with each of its options selected and the shown text measured; an init-script probe flags any `.field` of a visible `.field-row` that loses its layout box (D-431). Geometry in Arabic RTL and English LTR at 1920x1080,
 * 1366x768 and 960x600: roles keep code narrow and names wider (never one equal grid track), nothing is clipped or outside the window, no page-level horizontal scroll. Screenshots are
 * written to qa-artifacts/<locale>/<viewport>/pricing-fieldsize--*.png (synthetic mock data; not an approved baseline). Routes are mocked at the network boundary like the other QA specs.
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;
const stampU = "2026-06-01T00:00:00Z";
const policy = { version: 2, isDefault: false, priceDecimals: 2, moneyDecimals: 2, minMarginPercent: 10, marginAction: 2, listPrecedence: 2, discountPrecedence: 1, createdAtUtc: stampU };
const retail = { id: "l1", code: "RETAIL", nameAr: "قائمة التجزئة", nameEn: "Retail", priority: 5, currency: "JOD", validFrom: "2026-01-01", validTo: null, isActive: true, customerId: null, customerGroupId: null, revision: 3, updatedAtUtc: stampU };
const vip = { id: "cg1", code: "VIP", nameAr: "كبار العملاء", nameEn: "VIP", isActive: true, revision: 2, updatedAtUtc: stampU };
const can = { configure: true };

async function enter(page: Page, locale: Locale, t: (k: string) => string) {
  const api = new MockApi("web");
  api.extraPermissions = ["company.pricing.view", "company.items.view", "company.itemgroups.view", "company.units.view"];
  await makeDeterministic(page);
  await page.addInitScript(() => {
    const w = window as unknown as { __frViolations: string[] }; w.__frViolations = [];
    const check = () => document.querySelectorAll(".field-row").forEach((row) => {
      const rr = row.getBoundingClientRect(); if ((rr.width === 0 && rr.height === 0) || !(row as HTMLElement).offsetParent) return;
      row.querySelectorAll(":scope > .field").forEach((f) => { const r = f.getBoundingClientRect(); if ((r.width === 0 || r.height === 0) && getComputedStyle(f).display !== "none") w.__frViolations.push(`${(f.querySelector("[id]") as HTMLElement | null)?.id ?? f.className}: ${r.width}x${r.height}`); });
    });
    setInterval(check, 150);
    for (const ev of ["change", "input", "click"]) document.addEventListener(ev, () => requestAnimationFrame(() => requestAnimationFrame(check)), true);
  });
  await api.install(page);
  const cors = { "access-control-allow-origin": "http://127.0.0.1:4173", "access-control-allow-credentials": "true" };
  const ok = (route: Route, body: unknown) => route.fulfill({ status: 200, contentType: "application/json", headers: cors, body: JSON.stringify(body) });
  const at = (path: string, body: unknown) => page.route((u) => u.pathname === `/api/v1/company/${path}`, (route) => ok(route, body));
  await at("pricing/policy", { policy, can });
  await at("pricing/price-lists", { priceLists: [retail], can });
  await at("pricing/discounts", { discounts: [], can });
  await at("pricing/customer-groups", { customerGroups: [vip], can });
  await at("pricing/customer-assignments", { assignments: [], can });
  await at("inventory/units", { units: [], total: 0 });
  await at("inventory/groups", { groups: [], total: 0 });
  await at("inventory/items", { items: [], total: 0 });
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  if (locale === "en") { await page.locator(".auth-lang button").click(); await expect(page.locator("html")).toHaveAttribute("lang", "en"); }
  await page.getByLabel(t("login.user")).fill("amal");
  await page.getByLabel(t("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: t("login.submit") }).click();
  await page.getByRole("button", { name: COMPANY[locale] }).click();
  await expect(page.getByTestId("company-name")).toContainText(COMPANY[locale]);
  await page.evaluate(() => { window.location.hash = "#/company/pricing"; });
}

for (const locale of LOCALES) for (const vp of WORKSPACE_VIEWPORTS) {
  const t = (k: string): string => { const v = catalog[locale][k]; if (v === undefined) throw new Error(`missing catalog key ${k}`); return v; };
  test.describe(`pricing form field sizes ${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });
    const snap = async (page: Page, name: string, anchor: string) => {
      await page.locator(anchor).scrollIntoViewIfNeeded();
      await page.evaluate(() => document.fonts.ready.then(() => true));
      mkdirSync(join(OUT, locale, vp.name), { recursive: true });
      await page.screenshot({ path: join(OUT, locale, vp.name, `pricing-fieldsize--${name}.png`), animations: "disabled", caret: "hide" });
    };
    const check = async (page: Page, ids: string[]) => {
      const geo = await page.evaluate((list) => {
        const rem = parseFloat(getComputedStyle(document.documentElement).fontSize);
        return {
          scroll: document.documentElement.scrollWidth <= document.documentElement.clientWidth + 1,
          fields: list.map((id) => { const el = document.getElementById(id)!; const w = el.closest(".field")!.getBoundingClientRect(); const c = el.getBoundingClientRect(); return { id, x: w.x, r: w.right, w: w.width / rem, cw: c.width }; }),
          vw: window.innerWidth,
        };
      }, ids);
      expect(geo.scroll, "no horizontal page scroll").toBe(true);
      for (const f of geo.fields) {
        expect(f.x, `${f.id} starts inside the window`).toBeGreaterThanOrEqual(-0.5);
        expect(f.r, `${f.id} ends inside the window`).toBeLessThanOrEqual(geo.vw + 0.5);
        expect(f.cw, `${f.id} control is not collapsed`).toBeGreaterThan(50);
      }
      return Object.fromEntries(geo.fields.map((f) => [f.id, f]));
    };
    /** Selects every option of every <select> in `ids` TWICE in turn, asserts the shown text fits (canvas measure in the control's font) and that no sized row lost its layout box. */
    const selectsFit = async (page: Page, ids: string[]) => {
      for (const id of ids) {
        const values = await page.locator(`#${id} option`).evaluateAll((o) => (o as HTMLOptionElement[]).map((x) => x.value));
        for (const v of [...values, ...values]) {
          await page.locator(`#${id}`).selectOption(v);
          const fit = await page.evaluate((i) => {
            const el = document.getElementById(i) as HTMLSelectElement; const cs = getComputedStyle(el); const ctx = document.createElement("canvas").getContext("2d")!;
            ctx.font = `${cs.fontStyle} ${cs.fontWeight} ${cs.fontSize} ${cs.fontFamily}`;
            const text = el.selectedOptions[0]?.text ?? "";
            return { text, need: ctx.measureText(text).width, have: el.clientWidth - parseFloat(cs.paddingLeft) - parseFloat(cs.paddingRight) };
          }, id);
          expect(fit.need, `${id} option "${fit.text}" fits (needs ${Math.round(fit.need)}px, has ${Math.round(fit.have)}px)`).toBeLessThanOrEqual(fit.have + 0.5);
        }
      }
    };
    const noCollapse = async (page: Page) => {
      await page.waitForTimeout(400);
      expect(await page.evaluate(() => (window as unknown as { __frViolations: string[] }).__frViolations), "no sized field row lost its layout box").toEqual([]);
    };
    const openTab = (page: Page, key: string) => page.getByRole("tab", { name: new RegExp(`^${t(key)}`) }).click();

    test("policy form", async ({ page }) => {
      await enter(page, locale, t);
      await page.getByTestId("pricing-policy-form").waitFor();
      const g = await check(page, ["pp-price-decimals", "pp-money-decimals", "pp-margin", "pp-action", "pp-list", "pp-discount"]);
      expect(g["pp-margin"]!.w, "number field within the S role").toBeLessThanOrEqual(13.01);
      await selectsFit(page, ["pp-action", "pp-list", "pp-discount"]);
      await noCollapse(page);
      await snap(page, "policy", "#pp-discount");
    });

    test("price list and customer group forms", async ({ page }) => {
      await enter(page, locale, t);
      await openTab(page, "pricing.tab.lists");
      await page.getByTestId("pricing-list-create").waitFor();
      const g = await check(page, ["pl-code", "pl-name-ar", "pl-name-en", "pl-priority", "pl-currency", "pl-from", "pl-to"]);
      expect(g["pl-code"]!.w, "code within the S role").toBeLessThanOrEqual(13.01);
      expect(g["pl-name-en"]!.w, "name wider than code").toBeGreaterThan(g["pl-code"]!.w);
      await page.locator("#pl-code").fill("X1"); await page.locator("#pl-name-ar").fill("اسم"); await page.locator("#pl-currency").fill("JOD");
      await noCollapse(page);
      await snap(page, "list", "#pl-to");
      await openTab(page, "pricing.tab.groups");
      await page.getByTestId("pricing-group-create").waitFor();
      await check(page, ["cg-code", "cg-name-ar", "cg-name-en"]);
      await noCollapse(page);
      await snap(page, "group", "#cg-name-en");
    });

    /** UI Wave 2 A5 (G6): the quote form's item picker wrapper carries the L role and no field of the tab is without a role. */
    test("quote item picker has a role (G6)", async ({ page }) => {
      await enter(page, locale, t);
      await openTab(page, "pricing.tab.quote");
      await page.getByTestId("pricing-quote-form").waitFor();
      const m = await page.evaluate(() => {
        const rem = parseFloat(getComputedStyle(document.documentElement).fontSize);
        const w = document.querySelector("[data-testid=pq-item-picker]") as HTMLElement;
        const fields = Array.from(document.querySelectorAll("#content .field"));
        return { role: w.getAttribute("data-field-size"), wRem: w.getBoundingClientRect().width / rem, right: w.getBoundingClientRect().right, left: w.getBoundingClientRect().left, vw: window.innerWidth,
          unroledFields: fields.filter((f) => !f.hasAttribute("data-field-size")).length, scroll: document.documentElement.scrollWidth <= document.documentElement.clientWidth + 1 };
      });
      await snap(page, "quote", "#pq-item-list");
      expect(m.role).toBe("l");
      expect(m.wRem, "picker wrapper within the L role (16..30 rem)").toBeGreaterThanOrEqual(15.9);
      expect(m.wRem).toBeLessThanOrEqual(30.01);
      expect(m.unroledFields, "no field of the quote tab is without a role").toBe(0);
      expect(m.left).toBeGreaterThanOrEqual(-0.5); expect(m.right).toBeLessThanOrEqual(m.vw + 0.5); expect(m.scroll).toBe(true);
    });
  });
}
