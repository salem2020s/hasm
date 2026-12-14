import { expect, test } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, WORKSPACE_VIEWPORTS, makeDeterministic, recorder } from "./capture";

const SCREENS = [
  { path: "company/parties", name: "party", create: "pty.new", fields: { "pty-code": "s", "pty-name": "l", "pty-notes": "fluid" } },
  { path: "inventory/units", name: "unit", create: "inv.units.new", fields: { "u-code": "s", "u-nameAr": "l", "u-nameEn": "l", "u-decimals": "xs" } },
  { path: "inventory/stock-balances", name: "stock-balances", create: null, fields: { "sb-search": "l", "sb-wh": "l", "sb-asof": "s" } },
  { path: "company/party-roles", name: "party-roles", create: null, fields: { "pr-rep-code": "s", "pr-rep-name-ar": "l" } },
  { path: "admin/party-proposals", name: "party-approvals", create: null, fields: { "ppa-status": "m" } },
  { path: "inventory/negative-stock", name: "negative-stock", create: null, fields: { "neg-note": "fluid" } },
  { path: "inventory/stock-documents", name: "negative-exception", create: null, tab: "stock.tab.posting", fields: { "neg-reason": "fluid" } },
  { path: "inventory/stocktakes", name: "stock-adjustment", create: null, tab: "stk.tab.adjustment", fields: { "adj-number": "m", "adj-date": "s" } },
  { path: "inventory/accounting", name: "inventory-accounting", create: null, fields: { "ia-default": "l", "ia-note": "fluid" } },
] as const;
const BOUNDS: Record<string, readonly [number, number]> = { xs: [72, 128], s: [144, 208], m: [192, 352], l: [256, 480], fluid: [256, 1024] };

for (const locale of LOCALES) for (const size of WORKSPACE_VIEWPORTS) for (const screen of SCREENS) {
  test(`RM-7b ${screen.name} ${locale} ${size.name}`, async ({ page }) => {
    test.setTimeout(20_000);
    await page.setViewportSize(size);
    await makeDeterministic(page);
    const t = (key: string) => catalog[locale][key]!;
    const api = new MockApi("web");
    api.extraPermissions = ["company.parties.view", "company.units.view", "company.stockbalance.view", "company.salesreps.view", "company.stockdocs.view", "company.stockdocs.post", "company.stocktake.view", "company.inventorysettings.view", "company.inventoryaccounting.view"];
    await api.install(page);
    if (screen.name === "party-approvals") {
      // The central admin journey uses the same authenticated mock session with an admin role.
      await page.addInitScript(() => {
        const fetch = window.fetch;
        window.fetch = async (...args) => {
          const response = await fetch(...args);
          const path = new URL(response.url).pathname;
          if (!response.ok || !["/api/v1/auth/login", "/api/v1/auth/status"].includes(path)) return response;
          const body = await response.json();
          if (body.user) body.user.isIdentityAdministrator = true;
          return new Response(JSON.stringify(body), { status: response.status, headers: response.headers });
        };
      });
    }
    const warehouse = { id: "w1", branchId: "b1", code: "W1", nameAr: "مستودع تجريبي", nameEn: "Sample warehouse", isActive: true };
    const stamp = "2026-03-05T08:00:00Z";
    const record = { status: 3, branchId: "b1", number: "SYN-001", reference: "SYN", notes: null, revision: 1,
      createdAtUtc: stamp, updatedAtUtc: stamp, createdBy: "u1", lines: [], events: [], lineCount: 0 };
    const issue = { ...record, id: "d1", docType: 2, sourceWarehouseId: "w1", targetWarehouseId: null, documentDate: "2026-03-05" };
    const stocktake = { ...record, id: "s1", warehouseId: "w1", countDate: "2026-03-05", adjustmentId: "adj1", adjustmentNumber: "ADJ-001", snapshotAtUtc: stamp, countedLines: 0, varianceLines: 0, stale: false };
    const caps = { view: ["w1"], post: ["w1"], create: [], update: [], submit: [], approve: [], cancel: [], reverse: [] };
    const fixtures = {
      "sales-representatives": { items: [], can: { configure: true } },
      "negative-stock/settings": { settings: { versionNo: 0, enabled: false, requireSecondApprover: false }, canConfigure: true },
      "inventory/accounting": { configuration: { versionNo: 0, groups: [] }, accounts: [], groups: [], canConfigure: true },
      "inventory/accounting/versions": { versions: [] },
      "stock-documents": { documents: [issue], total: 1 },
      "stock-documents/capabilities": caps,
      "stock-documents/warehouses": { warehouses: [warehouse] },
      "stock-documents/d1": issue,
      "stock-documents/d1/negative-exception": { canApprove: true, exception: { enabled: true, approvals: [], approvalsRequired: 1,
        validApprovals: 0, posted: false, plan: { needed: true, lines: [], problems: [] } } },
      "stocktakes": { stocktakes: [stocktake], total: 1 },
      "stocktakes/capabilities": caps,
      "stocktakes/warehouses": { warehouses: [warehouse] },
      "stocktakes/s1": stocktake,
      "stock-adjustments/adj1": { ...record, id: "adj1", number: "ADJ-001", adjustmentDate: "2026-03-05", posting: null },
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
    for (const [path, status, json] of [
      ["/api/v1/admin/parties/proposals", 200, { proposals: [], total: 0 }],
      ["/api/v1/company/stock-documents/d1/posting", 404, { error: "not_found" }],
    ] as const) {
      await page.route((url) => url.pathname === path, (route) => route.fulfill({
        status, json, headers: { "access-control-allow-origin": "http://127.0.0.1:4173", "access-control-allow-credentials": "true" },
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

    if ("tab" in screen) {
      await page.getByRole("table").getByRole("button", { name: t("inv.view"), exact: true }).click();
      await page.getByRole("tab", { name: new RegExp(`^${t(screen.tab)}`) }).click();
    }

    if (screen.name === "stock-balances") {
      const filters = page.getByTestId("report-filters-toggle");
      await expect(filters).toBeVisible();
      if (await filters.getAttribute("aria-expanded") === "false") await filters.press("Enter");
    }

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
