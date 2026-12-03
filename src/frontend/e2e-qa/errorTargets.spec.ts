import { mkdirSync } from "node:fs";
import { join } from "node:path";
import { expect, test, type Page, type Route } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { API, MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, makeDeterministic, settle, type Locale } from "./capture";

/**
 * Error-target resolution (Revision 4, slice R4-3): on the cash voucher editor (header + Details + Lines tabs) a validation error that lives in an INACTIVE tab is listed in the error summary;
 * activating its link reveals the tab and focuses the invalid field. Arabic RTL and English LTR at 1366x768 and 960x600. Evidence for a reviewer to LOOK at; it asserts what the capture is named
 * after and approves nothing. The focus ring is kept in the capture (the shared recorder blurs it), so the capture is written here, outside qa-artifacts.
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;
const OUT_DIR = process.env.R43_SHOTS ?? join(__dirname, "../qa-artifacts/r4-3");
const VIEWS = [{ name: "1366x768", width: 1366, height: 768 }, { name: "960x600", width: 960, height: 600 }] as const;

async function enter(page: Page, locale: Locale, t: (k: string) => string) {
  const api = new MockApi("web");
  api.extraPermissions = ["company.cashvouchers.view", "company.cashvouchers.create", "company.cashvouchers.update", "company.cashaccounts.view"];
  await makeDeterministic(page);
  await api.install(page);
  const json = (body: unknown) => async (route: Route) => route.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify(body) });
  await page.route(`${API}/api/v1/company/cash-vouchers?**`, json({ vouchers: [], total: 0, offset: 0, limit: 50 }));
  const cashAccount = { id: "ca1", kind: "cashbox", code: "BOX1", nameAr: "صندوق BOX1", nameEn: "Cashbox BOX1", branchId: "b1", accountId: "g1", account: { id: "g1", code: "1101", nameAr: "الصندوق", nameEn: "Cash" }, currency: "JOD", bankName: null, bankBranchName: null, accountNumberMasked: null, hasAccountNumber: false, isActive: true, revision: 1, createdAtUtc: "2026-01-01T00:00:00Z", updatedAtUtc: "2026-01-01T00:00:00Z" };
  await page.route(`${API}/api/v1/company/cash-accounts`, json({ accounts: [cashAccount], branches: [{ id: "b1", code: "MAIN", nameAr: "الرئيسي", nameEn: "Main", isActive: true }], can: { create: [], update: [], activate: [], revealNumber: [] } }));
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  if (locale === "en") { await page.locator(".auth-lang button").click(); await expect(page.locator("html")).toHaveAttribute("lang", "en"); }
  await page.getByLabel(t("login.user")).fill("amal");
  await page.getByLabel(t("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: t("login.submit") }).click();
  await page.getByRole("button", { name: COMPANY[locale] }).click();
  await expect(page.getByTestId("company-name")).toContainText(COMPANY[locale]);
  await page.evaluate(() => { window.location.hash = "#/accounting/cash-vouchers"; });
  return api;
}

test.describe("error summary on a touch device", () => {
  test.use({ viewport: { width: 390, height: 844 }, hasTouch: true, isMobile: true });
  test("every summary link is at least 44px high", async ({ page }) => {
    const t = (k: string): string => catalog.en[k]!;
    await enter(page, "en", t);
    await page.getByRole("button", { name: t("cashv.new") }).click();
    const form = page.getByRole("form", { name: t("cashv.form_section") });
    await form.getByRole("button", { name: t("cashd.save") }).click();
    const links = page.getByTestId("error-summary").getByRole("button");
    await expect(links.first()).toBeVisible();
    for (const box of await Promise.all((await links.all()).map((l) => l.boundingBox()))) expect(box!.height).toBeGreaterThanOrEqual(43.5);
  });
});

for (const locale of LOCALES) for (const vp of VIEWS) {
  const t = (k: string, p: Record<string, string> = {}): string => { const v = catalog[locale][k]; if (v === undefined) throw new Error(`missing catalog key ${k}`); return Object.entries(p).reduce((s, [a, b]) => s.replace(`{${a}}`, b), v); };
  test.describe(`error targets ${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });

    test("an error in an inactive tab: the summary link reveals the tab and focuses the field; the draft survives; nothing is sent", async ({ page }) => {
      const api = await enter(page, locale, t);
      const posts: string[] = [];
      page.on("request", (r) => { if (r.method() !== "GET" && r.url().includes("/cash-vouchers")) posts.push(`${r.method()} ${r.url()}`); });
      await page.getByRole("button", { name: t("cashv.new") }).click();
      const form = page.getByRole("form", { name: t("cashv.form_section") });
      await expect(form).toBeVisible();
      await form.getByLabel(new RegExp(`^${t("cashv.reference")}`)).fill("REF-77");
      await form.getByLabel(new RegExp(t("cashv.date"))).fill("");
      await form.getByRole("button", { name: t("cashd.save") }).click();
      const summary = page.getByTestId("error-summary");
      await expect(summary).toBeVisible();
      await expect(summary).toBeFocused();   // a failed Save hands the focus to the summary once
      await expect(form.getByRole("tab", { name: new RegExp(`^${t("cashv.tab.details")}`) })).toHaveAttribute("aria-selected", "true");   // the failed Save revealed Details (the date)
      await expect(form.getByRole("tab", { name: new RegExp(`^${t("cashv.tab.lines")}`) })).toHaveAttribute("aria-selected", "false");   // Lines is inactive and holds errors too

      const amount = `${t("cashv.line_n", { n: "1" })} — ${t("cashv.line_amount")}`;
      await summary.getByRole("button", { name: new RegExp(amount) }).click();
      await expect(form.getByRole("tab", { name: new RegExp(`^${t("cashv.tab.lines")}`) })).toHaveAttribute("aria-selected", "true");
      const field = form.getByLabel(amount);
      await expect(field).toBeFocused();
      await expect(field).toHaveAttribute("aria-invalid", "true");
      await expect(page.locator("html")).toHaveAttribute("dir", locale === "ar" ? "rtl" : "ltr");
      await expect(summary).toBeInViewport();
      await expect(field).toBeInViewport();

      await settle(page, api);
      mkdirSync(OUT_DIR, { recursive: true });
      await form.screenshot({ path: join(OUT_DIR, `${locale}-${vp.name}.png`), animations: "disabled", caret: "hide" });   // the form only: record identity, summary, tabs, focused field

      await form.getByRole("tab", { name: new RegExp(`^${t("cashv.tab.details")}`) }).click();
      await expect(form.getByLabel(new RegExp(`^${t("cashv.reference")}`))).toHaveValue("REF-77");
      expect(posts, "no write is sent by tab switches or link activation").toEqual([]);
    });
  });
}
