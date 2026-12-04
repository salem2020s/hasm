import { devices, expect, test, type Page } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD, type Mode } from "./mockApi";
import { chooseAccountItem } from "./accountMenu";

/**
 * Personal notes (W2-S8) through the REAL production bundle and the stateful mock of /api/v1/me/notes: create, edit (revision), reload, sign out and in again, delete, in Arabic RTL and English LTR, identically for the
 * Web (cookie + CSRF) and Desktop (bearer) transports. The server rules (ownership, privacy, company membership) are covered by the PostgreSQL tests; this checks the screen and the transport.
 */
const { defaultBrowserType: _d, ...desktop } = devices["Desktop Chrome"]!;
const L = (lang: "ar" | "en") => (k: string) => catalog[lang][k]!;

async function start(page: Page, api: MockApi, lang: "ar" | "en") {
  await page.addInitScript((l) => { try { localStorage.setItem("hasm.locale", l); } catch { /* none */ } }, lang);
  await api.install(page);
  await page.goto("/");
  await signIn(page, lang);
}
async function signIn(page: Page, lang: "ar" | "en") {
  const label = L(lang);
  await page.locator("input[name=login]").waitFor();
  await page.getByLabel(label("login.user")).fill("amal");
  await page.getByLabel(label("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: label("login.submit") }).click();
  const company = page.getByRole("button", { name: /Amal Co|شركة الأمل/ });
  await company.click();
  await expect(page.getByTestId("company-name")).toBeVisible();
}

for (const mode of ["web", "desktop"] as Mode[]) {
  for (const lang of ["ar", "en"] as const) {
    test.describe(`Personal notes (${mode}, ${lang})`, () => {
      test.use({ ...desktop, viewport: { width: 1280, height: 800 } });

      test("create, change, survive a reload and a new sign-in, then delete", async ({ page }) => {
        const t = L(lang);
        const api = new MockApi(mode);
        await start(page, api, lang);
        await chooseAccountItem(page, "nav-notes");
        await expect(page.getByRole("heading", { level: 1, name: t("notes.title") })).toBeVisible();
        expect(await page.evaluate(() => document.documentElement.dir)).toBe(lang === "ar" ? "rtl" : "ltr");
        await page.getByTestId("notes-new").click();
        await page.getByTestId("note-title").fill("Supplier call");
        await page.getByTestId("note-body").fill("Ask about the delivery date.\nسطر عربي");
        await page.getByTestId("note-save").click();
        await expect(page.getByTestId("notes-notice")).toHaveText(t("notes.saved"));
        expect(api.notes.size).toBe(1);
        await page.getByTestId("note-body").fill("Ask about the delivery date.\nNew line");
        await page.getByTestId("note-save").click();
        await expect.poll(() => [...api.notes.values()][0]?.revision).toBe(2);
        // sign out and in again: the note is on the server, not in the browser
        await chooseAccountItem(page, "nav-logout");
        await signIn(page, lang);
        await chooseAccountItem(page, "nav-notes");
        await page.getByRole("button", { name: /Supplier call/ }).click();
        await expect(page.getByTestId("note-body")).toHaveValue("Ask about the delivery date.\nNew line");
        // every call carried the right credentials and the anti-CSRF header on changes
        const notesCalls = api.requests.filter((r) => r.path.startsWith("/api/v1/me/notes"));
        expect(notesCalls.length).toBeGreaterThan(3);
        expect(notesCalls.every((r) => (mode === "web" ? r.cookie && !r.bearer : r.bearer && !r.cookie))).toBe(true);
        expect(notesCalls.filter((r) => r.method !== "GET").every((r) => r.csrfHeader)).toBe(true);
        await page.getByTestId("note-delete").click();
        await page.getByRole("dialog").getByRole("button", { name: t("notes.delete_confirm") }).click();
        await expect(page.getByTestId("notes-notice")).toHaveText(t("notes.deleted"));
        expect(api.notes.size).toBe(0);
      });

      test("is keyboard operable and a stale save is reported without overwriting", async ({ page }) => {
        const t = L(lang);
        const api = new MockApi(mode);
        await start(page, api, lang);
        await chooseAccountItem(page, "nav-notes");
        await page.getByTestId("notes-new").focus();
        await page.keyboard.press("Enter");
        await expect(page.getByTestId("note-title")).toBeFocused();                       // a new note puts the focus in the title
        await page.keyboard.type("Keyboard note");
        await page.keyboard.press("Tab");
        await page.keyboard.type("text");
        await page.getByTestId("note-save").focus();
        await page.keyboard.press("Enter");
        await expect(page.getByTestId("notes-notice")).toHaveText(t("notes.saved"));
        const id = [...api.notes.keys()][0]!;
        api.notes.set(id, { ...api.notes.get(id)!, body: "changed elsewhere", revision: 5 });
        await page.getByTestId("note-body").fill("my edit");
        await page.getByTestId("note-save").click();
        await expect(page.getByTestId("notes-conflict")).toBeVisible();
        expect(api.notes.get(id)!.body).toBe("changed elsewhere");
        await expect(page.getByTestId("note-body")).toHaveValue("my edit");
      });
    });
  }
}
