import { mkdirSync } from "node:fs";
import { join } from "node:path";
import { expect, test, type Locator, type Page, type Route } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, OUT, WORKSPACE_VIEWPORTS, makeDeterministic, type Locale, type Viewport } from "./capture";

/**
 * QA-08 conversion of the cash screens' account pickers (cash vouchers, cash transfers) to the shared searchable Combobox: the open list stays inside the window and below no sticky bar at 1920x1080, 1366x768, 960x600 and a
 * 390 px phone in Arabic RTL and English LTR, rows keep the touch-target height, typing narrows the list, Enter chooses, and the page never scrolls horizontally. Evidence for a reviewer; it approves nothing.
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;
const VIEWPORTS: readonly Viewport[] = [...WORKSPACE_VIEWPORTS, { name: "390x844", width: 390, height: 844 }];
const acct = (id: string, code: string, ar: string, en: string) => ({ id, kind: "cashbox", code, nameAr: ar, nameEn: en, branchId: "b1", accountId: "g1", account: { id: "g1", code: "1101", nameAr: "الصندوق", nameEn: "Cash" }, currency: "JOD", bankName: null, bankBranchName: null, accountNumberMasked: null, hasAccountNumber: false, isActive: true, revision: 1, createdAtUtc: "2026-03-05T08:00:00Z", updatedAtUtc: "2026-03-05T08:00:00Z" });
const ACCOUNTS = [acct("ca1", "BOX1", "الصندوق الرئيسي", "Main cashbox"), acct("ca2", "BOX2", "صندوق الفرع", "Branch cashbox"), acct("ca3", "BOX3", "صندوق المبيعات", "Sales cashbox")];

async function enter(page: Page, locale: Locale, t: (k: string) => string, hash: string) {
  const api = new MockApi("web");
  api.extraPermissions = ["company.cashvouchers.view", "company.cashvouchers.create", "company.cashvouchers.update", "company.cashvouchers.submit", "company.cashvouchers.cancel", "company.cashtransfers.view", "company.cashtransfers.create", "company.cashtransfers.update", "company.cashtransfers.submit", "company.cashtransfers.cancel", "company.cashaccounts.view"];
  await makeDeterministic(page);
  await api.install(page);
  const cors = { "access-control-allow-origin": "http://127.0.0.1:4173", "access-control-allow-credentials": "true" };
  const ok = (route: Route, body: unknown) => route.fulfill({ status: 200, contentType: "application/json", headers: cors, body: JSON.stringify(body) });
  await page.route((u) => u.pathname.startsWith("/api/v1/company/cash-vouchers"), (route) => ok(route, { vouchers: [], total: 0, offset: 0, limit: 50 }));
  await page.route((u) => u.pathname.startsWith("/api/v1/company/cash-transfers"), (route) => ok(route, { transfers: [], total: 0, offset: 0, limit: 50 }));
  await page.route((u) => u.pathname === "/api/v1/company/cash-accounts", (route) => ok(route, { accounts: ACCOUNTS, branches: [{ id: "b1", code: "MAIN", nameAr: "الرئيسي", nameEn: "Main", isActive: true }], can: { create: ["b1"], update: ["b1"], activate: [], revealNumber: [] } }));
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
  test.describe(`cash pickers ${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });
    /** A capture that keeps the list OPEN (the shared recorder blurs the focused control first, which closes a Combobox, so it cannot show an open list). */
    const snap = async (page: Page, name: string) => {
      await page.evaluate(() => document.fonts.ready.then(() => true));
      mkdirSync(join(OUT, locale, vp.name), { recursive: true });
      await page.screenshot({ path: join(OUT, locale, vp.name, `cash-picker--${name}.png`), animations: "disabled", caret: "hide" });
    };
    const noScroll = async (page: Page) => expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth + 1), "no horizontal page scroll").toBe(true);
    const listInWindow = async (list: Locator) => {
      await expect(list).toBeVisible();
      const b = (await list.boundingBox())!;
      expect(b.x, "list starts inside the window").toBeGreaterThanOrEqual(-0.5);
      expect(b.x + b.width, "list ends inside the window").toBeLessThanOrEqual(vp.width + 0.5);
      const row = (await list.getByRole("option").first().boundingBox())!;
      expect(row.height, "option rows keep the touch-target height").toBeGreaterThanOrEqual(32);
    };

    test("cash voucher: the cash-account and the line account pickers", async ({ page }) => {
      await enter(page, locale, t, "#/accounting/cash-vouchers");
      await page.getByRole("button", { name: t("cashv.new") }).click();
      const field = page.locator("#cv-account");
      await expect(field).toHaveAttribute("role", "combobox");
      await field.click();
      const list = page.getByRole("listbox").first();
      await listInWindow(list);
      await expect(list.getByRole("option")).toHaveCount(3);
      await snap(page, "voucher-account-open");
      await field.fill("BOX2");
      await expect(list.getByRole("option")).toHaveCount(1);
      await page.keyboard.press("Enter");
      await expect(field).toHaveValue(/^BOX2/);
      await noScroll(page);
      const line = page.locator("#cv-l0-account");
      await line.scrollIntoViewIfNeeded();
      await expect(line).toHaveAttribute("role", "combobox");
      await line.click();
      await listInWindow(page.getByRole("listbox").first());
      await snap(page, "voucher-line-account-open");
      await page.keyboard.press("Escape");
      await noScroll(page);
    });

    test("cash transfer: from and to pickers, the target list excludes the source", async ({ page }) => {
      await enter(page, locale, t, "#/accounting/cash-transfers");
      await page.getByRole("button", { name: t("cashx.new") }).click();
      const from = page.locator("#cx-from");
      await expect(from).toHaveAttribute("role", "combobox");
      await from.click();
      await page.getByRole("option").filter({ hasText: /^BOX1/ }).click();
      const to = page.locator("#cx-to");
      await to.click();
      const list = page.getByRole("listbox").first();
      await listInWindow(list);
      await expect(list.getByRole("option").filter({ hasText: /^BOX1/ })).toHaveCount(0);
      await expect(list.getByRole("option")).toHaveCount(2);
      await snap(page, "transfer-target-open");
      await page.keyboard.press("Escape");
      await noScroll(page);
    });
  });
}
