import { mkdirSync } from "node:fs";
import { join } from "node:path";
import { expect, test, type Page, type Route } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, OUT, WORKSPACE_VIEWPORTS, makeDeterministic, type Locale } from "./capture";

/**
 * Field size roles adopted on the tax configuration forms (Revision 4, R4-1 follow-up): new tax, add rate, tax class and rounding policy forms (the tax rule form is NOT adopted: with a sized field row there, Chromium left the row without layout after the tax select changed twice, see D-431). Every select is checked with each of its options selected (the longest UI texts included, e.g. the default rounding mode) so no shown value is clipped. Geometry in Arabic RTL and English LTR at 1920x1080,
 * 1366x768 and 960x600: roles keep code narrow and names wider (never one equal grid track), nothing is clipped or outside the window, no page-level horizontal scroll. Screenshots are
 * written to qa-artifacts/<locale>/<viewport>/tax-fieldsize--*.png (synthetic mock data; not an approved baseline). Routes are mocked at the network boundary like the other QA specs.
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;
const vat = { id: "t1", code: "VAT", nameAr: "ضريبة القيمة المضافة", nameEn: "VAT", isActive: true, revision: 2, updatedAtUtc: "2026-01-01T00:00:00Z", rates: [{ effectiveFrom: "2020-01-01", treatment: 1, ratePercent: 15 }] };
const drinks = { ...vat, id: "t2", code: "DRK", nameAr: "ضريبة المشروبات المحلاة", nameEn: "Sweetened drinks tax", revision: 1, rates: [] };
const food = { id: "k1", kind: 1, code: "FOOD", nameAr: "غذاء", nameEn: "Food", isActive: true, revision: 1 };
const exporter = { id: "k2", kind: 2, code: "EXPORTER", nameAr: "مصدّر للأسواق الخارجية", nameEn: "Exporter to foreign markets", isActive: true, revision: 1 };
const rule = { id: "r1", documentType: "sales_invoice", operation: "sale", itemClassId: "k1", partyClassId: null, taxId: "t1", priority: 10, includesTaxIds: [], validFrom: "2026-01-01", validTo: null, isActive: true, treatmentOverride: null, revision: 3 };
const can = { configure: true };

async function enter(page: Page, locale: Locale, t: (k: string) => string) {
  const api = new MockApi("web");
  api.extraPermissions = ["company.tax.view"];
  await makeDeterministic(page);
  await api.install(page);
  const cors = { "access-control-allow-origin": "http://127.0.0.1:4173", "access-control-allow-credentials": "true" };
  const ok = (route: Route, body: unknown) => route.fulfill({ status: 200, contentType: "application/json", headers: cors, body: JSON.stringify(body) });
  const at = (path: string, body: unknown) => page.route((u) => u.pathname === `/api/v1/company/taxes${path}`, (route) => ok(route, body));
  await at("", { taxes: [vat, drinks], can });
  await at("/classes", { classes: [food, exporter], can });
  await at("/rules", { rules: [rule], can });
  await at("/policy", { policy: { configured: false }, can });
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  if (locale === "en") { await page.locator(".auth-lang button").click(); await expect(page.locator("html")).toHaveAttribute("lang", "en"); }
  await page.getByLabel(t("login.user")).fill("amal");
  await page.getByLabel(t("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: t("login.submit") }).click();
  await page.getByRole("button", { name: COMPANY[locale] }).click();
  await expect(page.getByTestId("company-name")).toContainText(COMPANY[locale]);
  await page.evaluate(() => { window.location.hash = "#/company/taxes"; });
}

for (const locale of LOCALES) for (const vp of WORKSPACE_VIEWPORTS) {
  const t = (k: string): string => { const v = catalog[locale][k]; if (v === undefined) throw new Error(`missing catalog key ${k}`); return v; };
  test.describe(`tax form field sizes ${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });
    const snap = async (page: Page, name: string, anchor: string) => {
      await page.locator(anchor).scrollIntoViewIfNeeded();
      await page.evaluate(() => document.fonts.ready.then(() => true));
      mkdirSync(join(OUT, locale, vp.name), { recursive: true });
      await page.screenshot({ path: join(OUT, locale, vp.name, `tax-fieldsize--${name}.png`), animations: "disabled", caret: "hide" });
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
    /** Selects every option of every <select> in `ids` in turn and asserts the shown text fits the control (canvas measure in the control's own font). */
    const selectsFit = async (page: Page, ids: string[]) => {
      if (process.env.PROBE) await page.addStyleTag({ content: process.env.PROBE });
      for (const id of ids) {
        const values = await page.locator(`#${id} option`).evaluateAll((o) => (o as HTMLOptionElement[]).map((x) => x.value));
        for (const v of values) {
          await page.locator(`#${id}`).selectOption(v);
                    const fit = await page.evaluate((i) => {
            const el = document.getElementById(i) as HTMLSelectElement; const cs = getComputedStyle(el); const ctx = document.createElement("canvas").getContext("2d")!;
            ctx.font = `${cs.fontStyle} ${cs.fontWeight} ${cs.fontSize} ${cs.fontFamily}`;
            const text = el.selectedOptions[0]?.text ?? "";
            return { text, need: ctx.measureText(text).width, have: el.clientWidth - parseFloat(cs.paddingLeft) - parseFloat(cs.paddingRight) };
          }, id);
          expect(fit.need, `${id} option "${fit.text}" fits (needs ${Math.round(fit.need)}px, has ${Math.round(fit.have)}px)`).toBeLessThanOrEqual(fit.have + 0.5);
        }
        await page.locator(`#${id}`).selectOption({ index: 0 });
      }
    };
    const openTab = (page: Page, key: string) => page.getByRole("tab", { name: new RegExp(`^${t(key)}`) }).click();

    test("new tax and class forms", async ({ page }) => {
      await enter(page, locale, t);
      await page.getByTestId("tax-create").waitFor();
      const g = await check(page, ["tax-code", "tax-name-ar", "tax-name-en"]);
      expect(g["tax-code"]!.w, "code within the S role").toBeLessThanOrEqual(13.01);
      expect(g["tax-name-en"]!.w, "name wider than code").toBeGreaterThan(g["tax-code"]!.w);
      await snap(page, "tax-create", "#tax-name-en");
      await page.getByTestId("tax-row-VAT").getByRole("button", { name: t("tax.rates") }).click();
      await page.getByTestId("tax-add-rate").waitFor();
      const r = await check(page, ["tax-rate-from", "tax-rate-treatment", "tax-rate-percent"]);
      await selectsFit(page, ["tax-rate-treatment"]);
      expect(r["tax-rate-percent"]!.w, "percent within the XS role").toBeLessThanOrEqual(8.01);
      await snap(page, "add-rate", "#tax-rate-percent");
      await openTab(page, "tax.tab.classes");
      await page.getByTestId("tax-class-create").waitFor();
      await check(page, ["tax-class-kind", "tax-class-code", "tax-class-name-ar", "tax-class-name-en"]);
      await selectsFit(page, ["tax-class-kind"]);
      await snap(page, "class-create", "#tax-class-name-en");
    });

    test("rounding policy form (default long mode text)", async ({ page }) => {
      await enter(page, locale, t);
      await openTab(page, "tax.tab.policy");
      await page.getByTestId("tax-policy-form").waitFor();
      await expect(page.locator("#tax-policy-mode")).toHaveValue("1");   // no policy configured: the form DEFAULT is the longest mode text
      await check(page, ["tax-policy-decimals", "tax-policy-mode", "tax-policy-level"]);
      await selectsFit(page, ["tax-policy-mode", "tax-policy-level"]);
      await snap(page, "policy-form", "#tax-policy-level");
    });
  });
}
