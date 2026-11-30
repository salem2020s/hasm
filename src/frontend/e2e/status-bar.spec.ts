import { devices, expect, test, type Page } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "./mockApi";

/**
 * Status bar (W2-S1) in the REAL production CSS and layout: View menu checkbox, shown at the bottom, hidden by Focus Mode, persisted flag,
 * AR RTL / EN LTR, readiness re-check on focus only (no polling), permission-gated values. Same code for Web and Desktop (Tauri transport mock).
 */
const { defaultBrowserType: _d, ...desktop } = devices["Desktop Chrome"]!;
const E = (k: string) => catalog.en[k]!;
const A = (k: string) => catalog.ar[k]!;

async function signedIn(page: Page, mode: "web" | "desktop" = "web") {
  const api = new MockApi(mode);
  await api.install(page);
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  await page.locator(".auth-lang button").click();
  await page.getByLabel(E("login.user")).fill("amal");
  await page.getByLabel(E("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: E("login.submit") }).click();
  await page.getByRole("button", { name: "Amal Co" }).click();
  await expect(page.getByTestId("company-name")).toBeVisible();
  return api;
}
const choose = async (page: Page, id: string) => { await page.getByTestId("view-menu-button").click(); await page.getByTestId(`view-menu-${id}`).click(); };

for (const mode of ["web", "desktop"] as const) {
  test.describe(`Status bar (real layout, ${mode} transport)`, () => {
    test.use({ ...desktop, viewport: { width: 1280, height: 800 } });

    test("hidden by default; View checkbox shows it at the bottom with role=status; Focus Mode hides it; flag persisted", async ({ page }) => {
      const api = await signedIn(page, mode);
      await expect(page.getByTestId("workspace-status")).toHaveCount(0);
      expect(api.requests.some((r) => r.path === "/api/v1/health/ready")).toBe(false);
      await page.getByTestId("view-menu-button").click();
      await expect(page.getByTestId("view-menu-status")).toHaveAttribute("role", "menuitemcheckbox");
      await expect(page.getByTestId("view-menu-status")).toHaveAttribute("aria-checked", "false");
      await page.getByTestId("view-menu-status").click();
      const bar = page.getByTestId("workspace-status");
      await expect(bar).toBeVisible();
      await expect(bar.getByRole("status")).toBeVisible();
      await expect(page.getByTestId("status-connection")).toContainText(E("status.conn.ready"));
      await expect(page.getByTestId("status-currency")).toBeVisible();
      await expect(page.getByTestId("status-edition")).toContainText(E("dash.edition.trial"));
      await expect(page.getByTestId("status-version")).toContainText("e2e");
      await expect(page.getByTestId("status-period")).toHaveCount(0); // no fiscal permission in this session: not shown, not requested
      expect(api.requests.some((r) => r.path === "/api/v1/company/fiscal-years")).toBe(false);
      const box = await bar.boundingBox();
      expect(Math.round(box!.y + box!.height)).toBeGreaterThanOrEqual(795);
      expect(await page.evaluate(() => JSON.parse(localStorage.getItem("hasm.pref.v1.workspace.layout")!).status.visible)).toBe(true);

      await choose(page, "focus");
      await expect(page.getByTestId("workspace-status")).toHaveCount(0);
      expect(await page.evaluate(() => JSON.parse(localStorage.getItem("hasm.pref.v1.workspace.layout")!).status.visible)).toBe(true);
      await choose(page, "focus");
      await expect(page.getByTestId("workspace-status")).toBeVisible();
      await choose(page, "status");
      await expect(page.getByTestId("workspace-status")).toHaveCount(0);
    });
  });
}

test.describe("Status bar language, readiness and no polling (real layout)", () => {
  test.use({ ...desktop, viewport: { width: 1280, height: 800 } });

  test("English LTR then Arabic RTL and back; a not-ready answer is shown; focus triggers one throttled re-check and nothing polls", async ({ page }) => {
    const api = await signedIn(page);
    await choose(page, "status");
    await expect(page.getByTestId("status-connection")).toContainText(E("status.conn.ready"));
    await expect(page.locator("html")).toHaveAttribute("dir", "ltr");
    await expect(page.getByTestId("workspace-status")).toHaveCSS("direction", "ltr");
    await page.getByRole("button", { name: "العربية" }).click();
    await expect(page.getByTestId("status-connection")).toContainText(A("status.conn.ready"));
    await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
    await expect(page.getByTestId("workspace-status")).toHaveCSS("direction", "rtl");
    const readyCalls = () => api.requests.filter((r) => r.path === "/api/v1/health/ready").length;
    expect(readyCalls()).toBe(1);
    api.ready = false;
    await page.evaluate(() => window.dispatchEvent(new Event("focus")));
    await page.waitForTimeout(300);
    expect(readyCalls()).toBe(1); // inside the 60 s minimum interval: throttled
    await page.clock.install();
    await page.clock.fastForward(5 * 60_000); // five minutes pass: a timer-driven poll would have fired
    await page.waitForTimeout(300);
    expect(readyCalls()).toBe(1);
    await page.evaluate(() => window.dispatchEvent(new Event("focus"))); // after the interval a focus re-checks once and shows the not-ready answer
    await expect(page.getByTestId("status-connection")).toContainText(A("status.conn.database_unavailable"));
    expect(readyCalls()).toBe(2);
    await expect(page.getByTestId("status-company")).toContainText(A("dash.company"));
    await page.getByRole("button", { name: /English|EN/ }).click();
    await expect(page.locator("html")).toHaveAttribute("dir", "ltr");
    await expect(page.getByTestId("status-company")).toContainText(E("dash.company"));
  });
});
