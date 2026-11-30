import { devices, expect, test, type Page } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "./mockApi";

/**
 * Workspace regions (W1-S1) in the REAL production CSS and layout. The web server of this suite is built with VITE_E2E_WORKSPACE=1, which exposes
 * window.__hasmWorkspace (test builds only; no production control exists before W1-S2). Real browser scrolling: with the sticky footer shown, keyboard focus and
 * scrolled-to validation messages must stay ABOVE the footer, never under it.
 */
const { defaultBrowserType: _d, ...desktop } = devices["Desktop Chrome"]!;
const E = (k: string) => catalog.en[k]!;
type Ws = { show(n: string): void; hide(n: string): void };

async function signedIn(page: Page) {
  const api = new MockApi("web");
  await api.install(page);
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  await page.locator(".auth-lang button").click();
  await page.getByLabel(E("login.user")).fill("amal");
  await page.getByLabel(E("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: E("login.submit") }).click();
  await page.getByRole("button", { name: "Amal Co" }).click();
  await expect(page.getByTestId("company-name")).toBeVisible();
}
const ws = (page: Page, fn: "show" | "hide", name: string) => page.evaluate(([f, n]) => (window as unknown as { __hasmWorkspace: Ws }).__hasmWorkspace[f as "show" | "hide"](n!), [fn, name]);

/** A tall page: first field at the top, a spacer, then a last field and a validation message at the very end (appended outside React's children). */
async function tallContent(page: Page) {
  await page.evaluate(() => {
    const host = document.createElement("div");
    host.id = "e2e-tall";
    host.innerHTML = '<input id="e2e-first" aria-label="first"><div style="height:2400px"></div><input id="e2e-last" aria-label="last"><p id="e2e-msg" role="alert" style="margin:0">Debit and credit must balance</p>';
    document.querySelector(".workspace-main")!.appendChild(host);
  });
}
const box = (page: Page, sel: string) => page.locator(sel).evaluate((el) => { const r = el.getBoundingClientRect(); return { top: r.top, bottom: r.bottom }; });

test.describe("workspace footer on long pages (real layout)", () => {
  test.use({ ...desktop, viewport: { width: 1280, height: 600 } });

  test("Tab to a field near the end of a tall page keeps it above the sticky footer; the footer stays at the viewport bottom", async ({ page }) => {
    await signedIn(page);
    await tallContent(page);
    await ws(page, "show", "status");
    await ws(page, "show", "bottom");
    const footer = page.getByTestId("workspace-footer");
    await expect(footer).toBeVisible();
    // The bottom region shows its most recent registrant: the test-build hook's marker, or the Calculator (W2-S5) which registers later in the real app.
    await expect(footer.locator("[data-e2e=bottom], [data-testid=calculator]")).toHaveCount(1);
    await expect.poll(() => page.evaluate(() => document.documentElement.style.getPropertyValue("--workspace-footer-height"))).toMatch(/^\d+px$/);
    const f = await box(page, '[data-testid="workspace-footer"]');
    expect(Math.round(f.bottom)).toBeLessThanOrEqual(600); // visible at the bottom while the content is scrolled to the top
    expect(f.top).toBeGreaterThan(0);
    await page.locator("#e2e-first").focus();
    // focus the last field by keyboard: Tab until it is reached (links and buttons in between are bounded)
    for (let i = 0; i < 60 && (await page.evaluate(() => document.activeElement?.id)) !== "e2e-last"; i++) await page.keyboard.press("Tab");
    expect(await page.evaluate(() => document.activeElement?.id)).toBe("e2e-last");
    const last = await box(page, "#e2e-last");
    const top = (await box(page, '[data-testid="workspace-footer"]')).top;
    expect(last.bottom).toBeLessThanOrEqual(top + 0.5);
    expect(last.top).toBeGreaterThanOrEqual(0);
  });

  test("scrolling a validation message into view keeps it above the footer; hiding the footer removes the offset", async ({ page }) => {
    await signedIn(page);
    await tallContent(page);
    await ws(page, "show", "status");
    await expect(page.getByTestId("workspace-footer")).toBeVisible();
    await page.locator("#e2e-msg").evaluate((el) => el.scrollIntoView({ block: "end" }));
    const m = await box(page, "#e2e-msg");
    const top = (await box(page, '[data-testid="workspace-footer"]')).top;
    expect(m.bottom).toBeLessThanOrEqual(top + 0.5);
    await expect(page.locator("#e2e-msg")).toBeVisible();
    await ws(page, "hide", "status");
    await expect(page.getByTestId("workspace-footer")).toHaveCount(0);
    expect(await page.evaluate(() => document.documentElement.style.getPropertyValue("--workspace-footer-height"))).toBe("");
  });
});
