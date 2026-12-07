import { mkdirSync } from "node:fs";
import { join } from "node:path";
import { expect, test, type Locator, type Page, type Route } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, OUT, WORKSPACE_VIEWPORTS, makeDeterministic, type Locale, type Viewport } from "./capture";

/**
 * QA-08 conversion, third family: the branch picker of the warehouse editor, the successor picker of the branch deactivation dialog, and the currency, history-filter and rounding-account pickers of the exchange rates screen use the shared
 * searchable Combobox. At 1920x1080, 1366x768, 960x600 and a 390 px phone in Arabic RTL and English LTR the open list stays inside the window (both axes), rows keep the touch-target height, typing narrows the list, Enter chooses, and the page
 * never scrolls horizontally.
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;
const VIEWPORTS: readonly Viewport[] = [...WORKSPACE_VIEWPORTS, { name: "390x844", width: 390, height: 844 }];
const BRANCHES = [{ id: "b1", code: "MAIN", nameAr: "الرئيسي", nameEn: "Main", isActive: true, isMain: true }, { id: "b2", code: "NORTH", nameAr: "فرع الشمال", nameEn: "North branch", isActive: true, isMain: false }, { id: "b3", code: "SOUTH", nameAr: "فرع الجنوب", nameEn: "South branch", isActive: true, isMain: false }];
const LONG = { ar: "حساب فروقات التقريب والتسوية الأخرى غير المصنفة في مجموعة أخرى وطويل الاسم جداً", en: "Rounding and settlement differences not classified elsewhere with a very long account name" };
const ACCOUNTS = [1, 2, 3, 4].map((i) => ({ id: `r${i}`, code: `510${i}`, nameAr: i === 4 ? LONG.ar : `حساب تقريب ${i}`, nameEn: i === 4 ? LONG.en : `Rounding account ${i}`, type: "expense", nature: "debit", statement: "profit_and_loss", isGroup: false, isActive: true, postable: true, hasChildren: false, currencyPolicy: "any", currencyCode: null, template: null, revision: 1, createdAtUtc: "2026-01-01T00:00:00Z", updatedAtUtc: "2026-01-01T00:00:00Z", parentId: null }));
const OVERVIEW = { direction: "base_per_foreign_unit", baseCurrency: "JOD", baseMinorUnits: 3, can: { create: true }, currencies: [
  { currencyCode: "USD", nameEn: "US Dollar", minorUnits: 2, latestId: 7, latest: { id: 7, currencyCode: "USD", rate: "0.7100000000", validFrom: "2026-01-01", enteredAtUtc: "2026-01-01T08:00:00Z", enteredBy: "u", note: null } },
  { currencyCode: "EUR", nameEn: "Euro", minorUnits: 2, latestId: 0, latest: null }, { currencyCode: "GBP", nameEn: "Pound Sterling", minorUnits: 2, latestId: 0, latest: null }] };

async function enter(page: Page, locale: Locale, t: (k: string) => string, hash: string) {
  const api = new MockApi("web");
  api.extraPermissions = ["company.warehouses.view", "company.warehouses.create", "company.warehouses.update", "company.branches.view", "company.branches.update", "company.branchstructure.activate", "company.exchangerates.view", "company.exchangerates.create", "company.ledgersettings.view", "company.ledgersettings.configure", "company.accounts.view"];
  await makeDeterministic(page);
  await api.install(page);
  const cors = { "access-control-allow-origin": "http://127.0.0.1:4173", "access-control-allow-credentials": "true" };
  const ok = (route: Route, body: unknown) => route.fulfill({ status: 200, contentType: "application/json", headers: cors, body: JSON.stringify(body) });
  await page.route((u) => u.pathname === "/api/v1/company/warehouses", (route) => ok(route, { warehouses: [], branches: BRANCHES, limit: null, everCreated: 0, can: { create: true, activate: true, update: ["b1", "b2", "b3"] } }));
  await page.route((u) => u.pathname === "/api/v1/company/branches", (route) => ok(route, { branches: BRANCHES, limit: null, everCreated: 3, can: { create: false, activate: true, designate: true, update: ["b1", "b2", "b3"] } }));
  await page.route((u) => u.pathname === "/api/v1/company/exchange-rates", (route) => ok(route, OVERVIEW));
  await page.route((u) => u.pathname === "/api/v1/company/exchange-rates/history", (route) => ok(route, { rates: [] }));
  await page.route((u) => u.pathname === "/api/v1/company/ledger-settings", (route) => ok(route, { roundingAccountId: null, revision: 1, configured: true }));
  await page.route((u) => u.pathname === "/api/v1/company/accounts", (route) => ok(route, { accounts: ACCOUNTS, settings: null, templates: [], usageChecksImplemented: false, can: {} }));
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  if (locale === "en") { await page.locator(".auth-lang button").click(); await expect(page.locator("html")).toHaveAttribute("lang", "en"); }
  await page.getByLabel(t("login.user")).fill("amal");
  await page.getByLabel(t("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: t("login.submit") }).click();
  await page.getByRole("button", { name: COMPANY[locale] }).click();
  await expect(page.getByTestId("company-name")).toContainText(COMPANY[locale]);
  await page.evaluate((h) => { window.location.hash = h; }, hash);
  return api;
}

for (const locale of LOCALES) for (const vp of VIEWPORTS) {
  const t = (k: string): string => { const v = catalog[locale][k]; if (v === undefined) throw new Error(`missing catalog key ${k}`); return v; };
  test.describe(`third family pickers ${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });
    const snap = async (page: Page, name: string) => {
      await page.evaluate(() => document.fonts.ready.then(() => true));
      const fields = await page.locator(".field[data-field-size]:visible").evaluateAll((nodes) => nodes.map((node) => ({
        id: node.querySelector("input, select, textarea")?.id,
        role: node.getAttribute("data-field-size"),
        width: Math.round(node.getBoundingClientRect().width),
      })));
      expect(fields.length).toBeGreaterThan(0);
      console.log("RM7A", JSON.stringify({ locale, viewport: vp.name, form: name, fields }));

      mkdirSync(join(OUT, locale, vp.name), { recursive: true });
      await page.screenshot({ path: join(OUT, locale, vp.name, `qa08-family3--${name}.png`), animations: "disabled", caret: "hide" });
    };
    const noScroll = async (page: Page) => expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth + 1), "no horizontal page scroll").toBe(true);
    const listInWindow = async (list: Locator) => {
      await expect(list).toBeVisible();
      const b = (await list.boundingBox())!;
      expect(b.x, "list starts inside the window").toBeGreaterThanOrEqual(-0.5);
      expect(b.x + b.width, "list ends inside the window").toBeLessThanOrEqual(vp.width + 0.5);
      expect(b.y, "list starts inside the window (vertical)").toBeGreaterThanOrEqual(-0.5);
      expect(b.y + b.height, "list ends inside the window (vertical)").toBeLessThanOrEqual(vp.height + 0.5);
      expect((await list.getByRole("option").first().boundingBox())!.height, "option rows keep the touch-target height").toBeGreaterThanOrEqual(32);
    };

    test("warehouse editor: the branch field", async ({ page }) => {
      await enter(page, locale, t, "#/company/warehouses");
      await page.getByRole("button", { name: t("warehouses.new") }).click();
      const field = page.locator("#w-branchId");
      await expect(field).toHaveAttribute("role", "combobox");
      await expect(field).toHaveAttribute("aria-required", "true");
      await field.click();
      const list = page.getByRole("listbox").first();
      await listInWindow(list);
      await expect(list.getByRole("option")).toHaveCount(3);
      await snap(page, "warehouse-branch-open");
      await field.fill("SOUTH");
      await expect(list.getByRole("option")).toHaveCount(1);
      await page.keyboard.press("Enter");
      await expect(field).toHaveValue(/^SOUTH/);
      await noScroll(page);
    });

    test("branches: the successor field of the main-branch deactivation dialog", async ({ page }) => {
      await enter(page, locale, t, "#/company/branches");
      await page.getByTestId("branch-MAIN").getByRole("button", { name: t("branches.deactivate"), exact: true }).click();
      const dialog = page.getByRole("dialog");
      await expect(dialog).toBeVisible();
      const field = dialog.locator("#b-successor");
      await expect(field).toHaveAttribute("role", "combobox");
      await expect(field).toHaveAttribute("aria-required", "true");
      await field.click();
      const list = page.getByRole("listbox").first();
      await listInWindow(list);
      await expect(list.getByRole("option")).toHaveCount(2);                          // the other two branches, never the main branch itself
      await snap(page, "branch-successor-open");
      await page.keyboard.press("Escape");
      await expect(dialog).toBeVisible();                                              // Escape closed only the list, not the dialog
    });

    test("exchange rates: the currency, history filter and rounding account fields", async ({ page }) => {
      await enter(page, locale, t, "#/company/exchange-rates");
      const currency = page.locator("#fx-currency");
      await expect(currency).toHaveAttribute("role", "combobox");
      await expect(currency).toHaveAttribute("aria-required", "true");
      await currency.click();
      const list = page.getByRole("listbox").first();
      await listInWindow(list);
      await expect(list.getByRole("option")).toHaveCount(3);
      await snap(page, "fx-currency-open");
      await currency.fill("eur");
      await expect(list.getByRole("option")).toHaveCount(1);
      await page.keyboard.press("Enter");
      await expect(currency).toHaveValue(/^EUR/);
      const filter = page.locator("#fx-filter");
      await filter.scrollIntoViewIfNeeded();
      await expect(filter).toHaveAttribute("role", "combobox");
      await filter.click();
      await listInWindow(page.getByRole("listbox").first());
      await snap(page, "fx-history-filter-open");
      await page.keyboard.press("Escape");
      const rounding = page.locator("#lset-account");
      await rounding.scrollIntoViewIfNeeded();
      await expect(rounding).toHaveAttribute("role", "combobox");
      await rounding.click();
      await listInWindow(page.getByRole("listbox").first());
      await expect(page.getByRole("listbox").first().getByRole("option")).toHaveCount(4);
      await snap(page, "rounding-account-open");
      // a long account name wraps inside the option instead of being cut with an ellipsis: the fourth option's label fits its box
      await page.getByRole("listbox").first().getByRole("option").nth(3).scrollIntoViewIfNeeded();
      const wrapped = await page.evaluate(() => { const el = document.querySelectorAll("[role=listbox] [role=option]")[3]!.querySelector(".combobox-label") as HTMLElement; return el.scrollWidth > el.clientWidth + 1; });
      expect(wrapped, "the long label is not clipped").toBe(false);
      await snap(page, "rounding-account-long-wrapped");
      await page.keyboard.press("Escape");
      await noScroll(page);
    });
  });
}
