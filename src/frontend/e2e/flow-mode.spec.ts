import { devices, expect, test, type Page } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD, type Mode } from "./mockApi";

/**
 * Flow mode policy screen (G7, D-321) through the REAL production bundle and the stateful mock of /api/v1/company/flow-mode: draft, submit, the server's refusal of both modes and of a non-independent approver,
 * approval by another person, history; Arabic RTL and English LTR, identically for the Web (cookie) and Desktop (bearer) transports. Nothing is activated by this screen.
 */
const { defaultBrowserType: _d, ...desktop } = devices["Desktop Chrome"]!;
const L = (lang: "ar" | "en") => (k: string) => catalog[lang][k]!;

async function start(page: Page, api: MockApi, lang: "ar" | "en") {
  await page.addInitScript((l) => { try { localStorage.setItem("hasm.locale", l); } catch { /* none */ } }, lang);
  await api.install(page);
  await page.goto("/");
  const label = L(lang);
  await page.locator("input[name=login]").waitFor();
  await page.getByLabel(label("login.user")).fill("amal");
  await page.getByLabel(label("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: label("login.submit") }).click();
  await page.getByRole("button", { name: /Amal Co|شركة الأمل/ }).click();
  await expect(page.getByTestId("company-name")).toBeVisible();
}

for (const mode of ["web", "desktop"] as Mode[]) {
  for (const lang of ["ar", "en"] as const) {
    test.describe(`Flow mode policy (${mode}, ${lang})`, () => {
      test.use({ ...desktop, viewport: { width: 1280, height: 800 } });

      test("draft, submit, refused self-approval, approval by another person, history", async ({ page }) => {
        const t = L(lang);
        const api = new MockApi(mode);
        await start(page, api, lang);
        await page.evaluate(() => { window.location.hash = "#/company/flow-mode"; });
        await expect(page.getByRole("heading", { level: 1, name: t("fm.title") })).toBeVisible();
        expect(await page.evaluate(() => document.documentElement.dir)).toBe(lang === "ar" ? "rtl" : "ltr");
        await expect(page.getByTestId("fm-inert")).toHaveText(t("fm.inert"));

        await page.getByTestId("fm-new").click();
        await expect(page.getByTestId("fm-modes").getByRole("radio")).toHaveCount(2);              // both modes are never offered
        await expect(page.getByTestId("fm-both-unavailable")).toHaveText(t("fm.both_unavailable"));
        await page.getByTestId("fm-flow").selectOption("sales_outbound");
        await page.getByTestId("fm-mode-direct").check();
        await page.getByTestId("fm-reason").fill("Invoice moves the stock");
        await page.getByTestId("fm-save").click();
        await expect(page.getByTestId("fm-notice")).toHaveText(t("fm.saved"));
        await page.getByTestId("fm-submit").click();
        await expect(page.getByTestId("fm-notice")).toHaveText(t("fm.submitted"));

        // the single mock user created and submitted it: the SERVER refuses the approval and the screen shows its text
        await page.getByTestId("fm-approve").click();
        await page.getByRole("dialog").getByRole("button", { name: t("fm.approve") }).click();
        await expect(page.getByTestId("fm-error")).toHaveText(t("fm.error.approver_not_independent"));
        expect(api.flowPolicies).toHaveLength(0);

        // a draft that somebody else created and submitted may be approved by this user
        const other = api.flowAsOtherCreator({ flow: "purchase_inbound", allowDirect: false, allowSeparate: true, reason: "Receipt first" });
        await page.evaluate(() => { window.location.hash = "#/company/details"; });
        await page.evaluate(() => { window.location.hash = "#/company/flow-mode"; });
        await page.getByTestId(`fm-draft-${other}`).click();
        await page.getByTestId("fm-approve").click();
        await page.getByRole("dialog").getByRole("button", { name: t("fm.approve") }).click();
        await expect(page.getByTestId("fm-notice")).toContainText(lang === "ar" ? "لم يُفعَّل أي مسار" : "No flow was activated");
        await expect(page.getByTestId("fm-effective-purchase_inbound")).toContainText(t("fm.mode.short.separate"));
        await page.getByRole("tab", { name: t("fm.tab.history") }).click();
        await expect(page.getByTestId("fm-policy-purchase_inbound-1")).toBeVisible();

        const calls = api.requests.filter((r) => r.path.startsWith("/api/v1/company/flow-mode"));
        expect(calls.length).toBeGreaterThan(5);
        expect(calls.every((r) => (mode === "web" ? r.cookie && !r.bearer : r.bearer && !r.cookie))).toBe(true);
        expect(calls.filter((r) => r.method !== "GET").every((r) => r.csrfHeader)).toBe(true);
      });

      test("shows the server's refusal of both modes, and is keyboard operable", async ({ page }) => {
        const t = L(lang);
        const api = new MockApi(mode);
        const id = api.flowAsOtherCreator({ flow: "sales_outbound", allowDirect: true, allowSeparate: true, reason: "Both", status: "draft" });
        await start(page, api, lang);
        await page.evaluate(() => { window.location.hash = "#/company/flow-mode"; });
        await page.getByTestId(`fm-draft-${id}`).focus();
        await page.keyboard.press("Enter");
        await expect(page.getByTestId("fm-both-existing")).toHaveText(t("fm.both_existing"));
        await page.getByTestId("fm-submit").focus();
        await page.keyboard.press("Enter");
        await expect(page.getByTestId("fm-error")).toHaveText(catalog[lang]["error.both_modes_requires_reconciliation_evidence"]!);
        expect(api.flowDrafts.get(id)!.status).toBe("draft");
      });
    });
  }
}
