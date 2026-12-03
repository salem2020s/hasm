import { expect, test, type Page } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { API, MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, VIEWPORTS, makeDeterministic, recorder, type Locale, type Viewport } from "./capture";

/**
 * Visual QA capture (`npm run qa:screens`): the representative screens and states, in Arabic RTL and English LTR, at 1920x1080 and 1366x768, against the REAL production bundle and the
 * synthetic mock API. This is evidence for a human or external reviewer to LOOK at; it asserts only that each screen reached the state it is named after, and approves nothing.
 * Screens the mock cannot support are listed in docs/QA/SETUP.md.
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;
const REPORT_ROWS = [
  { accountId: "a1", code: "1", nameAr: "الأصول", nameEn: "Assets", parentId: null, level: 0, isGroup: true, opening: "0.000", debit: "1500.000", credit: "300.000", closing: "1200.000" },
  { accountId: "a2", code: "1101", nameAr: "الصندوق", nameEn: "Cash", parentId: "a1", level: 1, isGroup: false, opening: "0.000", debit: "1500.000", credit: "300.000", closing: "1200.000" },
  { accountId: "a3", code: "4", nameAr: "الإيرادات", nameEn: "Revenue", parentId: null, level: 0, isGroup: true, opening: "0.000", debit: "0.000", credit: "1200.000", closing: "-1200.000" },
  { accountId: "a4", code: "4101", nameAr: "المبيعات", nameEn: "Sales", parentId: "a3", level: 1, isGroup: false, opening: "0.000", debit: "0.000", credit: "1200.000", closing: "-1200.000" },
];

async function open(page: Page, locale: Locale) {
  const api = new MockApi("web");
  api.extraPermissions = ["company.ledgerreports.view"];
  await makeDeterministic(page);
  await api.install(page);
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  if (locale === "en") { await page.locator(".auth-lang button").click(); await expect(page.locator("html")).toHaveAttribute("lang", "en"); }
  await expect(page.locator("html")).toHaveAttribute("dir", locale === "ar" ? "rtl" : "ltr");
  return api;
}
async function login(page: Page, t: (k: string) => string, password = PASSWORD) {
  await page.getByLabel(t("login.user")).fill("amal");
  await page.getByLabel(t("login.password")).fill(password);
  await page.getByRole("button", { name: t("login.submit") }).click();
}
async function enter(page: Page, locale: Locale, t: (k: string) => string) {
  await login(page, t);
  await page.getByRole("button", { name: COMPANY[locale] }).click();
  await expect(page.getByTestId("company-name")).toContainText(COMPANY[locale]);
}
const go = (page: Page, hash: string) => page.evaluate((h) => { window.location.hash = h; }, hash);

for (const locale of LOCALES) for (const vp of VIEWPORTS) {
  const t = (k: string): string => { const v = catalog[locale][k]; if (v === undefined) throw new Error(`missing catalog key ${k}`); return v; };
  test.describe(`${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });
    const prep = async (page: Page) => { const api = await open(page, locale); return { api, shot: recorder(page, api, locale, vp as Viewport) }; };

    test("sign-in and company selection", async ({ page }) => {
      const { shot } = await prep(page);
      await shot("sign-in", "default");
      await login(page, t, "wrong-password");
      await expect(page.getByRole("alert")).toBeVisible();
      await shot("sign-in", "error");
      await login(page, t);
      await expect(page.getByRole("heading", { name: t("companies.title") })).toBeVisible();
      await shot("company-selection", "default");
    });

    test("shell, navigation and dashboard", async ({ page }) => {
      const { shot } = await prep(page);
      await enter(page, locale, t);
      await shot("dashboard", "default");
      await page.getByTestId("view-menu-button").click();
      await shot("shell-view-menu", "menu-open");
      await page.keyboard.press("Escape");
    });

    test("chart of accounts: list, dialog, validation, many rows, empty", async ({ page }) => {
      const { api, shot } = await prep(page);
      await enter(page, locale, t);
      await go(page, "#/company/accounts");
      await expect(page.getByRole("heading", { name: t("accounts.title"), level: 1 })).toBeVisible();
      await shot("chart-of-accounts", "default");
      await page.getByRole("button", { name: t("accounts.new") }).click();
      // F-101: the editor is its own view and opens inside the first screen (heading and first field in the viewport, heading focused); the list is not rendered under it
      const editorHeading = page.getByRole("heading", { name: t("accounts.form_new"), level: 1 });
      await expect(editorHeading).toBeFocused();
      await expect(page.getByTestId("account-editor")).toBeVisible();
      await expect(page.getByTestId("account-1101")).toHaveCount(0);
      const inView = async (box: Promise<{ y: number; height: number } | null>) => { const b = await box; expect(b).not.toBeNull(); expect(b!.y).toBeGreaterThanOrEqual(0); expect(b!.y + b!.height).toBeLessThanOrEqual(vp.height); };
      await inView(editorHeading.boundingBox());
      await inView(page.getByLabel(t("accounts.name_ar")).boundingBox());
      await shot("chart-of-accounts-new-account", "editor");
      await page.getByRole("button", { name: t("accounts.save") }).click();
      // F-114: ONE shared message for the two name fields; F-107: the parent field shows its whole placeholder (not ellipsized)
      await expect(page.getByTestId("names-error")).toHaveCount(1);
      const parent = page.locator("#ac-parent");
      expect(await parent.evaluate((el) => (el as HTMLInputElement).scrollWidth <= (el as HTMLInputElement).clientWidth)).toBe(true);
      await shot("chart-of-accounts-new-account", "validation", { fullPage: true });
      // many rows + long text: a fresh session whose list is seeded before the screen opens
      await page.getByRole("button", { name: t("accounts.close_form") }).click();
      api.seedManyAccounts(60);
      await go(page, "#/company/branches"); await go(page, "#/company/accounts");
      await expect(page.getByText("7059").first()).toBeVisible();
      await expect.poll(() => page.locator("table tbody tr").count()).toBeGreaterThanOrEqual(40);
      await shot("chart-of-accounts", "long-text-many-rows", { fullPage: true, evidence: [page.getByText("7059").first()] });
      api.replaceAccounts([]);
      await go(page, "#/company/branches"); await go(page, "#/company/accounts");
      await expect(page.getByText("7059")).toHaveCount(0);
      await shot("chart-of-accounts", "empty");
    });

    test("journal: list, new entry, validation, many rows, empty", async ({ page }) => {
      const { api, shot } = await prep(page);
      await enter(page, locale, t);
      await go(page, "#/accounting/journal");
      await expect(page.getByRole("button", { name: t("jrn.new") })).toBeVisible();
      await shot("journal", "empty");
      api.seedJournalEntry();
      api.seedManyJournalEntries(45, (i) => (i % 4 === 0 ? (locale === "ar" ? "إيجار ومرافق ونظافة وصيانة وتأمين جميع الفروع والمستودعات والمكاتب الإدارية للربع الأول (وصف طويل تجريبي) (synthetic long description)" : "Quarterly rent, utilities, cleaning, maintenance and insurance of all branches, warehouses and administrative offices (synthetic long description)") : `Demonstration entry ${i + 1}`));
      await go(page, "#/company/branches"); await go(page, "#/accounting/journal");
      await expect(page.getByText("Rent March").first()).toBeVisible();
      await expect.poll(() => page.locator("table tbody tr").count()).toBeGreaterThanOrEqual(40);
      await shot("journal", "long-text-many-rows", { fullPage: true, evidence: [page.getByText("Rent March").first(), page.getByText("(synthetic long description)").first()] });
      await page.getByRole("button", { name: t("jrn.new") }).click();
      await expect(page.getByTestId("jrn-form")).toBeVisible();
      await shot("journal-new-entry", "dialog");
      await page.getByLabel(t("jrn.debit")).nth(0).fill("125.5");        // amounts entered but NO account chosen: the form lists the problem and keeps Save disabled (a draft itself may be saved unbalanced)
      await page.getByLabel(t("jrn.credit")).nth(1).fill("100");
      const save = page.getByRole("button", { name: t("jrn.save_draft") });
      await expect(save).toBeDisabled();
      await shot("journal-new-entry", "validation", { fullPage: true, evidence: [page.getByText(t("jrn.problem_account")), save] });
    });

    test("trial balance report", async ({ page }) => {
      const { api, shot } = await prep(page);
      api.trialBalanceRows = REPORT_ROWS;
      await enter(page, locale, t);
      await go(page, "#/accounting/reports");
      await expect(page.getByRole("tab", { name: t("rep.trial_balance") })).toBeVisible();
      await shot("trial-balance", "default");
      await page.getByTestId("rep-form").getByRole("button", { name: t("rep.show") }).click();
      await expect(page.getByText("1101").first()).toBeVisible();
      await page.getByText("1101").first().scrollIntoViewIfNeeded();     // the filters fill a 768px viewport: bring the table into view
      await shot("trial-balance", "with-data");
    });

    test("stock balances: quantities and values (number policy)", async ({ page }) => {
      const { api, shot } = await prep(page);
      api.extraPermissions.push("company.stockbalance.view");
      const cors = { "access-control-allow-origin": "http://127.0.0.1:4173", "access-control-allow-credentials": "true" };
      const ok = (route: import("@playwright/test").Route, body: unknown) => route.fulfill({ status: 200, contentType: "application/json", headers: cors, body: JSON.stringify(body) });
      const wh = { id: "w1", code: "MAIN", nameAr: "المستودع الرئيسي", nameEn: "Main warehouse" };
      const row = (i: number, quantity: number, value: number, averageUnitCost: number) => ({ itemId: `i${i}`, itemCode: `ITM-${i}`, itemNameAr: `مادة تجريبية ${i}`, itemNameEn: `Demonstration item ${i}`, groupId: "g1", warehouseId: "w1", warehouseCode: "MAIN", warehouseNameAr: wh.nameAr, warehouseNameEn: wh.nameEn, baseUnitCode: "KG", method: 1, quantity, value, averageUnitCost });
      await page.route(`${API}/api/v1/company/stock-balances/warehouses`, (route) => ok(route, { warehouses: [wh] }));
      await page.route(`${API}/api/v1/company/stock-balances?**`, (route) => ok(route, { balances: [row(1, 1234567.5, 9876543.21, 8), row(2, -2.25, -45.5, 20.222222), row(3, 0, 0, 0), row(4, 1250, 1562.5, 1.25)], total: 4, totalValue: 9878105.71, asOf: null }));
      await enter(page, locale, t);
      await go(page, "#/inventory/stock-balances");
      await expect(page.getByText("ITM-1").first()).toBeVisible();
      await shot("stock-balances", "number-formatting", { fullPage: true });
    });

    test("cash vouchers: amounts by currency minor units (number policy)", async ({ page }) => {
      const { api, shot } = await prep(page);
      api.extraPermissions.push("company.cashvouchers.view", "company.cashaccounts.view");
      const cors = { "access-control-allow-origin": "http://127.0.0.1:4173", "access-control-allow-credentials": "true" };
      const ok = (route: import("@playwright/test").Route, body: unknown) => route.fulfill({ status: 200, contentType: "application/json", headers: cors, body: JSON.stringify(body) });
      const voucher = (i: number, currency: string, total: number) => ({ id: `0000000${i}-2222-3333-4444-555555555555`, kind: "receipt", cashAccountId: "ca1", branchId: "b1", currency, voucherDate: "2026-03-05", partyId: null, reference: `REF-${i}`, note: null, status: "draft", total,
        submittedBy: null, updatedBy: "u1", revision: 1, createdBy: "u1", createdAtUtc: "2026-03-05T08:00:00Z", updatedAtUtc: "2026-03-05T09:00:00Z", replayed: false, lines: [], events: [] });
      await page.route(`${API}/api/v1/company/cash-vouchers**`, (route) => ok(route, { vouchers: [voucher(1, "JOD", 1250.5), voucher(2, "USD", 1234567.5), voucher(3, "JPY", 98765), voucher(4, "JOD", 0.125)], total: 4, offset: 0, limit: 50 }));
      await page.route(`${API}/api/v1/company/cash-accounts`, (route) => ok(route, { accounts: [], branches: [], can: {} }));
      await enter(page, locale, t);
      await go(page, "#/accounting/cash-vouchers");
      await expect(page.getByText("REF-1").first()).toBeVisible();
      await shot("cash-vouchers", "number-formatting", { fullPage: true });
    });

    test("commercial documents: amounts by max(currency minor units, policy scale) (number policy, Q-2a)", async ({ page }) => {
      const { api, shot } = await prep(page);
      api.extraPermissions.push("company.commercialdocs.view", "company.commercialdocs.update");
      const cors = { "access-control-allow-origin": "http://127.0.0.1:4173", "access-control-allow-credentials": "true" };
      const ok = (route: import("@playwright/test").Route, body: unknown) => route.fulfill({ status: 200, contentType: "application/json", headers: cors, body: JSON.stringify(body) });
      const stamp = "2026-03-05T08:00:00Z";
      const cdoc = (n: number, currency: string, net: number, tax: number, gross: number, lineNet: number) => ({ id: `0000000${n}-2222-3333-4444-555555555555`, docType: "commercial_test", branchId: "b1", partyId: "p1", currency, documentDate: "2026-03-05", mode: 1, status: 3, note: null,
        submittedBy: null, lastEditedBy: "u1", officialNumber: `2026-00000${n}`, approvedBy: "u2", approvedAtUtc: stamp, sealedAtUtc: stamp, exchangeRate: 1, totalNet: net, totalTax: tax, totalGross: gross, revision: 3, createdBy: "u1", createdAtUtc: stamp, updatedAtUtc: stamp, replayed: false,
        lines: [{ lineNo: 1, itemId: "i1", unitId: "u1", quantity: 2, warehouseId: null, lineNet, pricingHash: "a".repeat(64) }], events: [{ kind: 1, fromStatus: null, toStatus: 1, revision: 1, actorUserId: "u1", reason: null, atUtc: stamp }] });
      const docs = [cdoc(1, "JOD", 1250.5, 200.08, 1450.58, 1250.5), cdoc(2, "USD", 1234567.5, 197530.8, 1432098.3, 1234567.123456), cdoc(3, "JPY", 98765, 9876, 108641, 98765), cdoc(4, "USD", -1234.5, -197.52, -1432.02, -1234567.123456)];
      await page.route((u) => u.pathname.startsWith("/api/v1/company/commercial-documents"), (route) => {
        const path = new URL(route.request().url()).pathname;
        if (path.endsWith("/types")) return ok(route, { types: ["commercial_test"], linkPairs: [], shortCloseTypes: [] });
        if (path.endsWith("/approvals")) return ok(route, { plan: [], decisions: [] });
        if (path.endsWith("/links")) return ok(route, { links: [] });
        if (path.endsWith("/short-closes")) return ok(route, { shortCloses: [] });
        if (path.endsWith("/line-quantities")) return ok(route, { lines: [] });
        const one = docs.find((d) => path.endsWith(d.id));
        return one ? ok(route, one) : ok(route, { documents: docs, total: docs.length });
      });
      await page.route(`${API}/api/v1/company/pricing/policy`, (route) => ok(route, { policy: { version: 1, isDefault: false, priceDecimals: 4, moneyDecimals: 2, minMarginPercent: null, marginAction: 1, listPrecedence: 1, discountPrecedence: 1, createdAtUtc: null }, can: { configure: false } }));
      await page.route(`${API}/api/v1/company/taxes/policy`, (route) => ok(route, { policy: { configured: true, version: 1, moneyDecimals: 4, mode: 1, level: 1 }, can: { configure: false } }));
      await enter(page, locale, t);
      await go(page, "#/commercial/documents");
      await expect(page.getByText("2026-000001").first()).toBeVisible();
      // totals are rounded by the tax engine: max(currency units, tax policy 4); the line net by pricing: max(currency units, pricing 2)
      const rowOf = (n: number) => page.getByTestId(`doc-0000000${n}-2222-3333-4444-555555555555`);
      await expect(rowOf(1)).toContainText("1,450.5800 JOD");
      await expect(rowOf(2)).toContainText("1,432,098.3000 USD");
      await expect(rowOf(3)).toContainText("108,641.0000 JPY");
      await expect(rowOf(4)).toContainText("\u22121,432.0200 USD");   // real minus
      await shot("commercial-documents", "number-formatting-list", { fullPage: true, evidence: [page.getByText("2026-000002").first()] });
      await page.locator("table.data-table").getByRole("button", { name: t("commdoc.view") }).first().click();
      await expect(page.getByTestId("total-gross")).toBeVisible();
      await expect(page.getByTestId("total-gross")).toHaveText("1,450.5800");
      await expect(page.getByTestId("totals")).toContainText("200.0800 JOD");
      await shot("commercial-document-editor", "number-formatting-totals", { fullPage: true, evidence: [page.getByTestId("total-gross")] });
      await page.getByRole("tab", { name: new RegExp(`^${t("commdoc.tab.lines")}`) }).click();
      await expect(page.getByTestId("line-net-0")).toBeVisible();
      await expect(page.getByTestId("line-net-0")).toHaveText("1,250.500");   // JOD 3 vs pricing 2
      await shot("commercial-document-editor", "number-formatting-lines", { fullPage: true, evidence: [page.getByTestId("line-net-0")] });
      // a negative document with a long-digit line net: real minus, every stored digit kept
      await page.getByRole("button", { name: t("inv.cancel") }).click();
      await page.locator("table.data-table").getByRole("button", { name: t("commdoc.view") }).nth(3).click();
      await expect(page.getByTestId("total-gross")).toHaveText("\u22121,432.0200");
      await page.getByRole("tab", { name: new RegExp(`^${t("commdoc.tab.lines")}`) }).click();
      await expect(page.getByTestId("line-net-0")).toHaveText("\u22121,234,567.123456");
      await shot("commercial-document-editor", "number-formatting-negative-long", { fullPage: true, evidence: [page.getByTestId("line-net-0")] });
    });

    test("company settings", async ({ page }) => {
      const { shot } = await prep(page);
      await enter(page, locale, t);
      await go(page, "#/company/details/general");
      await expect(page.getByLabel(t("settings.date_format"))).toBeVisible();
      await shot("company-settings", "default");
    });

    test("learning panel and walkthrough", async ({ page }) => {
      const { api, shot } = await prep(page);
      api.prefs.set("learningMode|", { value: true, revision: 1 });   // lessons are the user's own opt-in since slice 6a (D-368)
      await enter(page, locale, t);
      await go(page, "#/accounting/journal");
      await page.getByTestId("view-menu-button").click();
      await page.getByTestId("view-menu-learning").click();
      await expect(page.getByTestId("learning-panel")).toHaveAttribute("data-page-id", "accounting.journal");
      await shot("learning-panel", "default");
      await page.getByTestId("view-menu-button").click();
      await page.getByTestId("view-menu-learning").click();            // close the panel again so the walkthrough shot shows the tour alone
      await go(page, "#/company/accounts");
      await page.getByTestId("help-menu-button").click();
      await page.getByTestId("help-menu").getByRole("menuitem").first().click();
      await expect(page.getByTestId("tour-counter")).toBeVisible();
      await shot("walkthrough", "step-1");
    });

    test("loading and error states", async ({ page }) => {
      const { shot } = await prep(page);
      await enter(page, locale, t);
      // loading: the accounts request is held until the screenshot is taken (route handlers registered later run first; fallback() hands the request on to the mock)
      let release!: () => void;
      const gate = new Promise<void>((r) => { release = r; });
      await page.route(`${API}/api/v1/company/accounts`, async (route) => { await gate; await route.fallback(); });
      await go(page, "#/company/accounts");
      await expect(page.getByRole("status").filter({ hasText: t("loading") })).toBeVisible();
      await shot("chart-of-accounts", "loading", { busy: true });
      release();
      await page.unroute(`${API}/api/v1/company/accounts`);
      // server error: the same request answered 500
      await page.route(`${API}/api/v1/company/accounts`, (route) => route.fulfill({ status: 500, contentType: "application/json", headers: { "access-control-allow-origin": "http://127.0.0.1:4173", "access-control-allow-credentials": "true" }, body: JSON.stringify({ error: "internal_error" }) }));
      await go(page, "#/company/branches"); await go(page, "#/company/accounts");
      await expect(page.getByRole("alert").first()).toBeVisible();
      await shot("chart-of-accounts", "error");
      // the error state while Retry runs (F-036: the busy button looks unavailable): the retry request is held, then answered 500 again
      let releaseRetry!: () => void;
      const retryGate = new Promise<void>((r) => { releaseRetry = r; });
      await page.unroute(`${API}/api/v1/company/accounts`);
      await page.route(`${API}/api/v1/company/accounts`, async (route) => { await retryGate; await route.fulfill({ status: 500, contentType: "application/json", headers: { "access-control-allow-origin": "http://127.0.0.1:4173", "access-control-allow-credentials": "true" }, body: JSON.stringify({ error: "internal_error" }) }); });
      await page.getByTestId("error-retry").click();
      await expect(page.getByTestId("error-retry")).toHaveAttribute("aria-busy", "true");
      await shot("chart-of-accounts", "error-retrying", { busy: true });
      releaseRetry();
      // journal list while its first load is pending (F-014: the page header stays above the spinner)
      await page.unroute(`${API}/api/v1/company/accounts`);
      let releaseJournal!: () => void;
      const journalGate = new Promise<void>((r) => { releaseJournal = r; });
      await page.route(`${API}/api/v1/company/journal`, async (route) => { await journalGate; await route.fallback(); });
      await go(page, "#/accounting/journal");
      await expect(page.getByRole("heading", { level: 1, name: t("jrn.title") })).toBeVisible();
      await expect(page.getByRole("status").filter({ hasText: t("loading") })).toBeVisible();
      await shot("journal", "loading", { busy: true });
      releaseJournal();
    });
  });
}
