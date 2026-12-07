import { expect, test } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { API, MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, WORKSPACE_VIEWPORTS, makeDeterministic, recorder } from "./capture";

const FORMS = [
  { path: "company/accounts", name: "chart-editor", button: "accounts.new", fields: ["ac-code", "ac-nameAr", "ac-nameEn", "ac-type"] },
  { path: "accounting/cash-transfers", name: "cash-transfer", button: "cashx.new", fields: ["cx-from", "cx-to", "cx-date", "cx-amount", "cx-note"] },
  { path: "company/currencies", name: "currencies", fields: ["c-base", "c-extra"] },
  { path: "company/fiscal-years", name: "fiscal-years", button: "fiscal.new", fields: ["fy-name", "fy-month", "fy-year", "fy-type"] },
  { path: "company/numbering", name: "numbering", fields: ["np-journal", "ns-journal", "nw-journal"] },
] as const;

const RANGES: Record<string, readonly [number, number]> = {
  xs: [72, 128], s: [144, 208], m: [192, 352], l: [256, 480], xl: [320, 672], fluid: [256, 1024],
};

for (const locale of LOCALES) for (const viewport of WORKSPACE_VIEWPORTS) for (const form of FORMS) {
  test(`RM-7a ${form.name} ${locale} ${viewport.name}`, async ({ page }) => {
    await page.setViewportSize(viewport);
    await makeDeterministic(page);
    const t = (key: string) => catalog[locale][key]!;
    const api = new MockApi("web");
    api.extraPermissions = ["company.cashtransfers.view", "company.cashtransfers.create",
      "company.currencies.update", "company.fiscalyears.view", "company.numbering.view"];
    await api.install(page);
    const branch = { id: "b1", code: "MAIN", nameAr: "الرئيسي", nameEn: "Main", isActive: true };
    const fixtures = {
      "cash-transfers": { transfers: [], total: 0 },
      "cash-accounts": {
        accounts: ["BOX1", "BOX2"].map((code) => ({
          id: code, code, nameAr: code, nameEn: code, kind: "cashbox", currency: "JOD", branchId: branch.id, isActive: true,
        })),
        branches: [branch], can: { create: ["b1"], update: ["b1"], activate: [], revealNumber: [] },
      },
      "currencies/reference": { currencies: [{ code: "JOD", nameEn: "Dinar", minorUnits: 3 }, { code: "EUR", nameEn: "Euro", minorUnits: 2 }] },
      "fiscal-years": { years: [], today: "2026-03-05", closeChecksImplemented: true, can: { create: true, viewRequests: false } },
      numbering: { rules: [{ docType: "journal", prefix: "JV", separator: "-", width: 5, perBranch: false,
        perFiscalYear: true, revision: 1, configured: true, numbersIssued: false }], can: { configure: true } },
    };
    for (const [path, json] of Object.entries(fixtures)) {
      await page.route((url) => url.href.startsWith(`${API}/api/v1/company/${path}`) && url.pathname === `/api/v1/company/${path}`,
        (route) => route.fulfill({ json, headers: { "access-control-allow-origin": "http://127.0.0.1:4173", "access-control-allow-credentials": "true" } }));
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
    await page.evaluate((path) => { location.hash = `#/${path}`; }, form.path);
    if ("button" in form) await page.getByRole("button", { name: t(form.button), exact: true }).click();

    const fields = [];
    for (const id of form.fields) {
      const field = page.locator(`.field:has(#${id})`);
      await expect(field).toBeVisible();
      const { role, width } = await field.evaluate((element) => ({
        role: element.getAttribute("data-field-size") ?? "",
        width: Math.round(element.getBoundingClientRect().width),
      }));
      expect(RANGES[role], `${id} has a semantic role`).toBeDefined();
      const [min, max] = RANGES[role]!;
      expect(width, `${id} is usable`).toBeGreaterThanOrEqual(min - 1);
      expect(width, `${id} respects its role maximum`).toBeLessThanOrEqual(max + 1);
      fields.push({ id, role, width });
    }
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(viewport.width + 1);
    console.log("RM7A", JSON.stringify({ locale, viewport: viewport.name, form: form.name, fields }));
    if (form.name === "cash-transfer") {
      await page.getByRole("form", { name: t("cashx.form_section") })
        .evaluate((element) => element.scrollIntoView({ block: "center" }));
    }
    await recorder(page, api, locale, viewport)("rm7a", form.name);
  });
}
