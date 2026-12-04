import { devices, expect, test, type Browser, type Page } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD, type Mode } from "./mockApi";
import { chooseAccountItem } from "./accountMenu";

/**
 * Server per-user preferences (W1-S6) through the REAL production bundle and the stateful mock of /api/v1/me/preferences: workspace choices and the interface language persist
 * across sign-out/sign-in and across a second "device" (a new browser context with empty storage), identically for the Web (cookie + CSRF) and Desktop (bearer) transports; a refused
 * server (403, second factor not enrolled) leaves the behaviour device-local.
 */
const { defaultBrowserType: _d, ...desktop } = devices["Desktop Chrome"]!;
const E = (k: string) => catalog.en[k]!;

async function open(page: Page, api: MockApi) {
  await api.install(page);
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
}
async function signIn(page: Page, lang: "ar" | "en") {
  const label = (k: string) => catalog[lang][k]!;
  await page.getByLabel(label("login.user")).fill("amal");
  await page.getByLabel(label("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: label("login.submit") }).click();
  await page.getByRole("button", { name: /Amal Co|شركة الأمل/ }).click();
  await expect(page.getByTestId("company-name")).toBeVisible();
}
async function newDevice(browser: Browser, api: MockApi, deviceLocale?: string): Promise<Page> {
  const context = await browser.newContext({ ...desktop, viewport: { width: 1280, height: 800 }, baseURL: "http://127.0.0.1:4173" });
  if (deviceLocale) await context.addInitScript((l) => { try { if (!localStorage.getItem("hasm.locale")) localStorage.setItem("hasm.locale", l); } catch { /* none */ } }, deviceLocale);
  const page = await context.newPage();
  await open(page, api);
  return page;
}
const go = (page: Page, hash: string) => page.evaluate((h) => { window.location.hash = h; }, hash);
const choose = async (page: Page, id: string) => { await page.getByTestId("view-menu-button").click(); await page.getByTestId(`view-menu-${id}`).click(); };
const row = (api: MockApi, id: string) => api.prefs.get(id)?.value;

for (const mode of ["web", "desktop"] as Mode[]) {
  test.describe(`Server preferences (${mode} transport)`, () => {
    test.use({ ...desktop, viewport: { width: 1280, height: 800 } });

    test("workspace choices are saved to the server, survive sign-out/sign-in and follow the user to a second device; sign-out clears the device cache but not the server rows", async ({ page, browser }) => {
      const api = new MockApi(mode);
      api.seedJournalEntry();
      await open(page, api);
      await page.locator(".auth-lang button").click();                       // English on the login screen (device key)
      await signIn(page, "en");
      await expect.poll(() => row(api, "language|")).toBe("en");           // the device key was imported once (If-Match 0)
      await go(page, "#/accounting/journal");
      await expect(page.getByTestId("jrn-table")).toBeVisible();
      await page.getByTestId("report-filters-toggle").click();               // collapse the filters
      await page.getByTestId("jrn-columns-toggle").click();
      await page.getByTestId("jrn-columns-description").uncheck();           // hide an optional column
      await page.keyboard.press("Escape");
      await choose(page, "status");                                          // status bar on
      await expect(page.getByTestId("workspace-status")).toBeVisible();
      await expect.poll(() => row(api, "statusBar|")).toEqual({ visible: true });
      await expect.poll(() => row(api, "filters|journal.list")).toEqual({ values: { collapsed: true } });
      await expect.poll(() => (row(api, "columns|journal.list") as { visible: string[] } | undefined)?.visible?.includes("description")).toBe(false);
      expect(api.prefWrites.every((w) => w.ifMatch !== undefined)).toBe(true);

      // sign out: the device cache goes, the server rows stay
      await chooseAccountItem(page, "nav-logout");
      await page.locator("input[name=login]").waitFor();
      // only the non-user owner sentinel and the default layout (re-stored by the mounted provider) remain: none of the user's own choices
      const left = await page.evaluate(() => Object.fromEntries(Object.keys(localStorage).filter((k) => k.startsWith("hasm.pref.v1.")).map((k) => [k, localStorage.getItem(k)])));
      expect(Object.keys(left).sort()).toEqual(["hasm.pref.v1.__owner", "hasm.pref.v1.workspace.layout"]);
      expect(left["hasm.pref.v1.__owner"]).toBe(JSON.stringify(""));
      expect(left["hasm.pref.v1.workspace.layout"]).not.toContain("statusBar\":{\"visible\":true");
      expect(api.prefWrites.some((w) => w.method === "DELETE")).toBe(false);
      expect(row(api, "statusBar|")).toEqual({ visible: true });

      // sign in again on the same device
      await signIn(page, "en");
      await expect(page.getByTestId("workspace-status")).toBeVisible();
      await go(page, "#/accounting/journal");
      await expect(page.getByTestId("report-filters-toggle")).toHaveAttribute("aria-expanded", "false");
      await expect(page.getByTestId("jrn-table").getByText(E("jrn.description"), { exact: true })).toHaveCount(0);

      // a second device (new context, empty storage): the Arabic login screen, then the user's choices
      const second = await newDevice(browser, api);
      await expect(second.locator("html")).toHaveAttribute("dir", "rtl");
      await signIn(second, "ar");
      await expect(second.locator("html")).toHaveAttribute("lang", "en");  // the saved language follows the user, no reload
      await expect(second.locator("html")).toHaveAttribute("dir", "ltr");
      await expect(second.getByTestId("workspace-status")).toBeVisible();
      await go(second, "#/accounting/journal");
      await expect(second.getByTestId("report-filters-toggle")).toHaveAttribute("aria-expanded", "false");
      await expect(second.getByTestId("jrn-table").getByText(E("jrn.description"), { exact: true })).toHaveCount(0);
      await second.context().close();
    });

    test("favorites and recents (W2-S4): saved as page ids on the server, cleared from the device at sign-out, restored at the next sign-in and on a second device", async ({ page, browser }) => {
      const api = new MockApi(mode);
      api.seedJournalEntry();
      await open(page, api);
      await page.locator(".auth-lang button").click();                       // English on the login screen (device key)
      await signIn(page, "en");
      await go(page, "#/accounting/journal");
      await expect(page.getByTestId("jrn-table")).toBeVisible();
      await page.getByTestId("fav-toggle").click();
      await expect(page.getByTestId("fav-toggle")).toHaveAttribute("aria-pressed", "true");
      await expect.poll(() => row(api, "favorites|")).toEqual({ items: expect.arrayContaining([{ kind: "page", id: "accounting:journal" }]) });
      await chooseAccountItem(page, "nav-logout");
      await page.locator("input[name=login]").waitFor();
      expect(await page.evaluate(() => localStorage.getItem("hasm.pref.v1.workspace.favorites"))).toBeNull();
      await signIn(page, "en");
      await page.getByTestId("fav-button").click();
      await expect(page.getByTestId("fav-page-accounting:journal")).toBeVisible();
      const second = await newDevice(browser, api, "ar");
      await signIn(second, "ar");
      await second.getByTestId("fav-button").click();
      await second.getByTestId("fav-page-accounting:journal").click();
      await expect(second.getByTestId("jrn-table")).toBeVisible();
      await second.context().close();
    });

    test("language precedence: the saved preference wins over the device key; a switch is saved and reaches another device", async ({ page, browser }) => {
      const api = new MockApi(mode);
      api.prefs.set("language|", { value: "en", revision: 4 });
      await api.install(page);
      await page.addInitScript(() => { try { localStorage.setItem("hasm.locale", "ar"); } catch { /* none */ } });
      await page.goto("/");
      await page.locator("input[name=login]").waitFor();
      await expect(page.locator("html")).toHaveAttribute("dir", "rtl");     // before sign-in: the device key chooses the login language
      await signIn(page, "ar");
      await expect(page.locator("html")).toHaveAttribute("lang", "en");     // after sign-in: the user's saved language
      expect(api.prefWrites.filter((w) => w.key === "language")).toEqual([]);   // applying it is not a new choice
      await page.getByRole("button", { name: "العربية" }).click();           // the user switches to Arabic: immediate, no reload
      await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
      await expect.poll(() => row(api, "language|")).toBe("ar");
      expect(api.prefWrites.find((w) => w.key === "language")!.ifMatch).toBe('"4"');
      const second = await newDevice(browser, api, "en");
      await expect(second.locator("html")).toHaveAttribute("dir", "ltr");   // this device's key says English ...
      await signIn(second, "en");
      await expect(second.locator("html")).toHaveAttribute("dir", "rtl");   // ... the user's saved preference says Arabic
      await second.context().close();
    });

    test("a server that refuses the preferences (second factor not enrolled) leaves the device-local behaviour unchanged", async ({ page }) => {
      const api = new MockApi(mode);
      api.prefsRefused = true;
      await open(page, api);
      await page.locator(".auth-lang button").click();
      await signIn(page, "en");
      await choose(page, "status");
      await expect(page.getByTestId("workspace-status")).toBeVisible();
      if (mode === "web") {                                                  // (the desktop bearer token lives in memory only: a reload is a new sign-in there)
        await page.reload();                                                 // device-local persistence as before
        await expect(page.getByTestId("workspace-status")).toBeVisible();
      }
      await page.getByRole("button", { name: "العربية" }).click();
      await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
      expect(api.prefWrites).toEqual([]);
      expect(api.prefs.size).toBe(0);
    });
  });
}
