import { expect, test, A, E, openEnglish, signedInContext, state } from "../support";
import type { BrowserContext, Locator, Page } from "@playwright/test";

/**
 * E2E-LWV3 cascading menus (SRS scenario 21.9, docs/RELEASE1-ACCEPTANCE.md item 9: "cascading menus open on hover and nothing executes before click or keyboard selection") in the REAL shell, against the real
 * API: the main navigation is the vertical `CascadingMenu` of `packages/ui/src/CascadingMenu.tsx`, built in `apps/web/src/App.tsx` from the user's permissions (entries without permission are absent, modules
 * without a feature are disabled with the "Coming soon" badge). Asserted (documented in the component's own contract AND implemented there): groups are an accordion (aria-expanded), the group of the current
 * route is open and its entry carries aria-current, a click toggles, hover expands after the hover-intent delay and never navigates, ArrowRight/ArrowLeft (mirrored in Arabic) open and close, Escape inside a group
 * closes it and returns to its button, Enter on a leaf selects it. Permitted versus denied: the administrator versus the company member without any role. Every state changed (language, viewport) is restored.
 */
const SIZES = [{ width: 1920, height: 1080 }, { width: 1366, height: 768 }, { width: 960, height: 600 }] as const;
const noHorizontalScroll = (p: Page) => p.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth);
const go = (p: Page, hash: string) => p.evaluate((h) => { window.location.hash = h; }, hash);
const hash = (p: Page) => p.evaluate(() => window.location.hash);
const bar = (p: Page, name: string) => p.getByRole("menubar", { name });
const item = (menu: Locator, name: string) => menu.getByRole("menuitem", { name, exact: true });

let adminCtx: BrowserContext, nobodyCtx: BrowserContext;
let admin: Page, nobody: Page;

test.describe("E2E-LWV3 cascading menus", () => {
  test.describe.configure({ mode: "serial" });

  test.beforeAll(async ({ browser }) => {
    adminCtx = await browser.newContext({ baseURL: state.webUrl });
    await signedInContext(adminCtx);
    admin = await adminCtx.newPage();
    await openEnglish(admin);
    nobodyCtx = await browser.newContext({ baseURL: state.webUrl });
    await signedInContext(nobodyCtx, "nobody");
    nobody = await nobodyCtx.newPage();
    await openEnglish(nobody);
  });
  test.afterAll(async () => { await adminCtx.close(); await nobodyCtx.close(); });

  test("E2E-LWV3-M1 the group of the current route is open and marked current; a click collapses and re-opens it; choosing a leaf navigates", async () => {
    const nav = bar(admin, E("nav.main"));
    await go(admin, "#/company/accounts");
    const company = item(nav, E("nav.company"));
    const accounts = item(nav, E("nav.accounts"));
    await expect(company).toHaveAttribute("aria-haspopup", "menu");
    await expect(company).toHaveAttribute("aria-expanded", "true");
    await expect(accounts).toHaveAttribute("aria-current", "page");
    await expect(admin.getByRole("heading", { name: E("accounts.title"), level: 1 })).toBeVisible();

    await company.click();
    await expect(company).toHaveAttribute("aria-expanded", "false");
    await expect(accounts).toHaveCount(0);
    expect(await hash(admin), "toggling a group never navigates").toBe("#/company/accounts");
    await company.click();
    await expect(company).toHaveAttribute("aria-expanded", "true");
    await expect(accounts).toHaveAttribute("aria-current", "page");

    await item(nav, E("nav.home")).click();                       // a leaf at the top level selects on click
    await expect.poll(() => hash(admin)).toMatch(/^#\/?$/);
    await expect(company, "the user's last group stays open for the session").toHaveAttribute("aria-expanded", "true");
  });

  test("E2E-LWV3-M2 hover expands a group after the hover-intent delay and nothing executes; leaving closes it after the grace period", async () => {
    const nav = bar(admin, E("nav.main"));
    await go(admin, "#/");
    const company = item(nav, E("nav.company"));
    if ((await company.getAttribute("aria-expanded")) === "true") await company.click();
    await expect(company).toHaveAttribute("aria-expanded", "false");
    await admin.mouse.move(0, 0);
    const before = await hash(admin);
    await company.hover();
    await expect(company, "hover expands").toHaveAttribute("aria-expanded", "true");
    expect(await hash(admin), "hover alone never navigates").toBe(before);
    await admin.mouse.move(600, 400);                              // pointer leaves the whole menu
    await expect(company, "a hover-opened group closes after the grace period").toHaveAttribute("aria-expanded", "false");
    expect(await hash(admin)).toBe(before);
  });

  test("E2E-LWV3-M3 keyboard (English, left to right): ArrowRight opens and enters a group, ArrowDown walks, Escape closes it and returns to its button, Enter selects a leaf", async () => {
    const nav = bar(admin, E("nav.main"));
    await go(admin, "#/");
    const company = item(nav, E("nav.company"));
    if ((await company.getAttribute("aria-expanded")) === "true") await company.click();
    await expect(company).toHaveAttribute("aria-expanded", "false");
    await company.focus();
    await admin.keyboard.press("ArrowRight");
    await expect(company).toHaveAttribute("aria-expanded", "true");
    const children = nav.locator("li:has(> button[aria-haspopup]) > ul [role='menuitem']");
    const first = children.first();
    await expect(first, "focus enters the group").toBeFocused();
    await admin.keyboard.press("ArrowDown");
    await expect(children.nth(1)).toBeFocused();
    await admin.keyboard.press("ArrowUp");
    await expect(first).toBeFocused();
    await admin.keyboard.press("Escape");
    await expect(company).toHaveAttribute("aria-expanded", "false");
    await expect(company).toBeFocused();
    expect(await hash(admin), "navigating the menu by keys never selects").toMatch(/^#\/?$/);

    await admin.keyboard.press("ArrowRight");
    await expect(first).toBeFocused();
    await admin.keyboard.press("Enter");
    await expect.poll(() => hash(admin)).toMatch(/^#\/company\//);
    await expect(first).toHaveAttribute("aria-current", "page");
  });

  test("E2E-LWV3-M4 Arabic (right to left): the arrow keys are mirrored, the labels are Arabic and nothing overflows", async () => {
    try {
      await go(admin, "#/");
      await admin.getByRole("button", { name: "العربية" }).click();
      await expect(admin.locator("html")).toHaveAttribute("dir", "rtl");
      const nav = bar(admin, A("nav.main"));
      const company = item(nav, A("nav.company"));
      await expect(company).toBeVisible();
      if ((await company.getAttribute("aria-expanded")) === "true") await company.click();
      await expect(company).toHaveAttribute("aria-expanded", "false");
      await company.focus();
      await admin.keyboard.press("ArrowRight");                    // the arrow facing AWAY from the content in RTL does not open
      await expect(company).toHaveAttribute("aria-expanded", "false");
      await admin.keyboard.press("ArrowLeft");                     // forward in RTL
      await expect(company).toHaveAttribute("aria-expanded", "true");
      await expect(nav.locator("li:has(> button[aria-haspopup]) > ul [role='menuitem']").first()).toBeFocused();
      await company.focus();
      await admin.keyboard.press("ArrowRight");                    // backward in RTL closes an open group
      await expect(company).toHaveAttribute("aria-expanded", "false");
      expect(await noHorizontalScroll(admin)).toBe(true);
    } finally {
      if ((await admin.locator("html").getAttribute("lang")) !== "en") await admin.getByRole("button", { name: "English" }).click();
      await expect(admin.locator("html")).toHaveAttribute("dir", "ltr");
    }
  });

  test("E2E-LWV3-M5 permitted versus denied: the member without a role has no company group, modules without a feature are disabled and inert, a direct link to a protected page is refused", async () => {
    const adminNav = bar(admin, E("nav.main"));
    await expect(item(adminNav, E("nav.company")), "the administrator is permitted").toBeVisible();
    await expect(adminNav.getByRole("menuitem", { name: new RegExp(`^${E("nav.reports")}`) })).toHaveAttribute("aria-disabled", "true");

    const nav = bar(nobody, E("nav.main"));
    await expect(item(nav, E("nav.home"))).toBeVisible();
    await expect(nav.getByRole("menuitem", { name: E("nav.company"), exact: true }), "no permission: no entry").toHaveCount(0);
    const reports = nav.getByRole("menuitem", { name: new RegExp(`^${E("nav.reports")}`) });
    await expect(reports).toHaveAttribute("aria-disabled", "true");
    await expect(reports).toContainText(E("nav.coming_soon"));
    const before = await hash(nobody);
    await reports.click({ force: true });
    expect(await hash(nobody), "a disabled entry executes nothing").toBe(before);
    await go(nobody, "#/company/accounts");
    await expect(nobody.getByTestId("forbidden"), "the route is refused as well").toBeVisible();
    await go(nobody, "#/");
  });

  test("E2E-LWV3-M6 no horizontal overflow at 1920x1080, 1366x768 and 960x600 with a group open (administrator)", async () => {
    const original = admin.viewportSize();
    try {
      await go(admin, "#/company/accounts");
      for (const size of SIZES) {
        await admin.setViewportSize(size);
        await expect(admin.getByTestId("company-name")).toBeVisible();
        expect(await noHorizontalScroll(admin), `${size.width}x${size.height}`).toBe(true);
      }
    } finally {
      if (original) await admin.setViewportSize(original);
    }
  });
});
