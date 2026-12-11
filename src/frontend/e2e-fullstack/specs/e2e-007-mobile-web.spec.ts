import { devices, type Page } from "@playwright/test";
import { expect, state, test, selectCompany, freshCode, toEnglish, A, E, SESSION_COOKIE } from "../support";
import { chooseAccountItem } from "../../e2e/accountMenu";

/**
 * E2E-007 mobile web (docs/MOBILE-WEB.md, slice 2), against the real API and PostgreSQL, no mock: the same password + TOTP login as E2E-002, in a Chromium context that EMULATES a
 * phone (Pixel 7: 412 px, touch, mobile user agent). It is browser emulation, not a real device and not WebKit/iPhone Safari. The harness environment, TLS trust and self-checks are
 * untouched; the profile is set for this file only.
 */
const { defaultBrowserType: _ignored, ...pixel } = devices["Pixel 7"]!;
test.use({ ...pixel });

const noHorizontalScroll = (page: Page) => page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth);
const fontSize = (page: Page, selector: string) => page.locator(selector).first().evaluate((el) => getComputedStyle(el).fontSize);
const height = async (page: Page, selector: string) => (await page.locator(selector).first().boundingBox())!.height;

test("E2E-007a phone: login, TOTP, drawer navigation to a protected screen, logout; a forbidden company is refused", async ({ page, context }) => {
  await page.goto("/");
  await toEnglish(page);
  expect(await noHorizontalScroll(page)).toBe(true);
  expect(await fontSize(page, "input[name=login]"), "no focus-zoom on iOS").toBe("16px");
  expect(await height(page, "input[name=login]")).toBeGreaterThanOrEqual(43.5);
  await page.getByLabel(E("login.user")).fill(state.admin.login);
  await page.getByLabel(E("login.password")).fill(state.admin.password);
  await page.getByRole("button", { name: E("login.submit") }).click();

  const code = page.getByLabel(E("mfa.code"));                                               // the real second factor
  await expect(code).toHaveAttribute("inputmode", "numeric");
  await expect(code).toHaveAttribute("autocomplete", "one-time-code");
  expect(await noHorizontalScroll(page)).toBe(true);
  expect(await fontSize(page, "input[name=code]")).toBe("16px");
  await code.fill(await freshCode());
  await page.getByRole("button", { name: E("mfa.verify") }).click();
  await expect(page.getByTestId("company-name")).toContainText(state.companyA.nameEn);       // one company: entered directly
  const cookie = (await context.cookies()).find((c) => c.name === SESSION_COOKIE);
  expect(cookie, "the session cookie is set by the real API").toMatchObject({ httpOnly: true, secure: true, sameSite: "Strict" });

  const toggle = page.getByTestId("drawer-toggle");                                          // navigation drawer on the phone
  await expect(toggle).toBeVisible();
  await expect(page.getByTestId("sidebar")).toBeHidden();
  await toggle.click();
  await expect(page.getByRole("dialog", { name: E("nav.menu") })).toBeVisible();
  await page.getByRole("menuitem", { name: E("nav.company") }).click();
  await page.getByRole("menuitem", { name: E("nav.accounts") }).click();
  await expect(page.getByRole("heading", { name: E("accounts.title"), level: 1 })).toBeVisible();
  await expect(page.locator("[data-testid^='account-']").first()).toBeVisible();             // rows of the seeded chart, read from PostgreSQL
  expect(await noHorizontalScroll(page)).toBe(true);

  const refusedB = await selectCompany(context.request, state.companyB.id);                  // a company the user does not belong to is refused by the server
  const refusedUnknown = await selectCompany(context.request, "00000000-0000-4000-8000-00000000dead");
  expect(refusedB.status()).toBe(403);
  expect(refusedUnknown.status()).toBe(403);
  expect(await refusedB.json()).toEqual(await refusedUnknown.json());
  expect((await (await context.request.get(`${state.apiUrl}/api/v1/company/profile`)).json()).profile.nameEn, "the previous company stays selected").toBe(state.companyA.nameEn);

  const stale = `${SESSION_COOKIE}=${cookie!.value}`;
  await chooseAccountItem(page, "nav-logout");                         // sign-out sits in the header, reachable with the drawer closed
  await expect(page.getByRole("heading", { name: E("login.title") })).toBeVisible();
  await expect(page.getByTestId("notice-logged-out")).toBeVisible();
  const { request } = await import("@playwright/test");
  const api = await request.newContext({ baseURL: state.apiUrl });
  expect((await api.get("/api/v1/access/me", { headers: { cookie: stale } })).status(), "the revoked session is refused by the server").toBe(401);
  await api.dispose();
});

test("E2E-007b phone: a user without any company reaches the company screen and gets no company (English)", async ({ page }) => {
  await page.goto("/");
  await toEnglish(page);
  await page.getByLabel(E("login.user")).fill(state.viewer.login);
  await page.getByLabel(E("login.password")).fill(state.viewer.password);
  await page.getByRole("button", { name: E("login.submit") }).click();
  await expect(page.getByText(E("companies.none"))).toBeVisible();
  await expect(page.getByTestId("company-name")).toHaveCount(0);
  expect(await noHorizontalScroll(page)).toBe(true);
  expect(await height(page, ".auth-card button.ghost")).toBeGreaterThanOrEqual(43.5);
});

test("E2E-007c phone, Arabic RTL: wrong password, company screen and the drawer from the right edge", async ({ page }) => {
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
  await page.getByLabel(A("login.user")).fill(state.nobody.login);
  await page.getByLabel(A("login.password")).fill("definitely-not-the-password");
  await page.getByRole("button", { name: A("login.submit") }).click();
  const alert = page.getByRole("alert").first();
  await expect(alert).toContainText(A("error.invalid_credentials"));
  expect(await page.locator("input[name=password]").getAttribute("aria-describedby")).toContain((await alert.getAttribute("id"))!);
  expect(await noHorizontalScroll(page)).toBe(true);

  await page.getByLabel(A("login.password")).fill(state.nobody.password);                    // a company member with no role: no second factor is required
  await page.getByRole("button", { name: A("login.submit") }).click();
  await expect(page.getByTestId("company-name")).toBeVisible();
  // An earlier scenario can have saved English for this user. Sign-in applies the saved language before drawing the shell.
  if ((await page.locator("html").getAttribute("lang")) !== "ar") await page.getByRole("button", { name: "العربية", exact: true }).click();
  await expect(page.getByTestId("company-name")).toContainText(state.companyA.nameAr);
  await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
  await page.getByTestId("drawer-toggle").click();
  const drawer = page.getByRole("dialog", { name: A("nav.menu") });
  await expect(drawer).toBeVisible();
  await page.waitForTimeout(350);                                                            // slide transition
  const box = (await drawer.boundingBox())!;
  const viewport = page.viewportSize()!;
  expect(box.x + box.width).toBeGreaterThanOrEqual(viewport.width - 1);                      // opens from the inline-start edge: the right in Arabic
  expect(await noHorizontalScroll(page)).toBe(true);
});
