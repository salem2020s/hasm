import { expect, test, type Page } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, WORKSPACE_VIEWPORTS, makeDeterministic, recorder, type Locale } from "./capture";

/**
 * Revision 5, slice R5-1a: measured height of the application shell chrome (the top bar above the business content) on the journal screen, in Arabic and English at 1920x1080, 1366x768 and
 * 960x600, with the workspace tools closed and combined (Learning Mode + Information Panel + Calculator). The numbers are printed (SHELL-HEIGHT lines) so a reviewer can record them; the
 * 960x600 ceiling of 100 px is the Revision 5 acceptance target (the package's 93 px is a lab figure, this measures the production bundle). Captures are evidence only.
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;
const CEILING_960 = 100;

async function enterJournal(page: Page, locale: Locale, t: (k: string) => string) {
  const api = new MockApi("web");
  api.extraPermissions = ["company.items.view", "company.ledgerreports.view", "company.imports.view", "company.imports.upload"];   // all five Go destinations are offered
  api.prefs.set("learningMode|", { value: true, revision: 1 });
  await makeDeterministic(page);
  await api.install(page);
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  if (locale === "en") { await page.locator(".auth-lang button").click(); await expect(page.locator("html")).toHaveAttribute("lang", "en"); }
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
  test.describe(`shell height ${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });

    test("top bar height, closed and combined", async ({ page }) => {
      const api = await enterJournal(page, locale, t);
      const shot = recorder(page, api, locale, vp);
      const bar = page.locator(".app-topbar");
      const height = async () => Math.round((await bar.boundingBox())!.height);
      const rowTop = async () => Math.round(await page.locator("#content").evaluate((el) => el.getBoundingClientRect().top));
      await expect(page.locator("#content")).toBeVisible();
      const closed = await height();
      // R5-1a/R5-1b: the header tools (company, Change company, Favorites, menu bar View + Go + Help, language, user group) stay on ONE row at every size, closed and combined.
      const rows = () => page.locator(".header-tools").evaluate((el) => new Set(Array.from(el.querySelectorAll(":scope > *:not(.app-menu-bar), .app-menu-bar > *")).map((c) => { const r = c.getBoundingClientRect(); return Math.round((r.top + r.height / 2) / 8); })).size);
      expect(await rows(), "header tools on one row (closed)").toBe(1);
      expect((await bar.locator(".fav-star").boundingBox())!.width).toBeGreaterThanOrEqual(24);
      await shot("shell-height", "closed");
      // R5-1b: the menu bar (View, Go, Help) sits inside that row; the Go menu offers the five read-only destinations. Evidence capture with the Go menu open.
      await page.getByTestId("go-menu-button").click();
      await expect(page.getByTestId("go-menu")).toBeVisible();
      await expect(page.getByTestId("go-menu").getByRole("menuitem")).toHaveCount(5);
      await shot("shell-height", "go-menu-open", { evidence: [page.getByTestId("go-menu")] });
      await page.getByTestId("go-menu").getByRole("menuitem").first().focus();
      await page.keyboard.press("Escape");
      await expect(page.getByTestId("go-menu")).toHaveCount(0);
      await expect(page.getByTestId("go-menu-button")).toBeFocused();
      // The user group (notes, account security, sign out) is one menu; language stays one step away. Evidence capture with the menu open.
      const userBtn = page.getByTestId("user-menu-button");
      await userBtn.click();
      await expect(page.getByTestId("user-menu")).toBeVisible();
      await expect(page.getByTestId("user-menu").getByRole("menuitem")).toHaveCount(3);
      await shot("shell-height", "user-menu-open", { evidence: [page.getByTestId("user-menu")] });
      await page.getByTestId("user-menu").getByRole("menuitem").first().focus();   // the capture helper clears focus; Escape needs it inside the menu
      await page.keyboard.press("Escape");
      await expect(page.getByTestId("user-menu")).toHaveCount(0);
      await expect(userBtn).toBeFocused();
      await expect(page.locator(".header-tools").getByRole("button", { name: locale === "ar" ? "English" : "العربية" })).toBeVisible();
      const quick = page.getByTestId("quick-access-button");
      await quick.focus();
      await page.keyboard.press("ArrowDown");
      await expect(page.getByTestId("quick-access").getByRole("menuitem", { name: t("cmd.palette.open") })).toBeFocused();
      await page.keyboard.press("Escape");
      await expect(quick).toBeFocused();
      const toggle = async (id: string) => { await page.getByTestId("view-menu-button").click(); await page.getByTestId(`view-menu-${id}`).click(); };
      await toggle("learning"); await toggle("info"); await toggle("calculator");
      await expect(page.getByTestId("calculator")).toBeVisible();   // docked in the side tool bay (the desktop bottom dock was removed, D-497)
      const combined = await height();
      expect(await rows(), "header tools on one row (combined)").toBe(1);
      await shot("shell-height", "combined");
      // eslint-disable-next-line no-console
      console.log(`SHELL-HEIGHT ${locale} ${vp.name} closed=${closed} combined=${combined} contentTop=${await rowTop()}`);
      if (vp.name === "960x600") { expect(closed).toBeLessThanOrEqual(CEILING_960); expect(combined).toBeLessThanOrEqual(CEILING_960); }
    });
  });
}
