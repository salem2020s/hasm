import { expect, test, type Page } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, WORKSPACE_VIEWPORTS, makeDeterministic, recorder, type Locale } from "./capture";

/**
 * Adaptive Workspace visual QA (UI roadmap slice 2, docs/UI-SLICE-2-ADAPTIVE-WORKSPACE.md): the journal entry screen (the reference screen of the approved design package) with every
 * tool combination, in Arabic RTL and English LTR at 1920x1080, 1366x768 and 960x600. Evidence for a reviewer to LOOK at; it asserts the layout mode each capture is named after
 * (and that the unsaved input survives), and approves nothing. Existing screens and sizes of screens.spec.ts are unchanged.
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;

async function enterJournal(page: Page, locale: Locale, t: (k: string) => string, learning = true) {
  const api = new MockApi("web");
  if (learning) api.prefs.set("learningMode|", { value: true, revision: 1 });   // lessons are the user's own opt-in since slice 6a (D-368)
  await makeDeterministic(page);
  await api.install(page);
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  if (locale === "en") { await page.locator(".auth-lang button").click(); await expect(page.locator("html")).toHaveAttribute("lang", "en"); }
  await expect(page.locator("html")).toHaveAttribute("dir", locale === "ar" ? "rtl" : "ltr");
  await page.getByLabel(t("login.user")).fill("amal");
  await page.getByLabel(t("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: t("login.submit") }).click();
  await page.getByRole("button", { name: COMPANY[locale] }).click();
  await expect(page.getByTestId("company-name")).toContainText(COMPANY[locale]);
  await page.evaluate(() => { window.location.hash = "#/accounting/journal"; });
  return api;
}

for (const locale of LOCALES) for (const vp of WORKSPACE_VIEWPORTS) {
  const t = (k: string): string => { const v = catalog[locale][k]; if (v === undefined) throw new Error(`missing catalog key ${k}`); return v; };
  test.describe(`workspace ${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });

    test("journal entry with every tool combination keeps its unsaved filter", async ({ page }) => {
      const api = await enterJournal(page, locale, t);
      const shot = recorder(page, api, locale, vp);
      const toggle = async (id: string) => { await page.getByTestId("view-menu-button").click(); await page.getByTestId(`view-menu-${id}`).click(); };
      const firstInput = page.locator("#content input:not([type=hidden]):not([type=checkbox])").first();
      await expect(firstInput).toBeVisible();
      await firstInput.fill("2026-03-05");
      const mode = () => page.locator(".app-shell").getAttribute("data-nav-mode");

      await shot("workspace-journal", "closed");
      await toggle("learning");
      await expect(page.getByTestId("learning-panel")).toBeVisible();
      await shot("workspace-journal", "learning");
      await toggle("info");
      await expect(page.getByTestId("secondary-tabs")).toBeVisible();
      await shot("workspace-journal", "learning+info");
      await toggle("calculator");
      await expect(page.getByTestId("calculator")).toBeVisible();   // bottom region, or (RM-4, 960x600) the tool bay
      await shot("workspace-journal", "combined");
      // wide panel (640): at 960 it can only be a drawer, at 1366 it forces the rail, at 1920 it stays docked
      const split = page.getByTestId("workspace-splitter-secondary");
      if (await split.count()) { await split.focus(); await page.keyboard.press("End"); }
      const asDrawer = (await page.getByTestId("workspace-backdrop").count()) > 0;
      // A panel that no longer fits opens as a modal drawer and takes focus into itself (the capture below clears focus so runs are reproducible).
      if (asDrawer) expect(await page.evaluate(() => document.getElementById("workspace-secondary")?.contains(document.activeElement) === true)).toBe(true);
      await shot("workspace-journal", "wide");
      expect(["full", "compact"]).toContain(await mode());
      // Whatever the layout did, the document node kept the value; when the panel is a drawer, closing it by Escape folds it and gives focus back.
      if (asDrawer) { await page.getByTestId("workspace-close-secondary").focus(); await page.keyboard.press("Escape"); await expect(page.getByTestId("workspace-backdrop")).toHaveCount(0); }
      await expect(firstInput).toHaveValue("2026-03-05");
    });
  });
}

// Learning preferences (UI roadmap slice 6a, D-368): the dialog with the four native switches over the journal screen, every choice off (the default for a new user) and with choices on,
// in Arabic RTL and English LTR at the three workspace sizes. Evidence for a reviewer to LOOK at against the approved package screenshots (preferences-en/ar.png); it approves nothing.
for (const locale of LOCALES) for (const vp of WORKSPACE_VIEWPORTS) {
  const t = (k: string): string => { const v = catalog[locale][k]; if (v === undefined) throw new Error(`missing catalog key ${k}`); return v; };
  test.describe(`learning preferences ${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });

    test("the four switches: all off by default, then chosen; the page behind keeps its input", async ({ page }) => {
      const api = await enterJournal(page, locale, t, false);
      const shot = recorder(page, api, locale, vp);
      const firstInput = page.locator("#content input:not([type=hidden]):not([type=checkbox])").first();
      await expect(firstInput).toBeVisible();
      await firstInput.fill("2026-03-05");
      await page.getByTestId("view-menu-button").click();
      await page.getByTestId("view-menu-learning-prefs").click();
      const dialog = page.getByTestId("user-preferences");
      await expect(dialog).toBeVisible();
      await expect(dialog.getByRole("switch")).toHaveCount(4);
      for (const s of await dialog.getByRole("switch").all()) await expect(s).not.toBeChecked();
      await expect(dialog.getByRole("switch", { name: t("pref.learning.mode") })).toBeVisible();
      await shot("learning-preferences", "all-off", { evidence: [dialog] });
      await dialog.getByTestId("learning-switch-mode").check();
      await dialog.getByTestId("learning-switch-fieldHelp").check();
      await expect(dialog.getByTestId("learning-switch-guided")).not.toBeChecked();
      await expect(dialog.getByTestId("learning-switch-firstVisit")).not.toBeChecked();
      await shot("learning-preferences", "mode-and-field-help", { evidence: [dialog] });
      await dialog.getByTestId("user-preferences-close").click();
      await expect(dialog).toHaveCount(0);
      await expect(firstInput).toHaveValue("2026-03-05");
      // the assistance panel now offers what was chosen (no first-visit offer: that choice stayed off)
      await page.getByTestId("view-menu-button").click();
      await page.getByTestId("view-menu-learning").click();
      await expect(page.getByTestId("assist-field-help")).toBeVisible();
      await expect(page.getByTestId("learning-panel")).toBeVisible();
      await shot("learning-preferences", "panel-after-choice", { evidence: [page.getByTestId("assistance-panel")] });
      await expect(firstInput).toHaveValue("2026-03-05");
    });
  });
}

// Width changes while input has focus or a drawer is open (review PR 416 M1/M2): real Chromium, where `inert` really blurs the focused element.
for (const locale of LOCALES) {
  const t = (k: string): string => { const v = catalog[locale][k]; if (v === undefined) throw new Error(`missing catalog key ${k}`); return v; };
  test.describe(`workspace resize ${locale}`, () => {
    test.use({ viewport: { width: 1100, height: 700 } });
    const openPanel = async (page: Page) => { await page.getByTestId("view-menu-button").click(); await page.getByTestId("view-menu-learning").click(); await expect(page.getByTestId("learning-panel")).toBeVisible(); };

    test("focus returns to the field after a resize-driven drawer is dismissed", async ({ page }) => {
      await enterJournal(page, locale, t);
      await openPanel(page);                                          // 1100: rail + docked panel
      const input = page.locator("#content input:not([type=hidden]):not([type=checkbox])").first();
      await input.fill("2026-03-05");
      await input.focus();
      await page.setViewportSize({ width: 900, height: 700 });        // the panel no longer fits: modal drawer, the page becomes inert
      await expect(page.getByTestId("workspace-backdrop")).toBeVisible();
      await page.keyboard.press("Escape");
      await expect(page.getByTestId("workspace-backdrop")).toHaveCount(0);
      await expect(input).toBeFocused();
      await expect(input).toHaveValue("2026-03-05");
    });

    test("menu drawer open then shrink: the panel drawer takes over, focus stays inside, Escape works, scroll unlocks", async ({ page }) => {
      await enterJournal(page, locale, t);
      await openPanel(page);
      await page.getByTestId("drawer-toggle").click();
      await expect(page.getByTestId("sidebar")).toHaveAttribute("role", "dialog");
      await page.setViewportSize({ width: 900, height: 700 });
      await expect(page.getByTestId("workspace-backdrop")).toBeVisible();
      await expect(page.getByTestId("sidebar")).not.toHaveAttribute("role", "dialog");
      expect(await page.evaluate(() => document.getElementById("workspace-secondary")?.contains(document.activeElement) === true)).toBe(true);
      await page.keyboard.press("Tab");
      expect(await page.evaluate(() => document.getElementById("workspace-secondary")?.contains(document.activeElement) === true)).toBe(true);
      await page.keyboard.press("Escape");
      await expect(page.getByTestId("workspace-backdrop")).toHaveCount(0);
      expect(await page.evaluate(() => document.body.style.overflow)).toBe("");
    });
  });
}
