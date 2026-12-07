import { expect, test } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, WORKSPACE_VIEWPORTS, makeDeterministic, recorder } from "./capture";

const SCREENS = [
  { path: "company/parties", name: "party", create: "pty.new", fields: { "pty-code": "s", "pty-name": "l", "pty-notes": "fluid" } },
  { path: "inventory/units", name: "unit", create: "inv.units.new", fields: { "u-code": "s", "u-nameAr": "l", "u-nameEn": "l", "u-decimals": "xs" } },
  { path: "inventory/stock-balances", name: "stock-balances", create: null, fields: { "sb-search": "l", "sb-wh": "l", "sb-asof": "s" } },
] as const;
const BOUNDS: Record<string, readonly [number, number]> = { xs: [72, 128], s: [144, 208], l: [256, 480], fluid: [256, 1024] };

for (const locale of LOCALES) for (const size of WORKSPACE_VIEWPORTS) for (const screen of SCREENS) {
  test(`RM-7b ${screen.name} ${locale} ${size.name}`, async ({ page }) => {
    await page.setViewportSize(size);
    await makeDeterministic(page);
    const t = (key: string) => catalog[locale][key]!;
    const api = new MockApi("web");
    api.extraPermissions = ["company.parties.view", "company.units.view", "company.stockbalance.view"];
    await api.install(page);
    const fixtures = {
      parties: { parties: [], total: 0 },
      "parties/capabilities": { view: true, create: true, update: true, submit: true, configure: true },
      "inventory/units": { units: [], total: 0 },
      "inventory/capabilities": { unitsView: true, unitsCreate: true, unitsUpdate: true },
      "stock-balances": { balances: [], total: 0, offset: 0, limit: 50 },
      "stock-balances/warehouses": { warehouses: [{ id: "w1", code: "W1", nameAr: "مستودع تجريبي", nameEn: "Sample warehouse" }] },
    };
    for (const [path, json] of Object.entries(fixtures)) {
      await page.route((url) => url.pathname === `/api/v1/company/${path}`, (route) => route.fulfill({
        json, headers: { "access-control-allow-origin": "http://127.0.0.1:4173", "access-control-allow-credentials": "true" },
      }));
    }
    await page.goto("/");
    await page.locator("input[name=login]").waitFor();
    if (locale === "en") await page.locator(".auth-lang button").click();
    await expect(page.locator("html")).toHaveAttribute("dir", locale === "ar" ? "rtl" : "ltr");
    await page.getByLabel(t("login.user")).fill("amal");
    await page.getByLabel(t("login.password")).fill(PASSWORD);
    await page.getByRole("button", { name: t("login.submit") }).click();
    await page.getByRole("button", { name: locale === "ar" ? "شركة الأمل" : "Amal Co" }).click();
    await expect(page.getByTestId("company-name")).toBeVisible();
    await page.evaluate((path) => { location.hash = `#/${path}`; }, screen.path);
    if (screen.create) await page.getByRole("button", { name: t(screen.create), exact: true }).click();

    const fields = [];
    for (const [id, role] of Object.entries(screen.fields)) {
      const field = page.locator(`.field:has(#${id})`);
      await expect(field).toHaveAttribute("data-field-size", role);
      const box = (await field.boundingBox())!;
      expect(box.x).toBeGreaterThanOrEqual(0);
      expect(box.x + box.width).toBeLessThanOrEqual(size.width + 1);
      const [min, max] = BOUNDS[role]!;
      expect(box.width, id).toBeGreaterThanOrEqual(min - 1);
      expect(box.width, id).toBeLessThanOrEqual(max + 1);
      fields.push({ id, role, width: Math.round(box.width) });
    }
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(size.width + 1);
    console.log("RM7B", JSON.stringify({ locale, screen: screen.name, size: size.name, fields }));
    await recorder(page, api, locale, size)("rm7b", screen.name);
  });
}
