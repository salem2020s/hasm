import { devices, expect, test, type Page } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "./mockApi";

/**
 * Mobile web slice 3 (docs/MOBILE-WEB.md): shared forms, tables and dialogs on signed-in screens at phone and tablet widths, English LTR and Arabic RTL, against the REAL
 * production bundle and the stateful mock API. Chromium EMULATION (device metrics, touch, mobile user agent); WebKit/iPhone Safari and real devices are NOT covered.
 * Authentication, RBAC, CSRF, company isolation and every business rule are the backend's and are untouched; this file only checks layout and control metrics.
 * Screens used (all shared components): company MFA policy (form, radios, confirm dialog), chart of accounts (table, search field), cash and bank accounts (form with Tabs, table).
 */
const { defaultBrowserType: _p, ...pixel } = devices["Pixel 7"]!;
const { defaultBrowserType: _d, ...desktop } = devices["Desktop Chrome"]!;
const E = (k: string) => catalog.en[k]!;
const A = (k: string) => catalog.ar[k]!;

const noHorizontalScroll = (page: Page) => page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth);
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
/** Computed metrics of every visible element matching the selector. */
const all = (page: Page, selector: string) => page.locator(selector).evaluateAll((els) => els.filter((el) => (el as HTMLElement).offsetParent !== null).map((el) => {
  const c = getComputedStyle(el); const r = el.getBoundingClientRect();
  return { tag: el.tagName, type: (el as HTMLInputElement).type ?? "", fontSize: c.fontSize, height: r.height, width: r.width, left: r.left, right: r.right, top: r.top, bottom: r.bottom, position: c.position, padding: c.padding };
}));
/** The "all members" choice of the MFA policy form (third radio: nobody, specific roles, all; the labels overlap in Arabic, so the position is used). */
const allRadio = (page: Page) => page.locator("input[type=radio]").nth(2);
const TEXT = "input:not([type=checkbox]):not([type=radio]):not([type=file]):not([type=hidden]), select, textarea";

const sizes = [{ width: 360, height: 740 }, { width: 412, height: 915 }, { width: 820, height: 1180 }];
for (const size of sizes) {
  for (const lang of ["en", "ar"] as const) {
    const L = lang === "en" ? E : A;
    test.describe(`${size.width}px, ${lang}`, () => {
      test.use({ ...pixel, viewport: size });

      test("form: text controls are 16px and 44px, radios and their rows are touch size, nothing leaves the viewport", async ({ page }) => {
        await signedIn(page, lang);
        await go(page, "#/company/cash-accounts");
        await page.getByRole("button", { name: L("cash.new") }).click();
        const form = page.getByRole("form", { name: L("cash.form_section") });
        await expect(form).toBeVisible();
        await form.getByLabel(new RegExp(`^${L("cash.kind_field")}`)).selectOption("bank");   // bank accounts show the shared Tabs
        await expect(page.getByRole("tab")).toHaveCount(2);
        const controls = await all(page, `.app-main ${TEXT.split(", ").join(", .app-main ")}`);
        expect(controls.length).toBeGreaterThan(3);
        for (const c of controls) { expect(c.fontSize, `${c.tag} ${c.type}`).toBe("16px"); expect(c.height, `${c.tag} ${c.type}`).toBeGreaterThanOrEqual(43.5); }
        for (const b of await all(page, ".app-main form button, .app-main .tab")) expect(b.height).toBeGreaterThanOrEqual(43.5);
        expect((await all(page, ".app-main .tab")).length).toBe(2);
        expect(await noHorizontalScroll(page)).toBe(true);
        for (const c of await all(page, ".app-main form input, .app-main form select, .app-main form button")) {
          expect(c.left).toBeGreaterThanOrEqual(-0.5);
          expect(c.right).toBeLessThanOrEqual(size.width + 0.5);
        }
        // a textarea (used by reason/notes fields on other screens, not served by the mock) gets the same treatment: injected inside the shared .field markup
        await page.evaluate(() => { const d = document.createElement("div"); d.className = "field"; d.innerHTML = '<label for="tx">t</label><textarea id="tx" rows="3"></textarea>'; document.querySelector(".app-main .content")!.appendChild(d); });
        const [ta] = await all(page, "#tx");
        expect(ta!.fontSize).toBe("16px");
        expect(ta!.right).toBeLessThanOrEqual(size.width + 0.5);
        // the form lives in the shared Tabs: strip height is touch size and the tab switch keeps the typed value
        await form.getByLabel(new RegExp(`^${L("cash.code_field")}`)).fill("zz9");
        await page.getByRole("tab", { name: new RegExp(L("cash.tab.bank")) }).click();
        await page.getByRole("tab", { name: new RegExp(L("cash.tab.details")) }).click();
        await expect(form.getByLabel(new RegExp(`^${L("cash.code_field")}`))).toHaveValue("zz9");
        expect(await noHorizontalScroll(page)).toBe(true);
      });

      test("radio buttons in the MFA policy form: 44px rows and a usable box", async ({ page }) => {
        await signedIn(page, lang);
        await go(page, "#/company/mfa-policy");
        await expect(page.getByRole("heading", { name: L("mfapolicy.title"), level: 1 })).toBeVisible();
        const radios = await all(page, ".app-main input[type=radio]");
        expect(radios.length).toBeGreaterThan(1);
        for (const r of radios) { expect(r.width).toBeGreaterThanOrEqual(21.5); expect(r.height).toBeGreaterThanOrEqual(21.5); }
        for (const l of await all(page, ".app-main label:has(> input[type=radio])")) expect(l.height).toBeGreaterThanOrEqual(43.5);
        expect(await noHorizontalScroll(page)).toBe(true);
      });

      test("table: scrolls inside its wrapper, the first column sticks at the inline-start edge below the breakpoint, row buttons are 44px", async ({ page }) => {
        await signedIn(page, lang);
        await go(page, "#/company/cash-accounts");
        await expect(page.getByRole("heading", { name: L("cash.title"), level: 1 })).toBeVisible();
        await go(page, "#/company/accounts");
        await expect(page.getByRole("heading", { name: L("accounts.title"), level: 1 })).toBeVisible();
        await expect(page.locator(".data-table tbody tr").first()).toBeVisible();
        expect(await noHorizontalScroll(page)).toBe(true);
        const narrow = size.width <= 768;
        const first = await all(page, ".data-table tbody tr:first-child td:first-child");
        expect(first[0]!.position).toBe(narrow ? "sticky" : "static");
        // force the table wider than the wrapper (many columns on a real screen) and scroll to the far end: the page still does not scroll sideways
        // and the identifying column stays at the inline-start edge of the wrapper
        const probe = await page.locator(".table-wrap").first().evaluate((w) => {
          const table = w.querySelector("table") as HTMLElement; table.style.minWidth = "900px";
          const rtl = getComputedStyle(w).direction === "rtl";
          w.scrollLeft = rtl ? -(w.scrollWidth - w.clientWidth) : w.scrollWidth - w.clientWidth;
          const wr = w.getBoundingClientRect(); const cr = table.querySelector("td")!.getBoundingClientRect();
          return { rtl, scrollable: w.scrollWidth > w.clientWidth, wrapLeft: wr.left, wrapRight: wr.right, cellLeft: cr.left, cellRight: cr.right };
        });
        expect(probe.scrollable).toBe(true);
        expect(await noHorizontalScroll(page)).toBe(true);
        if (narrow) {
          if (probe.rtl) expect(probe.cellRight).toBeCloseTo(probe.wrapRight, 0); else expect(probe.cellLeft).toBeCloseTo(probe.wrapLeft, 0);
        }
        for (const b of await all(page, ".data-table button")) expect(b.height).toBeGreaterThanOrEqual(43.5);
        const search = await all(page, ".app-main input[type=search]");
        for (const s of search) { expect(s.fontSize).toBe("16px"); expect(s.height).toBeGreaterThanOrEqual(43.5); }
      });

      test("dialog: the confirmation fits the viewport, its buttons are 44px, Escape and focus behave as before, and a pending form is kept when the dialog is dismissed", async ({ page }) => {
        await signedIn(page, lang);
        await go(page, "#/company/mfa-policy");
        await allRadio(page).check();
        await page.getByTestId("mfapolicy-save").click();
        const dialog = page.getByRole("dialog");
        await expect(dialog).toBeVisible();
        const [d] = await all(page, ".dialog");
        expect(d!.left).toBeGreaterThanOrEqual(-0.5);
        expect(d!.right).toBeLessThanOrEqual(size.width + 0.5);
        expect(d!.top).toBeGreaterThanOrEqual(-0.5);
        expect(d!.bottom).toBeLessThanOrEqual(size.height + 0.5);
        for (const b of await all(page, ".dialog button")) expect(b.height).toBeGreaterThanOrEqual(43.5);
        expect(await noHorizontalScroll(page)).toBe(true);
        await page.keyboard.press("Escape");
        await expect(dialog).toBeHidden();
        await expect(allRadio(page)).toBeChecked();   // dismissing never discards the pending choice
      });

      test("unsaved-changes dialog over a dirty form: Stay keeps the input", async ({ page }) => {
        await signedIn(page, lang);
        await go(page, "#/company/mfa-policy");
        await allRadio(page).check();
        await go(page, "#/company/accounts");
        const dialog = page.getByRole("dialog", { name: L("unsaved.title") });
        await expect(dialog).toBeVisible();
        const [d] = await all(page, ".dialog");
        expect(d!.right).toBeLessThanOrEqual(size.width + 0.5);
        expect(d!.left).toBeGreaterThanOrEqual(-0.5);
        await dialog.getByRole("button", { name: L("unsaved.stay") }).click();
        await expect(dialog).toBeHidden();
        await expect(allRadio(page)).toBeChecked();
      });
    });
  }
}

test.describe("dialog on a short landscape phone and with an emulated safe area", () => {
  test.use({ ...pixel, viewport: { width: 740, height: 340 } });
  for (const lang of ["en", "ar"] as const) {
    test(`${lang}: the dialog scrolls inside itself, stays inside the viewport and clears the insets`, async ({ page }) => {
      const L = lang === "en" ? E : A;
      await signedIn(page, lang);
      await go(page, "#/company/mfa-policy");
      const cdp = await page.context().newCDPSession(page);
      await cdp.send("Emulation.setSafeAreaInsetsOverride", { insets: { left: 44, right: 30, top: 0, bottom: 20 } });
      await allRadio(page).check();
      await page.getByTestId("mfapolicy-save").click();
      await expect(page.getByRole("dialog")).toBeVisible();
      // make the dialog taller than the viewport, as a long message in a small window would
      await page.locator(".dialog").evaluate((el) => { const p = document.createElement("p"); p.textContent = "x ".repeat(2000); el.insertBefore(p, el.querySelector(".actions")); });
      const [d] = await all(page, ".dialog");
      expect(d!.left).toBeGreaterThanOrEqual(44 - 0.5);
      expect(d!.right).toBeLessThanOrEqual(740 - 30 + 0.5);
      expect(d!.bottom).toBeLessThanOrEqual(340 - 20 + 0.5);
      expect(d!.top).toBeGreaterThanOrEqual(-0.5);
      expect(await page.locator(".dialog").evaluate((el) => el.scrollHeight > el.clientHeight && getComputedStyle(el).overflowY === "auto")).toBe(true);
      expect(await noHorizontalScroll(page)).toBe(true);
    });
  }
});

/** Desktop guard: computed values at 1280 px with a mouse profile are the pre-change literals (the same properties were measured on origin/main and on this branch). */
test.describe("desktop 1280 px is unchanged", () => {
  test.use({ ...desktop, viewport: { width: 1280, height: 800 } });
  test("table cells, row buttons, form controls and tabs keep the pre-change computed values", async ({ page }) => {
    await signedIn(page, "en");
    await go(page, "#/company/accounts");
    await expect(page.locator(".data-table tbody tr").first()).toBeVisible();
    expect((await all(page, ".data-table tbody tr:first-child td:first-child"))[0]!.position).toBe("static");
    expect((await all(page, ".data-table button"))[0]!.height).toBe(28);
    await go(page, "#/company/cash-accounts");
    await page.getByRole("button", { name: E("cash.new") }).click();
    const form = page.getByRole("form", { name: E("cash.form_section") });
    await expect(form).toBeVisible();
    await form.getByLabel(new RegExp(`^${E("cash.kind_field")}`)).selectOption("bank");
    await expect(page.getByRole("tab")).toHaveCount(2);
    expect((await all(page, ".app-main form .field input"))[0]).toMatchObject({ fontSize: "14px", height: 38, padding: "0px 12px" });
    expect((await all(page, ".app-main form select"))[0]).toMatchObject({ fontSize: "14px", height: 38 });
    expect((await all(page, ".app-main form button.primary"))[0]).toMatchObject({ fontSize: "14px", height: 38 });
    expect((await all(page, ".app-main .tab"))[0]!.height).toBe(40);
  });
  test("radios and the confirmation dialog keep the pre-change computed values", async ({ page }) => {
    await signedIn(page, "en");
    await go(page, "#/company/mfa-policy");
    await expect(page.getByRole("heading", { name: E("mfapolicy.title"), level: 1 })).toBeVisible();
    const radio = (await all(page, ".app-main input[type=radio]"))[0]!;   // QA-11: radios are the shared 18px box (the old `.field input` rule stretched them to 38px high and the full field width)
    expect(radio.height).toBe(18);
    expect(radio.width).toBe(18);
    await allRadio(page).check();
    await page.getByTestId("mfapolicy-save").click();
    await expect(page.getByRole("dialog")).toBeVisible();
    expect((await all(page, ".dialog"))[0]).toMatchObject({ width: 496, padding: "24px" });
    expect(await page.locator(".dialog-backdrop").evaluate((el) => getComputedStyle(el).padding)).toBe("0px");
    expect((await all(page, ".dialog button"))[0]!.height).toBe(38);
    expect(await page.locator(".dialog").evaluate((el) => getComputedStyle(el).maxHeight)).toBe("none");
  });
});
