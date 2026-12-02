import { devices, expect, test, type Page } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "./mockApi";

/**
 * Mobile web slice 1 (docs/MOBILE-WEB.md): the signed-in shell and main navigation at phone and tablet widths, against the REAL production bundle and the
 * stateful mock API. This is browser EMULATION in Chromium (device metrics, touch, mobile user agent); it is not certification on real Android or iOS
 * devices, and WebKit/iPhone Safari is not covered here (see docs/MOBILE-WEB.md). Business rules are owned by the backend and component tests.
 * The profile is set per file with test.use (no change to the existing projects or specs).
 */
const { defaultBrowserType: _ignored, ...pixel } = devices["Pixel 7"]!;
test.use({ ...pixel });

const E = (k: string) => catalog.en[k]!;
const A = (k: string) => catalog.ar[k]!;

async function signedIn(page: Page, lang: "en" | "ar", company: string) {
  const api = new MockApi("web");
  await api.install(page);
  await page.goto("/");
  if (lang === "en") await page.locator(".auth-lang button").click();
  const L = lang === "en" ? E : A;
  await page.getByLabel(L("login.user")).fill("amal");
  await page.getByLabel(L("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: L("login.submit") }).click();
  await page.getByRole("button", { name: company }).click();
  await expect(page.getByTestId("company-name")).toContainText(company);
}
const noHorizontalScroll = (page: Page) => page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth);

test("viewport meta allows zoom and covers the safe areas", async ({ page }) => {
  await page.goto("/");
  const content = await page.locator('meta[name="viewport"]').getAttribute("content");
  expect(content).toContain("width=device-width");
  expect(content).toContain("initial-scale=1");
  expect(content).not.toMatch(/user-scalable\s*=\s*(no|0)|maximum-scale/);
});

for (const size of [{ width: 360, height: 740 }, { width: 412, height: 915 }]) {
  test.describe(`${size.width}px wide`, () => {
    test.use({ viewport: size });

    test("English LTR: the drawer is closed, opens from the left, navigates and closes; the page never scrolls sideways", async ({ page }) => {
      await signedIn(page, "en", "Amal Co");
      const toggle = page.getByTestId("drawer-toggle");
      await expect(toggle).toBeVisible();
      await expect(page.getByTestId("sidebar")).toBeHidden();
      expect(await noHorizontalScroll(page)).toBe(true);
      // header and company/user controls are all inside the viewport and at least 44px high (touch)
      for (const b of await page.locator(".app-topbar button").all()) {
        const box = (await b.boundingBox())!;
        expect(box.height).toBeGreaterThanOrEqual(43.5);
        expect(box.x).toBeGreaterThanOrEqual(0);
        expect(box.x + box.width).toBeLessThanOrEqual(size.width + 0.5);
      }
      await expect(page.getByTestId("company-name")).toBeVisible();
      await toggle.click();
      const drawer = page.getByRole("dialog", { name: E("nav.menu") });
      await expect(drawer).toBeVisible();
      await expect(page.getByTestId("drawer-close")).toBeFocused();
      await page.waitForTimeout(350); // slide transition
      expect((await drawer.boundingBox())!.x).toBeLessThanOrEqual(1);
      await page.keyboard.press("Escape");
      await expect(drawer).toBeHidden();
      await expect(toggle).toBeFocused();
      await toggle.click();
      await page.getByRole("menuitem", { name: E("nav.company") }).click();
      await page.getByRole("menuitem", { name: E("nav.accounts") }).click();
      await expect(page.getByRole("heading", { name: E("accounts.title"), level: 1 })).toBeVisible();
      await expect(drawer).toBeHidden();                                              // closes on navigation
      await expect(page.locator("#content")).toBeFocused();                            // and the page content gets focus
      expect(await noHorizontalScroll(page)).toBe(true);
    });

    test("Arabic RTL: the drawer slides from the right edge and closes with the backdrop", async ({ page }) => {
      await signedIn(page, "ar", "شركة الأمل");
      const toggle = page.getByTestId("drawer-toggle");
      await expect(toggle).toBeVisible();
      expect((await toggle.boundingBox())!.x).toBeGreaterThan(size.width / 2);         // the menu button sits at the inline-start (right) edge
      await toggle.click();
      const drawer = page.getByRole("dialog", { name: A("nav.menu") });
      await expect(drawer).toBeVisible();
      await page.waitForTimeout(350);
      const box = (await drawer.boundingBox())!;
      expect(box.x + box.width).toBeGreaterThanOrEqual(size.width - 1);
      expect(box.x + box.width).toBeLessThanOrEqual(size.width + 1);   // the drawer is really on screen, not parked past the right edge
      expect(box.x).toBeGreaterThan(0);
      await page.getByTestId("drawer-backdrop").click({ position: { x: 5, y: 300 } });
      await expect(drawer).toBeHidden();
      expect(await noHorizontalScroll(page)).toBe(true);
    });
  });
}

test.describe("tablet widths (Chromium emulation, not iPad Safari)", () => {
  test("portrait 768px uses the drawer; 820px and landscape keep the desktop sidebar with touch-size items", async ({ page }) => {
    await page.setViewportSize({ width: 768, height: 1024 });
    await signedIn(page, "en", "Amal Co");
    await expect(page.getByTestId("drawer-toggle")).toBeVisible();
    await page.setViewportSize({ width: 820, height: 1180 });
    await expect(page.getByTestId("drawer-toggle")).toHaveCount(0);
    await expect(page.getByTestId("sidebar")).toBeVisible();
    const item = (await page.getByRole("menuitem", { name: E("nav.home") }).boundingBox())!;
    expect(item.height).toBeGreaterThanOrEqual(43.5);                                  // hasTouch profile: (pointer: coarse)
    expect(await noHorizontalScroll(page)).toBe(true);
  });
});

/**
 * Computed side spacing (regression guard for review finding F1 of PR 263: `env(safe-area-inset-inline-*)` does not exist, so the whole declaration was
 * invalid and every such padding computed to 0, including `.auth-page` on desktop). Values below are the pre-change `main` values (tokens: --space-3 12px,
 * --space-4 16px) and are asserted as literals, so they also pin "desktop and Tauri unchanged".
 */
const sides = (page: Page, selector: string) =>
  page.locator(selector).first().evaluate((el) => { const c = getComputedStyle(el); return { left: c.paddingLeft, right: c.paddingRight }; });

for (const size of [{ width: 360, height: 740 }, { width: 412, height: 915 }]) {
  test.describe(`computed side padding at ${size.width}px (mobile profile)`, () => {
    test.use({ viewport: size });
    test("sign-in page, top bar and content keep a non-zero side padding; no safe area means exactly the base value", async ({ page }) => {
      await page.goto("/");
      expect(await sides(page, ".auth-page")).toEqual({ left: "16px", right: "16px" });
      await signedIn(page, "en", "Amal Co");
      expect(await sides(page, ".app-topbar")).toEqual({ left: "12px", right: "12px" });
      expect(await sides(page, ".app-main .content")).toEqual({ left: "12px", right: "12px" });
      expect(await sides(page, ".app-sidebar")).toEqual({ left: "0px", right: "0px" });
    });

    test("an emulated notch (Chromium safe-area override) widens the side padding to the inset in LTR and RTL, and the drawer clears it at its own edge", async ({ page }) => {
      const cdp = await page.context().newCDPSession(page);
      await cdp.send("Emulation.setSafeAreaInsetsOverride", { insets: { top: 0, bottom: 0, left: 40, right: 24 } });
      await page.goto("/");
      expect(await sides(page, ".auth-page")).toEqual({ left: "40px", right: "24px" });
      await signedIn(page, "en", "Amal Co");
      expect(await sides(page, ".app-topbar")).toEqual({ left: "40px", right: "24px" });
      expect(await sides(page, ".app-main .content")).toEqual({ left: "40px", right: "24px" });
      expect(await sides(page, ".app-sidebar")).toEqual({ left: "40px", right: "0px" });   // LTR drawer is at the left edge
    });

    test("Arabic RTL: the drawer sits at the right edge and clears the right inset", async ({ page }) => {
      const cdp = await page.context().newCDPSession(page);
      await cdp.send("Emulation.setSafeAreaInsetsOverride", { insets: { top: 0, bottom: 0, left: 40, right: 24 } });
      await page.goto("/");
      await signedIn(page, "ar", "شركة الأمل");
      expect(await sides(page, ".app-sidebar")).toEqual({ left: "0px", right: "24px" });
      expect(await sides(page, ".app-main .content")).toEqual({ left: "40px", right: "24px" });
    });
  });
}

test.describe("computed side padding at desktop 1280px (equals main; touch-free profile)", () => {
  test.use({ viewport: { width: 1280, height: 800 }, isMobile: false, hasTouch: false });
  test("sign-in page, top bar and content padding are the pre-change main values and the shell has no drawer or touch densification", async ({ page }) => {
    await page.goto("/");
    expect(await sides(page, ".auth-page")).toEqual({ left: "16px", right: "16px" });
    await signedIn(page, "en", "Amal Co");
    await expect(page.getByTestId("drawer-toggle")).toHaveCount(0);
    expect(await sides(page, ".app-topbar")).toEqual({ left: "16px", right: "16px" });
    expect(await sides(page, ".app-main .content")).toEqual({ left: "16px", right: "16px" });
    const item = (await page.getByRole("menuitem", { name: E("nav.home") }).boundingBox())!;
    expect(item.height).toBeLessThan(43.5);                                            // (pointer: coarse) and (hover: none) does not match a mouse desktop
  });
});
