import { expect, test, type Page } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { API, MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, WORKSPACE_VIEWPORTS, makeDeterministic, recorder, type Locale } from "./capture";

/**
 * Shared pagination visual QA (UI roadmap slice 4c, docs/UI-SLICE-4C-PAGINATION.md): the Parties and Stock documents lists (the two pilot screens) with 137 synthetic rows served by a
 * page-aware route, in Arabic RTL and English LTR at 1920x1080, 1366x768 and 960x600. Evidence for a reviewer to LOOK at; it asserts the state each capture is named after and approves nothing.
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;
const TOTAL = 137;
const stamp = "2026-03-01T10:00:00Z";

async function enter(page: Page, locale: Locale, t: (k: string) => string, hash: string) {
  const api = new MockApi("web");
  api.extraPermissions = ["company.parties.view", "company.stockdocs.view"];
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
    for (const [name, hash] of [["parties", "#/company/parties"], ["stock-documents", "#/inventory/stock-documents"]] as const) {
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
  });
}
