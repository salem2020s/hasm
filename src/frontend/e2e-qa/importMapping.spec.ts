import AxeBuilder from "@axe-core/playwright";
import { expect, test, type Page, type Route } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { API, MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, WORKSPACE_VIEWPORTS, makeDeterministic, recorder, type Locale, type Viewport } from "./capture";

/**
 * Revision 5, slice R5-B7 visual QA: the import mapping table (requirement, reading rule, opt-in sample values, duplicate-column and missing-field notes), in Arabic RTL and
 * English LTR at 1920x1080, 1366x768, 960x600 and a 390 px phone. Evidence for a reviewer to LOOK at; it asserts the state each capture is named after and approves nothing.
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;
const VIEWPORTS: readonly Viewport[] = [...WORKSPACE_VIEWPORTS, { name: "390x844", width: 390, height: 844 }];
const stamp = "2026-03-01T10:00:00Z";
const CODES = ["chart-of-accounts", "parties", "inventory-units", "inventory-groups", "inventory-items"] as const;
const batch = (id: string, adapter: string, fileName: string, status: string) => ({
  id, adapter, adapterVersion: 1, status, fileName, fileKind: "csv", fileSize: 120, fileSha256: "abcdef", keyId: "k1", options: { headers: [], headerRow: 1, encoding: "utf-8", delimiter: ",", sheet: 0 }, sheets: [],
  rowCount: 12, rowsHash: "r", planHash: null, revision: 1, createdBy: "u1", createdAtUtc: stamp, updatedAtUtc: stamp, submittedBy: null, submittedAtUtc: null, expiresAtUtc: "2026-04-01T10:00:00Z", terminalAtUtc: null,
  originalAvailable: true, rowsAvailable: true, purgeAfterUtc: null, mapping: null, plan: null, result: null,
});
const B = { ...batch("b1", "chart-of-accounts", "accounts.csv", "staged"), options: { headers: ["Code", "Name", "Opening"], headerRow: 1, encoding: "utf-8", delimiter: ",", sheet: 0 } };
const FIELDS = [
  { key: "code", nameAr: "الرمز", nameEn: "Code", type: "code", required: true, maxLength: 20, isKey: true },
  { key: "name", nameAr: "الاسم", nameEn: "Name", type: "text", required: true, maxLength: 60, isKey: false },
  { key: "opening", nameAr: "الرصيد الافتتاحي", nameEn: "Opening balance", type: "decimal", required: false, maxLength: 20, isKey: false },
];
const MAPPING = { fields: { code: { column: 0, default: null }, name: { column: 1, default: null } }, options: { decimalSeparator: ".", thousandsSeparator: ",", dateFormat: "yyyy-MM-dd" } };

async function enter(page: Page, locale: Locale, t: (k: string) => string, events?: (route: Route) => Promise<void>, withErrors = false) {
  const api = new MockApi("web");
  api.extraPermissions = ["company.imports.view", "company.imports.upload", "company.imports.cancel"];
  await makeDeterministic(page);
  await api.install(page);
  const json = (body: unknown) => async (route: Route) => route.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify(body) });
  await page.route(`${API}/api/v1/company/imports/adapters`, json({ adapters: CODES.map((code, i) => ({ code, version: 1, nameAr: ["دليل الحسابات", "الأطراف", "وحدات القياس", "مجموعات المواد", "المواد والخدمات"][i], nameEn: ["Chart of accounts", "Parties", "Units of measure", "Item groups", "Items and services"][i], canUpload: true })), limits: { maxFileBytes: 10485760, maxRows: 50000, maxColumns: 50, formats: ["xlsx", "csv"], encodings: ["utf-8"] } }));
  await page.route(`${API}/api/v1/company/imports/settings`, json({ settings: { retentionDays: 30, pendingExpiryDays: 30, revision: 1, configured: true }, can: { configure: false } }));
  await page.route(`${API}/api/v1/company/imports/?**`, json({ imports: [B] }));
  await page.route(`${API}/api/v1/company/imports/`, json({ imports: [B] }));
  await page.route(`${API}/api/v1/company/imports/b1`, json(withErrors ? {
    ...B, status: "validated", mapping: MAPPING, plan: {
      summary: { total: 3, valid: 1, exact: 0, invalid: 1, conflict: 1, resolved: 0, operations: 1, blocking: 2 },
      reconciliation: [], canApply: false,
    },
  } : B));
  await page.route(`${API}/api/v1/company/imports/b1/events`, events ?? json({ events: [] }));
  await page.route(`${API}/api/v1/company/imports/b1/decisions`, json({ decisions: [] }));
  await page.route(`${API}/api/v1/company/imports/b1/fields`, json({ fields: FIELDS, resolutions: [], options: { decimalSeparators: [".", ","], thousandsSeparators: ["", ","], dateFormats: ["yyyy-MM-dd"] } }));
  await page.route(`${API}/api/v1/company/imports/b1/mapping/suggestion`, json({ mapping: MAPPING }));
  await page.route(`${API}/api/v1/company/imports/b1/rows?**`, async (route) => {
    const status = Number(new URL(route.request().url()).searchParams.get("status"));
    const rows = [["1010", "Cash", "1,200.50"], ["1020", "", ""], ["2010", "Suppliers payable control account", "0"]].map((cells, i) => ({
      rowNo: i + 2, cells, status: withErrors ? i + 2 : 1, normalized: withErrors && i === 0 ? { code: "1010", name: "Cash · validated" } : null,
      issues: withErrors && i > 0 ? [{ code: i === 1 ? "required" : "conflict_without_resolution", field: "name" }] : [],
      resolution: null, operation: null, explanation: null, allowedResolutions: null,
    })).filter((row) => !status || row.status === status);
    await json({ headers: B.options.headers, total: rows.length, offset: 0, rows })(route);
  });
  await page.route(`${API}/api/v1/company/imports/templates?**`, json({ templates: [] }));
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  if (locale === "en") { await page.locator(".auth-lang button").click(); await expect(page.locator("html")).toHaveAttribute("lang", "en"); }
  await page.getByLabel(t("login.user")).fill("amal");
  await page.getByLabel(t("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: t("login.submit") }).click();
  await page.getByRole("button", { name: COMPANY[locale] }).click();
  await expect(page.getByTestId("company-name")).toContainText(COMPANY[locale]);
  await page.evaluate(() => { window.location.hash = "#/company/imports"; });
  await page.getByTestId("imp-list").getByRole("button", { name: t("imp.open") }).click();
  await expect(page.getByTestId("imp-wizard")).toBeVisible();
  await expect(page).toHaveURL(/#\/company\/imports\?batch=b1$/);
  return api;
}

for (const locale of LOCALES) for (const vp of VIEWPORTS) {
  const t = (k: string): string => { const v = catalog[locale][k]; if (v === undefined) throw new Error(`missing catalog key ${k}`); return v; };
  test.describe(`import mapping aids ${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });
    test("default, sample on and duplicate states", async ({ page }) => {
      const api = await enter(page, locale, t);
      const shot = recorder(page, api, locale, vp);
      const table = page.getByTestId("imp-mapping");
      const dialog = page.getByTestId("imp-wizard");
      const progress = dialog.getByRole("progressbar");
      const back = dialog.getByRole("button", { name: t("imp.stage.previous"), exact: true });
      const next = dialog.getByRole("button", { name: t("imp.stage.continue"), exact: true });
      const mapping = dialog.getByRole("heading", { name: t("imp.step.map"), exact: true });
      await expect(mapping).toBeFocused();
      await expect(progress).toHaveAttribute("aria-valuenow", "3");
      await expect(dialog.locator(".import-stage:visible")).toHaveCount(1);
      await back.press("Enter");
      await expect(dialog.getByRole("heading", { name: t("imp.step.read"), exact: true })).toBeFocused();
      await expect(progress).toHaveAttribute("aria-valuenow", "2");
      await expect(table).toBeHidden();
      await next.press("Enter");
      await expect(mapping).toBeFocused();
      await expect(dialog.locator(".import-stage:visible")).toHaveCount(1);
      const save = dialog.getByRole("button", { name: t("imp.stage.save_close"), exact: true });
      const cancel = dialog.getByRole("button", { name: t("imp.stage.cancel_operation"), exact: true });
      const x = async (control: typeof save) => (await control.boundingBox())!.x;
      if (vp.width >= 960) expect(await x(save) < await x(next)).toBe(locale === "en");
      await expect(cancel).toBeInViewport();
      const target = table.getByRole("row").last().getByRole("combobox");
      await target.selectOption("opening");
      await expect(target).toHaveValue("opening");

      await expect(page.getByTestId("imp-sample-code")).toHaveCount(0);
      await shot("import-mapping", "default", { evidence: [table] });
      await page.getByTestId("imp-sample-toggle").check();
      await expect(page.getByTestId("imp-source-sample-0")).toContainText("1010");
      await shot("import-mapping", "sample-on", { evidence: [table, save, cancel, back, next] });
      if (vp.width === 960) {
        const { violations } = await new AxeBuilder({ page }).include("[data-testid=imp-wizard]")
          .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa"]).analyze();
        expect(violations.filter(({ impact }) => impact === "serious" || impact === "critical")).toEqual([]);
      }
      await page.locator("summary").filter({ hasText: t("imp.mapx.field_assignments") }).click();
      await expect(page.getByTestId("imp-sample-code")).toContainText("1010");
      await page.getByLabel(`${locale === "ar" ? "الاسم" : "Name"} — ${t("imp.map_column")}`).selectOption("0");
      await expect(page.getByTestId("imp-map-dup-summary")).toBeVisible();
      await expect(page.locator("html")).toHaveAttribute("dir", locale === "ar" ? "rtl" : "ltr");
      expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth), "no horizontal page scroll").toBe(true);
      await shot("import-mapping", "duplicate", { evidence: [table, page.getByTestId("imp-map-dup-summary")] });
      await cancel.click();
      await expect(dialog.getByRole("dialog")).toBeVisible();
      await page.keyboard.press("Escape");
      await expect(dialog.getByRole("dialog")).toHaveCount(0);
      await expect(dialog).toBeVisible();
      await page.keyboard.press("Escape");
      await expect(dialog).toHaveCount(0);
      await expect(page.getByTestId("imp-list").getByRole("button", { name: t("imp.open") })).toBeFocused();
    });
  });
}

for (const locale of LOCALES) for (const viewport of VIEWPORTS) {
  test(`RM-8e import error report ${locale} ${viewport.name}`, async ({ page }) => {
    await page.setViewportSize(viewport);
    const t = (key: string) => catalog[locale][key]!;
    const api = await enter(page, locale, t, undefined, true);
    const shot = recorder(page, api, locale, viewport);
    if (viewport.width === 960) {
      await page.getByRole("button", { name: t("imp.stage.previous"), exact: true }).press("Enter");
      const mapping = page.getByTestId("imp-mapping");
      await expect(mapping).toBeVisible();
      await expect(mapping).not.toContainText("Cash · validated");
      await page.getByTestId("imp-sample-toggle").check();
      await expect(mapping).toContainText("Cash · validated");
      await expect(mapping).toContainText(t("imp.issue.required"));
      const { violations } = await new AxeBuilder({ page }).include("#import-step-map")
        .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa"]).analyze();
      expect(violations.filter(({ impact }) => impact === "serious" || impact === "critical")).toEqual([]);
      await mapping.getByRole("row").last().getByRole("combobox").selectOption("opening");
      await expect(mapping).not.toContainText("Cash · validated");
      await expect(page.locator("#import-step-map")).toContainText(t("imp.mapx.preview_pending"));
      await mapping.getByRole("row").last().getByRole("combobox").selectOption("");
      await page.getByRole("button", { name: t("imp.stage.continue"), exact: true }).press("Enter");
    }
    const rows = page.getByRole("tab", { name: t("imp.rows_title") });
    await rows.press(locale === "ar" ? "ArrowLeft" : "ArrowRight");
    const report = page.getByRole("tab", { name: t("imp.error_report") });
    await expect(report).toBeFocused();
    const panel = page.getByRole("tabpanel", { name: t("imp.error_report") });
    const table = panel.getByTestId("imp-rows");
    await expect(table).toContainText(t("imp.issue.required"));
    await expect(table.locator("tbody tr")).toHaveCount(1);
    await expect(table.getByText("Cash")).toHaveCount(0);
    await expect(panel.getByTestId("imp-decide")).toHaveCount(0);
    if (viewport.width === 960) {
      const { violations } = await new AxeBuilder({ page }).include("#import-step-validate")
        .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa"]).analyze();
      expect(violations.filter(({ impact }) => impact === "serious" || impact === "critical")).toEqual([]);
    }
    await shot("import-error-report", "invalid", { evidence: [panel] });
    await panel.getByLabel(t("imp.filter"), { exact: true }).selectOption("4");
    await expect(table).toContainText(t("imp.issue.conflict_without_resolution"));
    await expect(table.locator("tbody tr")).toHaveCount(1);
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(viewport.width + 1);
  });
}

const HISTORY_VIEWS = [...WORKSPACE_VIEWPORTS,
  { name: "2560x1440", width: 2560, height: 1440 },
  { name: "1600x900", width: 1600, height: 900 },
  { name: "1280x720", width: 1280, height: 720 },
  { name: "1024x768", width: 1024, height: 768 },
] as const;

for (const locale of LOCALES) for (const viewport of HISTORY_VIEWS) {
  test(`RM-8e import history ${locale} ${viewport.name}`, async ({ page }) => {
    await page.setViewportSize(viewport);
    const t = (key: string) => catalog[locale][key]!;
    let reads = 0;
    const api = await enter(page, locale, t, async (route) => {
      reads += 1;
      if (reads === 1) {
        await route.fulfill({ status: 503, json: { error: "unavailable" } });
        return;
      }
      await route.fulfill({
        json: { events: [{ id: 1, kind: "uploaded", atUtc: stamp }] },
      });
    });
    await page.getByRole("button", { name: t("imp.stage.previous"), exact: true }).press("Enter");
    const error = page.getByTestId("imp-events-error");
    const shot = recorder(page, api, locale, viewport);
    await expect(error).toHaveText(new RegExp(t("imp.events_error")));
    await shot("import-history", "failed", { evidence: [error] });
    await error.getByRole("button", { name: t("retry") }).press("Enter");
    const history = page.getByTestId("imp-events");
    await expect(history).toContainText("uploaded");
    await expect(history.locator("time")).toHaveAttribute("datetime", stamp);
    await expect(page.locator("html")).toHaveAttribute("dir", locale === "ar" ? "rtl" : "ltr");
    expect(reads).toBe(2);
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(viewport.width + 1);
    await shot("import-history", "recovered", { evidence: [history] });
  });
}
