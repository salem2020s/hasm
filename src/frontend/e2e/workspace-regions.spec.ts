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
  // The shell is only SETTLED once its first-display effect has moved focus to #content (App.tsx Shell: a passive effect that runs after the commit the line above
  // already sees, so under load it can land after the next test step) and the page has exactly one visible shell. Waiting for the real conditions (not a delay)
  // means nothing the test does next can be undone by the shell's own startup work.
  await expect.poll(() => page.evaluate(() => document.activeElement?.id), { message: "the shell moves focus to #content on first display" }).toBe("content");
  await expect(page.locator('[data-testid="shell-root"]')).toHaveCount(1);
  await expect(page.locator(".workspace-main")).toHaveCount(1);
}
const ws = (page: Page, fn: "show" | "hide", name: string) => page.evaluate(([f, n]) => (window as unknown as { __hasmWorkspace: Ws }).__hasmWorkspace[f as "show" | "hide"](n!), [fn, name]);

/**
 * A tall page: first field at the top, a spacer, then a last field and a validation message at the very end (appended outside React's children).
 * Idempotent: it never adds a second host, and a host that React removed (a shell remount) is added again, so a retried step always works on exactly one live copy.
 * It returns only when the three elements are rendered (non-empty boxes, i.e. really visible and focusable), not merely present in the DOM.
 */
async function tallContent(page: Page) {
  await page.evaluate(() => {
    if (document.getElementById("e2e-tall")?.isConnected) return;
    const host = document.createElement("div");
    host.id = "e2e-tall";
    host.innerHTML = '<input id="e2e-first" aria-label="first"><div style="height:2400px"></div><input id="e2e-last" aria-label="last"><p id="e2e-msg" role="alert" style="margin:0">Debit and credit must balance</p>';
    document.querySelector(".workspace-main")!.appendChild(host);
  });
  for (const id of ["#e2e-first", "#e2e-last", "#e2e-msg"]) await expect(page.locator(id)).toBeVisible();
}
/** Diagnostics for a failed run: the ancestors of the tall content with their computed display/visibility/inert/size, so a recurrence of the hosted flake names its cause. */
test.afterEach(async ({ page }, info) => {
  if (info.status === "passed" || page.isClosed()) return;
  const body = await page.evaluate(() => {
    const out: string[] = [];
    let el: Element | null = document.getElementById("e2e-last") ?? document.getElementById("e2e-msg");
    if (!el) out.push("tall content is NOT in the document");
    for (; el; el = el.parentElement) {
      const cs = getComputedStyle(el), r = el.getBoundingClientRect(), h = el as HTMLElement;
      out.push(`<${el.tagName.toLowerCase()} class="${h.className}" id="${el.id}"> display=${cs.display} visibility=${cs.visibility} hidden=${h.hidden} inert=${h.inert} box=${Math.round(r.width)}x${Math.round(r.height)}`);
    }
    out.push(`activeElement=${document.activeElement?.tagName}#${document.activeElement?.id} viewport=${innerWidth}x${innerHeight} regions=${document.querySelectorAll(".workspace-main").length}`);
    return out.join("\n");
  }).catch((e) => `diagnostics unavailable: ${String(e)}`);
  await info.attach("dom-diagnostics", { body, contentType: "text/plain" });
});
const box = (page: Page, sel: string) => page.locator(sel).evaluate((el) => { const r = el.getBoundingClientRect(); return { top: r.top, bottom: r.bottom }; });

// RM-4 (height-aware bottom region): at a height where the editor keeps its row the bottom content is INSIDE the sticky footer (the original, strict assertion); at 1280x600 with the status bar the region's content moves to the tool bay of the inline-end column (the footer then holds the status bar), where it must exist exactly once.
for (const { height, inFooter } of [{ height: 800, inFooter: true }, { height: 600, inFooter: false }]) {
  test.describe(`workspace footer on long pages (real layout, 1280x${height})`, () => {
    test.use({ ...desktop, viewport: { width: 1280, height } });

    test("Tab to a field near the end of a tall page keeps it above the sticky footer; the footer stays at the viewport bottom", async ({ page }) => {
      await signedIn(page);
      await tallContent(page);
      await ws(page, "show", "status");
      await ws(page, "show", "bottom");
      const footer = page.getByTestId("workspace-footer");
      await expect(footer).toBeVisible();
      // The bottom region shows its most recent registrant: the test-build hook's marker, or the Calculator (W2-S5) which registers later in the real app.
      if (inFooter) await expect(footer.locator("[data-e2e=bottom], [data-testid=calculator]")).toHaveCount(1);
      else { await expect(page.locator("[data-e2e=bottom], [data-testid=calculator]")).toHaveCount(1); await expect(footer.locator("[data-e2e=bottom], [data-testid=calculator]")).toHaveCount(0); }
      await expect.poll(() => page.evaluate(() => document.documentElement.style.getPropertyValue("--workspace-footer-height"))).toMatch(/^\d+px$/);
      const f = await box(page, '[data-testid="workspace-footer"]');
      expect(Math.round(f.bottom)).toBeLessThanOrEqual(height); // visible at the bottom while the content is scrolled to the top
      expect(f.top).toBeGreaterThan(0);
      // Focus the first field and Tab to the last by keyboard (links and buttons in between are bounded). The whole sequence is one retried unit: a focus
      // that was taken away meanwhile (the shell's startup focus move) restarts it from the first field, while the final assertions stay exactly the same.
      await expect(async () => {
        await tallContent(page);
        await page.locator("#e2e-first").focus();
        expect(await page.evaluate(() => document.activeElement?.id)).toBe("e2e-first");
        for (let i = 0; i < 60 && (await page.evaluate(() => document.activeElement?.id)) !== "e2e-last"; i++) await page.keyboard.press("Tab");
        expect(await page.evaluate(() => document.activeElement?.id)).toBe("e2e-last");
      }).toPass({ timeout: 20_000 });
      const last = await box(page, "#e2e-last");
      const top = (await box(page, '[data-testid="workspace-footer"]')).top;
      expect(last.bottom).toBeLessThanOrEqual(top + 0.5);
      expect(last.top).toBeGreaterThanOrEqual(0);
    });
  });
}

test.describe("workspace footer on long pages (real layout)", () => {
  test.use({ ...desktop, viewport: { width: 1280, height: 600 } });

  test("scrolling a validation message into view keeps it above the footer; hiding the footer removes the offset", async ({ page }) => {
    await signedIn(page);
    await tallContent(page);
    await ws(page, "show", "status");
    await expect(page.getByTestId("workspace-footer")).toBeVisible();
    // The message is really rendered (non-empty box) and, once scrolled to the end, lies fully above the footer; layout-dependent values are polled, not read once.
    await expect(async () => {
      await tallContent(page);
      await page.locator("#e2e-msg").evaluate((el) => el.scrollIntoView({ block: "end" }));
      const m = await box(page, "#e2e-msg");
      const top = (await box(page, '[data-testid="workspace-footer"]')).top;
      expect(m.bottom - m.top).toBeGreaterThan(0);
      expect(m.bottom).toBeLessThanOrEqual(top + 0.5);
    }).toPass({ timeout: 20_000 });
    await expect(page.locator("#e2e-msg")).toBeVisible();
    await ws(page, "hide", "status");
    await expect(page.getByTestId("workspace-footer")).toHaveCount(0);
    expect(await page.evaluate(() => document.documentElement.style.getPropertyValue("--workspace-footer-height"))).toBe("");
  });
});
