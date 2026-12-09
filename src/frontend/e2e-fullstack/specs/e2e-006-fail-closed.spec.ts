import { expect, test, signedInContext, toEnglish, go, E, API_HEADERS, apiUrl } from "../support";

/**
 * E2E-006 fail-closed financial operations. Everything is asserted for the seeded Company Administrator, an authenticated user who holds EVERY code of its preset role: the cash voucher,
 * cash transfer and commercial short-close codes are in NO preset role (D-214, D-254), so the real backend must refuse them with the exact statuses below. Nothing in this file grants,
 * assigns or changes a permission: it only reads how the system answers, so a safeguard can neither pass nor fail because the test touched the permissions.
 */
const ID = "11111111-1111-4111-8111-111111111111";
const ROOTS = ["cash-vouchers", "cash-transfers"];
const CLOSED_ACTIONS = ["approve", "reject", "post", "number", "journal", "reverse", "withdraw"];
// Phase 3.14 S2b (D-522): the cash voucher routes approve and reverse EXIST (inert behind the D-214 gate and in no preset role), so for the administrator they answer 403 like submit and cancel; the transfer routes do not exist yet.
const VOUCHER_ACTIONS_NOW_ROUTED = ["approve", "reverse"];

test("E2E-006a cash voucher and cash transfer routes refuse a Company Administrator (403 forbidden); the transfer approve/reverse and every reject/post/number/journal/withdraw route do not exist", async ({ context }) => {
  await signedInContext(context);
  const api = context.request;
  const call = async (method: string, path: string, extra: Record<string, string> = {}) => api.fetch(apiUrl(path), { method, headers: { ...API_HEADERS, ...extra }, data: method === "GET" || method === "DELETE" ? undefined : {} });
  const me = await (await api.get(apiUrl("/api/v1/access/me"))).json();
  const held = (me.grants as { permissions: string[] }[]).flatMap((g) => g.permissions);
  expect(held.length, "the administrator holds a real, non-empty permission set").toBeGreaterThan(50);
  expect(held.filter((p) => p.startsWith("company.cashvouchers.") || p.startsWith("company.cashtransfers.")), "no cash voucher or cash transfer code is held").toEqual([]);

  for (const root of ROOTS) {
    const base = `/api/v1/company/${root}`;
    for (const [method, path, extra] of [["GET", base, {}], ["GET", `${base}/${ID}`, {}], ["POST", base, {}], ["PUT", `${base}/${ID}`, { "if-match": '"1"' }],
      ["POST", `${base}/${ID}/submit`, { "if-match": '"1"' }], ["POST", `${base}/${ID}/cancel`, { "if-match": '"1"' }],
      ...(root === "cash-vouchers" ? VOUCHER_ACTIONS_NOW_ROUTED.map((action) => ["POST", `${base}/${ID}/${action}`, { "if-match": '"1"' }]) : [])] as [string, string, Record<string, string>][]) {
      const r = await call(method, path, extra);
      expect(r.status(), `${method} ${path}`).toBe(403);
      expect(await r.json(), `${method} ${path}`).toEqual({ error: "forbidden" });
    }
    for (const action of CLOSED_ACTIONS.filter((a) => root !== "cash-vouchers" || !VOUCHER_ACTIONS_NOW_ROUTED.includes(a))) {
      const r = await call("POST", `${base}/${ID}/${action}`);
      expect(r.status(), `POST ${base}/{id}/${action}: no such route`).toBe(404);
    }
    const del = await call("DELETE", `${base}/${ID}`);
    expect(del.status(), `DELETE ${base}/{id}: the route exists for other methods only`).toBe(405);
  }
});

test("E2E-006b the cash screens are absent from the menu of a Company Administrator and a direct visit is refused by the UI", async ({ page, context }) => {
  await signedInContext(context);
  await page.goto("/");
  await toEnglish(page);
  await page.getByRole("menuitem", { name: E("nav.accounting"), exact: true }).click();
  await expect(page.getByRole("menuitem", { name: E("nav.journal"), exact: true }), "control: an allowed accounting entry is listed").toBeVisible();
  await expect(page.getByRole("menuitem", { name: E("nav.cash_vouchers"), exact: true })).toHaveCount(0);
  await expect(page.getByRole("menuitem", { name: E("nav.cash_transfers"), exact: true })).toHaveCount(0);
  for (const hash of ["#/accounting/cash-vouchers", "#/accounting/cash-transfers"]) {
    await go(page, hash);
    await expect(page.getByText(E("error.forbidden")).first()).toBeVisible();
    await expect(page.getByRole("button", { name: /voucher|transfer/i })).toHaveCount(0);
  }
});

test("E2E-006c commercial short close is inert: no document type is registered, none is closable, and the close action is refused", async ({ page, context }) => {
  await signedInContext(context);
  await page.goto("/");
  await toEnglish(page);
  await go(page, "#/commercial/documents");
  await expect(page.getByText(E("commdoc.none_activated"))).toBeVisible();                       // the screen itself says that no type is activated
  const api = context.request;
  const types = await api.get(apiUrl("/api/v1/company/commercial-documents/types"));
  expect(types.status()).toBe(200);
  expect(await types.json()).toEqual({ types: ["purchase_order"], linkPairs: [], shortCloseTypes: [] });       // production registers only the purchase order (3.15 S2, D-287): no link pair, no short close; the screen offers it only to a purchasing holder
  const close = await api.post(apiUrl(`/api/v1/company/commercial-documents/${ID}/short-close`), { headers: { ...API_HEADERS, "if-match": '"1"' }, data: {} });
  expect(close.status()).toBe(403);                                                              // the administrator lacks company.commercialdocs.close (D-254)
  expect(await close.json()).toEqual({ error: "forbidden" });
  const created = await api.post(apiUrl("/api/v1/company/commercial-documents"), { headers: API_HEADERS, data: { docType: "sales_invoice" } });
  expect(created.status(), "no document can be created: validation stops an empty draft before any type is consulted").toBe(400);
  const list = await api.get(apiUrl("/api/v1/company/commercial-documents"));
  expect(list.status()).toBe(200);
  expect((await list.json()).total).toBe(0);
});

test("E2E-006d attachment retention: automatic deletion stays closed (basis not confirmed, no execute route, nothing eligible)", async ({ context }) => {
  await signedInContext(context);
  const api = context.request;
  const caps = await api.get(apiUrl("/api/v1/company/attachment-retention/capabilities"));
  expect(caps.status()).toBe(200);
  expect(await caps.json()).toEqual({ view: true, configure: true, hold: true, approve: false, execute: true, basisConfirmed: false });
  const preview = await api.get(apiUrl("/api/v1/company/attachment-retention/preview"));
  expect(preview.status()).toBe(200);
  expect(await preview.json()).toEqual({ total: 0, basisConfirmed: false, reasonCounts: {}, items: [] });
  for (const action of ["execute", "run", "delete", "purge"]) {
    const r = await api.post(apiUrl(`/api/v1/company/attachment-retention/${action}`), { headers: API_HEADERS, data: {} });
    expect(r.status(), `POST attachment-retention/${action}: no such route`).toBe(404);
  }
});
