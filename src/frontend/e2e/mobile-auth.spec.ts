import { devices, expect, test, type Page } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "./mockApi";

/**
 * Mobile web slice 2 (docs/MOBILE-WEB.md): login, second factor and company selection at phone and tablet widths, English LTR and Arabic RTL, against the REAL production
 * bundle and the stateful mock API. This is Chromium EMULATION (device metrics, touch, mobile user agent), not certification on real devices; WebKit/iPhone Safari is not
 * covered. Authentication, MFA, CSRF and company rules are the backend's and are unchanged; this file only checks layout and form semantics.
 */
const { defaultBrowserType: _ignored, ...pixel } = devices["Pixel 7"]!;
const { defaultBrowserType: _d, ...desktop } = devices["Desktop Chrome"]!;
const E = (k: string) => catalog.en[k]!;
const A = (k: string) => catalog.ar[k]!;
const CODE = "123456";

const noHorizontalScroll = (page: Page) => page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth);
const metrics = (page: Page, selector: string) => page.locator(selector).first().evaluate((el) => {
  const c = getComputedStyle(el); const r = el.getBoundingClientRect();
  return { fontSize: c.fontSize, height: r.height, minHeight: c.minHeight, padding: c.padding, direction: c.direction, left: r.left, right: r.right };
});
async function open(page: Page, lang: "en" | "ar", mfa = false) {
  const api = new MockApi("web");
  if (mfa) api.mfaCode = CODE;
  await api.install(page);
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  if (lang === "en") await page.locator(".auth-lang button").click();
  await expect(page.locator("html")).toHaveAttribute("dir", lang === "en" ? "ltr" : "rtl");
  return api;
}
async function password(page: Page, L: (k: string) => string, pw = PASSWORD) {
  await page.getByLabel(L("login.user")).fill("amal");
  await page.getByLabel(L("login.password")).fill(pw);
  await page.getByRole("button", { name: L("login.submit") }).click();
}
const insideViewport = async (page: Page, selector: string, width: number) => {
  for (const el of await page.locator(selector).all()) {
    const b = (await el.boundingBox())!;
    expect(b.x).toBeGreaterThanOrEqual(-0.5);
    expect(b.x + b.width).toBeLessThanOrEqual(width + 0.5);
  }
};

const sizes = [{ width: 360, height: 740 }, { width: 412, height: 915 }, { width: 820, height: 1180 }];
for (const size of sizes) {
  for (const lang of ["en", "ar"] as const) {
    const L = lang === "en" ? E : A;
    test.describe(`${size.width}px, ${lang}`, () => {
      test.use({ ...pixel, viewport: size });

      test("login: no sideways scroll, 16px controls, 44px targets, field errors associated", async ({ page }) => {
        await open(page, lang);
        expect(await noHorizontalScroll(page)).toBe(true);
        for (const s of ["input[name=login]", "input[name=password]"]) expect((await metrics(page, s)).fontSize, s).toBe("16px");
        for (const s of ["input[name=login]", "input[name=password]", "button.primary", ".auth-lang button"]) expect((await metrics(page, s)).height, s).toBeGreaterThanOrEqual(43.5);
        await insideViewport(page, ".auth-card, .auth-lang button, .auth-card input, .auth-card button", size.width);
        // username/password semantics are the browser standard ones; nothing is remembered by the app
        await expect(page.locator("input[name=login]")).toHaveAttribute("autocomplete", "username");
        await expect(page.locator("input[name=password]")).toHaveAttribute("autocomplete", "current-password");
        await expect(page.locator("input[name=password]")).toHaveAttribute("type", "password");
        await expect(page.locator("input[name=login]")).not.toHaveAttribute("inputmode", /.*/);
        await expect(page.locator("input[name=login]")).toHaveAttribute("dir", "ltr");
        // empty submit: the message is attached to its own field
        await page.getByRole("button", { name: L("login.submit") }).click();
        const login = page.locator("input[name=login]");
        await expect(login).toHaveAttribute("aria-invalid", "true");
        const describedBy = (await login.getAttribute("aria-describedby"))!;
        await expect(page.locator(`[id="${describedBy}"]`)).toHaveText(new RegExp(L("field.required")));
        expect(await noHorizontalScroll(page)).toBe(true);
        // wrong password: the alert is visible, inside the viewport, and referenced by both fields; the password is cleared
        await password(page, L, "wrong-password");
        const alert = page.getByRole("alert").first();
        await expect(alert).toContainText(L("error.invalid_credentials"));
        const alertId = (await alert.getAttribute("id"))!;
        for (const s of ["input[name=login]", "input[name=password]"]) expect(await page.locator(s).getAttribute("aria-describedby")).toContain(alertId);
        await expect(page.locator("input[name=password]")).toHaveValue("");
        await insideViewport(page, ".banner", size.width);
        expect(await noHorizontalScroll(page)).toBe(true);
      });

      test("second factor: numeric one-time-code field, LTR digits, associated error, then the company list", async ({ page }) => {
        const api = await open(page, lang, true);
        await password(page, L);
        const code = page.getByLabel(L("mfa.code"));
        await expect(code).toBeVisible();
        await expect(code).toHaveAttribute("inputmode", "numeric");
        await expect(code).toHaveAttribute("autocomplete", "one-time-code");
        await expect(code).toHaveAttribute("maxlength", "6");
        await expect(code).toHaveAttribute("dir", "ltr");
        const m = await metrics(page, "input[name=code]");
        expect(m.fontSize).toBe("16px");
        expect(m.height).toBeGreaterThanOrEqual(43.5);
        expect(m.direction).toBe("ltr");                                   // the digits stay left-to-right inside the RTL page
        expect(await noHorizontalScroll(page)).toBe(true);
        await insideViewport(page, ".auth-card, .auth-card input, .auth-card button", size.width);
        await code.fill("000000");
        await page.getByRole("button", { name: L("mfa.verify") }).click();
        const alert = page.getByRole("alert").first();
        await expect(alert).toContainText(L("mfa.code_invalid"));
        await expect(code).toHaveValue("");                                // a refused code is not kept
        expect(await code.getAttribute("aria-describedby")).toContain((await alert.getAttribute("id"))!);
        expect(await noHorizontalScroll(page)).toBe(true);
        await code.fill(CODE);
        await page.getByRole("button", { name: L("mfa.verify") }).click();
        await expect(page.locator(".company-choice").first()).toBeVisible();
        expect(api.mfaAttempts).toEqual(["000000", CODE]);
      });

      test("company selection: readable cards, 44px targets, no sideways scroll; logout shows the notice", async ({ page }) => {
        await open(page, lang);
        await password(page, L);
        const choices = page.locator(".company-choice");
        await expect(choices).toHaveCount(2);
        expect(await noHorizontalScroll(page)).toBe(true);
        for (const s of [".company-choice", ".add-company-btn", "button.ghost"]) {
          const m = await metrics(page, s);
          expect(m.height, s).toBeGreaterThanOrEqual(43.5);
        }
        expect((await metrics(page, ".company-choice")).fontSize).toBe("15px");   // buttons are not text-entry controls: no zoom concern
        await insideViewport(page, ".auth-card, .company-choice, .add-company-btn, .auth-lang button", size.width);
        await expect(page.getByRole("button", { name: lang === "en" ? "Amal Co" : "شركة الأمل" })).toBeVisible();
        await page.getByRole("button", { name: L("nav.logout") }).click();
        await expect(page.getByTestId("notice-logged-out")).toBeVisible();
        await insideViewport(page, ".banner", size.width);
        expect(await noHorizontalScroll(page)).toBe(true);
      });
    });
  }
}

test.describe("safe area on the sign-in page (Chromium emulated inset)", () => {
  test.use({ ...pixel, viewport: { width: 360, height: 740 } });
  for (const lang of ["en", "ar"] as const) {
    test(`${lang}: the card stays clear of an emulated notch`, async ({ page }) => {
      await open(page, lang);
      const cdp = await page.context().newCDPSession(page);
      await cdp.send("Emulation.setSafeAreaInsetsOverride", { insets: { left: 40, right: 24, top: 0, bottom: 0 } });
      const card = (await page.locator(".auth-card").boundingBox())!;
      expect(card.x).toBeGreaterThanOrEqual(40 - 0.5);
      expect(card.x + card.width).toBeLessThanOrEqual(360 - 24 + 0.5);
      expect(await noHorizontalScroll(page)).toBe(true);
    });
  }
});

/** Desktop guard: the computed values at 1280 px are the ones measured on origin/main (same properties measured on both trees; slice 2 changes nothing here). Heights that depend on font metrics (text-sized cards: 60px and 52px on the development machine) are not asserted, only the declared min-height, because CI fonts differ. */
test.describe("desktop 1280 px is unchanged", () => {
  test.use({ ...desktop, viewport: { width: 1280, height: 800 } });
  test("sign-in and company selection keep the pre-change computed values", async ({ page }) => {
    await open(page, "en");
    expect(await metrics(page, "input[name=login]")).toMatchObject({ fontSize: "15px", height: 40, minHeight: "40px", padding: "0px 12px" });
    expect(await metrics(page, "input[name=password]")).toMatchObject({ fontSize: "15px", height: 40, minHeight: "40px" });
    expect(await metrics(page, "button.primary")).toMatchObject({ fontSize: "15px", height: 40, minHeight: "40px" });
    expect(await metrics(page, ".auth-lang button")).toMatchObject({ fontSize: "14px", height: 38, minHeight: "38px" });
    expect(await metrics(page, ".auth-card")).toMatchObject({ padding: "32px 24px" });
    await password(page, E);
    await expect(page.locator(".company-choice").first()).toBeVisible();
    expect(await metrics(page, ".company-choice")).toMatchObject({ fontSize: "15px", minHeight: "40px" });
    expect(await metrics(page, ".add-company-btn")).toMatchObject({ minHeight: "40px" });
    expect(await metrics(page, "button.ghost")).toMatchObject({ height: 40, minHeight: "40px" });
  });
});
