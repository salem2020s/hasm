import { expect, state, test, apiContext, A } from "../support";

/**
 * E2E-001 startup and health. Proves the whole stack is up and reachable the way a user reaches it: the production bundle is served over HTTPS and boots, the browser (which verifies the
 * certificate against the run's CA) reaches the real API, and the API answers from a real PostgreSQL-backed host. Nothing is intercepted: the spec never installs a route.
 * A failing test attaches console errors, failed requests and a live health probe (see support.ts) so a red run names the failing layer.
 */
test("E2E-001 the API is healthy over verified HTTPS and the bundle boots in Arabic RTL, talking to the real API", async ({ page }) => {
  const api = await apiContext();                                                   // TLS is verified against the run's CA: a certificate problem fails here, not silently
  const health = await api.get("/api/v1/health");
  expect(health.status()).toBe(200);
  expect(await health.json()).toMatchObject({ status: "healthy", service: "hasm-api" });
  expect(state.apiUrl.startsWith("https://")).toBe(true);
  expect(state.webUrl.startsWith("https://")).toBe(true);
  const unauth = await api.get("/api/v1/auth/status");
  expect(unauth.status()).toBe(200);
  expect(await unauth.json()).toMatchObject({ authenticated: false });
  await api.dispose();
  // harness self-check: the test runner (and so the browser it launches) holds no administrative database credential
  expect(Object.keys(process.env).filter((k) => /^(HASM_TEST_PG_|PG[A-Z]*$|HASM_BOOTSTRAP_)|ADMINPASSWORD/i.test(k))).toEqual([]);

  const apiResponses: { url: string; status: number }[] = [];
  page.on("response", (r) => { if (r.url().startsWith(state.apiUrl)) apiResponses.push({ url: r.url(), status: r.status() }); });
  const pageErrors: string[] = [];
  page.on("pageerror", (e) => pageErrors.push(e.message));
  await page.goto("/");
  await expect(page.getByRole("button", { name: A("login.submit") })).toBeVisible();          // the login form, not the "service unreachable" state
  await expect(page.getByTestId("unreachable")).toHaveCount(0);
  await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
  await expect(page.locator("html")).toHaveAttribute("lang", "ar");
  expect(apiResponses.some((r) => r.url === `${state.apiUrl}/api/v1/auth/status` && r.status === 200), "the bundle called the real API").toBe(true);
  expect(pageErrors).toEqual([]);
});
