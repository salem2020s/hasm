import { expect, test } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, WORKSPACE_VIEWPORTS, makeDeterministic, recorder } from "./capture";
import { REGISTERED_SCREENS } from "../apps/web/src/screenRegistry";

/**
 * Q-L34 (CLEARANCE-C1 section 7 criterion 6): the 18 registered report screens in their first usable state and the sidebar groups that list them, Arabic RTL and English LTR at
 * 1920x1080, 1366x768 and 960x600, built with the production bundle and the mock API (no backend). It asserts what each capture is named after (the page heading, no page-level
 * horizontal scroll, the sidebar item of the group) and approves nothing: the images are evidence for the independent design fidelity review (G1 stays open until then).
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;
const CODES = [...new Set(REGISTERED_SCREENS.flatMap((s) => [s.access.permission, ...(s.access.anyOf ?? []), s.access.anyScope].filter((x): x is string => !!x)))];
const slug = (p: string) => p.slice(1).replace(/\//g, "-");

for (const locale of LOCALES) for (const vp of WORKSPACE_VIEWPORTS) {
  const t = (k: string): string => { const v = catalog[locale][k]; if (v === undefined) throw new Error(`missing catalog key ${k}`); return v; };
  test.describe(`registered reports ${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });

    test("each registered route renders its page and the sidebar lists it", async ({ page }) => {
      test.setTimeout(240_000);
      const api = new MockApi("web");
      api.extraPermissions = [...CODES, "company.stockbalance.view"];                        // stock valuation needs BOTH codes for its real first state
      api.fixtures["/api/v1/company/print/templates"] = { items: [] };                        // the two print screens load on open: valid, empty answers
      api.fixtures["/api/v1/company/print/standard-templates"] = { items: [] };
      // The other screens that read on open (QL34-M1): valid, empty answers in the shape of each page's own test fixtures; synthetic, no data is invented beyond emptiness.
      api.fixtures["/api/v1/company/inbox/alerts"] = { items: [], total: 0, offset: 0, limit: 50, digest: "d".repeat(32), unavailable: [], truncated: [] };
      api.fixtures["/api/v1/company/commercial-reconciliation"] = { asOf: "2026-03-31", complete: true, clean: true, sections: [] };
      api.fixtures["/api/v1/company/numbering-register"] = { total: 0, offset: 0, limit: 25, items: [] };
      api.fixtures["/api/v1/company/numbering-register/summary"] = { missingCap: 1000, groups: [] };
      api.fixtures["/api/v1/company/stock-tracking/reports/balances"] = { report: "balances", total: 0, skip: 0, take: 50, expiringSoonDays: 30, operativeDate: "2026-03-31", partialScope: false, items: [] };
      api.fixtures["/api/v1/company/stock-tracking/reports/expiry-register"] = { report: "expiry", total: 0, skip: 0, take: 50, expiringSoonDays: 30, operativeDate: "2026-03-31", partialScope: false, items: [] };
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
      const shot = recorder(page, api, locale, vp);
      for (const s of REGISTERED_SCREENS) {
        await page.evaluate((h) => { window.location.hash = h; }, `#${s.path}`);
        const heading = page.locator("#content h1, #content h2").first();
        await expect(heading, s.path).toBeVisible();
        await expect(page.getByTestId("forbidden"), s.path).toHaveCount(0);
        await expect(page.locator('#content [data-testid$="-forbidden"]'), `${s.path} must show its real first state, not a page-level forbidden state`).toHaveCount(0);
        await expect(page.locator('#content [data-testid$="-error"], #content [data-testid$="-gated"]'), `${s.path} must show its designed first state, not a load error`).toHaveCount(0);
        // QL34-M4: the active route's item is open and inside the visible part of the sidebar (scrolled into view), also at 960x600.
        const active = page.locator('.cascading-menu-vertical [aria-current="page"]').first();
        await expect(active, `${s.path} active sidebar item`).toBeVisible();
        await expect.poll(async () => active.evaluate((el) => { const r = el.getBoundingClientRect(); const c = el.closest(".cascading-menu-vertical")!.getBoundingClientRect(); return r.top >= c.top - 1 && r.bottom <= c.bottom + 1; }), { message: `${s.path} active sidebar item is scrolled into view` }).toBe(true);
        const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
        expect(overflow, `${s.path} page-level horizontal scroll`).toBeLessThanOrEqual(0);
        if (s.path === "/accounting/bank-statement-import") {   // QL34-L2 / M3: a chevron disclosure (mirrored in RTL) and catalogue text in the file control
          const chev = page.locator(".disclosure-chevron").first();
          expect(await chev.evaluate((el) => getComputedStyle(el).transform), "disclosure chevron mirrors in RTL").toBe(locale === "ar" ? "matrix(-1, 0, 0, 1, 0, 0)" : "none");
          await expect(page.locator(".file-input-button")).toHaveText(t("lwb1.file.choose"));
          await expect(page.locator(".file-input-name")).toHaveText(t("lwb1.file.none"));
        }
        await shot(`reg-${slug(s.path)}`, "first-state", { busy: true, evidence: [heading] });
      }
      // The sidebar groups: every registered label is present in the DOM of its group (the cascading menu renders its panel on hover).
      const tops = page.locator(".cascading-menu-vertical > ul.menu-bar > li");
      const count = await tops.count();
      expect(count).toBeGreaterThan(3);
      const seen = new Set<string>();
      for (let i = 0; i < count; i++) {
        await tops.nth(i).hover();
        const text = (await tops.nth(i).textContent()) ?? "";
        for (const s of REGISTERED_SCREENS) if (text.includes(t(s.labelKey))) seen.add(s.path);
        await shot(`reg-sidebar-group-${i + 1}`, "hover", { busy: true });
      }
      expect([...seen].sort(), "every registered route is listed in some sidebar group").toEqual(REGISTERED_SCREENS.map((s) => s.path).sort());
    });
  });
}
