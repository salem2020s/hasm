import { devices, expect, test, type Page } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "./mockApi";

/**
 * Learning panel (W3-S2) in the REAL production CSS and layout: open on a page with content, instant AR <-> EN switch (RTL/LTR) with unsaved typed input
 * preserved, route-follow, close. The panel is opened from the View menu entry "Learning Mode" (W1-S2, D-286 follow-up); the interim header button no longer exists.
 */
const { defaultBrowserType: _d, ...desktop } = devices["Desktop Chrome"]!;
const E = (k: string) => catalog.en[k]!;
const A = (k: string) => catalog.ar[k]!;

async function signedIn(page: Page) {
  const api = new MockApi("web");
  api.prefs.set("learningMode|", { value: true, revision: 1 });   // lessons are the user's own opt-in since slice 6a (D-368)
  await api.install(page);
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  await page.locator(".auth-lang button").click();
  await page.getByLabel(E("login.user")).fill("amal");
  await page.getByLabel(E("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: E("login.submit") }).click();
  await page.getByRole("button", { name: "Amal Co" }).click();
  await expect(page.getByTestId("company-name")).toBeVisible();
}
const view = async (page: Page, id: string) => { await page.getByTestId("view-menu-button").click(); await page.getByTestId(`view-menu-${id}`).click(); };
const go = (page: Page, hash: string) => page.evaluate((h) => { window.location.hash = h; }, hash);

test.describe("Learning panel (real layout)", () => {
  test.use({ ...desktop, viewport: { width: 1280, height: 800 } });

  test("opens on a page with content, switches AR/EN keeping typed input, follows the route and closes", async ({ page }) => {
    await signedIn(page);
    await go(page, "#/accounting/journal");
    await expect(page.getByTestId("learning-toggle")).toHaveCount(0);
    await expect(page.getByTestId("workspace-secondary")).toHaveCount(0);
    await view(page, "learning");
    const panel = page.getByTestId("learning-panel");
    await expect(panel).toHaveAttribute("data-page-id", "accounting.journal");
    await expect(panel).toHaveAttribute("dir", "ltr");
    await expect(page.getByTestId("learning-what")).toContainText("Use journal entries to record accounting transactions");
    await expect(page.getByRole("tablist")).toHaveCount(0);
    // the region sits at the inline-end edge: right of the content in LTR
    const [main, region] = await Promise.all([page.locator(".workspace-main").boundingBox(), page.getByTestId("workspace-secondary").boundingBox()]);
    expect(region!.x).toBeGreaterThan(main!.x);

    // The panel follows the page automatically (done before typing: the app's unsaved-changes guard rightly blocks leaving a dirty editor).
    await go(page, "#/company/accounts");
    await expect(panel).toHaveAttribute("data-page-id", "company.chart-of-accounts");
    await go(page, "#/company/branches");
    await expect(page.getByTestId("learning-empty")).toBeVisible();
    await page.getByTestId("view-menu-button").click();
    await expect(page.getByTestId("view-menu-learning")).toHaveAttribute("aria-checked", "true");
    await page.keyboard.press("Escape");

    await go(page, "#/accounting/journal");
    await expect(panel).toHaveAttribute("data-page-id", "accounting.journal");
    await page.getByRole("button", { name: E("jrn.new") }).click();
    const debit = page.getByLabel(E("jrn.debit")).first();
    await debit.fill("125.5");

    // Instant language switch: panel text and direction change, the typed input is untouched.
    await page.getByRole("button", { name: "العربية" }).click();
    await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
    await expect(panel).toHaveAttribute("dir", "rtl");
    await expect(page.getByTestId("learning-what")).toContainText("تُستخدم قيود اليومية لتسجيل العمليات المحاسبية");
    await expect(page.getByLabel(A("jrn.debit")).first()).toHaveValue("125.5");
    const [main2, region2] = await Promise.all([page.locator(".workspace-main").boundingBox(), page.getByTestId("workspace-secondary").boundingBox()]);
    expect(region2!.x).toBeLessThan(main2!.x); // mirrored in RTL
    await page.getByRole("button", { name: "English" }).click();
    await expect(panel).toHaveAttribute("dir", "ltr");
    await expect(page.getByLabel(E("jrn.debit")).first()).toHaveValue("125.5");

    await page.getByTestId("workspace-close-secondary").click();
    await expect(page.getByTestId("workspace-secondary")).toHaveCount(0);
    await page.getByTestId("view-menu-button").click();
    await expect(page.getByTestId("view-menu-learning")).toHaveAttribute("aria-checked", "false");
  });
  test("Information panel shares the secondary region with Learning Mode through Tabs, shows the typed totals, keeps input, mirrors in RTL", async ({ page }) => {
    await signedIn(page);
    await go(page, "#/accounting/journal");
    await page.getByRole("button", { name: E("jrn.new") }).click();
    await view(page, "info");
    await expect(page.getByRole("tablist")).toHaveCount(0); // one panel: no Tabs, no placeholder tab
    await expect(page.getByTestId("info-panel")).toBeVisible();
    const debit = page.getByLabel(E("jrn.debit")).first();
    await debit.fill("125.5");
    await expect(page.getByTestId("info-draft-totals")).toContainText("125.5000");
    await view(page, "learning");
    await expect(page.getByRole("tab")).toHaveCount(2);
    await page.getByRole("tab", { name: E("learning.title") }).click();
    await expect(page.getByTestId("learning-panel")).toBeVisible();
    await page.getByRole("tab", { name: E("info.title") }).click();
    await page.keyboard.press("ArrowLeft"); // LTR: previous tab
    await expect(page.getByRole("tab", { name: E("learning.title") })).toHaveAttribute("aria-selected", "true");
    await expect(debit).toHaveValue("125.5");
    await page.getByRole("button", { name: "العربية" }).click();
    await expect(page.getByRole("tab", { name: A("info.title") })).toBeVisible();
    const [main, region] = await Promise.all([page.locator(".workspace-main").boundingBox(), page.getByTestId("workspace-secondary").boundingBox()]);
    expect(region!.x).toBeLessThan(main!.x);
    await expect(page.getByLabel(A("jrn.debit")).first()).toHaveValue("125.5");
  });
});
