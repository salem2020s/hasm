import { mkdirSync } from "node:fs";
import { join } from "node:path";
import { expect, test, type Locator, type Page, type Route } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, OUT, WORKSPACE_VIEWPORTS, makeDeterministic, type Locale, type Viewport } from "./capture";

/**
 * QA-08 conversion, second family: the branch pickers of the cash accounts screen (list filter and editor) and the branch and parent pickers of the cost centers editor use the shared searchable Combobox. At 1920x1080, 1366x768,
 * 960x600 and a 390 px phone in Arabic RTL and English LTR the open list stays inside the window, rows keep the touch-target height, typing narrows the list, Enter chooses and the page never scrolls horizontally.
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;
const VIEWPORTS: readonly Viewport[] = [...WORKSPACE_VIEWPORTS, { name: "390x844", width: 390, height: 844 }];
const BRANCHES = [{ id: "b1", code: "MAIN", nameAr: "الرئيسي", nameEn: "Main", isActive: true, isMain: true }, { id: "b2", code: "NORTH", nameAr: "فرع الشمال", nameEn: "North branch", isActive: true, isMain: false }, { id: "b3", code: "SOUTH", nameAr: "فرع الجنوب", nameEn: "South branch", isActive: true, isMain: false }];
const CASH = { id: "ca1", kind: "cashbox", code: "BOX1", nameAr: "الصندوق الرئيسي", nameEn: "Main cashbox", branchId: "b1", accountId: "g1", account: { id: "g1", code: "1101", nameAr: "الصندوق", nameEn: "Cash" }, currency: "JOD", bankName: null, bankBranchName: null, accountNumberMasked: null, hasAccountNumber: false, isActive: true, revision: 1, createdAtUtc: "2026-03-05T08:00:00Z", updatedAtUtc: "2026-03-05T08:00:00Z" };
const cc = (id: string, code: string, ar: string, en: string, group: boolean) => ({ id, code, nameAr: ar, nameEn: en, parentId: null, branchId: null, isGroup: group, isActive: true, canReceiveAllocations: !group, hasChildren: false, revision: 1, createdAtUtc: "2026-01-01T00:00:00Z", updatedAtUtc: "2026-01-01T00:00:00Z" });

async function enter(page: Page, locale: Locale, t: (k: string) => string, hash: string) {
  const api = new MockApi("web");
  api.extraPermissions = ["company.cashaccounts.view", "company.cashaccounts.create", "company.cashaccounts.update", "company.costcenters.view", "company.costcenters.create", "company.costcenters.update", "company.branches.view", "company.accounts.view", "company.costcenterpolicies.view", "company.costcenterpolicies.configure"];
  await makeDeterministic(page);
  await api.install(page);
  const cors = { "access-control-allow-origin": "http://127.0.0.1:4173", "access-control-allow-credentials": "true" };
  const ok = (route: Route, body: unknown) => route.fulfill({ status: 200, contentType: "application/json", headers: cors, body: JSON.stringify(body) });
  await page.route((u) => u.pathname === "/api/v1/company/cash-accounts", (route) => ok(route, { accounts: [CASH], branches: BRANCHES, can: { create: ["b1", "b2", "b3"], update: ["b1", "b2", "b3"], activate: [], revealNumber: [] } }));
  await page.route((u) => u.pathname === "/api/v1/company/cost-centers", (route) => ok(route, { costCenters: [cc("c1", "OPS", "التشغيل", "Operations", true), cc("c2", "ADM", "الإدارة", "Administration", true), cc("c3", "SAL", "المبيعات", "Sales team", false), cc("c4", "WH", "المستودع", "Warehouse team", false)], can: { create: true, update: true, activate: true, recode: true, restructure: true } }));
  await page.route((u) => u.pathname === "/api/v1/company/cost-center-policies/accounts", (route) => ok(route, { accounts: [], can: { configure: true } }));
  await page.route((u) => u.pathname === "/api/v1/company/cost-center-policies/branches", (route) => ok(route, { costCenters: [], can: { configure: true } }));
  await page.route((u) => u.pathname === "/api/v1/company/branches", (route) => ok(route, { branches: BRANCHES, limit: null, everCreated: null, can: { create: false, activate: false, designate: false, update: [] } }));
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
  test.describe(`branch and parent pickers ${locale} ${vp.name}`, () => {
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
      await page.screenshot({ path: join(OUT, locale, vp.name, `qa08-pickers--${name}.png`), animations: "disabled", caret: "hide" });
    };
    const noScroll = async (page: Page) => expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth + 1), "no horizontal page scroll").toBe(true);
    const listInWindow = async (list: Locator) => {
      await expect(list).toBeVisible();
      const b = (await list.boundingBox())!;
      expect(b.x, "list starts inside the window").toBeGreaterThanOrEqual(-0.5);
      expect(b.x + b.width, "list ends inside the window").toBeLessThanOrEqual(vp.width + 0.5);
      expect((await list.getByRole("option").first().boundingBox())!.height, "option rows keep the touch-target height").toBeGreaterThanOrEqual(32);
    };

    test("cash accounts: the branch filter and the editor branch field", async ({ page }) => {
      await enter(page, locale, t, "#/company/cash-accounts");
      const filter = page.locator("#cash-branch");
      await expect(filter).toHaveAttribute("role", "combobox");
      await filter.click();
      const list = page.getByRole("listbox").first();
      await listInWindow(list);
      await expect(list.getByRole("option")).toHaveCount(4);                          // All + three branches
      await snap(page, "cash-branch-filter-open");
      await filter.fill(locale === "ar" ? "الجنوب" : "South");
      await expect(list.getByRole("option")).toHaveCount(1);
      await page.keyboard.press("Enter");
      await noScroll(page);
      await page.getByRole("button", { name: t("cash.new") }).click();
      const field = page.locator("#cash-branchId");
      await expect(field).toHaveAttribute("role", "combobox");
      await field.click();
      await listInWindow(page.getByRole("listbox").first());
      await snap(page, "cash-branch-editor-open");
      await page.keyboard.press("Escape");
      await noScroll(page);
    });

    test("cost centers: the branch and parent fields of the editor", async ({ page }) => {
      await enter(page, locale, t, "#/company/cost-centers");
      await page.getByRole("button", { name: t("cc.new") }).click();
      const branch = page.locator("#cc-branch");
      await expect(branch).toHaveAttribute("role", "combobox");
      await branch.click();
      await listInWindow(page.getByRole("listbox").first());
      await snap(page, "cost-center-branch-open");
      await page.keyboard.press("Escape");
      const parent = page.locator("#cc-parent");
      await expect(parent).toHaveAttribute("role", "combobox");
      await parent.click();
      const list = page.getByRole("listbox").first();
      await listInWindow(list);
      await expect(list.getByRole("option")).toHaveCount(2);
      await snap(page, "cost-center-parent-open");
      await parent.fill("ADM");
      await expect(list.getByRole("option")).toHaveCount(1);
      await page.keyboard.press("Enter");
      await expect(parent).toHaveValue(/^ADM/);
      await noScroll(page);
    });

    test("cost center policies: the required-account and cost-center pickers", async ({ page }) => {
      await enter(page, locale, t, "#/company/cost-center-policies");
      const account = page.locator("#ccp-account");
      await expect(account).toHaveAttribute("role", "combobox");
      await account.click();
      await listInWindow(page.getByRole("listbox").first());
      await snap(page, "ccp-account-open");
      await page.keyboard.press("Escape");
      const center = page.locator("#ccp-center");
      await expect(center).toHaveAttribute("role", "combobox");
      await center.click();
      const list = page.getByRole("listbox").first();
      await listInWindow(list);
      await expect(list.getByRole("option")).toHaveCount(2);                          // the two leaf cost centers
      await snap(page, "ccp-center-open");
      await page.keyboard.press("Escape");
      await noScroll(page);
    });
  });
}
