import { readFileSync } from "node:fs";
import { join } from "node:path";
import AxeBuilder from "@axe-core/playwright";
import { expect, test, type Page, type Route } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { API, MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, makeDeterministic, type Locale } from "./capture";

/**
 * Automated accessibility scan (`npm run qa:screens`, decision D-379). Backlog item V-3 is only PARTIALLY automated by this file: it does NOT replace screen-reader testing with NVDA, JAWS,
 * VoiceOver or Narrator, which stays NOT VERIFIED. axe-core (through the pinned @axe-core/playwright) scans a representative set of screens at 1366x768 in Arabic RTL and English LTR against
 * the production bundle and the synthetic mock API. A serious or critical violation fails the test unless it is listed in the narrow, versioned `axe-baseline.json` (rule + screen + locale + reason).
 * A baseline entry that no longer matches a finding fails too, so the baseline can only shrink. Findings and reasons: docs/QA/AXE-BASELINE.md. Moderate and minor findings are reported, not failed.
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;
const VIEWPORT = { width: 1366, height: 768 };
const TAGS = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa"];
const BLOCKING = new Set(["serious", "critical"]);
interface BaselineEntry { rule: string; screen: string; locale: Locale | "*"; reason: string; finding: string }
const baseline: { version: number; entries: BaselineEntry[] } = JSON.parse(readFileSync(join(__dirname, "axe-baseline.json"), "utf8"));

async function open(page: Page, locale: Locale) {
  const api = new MockApi("web");
  api.extraPermissions = ["company.commercialdocs.view", "company.commercialdocs.update", "company.ledgerreports.view"];
  await makeDeterministic(page);
  await api.install(page);
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  if (locale === "en") { await page.locator(".auth-lang button").click(); await expect(page.locator("html")).toHaveAttribute("lang", "en"); }
  return api;
}
const go = (page: Page, hash: string) => page.evaluate((h) => { window.location.hash = h; }, hash);

async function scan(page: Page, locale: Locale, screen: string, testInfo: { annotations: { type: string; description?: string }[] }) {
  await page.evaluate(() => document.fonts.ready.then(() => true));
  const result = await new AxeBuilder({ page }).withTags(TAGS).analyze();
  const blocking: string[] = [];
  const matches = (e: BaselineEntry) => e.screen === screen && (e.locale === "*" || e.locale === locale);
  for (const v of result.violations) {
    if (BLOCKING.has(v.impact ?? "")) {
      if (!baseline.entries.some((e) => matches(e) && e.rule === v.id)) blocking.push(`${v.id} (${v.impact}): ${v.help} [${v.nodes.length} node(s)] e.g. ${v.nodes[0]?.target.join(" ")}`);
    } else testInfo.annotations.push({ type: "axe-non-blocking", description: `${screen}/${locale}: ${v.id} (${v.impact}) x${v.nodes.length}` });
  }
  console.log(`axe ${screen}/${locale}: ${result.violations.map((v) => `${v.id}:${v.impact}:${v.nodes.length}`).join(", ") || "no violations"}`);
  expect(blocking, `serious/critical axe violations on ${screen} (${locale}); fix them or add a reasoned entry to e2e-qa/axe-baseline.json`).toEqual([]);
  // A baseline entry for this screen and locale must still match a finding (the baseline only shrinks).
  for (const e of baseline.entries.filter(matches))
    expect(result.violations.some((v) => v.id === e.rule && BLOCKING.has(v.impact ?? "")), `stale baseline entry ${e.rule} on ${screen}: remove it from axe-baseline.json`).toBe(true);
}

for (const locale of LOCALES) {
  const t = (k: string): string => { const v = catalog[locale][k]; if (v === undefined) throw new Error(`missing catalog key ${k}`); return v; };
  test.describe(`axe ${locale} 1366x768`, () => {
    test.use({ viewport: VIEWPORT });
    const enter = async (page: Page) => {
      await page.getByLabel(t("login.user")).fill("amal");
      await page.getByLabel(t("login.password")).fill(PASSWORD);
      await page.getByRole("button", { name: t("login.submit") }).click();
      await page.getByRole("button", { name: COMPANY[locale] }).click();
      await expect(page.getByTestId("company-name")).toContainText(COMPANY[locale]);
    };

    test("sign-in and company selection", async ({ page }, testInfo) => {
      await open(page, locale);
      await scan(page, locale, "sign-in", testInfo);
      await page.getByLabel(t("login.user")).fill("amal");
      await page.getByLabel(t("login.password")).fill(PASSWORD);
      await page.getByRole("button", { name: t("login.submit") }).click();
      await expect(page.getByRole("heading", { name: t("companies.title") })).toBeVisible();
      await scan(page, locale, "company-selection", testInfo);
    });

    test("dashboard and view menu", async ({ page }, testInfo) => {
      await open(page, locale);
      await enter(page);
      await scan(page, locale, "dashboard", testInfo);
      await page.getByTestId("view-menu-button").click();
      await expect(page.getByTestId("view-menu-learning")).toBeVisible();
      await scan(page, locale, "view-menu", testInfo);
    });

    test("journal list, new entry form and validation", async ({ page }, testInfo) => {
      const api = await open(page, locale);
      await enter(page);
      api.seedJournalEntry();
      await go(page, "#/accounting/journal");
      await expect(page.getByRole("button", { name: t("jrn.new") })).toBeVisible();
      await expect(page.getByText("Rent March").first()).toBeVisible();
      await scan(page, locale, "journal-list", testInfo);
      await page.getByRole("button", { name: t("jrn.new") }).click();
      await expect(page.getByTestId("jrn-form")).toBeVisible();
      await scan(page, locale, "journal-form", testInfo);
      await page.getByLabel(t("jrn.debit")).nth(0).fill("125.5");
      await page.getByLabel(t("jrn.credit")).nth(1).fill("100");
      await expect(page.getByText(t("jrn.problem_account"))).toBeVisible();
      await scan(page, locale, "journal-form-validation", testInfo);
    });

    test("commercial documents list", async ({ page }, testInfo) => {
      await open(page, locale);
      const stamp = "2026-03-05T08:00:00Z";
      const ok = (route: Route, body: unknown) => route.fulfill({ status: 200, contentType: "application/json", headers: { "access-control-allow-origin": "http://127.0.0.1:4173", "access-control-allow-credentials": "true" }, body: JSON.stringify(body) });
      const doc = (n: number) => ({ id: `0000000${n}-2222-3333-4444-555555555555`, docType: "commercial_test", branchId: "b1", partyId: "p1", currency: "JOD", documentDate: "2026-03-05", mode: 1, status: 3, note: null,
        submittedBy: null, lastEditedBy: "u1", officialNumber: `2026-00000${n}`, approvedBy: "u2", approvedAtUtc: stamp, sealedAtUtc: stamp, exchangeRate: 1, totalNet: 100 * n, totalTax: 16 * n, totalGross: 116 * n, revision: 3, createdBy: "u1", createdAtUtc: stamp, updatedAtUtc: stamp, replayed: false,
        lines: [], events: [] });
      const docs = [doc(1), doc(2), doc(3)];
      await page.route((u) => u.pathname.startsWith("/api/v1/company/commercial-documents"), (route) => {
        const path = new URL(route.request().url()).pathname;
        if (path.endsWith("/types")) return ok(route, { types: ["commercial_test"], linkPairs: [], shortCloseTypes: [] });
        return ok(route, { documents: docs, total: docs.length });
      });
      await page.route(`${API}/api/v1/company/party-roles?**`, (route) => ok(route, { items: [], total: 0 }));
      await enter(page);
      await go(page, "#/commercial/documents");
      await expect(page.getByText("2026-000001").first()).toBeVisible();
      await scan(page, locale, "commercial-documents", testInfo);
    });

    test("company settings form", async ({ page }, testInfo) => {
      await open(page, locale);
      await enter(page);
      await go(page, "#/company/details/general");
      await expect(page.getByLabel(t("settings.date_format"))).toBeVisible();
      await scan(page, locale, "company-settings", testInfo);
    });

    test("learning panel and walkthrough overlay", async ({ page }, testInfo) => {
      const api = await open(page, locale);
      api.prefs.set("learningMode|", { value: true, revision: 1 });
      await enter(page);
      await go(page, "#/accounting/journal");
      await page.getByTestId("view-menu-button").click();
      await page.getByTestId("view-menu-learning").click();
      await expect(page.getByTestId("learning-panel")).toHaveAttribute("data-page-id", "accounting.journal");
      await scan(page, locale, "learning-panel", testInfo);
      await page.getByTestId("view-menu-button").click();
      await page.getByTestId("view-menu-learning").click();
      await go(page, "#/company/accounts");
      await page.getByTestId("help-menu-button").click();
      await page.getByTestId("help-menu").getByRole("menuitem").first().click();
      await expect(page.getByTestId("tour-counter")).toBeVisible();
      await scan(page, locale, "walkthrough", testInfo);
    });
  });
}
