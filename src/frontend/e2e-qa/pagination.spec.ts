import { expect, test, type Page } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { API, MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, WORKSPACE_VIEWPORTS, makeDeterministic, recorder, type Locale } from "./capture";

/**
 * Shared pagination visual QA (UI roadmap slice 4c, docs/UI-SLICE-4C-PAGINATION.md): the Parties and Stock documents lists (the two pilot screens) and, from slice 8-pag, the journal, cash voucher and cash transfer lists with 137 synthetic rows served by a
 * page-aware route, in Arabic RTL and English LTR at 1920x1080, 1366x768 and 960x600. Evidence for a reviewer to LOOK at; it asserts the state each capture is named after and approves nothing.
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;
const TOTAL = 137;
const stamp = "2026-03-01T10:00:00Z";

async function enter(page: Page, locale: Locale, t: (k: string) => string, hash: string) {
  const api = new MockApi("web");
  api.extraPermissions = ["company.parties.view", "company.stockdocs.view", "company.cashvouchers.view", "company.cashtransfers.view", "company.cashaccounts.view", "company.commercialdocs.view"];
  await makeDeterministic(page);
  await api.install(page);
  // Registered after the mock, so these win: server-side paging over synthetic rows (offset, limit and a literal search are honoured; total is the filtered count).
  await page.route(`${API}/api/v1/company/parties?**`, async (route) => {
    const u = new URL(route.request().url());
    const off = Number(u.searchParams.get("offset") ?? 0), lim = Number(u.searchParams.get("limit") ?? 50), q = (u.searchParams.get("search") ?? "").toLowerCase();
    const all = Array.from({ length: TOTAL }, (_, i) => ({ id: `p${i}`, code: `C-${String(i + 1).padStart(4, "0")}`, displayName: `${locale === "ar" ? "عميل تجريبي" : "Sample customer"} ${i + 1}`, isActive: true, linkState: 2, legalNameAr: null, legalNameEn: null, hasOpenRequest: false, revision: 1, createdAtUtc: stamp, updatedAtUtc: stamp }))
      .filter((p) => !q || `${p.code} ${p.displayName}`.toLowerCase().includes(q));
    await route.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify({ parties: all.slice(off, off + lim), total: all.length }) });
  });
  const json = (body: unknown) => async (route: import("@playwright/test").Route) => route.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify(body) });
  await page.route(`${API}/api/v1/company/parties/capabilities`, json({ view: true, create: true, update: true, submit: true, configure: true }));
  await page.route(`${API}/api/v1/company/stock-documents/capabilities`, json({ view: ["w1"], create: ["w1"], update: ["w1"], submit: ["w1"], approve: ["w1"], cancel: ["w1"], post: ["w1"], reverse: ["w1"] }));
  await page.route(`${API}/api/v1/company/stock-documents/warehouses`, json({ warehouses: [{ id: "w1", branchId: "b", code: "W1", nameAr: "المستودع الأول", nameEn: "First warehouse", isActive: true }] }));
  await page.route(`${API}/api/v1/company/stock-documents?**`, async (route) => {
    const u = new URL(route.request().url());
    const off = Number(u.searchParams.get("offset") ?? 0), lim = Number(u.searchParams.get("limit") ?? 50);
    const all = Array.from({ length: TOTAL }, (_, i) => ({ id: `d${i}`, docType: 1 + (i % 3), status: 1, number: null, documentDate: "2026-03-10", branchId: "b", sourceWarehouseId: null, targetWarehouseId: "w1", reference: `REF-${i + 1}`, lineCount: 1, revision: 1, createdAtUtc: stamp, updatedAtUtc: stamp }));
    await route.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify({ documents: all.slice(off, off + lim), total: all.length }) });
  });
  // Slice 8-pag: journal (server max 500), cash vouchers and cash transfers (server max 200): the same page-aware synthetic server.
  const paged = async (route: import("@playwright/test").Route, key: string, make: (i: number) => unknown) => {
    const u = new URL(route.request().url());
    const off = Number(u.searchParams.get("offset") ?? 0), lim = Number(u.searchParams.get("limit") ?? 100);
    const rows = Array.from({ length: Math.max(0, Math.min(lim, TOTAL - off)) }, (_, k) => make(off + k + 1));
    const extra = key === "entries" ? { can: { create: true, approve: false, post: false, reverse: false, rateOverride: false, postInSoftClosed: false } } : {};
    await route.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify({ [key]: rows, total: TOTAL, offset: off, limit: lim, ...extra }) });
  };
  await page.route(`${API}/api/v1/company/journal?**`, (route) => paged(route, "entries", (i) => ({ id: `j${i}`, number: `JV-${String(i).padStart(5, "0")}`, status: i % 4 === 0 ? "draft" : "posted", type: "normal", source: "manual", sourceKey: null, entryDate: "2026-03-10", description: `${locale === "ar" ? "قيد تجريبي" : "Sample entry"} ${i}`, branchId: "b1", baseCurrency: "JOD", baseTotal: String(i * 10), revision: 1, createdBy: "u1", createdAtUtc: stamp, updatedAtUtc: stamp, submittedBy: null, submittedAtUtc: null, postedBy: null, postedAtUtc: null, periodId: null, postedInSoftClosedPeriod: false, reversesId: null, adjustsId: null })));
  await page.route(`${API}/api/v1/company/cash-vouchers?**`, (route) => paged(route, "vouchers", (i) => ({ id: `v${i}`, kind: i % 2 ? "receipt" : "payment", cashAccountId: "ca1", branchId: "b1", currency: "JOD", voucherDate: "2026-03-05", partyId: null, reference: `REF-${i}`, note: null, status: "draft", total: i * 5, submittedBy: null, updatedBy: "u1", revision: 1, createdBy: "u1", createdAtUtc: stamp, updatedAtUtc: stamp, replayed: false, lines: [], events: [] })));
  await page.route(`${API}/api/v1/company/cash-transfers?**`, (route) => paged(route, "transfers", (i) => ({ id: `t${i}`, fromAccountId: "ca1", toAccountId: "ca2", branchId: "b1", currency: "JOD", transferDate: "2026-03-05", amount: i * 3, reference: `TR-${i}`, note: null, status: "draft", submittedBy: null, updatedBy: "u1", revision: 1, createdBy: "u1", createdAtUtc: stamp, updatedAtUtc: stamp, replayed: false, events: [] })));
  const cashAccount = (id: string, code: string) => ({ id, kind: "cashbox", code, nameAr: `صندوق ${code}`, nameEn: `Cashbox ${code}`, branchId: "b1", accountId: "g1", account: { id: "g1", code: "1101", nameAr: "الصندوق", nameEn: "Cash" }, currency: "JOD", bankName: null, bankBranchName: null, accountNumberMasked: null, hasAccountNumber: false, isActive: true, revision: 1, createdAtUtc: stamp, updatedAtUtc: stamp });
  await page.route(`${API}/api/v1/company/cash-accounts`, json({ accounts: [cashAccount("ca1", "BOX1"), cashAccount("ca2", "BOX2")], branches: [{ id: "b1", code: "MAIN", nameAr: "الرئيسي", nameEn: "Main", isActive: true }], can: { create: [], update: [], activate: [], revealNumber: [] } }));
  // Slice 8a: commercial documents (the server list returns `documents` and the exact `total`).
  await page.route(`${API}/api/v1/company/commercial-documents/types`, json({ types: ["commercial_test"], linkPairs: [], shortCloseTypes: [] }));
  await page.route(`${API}/api/v1/company/commercial-documents?**`, (route) => paged(route, "documents", (i) => ({ id: `c${i}`, docType: "commercial_test", branchId: "b1", partyId: "p1", currency: "JOD", documentDate: "2026-03-10", mode: 1, status: 1 + (i % 5), note: null, submittedBy: null, officialNumber: i % 3 ? `2026-${String(i).padStart(6, "0")}` : null, approvedBy: null, approvedAtUtc: null, sealedAtUtc: null, exchangeRate: null, totalNet: null, totalTax: null, totalGross: i * 7.5, revision: 1, createdBy: "u1", lastEditedBy: "u1", createdAtUtc: stamp, updatedAtUtc: stamp, replayed: false, lines: [], events: [] })));
  await page.route(`${API}/api/v1/company/party-roles?**`, json({ items: [], total: 0 }));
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

for (const locale of LOCALES) for (const vp of WORKSPACE_VIEWPORTS) {
  const t = (k: string): string => { const v = catalog[locale][k]; if (v === undefined) throw new Error(`missing catalog key ${k}`); return v; };
  test.describe(`pagination ${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });
    for (const [name, hash] of [["parties", "#/company/parties"], ["stock-documents", "#/inventory/stock-documents"], ["journal", "#/accounting/journal"], ["cash-vouchers", "#/accounting/cash-vouchers"], ["cash-transfers", "#/accounting/cash-transfers"], ["commercial-documents", "#/commercial/documents"]] as const) {
      test(`${name}: first page, middle page, last page and page size`, async ({ page }) => {
        const api = await enter(page, locale, t, hash);
        const shot = recorder(page, api, locale, vp);
        const bar = page.getByRole("navigation", { name: t("pg.label") });
        await expect(bar.getByRole("status")).toContainText(`1–50 ${locale === "ar" ? "من" : "of"} ${TOTAL}`);
        await expect(bar.getByTestId("paging-progress")).toHaveText(t("pg.page_of").replace("{page}", "1").replace("{pages}", "3"));
        // Direction-aware arrows: mirrored (scaleX(-1), matrix a = -1) in Arabic RTL, untouched in English LTR, for every arrow.
        for (const label of [t("pg.previous"), t("pg.next"), t("pg.first"), t("pg.last")]) {
          const tr = await bar.getByRole("button", { name: label }).locator("svg.pg-arrow").evaluate((el) => getComputedStyle(el).transform);
          expect(tr, `${label} arrow transform in ${locale}`).toBe(locale === "ar" ? "matrix(-1, 0, 0, 1, 0, 0)" : "none");
        }
        await shot(`pagination-${name}`, "first-page", { evidence: [bar] });
        await bar.getByRole("button", { name: t("pg.next") }).click();
        await expect(bar.getByRole("status")).toContainText(`51–100 ${locale === "ar" ? "من" : "of"} ${TOTAL}`);
        await shot(`pagination-${name}`, "middle-page", { evidence: [bar] });
        await bar.getByRole("button", { name: t("pg.last") }).click();
        await expect(bar.getByRole("status")).toContainText(`101–${TOTAL} ${locale === "ar" ? "من" : "of"} ${TOTAL}`);
        await expect(bar.getByRole("button", { name: t("pg.next") })).toBeDisabled();
        await shot(`pagination-${name}`, "last-page", { evidence: [bar] });
        await bar.getByRole("combobox").selectOption("25");
        await expect(bar.getByRole("status")).toContainText(`1–25 ${locale === "ar" ? "من" : "of"} ${TOTAL}`);
        await shot(`pagination-${name}`, "page-size-25", { evidence: [bar] });
      });
    }

    // R4-5: the shared list toolbar. Default state, an applied search or filter with Clear visible (also while the filters are folded), and the cleared state.
    const APPLY: Record<string, (page: Page, t: (k: string) => string) => Promise<void>> = {
      parties: async (page, t) => { await page.getByLabel(t("pty.search"), { exact: true }).fill("1"); },
      "stock-documents": async (page, t) => { await page.getByLabel(t("stock.search"), { exact: true }).fill("REF-1"); },
      journal: async (page, t) => { await page.getByLabel(t("jrn.filter_status")).selectOption("posted"); await page.getByRole("button", { name: t("jrn.apply_filters") }).click(); },
      "cash-vouchers": async (page, t) => { await page.getByLabel(t("cashd.filter_status")).selectOption("draft"); },
      "cash-transfers": async (page, t) => { await page.getByLabel(t("cashd.filter_status")).selectOption("draft"); },
      "commercial-documents": async (page, t) => { await page.getByLabel(t("commdoc.status"), { exact: true }).selectOption("1"); },
    };
    for (const [name, hash] of [["parties", "#/company/parties"], ["stock-documents", "#/inventory/stock-documents"], ["journal", "#/accounting/journal"], ["cash-vouchers", "#/accounting/cash-vouchers"], ["cash-transfers", "#/accounting/cash-transfers"], ["commercial-documents", "#/commercial/documents"]] as const) {
      test(`${name}: list toolbar default, applied (folded) and cleared`, async ({ page }) => {
        const api = await enter(page, locale, t, hash);
        const shot = recorder(page, api, locale, vp);
        const bar = page.getByRole("navigation", { name: t("pg.label") });
        const clear = page.getByRole("button", { name: t(name === "parties" ? "lt.clear_search" : name === "stock-documents" ? "lt.clear" : "lt.clear_filters") });
        const toolbar = page.locator(".list-toolbar").first();
        await expect(bar.getByRole("status")).toContainText(`1–50 ${locale === "ar" ? "من" : "of"} ${TOTAL}`);
        await expect(clear).toHaveCount(0);
        await shot(`toolbar-${name}`, "default", { evidence: [toolbar] });
        await APPLY[name]!(page, t);
        await expect(clear).toBeVisible();
        await shot(`toolbar-${name}`, "applied", { evidence: [toolbar, clear] });
        if (name !== "parties") {            // the Parties list has a search only: no folded filters
          await page.getByTestId("report-filters-toggle").first().click();
          await expect(page.getByTestId("report-filters-summary").first()).toBeVisible();
          await expect(clear).toBeVisible();   // Clear stays reachable while the filters are folded
          await shot(`toolbar-${name}`, "applied-folded", { evidence: [toolbar, clear] });
        }
        await clear.click();
        await expect(clear).toHaveCount(0);
        await expect(bar.getByRole("status")).toContainText(`1–50 ${locale === "ar" ? "من" : "of"} ${TOTAL}`);
        await shot(`toolbar-${name}`, "cleared", { evidence: [toolbar] });
      });
    }
  });
}
