import { mkdirSync } from "node:fs";
import { join } from "node:path";
import { expect, test, type Page, type Route } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, OUT, WORKSPACE_VIEWPORTS, makeDeterministic, type Locale } from "./capture";

/**
 * Field size roles adopted on the inventory master forms (Revision 4, R4-1 follow-up): item editor (General tab) and item group editor. Geometry in Arabic RTL and English LTR at 1920x1080,
 * 1366x768 and 960x600: roles keep code narrow and names wider (never one equal grid track), nothing is clipped or outside the window, no page-level horizontal scroll. Screenshots are
 * written to qa-artifacts/<locale>/<viewport>/inventory-fieldsize--*.png (synthetic mock data; not an approved baseline). Routes are mocked at the network boundary like the other QA specs.
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;
const stamp = { createdAtUtc: "2026-01-01T00:00:00Z", updatedAtUtc: "2026-01-01T00:00:00Z" };
const GROUPS = [
  { id: "g1", code: "FOOD", nameAr: "أغذية", nameEn: "Food", parentId: null, valuation: 1, effectiveValuation: 1, isActive: true, revision: 1, ...stamp },
  { id: "g2", code: "FRUIT", nameAr: "فواكه", nameEn: "Fruit", parentId: "g1", valuation: null, effectiveValuation: 1, isActive: true, revision: 1, ...stamp },
];
const UNITS = [{ id: "u1", code: "PCS", nameAr: "قطعة", nameEn: "Piece", decimals: 0, isActive: true, revision: 1, ...stamp }];
const ITEM = { id: "i1", code: "ITM-000001", nameAr: "تفاح", nameEn: "Apple", itemType: 1, groupId: "g2", baseUnitId: "u1", purchaseUnitId: null, salesUnitId: null, isLot: false, isSerial: false, hasExpiry: false, notes: null, isActive: true, revision: 1, effectiveValuation: 1, alternateUnits: [], ...stamp };
const CAPS = { unitsView: true, unitsCreate: true, unitsUpdate: true, unitsActivate: true, groupsView: true, groupsCreate: true, groupsUpdate: true, groupsActivate: true, itemsView: true, itemsCreate: true, itemsUpdate: true, itemsActivate: true, barcodesCreate: true, barcodesActivate: true, settingsView: true, settingsConfigure: true };

async function enter(page: Page, locale: Locale, t: (k: string) => string, hash: string) {
  const api = new MockApi("web");
  api.extraPermissions = ["company.items.view", "company.itemgroups.view", "company.units.view"];
  await makeDeterministic(page);
  await api.install(page);
  const cors = { "access-control-allow-origin": "http://127.0.0.1:4173", "access-control-allow-credentials": "true" };
  const ok = (route: Route, body: unknown) => route.fulfill({ status: 200, contentType: "application/json", headers: cors, body: JSON.stringify(body) });
  const at = (path: string, body: unknown) => page.route((u) => u.pathname === `/api/v1/company/inventory/${path}`, (route) => ok(route, body));
  await at("capabilities", CAPS);
  await at("settings", { defaultValuation: 1, revision: 1 });
  await at("groups", { groups: GROUPS, total: GROUPS.length });
  await at("units", { units: UNITS, total: UNITS.length });
  await at("items", { items: [ITEM], total: 1 });
  await at("items/i1", ITEM);
  await at("items/i1/barcodes", { barcodes: [] });
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  if (locale === "en") { await page.locator(".auth-lang button").click(); await expect(page.locator("html")).toHaveAttribute("lang", "en"); }
  await page.getByLabel(t("login.user")).fill("amal");
  await page.getByLabel(t("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: t("login.submit") }).click();
  await page.getByRole("button", { name: COMPANY[locale] }).click();
  await expect(page.getByTestId("company-name")).toContainText(COMPANY[locale]);
  await page.evaluate((h) => { window.location.hash = h; }, hash);
}

for (const locale of LOCALES) for (const vp of WORKSPACE_VIEWPORTS) {
  const t = (k: string): string => { const v = catalog[locale][k]; if (v === undefined) throw new Error(`missing catalog key ${k}`); return v; };
  test.describe(`inventory master field sizes ${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });
    const snap = async (page: Page, name: string) => {
      await page.evaluate(() => document.fonts.ready.then(() => true));
      mkdirSync(join(OUT, locale, vp.name), { recursive: true });
      await page.screenshot({ path: join(OUT, locale, vp.name, `inventory-fieldsize--${name}.png`), animations: "disabled", caret: "hide" });
    };
    const check = async (page: Page, ids: string[]) => {
      const geo = await page.evaluate((list) => {
        // The value text of an input is measured with a canvas in the control's own font (an input's scrollWidth does not reveal overflowing value text in Chromium).
        const textFits = (el: HTMLElement) => {
          if (el.tagName !== "INPUT") return true;
          const cs = getComputedStyle(el); const ctx = document.createElement("canvas").getContext("2d")!;
          ctx.font = `${cs.fontStyle} ${cs.fontWeight} ${cs.fontSize} ${cs.fontFamily}`;
          const w = ctx.measureText((el as HTMLInputElement).value).width;
          return w <= el.clientWidth - parseFloat(cs.paddingLeft) - parseFloat(cs.paddingRight) + 0.5;
        };
        const rem = parseFloat(getComputedStyle(document.documentElement).fontSize);
        return {
          scroll: document.documentElement.scrollWidth <= document.documentElement.clientWidth + 1,
          fields: list.map((id) => { const el = document.getElementById(id)!; const w = el.closest(".field")!.getBoundingClientRect(); const c = el.getBoundingClientRect(); return { id, x: w.x, r: w.right, w: w.width / rem, cw: c.width, ch: c.height, fits: textFits(el) }; }),
          vw: window.innerWidth,
        };
      }, ids);
      expect(geo.scroll, "no horizontal page scroll").toBe(true);
      for (const f of geo.fields) {
        expect(f.x, `${f.id} starts inside the window`).toBeGreaterThanOrEqual(-0.5);
        expect(f.r, `${f.id} ends inside the window`).toBeLessThanOrEqual(geo.vw + 0.5);
        expect(f.cw, `${f.id} control is not collapsed`).toBeGreaterThan(60);
        expect(f.fits, `${f.id} value text is not clipped`).toBe(true);
      }
      const byId = Object.fromEntries(geo.fields.map((f) => [f.id, f]));
      return byId;
    };

    /** Selects every option of every <select> in `ids` in turn and asserts the shown text fits the control (canvas measure in the control's own font). */
    const selectsFit = async (page: Page, ids: string[]) => {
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

    test("item editor: general tab", async ({ page }) => {
      await enter(page, locale, t, "#/inventory/items");
      await page.getByRole("button", { name: t("inv.items.new") }).click();
      await page.getByTestId("item-editor").waitFor();
      await page.locator("#it-group").selectOption("g2");   // the valuation field then shows the group's (inherited) method text, the longest value of the form
      await expect(page.locator("#it-valuation")).not.toHaveValue("");
      const g = await check(page, ["it-code", "it-nameAr", "it-nameEn", "it-type", "it-group", "it-valuation", "it-notes"]);
      expect(g["it-code"]!.w, "code stays within the S role").toBeLessThanOrEqual(13.01);
      expect(g["it-nameAr"]!.w, "name is wider than code").toBeGreaterThan(g["it-code"]!.w);
      expect(g["it-notes"]!.w, "notes take at least the Fluid minimum").toBeGreaterThanOrEqual(15.9);
      await selectsFit(page, ["it-type", "it-group"]);
      await page.locator("#it-group").selectOption("g2");
      await snap(page, "item-general");
    });

    test("item group editor", async ({ page }) => {
      await enter(page, locale, t, "#/inventory/groups");
      await page.getByRole("button", { name: t("inv.groups.new") }).click();
      await page.locator("#g-code").waitFor();
      const g = await check(page, ["g-code", "g-nameAr", "g-nameEn", "g-parent", "g-valuation"]);
      expect(g["g-code"]!.w, "code stays within the S role").toBeLessThanOrEqual(13.01);
      expect(g["g-nameEn"]!.w, "name is wider than code").toBeGreaterThan(g["g-code"]!.w);
      await page.locator("#g-nameAr").scrollIntoViewIfNeeded();
      await selectsFit(page, ["g-parent", "g-valuation"]);
      await page.locator(".actions").last().scrollIntoViewIfNeeded();
      await snap(page, "group-form");
    });
  });
}
