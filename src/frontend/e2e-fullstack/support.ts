import { readFileSync } from "node:fs";
import { expect, request as pwRequest, test as base, type APIRequestContext, type BrowserContext, type Page } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
// @ts-expect-error plain ESM helper shared with the orchestrator (no type declarations)
import { nextCode } from "./harness/totp.mjs";

/** The state the orchestrator wrote after seeding: URLs and the throw-away credentials of THIS run. Never printed, never committed. */
export interface RunState {
  webUrl: string; apiUrl: string; caFile: string; totpFile: string;
  admin: { login: string; password: string; totpSecret: string };
  viewer: { login: string; password: string; id: string | null };
  companyA: { id: string; nameEn: string; nameAr: string };
  companyB: { id: string };
  seededAccountCount: number | null; template: string;
}
export const state: RunState = JSON.parse(readFileSync(process.env.HASM_E2E_STATE_FILE ?? "", "utf8"));

export const A = (k: string) => catalog.ar[k]!;
export const E = (k: string) => catalog.en[k]!;
export const SESSION_COOKIE = "__Host-hasm_session";

/** One TOTP code for a step newer than any used so far in this run (the server refuses replays). */
export const freshCode = (): Promise<string> => nextCode(state.admin.totpSecret, state.totpFile);

/** Calls the REAL API (TLS verified against the run's CA through NODE_EXTRA_CA_CERTS). Carries the anti-CSRF header every state-changing request needs. */
export async function apiContext(): Promise<APIRequestContext> {
  return pwRequest.newContext({ baseURL: state.apiUrl, extraHTTPHeaders: { "x-hasm-request": "1" } });
}

/** Password step (and, for the administrator, the second factor) through the API on `api` (its cookie jar keeps the session). */
const H = { "x-hasm-request": "1" };                       // the anti-CSRF header (a browser context request does not carry the extra headers of apiContext)
const url = (path: string) => `${state.apiUrl}${path}`;   // absolute: a browser context's request has the WEB origin as base, the API is another origin
export async function signInApi(api: APIRequestContext, who: "admin" | "viewer"): Promise<void> {
  const creds = who === "admin" ? state.admin : state.viewer;
  const login = await api.post(url("/api/v1/auth/login"), { headers: H, data: { login: creds.login, password: creds.password, client: "web" } });
  expect(login.status(), "password step").toBe(200);
  const body = await login.json();
  if (body.status === "mfa_required") {
    const verify = await api.post(url("/api/v1/auth/mfa/verify"), { headers: H, data: { challenge: body.challenge, code: await freshCode(), client: "web" } });
    expect(verify.status(), "second factor").toBe(200);
  } else {
    expect(body.status, "login outcome").toBeUndefined();
  }
}

export async function selectCompany(api: APIRequestContext, companyId: string) {
  return api.post(url("/api/v1/session/company"), { headers: H, data: { companyId } });
}

/** Signs the administrator in through the BROWSER CONTEXT's own cookie jar (API calls of context.request share it) and selects company A, so a page opens already signed in. */
export async function signedInContext(context: BrowserContext): Promise<void> {
  await signInApi(context.request, "admin");
  expect((await selectCompany(context.request, state.companyA.id)).status(), "select company A").toBe(200);
}

export async function toEnglish(page: Page) {
  await page.getByRole("button", { name: "English" }).click();            // the same switcher on the login page and in the signed-in header
  await expect(page.locator("html")).toHaveAttribute("lang", "en");
}
export const go = (page: Page, hash: string) => page.evaluate((h) => { window.location.hash = h; }, hash);

/** Failure diagnostics (E2E-001): console errors, failed requests and a live probe of the API are attached to a failing test, so a red run says WHICH layer is down. */
export const test = base.extend<{ diagnostics: void }>({
  diagnostics: [async ({ page }, use, testInfo) => {
    const consoleErrors: string[] = [], failed: string[] = [];
    page.on("console", (m) => { if (m.type() === "error") consoleErrors.push(m.text()); });
    page.on("requestfailed", (r) => failed.push(`${r.method()} ${r.url()} -> ${r.failure()?.errorText}`));
    await use();
    if (testInfo.status !== testInfo.expectedStatus) {
      let probe: string;
      try { const api = await apiContext(); const r = await api.get("/api/v1/health"); probe = `GET ${state.apiUrl}/api/v1/health -> ${r.status()} ${await r.text()}`; await api.dispose(); }
      catch (e) { probe = `API probe failed: ${(e as Error).message}`; }
      await testInfo.attach("diagnostics", { body: [`page: ${page.url()}`, probe, `console errors:\n${consoleErrors.join("\n") || "(none)"}`, `failed requests:\n${failed.join("\n") || "(none)"}`].join("\n\n"), contentType: "text/plain" });
    }
  }, { auto: true }],
});
export { expect };
