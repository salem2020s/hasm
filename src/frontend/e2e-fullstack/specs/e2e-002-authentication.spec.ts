import { request as pwRequest } from "@playwright/test";
import { expect, state, test, apiContext, signInApi, freshCode, toEnglish, E, SESSION_COOKIE } from "../support";
import { chooseAccountItem } from "../../e2e/accountMenu";

/**
 * E2E-002 authentication, against the real API and PostgreSQL. The seeded administrator has a company-administrator role, so the central MFA requirement applies and the sign-in is
 * password + TOTP (the authenticator was enrolled through the supported API procedure by the harness).
 */
test("E2E-002a unauthenticated and wrong-credential access is rejected by the real backend", async ({ page }) => {
  const api = await apiContext();
  for (const path of ["/api/v1/access/me", "/api/v1/company/accounts", "/api/v1/company/profile", "/api/v1/companies"]) {
    const r = await api.get(path);
    expect(r.status(), `GET ${path} without a session`).toBe(401);
  }
  const bad = await api.post("/api/v1/auth/login", { data: { login: state.admin.login, password: "definitely-not-the-password", client: "web" } });
  expect(bad.status()).toBe(401);
  expect(await bad.json()).toEqual({ error: "invalid_credentials" });
  const unknown = await api.post("/api/v1/auth/login", { data: { login: "no.such.user", password: "definitely-not-the-password", client: "web" } });
  expect(unknown.status()).toBe(401);
  expect(await unknown.json()).toEqual({ error: "invalid_credentials" });                    // identical answer: no account enumeration
  const noHeader = await pwRequest.newContext({ baseURL: state.apiUrl });
  expect((await noHeader.post("/api/v1/auth/login", { data: { login: state.admin.login, password: state.admin.password, client: "web" } })).status(), "anti-CSRF header missing").toBe(403);
  await noHeader.dispose(); await api.dispose();

  await page.goto("/");                                                                       // the same refusal through the UI
  await toEnglish(page);
  await page.getByLabel(E("login.user")).fill(state.viewer.login);
  await page.getByLabel(E("login.password")).fill("definitely-not-the-password");
  await page.getByRole("button", { name: E("login.submit") }).click();
  await expect(page.getByRole("alert")).toBeVisible();
  await expect(page.getByRole("heading", { name: E("login.title") })).toBeVisible();
});

test("E2E-002b the seeded administrator signs in with password and TOTP, navigates, and logout invalidates the session on the server", async ({ page, context }) => {
  await page.goto("/");
  await toEnglish(page);
  await page.getByLabel(E("login.user")).fill(state.admin.login);
  await page.getByLabel(E("login.password")).fill(state.admin.password);
  await page.getByRole("button", { name: E("login.submit") }).click();
  await page.getByLabel(E("mfa.code")).fill(await freshCode());                              // second step of the real login
  await page.getByRole("button", { name: E("mfa.verify") }).click();
  await expect(page.getByTestId("company-name")).toContainText(state.companyA.nameEn);        // the administrator belongs to exactly one company: it is entered directly
  const cookie = (await context.cookies()).find((c) => c.name === SESSION_COOKIE);
  expect(cookie, "the session cookie is set by the real API").toBeDefined();
  expect(cookie).toMatchObject({ httpOnly: true, secure: true, sameSite: "Strict" });

  await page.evaluate(() => { window.location.hash = "#/company/accounts"; });                // authenticated navigation to a protected screen backed by PostgreSQL
  await expect(page.getByRole("heading", { name: E("accounts.title"), level: 1 })).toBeVisible();
  await expect(page.locator("[data-testid^='account-']").first()).toBeVisible();              // rows of the seeded approved chart template

  const stale = `${SESSION_COOKIE}=${cookie!.value}`;
  const api = await apiContext();
  expect((await api.get("/api/v1/access/me", { headers: { cookie: stale } })).status(), "the session works before logout").toBe(200);
  await chooseAccountItem(page, "nav-logout");
  await expect(page.getByRole("heading", { name: E("login.title") })).toBeVisible();
  const after = await api.get("/api/v1/access/me", { headers: { cookie: stale } });
  expect(after.status(), "the revoked session is refused by the server even with the old cookie").toBe(401);
  await page.reload();
  await expect(page.getByRole("heading", { name: E("login.title") })).toBeVisible();          // a reload does not resurrect the session
  await api.dispose();
});

test("E2E-002c a signed-in user without any company access is refused company data", async () => {
  const api = await apiContext();
  await signInApi(api, "viewer");
  const companies = await api.get("/api/v1/companies");
  expect(companies.status()).toBe(200);
  expect((await companies.json()).companies).toEqual([]);
  for (const path of ["/api/v1/company/accounts", "/api/v1/company/profile"]) {
    const r = await api.get(path);
    expect(r.status(), `GET ${path} with no company selected`).toBe(409);
    expect(await r.json()).toEqual({ error: "company_not_selected" });
  }
  expect((await api.post("/api/v1/admin/users", { data: { login: "e2e.intruder", displayName: "x", password: "irrelevant-Passphrase-1", isIdentityAdministrator: false } })).status(), "identity administration needs the administrator flag").toBe(403);
  await api.dispose();
});
