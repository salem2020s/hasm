import { mkdirSync } from "node:fs";
import { join } from "node:path";
import { expect, test, type Page, type Route } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { API, MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, WORKSPACE_VIEWPORTS, makeDeterministic, settle, type Locale } from "./capture";

/**
 * Guided Locate across tabs (Revision 4, slice R4-4): on a bank account (Details + Bank details tabs) the guided step points at the bank name, which lives in the INACTIVE "Bank details" tab. The explicit
 * Locate button reveals that tab, then focuses the field; typed input survives and nothing is written. The one-step procedure exists only in this test build (VITE_E2E_LOCATE=1). Arabic RTL and English LTR at
 * 1920x1080, 1366x768 and 960x600. Evidence for a reviewer to LOOK at: it asserts what the capture is named after and approves nothing.
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;
const OUT_DIR = process.env.R44_SHOTS ?? join(__dirname, "../qa-artifacts/r4-4");

async function enter(page: Page, locale: Locale, t: (k: string) => string) {
  const api = new MockApi("web");
  api.extraPermissions = ["company.cashaccounts.view", "company.cashaccounts.update", "company.cashaccounts.create"];
  api.prefs.set("learningGuided|", { value: true, revision: 1 });
  await makeDeterministic(page);
  await api.install(page);
  const json = (body: unknown) => async (route: Route) => route.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify(body) });
  const bank = { id: "ca2", kind: "bank", code: "NB1", nameAr: "البنك الوطني", nameEn: "National Bank", branchId: "b1", accountId: "g2", account: { id: "g2", code: "1102", nameAr: "البنك", nameEn: "Bank" }, currency: "JOD", bankName: "National Bank", bankBranchName: "Downtown", accountNumberMasked: "****7519", hasAccountNumber: true, isActive: true, revision: 4, createdAtUtc: "2026-01-01T00:00:00Z", updatedAtUtc: "2026-01-01T00:00:00Z" };
  await page.route(`${API}/api/v1/company/cash-accounts`, json({ accounts: [bank], branches: [{ id: "b1", code: "MAIN", nameAr: "الرئيسي", nameEn: "Main", isActive: true }], can: { create: ["b1"], update: ["b1"], activate: [], revealNumber: [] } }));
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  if (locale === "en") { await page.locator(".auth-lang button").click(); await expect(page.locator("html")).toHaveAttribute("lang", "en"); }
  await page.getByLabel(t("login.user")).fill("amal");
  await page.getByLabel(t("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: t("login.submit") }).click();
  await page.getByRole("button", { name: COMPANY[locale] }).click();
  await expect(page.getByTestId("company-name")).toContainText(COMPANY[locale]);
  await page.evaluate(() => { window.location.hash = "#/company/cash-accounts"; });
  await page.getByTestId("cash-NB1").getByRole("button", { name: t("cash.edit") }).click();
  await expect(page.getByTestId("cash-tabs")).toBeVisible();
  await page.getByTestId("view-menu-button").click();
  await page.getByTestId("view-menu-learning").click();
  await expect(page.getByTestId("guide")).toBeVisible();
  return api;
}

for (const locale of LOCALES) for (const vp of WORKSPACE_VIEWPORTS) {
  const t = (k: string): string => { const v = catalog[locale][k]; if (v === undefined) throw new Error(`missing catalog key ${k}`); return v; };
  test.describe(`guided locate ${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });

    test("Locate reveals the Bank details tab, then focuses the bank name; input survives; nothing is written", async ({ page }) => {
      const api = await enter(page, locale, t);
      const writes: string[] = [];
      page.on("request", (r) => { if (r.method() !== "GET" && r.url().includes("/cash-accounts")) writes.push(`${r.method()} ${r.url()}`); });
      await expect(page.locator("html")).toHaveAttribute("dir", locale === "ar" ? "rtl" : "ltr");
      await page.getByTestId("guide-primary").click();
      await expect(page.getByTestId("guide-step")).toBeVisible();
      const tabs = page.getByTestId("cash-tabs");
      const bankTab = tabs.getByRole("tab", { name: new RegExp(`^${t("cash.tab.bank")}`) });
      const detailsTab = tabs.getByRole("tab", { name: new RegExp(`^${t("cash.tab.details")}`) });
      await expect(detailsTab).toHaveAttribute("aria-selected", "true");
      const nameEn = page.locator("#cash-nameEn");
      await nameEn.fill("Typed before locate");

      await page.getByTestId("guide-locate").focus();
      await page.keyboard.press("Enter");                                   // keyboard only
      await expect(bankTab).toHaveAttribute("aria-selected", "true");
      const field = page.locator("#cash-bankName");
      await expect(field).toBeFocused();
      await expect(field).toHaveValue("National Bank");
      await expect(field).toBeInViewport();
      await expect(page.getByTestId("guide-locate-note")).toHaveCount(0);

      await settle(page, api);
      mkdirSync(OUT_DIR, { recursive: true });
      await page.screenshot({ path: join(OUT_DIR, `${locale}-${vp.name}.png`), animations: "disabled", caret: "hide" });   // the focus ring is kept: this is the evidence

      await detailsTab.click();
      await expect(nameEn).toHaveValue("Typed before locate");              // switching tabs never discards input
      expect(writes, "Locate and tab switches send no write").toEqual([]);
    });
  });
}
