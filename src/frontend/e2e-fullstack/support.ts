import { readFileSync } from "node:fs";
import { expect, request as pwRequest, test as base, type APIRequestContext, type BrowserContext, type Page } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
// @ts-expect-error plain ESM helper shared with the orchestrator (no type declarations)
import { nextCode } from "./harness/totp.mjs";
// @ts-expect-error plain ESM helper (no type declarations)
import { createHttpsTransport, enrolFixtureIdentity, fixtureLogin, fixturePassword, signInFixtureIdentity } from "./harness/fixture-identity.mjs";

/** The state the orchestrator wrote after seeding: URLs and the throw-away credentials of THIS run. Never printed, never committed. */
export interface RunState {
  webUrl: string; apiUrl: string; caFile: string; totpFile: string;
  admin: { login: string; password: string; totpSecret: string };
  viewer: { login: string; password: string; id: string | null };
  approver: { login: string; password: string; totpSecret: string; id: string };   // preset Import Approver (offline tool) + custom role "E2E Accounts Reader"
  dual: { login: string; password: string; totpSecret: string; id: string };       // preset Import Approver + custom role "E2E Import Operator" (can also create/submit/apply)
  nobody: { login: string; password: string; id: string };                          // company member with NO role
  companyA: { id: string; nameEn: string; nameAr: string };
  companyB: { id: string };
  seededAccountCount: number | null; template: string;
  approvalBroker: { url: string; token: string };                                     // audit 5.2 SA-01: loopback broker of the harness (files and approves a named access change)
}
export const state: RunState = JSON.parse(readFileSync(process.env.HASM_E2E_STATE_FILE ?? "", "utf8"));

export const A = (k: string) => catalog.ar[k]!;
export const E = (k: string) => catalog.en[k]!;
export const SESSION_COOKIE = "__Host-hasm_session";

/** One TOTP code for a step newer than any used so far in this run (the server refuses replays). */
export type Who = "admin" | "viewer" | "approver" | "dual" | "nobody";
export const freshCode = (who: "admin" | "approver" | "dual" = "admin"): Promise<string> =>
  nextCode(state[who].totpSecret, who === "admin" ? state.totpFile : `${state.totpFile}-${who}`);   // one step file per authenticator: the replay rule is per user

/** Calls the REAL API (TLS verified against the run's CA through NODE_EXTRA_CA_CERTS). Carries the anti-CSRF header every state-changing request needs. */
export async function apiContext(): Promise<APIRequestContext> {
  return pwRequest.newContext({ baseURL: state.apiUrl, extraHTTPHeaders: { "x-hasm-request": "1" } });
}

/** Password step (and, for the administrator, the second factor) through the API on `api` (its cookie jar keeps the session). */
const H = { "x-hasm-request": "1" };                       // the anti-CSRF header (a browser context request does not carry the extra headers of apiContext)
const url = (path: string) => `${state.apiUrl}${path}`;   // absolute: a browser context's request has the WEB origin as base, the API is another origin
export async function signInApi(api: APIRequestContext, who: Who): Promise<void> {
  const creds = state[who];
  const login = await api.post(url("/api/v1/auth/login"), { headers: H, data: { login: creds.login, password: creds.password, client: "web" } });
  expect(login.status(), "password step").toBe(200);
  const body = await login.json();
  if (body.status === "mfa_required") {
    const verify = await api.post(url("/api/v1/auth/mfa/verify"), { headers: H, data: { challenge: body.challenge, code: await freshCode(who as "admin" | "approver" | "dual"), client: "web" } });
    expect(verify.status(), "second factor").toBe(200);
  } else {
    expect(body.status, "login outcome").toBeUndefined();
  }
}

export async function selectCompany(api: APIRequestContext, companyId: string) {
  return api.post(url("/api/v1/session/company"), { headers: H, data: { companyId } });
}

/** Signs the administrator (or another seeded user) in through the BROWSER CONTEXT's own cookie jar (API calls of context.request share it) and selects company A, so a page opens already signed in. */
export async function signedInContext(context: BrowserContext, who: Who = "admin"): Promise<void> {
  await signInApi(context.request, who);
  expect((await selectCompany(context.request, state.companyA.id)).status(), "select company A").toBe(200);
}

export async function toEnglish(page: Page) {
  // The same switcher on the login page and in the signed-in header. Since W1-S6 a signed-in user's SAVED language is applied before the shell (and its switcher) appears, so the page may already
  // be English (the admin chose English in an earlier scenario): then there is nothing to click. The assertion that the user ends up seeing English is unchanged.
  await page.getByRole("button", { name: /^(English|العربية)$/ }).first().waitFor();
  if ((await page.locator("html").getAttribute("lang")) !== "en") await page.getByRole("button", { name: "English" }).click();
  await expect(page.locator("html")).toHaveAttribute("lang", "en");
}
/** Opens the app and makes sure the English UI is shown, whether or not the language choice of an earlier visit of this page was remembered. */
export async function openEnglish(page: Page) {
  await page.goto("/");
  await page.getByRole("button", { name: /^(English|العربية)$/ }).first().waitFor();
  if ((await page.locator("html").getAttribute("lang")) !== "en") await toEnglish(page);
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

/** The state-changing request header of the API (see `H`), exported for the specs that call the API of a browser context directly. */
export const API_HEADERS = H;
export const apiUrl = url;

/** Creates the next fiscal year that is CONTIGUOUS with the live state (the API refuses a gap): starts the day after the latest existing year, or at `firstStart` when there is none. Works alone and in any suite order. */
export async function createNextFiscalYear(admin: APIRequestContext, name: string, firstStart = "2033-01-01", side: "after" | "before" = "after") {
  const listed = await admin.get(url("/api/v1/company/fiscal-years"));
  expect(listed.status(), "list fiscal years").toBe(200);
  const years = (await listed.json()).years as { startDate: string; endDate: string }[];
  let start = firstStart;
  if (years.length > 0 && side === "before") {
    // the year BEFORE the earliest one (contiguous): no pending document of another scenario is dated earlier, so closing its periods is not blocked by them (`period_close_blocked`)
    const d = new Date(`${years.map((y) => y.startDate).sort()[0]}T00:00:00Z`);
    d.setUTCFullYear(d.getUTCFullYear() - 1);
    start = d.toISOString().slice(0, 10);
  } else if (years.length > 0) {
    const last = years.map((y) => y.endDate).sort().at(-1)!;
    const d = new Date(`${last}T00:00:00Z`);
    d.setUTCDate(d.getUTCDate() + 1);
    start = d.toISOString().slice(0, 10);
  }
  const created = await admin.post(url("/api/v1/company/fiscal-years"), { headers: H, data: { name, startDate: start, periodType: "monthly" } });
  expect(created.status(), `create fiscal year ${name} from ${start}: ${await created.text()}`).toBe(201);
  return (await created.json()) as { id: string; startDate: string; periods: { id: string; number: number; status: string; revision: number }[] };
}

/**
 * Audit 5.2 SA-01 (D-574): an Approved request for ONE privileged access change through the API, filed by the first and approved by the second identity administrator through the harness broker (the spec never
 * holds an administrative credential). `args` are the `approval-request-access` arguments after the command (kind, company A id, --executor, ...); the API call that follows must perform exactly that change with
 * `approvalRequestId`. Each approval needs two fresh TOTP steps, so a spec that uses it allows for up to a minute per call.
 */
export async function approvedAccessChange(args: string[]): Promise<string> {
  const api = await pwRequest.newContext();
  try {
    const r = await api.post(`${state.approvalBroker.url}/approve`, { headers: { "x-broker-token": state.approvalBroker.token }, data: { args }, timeout: 150_000 });
    expect(r.status(), `approval broker: ${await r.text()}`).toBe(200);
    return (await r.json()).id as string;
  } finally {
    await api.dispose();
  }
}

/** TEST-ONLY: the harness adds catalogue-only permissions to a non-preset role of company A the spec already created and assigned through the API (no API path can grant them: they are in no preset and the
 * creator-holds guard refuses them; see harness/orchestrate.mjs). `permissions` must be a subset of the fixed allowlist in harness/fixture-permissions.mjs; omitted = company.cheques.view + company.receivables.view. */
export async function seedFixtureRolePermissions(roleId: string, permissions?: readonly string[]): Promise<void> {
  const api = await pwRequest.newContext();
  try {
    const data = permissions === undefined ? { roleId } : { roleId, permissions };
    const r = await api.post(`${state.approvalBroker.url}/seed-fixture-role-permissions`, { headers: { "x-broker-token": state.approvalBroker.token }, data, timeout: 60_000 });
    expect(r.status(), `fixture seeding: ${await r.text()}`).toBe(200);
  } finally {
    await api.dispose();
  }
}

/** E2E-017: company.cheques.view and company.receivables.view (thin wrapper, unchanged behaviour). */
export async function seedChequesReceivablesViewPermissions(roleId: string): Promise<void> {
  await seedFixtureRolePermissions(roleId);
}

/** An enrolled V4 fixture identity: its own random password and its own server-generated TOTP secret, held in memory only (never written, logged or shared). */
export interface FixtureIdentity { login: string; password: string; userId: string; authenticator: { next(): Promise<string> } }

/**
 * Creates a company A member through the real API (as `admin`), then ENROLS its own authenticator through the real procedure (login, enrol/begin with password, enrol/confirm with a real TOTP code) over a non-traced node:https transport. Call it BEFORE assigning the role and BEFORE seedFixtureRolePermissions: a not-yet-enrolled user's password login yields a session, so it can enrol; afterwards every login answers mfa_required and `signInFixture` completes the real second factor. `recipe` names the V4 role recipe (lowercase, e.g. "reconciliation"); the login is v4-reader-<recipe>-<random>.
 */
export async function createFixtureIdentity(admin: APIRequestContext, recipe: string): Promise<FixtureIdentity> {
  const login: string = fixtureLogin(recipe), password: string = fixturePassword();
  const created = await admin.post(url("/api/v1/admin/users"), { headers: H, data: { login, password, displayName: `V4 reader ${recipe}`, isIdentityAdministrator: false } });
  expect(created.status(), "create fixture user").toBe(201);
  const body = await created.json();
  const member = await admin.post(url("/api/v1/access/members"), { headers: H, data: { login } });
  expect(member.status(), "add fixture member").toBe(201);
  const userId = body.user?.id ?? body.id;
  if (typeof userId !== "string" || userId === "") throw new Error("create fixture user: the answer carries no user id");
  // Enrolment goes over node:https with the run CA (NOT a Playwright request context): Playwright traces would otherwise keep the TOTP secret and the password of a failing test.
  const post = createHttpsTransport({ apiUrl: state.apiUrl, ca: readFileSync(state.caFile) });
  const enrolled = await enrolFixtureIdentity(post, { login, password });
  return { login, password, userId, authenticator: enrolled.authenticator };
}

/** Real sign-in of a fixture identity on `api` (password, then the second factor when the user has become MFA-mandatory). */
export async function signInFixture(api: APIRequestContext, identity: FixtureIdentity): Promise<void> {
  const post = async (path: string, data: unknown) => { const r = await api.post(url(path), { headers: H, data }); return { status: r.status(), json: await r.json().catch(() => undefined) }; };
  await signInFixtureIdentity(post, identity);
}
