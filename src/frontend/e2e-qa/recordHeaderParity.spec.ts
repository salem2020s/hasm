import { mkdirSync } from "node:fs";
import { join } from "node:path";
import { expect, test, type Page } from "@playwright/test";
import { COMPANY, LOCALES, STATES, WORKSPACE_VIEWPORTS, setState, tr } from "../e2e-geometry/harness";
import { API, MockApi, PASSWORD } from "../e2e/mockApi";
import { makeDeterministic, OUT } from "./capture";

const prefix = "/api/v1/company";
const branches = [{ id: "b1", code: "MAIN", nameAr: "الرئيسي", nameEn: "Main", isActive: true }];
const warehouses = [
  { id: "w1", branchId: "b1", code: "W1", nameAr: "المستودع الأول", nameEn: "First warehouse", isActive: true },
  { id: "w2", branchId: "b1", code: "W2", nameAr: "المستودع الثاني", nameEn: "Second warehouse", isActive: true },
];
const caps = { view: ["w1", "w2"], create: ["w1", "w2"], update: ["w1", "w2"], submit: [], approve: [], cancel: [], post: [], reverse: [] };
const fixtures: Record<string, unknown> = {
  "/cash-vouchers": { vouchers: [], total: 0, offset: 0, limit: 50 },
  "/cash-accounts": {
    accounts: [{ id: "ca1", kind: "cashbox", code: "BOX1", nameAr: "صندوق", nameEn: "Cashbox", branchId: "b1", accountId: "a1", currency: "JOD", isActive: true }],
    branches,
    can: { create: [], update: [], activate: [], revealNumber: [] },
  },
  "/stock-documents": { documents: [], total: 0 },
  "/stock-documents/capabilities": caps,
  "/stock-documents/warehouses": { warehouses },
  "/stocktakes": { stocktakes: [], total: 0 },
  "/stocktakes/capabilities": caps,
  "/stocktakes/warehouses": { warehouses },
  "/commercial-documents": { documents: [], total: 0 },
  "/commercial-documents/types": { types: ["commercial_test"], linkPairs: [], shortCloseTypes: [] },
};

const screens = [
  { name: "journal", hash: "#/accounting/journal", action: "jrn.new", header: ".jrn-card-header" },
  { name: "cash", hash: "#/accounting/cash-vouchers", action: "cashv.new", header: '[data-testid="cv-header"]' },
  { name: "stock", hash: "#/inventory/stock-documents", action: "stock.new.3", header: '[data-testid="sd-header"]' },
  { name: "stocktake", hash: "#/inventory/stocktakes", action: "stk.new", header: '[data-testid="stk-header"]' },
  { name: "commercial", hash: "#/commercial/documents", action: "commdoc.new", header: '[data-testid="doc-header"]' },
] as const;

async function start(page: Page, locale: (typeof LOCALES)[number]) {
  const mock = new MockApi("web");
  mock.prefs.set("learningMode|", { value: true, revision: 1 });
  mock.extraPermissions = [
    "company.cashvouchers.view", "company.cashvouchers.create", "company.cashaccounts.view",
    "company.stockdocs.view", "company.stockdocs.create", "company.stocktake.view", "company.stocktake.create",
    "company.commercialdocs.view", "company.commercialdocs.create",
  ];
  await makeDeterministic(page);
  await mock.install(page);
  const headers = { "access-control-allow-origin": "http://127.0.0.1:4173", "access-control-allow-credentials": "true" };
  await page.route((url) => url.origin === API && url.pathname.startsWith(prefix), (route) => {
    const path = new URL(route.request().url()).pathname.slice(prefix.length);
    const body = fixtures[path];
    if (body === undefined || route.request().method() !== "GET") return route.fallback();
    return route.fulfill({ json: body, headers });
  });

  const t = tr(locale);
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  if (locale === "en") await page.locator(".auth-lang button").click();
  await expect(page.locator("html")).toHaveAttribute("dir", locale === "ar" ? "rtl" : "ltr");
  await page.getByLabel(t("login.user")).fill("amal");
  await page.getByLabel(t("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: t("login.submit") }).click();
  await page.getByRole("button", { name: COMPANY[locale] }).click();
  await expect(page.getByTestId("company-name")).toBeVisible();
}

for (const locale of LOCALES) for (const viewport of WORKSPACE_VIEWPORTS) {
  test(`record header controls keep their height by role · ${locale} · ${viewport.name}`, async ({ page }) => {
    test.setTimeout(180_000);
    await page.setViewportSize(viewport);
    await start(page, locale);
    const out = join(OUT, "record-header-parity");
    mkdirSync(out, { recursive: true });
    const result = [];

    for (const screen of screens) {
      await page.evaluate((hash) => { location.hash = hash; }, screen.hash);
      await page.getByRole("button", { name: tr(locale)(screen.action), exact: true }).click();
      const header = page.locator(screen.header);
      await expect(header).toBeVisible();
      await expect(header).toHaveClass(/\brecord-head\b/);
      for (const state of STATES) {
        await setState(page, state);
        await page.evaluate(() => { window.scrollTo(0, 0); });
        const geometry = await header.evaluate((element) => {
          const controls = [...element.querySelectorAll(".field[data-field-size] :is(input:not([type=hidden]), select)")].flatMap((control) => {
            const field = control.closest<HTMLElement>(".field[data-field-size]");
            const height = control.getBoundingClientRect().height;
            return height && field ? [{ id: control.id, role: field.dataset.fieldSize!, height }] : [];
          });
          return {
            headerHeight: element.getBoundingClientRect().height,
            controls,
            controlMinimum: parseFloat(getComputedStyle(document.documentElement).getPropertyValue("--control-height")) * parseFloat(getComputedStyle(document.documentElement).fontSize),
            horizontalOverflow: document.documentElement.scrollWidth > document.documentElement.clientWidth,
          };
        });
        expect(geometry.controls.map(({ role }) => role), screen.name).toEqual(expect.arrayContaining(["s", "m"]));
        expect(geometry.horizontalOverflow, `${screen.name} ${state}`).toBe(false);
        for (const control of geometry.controls) {
          expect(control.height, control.id).toBeGreaterThanOrEqual(geometry.controlMinimum - 2);
        }
        if (screen.name === "journal") {
          expect(geometry.headerHeight, state).toBeLessThanOrEqual(locale === "ar" ? 138 : 134);
        }
        result.push({ screen: screen.name, state, ...geometry });
        await page.screenshot({ path: join(out, `${locale}-${viewport.name}-${screen.name}-${state}.png`), animations: "disabled", caret: "hide" });
      }
      for (const tool of ["info", "learning", "calculator"]) {
        await page.getByTestId("view-menu-button").click();
        await page.getByTestId(`view-menu-${tool}`).click();
      }
    }

    console.log("RECORD-HEADER-PARITY", JSON.stringify({ locale, viewport: viewport.name, result }));
    for (const state of STATES) {
      const byRole = new Map<string, number[]>();
      for (const { controls } of result.filter((entry) => entry.state === state)) for (const { role, height } of controls) {
        byRole.set(role, [...(byRole.get(role) ?? []), height]);
      }
      for (const [role, heights] of byRole) {
        expect(Math.max(...heights) - Math.min(...heights), `${state} ${role} control heights: ${heights.join(", ")}`).toBeLessThanOrEqual(2);
      }
    }
  });
}
