import AxeBuilder from "@axe-core/playwright";
import { mkdirSync } from "node:fs";
import { join } from "node:path";
import { expect, test, type Page, type Route } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { API, MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, makeDeterministic, settle, type Locale } from "./capture";
import { expectFirstLineAboveBar, expectLineRowFits, expectPairsOnOneLine, headerHeight, measureRestoredEditor } from "./workbookHeader";

/**
 * Workbook adoption of the commercial document editor (Revision 4, slice R4-7a): the Document tab is folded into a header above the tabs, so the required fields, the seal metadata and Save/Cancel are on screen from every tab
 * with zero tab changes. Arabic RTL and English LTR at 1920x1080, 1366x768 and 960x600. Evidence for a reviewer to LOOK at; it approves nothing. Screenshots are written outside qa-artifacts (R47A_SHOTS overrides).
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;
const OUT_DIR = process.env.R47A_SHOTS ?? join(__dirname, "../qa-artifacts/r4-7a");
const VIEWS = [{ name: "1920x1080", width: 1920, height: 1080 }, { name: "1366x768", width: 1366, height: 768 }, { name: "960x600", width: 960, height: 600 }] as const;
const STAMP = "2026-03-05T08:00:00Z";
const DOC_ID = "00000004-2222-3333-4444-555555555555";
const DOC = { id: DOC_ID, docType: "commercial_test", branchId: "b1", partyId: "p1", currency: "USD", documentDate: "2026-03-05", mode: 1, status: 3, note: null, submittedBy: null, lastEditedBy: "u1", officialNumber: "2026-000004",
  approvedBy: "u2", approvedAtUtc: STAMP, sealedAtUtc: STAMP, exchangeRate: 1, totalNet: -1234.5, totalTax: -197.52, totalGross: -1432.02, revision: 3, createdBy: "u1", createdAtUtc: STAMP, updatedAtUtc: STAMP, replayed: false,
  lines: [{ lineNo: 1, itemId: "i1", unitId: "u1", quantity: 2, warehouseId: null, lineNet: -1234567.123456, pricingHash: "a".repeat(64) }], events: [{ kind: 1, fromStatus: null, toStatus: 1, revision: 1, actorUserId: "u1", reason: null, atUtc: STAMP }] };

async function enter(page: Page, locale: Locale, t: (k: string) => string, writes: string[]) {
  const api = new MockApi("web");
  api.extraPermissions = ["company.commercialdocs.view", "company.commercialdocs.update", "company.commercialdocs.create"];
  await makeDeterministic(page);
  await api.install(page);
  const cors = { "access-control-allow-origin": "http://127.0.0.1:4173", "access-control-allow-credentials": "true" };
  const ok = (route: Route, body: unknown) => route.fulfill({ status: 200, contentType: "application/json", headers: cors, body: JSON.stringify(body) });
  await page.route((u) => u.pathname.startsWith("/api/v1/company/commercial-documents"), (route) => {
    const req = route.request();
    if (req.method() !== "GET" && req.method() !== "OPTIONS") writes.push(`${req.method()} ${req.url()}`);
    const path = new URL(req.url()).pathname;
    if (path.endsWith("/types")) return ok(route, { types: ["commercial_test"], linkPairs: [], shortCloseTypes: [] });
    if (path.endsWith("/approvals")) return ok(route, { plan: [], decisions: [] });
    if (path.endsWith("/links")) return ok(route, { links: [] });
    if (path.endsWith("/short-closes")) return ok(route, { shortCloses: [] });
    if (path.endsWith("/line-quantities")) return ok(route, { lines: [] });
    return path.endsWith(DOC_ID) ? ok(route, DOC) : ok(route, { documents: [DOC], total: 1 });
  });
  await page.route(`${API}/api/v1/company/pricing/policy`, (route) => ok(route, { policy: { version: 1, isDefault: false, priceDecimals: 4, moneyDecimals: 2, minMarginPercent: null, marginAction: 1, listPrecedence: 1, discountPrecedence: 1, createdAtUtc: null }, can: { configure: false } }));
  await page.route(`${API}/api/v1/company/taxes/policy`, (route) => ok(route, { policy: { configured: true, version: 1, moneyDecimals: 4, mode: 1, level: 1 }, can: { configure: false } }));
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  if (locale === "en") { await page.locator(".auth-lang button").click(); await expect(page.locator("html")).toHaveAttribute("lang", "en"); }
  await page.getByLabel(t("login.user")).fill("amal");
  await page.getByLabel(t("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: t("login.submit") }).click();
  await page.getByRole("button", { name: COMPANY[locale] }).click();
  await expect(page.getByTestId("company-name")).toContainText(COMPANY[locale]);
  await page.evaluate(() => { window.location.hash = "#/commercial/documents"; });
  return api;
}

for (const locale of LOCALES) for (const vp of VIEWS) {
  const t = (k: string): string => { const v = catalog[locale][k]; if (v === undefined) throw new Error(`missing catalog key ${k}`); return v; };
  const REQUIRED = ["cd-doctype", "cd-branch", "cd-currency", "cd-date", "cd-mode"];
  test.describe(`commercial header ${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });
    const shot = async (page: Page, api: MockApi, name: string) => {
      await settle(page, api);
      mkdirSync(OUT_DIR, { recursive: true });
      await page.screenshot({ path: join(OUT_DIR, `${locale}-${vp.name}-${name}.png`), animations: "disabled", caret: "hide" });
    };
    const noOverflow = async (page: Page) => expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth + 1), "no horizontal page scroll").toBe(true);

    test("RM-7c-6: populated list uses semantic roles and exposes its first row", async ({ page }) => {
      const writes: string[] = [];
      const api = await enter(page, locale, t, writes);
      const table = page.getByTestId("commdocs-table");
      await expect(table).toBeVisible();
      for (const id of ["cd-type", "cd-status", "cd-branch"]) {
        await expect(page.locator(`#${id}`).locator("xpath=ancestor::*[@data-field-size][1]")).toHaveAttribute("data-field-size", "m");
      }
      await settle(page, api);
      const row = page.getByTestId(`doc-${DOC_ID}`);
      const rect = await row.boundingBox();
      expect(rect, "first row has geometry").not.toBeNull();
      expect(rect!.y, "first row starts in viewport").toBeGreaterThanOrEqual(0);
      expect(rect!.y + rect!.height, "complete first row visible without vertical scrolling").toBeLessThanOrEqual(vp.height + 1);
      await noOverflow(page);
      await shot(page, api, "rm7c6-list");
      expect(writes).toEqual([]);
    });

    test("saved document: identity fields, seal metadata and Save are on screen from every tab with zero tab changes", async ({ page }) => {
      const writes: string[] = [];
      const api = await enter(page, locale, t, writes);
      await page.locator("table.data-table").getByRole("button", { name: t("commdoc.view") }).first().click();
      await expect(page.getByTestId("doc-header")).toBeVisible();
      await expect(page.getByRole("tab", { name: new RegExp(`^${t("commdoc.tab.lines")}`) })).toHaveAttribute("aria-selected", "true");
      const headerToggle = page.getByTestId("record-head-toggle");
      if (vp.height === 600) {
        await expect(headerToggle).toHaveAttribute("aria-expanded", "false");
        await expect(page.getByTestId("record-head-summary")).toBeInViewport();
        await expectFirstLineAboveBar(page, "line-0", "commercial-actions", `initial commercial ${locale} ${vp.name}`);
        await headerToggle.focus();
        await page.keyboard.press("Enter");
        await expect(headerToggle).toHaveAttribute("aria-expanded", "true");
      }
      const tabs = ["lines", "links", "history"] as const;
      for (const id of tabs) {
        await page.getByRole("tab", { name: new RegExp(`^${t(`commdoc.tab.${id}`)}`) }).click();
        // zero tab changes: the header is in the DOM above the tabs and shown on every tab; with a tall window it is also entirely on screen (a 600 px window scrolls the page, the sticky action row stays)
        for (const f of [...REQUIRED, "cd-number"]) { await expect(page.locator(`#${f}`), `${f} on ${id}`).toBeVisible(); if (vp.height >= 768) await expect(page.locator(`#${f}`), `${f} on ${id}`).toBeInViewport(); }
        await expect(page.getByTestId("seal-meta")).toBeVisible();
        // R4-7b (D-400): the mode of an approved document is locked, so its hint is on-demand help like the currency format; both stay accessible descriptions
        for (const h of ["cd-currency-help", "cd-mode-help"]) await expect(page.locator(`#${h}`), `${h} is not drawn until asked for`).toHaveClass(/visually-hidden/);
        await expect(page.locator("#cd-currency")).toHaveAccessibleDescription(t("commdoc.currency_hint"));
        await expect(page.getByTestId("party-change"), "a saved document shows its party on one line, the search box on demand").toBeVisible();
        await expect(page.locator("#cd-party")).toHaveCount(0);
        for (const name of [t("inv.cancel"), t("inv.save")]) await expect(page.getByTestId("commercial-actions").getByRole("button", { name })).toBeInViewport();
        await noOverflow(page);
        await expectPairsOnOneLine(page, "seal-meta", `${locale} ${vp.name} ${id}`);   // F11: each seal label shares a line with its value
        console.log(`R4-7a ${locale} ${vp.name} ${id} header-height=${await headerHeight(page, "doc-header")}`);
        await shot(page, api, `saved-${id}`);
      }
      await page.getByRole("tab", { name: new RegExp(`^${t("commdoc.tab.lines")}`) }).click();
      // A4 (RM-7c-7): asserted at every size incl. 960x600. At 960x600 the header opens collapsed (existing RecordHead behaviour); the loop above expanded it on purpose, so collapse it again (a user choice, nothing is lost: the body stays mounted).
      if (vp.height === 600) { await headerToggle.focus(); await page.keyboard.press("Enter"); await expect(headerToggle).toHaveAttribute("aria-expanded", "false"); await page.evaluate(() => window.scrollTo(0, 0)); }
      await expectFirstLineAboveBar(page, "line-0", "commercial-actions", `commercial ${locale} ${vp.name}`);   // F9: a COMPLETE first line row, not a partial overlap
      await expect(page.locator("html")).toHaveAttribute("dir", locale === "ar" ? "rtl" : "ltr");
      expect(writes, "tab switches send nothing").toEqual([]);
    });

    test("all three tools docked (Learning Mode, Information Panel, Calculator): the header stays complete, Save/Cancel stay on screen, a focused line control is never under the bar", async ({ page }) => {
      const writes: string[] = [];
      const api = await enter(page, locale, t, writes);
      await page.locator("table.data-table").getByRole("button", { name: t("commdoc.view") }).first().click();
      await expect(page.getByTestId("doc-header")).toBeVisible();
      const sample = async (state: string) => {
        await measureRestoredEditor(page, "commercial", locale, state, "doc-header", "line-0", "commercial-actions");
        expect(await page.evaluate(() => window.scrollY), `${state} stays at first paint`).toBe(0);
        await expect(page.getByTestId("doc-header")).toBeInViewport({ ratio: 1 });
        if (vp.height === 600) {
          await expectFirstLineAboveBar(page, "line-0", "commercial-actions", `commercial ${locale} ${state}`);
          await expectLineRowFits(page, "line-0", `commercial ${locale} ${state}`, 144);   // M-1: no horizontal clipping in S0/S1/S2 at 960x600
          for (const [id, min] of [["cd-item-0", 192], ["cd-unit-0", 144]] as const) {
            const control = page.locator(`#${id}`);
            await expect(control).toBeInViewport({ ratio: 1 });
            const width = (await control.boundingBox())!.width;
            expect(width, `${id} retains its semantic minimum (${locale} ${state})`).toBeGreaterThanOrEqual(min - 1);
            console.log(`commercial ${locale} ${state} ${id} width=${width}`);
          }
        }
        if (vp.height > 600) await expectFirstLineAboveBar(page, "line-0", "commercial-actions", `commercial ${locale} ${state}`);
        if (vp.height > 600) expect(await expectLineRowFits(page, "line-0", `commercial ${locale} ${vp.name} ${state}`), "1366/1920 geometry unchanged: a table row").toBe("table-row");
        await shot(page, api, `rm8a-${state}`);
      };
      const openTool = async (id: string) => {
        await page.getByTestId("view-menu-button").click();
        await page.getByTestId(`view-menu-${id}`).click();
      };
      await sample("S0");
      await openTool("calculator");
      await expect(page.getByTestId("calculator")).toBeVisible();
      await sample("S1");
      await openTool("learning");
      await openTool("info");
      await expect(page.getByTestId("secondary-tabs").getByRole("tab")).toHaveCount(2);
      await sample("S2");
      if (vp.height === 600) {
        const lines = page.getByRole("table").filter({ has: page.getByTestId("line-0") });
        await expect(lines.getByRole("row").last().getByRole("cell")).toHaveCount(6);
        const { violations } = await new AxeBuilder({ page }).include(".commercial-lines")
          .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa"]).analyze();
        expect(violations.filter(({ impact }) => impact === "serious" || impact === "critical")).toEqual([]);
      }
      if (vp.height === 600) await page.getByTestId("record-head-toggle").click();
      await expect(page.getByTestId("calculator")).toBeVisible();
      for (const f of [...REQUIRED, "cd-number"]) await expect(page.locator(`#${f}`), f).toBeVisible();
      for (const name of [t("inv.cancel"), t("inv.save")]) await expect(page.getByTestId("commercial-actions").getByRole("button", { name, exact: true })).toBeInViewport();
      await noOverflow(page);
      // RM-7c-6 regression guard: the lines table fits its wrapper with all tools docked (no cell min-width pushes the Remove column out of reach)
      const lineWidths = await page.getByTestId("line-0").evaluate((row) => {
        const table = row.closest("table")!;
        return { table: table.getBoundingClientRect().width, wrapper: table.parentElement!.clientWidth, cells: Array.from(row.children, (cell) => [cell.textContent, cell.getBoundingClientRect().width]) };
      });
      expect(lineWidths.table, `lines table fits without inner horizontal scroll: ${JSON.stringify(lineWidths)}`).toBeLessThanOrEqual(lineWidths.wrapper + 1);
      console.log(`R4-7b commercial ${locale} ${vp.name} tools-docked header-height=${await headerHeight(page, "doc-header")}`);
      await page.locator("#cd-qty-0").focus();
      const r = await page.evaluate(() => {
        const f = document.activeElement!.getBoundingClientRect(), b = document.querySelector("[data-testid=commercial-actions]")!.getBoundingClientRect();
        return { bottom: f.bottom, barTop: b.top };
      });
      expect(r.bottom, "the focused line control ends above the sticky action row").toBeLessThanOrEqual(r.barTop + 1);
      await shot(page, api, "saved-tools");
      expect(writes).toEqual([]);
    });

    test("new document: Save with nothing entered lists the header errors, the link focuses a header field with no tab change; the Note disclosure opens by keyboard", async ({ page }) => {
      const writes: string[] = [];
      const api = await enter(page, locale, t, writes);
      await page.getByRole("button", { name: t("commdoc.new") }).click();
      await expect(page.getByTestId("doc-header")).toBeVisible();
      for (const f of REQUIRED) await expect(page.locator(`#${f}`), f).toBeInViewport();
      await shot(page, api, "new-empty");
      // RM-7c-6 regression guard: the party search Field must not carry a second size role (its flex-basis became a HEIGHT and pushed the first editable line below the sticky bar)
      await expectFirstLineAboveBar(page, "line-0", "commercial-actions", `commercial new ${locale} ${vp.name}`);
      await page.getByTestId("commercial-actions").getByRole("button", { name: t("inv.save") }).click();
      const summary = page.getByTestId("error-summary");
      await expect(summary).toBeVisible();
      await expect(page.getByRole("tab", { name: new RegExp(`^${t("commdoc.tab.lines")}`) })).toHaveAttribute("aria-selected", "true");
      await summary.getByRole("button", { name: new RegExp(t("commdoc.branch")) }).click();
      await expect(page.locator("#cd-branch")).toBeFocused();
      await expect(page.locator("#cd-branch")).toBeInViewport();
      await noOverflow(page);
      await shot(page, api, "new-errors");
      await page.getByTestId("note-disclosure").locator("summary").focus();
      await page.keyboard.press("Enter");
      await expect(page.locator("#cd-note")).toBeVisible();
      await page.locator("#cd-note").fill("typed note");
      await page.getByRole("tab", { name: new RegExp(`^${t("commdoc.tab.lines")}`) }).click();
      await expect(page.locator("#cd-note")).toHaveValue("typed note");
      await shot(page, api, "new-note-open");
      expect(writes, "no write without a successful Save").toEqual([]);
    });
  });
}
