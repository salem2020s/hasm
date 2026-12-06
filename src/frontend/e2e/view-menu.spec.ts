import { devices, expect, test, type Page } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "./mockApi";
import { chooseAccountItem } from "./accountMenu";

/**
 * View menu and Focus Mode (W1-S2) in the REAL production CSS and layout: keyboard operation, Focus Mode hides the sidebar and the Learning panel and
 * restores the exact previous layout, typed input survives, AR RTL / EN LTR, persistence across a reload (device-local preference adapter).
 */
const { defaultBrowserType: _d, ...desktop } = devices["Desktop Chrome"]!;
const E = (k: string) => catalog.en[k]!;
const A = (k: string) => catalog.ar[k]!;

async function signedIn(page: Page, seed = false) {
  const api = new MockApi("web");
  if (seed) api.seedJournalEntry();
  await api.install(page);
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  await page.locator(".auth-lang button").click();
  await page.getByLabel(E("login.user")).fill("amal");
  await page.getByLabel(E("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: E("login.submit") }).click();
  await page.getByRole("button", { name: "Amal Co" }).click();
  await expect(page.getByTestId("company-name")).toBeVisible();
  return api;
}
const go = (page: Page, hash: string) => page.evaluate((h) => { window.location.hash = h; }, hash);
const choose = async (page: Page, id: string) => { await page.getByTestId("view-menu-button").click(); await page.getByTestId(`view-menu-${id}`).click(); };

test.describe("View menu and Focus Mode (real layout)", () => {
  test.use({ ...desktop, viewport: { width: 1280, height: 800 } });

  test("keyboard-operable menu; Focus Mode hides sidebar and Learning panel, keeps typed input, restores the layout, stores the flags", async ({ page }) => {
    await signedIn(page);
    await go(page, "#/accounting/journal");
    const btn = page.getByTestId("view-menu-button");
    // keyboard: ArrowDown opens on the first entry, Escape closes and returns focus to the button
    await btn.focus();
    await page.keyboard.press("ArrowDown");
    await expect(page.getByTestId("view-menu-learning")).toBeFocused();
    await page.keyboard.press("Escape");
    await expect(page.getByTestId("view-menu")).toHaveCount(0);
    await expect(btn).toBeFocused();

    await choose(page, "learning");
    await expect(page.getByTestId("workspace-secondary")).toBeVisible();
    await page.getByRole("button", { name: E("jrn.new") }).click();
    const debit = page.getByLabel(E("jrn.debit")).first();
    await debit.fill("77.25");
    const sidebarBox = await page.getByTestId("sidebar").boundingBox();
    expect(sidebarBox!.width).toBeGreaterThan(100);
    const contentBefore = await page.locator("#content").boundingBox();

    await choose(page, "focus");
    await expect(page.getByTestId("sidebar")).toBeHidden();
    await expect(page.getByTestId("workspace-secondary")).toHaveCount(0);
    await expect(page.getByTestId("company-name")).toBeVisible(); // top bar stays
    await expect(page.getByLabel(E("jrn.debit")).first()).toHaveValue("77.25");
    const contentFocus = await page.locator("#content").boundingBox();
    expect(contentFocus!.width).toBeGreaterThan(contentBefore!.width);

    // persisted by the device-local adapter (a reload would end the mock session, so the stored flags are checked)
    const stored = await page.evaluate(() => [localStorage.getItem("hasm.pref.v1.workspace.focus"), localStorage.getItem("hasm.pref.v1.workspace.layout")]);
    expect(stored[0]).toBe("true");
    expect(JSON.parse(stored[1]!).secondary.visible).toBe(true);

    await page.getByTestId("view-menu-button").click();
    await expect(page.getByTestId("view-menu-focus")).toHaveAttribute("aria-checked", "true");
    await page.getByTestId("view-menu-focus").click();
    await expect(page.getByTestId("sidebar")).toBeVisible();
    await expect(page.getByTestId("workspace-secondary")).toBeVisible();
    await expect(page.getByLabel(E("jrn.debit")).first()).toHaveValue("77.25");
    expect(await page.evaluate(() => localStorage.getItem("hasm.pref.v1.workspace.focus"))).toBeNull();
  });

  test("Arabic RTL: menu mirrors to the inline-end edge, labels are Arabic, Reset Workspace Layout restores the defaults", async ({ page }) => {
    await signedIn(page);
    await go(page, "#/accounting/journal");
    await page.getByRole("button", { name: "العربية" }).click();
    await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
    await page.getByTestId("view-menu-button").click();
    await expect(page.getByTestId("view-menu-focus")).toHaveText(new RegExp(A("view.focus")));
    const [b, m] = await Promise.all([page.getByTestId("view-menu-button").boundingBox(), page.getByTestId("view-menu").boundingBox()]);
    expect(Math.abs(m!.x - b!.x)).toBeLessThan(m!.width); // anchored to the button, aligned to the inline-end (left in RTL)
    expect(m!.x).toBeLessThanOrEqual(b!.x + 1);
    await page.getByTestId("view-menu-learning").click();
    await expect(page.getByTestId("workspace-secondary")).toBeVisible();
    await choose(page, "focus");
    await expect(page.getByTestId("sidebar")).toBeHidden();
    await choose(page, "reset");
    await expect(page.getByTestId("sidebar")).toBeVisible();
    await expect(page.getByTestId("workspace-secondary")).toHaveCount(0);
  });

  test("choosing Learning Mode while Focus Mode is on leaves Focus Mode and shows the panel", async ({ page }) => {
    await signedIn(page);
    await go(page, "#/accounting/journal");
    await choose(page, "learning");
    await choose(page, "focus");
    await expect(page.getByTestId("workspace-secondary")).toHaveCount(0);
    await page.getByTestId("view-menu-button").click();
    await expect(page.getByTestId("view-menu-learning")).toHaveAttribute("aria-checked", "false");
    await page.getByTestId("view-menu-learning").click();
    await expect(page.getByTestId("workspace-secondary")).toBeVisible();
    await expect(page.getByTestId("sidebar")).toBeVisible();
    await page.getByTestId("view-menu-button").click();
    await expect(page.getByTestId("view-menu-focus")).toHaveAttribute("aria-checked", "false");
    await expect(page.getByTestId("view-menu-learning")).toHaveAttribute("aria-checked", "true");
  });

  test("Calculator: View entry opens it in the side bay; keyboard 0.1 + 0.2 = 0.3; typed input survives Focus Mode; copy; Arabic RTL keeps digits left-to-right", async ({ page, context }) => {
    await context.grantPermissions(["clipboard-read", "clipboard-write"]);
    await signedIn(page);
    await go(page, "#/accounting/journal");
    await expect(page.getByTestId("calculator")).toHaveCount(0);
    await choose(page, "calculator");
    await expect(page.getByTestId("workspace-toolbay").getByTestId("calculator")).toBeVisible();
    await expect(page.getByTestId("workspace-bottom")).toHaveCount(0);
    const display = page.getByTestId("calc-display");
    await display.focus();
    await page.keyboard.type("0.1+0.2");
    await expect(page.getByTestId("calc-trace")).toContainText("0.1 +");
    await choose(page, "focus");
    await expect(page.getByTestId("calculator")).toHaveCount(0);
    await choose(page, "focus");
    await expect(page.getByTestId("calculator")).toBeVisible();
    await page.getByTestId("calc-display").focus();
    await page.keyboard.press("Enter");
    await expect(page.getByTestId("calc-display")).toHaveValue("0.3");
    await page.getByTestId("calc-copy").click();
    await expect(page.getByTestId("calc-message")).toHaveText(E("calc.copied"));
    expect(await page.evaluate(() => navigator.clipboard.readText())).toBe("0.3");
    await page.getByTestId("calc-display").focus();
    await page.keyboard.type("/0");
    await page.keyboard.press("Enter");
    await expect(page.getByTestId("calc-message")).toHaveText(E("calc.error.div0"));
    await page.getByRole("button", { name: "العربية" }).click();
    await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
    await expect(page.getByTestId("calculator")).toHaveAttribute("aria-label", A("calc.title"));
    await expect(page.getByTestId("calc-display")).toHaveCSS("direction", "ltr");
    await expect(page.getByTestId("calc-key-equals")).toHaveAttribute("aria-label", A("calc.equals"));
  });
});

test.describe("Compact filters and optional columns (W1-S3, real CSS)", () => {
  test.use({ ...desktop, viewport: { width: 1280, height: 800 } });

  test("filters collapse to a summary keeping typed values; the popover chooses optional columns; required ones stay; choices stored device-locally", async ({ page }) => {
    await signedIn(page, true);
    await go(page, "#/accounting/journal");
    await page.getByLabel(E("jrn.filter_text")).fill("Rent");
    const toggle = page.getByTestId("report-filters-toggle");
    await expect(toggle).toHaveAttribute("aria-expanded", "true");
    await toggle.click();
    await expect(toggle).toHaveAttribute("aria-expanded", "false");
    await expect(page.getByLabel(E("jrn.filter_text"))).toBeHidden();
    await expect(page.getByRole("button", { name: E("jrn.apply_filters") })).toBeVisible();
    await page.getByRole("button", { name: E("jrn.apply_filters") }).click();
    await expect(page.getByTestId("report-filters-summary")).toContainText("Rent");
    await expect(page.getByTestId("jrn-table")).toBeVisible();
    await toggle.click();
    await expect(page.getByLabel(E("jrn.filter_text"))).toHaveValue("Rent");

    const chooser = page.getByTestId("jrn-columns-toggle");
    await chooser.focus();
    await page.keyboard.press("Enter");
    await expect(chooser).toHaveAttribute("aria-expanded", "true");
    await expect(page.getByTestId("jrn-columns-number")).toBeDisabled();
    await page.getByTestId("jrn-columns-description").uncheck();
    await expect(page.getByTestId("jrn-table").getByText(E("jrn.description"), { exact: true })).toHaveCount(0);
    await expect(page.getByTestId("jrn-table").getByText(E("jrn.base_total"))).toBeVisible();
    await page.keyboard.press("Escape");
    await expect(page.getByTestId("jrn-columns-panel")).toHaveCount(0);
    await expect(chooser).toBeFocused();
    const stored = await page.evaluate(() => [localStorage.getItem("hasm.pref.v1.view.columns.journal.list"), localStorage.getItem("hasm.pref.v1.view.filters.journal.list")]);
    expect(JSON.parse(stored[0]!)).toEqual(["description"]);
    expect(stored[1]).toBeNull();                        // expanded again = the default is not stored
  });

  test("Arabic RTL: the column popover opens inside the viewport at the inline-start edge of its button", async ({ page }) => {
    await signedIn(page, true);
    await go(page, "#/accounting/journal");
    await page.getByRole("button", { name: "العربية" }).click();
    await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
    await page.getByTestId("jrn-columns-toggle").click();
    const [b, p] = await Promise.all([page.getByTestId("jrn-columns-toggle").boundingBox(), page.getByTestId("jrn-columns-panel").boundingBox()]);
    expect(p!.x + p!.width).toBeCloseTo(b!.x + b!.width, -1);           // RTL: panel aligned to the button's right (inline-start) edge
    expect(p!.x).toBeGreaterThanOrEqual(0);
    await expect(page.getByTestId("jrn-columns-toggle")).toContainText(A("view.columns"));
  });
});

test.describe("Compact filters at a narrow width (W1-S3)", () => {
  test.use({ ...desktop, viewport: { width: 390, height: 800 } });

  test("the filter toggle and the column popover stay inside the viewport and add no sideways page scroll", async ({ page }) => {
    await signedIn(page, true);
    await go(page, "#/accounting/journal");
    const width = () => page.evaluate(() => document.documentElement.scrollWidth);
    await expect(page.getByTestId("jrn-table")).toBeVisible();
    const before = await width();
    await page.getByTestId("report-filters-toggle").click();
    await page.getByTestId("jrn-columns-toggle").click();
    const p = await page.getByTestId("jrn-columns-panel").boundingBox();
    expect(p!.x).toBeGreaterThanOrEqual(0);
    expect(p!.x + p!.width).toBeLessThanOrEqual(390 + 1);
    expect(await width()).toBeLessThanOrEqual(before);                    // the new controls add no horizontal page scroll (the shell's own width is not this slice's)
  });

  test("Arabic RTL at a narrow width: the popover is flipped or clamped so it stays inside the viewport", async ({ page }) => {
    await signedIn(page, true);
    await go(page, "#/accounting/journal");
    await page.getByRole("button", { name: "العربية" }).click();
    await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
    await expect(page.getByTestId("jrn-table")).toBeVisible();
    await page.getByTestId("jrn-columns-toggle").click();
    const p = await page.getByTestId("jrn-columns-panel").boundingBox();
    expect(p!.x).toBeGreaterThanOrEqual(0);
    expect(p!.x + p!.width).toBeLessThanOrEqual(390 + 1);
  });
});

test.describe("Compact filters and optional columns on the chart of accounts (W1-S4, real CSS)", () => {
  test.use({ ...desktop, viewport: { width: 1280, height: 800 } });

  test("filters collapse keeping the typed search applied; optional columns hide, required stay; choices stored device-locally and cleared at sign-out", async ({ page }) => {
    await signedIn(page);
    await go(page, "#/company/accounts");
    await expect(page.getByTestId("account-1101")).toBeVisible();
    await page.getByLabel(E("accounts.search")).fill("4101");
    await expect(page.getByTestId("account-1101")).toHaveCount(0);
    const toggle = page.getByTestId("report-filters-toggle");
    await toggle.click();
    await expect(toggle).toHaveAttribute("aria-expanded", "false");
    await expect(page.getByLabel(E("accounts.search"))).toBeHidden();
    await expect(page.getByTestId("report-filters-summary")).toContainText("4101");
    await expect(page.getByTestId("account-4101")).toBeVisible();   // the filter still applies while collapsed
    await toggle.click();
    await expect(page.getByLabel(E("accounts.search"))).toHaveValue("4101");

    const chooser = page.getByTestId("coa-columns-toggle");
    await chooser.focus();
    await page.keyboard.press("Enter");
    await expect(page.getByTestId("coa-columns-code")).toBeDisabled();
    await expect(page.getByTestId("coa-columns-status")).toBeDisabled();
    await page.getByTestId("coa-columns-type").uncheck();
    await page.getByTestId("coa-columns-kind").uncheck();
    const table = page.locator("table.data-table");
    await expect(table.getByText(E("accounts.col_type"), { exact: true })).toHaveCount(0);
    await expect(table.getByText(E("accounts.col_status"), { exact: true })).toBeVisible();
    await expect(table.getByText(E("accounts.col_code"), { exact: true })).toBeVisible();
    await page.keyboard.press("Escape");
    const stored = await page.evaluate(() => localStorage.getItem("hasm.pref.v1.view.columns.coa"));
    expect(JSON.parse(stored!)).toEqual(["type", "kind"]);
    await chooseAccountItem(page, "nav-logout");
    await expect(page.locator("input[name=login]")).toBeVisible();
    expect(await page.evaluate(() => localStorage.getItem("hasm.pref.v1.view.columns.coa"))).toBeNull();
  });
});

test.describe("Chart of accounts at a narrow width, Arabic RTL (W1-S4)", () => {
  test.use({ ...desktop, viewport: { width: 390, height: 800 } });

  test("the column popover stays inside the viewport and the filter toggle works in RTL", async ({ page }) => {
    await signedIn(page);
    await go(page, "#/company/accounts");
    await page.getByRole("button", { name: "العربية" }).click();
    await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
    await expect(page.getByTestId("account-1101")).toBeVisible();
    await page.getByTestId("report-filters-toggle").click();
    await expect(page.getByTestId("report-filters-toggle")).toHaveAttribute("aria-expanded", "false");
    await page.getByTestId("coa-columns-toggle").click();
    const p = await page.getByTestId("coa-columns-panel").boundingBox();
    expect(p!.x).toBeGreaterThanOrEqual(0);
    expect(p!.x + p!.width).toBeLessThanOrEqual(390 + 1);
    await expect(page.getByTestId("coa-columns-toggle")).toContainText(A("view.columns"));
  });
});
