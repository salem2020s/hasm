import { mkdirSync } from "node:fs";
import { join } from "node:path";
import AxeBuilder from "@axe-core/playwright";
import { expect, test, type Page, type Route } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, makeDeterministic, settle, type Locale } from "./capture";
import { expectChevronVertical, expectVisibleInForcedColors, expectFirstLineAboveBar, headerHeight, measureRestoredEditor } from "./workbookHeader";

/**
 * Workbook adoption of the cash voucher editor (Revision 4, slice R4-7d): the Details tab is folded into a header above the tabs, so kind, cash account, date, party, reference, the status, currency and total, the note and Save/Cancel are on screen from every tab with zero tab changes. Arabic RTL and English LTR at 1920x1080, 1366x768 and 960x600. Evidence for a reviewer to LOOK at; it approves nothing. Screenshots are written outside qa-artifacts (R47D_SHOTS overrides).
 */
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;
const OUT_DIR = process.env.R47D_SHOTS ?? join(__dirname, "../qa-artifacts/r4-7d");
const VIEWS = [{ name: "1920x1080", width: 1920, height: 1080 }, { name: "1366x768", width: 1366, height: 768 }, { name: "960x600", width: 960, height: 600 }] as const;
const STAMP = "2026-03-05T08:00:00Z";
const DOC_ID = "00000007-2222-3333-4444-555555555555";
const ACCOUNT = { id: "ca1", kind: "cashbox", code: "BOX1", nameAr: "صندوق BOX1", nameEn: "Cashbox BOX1", branchId: "b1", accountId: "g1", account: { id: "g1", code: "1101", nameAr: "الصندوق", nameEn: "Cash" }, currency: "JOD", bankName: null, bankBranchName: null, accountNumberMasked: null, hasAccountNumber: false, isActive: true, revision: 1, createdAtUtc: STAMP, updatedAtUtc: STAMP };
const DOC = { id: DOC_ID, kind: "receipt", cashAccountId: "ca1", branchId: "b1", currency: "JOD", voucherDate: "2026-03-05", partyId: null, reference: "RCT-2026-17", note: null, status: "draft", total: 150, submittedBy: null, updatedBy: "u1", revision: 2, createdBy: "u1", createdAtUtc: STAMP, updatedAtUtc: STAMP, replayed: false,
  lines: [{ lineNo: 1, accountId: "a1", amount: 100, description: "Line one" }, { lineNo: 2, accountId: "a2", amount: 50, description: null }],
  events: [{ kind: 1, fromStatus: null, toStatus: "draft", revision: 1, actorUserId: "aaaaaaaa-0000-0000-0000-000000000000", reason: null, atUtc: STAMP }] };

const PAYMENT_ID = "00000008-2222-3333-4444-555555555555";
const PAYMENT = { ...DOC, id: PAYMENT_ID, kind: "payment", reference: "PAY-2026-17" };

async function enter(page: Page, locale: Locale, t: (k: string) => string, writes: string[], vouchers = [DOC]) {
  const api = new MockApi("web");
  api.extraPermissions = ["company.cashvouchers.view", "company.cashvouchers.create", "company.cashvouchers.update", "company.cashvouchers.submit", "company.cashvouchers.cancel", "company.cashaccounts.view"];
  await makeDeterministic(page);
  await api.install(page);
  const cors = { "access-control-allow-origin": "http://127.0.0.1:4173", "access-control-allow-credentials": "true" };
  const ok = (route: Route, body: unknown) => route.fulfill({ status: 200, contentType: "application/json", headers: cors, body: JSON.stringify(body) });
  await page.route((u) => u.pathname.startsWith("/api/v1/company/cash-vouchers"), (route) => {
    const req = route.request();
    if (req.method() !== "GET" && req.method() !== "OPTIONS") writes.push(`${req.method()} ${req.url()}`);
    const id = new URL(req.url()).pathname.split("/").at(-1);
    const voucher = vouchers.find((item) => item.id === id);
    return voucher ? ok(route, voucher) : ok(route, { vouchers, total: vouchers.length, offset: 0, limit: 50 });
  });
  await page.route((u) => u.pathname === "/api/v1/company/cash-accounts", (route) => ok(route, { accounts: [ACCOUNT], branches: [{ id: "b1", code: "MAIN", nameAr: "الرئيسي", nameEn: "Main", isActive: true }], can: { create: [], update: [], activate: [], revealNumber: [] } }));
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  if (locale === "en") { await page.locator(".auth-lang button").click(); await expect(page.locator("html")).toHaveAttribute("lang", "en"); }
  await page.getByLabel(t("login.user")).fill("amal");
  await page.getByLabel(t("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: t("login.submit") }).click();
  await page.getByRole("button", { name: COMPANY[locale] }).click();
  await expect(page.getByTestId("company-name")).toContainText(COMPANY[locale]);
  await page.evaluate(() => { window.location.hash = "#/accounting/cash-vouchers"; });
  return api;
}

for (const locale of LOCALES) for (const vp of VIEWS) {
  const t = (k: string): string => { const v = catalog[locale][k]; if (v === undefined) throw new Error(`missing catalog key ${k}`); return v; };
  const REQUIRED = ["cv-kind", "cv-account", "cv-date", "cv-reference"];
  test.describe(`cash voucher header ${locale} ${vp.name}`, () => {
    test.use({ viewport: { width: vp.width, height: vp.height } });
    const shot = async (page: Page, api: MockApi, name: string) => {
      await settle(page, api);
      mkdirSync(OUT_DIR, { recursive: true });
      await page.screenshot({ path: join(OUT_DIR, `${locale}-${vp.name}-${name}.png`), animations: "disabled", caret: "hide" });
    };
    const noOverflow = async (page: Page) => expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth + 1), "no horizontal page scroll").toBe(true);
    const bar = (page: Page) => page.getByTestId("cv-actions");
    const openSaved = async (page: Page) => { await page.getByTestId(`cv-${DOC_ID}`).getByRole("button").first().click(); await expect(page.getByTestId("cv-header")).toBeVisible(); };

    test("F-4 receipt and payment follow the reference with reachable header, lines, history and list", async ({ page }) => {
      const writes: string[] = [];
      const api = await enter(page, locale, t, writes, [DOC, PAYMENT]);
      const list = page.getByTestId("cv-list-workspace");
      await expect(list.getByRole("rowheader", { name: PAYMENT.reference })).toBeVisible();
      await shot(page, api, "f4-list");
      for (const voucher of [DOC, PAYMENT]) {
        const open = list.getByTestId(`cv-${voucher.id}`).getByRole("button").first();
        await open.press("Enter");
        const header = page.getByTestId("cv-header");
        await expect(page.getByRole("heading", { name: t(`cashv.form.${voucher.kind}`) })).toBeVisible();
        await expect(header.getByTestId("cv-status")).toContainText(t("cashd.status.draft"));
        for (const id of [...REQUIRED, "cv-party"]) await expect(header.locator(`#${id}`)).toBeInViewport();
        await expectFirstLineAboveBar(page, "cv-line-0", "cv-actions", `F-4 ${locale} ${voucher.kind}`);
        const metrics = await page.evaluate(() => {
          const box = (selector: string) => {
            const rect = document.querySelector(selector)!.getBoundingClientRect();
            return { top: Math.round(rect.top), bottom: Math.round(rect.bottom), width: Math.round(rect.width) };
          };
          return {
            header: box("[data-testid=cv-header]"), row: box("[data-testid=cv-line-0]"), actions: box("[data-testid=cv-actions]"),
            fields: ["cv-kind", "cv-account", "cv-date", "cv-party", "cv-reference"].map((id) => [id, box("#" + id).width]),
            pageOverflow: document.documentElement.scrollWidth - innerWidth,
          };
        });
        expect(metrics.pageOverflow).toBeLessThanOrEqual(1);
        console.log("F4", JSON.stringify({ locale, viewport: vp.name, kind: voucher.kind, ...metrics }));
        await shot(page, api, `f4-${voucher.kind}-lines`);
        await page.getByRole("tab", { name: new RegExp(`^${t("cashv.tab.lines")}`) }).press(locale === "ar" ? "ArrowLeft" : "ArrowRight");
        const history = page.getByRole("tab", { name: new RegExp(`^${t("cashd.tab.history")}`) });
        await expect(history).toBeFocused();
        await expect(history).toHaveAttribute("aria-selected", "true");
        await expect(header.getByTestId("cv-total")).toBeVisible();
        await expect(bar(page).getByRole("button", { name: t("cashd.save"), exact: true })).toBeInViewport();
        if (vp.height === 600) {
          const { violations } = await new AxeBuilder({ page }).include(".voucher-editor").withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
          expect(violations.filter(({ impact }) => impact === "serious" || impact === "critical")).toEqual([]);
        }
        await shot(page, api, `f4-${voucher.kind}-history`);
        await page.getByRole("button", { name: t("cashv.back_to_list"), exact: true }).press("Enter");
        await expect(open).toBeFocused();
      }
      expect(writes).toEqual([]);
    });

    test("opening a voucher preserves the list filter, scroll and return focus", async ({ page }) => {
      const writes: string[] = [];
      const populated = [...Array.from({ length: 30 }, (_, i) => ({ ...DOC, id: `voucher-${i}`, reference: `RCT-${i}` })), DOC];
      await enter(page, locale, t, writes, populated);
      const filter = page.locator("#cv-f-kind");
      await filter.selectOption("receipt");
      const trigger = page.getByTestId(`cv-${DOC_ID}`).getByRole("button").first();
      await trigger.scrollIntoViewIfNeeded();
      const before = await page.evaluate(() => window.scrollY);
      expect(before).toBeGreaterThan(0);
      await trigger.press("Enter");
      const list = (await page.getByTestId("cv-list-workspace").boundingBox())!;
      const header = (await page.getByTestId("cv-header").boundingBox())!;
      expect(list.y).toBeGreaterThan(header.y + header.height);
      await expect(page.getByTestId("cv-header")).toBeInViewport();
      await expect.poll(() => page.evaluate(() => window.scrollY)).toBe(0);
      const reference = page.locator("#cv-reference");
      await reference.fill("RESIZE-KEEPS-DRAFT");
      await reference.focus();
      await page.setViewportSize({ width: 960, height: 600 });
      await expect(reference).toBeFocused();
      await expect(reference).toHaveValue("RESIZE-KEEPS-DRAFT");
      await page.setViewportSize({ width: vp.width, height: vp.height });
      await reference.fill(DOC.reference);
      await bar(page).getByRole("button", { name: t("cashd.close_form"), exact: true }).press("Enter");
      await expect(trigger).toBeFocused();
      await expect(filter).toHaveValue("receipt");
      await expect.poll(() => page.evaluate(() => window.scrollY)).toBe(before);
      expect(writes).toEqual([]);
    });

    test("saved voucher: the header fields, total and Save are on screen from every tab with zero tab changes; the first line row is complete above the bar", async ({ page }) => {
      const writes: string[] = [];
      const api = await enter(page, locale, t, writes);
      await openSaved(page);
      await expect(page.getByRole("tab", { name: new RegExp(`^${t("cashv.tab.lines")}`) })).toHaveAttribute("aria-selected", "true");
      await expect(page.getByRole("tab"), "Lines and History only: the Details tab is folded into the header").toHaveCount(2);
      for (const name of [t("cashv.tab.lines"), t("cashd.tab.history")]) {
        await page.getByRole("tab", { name: new RegExp(`^${name}`) }).click();
        for (const f of REQUIRED) { await expect(page.locator(`#${f}`), `${f} on ${name}`).toBeVisible(); if (vp.height >= 768) await expect(page.locator(`#${f}`), `${f} on ${name}`).toBeInViewport(); }
        await expect(page.getByTestId("cv-total"), `total on ${name}`).toBeVisible();
        for (const label of [t("cashd.close_form"), t("cashd.save")]) await expect(bar(page).getByRole("button", { name: label, exact: true })).toBeInViewport();
        await noOverflow(page);
        console.log(`R4-7d cash voucher ${locale} ${vp.name} ${name} header-height=${await headerHeight(page, "cv-header")}`);
        await shot(page, api, `saved-${name === t("cashv.tab.lines") ? "lines" : "history"}`);
      }
      await page.getByRole("tab", { name: new RegExp(`^${t("cashv.tab.lines")}`) }).click();
      if (vp.height >= 768) await expectFirstLineAboveBar(page, "cv-line-0", "cv-actions", `cash voucher ${locale} ${vp.name}`);
      await expect(page.locator("html")).toHaveAttribute("dir", locale === "ar" ? "rtl" : "ltr");
      expect(writes, "tab switches send nothing").toEqual([]);
    });

    test("collapsed header: one summary line, the lines come up, Save stays, the header comes back with its input", async ({ page }) => {
      const writes: string[] = [];
      const api = await enter(page, locale, t, writes);
      await openSaved(page);
      await page.locator("#cv-reference").fill("RCT-KEEP");
      const before = await page.getByTestId("cv-line-0").boundingBox();
      await expectChevronVertical(page, false, `cash voucher ${locale} ${vp.name} open`);
      await expectVisibleInForcedColors(page, `cash voucher ${locale} ${vp.name} open`);
      await page.getByTestId("record-head-toggle").click();
      await expect(page.getByTestId("record-head-summary")).toBeVisible();
      await expectChevronVertical(page, true, `cash voucher ${locale} ${vp.name} collapsed`);
      await expect(page.locator("#cv-reference")).toBeHidden();
      const after = await page.getByTestId("cv-line-0").boundingBox();
      console.log(`R4-7d cash voucher ${locale} ${vp.name} collapsed header=${await headerHeight(page, "cv-header")} line-0 top ${Math.round(before!.y)} -> ${Math.round(after!.y)}`);
      expect(after!.y, "collapsing moves the lines up").toBeLessThan(before!.y);
      for (const label of [t("cashd.close_form"), t("cashd.save")]) await expect(bar(page).getByRole("button", { name: label, exact: true })).toBeInViewport();
      await noOverflow(page);
      await shot(page, api, "saved-collapsed");
      await page.getByTestId("record-head-toggle").click();
      await expect(page.locator("#cv-reference")).toHaveValue("RCT-KEEP");
      expect(writes).toEqual([]);
    });

    test("all three tools docked (Learning Mode, Information Panel, Calculator): the header stays complete, Save/Cancel stay on screen, a focused line control is never under the bar", async ({ page }) => {
      const writes: string[] = [];
      const api = await enter(page, locale, t, writes);
      await openSaved(page);
      const sample = async (state: string) => {
        if (vp.height !== 600) return;
        await measureRestoredEditor(page, "cash", locale, state, "cv-header", "cv-line-0", "cv-actions");
        expect(await page.evaluate(() => window.scrollY), `${state} stays at first paint`).toBe(0);
        await expect(page.getByTestId("cv-header")).toBeInViewport({ ratio: 1 });
        await expectFirstLineAboveBar(page, "cv-line-0", "cv-actions", `cash voucher ${locale} ${state}`);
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
      await expect(page.getByTestId("info-voucher-status")).toContainText(t("cashd.status.draft"));
      await expect(page.getByTestId("info-voucher-currency")).toContainText("JOD");
      await expect(page.getByTestId("calculator")).toBeVisible();
      await expect(page.getByTestId("cv-header")).toBeInViewport();
      for (const f of REQUIRED) await expect(page.locator(`#${f}`), f).toBeVisible();
      for (const label of [t("cashd.close_form"), t("cashd.save")]) await expect(bar(page).getByRole("button", { name: label, exact: true })).toBeInViewport();
      await noOverflow(page);
      console.log(`R4-7d cash voucher ${locale} ${vp.name} tools-docked header-height=${await headerHeight(page, "cv-header")}`);
      await page.locator("#cv-l0-amount").focus();
      const r = await page.evaluate(() => {
        const f = document.activeElement!.getBoundingClientRect(), b = document.querySelector("[data-testid=cv-actions]")!.getBoundingClientRect();
        return { bottom: f.bottom, barTop: b.top };
      });
      expect(r.bottom, "the focused line control ends above the sticky action row").toBeLessThanOrEqual(r.barTop + 1);
      await shot(page, api, "saved-tools");
      expect(writes).toEqual([]);
    });

    test("new voucher: header and Lines; Save with nothing entered lists the header error, the link focuses the cash account with no tab change; the party help and the note open by keyboard", async ({ page }) => {
      const writes: string[] = [];
      const api = await enter(page, locale, t, writes);
      await page.getByRole("button", { name: t("cashv.new"), exact: true }).click();
      await expect(page.getByTestId("cv-header")).toBeVisible();
      await expect(page.getByRole("tab"), "Lines only before a first save: no History, no placeholder tab").toHaveCount(1);
      expect(await page.evaluate(() => window.scrollY)).toBe(0);
      await expect(page.getByTestId("cv-header")).toBeInViewport({ ratio: 1 });
      for (const f of [...REQUIRED, "cv-party"]) await expect(page.locator(`#${f}`), f).toBeInViewport();
      console.log(`R4-7d cash voucher ${locale} ${vp.name} new header-height=${await headerHeight(page, "cv-header")}`);
      await shot(page, api, "new-empty");
      await bar(page).getByRole("button", { name: t("cashd.save"), exact: true }).click();
      const summary = page.getByTestId("error-summary");
      await expect(summary).toBeVisible();
      await summary.getByRole("button", { name: new RegExp(`^${t("cashv.account_field")}`) }).click();
      await expect(page.locator("#cv-account")).toBeFocused();
      await expect(page.locator("#cv-account")).toBeInViewport();
      await noOverflow(page);
      await shot(page, api, "new-errors");
      await page.getByRole("button", { name: t("form.help_for").replace("{label}", t("cashv.party")) }).focus();
      await page.keyboard.press("Enter");
      await expect(page.getByTestId("cv-party-help")).toBeVisible();
      await page.getByTestId("note-disclosure").locator("summary").focus();
      await page.keyboard.press("Enter");
      await page.locator("#cv-note").fill("typed note");
      await shot(page, api, "new-note-open");
      await page.emulateMedia({ forcedColors: "active" });
      await shot(page, api, "new-forced-colors");
      await page.emulateMedia({ forcedColors: "none" });
      expect(writes, "no write without a successful Save").toEqual([]);
    });
  });
}
