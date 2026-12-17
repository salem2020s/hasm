import { expect, test, A, E, API_HEADERS, apiUrl, openEnglish, signedInContext, apiContext, signInApi, state } from "../support";
import type { BrowserContext, Page } from "@playwright/test";

/**
 * E2E-LWV3 assistance guide and Learning Mode (V-7) through the REAL shell, API and PostgreSQL (no mocked response). Only behaviour that is both documented and implemented in the pinned source is asserted:
 *  - the four learning choices (Learning Mode, guided assistance, field help, first-visit suggestions) are independent per-user booleans, ALL default OFF (absent row), saved by the server preferences
 *    `learningMode`, `learningGuided`, `learningFieldHelp`, `learningFirstVisit` (global scope, `UserPreferenceRegistry.cs`), changed in the User preferences dialog (`UserPreferencesDialog.tsx`, opened from the
 *    View menu or from the panel's own button) and shown in the Learning panel of the secondary region (`AssistancePanel.tsx`, `LearningPanel.tsx`, `SecondaryPanels.tsx`);
 *  - the lesson follows the page (`pageIdForRoute`), a page without an entry says so, the panel text direction follows the content language, no horizontal overflow at the approved sizes.
 * Every state changed here (preferences rows, panel visibility, language, viewport) is restored in a finally block; one administrator sign-in (one TOTP code) serves the whole file.
 */
const KEYS = ["learningMode", "learningGuided", "learningFieldHelp", "learningFirstVisit"] as const;
const SIZES = [{ width: 1920, height: 1080 }, { width: 1366, height: 768 }, { width: 960, height: 600 }] as const;
const pref = (key: string) => apiUrl(`/api/v1/me/preferences/${key}`);
const im = (rev: number) => ({ ...API_HEADERS, "if-match": `"${rev}"` });
const noHorizontalScroll = (page: Page) => page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth);
const go = (page: Page, hash: string) => page.evaluate((h) => { window.location.hash = h; }, hash);

let ctx: BrowserContext;
let page: Page;

async function clearPrefs(context: BrowserContext) {
  for (const key of KEYS) {
    const r = await context.request.get(pref(key));
    if (r.status() === 200) expect((await context.request.delete(pref(key), { headers: im((await r.json()).revision) })).status(), `clear ${key}`).toBe(204);
  }
}
const serverValue = async (key: string) => { const r = await ctx.request.get(pref(key)); return r.status() === 200 ? (await r.json()).value : r.status(); };

/** The View menu entry of the Learning panel is a checkbox: set it to `on` (idempotent). */
async function panel(on: boolean) {
  await page.getByTestId("view-menu-button").click();
  const item = page.getByTestId("view-menu-learning");
  if ((await item.getAttribute("aria-checked")) === String(on)) await page.keyboard.press("Escape"); else await item.click();
  if (on) await expect(page.getByTestId("assistance-panel")).toBeVisible(); else await expect(page.getByTestId("assistance-panel")).toHaveCount(0);
}
async function openPrefs() {
  await page.getByTestId("view-menu-button").click();
  await page.getByTestId("view-menu-learning-prefs").click();
  const dlg = page.getByTestId("user-preferences");
  await expect(dlg).toBeVisible();
  return dlg;
}

/** Ends a scenario from the UI's own state: every switch is turned off through the dialog (so the page's preference cache agrees), the rows are deleted, and the page is reloaded so the next scenario starts from the server state. */
async function resetAll() {
  try {
    const dlg = await openPrefs();
    for (const k of ["pref.learning.mode", "pref.learning.guided", "pref.learning.fieldHelp", "pref.learning.firstVisit"]) {
      const sw = dlg.getByRole("switch", { name: E(k) });
      if (await sw.isChecked()) await sw.uncheck();
    }
    await page.getByTestId("user-preferences-close").click();
    // the page saves in the background: wait until no key is stored as true, so a late write of "false" cannot land AFTER the rows are deleted below and leave an explicit row behind
    for (const key of KEYS) await expect.poll(() => serverValue(key), { message: `${key} flushed off before the rows are deleted` }).not.toBe(true);
  } catch { /* best effort: the reload below still starts from the server state */ }
  await clearPrefs(ctx);
  await page.reload();
  await openEnglish(page);
}

test.describe("E2E-LWV3 assistance guide and Learning Mode", () => {
  test.describe.configure({ mode: "serial" });

  test.beforeAll(async ({ browser }) => {
    ctx = await browser.newContext({ baseURL: state.webUrl });
    await signedInContext(ctx);
    page = await ctx.newPage();
    await clearPrefs(ctx);
    await openEnglish(page);
  });
  test.afterAll(async () => {
    try { await clearPrefs(ctx); } finally { await ctx.close(); }
  });

  test("E2E-LWV3-A1 all four choices are OFF for a user who never chose; the panel says so and offers the preferences; Escape closes the dialog and returns focus", async () => {
    try {
      for (const key of KEYS) expect(await serverValue(key), `${key}: no row = never chosen`).toBe(404);
      await go(page, "#/company/accounts");
      await panel(true);
      await expect(page.getByTestId("assist-off")).toContainText(E("assist.off"));
      await expect(page.getByTestId("learning-panel")).toHaveCount(0);
      await page.getByTestId("assist-open-prefs").click();
      const dlg = page.getByTestId("user-preferences");
      await expect(dlg).toHaveAttribute("aria-modal", "true");
      await expect(dlg.getByRole("heading", { name: E("pref.user.title") })).toBeVisible();
      const switches = dlg.getByRole("switch");
      await expect(switches).toHaveCount(4);
      for (const k of ["pref.learning.mode", "pref.learning.guided", "pref.learning.fieldHelp", "pref.learning.firstVisit"]) {
        await expect(dlg.getByRole("switch", { name: E(k) })).not.toBeChecked();
      }
      await expect(dlg.getByRole("switch", { name: E("pref.learning.mode") }), "focus starts on the first switch").toBeFocused();
      await page.keyboard.press("Escape");
      await expect(dlg).toHaveCount(0);
      await expect(page.getByTestId("assist-open-prefs"), "focus returns to the opener").toBeFocused();
      for (const key of KEYS) expect(await serverValue(key), `${key} unchanged by opening and closing`).toBe(404);
    } finally {
      await panel(false);
    }
  });

  test("E2E-LWV3-A2 Learning Mode: switching it on shows the lesson of the current page, a page without an entry says so, the choice is saved on the server for this user only and switching off restores the off message", async () => {
    try {
      await go(page, "#/company/accounts");
      await panel(true);
      const dlg = await openPrefs();
      await dlg.getByRole("switch", { name: E("pref.learning.mode") }).check();
      await page.getByTestId("user-preferences-close").click();
      await expect(dlg).toHaveCount(0);
      const lesson = page.getByTestId("learning-panel");
      await expect(lesson).toHaveAttribute("data-page-id", "company.chart-of-accounts");
      await expect(lesson).toHaveAttribute("dir", "ltr");
      await expect(lesson.getByRole("heading", { name: E("learning.how") })).toBeVisible();
      await expect(page.getByTestId("assist-off")).toHaveCount(0);
      await expect.poll(() => serverValue("learningMode"), { message: "saved in the background" }).toBe(true);
      for (const other of KEYS.filter((k) => k !== "learningMode")) expect(await serverValue(other), `${other} not implied`).toBe(404);

      await go(page, "#/company/branches");   // no registered lesson page
      await expect(page.getByTestId("learning-empty")).toHaveText(E("learning.none"));
      await go(page, "#/company/accounts");
      await expect(lesson).toHaveAttribute("data-page-id", "company.chart-of-accounts");

      const other = await apiContext();       // the choice belongs to the signed-in user only
      try { await signInApi(other, "nobody"); expect((await other.get(pref("learningMode"))).status()).toBe(404); } finally { await other.dispose(); }

      const dlg2 = await openPrefs();
      await dlg2.getByRole("switch", { name: E("pref.learning.mode") }).uncheck();
      await page.getByTestId("user-preferences-close").click();
      await expect(page.getByTestId("assist-off")).toBeVisible();
      await expect(page.getByTestId("learning-panel")).toHaveCount(0);
      await expect.poll(() => serverValue("learningMode")).toBe(false);
    } finally {
      await panel(false);
      await resetAll();
    }
  });

  test("E2E-LWV3-A3 the saved choice is read back from the server after a reload; Arabic shows the lesson right-to-left and English restores left-to-right", async () => {
    try {
      const put = await ctx.request.put(pref("learningMode"), { headers: im(0), data: { value: true } });
      expect(put.status(), await put.text()).toBe(200);
      await page.reload();
      await openEnglish(page);
      await go(page, "#/company/accounts");
      await panel(true);
      const lesson = page.getByTestId("learning-panel");
      await expect(lesson).toHaveAttribute("data-page-id", "company.chart-of-accounts");
      const dlg = await openPrefs();
      await expect(dlg.getByRole("switch", { name: E("pref.learning.mode") }), "server value drives the switch").toBeChecked();
      await page.keyboard.press("Escape");

      await page.getByRole("button", { name: "العربية" }).click();
      await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
      await expect(lesson).toHaveAttribute("dir", "rtl");
      await expect(lesson).toHaveAttribute("lang", "ar");
      await expect(lesson.getByRole("heading", { name: A("learning.how") })).toBeVisible();
      expect(await noHorizontalScroll(page)).toBe(true);
      await page.getByRole("button", { name: "English" }).click();
      await expect(page.locator("html")).toHaveAttribute("dir", "ltr");
      await expect(lesson).toHaveAttribute("dir", "ltr");
      await expect(lesson.getByRole("heading", { name: E("learning.how") })).toBeVisible();
    } finally {
      if ((await page.locator("html").getAttribute("lang")) !== "en") await page.getByRole("button", { name: "English" }).click();
      await panel(false);
      await resetAll();
    }
  });

  test("E2E-LWV3-A4 guided assistance and field help are independent of Learning Mode: each shows only its own section", async () => {
    try {
      await go(page, "#/company/accounts");
      await panel(true);
      let dlg = await openPrefs();
      await dlg.getByRole("switch", { name: E("pref.learning.guided") }).check();
      await page.getByTestId("user-preferences-close").click();
      await expect(page.getByTestId("assist-guided").getByRole("heading", { name: E("assist.guided") })).toBeVisible();
      await expect(page.getByTestId("learning-panel"), "Learning Mode itself stays off").toHaveCount(0);
      await expect(page.getByTestId("assist-field-help")).toHaveCount(0);
      await expect.poll(() => serverValue("learningGuided")).toBe(true);
      expect(await serverValue("learningMode")).toBe(404);

      dlg = await openPrefs();
      await expect(dlg.getByRole("switch", { name: E("pref.learning.mode") })).not.toBeChecked();
      await dlg.getByRole("switch", { name: E("pref.learning.fieldHelp") }).check();
      await page.getByTestId("user-preferences-close").click();
      await expect(page.getByTestId("assist-field-help").getByRole("heading", { name: E("assist.field") })).toBeVisible();
      await expect(page.getByTestId("assist-field-state"), "no field help registered for the chart of accounts").toHaveText(E("assist.field_none"));
      await expect.poll(() => serverValue("learningFieldHelp")).toBe(true);

      dlg = await openPrefs();
      await dlg.getByRole("switch", { name: E("pref.learning.guided") }).uncheck();
      await page.getByTestId("user-preferences-close").click();
      await expect(page.getByTestId("assist-guided")).toHaveCount(0);
      await expect(page.getByTestId("assist-field-help")).toBeVisible();
      await expect.poll(() => serverValue("learningGuided")).toBe(false);
    } finally {
      await panel(false);
      await resetAll();
    }
  });

  test("E2E-LWV3-A5 no horizontal overflow at 1920x1080, 1366x768 and 960x600 with the Learning panel shown", async () => {
    const original = page.viewportSize();
    try {
      const put = await ctx.request.put(pref("learningMode"), { headers: im(0), data: { value: true } });
      expect(put.status(), await put.text()).toBe(200);
      await page.reload();
      await openEnglish(page);
      await go(page, "#/company/accounts");
      await panel(true);
      for (const size of SIZES) {
        await page.setViewportSize(size);
        await expect(page.getByTestId("company-name")).toBeVisible();
        expect(await noHorizontalScroll(page), `${size.width}x${size.height}`).toBe(true);
      }
    } finally {
      if (original) await page.setViewportSize(original);
      await panel(false);
      await resetAll();
    }
  });
});
