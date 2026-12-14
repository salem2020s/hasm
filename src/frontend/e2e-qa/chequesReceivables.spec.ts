import AxeBuilder from "@axe-core/playwright";
import { expect, test, type Locator, type Page } from "@playwright/test";
import { mkdirSync } from "node:fs";
import { join } from "node:path";
import { COMPANY, LOCALES, WORKSPACE_VIEWPORTS, tr } from "../e2e-geometry/harness";
import { API, MockApi, PASSWORD } from "../e2e/mockApi";
import { makeDeterministic, OUT } from "./capture";

const chequeId = "77b51000-242f-4d01-91a6-2577bf390310";
const partyId = "002b1199-1df9-4eb6-9633-aab0a21efbc0";
const exactAmount = "123456789012345.123456";
const cheque = {
  id: chequeId, direction: "incoming", state: "portfolio", branchId: "b1", partyId, bankName: "Sample Bank", chequeNumber: "CH-0001",
  currency: "JOD", amount: exactAmount, issueDate: "2026-03-15", dueDate: "2026-03-28", revision: 1,
  createdAtUtc: "2026-03-15T10:00:00Z", updatedAtUtc: "2026-03-15T10:00:00Z",
};

async function signedIn(page: Page, locale: (typeof LOCALES)[number], allowed = true) {
  const mock = new MockApi("web");
  await makeDeterministic(page);
  await mock.install(page);
  const scope = "/api/v1/company";
  const config = { missing: false, forbidden: false, invalidBuckets: false };
  const requests: { method: string; path: string; query: URLSearchParams }[] = [];
  const headers = { "access-control-allow-origin": "http://127.0.0.1:4173", "access-control-allow-credentials": "true", "cache-control": "no-store" };
  let chosen = false;
  page.on("response", (response) => {
    if (response.url() === `${API}/api/v1/session/company` && response.request().method() === "POST" && response.ok()) chosen = true;
  });
  await page.route(`${API}/api/v1/access/me`, (route) => {
    if (!chosen || route.request().method() !== "GET") return route.fallback();
    return route.fulfill({ json: { companyId: "c1", grants: [
      { roleId: "basis", scope: "company", scopeId: null, permissions: ["company.profile.view", "company.branches.view", "company.parties.view"] },
      ...(allowed ? [{ roleId: "reader", scope: "branch", scopeId: "b1", permissions: ["company.cheques.view", "company.receivables.view"] }] : []),
    ] }, headers });
  });
  await page.route((url) => url.origin === API && /^\/api\/v1\/company\/(cheques|receivables|branches|parties)(?:\/|$)/.test(url.pathname), (route) => {
    const { pathname, searchParams } = new URL(route.request().url());
    const path = pathname.slice(scope.length);
    const ok = (body: unknown, status = 200) => route.fulfill({ json: body, status, headers });
    if (path === "/branches") return ok({ branches: [
      { id: "b1", code: "MAIN", nameEn: "Main", nameAr: "الرئيسي", isActive: true },
      { id: "b2", code: "OTHER", nameEn: "Hidden branch", nameAr: "فرع غير ظاهر", isActive: true },
    ] });
    if (path === "/parties") return ok({ parties: [{ id: partyId, code: "P01", displayName: "Sample Trading" }], total: 1 });
    requests.push({ method: route.request().method(), path, query: searchParams });
    if (config.forbidden) return ok({ error: "forbidden" }, 403);
    const offset = Number(searchParams.get("offset") ?? 0);
    const limit = Number(searchParams.get("limit") ?? 50);
    if (path === "/cheques") return ok({ items: [{ ...cheque, chequeNumber: offset ? `CH-PAGE-${offset}` : cheque.chequeNumber }], total: 120, offset, limit });
    if (path === "/cheques/due-soon") return ok({
      asOf: "2026-03-31", days: 7, horizon: "2026-04-07", total: 3, offset, limit,
      items: [-3, 0, 7].map((daysToDue, index) => ({ cheque: { ...cheque, id: `${cheque.id.slice(0, -1)}${index}`, chequeNumber: `DUE-0${index + 1}` }, daysToDue, overdue: daysToDue < 0 })),
    });
    if (path.startsWith("/cheques/")) return config.missing ? ok({ error: "cheque_not_found" }, 404) : ok({ cheque, transitions: [
      { id: "event1", fromState: "portfolio", toState: "deposited", actorId: "demo-actor", occurredAtUtc: "2026-03-16T10:00:00Z", note: "First transition" },
      { id: "event2", fromState: "deposited", toState: "under_collection", actorId: "demo-actor", occurredAtUtc: "2026-03-17T10:00:00Z", note: "Second transition" },
    ] });
    if (path === "/receivables/open-items") return ok({
      kind: searchParams.get("kind"), total: 120, offset, limit, items: [
        { documentId: "item1", docType: "invoice", number: "INV-0001", partyId, branchId: "b1", currency: "JOD", documentDate: "2026-03-01",
          dueDate: null, amount: exactAmount, allocated: "0", openAmount: exactAmount },
      ],
    });
    if (config.invalidBuckets) return ok({ error: "validation_failed", fields: [{ field: "buckets", code: "ageing_buckets_invalid" }] }, 400);
    const row = { partyId, currency: "JOD", buckets: ["0", exactAmount, "0", "0", "0"], noDueDate: "5.006", total: "123456789012350.129456" };
    return ok({
      kind: searchParams.get("kind"), asOf: "2026-03-31", upperBoundsDays: [30, 60, 90], bucketLabels: ["current", "1-30", "31-60", "61-90", "over_90"],
      rows: [row], currencyTotals: [{ ...row, partyId: null }, { partyId: null, currency: "USD", buckets: ["1", "0", "0", "0", "0"], noDueDate: "0", total: "1" }],
    });
  });
  const t = tr(locale);
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  if (locale === "en") await page.locator(".auth-lang button").click();
  await page.getByLabel(t("login.user")).fill("amal");
  await page.getByLabel(t("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: t("login.submit") }).click();
  await page.getByRole("button", { name: COMPANY[locale] }).click();
  await expect(page.getByTestId("company-name")).toBeVisible();
  return { config, requests };
}

const go = (page: Page, path: string) => page.evaluate((hash) => { location.hash = hash; }, path);
const noOverflow = (page: Page) => expect(page.evaluate(() => document.documentElement.scrollWidth)).resolves.toBe(page.viewportSize()!.width);
async function fullyInTable(cell: Locator) {
  return cell.evaluate((element) => {
    const cell = element.getBoundingClientRect();
    const port = element.closest(".table-wrap")!.getBoundingClientRect();
    return cell.left >= port.left - 1 && cell.right <= port.right + 1;
  });
}

async function reachTableEnd(table: Locator, lastCell: Locator) {
  const scroller = table.locator("..");
  const rail = scroller.locator("..").locator(".horizontal-scroll-rail");
  if (await scroller.evaluate((node) => node.scrollWidth > node.clientWidth)) {
    await expect(rail).toBeVisible();
    await rail.press("End");
    await expect(rail).toBeFocused();
    await expect.poll(() => scroller.evaluate((node) => Math.abs(node.scrollLeft))).toBeGreaterThan(0);
    await expect.poll(() => fullyInTable(lastCell)).toBe(true);
    return rail;
  }
  await expect.poll(() => fullyInTable(lastCell)).toBe(true);
}

const out = join(OUT, "cheques-receivables");
mkdirSync(out, { recursive: true });

for (const locale of LOCALES) for (const viewport of WORKSPACE_VIEWPORTS) {
  test(`cheques and receivables read flows · ${locale} · ${viewport.name}`, async ({ page }) => {
    await page.setViewportSize(viewport);
    const { config, requests } = await signedIn(page, locale);
    const t = tr(locale);
    const capture = async (label: string) => {
      await noOverflow(page);
      await page.screenshot({ path: join(out, `${locale}-${viewport.name}-${label}.png`), animations: "disabled", caret: "hide" });
    };
    await go(page, "#/accounting/cheques");
    const registers = page.getByTestId("cheques-register");
    await expect(registers).toContainText("CH-0001");
    const branch = page.getByRole("tabpanel", { name: t("cr.register") }).getByLabel(t("cr.branch"));
    await expect(branch.getByRole("option")).toHaveCount(2);
    await expect(branch).not.toContainText("OTHER");
    await capture("register");
    const registerRow = registers.locator("tbody tr").first();
    const registerRail = await reachTableEnd(registers, registerRow.locator("td").nth(8));
    if (registerRail) {
      await capture("register-end");
      await registerRail.press("Home");
    }
    await page.getByTestId("cheques-register-pager-next").press("Enter");
    await expect(registers).toContainText("CH-PAGE-50");
    await expect(page.getByTestId("cheques-register-pager-page-2")).toBeFocused();
    expect(requests.filter(({ path }) => path === "/cheques").at(-1)?.query.get("offset")).toBe("50");

    const opener = registers.getByRole("button", { name: /CH-PAGE-50/ });
    await opener.press("Enter");
    const detail = page.getByRole(viewport.width === 960 ? "dialog" : "complementary", { name: t("cr.detail") });
    await expect(detail.getByRole("button", { name: t("cr.close") })).toBeFocused();
    await expect(detail.getByText("First transition")).toBeVisible();
    const [first, second] = await detail.locator("dl > div").evaluateAll((facts) =>
      facts.slice(0, 2).map((fact) => fact.getBoundingClientRect().top));
    expect(first).toBe(second);
    expect(await detail.locator(".read-detail-total .amount").evaluate((amount) => {
      const range = document.createRange();
      range.selectNodeContents(amount);
      return range.getClientRects().length;
    }), "the exact cheque amount stays on one line").toBe(1);
    await expect(detail.locator("tbody tr").first()).toContainText("First transition");
    const history = detail.getByRole("table");
    const time = history.locator("tbody tr").first().locator("td").first();
    expect(await time.evaluate((cell) => getComputedStyle(cell).whiteSpace)).toBe("nowrap");
    await capture("detail");
    const actor = history.locator("tbody tr").first().getByText("demo-actor", { exact: true });
    const historyRail = await reachTableEnd(history, actor);
    if (historyRail) await capture("detail-end");
    await page.keyboard.press("Escape");
    await expect(detail).toHaveCount(0);
    await expect(opener).toBeFocused();

    config.missing = true;
    await opener.press("Enter");
    await expect(detail.getByText(t("cr.error.cheque_not_found"))).toBeVisible();
    await detail.getByRole("button", { name: t("cr.close") }).press("Enter");
    await page.getByRole("tab", { name: t("cr.due_soon") }).click();
    const due = page.getByTestId("cheques-due_soon");
    await expect(due).toContainText("DUE-03");
    await expect(due).toContainText(t("cr.due_today"));
    expect(requests.filter(({ path }) => path === "/cheques/due-soon").at(-1)?.query.has("partyId")).toBe(false);
    await capture("due-soon");
    await page.getByRole("tab", { name: t("cr.register") }).click();
    await expect(registers).toContainText("CH-PAGE-50");

    await go(page, "#/accounting/receivables");
    const items = page.getByTestId("receivables-open-items");
    await expect(items).toContainText("INV-0001");
    await expect(items.locator("tbody tr").first().locator("td").nth(7)).toContainText("123456");
    await capture("open-items");
    await page.getByTestId("receivables-open-items-pager-next").press("Enter");
    await expect.poll(() => requests.filter(({ path }) => path === "/receivables/open-items").at(-1)?.query.get("offset")).toBe("50");
    await page.getByRole("tabpanel", { name: t("cr.open_items") }).getByLabel(t("cr.kind")).selectOption("payable");
    await page.getByRole("button", { name: t("cr.apply"), exact: true }).click();
    await expect.poll(() => requests.filter(({ path }) => path === "/receivables/open-items").at(-1)?.query.get("kind")).toBe("payable");
    expect(requests.filter(({ path }) => path === "/receivables/open-items").at(-1)?.query.get("offset")).toBe("0");

    await page.getByRole("tab", { name: t("cr.ageing") }).click();
    const ageing = page.getByTestId("receivables-ageing");
    await expect(ageing.locator("tfoot tr")).toHaveCount(2);
    await expect(ageing.locator("tfoot")).toContainText("USD");
    await expect(ageing.getByRole("columnheader", { name: t("cr.no_due_date") })).toBeVisible();
    expect(requests.filter(({ path }) => path === "/receivables/ageing").at(-1)?.query.has("offset")).toBe(false);
    await expect(page.getByRole("button", { name: t("cr.reset"), exact: true })).toBeVisible();
    const picker = page.getByRole("tabpanel", { name: t("cr.ageing") }).locator(".search-picker");
    await expect(picker.locator("input")).toBeVisible();
    await expect(picker.locator("select")).toBeVisible();
    await capture("ageing");
    const total = ageing.getByRole("columnheader", { name: t("cr.total"), exact: true });
    const ageingRail = await reachTableEnd(ageing, total);
    await expect.poll(() => fullyInTable(ageing.locator("tbody tr").first().locator("td").last())).toBe(true);
    if (ageingRail) {
      await capture("ageing-end");
      await ageingRail.press("Home");
      await expect.poll(() => ageing.evaluate((table) => table.parentElement!.scrollLeft)).toBe(0);
    }

    const a11y = await new AxeBuilder({ page }).include("#content").withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
    expect(a11y.violations).toEqual([]);

    config.invalidBuckets = true;
    await page.getByLabel(t("cr.buckets"), { exact: true }).fill("30,15");
    await page.getByRole("button", { name: t("cr.run"), exact: true }).click();
    await expect(page.getByLabel(t("cr.buckets"), { exact: true })).toHaveAttribute("aria-invalid", "true");
    await expect(page.getByLabel(t("cr.buckets"), { exact: true })).toHaveValue("30,15");
    config.forbidden = true;
    await page.getByRole("button", { name: t("cr.run"), exact: true }).click();
    await expect(page.getByText(t("cr.error.forbidden"))).toBeVisible();
    await expect(ageing).toHaveCount(0);
    expect(requests.every(({ method }) => method === "GET")).toBe(true);
  });
}

test("read-only report tabs remember the selection and a linked cheque opens on Register", async ({ page }) => {
  await signedIn(page, "en");
  const t = tr("en");
  await go(page, "#/accounting/cheques");
  await page.getByRole("tab", { name: t("cr.due_soon") }).click();
  await go(page, "#/accounting/receivables");
  await page.getByRole("tab", { name: t("cr.ageing") }).click();
  await go(page, "#/accounting/cheques");
  await expect(page.getByRole("tab", { name: t("cr.due_soon") })).toHaveAttribute("aria-selected", "true");
  await go(page, `#/accounting/cheques/${chequeId}`);
  await expect(page.getByRole("tab", { name: t("cr.register") })).toHaveAttribute("aria-selected", "true");
  await expect(page.getByText("First transition", { exact: true })).toBeVisible();
  await go(page, "#/accounting/receivables");
  await expect(page.getByRole("tab", { name: t("cr.ageing") })).toHaveAttribute("aria-selected", "true");
});

test("ungranted cheque and receivables routes and navigation remain unavailable", async ({ page }) => {
  const { requests } = await signedIn(page, "en", false);
  await page.getByTestId("go-menu-button").click();
  await expect(page.getByRole("menuitem", { name: tr("en")("nav.cheques") })).toHaveCount(0);
  await expect(page.getByRole("menuitem", { name: tr("en")("nav.receivables") })).toHaveCount(0);
  for (const path of ["cheques", "receivables"]) {
    await go(page, `#/accounting/${path}`);
    await expect(page.getByTestId("forbidden")).toBeVisible();
  }
  expect(requests).toEqual([]);
});
