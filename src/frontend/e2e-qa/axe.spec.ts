import { readFileSync } from "node:fs";
import { join } from "node:path";
import AxeBuilder from "@axe-core/playwright";
import { expect, test, type Page, type Route } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { API, MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, makeDeterministic, type Locale } from "./capture";

/**
 * Automated accessibility scan (`npm run qa:screens`, decision D-379). Backlog item V-3 is only PARTIALLY automated by this file: it does NOT replace screen-reader testing with NVDA, JAWS,
 * VoiceOver or Narrator, which stays NOT VERIFIED. axe-core (through the pinned @axe-core/playwright) scans a representative set of screens at 1366x768 and 960x600 in Arabic RTL and English LTR against
 * the production bundle and the synthetic mock API. A serious or critical violation fails the test unless it is listed in the narrow, versioned `axe-baseline.json` (rule + screen + locale + reason).
 * A baseline entry that no longer matches a finding fails too, so the baseline can only shrink. Findings and reasons: docs/QA/AXE-BASELINE.md. Moderate and minor findings are reported, not failed.
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;
const VIEWPORTS = [{ name: "1366x768", width: 1366, height: 768 }, { name: "960x600", width: 960, height: 600 }] as const;
const TAGS = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa"];
const BLOCKING = new Set(["serious", "critical"]);
/** T-UI-001 scroll adoption (A11): a scrolling region must be keyboard reachable (WCAG 2.1.1); axe rates this rule moderate, so it is blocking by rule id regardless of impact. */
const ALWAYS_BLOCKING = new Set(["scrollable-region-focusable"]);
interface BaselineEntry { rule: string; screen: string; locale: Locale | "*"; reason: string; finding: string }
const baseline: { version: number; entries: BaselineEntry[] } = JSON.parse(readFileSync(join(__dirname, "axe-baseline.json"), "utf8"));

// V-3 coverage extension (D-413 follow-up): screens that landed after the D-413 baseline. Mock data is synthetic; routes the mock does not know answer with an error state, which is scanned as such and named "-default" below.
const STAMP = "2026-03-05T08:00:00Z";
const CORS = { "access-control-allow-origin": "http://127.0.0.1:4173", "access-control-allow-credentials": "true" };
const reply = (route: Route, body: unknown) => route.fulfill({ status: 200, contentType: "application/json", headers: CORS, body: JSON.stringify(body) });
const WH = [{ id: "w1", branchId: "b", code: "W1", nameAr: "المستودع الأول", nameEn: "First warehouse", isActive: true }, { id: "w2", branchId: "b", code: "W2", nameAr: "المستودع الثاني", nameEn: "Second warehouse", isActive: true }];
const SD_ID = "00000005-2222-3333-4444-555555555555";
const STK_ID = "00000007-2222-3333-4444-555555555555";
const UNITS = [{ id: "u0", code: "PCS", nameAr: null, nameEn: null, decimals: 0, factor: 1, isBase: true }];
const SD_DOC = { id: SD_ID, docType: 1, status: 1, branchId: "b", sourceWarehouseId: null, targetWarehouseId: "w1", documentDate: "2026-03-05", reference: "RC-2026-17", notes: null, number: null, fiscalYearId: null, createdBy: "u1", createdAtUtc: STAMP,
  submittedBy: null, submittedAtUtc: null, decidedBy: null, decidedAtUtc: null, decisionNote: null, cancelledBy: null, cancelledAtUtc: null, cancelReason: null, revision: 2, updatedAtUtc: STAMP,
  lines: [{ lineNo: 1, itemId: "i1", itemCode: "APPLE", itemNameAr: "تفاح", itemNameEn: "Apple", unitId: "u0", unitCode: "PCS", quantity: 2, factor: 1, baseQuantity: 2, baseUnitCode: "PCS", notes: null, isLot: true, isSerial: false, hasExpiry: true,
    tracking: [{ lotCode: "LOT-A", baseQuantity: 2, expiryDate: "2027-01-01", manufacturingDate: "2026-01-01" }] }],
  events: [{ id: "e1", kind: 1, fromStatus: null, toStatus: 1, atUtc: STAMP, note: null }] };
const SD_SUMMARY = { id: SD_ID, docType: 1, status: 1, number: null, documentDate: "2026-03-05", branchId: "b", sourceWarehouseId: null, targetWarehouseId: "w1", reference: "RC-2026-17", lineCount: 1, revision: 2, createdAtUtc: STAMP, updatedAtUtc: STAMP };
const STK_DOC = { id: STK_ID, status: 1, branchId: "b", warehouseId: "w1", countDate: "2026-03-05", reference: "CNT-2026-17", notes: null, number: null, fiscalYearId: null, snapshotAtUtc: STAMP, stale: false, createdBy: "u1", createdAtUtc: STAMP,
  submittedBy: null, submittedAtUtc: null, decidedBy: null, decidedAtUtc: null, decisionNote: null, cancelledBy: null, cancelledAtUtc: null, cancelReason: null, revision: 2, updatedAtUtc: STAMP,
  lines: [{ lineNo: 1, itemId: "i1", itemCode: "APPLE", itemNameAr: "تفاح", itemNameEn: "Apple", unitId: "u0", unitCode: "PCS", countedQuantity: null, factor: 1, countedBaseQuantity: null, bookQuantity: 30, variance: null, baseUnitCode: "PCS", reason: null, currentBookQuantity: 30, stale: false,
    isLot: true, isSerial: false, hasExpiry: true, units: UNITS, tracking: [{ rowNo: 1, lotId: "lot-1", lotCode: "LOT-A", serialId: null, serial: null, manufacturingDate: "2026-01-01", expiryDate: "2027-01-01", countedQuantity: 2, bookQuantity: 5, variance: -3, registered: true }] }],
  events: [{ id: 1, kind: 1, fromStatus: null, toStatus: 1, actorUserId: "u1", atUtc: STAMP, note: null }] };
const STK_SUMMARY = { id: STK_ID, status: 1, number: null, countDate: "2026-03-05", branchId: "b", warehouseId: "w1", reference: "CNT-2026-17", lineCount: 1, countedLines: 0, varianceLines: 0, revision: 2, createdAtUtc: STAMP, updatedAtUtc: STAMP };
const TRACK_ROW = { kind: "lot", itemId: "i1", itemCode: "APPLE", warehouseId: "w1", warehouseCode: "W1", lotCode: "LOT-A", serial: null, quantity: 5, manufacturedOn: "2026-01-01", expiresOn: "2027-01-01", registeredExpiresOn: "2027-01-01", expiryCorrected: false, state: "valid", daysToExpiry: 300 };
const TRACE_MOVE = { entryId: "m1", sourceKind: "stock_document", sourceId: SD_ID, sourceNumber: "RC-1", docType: 1, lineNo: 1, warehouseId: "w1", warehouseCode: "W1", direction: "in", quantity: 5, effectiveDate: "2026-03-05", recordedAtUtc: STAMP, isReversal: false, sourceReversed: false };

async function open(page: Page, locale: Locale) {
  const api = new MockApi("web");
  api.extraPermissions = ["company.commercialdocs.view", "company.commercialdocs.update", "company.ledgerreports.view", "company.imports.view", "company.imports.upload", "company.stockdocs.view", "company.stockdocs.create", "company.stockdocs.update", "company.stocktake.view", "company.stocktake.create", "company.stockbalance.view", "company.stocktracking.view"];
  await makeDeterministic(page);
  await api.install(page);
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  if (locale === "en") { await page.locator(".auth-lang button").click(); await expect(page.locator("html")).toHaveAttribute("lang", "en"); }
  return api;
}
const go = (page: Page, hash: string) => page.evaluate((h) => { window.location.hash = h; }, hash);

async function scan(page: Page, locale: Locale, screen: string, testInfo: { annotations: { type: string; description?: string }[] }) {
  await page.evaluate(() => document.fonts.ready.then(() => true));
  const result = await new AxeBuilder({ page }).withTags(TAGS).analyze();
  const blocking: string[] = [];
  const matches = (e: BaselineEntry) => e.screen === screen && (e.locale === "*" || e.locale === locale);
  for (const v of result.violations) {
    if (BLOCKING.has(v.impact ?? "") || ALWAYS_BLOCKING.has(v.id)) {
      if (!baseline.entries.some((e) => matches(e) && e.rule === v.id)) blocking.push(`${v.id} (${v.impact}): ${v.help} [${v.nodes.length} node(s)] e.g. ${v.nodes[0]?.target.join(" ")} :: ${v.nodes[0]?.any[0]?.message ?? v.nodes[0]?.failureSummary ?? ""}`);
    } else testInfo.annotations.push({ type: "axe-non-blocking", description: `${screen}/${locale}: ${v.id} (${v.impact}) x${v.nodes.length}` });
  }
  // Heading structure (V-3 extension): `heading-order` is an axe best-practice rule, outside the WCAG tag set above, so it is checked in a separate pass and fails the test (no baseline entries exist for it).
  const headings = await new AxeBuilder({ page }).withRules(["heading-order"]).analyze();
  const headingFindings = headings.violations.map((v) => `${v.id} (${v.impact}) [${v.nodes.length} node(s)] e.g. ${v.nodes[0]?.target.join(" ")} :: ${v.nodes[0]?.any[0]?.message ?? ""}`);
  console.log(`axe-heading ${screen}/${locale}: ${headingFindings.join("; ") || "ok"}`);
  console.log(`axe ${screen}/${locale}: ${result.violations.map((v) => `${v.id}:${v.impact}:${v.nodes.length}`).join(", ") || "no violations"}`);
  expect(blocking, `serious/critical axe violations on ${screen} (${locale}); fix them or add a reasoned entry to e2e-qa/axe-baseline.json`).toEqual([]);
  expect(headingFindings, `heading order on ${screen} (${locale}): use consecutive heading levels`).toEqual([]);
  // A baseline entry for this screen and locale must still match a finding (the baseline only shrinks).
  for (const e of baseline.entries.filter(matches))
    expect(result.violations.some((v) => v.id === e.rule && BLOCKING.has(v.impact ?? "")), `stale baseline entry ${e.rule} on ${screen}: remove it from axe-baseline.json`).toBe(true);
}

for (const locale of LOCALES) for (const vp of VIEWPORTS) {
  const t = (k: string): string => { const v = catalog[locale][k]; if (v === undefined) throw new Error(`missing catalog key ${k}`); return v; };
  test.describe(`axe ${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });
    const enter = async (page: Page) => {
      await page.getByLabel(t("login.user")).fill("amal");
      await page.getByLabel(t("login.password")).fill(PASSWORD);
      await page.getByRole("button", { name: t("login.submit") }).click();
      await page.getByRole("button", { name: COMPANY[locale] }).click();
      await expect(page.getByTestId("company-name")).toContainText(COMPANY[locale]);
    };

    test("sign-in and company selection", async ({ page }, testInfo) => {
      await open(page, locale);
      await scan(page, locale, "sign-in", testInfo);
      await page.getByLabel(t("login.user")).fill("amal");
      await page.getByLabel(t("login.password")).fill(PASSWORD);
      await page.getByRole("button", { name: t("login.submit") }).click();
      await expect(page.getByRole("heading", { name: t("companies.title") })).toBeVisible();
      await scan(page, locale, "company-selection", testInfo);
    });

    test("dashboard and view menu", async ({ page }, testInfo) => {
      await open(page, locale);
      await enter(page);
      await scan(page, locale, "dashboard", testInfo);
      await page.getByTestId("view-menu-button").click();
      await expect(page.getByTestId("view-menu-learning")).toBeVisible();
      await scan(page, locale, "view-menu", testInfo);
    });

    test("journal list, new entry form and validation", async ({ page }, testInfo) => {
      const api = await open(page, locale);
      await enter(page);
      api.seedJournalEntry();
      await go(page, "#/accounting/journal");
      await expect(page.getByRole("button", { name: t("jrn.new") })).toBeVisible();
      await expect(page.getByText("Rent March").first()).toBeVisible();
      await scan(page, locale, "journal-list", testInfo);
      await page.getByRole("button", { name: t("jrn.new") }).click();
      await expect(page.getByTestId("jrn-form")).toBeVisible();
      await scan(page, locale, "journal-form", testInfo);
      await page.getByLabel(t("jrn.debit")).nth(0).fill("125.5");
      await page.getByLabel(t("jrn.credit")).nth(1).fill("100");
      await expect(page.getByText(t("jrn.problem_account"))).toBeVisible();
      await scan(page, locale, "journal-form-validation", testInfo);
    });

    test("commercial documents list", async ({ page }, testInfo) => {
      await open(page, locale);
      const stamp = "2026-03-05T08:00:00Z";
      const ok = (route: Route, body: unknown) => route.fulfill({ status: 200, contentType: "application/json", headers: { "access-control-allow-origin": "http://127.0.0.1:4173", "access-control-allow-credentials": "true" }, body: JSON.stringify(body) });
      const doc = (n: number) => ({ id: `0000000${n}-2222-3333-4444-555555555555`, docType: "commercial_test", branchId: "b1", partyId: "p1", currency: "JOD", documentDate: "2026-03-05", mode: 1, status: 3, note: null,
        submittedBy: null, lastEditedBy: "u1", officialNumber: `2026-00000${n}`, approvedBy: "u2", approvedAtUtc: stamp, sealedAtUtc: stamp, exchangeRate: 1, totalNet: 100 * n, totalTax: 16 * n, totalGross: 116 * n, revision: 3, createdBy: "u1", createdAtUtc: stamp, updatedAtUtc: stamp, replayed: false,
        lines: [], events: [] });
      const docs = [doc(1), doc(2), doc(3)];
      await page.route((u) => u.pathname.startsWith("/api/v1/company/commercial-documents"), (route) => {
        const path = new URL(route.request().url()).pathname;
        if (path.endsWith("/types")) return ok(route, { types: ["commercial_test"], linkPairs: [], shortCloseTypes: [] });
        return ok(route, { documents: docs, total: docs.length });
      });
      await page.route(`${API}/api/v1/company/party-roles?**`, (route) => ok(route, { items: [], total: 0 }));
      await enter(page);
      await go(page, "#/commercial/documents");
      await expect(page.getByText("2026-000001").first()).toBeVisible();
      await scan(page, locale, "commercial-documents", testInfo);
    });

    test("company settings form", async ({ page }, testInfo) => {
      await open(page, locale);
      await enter(page);
      await go(page, "#/company/details/general");
      await expect(page.getByLabel(t("settings.date_format"))).toBeVisible();
      await scan(page, locale, "company-settings", testInfo);
    });

    test("learning panel and walkthrough overlay", async ({ page }, testInfo) => {
      const api = await open(page, locale);
      api.prefs.set("learningMode|", { value: true, revision: 1 });
      await enter(page);
      await go(page, "#/accounting/journal");
      await page.getByTestId("view-menu-button").click();
      await page.getByTestId("view-menu-learning").click();
      await expect(page.getByTestId("learning-panel")).toHaveAttribute("data-page-id", "accounting.journal");
      await scan(page, locale, "learning-panel", testInfo);
      await page.getByTestId("view-menu-button").click();
      await page.getByTestId("view-menu-learning").click();
      await go(page, "#/company/accounts");
      await page.getByTestId("help-menu-button").click();
      await page.getByTestId("help-menu").getByRole("menuitem").first().click();
      await expect(page.getByTestId("tour-counter")).toBeVisible();
      await scan(page, locale, "walkthrough", testInfo);
    });

    // V-3 extension (this slice): merged screens and menus that the first scan did not cover. Same rules; a serious or critical finding fails unless reasoned in axe-baseline.json.
    test("chart of accounts: list, editor and validation", async ({ page }, testInfo) => {
      await open(page, locale);
      await enter(page);
      await go(page, "#/company/accounts");
      await expect(page.getByRole("heading", { name: t("accounts.title"), level: 1 })).toBeVisible();
      await scan(page, locale, "chart-of-accounts", testInfo);
      await page.getByRole("button", { name: t("accounts.new") }).click();
      await expect(page.getByTestId("account-editor")).toBeVisible();
      await scan(page, locale, "account-editor", testInfo);
      await page.getByRole("button", { name: t("accounts.save") }).click();
      await expect(page.getByTestId("names-error")).toHaveCount(1);
      await scan(page, locale, "account-editor-validation", testInfo);
    });

    test("trial balance report", async ({ page }, testInfo) => {
      const api = await open(page, locale);
      api.trialBalanceRows = [
        { accountId: "a1", code: "1", nameAr: "الأصول", nameEn: "Assets", parentId: null, level: 0, isGroup: true, opening: "0.000", debit: "1500.000", credit: "300.000", closing: "1200.000" },
        { accountId: "a2", code: "1101", nameAr: "الصندوق", nameEn: "Cash", parentId: "a1", level: 1, isGroup: false, opening: "0.000", debit: "1500.000", credit: "300.000", closing: "1200.000" },
      ];
      await enter(page);
      await go(page, "#/accounting/reports");
      await expect(page.getByRole("tab", { name: t("rep.trial_balance") })).toBeVisible();
      await scan(page, locale, "trial-balance-filters", testInfo);
      await page.getByTestId("rep-form").getByRole("button", { name: t("rep.show") }).click();
      await expect(page.getByText("1101").first()).toBeVisible();
      await scan(page, locale, "trial-balance-data", testInfo);
    });

    test("File and Go menus open", async ({ page }, testInfo) => {
      await open(page, locale);
      await enter(page);
      await page.getByTestId("file-menu-button").click();
      await expect(page.getByTestId("file-import")).toBeVisible();
      await scan(page, locale, "file-menu", testInfo);
      await page.keyboard.press("Escape");
      await page.getByTestId("go-menu-button").click();
      await expect(page.getByTestId("go-menu")).toBeVisible();
      await scan(page, locale, "go-menu", testInfo);
    });

    // V-3 coverage extension: S5 tracking UI (stock document, stocktake, balances and trace) with synthetic mock data.
    test("stock document tracking panel", async ({ page }, testInfo) => {
      await open(page, locale);
      await page.route((u) => u.pathname.startsWith("/api/v1/company/stock-documents"), (route) => {
        const path = new URL(route.request().url()).pathname;
        if (path.endsWith("/capabilities")) return reply(route, { view: ["w1"], create: ["w1"], update: ["w1"], submit: ["w1"], approve: [], cancel: ["w1"], post: [], reverse: [] });
        if (path.endsWith("/warehouses")) return reply(route, { warehouses: WH });
        if (path.endsWith("/items")) return reply(route, { items: [] });
        return path.endsWith(SD_ID) ? reply(route, SD_DOC) : reply(route, { documents: [SD_SUMMARY], total: 1 });
      });
      await enter(page);
      await go(page, "#/inventory/stock-documents");
      await expect(page.locator("table.data-table")).toBeVisible();
      await scan(page, locale, "stock-documents-list", testInfo);
      await page.locator("table.data-table").getByRole("button", { name: t("inv.view") }).first().click();
      await page.locator("#sd-tracking-0").click();
      await expect(page.locator("#sd-tracking-panel")).toBeVisible();
      await scan(page, locale, "stock-document-tracking-panel", testInfo);
    });

    test("stocktake tracking editor", async ({ page }, testInfo) => {
      await open(page, locale);
      await page.route((u) => u.pathname.startsWith("/api/v1/company/stocktakes"), (route) => {
        const path = new URL(route.request().url()).pathname;
        if (path.endsWith("/capabilities")) return reply(route, { view: ["w1"], create: ["w1"], update: ["w1"], submit: ["w1"], approve: [], cancel: ["w1"] });
        if (path.endsWith("/warehouses")) return reply(route, { warehouses: WH });
        if (path.endsWith("/items")) return reply(route, { items: [] });
        return path.endsWith(STK_ID) ? reply(route, STK_DOC) : reply(route, { stocktakes: [STK_SUMMARY], total: 1 });
      });
      await enter(page);
      await go(page, "#/inventory/stocktakes");
      await expect(page.locator("table.data-table")).toBeVisible();
      await scan(page, locale, "stocktakes-list", testInfo);
      await page.locator("table.data-table").getByRole("button", { name: t("inv.view") }).first().click();
      await page.locator("#stk-tracking-0").click();
      await expect(page.getByTestId("stk-tracking-panel")).toBeVisible();
      await page.getByTestId("stk-tracking-panel").getByRole("button", { name: t("stock.tracking_editor.add") }).scrollIntoViewIfNeeded();
      await scan(page, locale, "stocktake-tracking-panel", testInfo);
    });

    test("stock balances tracking tab and trace", async ({ page }, testInfo) => {
      const api = await open(page, locale);
      api.extraPermissions.push("company.stocktracking.configure");
      await page.route(`${API}/api/v1/company/stock-balances/warehouses`, (route) => reply(route, { warehouses: [{ id: "w1", code: "W1", nameAr: WH[0]!.nameAr, nameEn: WH[0]!.nameEn }] }));
      await page.route(`${API}/api/v1/company/stock-balances?**`, (route) => reply(route, { balances: [], total: 0, totalValue: 0, asOf: null }));
      await page.route(`${API}/api/v1/company/stock-tracking/settings`, (route) => reply(route, { expiringSoonDays: 30, revision: 1, isDefault: true }));
      await page.route(`${API}/api/v1/company/stock-tracking/balances?**`, (route) => reply(route, { items: [TRACK_ROW], total: 1, expiringSoonDays: 30, operativeDate: "2026-03-05" }));
      await page.route(`${API}/api/v1/company/stock-tracking/trace/lot?**`, (route) => reply(route, { subject: { kind: "lot", id: "lot-1", itemId: "i1", itemCode: "APPLE", lotCode: "LOT-A", manufacturedOn: "2026-01-01", expiresOn: "2027-01-01", registeredExpiresOn: "2027-01-01", expiryCorrected: false, inStock: true, warehouseId: "w1", warehouseCode: "W1" }, items: [TRACE_MOVE], total: 1 }));
      await enter(page);
      await go(page, "#/inventory/stock-balances");
      await expect(page.getByTestId("stockbal-tabs")).toBeVisible();
      await scan(page, locale, "stock-balances", testInfo);
      await page.getByRole("tab", { name: t("stock.tracking_read.balances") }).click();
      await expect(page.getByTestId("stock-tracking-balances").getByText("LOT-A")).toBeVisible();
      await scan(page, locale, "stock-tracking-balances", testInfo);
      await page.getByTestId("stock-tracking-balances").getByRole("button", { name: t("stock.tracking_read.trace") }).click();
      await expect(page.getByTestId("stock-tracking-trace").getByText("RC-1")).toBeVisible();
      await scan(page, locale, "stock-tracking-trace", testInfo);
    });

    // RM-7c and related screens opened with the default mock (endpoints the mock does not implement answer with an error state, which is scanned as such), plus the cash screens.
    const ROUTES: [string, string][] = [
      ["ledger-reports", "#/accounting/reports"], ["report-center", "#/accounting/report-center"], ["financial-statements", "#/accounting/statements"], ["statement-mapping", "#/accounting/statement-mapping"],
      ["imports", "#/company/imports"], ["fiscal-closing", "#/company/fiscal-closing"], ["attachment-retention", "#/company/attachment-retention"], ["notes", "#/account/notes"], ["history", "#/company/history"],
      ["cash-movement", "#/accounting/cash-movement"], ["cash-vouchers", "#/accounting/cash-vouchers"], ["cash-transfers", "#/accounting/cash-transfers"], ["cash-accounts", "#/company/cash-accounts"], ["negative-stock", "#/inventory/negative-stock"],
    ];
    for (const [screen, hash] of ROUTES) test(`screen ${screen} (default mock)`, async ({ page }, testInfo) => {
      const api = await open(page, locale);
      api.extraPermissions.push("company.fiscalclosing.view", "company.attachmentretention.view", "company.statementmapping.view", "company.financialstatements.view", "company.cashvouchers.view", "company.cashtransfers.view", "company.negativestock.view");
      await enter(page);
      await go(page, hash);
      await expect(page.locator("h1").first()).toBeVisible();
      await page.waitForLoadState("networkidle");
      await scan(page, locale, `${screen}-default`, testInfo);
    });
  });
}
