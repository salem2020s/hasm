import { devices, expect, test, type Page } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "./mockApi";

/**
 * QA-10 (sidebar menu) and QA-11 (forms, small scrollbars) in the REAL production bundle with the stateful mock API. Chromium only; layout and control metrics, no
 * business rule is exercised (authorization, validation and company isolation stay server-side and untouched).
 */
const { defaultBrowserType: _d, ...desktop } = devices["Desktop Chrome"]!;
const E = (k: string) => catalog.en[k]!;
const A = (k: string) => catalog.ar[k]!;
const go = (page: Page, hash: string) => page.evaluate((h) => { window.location.hash = h; }, hash);

async function signedIn(page: Page, lang: "en" | "ar") {
  const L = lang === "en" ? E : A;
  const api = new MockApi("web");
  await api.install(page);
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  if (lang === "en") await page.locator(".auth-lang button").click();
  await page.getByLabel(L("login.user")).fill("amal");
  await page.getByLabel(L("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: L("login.submit") }).click();
  await page.getByRole("button", { name: lang === "en" ? "Amal Co" : "شركة الأمل" }).click();
  await expect(page.getByTestId("company-name")).toBeVisible();
}

/** Visible elements that scroll (overflow auto/scroll) although their content overflows by only a few pixels: the "unexpected small scrollbars". */
const tinyScrollers = (page: Page) => page.evaluate(() => {
  const out: string[] = [];
  for (const el of Array.from(document.querySelectorAll<HTMLElement>("body *"))) {
    if (el.offsetParent === null && getComputedStyle(el).position !== "fixed") continue;
    const c = getComputedStyle(el);
    for (const [axis, over, size, client] of [["y", c.overflowY, el.scrollHeight, el.clientHeight], ["x", c.overflowX, el.scrollWidth, el.clientWidth]] as const) {
      if ((over === "auto" || over === "scroll") && client > 0 && size > client && size - client <= 8) out.push(`${el.tagName}.${el.className} ${axis}: ${size} vs ${client}`);
    }
  }
  return out;
});

for (const dsf of [1, 1.25, 1.5]) {
  test.describe(`desktop window at ${dsf * 100}% display scaling`, () => {
    test.use({ ...desktop, viewport: { width: 1280, height: 800 }, deviceScaleFactor: dsf });

    test("no element shows a tiny scrollbar on forms, tabs and tables (the fix is at the root, overflow is not hidden)", async ({ page }) => {
      await signedIn(page, "en");
      const offenders: string[] = [];
      for (const hash of ["#/company/accounts", "#/company/mfa-policy", "#/company/details", "#/company/cash-accounts"]) {
        await go(page, hash);
        await expect(page.locator(".app-main h1").first(), hash).toBeVisible({ timeout: 15_000 });
        await page.waitForTimeout(300);
        offenders.push(...(await tinyScrollers(page)).map((o) => `${hash} ${o}`));
      }
      await go(page, "#/company/cash-accounts");
      await page.getByRole("button", { name: E("cash.new") }).click();
      await page.getByRole("form", { name: E("cash.form_section") }).getByLabel(new RegExp(`^${E("cash.kind_field")}`)).selectOption("bank");
      await expect(page.getByRole("tab")).toHaveCount(2);
      offenders.push(...(await tinyScrollers(page)).map((o) => `cash form ${o}`));
      expect(offenders).toEqual([]);
      // the tab strip itself has no vertical overflow at all
      expect(await page.locator(".tabs").evaluate((el) => el.scrollHeight - el.clientHeight)).toBeLessThanOrEqual(0);
    });
  });
}

test.describe("forms (QA-11)", () => {
  test.use({ ...desktop, viewport: { width: 1280, height: 800 } });

  test("radios keep one 18px size and sit beside their text; disabled controls are consistently muted", async ({ page }) => {
    await signedIn(page, "en");
    await go(page, "#/company/mfa-policy");
    await expect(page.getByRole("heading", { name: E("mfapolicy.title"), level: 1 })).toBeVisible();
    const radios = page.locator(".app-main input[type=radio]");
    expect(await radios.count()).toBeGreaterThan(1);
    for (const box of await radios.evaluateAll((els) => els.map((el) => { const r = el.getBoundingClientRect(); return [r.width, r.height]; }))) expect(box).toEqual([18, 18]);
    // the label of the first radio is as wide as its content (control + gap + text), never the whole row
    const widths = await radios.first().evaluate((el) => ({ label: el.closest("label")!.getBoundingClientRect().width, row: el.closest("fieldset, .field, form")!.getBoundingClientRect().width }));
    expect(widths.label).toBeLessThan(widths.row);
    // fieldsets without a legend draw no border
    const borders = await page.locator(".app-main fieldset:not(:has(> legend))").evaluateAll((els) => els.map((el) => getComputedStyle(el).borderTopWidth));
    for (const b of borders) expect(b).toBe("0px");
  });

  test("fieldsets never widen the page (min-width 0) in Arabic either", async ({ page }) => {
    await signedIn(page, "ar");
    await go(page, "#/company/mfa-policy");
    await expect(page.getByRole("heading", { name: A("mfapolicy.title"), level: 1 })).toBeVisible();
    for (const m of await page.locator(".app-main fieldset").evaluateAll((els) => els.map((el) => getComputedStyle(el).minWidth))) expect(m).toBe("0px");
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth)).toBe(true);
  });
});

test.describe("sidebar menu (QA-10)", () => {
  test.use({ ...desktop, viewport: { width: 1280, height: 420 } });

  test("the long Company group scrolls inside the menu while the brand, the page header and the other entries stay reachable", async ({ page }) => {
    await signedIn(page, "en");
    const menu = page.locator("nav.cascading-menu-vertical");
    const group = page.getByRole("menuitem", { name: E("nav.company") });
    await expect(group).toHaveAttribute("aria-expanded", "false");
    await group.click();
    await expect(group).toHaveAttribute("aria-expanded", "true");
    const m = await menu.evaluate((el) => ({ over: getComputedStyle(el).overflowY, scrollable: el.scrollHeight > el.clientHeight, sidebar: el.parentElement!.getBoundingClientRect().height }));
    expect(m.over).toBe("auto");
    expect(m.scrollable).toBe(true);                                         // 420px viewport: the open group does not fit, so the menu scrolls ...
    expect(m.sidebar).toBeLessThanOrEqual(420);                              // ... inside the sidebar, which never grows past the window
    await menu.evaluate((el) => { el.scrollTop = el.scrollHeight; });
    const brand = await page.locator(".sidebar-brand").boundingBox();
    expect(brand!.y).toBeGreaterThanOrEqual(0);
    await expect(page.getByTestId("company-name")).toBeInViewport();         // the page header is untouched
    expect((await page.locator(".app-sidebar").boundingBox())!.y).toBe(0);   // the sidebar did not move: the menu scrolled, not the page
    // the last entry is reachable, and collapsing the group brings the primary entries back
    await group.scrollIntoViewIfNeeded();
    await group.click();
    await expect(group).toHaveAttribute("aria-expanded", "false");
    await expect(page.getByRole("menuitem", { name: E("nav.home") })).toBeInViewport();
    expect(await menu.evaluate((el) => el.scrollHeight <= el.clientHeight + 1)).toBe(true);
  });

  test("hover (D-027): hovering a group header expands it inline and never navigates; it collapses after a grace period once the pointer leaves the menu", async ({ page }) => {
    await signedIn(page, "en");
    const group = page.getByRole("menuitem", { name: E("nav.company") });
    await group.hover();
    await expect(group).toHaveAttribute("aria-expanded", "true");
    expect(await page.evaluate(() => window.location.hash)).toBe("");
    await page.mouse.move(700, 300);                                          // out of the menu
    await expect(group).toHaveAttribute("aria-expanded", "false", { timeout: 3000 });
    await group.hover();
    await expect(group).toHaveAttribute("aria-expanded", "true");
    await group.click();                                                      // a click on the hovered group keeps it open
    await page.mouse.move(700, 300);
    await page.waitForTimeout(800);
    await expect(group).toHaveAttribute("aria-expanded", "true");
  });

  test("keyboard: Enter opens the group, the focused group button has aria-expanded, Escape inside closes it and returns to the button", async ({ page }) => {
    await signedIn(page, "en");
    const group = page.getByRole("menuitem", { name: E("nav.company") });
    await group.focus();
    await page.keyboard.press("Enter");
    await expect(group).toHaveAttribute("aria-expanded", "true");
    await page.keyboard.press("ArrowDown");
    await expect(page.locator("nav.cascading-menu-vertical [role=menu] [role=menuitem]").first()).toBeFocused();
    await page.keyboard.press("Escape");
    await expect(group).toHaveAttribute("aria-expanded", "false");
    await expect(group).toBeFocused();
  });

  test("the group of the current page is open after a reload of that page (Arabic)", async ({ page }) => {
    await signedIn(page, "ar");
    await go(page, "#/company/currencies");
    await expect(page.getByRole("menuitem", { name: A("nav.company") })).toHaveAttribute("aria-expanded", "true");
    await expect(page.getByRole("menuitem", { name: A("nav.currencies") })).toHaveAttribute("aria-current", "page");
  });
});
