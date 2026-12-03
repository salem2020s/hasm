import type { CashAccount, CashVoucher, CashTransfer, JournalHeader, LocalPartySummary, StockDocumentSummary } from "@hasm/api-client";
import { act, fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { header, journalClient, go as goJournal, mountApp } from "./fixtures/journalKit";
import { catalog } from "./messages";
import { ALL_PERMISSIONS, apiError, fakeClient, renderApp, signedIn } from "./test-utils";

/**
 * Latest-wins loading of the five paged lists (slice 8-pag review M1): the response of a superseded request (older page, older filter, older reload) is ignored for rows, total AND error state,
 * and a response arriving after the screen was left changes nothing. Each list is backed by a mock whose responses are released by hand, so a slow earlier request can finish AFTER a newer one.
 */
const A = (k: string) => catalog.ar[k]!;
beforeEach(() => { localStorage.clear(); window.location.hash = ""; });

interface Q { offset?: number; limit?: number; status?: string; search?: string }
interface Pending { q: Q; resolve(r?: { total?: number }): void; reject(e: unknown): void }
const TOTAL = 120;

/** A server whose calls wait for the test: `auto` answers at once; every other call is parked in `held` until released. */
function gate() {
  const held: Pending[] = [];
  let hold: (q: Q) => boolean = () => false;
  let omitTotal = false;
  const call = (build: (i: number, status: string) => unknown, key: string, extra: Record<string, unknown> = {}) => (q: Q) => {
    const answer = (total?: number) => {
      const t = total ?? (q.status || q.search ? 60 : TOTAL);
      const off = q.offset ?? 0;
      const rows = Array.from({ length: Math.max(0, Math.min(q.limit ?? 50, t - off)) }, (_, k) => build(off + k + 1, q.status ?? "draft"));
      return { [key]: rows, ...(omitTotal ? {} : { total: t }), offset: off, limit: q.limit ?? 50, ...extra };
    };
    if (!hold(q)) return Promise.resolve(answer());
    return new Promise((resolve, reject) => { held.push({ q, resolve: (r) => resolve(answer(r?.total)), reject }); });
  };
  return { held, call, withoutTotal: () => { omitTotal = true; }, holdIf: (f: (q: Q) => boolean) => { hold = f; }, release: (i: number) => act(async () => { held[i]!.resolve(); await Promise.resolve(); }) };
}

const stamp = "2026-03-05T08:00:00Z";
const GL = { id: "g1", code: "1101", nameAr: "الصندوق", nameEn: "Cash" };
const cashAcc = (id: string, code: string): CashAccount => ({ id, kind: "cashbox", code, nameAr: `حساب ${code}`, nameEn: code, branchId: "b1", accountId: "g1", account: GL, currency: "JOD", bankName: null, bankBranchName: null, accountNumberMasked: null, hasAccountNumber: false, isActive: true, revision: 1, createdAtUtc: stamp, updatedAtUtc: stamp });
const voucher = (i: number, status: string): CashVoucher => ({ id: `v${i}`, kind: "receipt", cashAccountId: "ca1", branchId: "b1", currency: "JOD", voucherDate: "2026-03-05", partyId: null, reference: `REF-${i}`, note: null, status: status as CashVoucher["status"], total: 10, submittedBy: null, updatedBy: "u1", revision: 1, createdBy: "u1", createdAtUtc: stamp, updatedAtUtc: stamp, replayed: false, lines: [], events: [] });
const transfer = (i: number, status: string): CashTransfer => ({ id: `t${i}`, fromAccountId: "ca1", toAccountId: "ca2", branchId: "b1", currency: "JOD", transferDate: "2026-03-05", amount: 5, reference: `TR-${i}`, note: null, status: status as CashTransfer["status"], submittedBy: null, updatedBy: "u1", revision: 1, createdBy: "u1", createdAtUtc: stamp, updatedAtUtc: stamp, replayed: false, events: [] });
const summaryRow = (i: number): StockDocumentSummary => ({ id: `d${i}`, docType: 1, status: 1, number: null, documentDate: "2026-03-10", branchId: "b", sourceWarehouseId: null, targetWarehouseId: "w1", reference: `REF-${i}`, lineCount: 1, revision: 1, createdAtUtc: stamp, updatedAtUtc: stamp });
const partyRow = (i: number): LocalPartySummary => ({ id: `p${i}`, code: `C-${i}`, displayName: `Sample ${i}`, isActive: true, linkState: 2, legalNameAr: null, legalNameEn: null, hasOpenRequest: false, revision: 1, updatedAtUtc: stamp });
const JCAN = { create: true, approve: false, post: false, reverse: false, rateOverride: false, postInSoftClosed: false };
const cashClient = (extra: Record<string, unknown>, code: string) => signedIn({
  listCashAccounts: vi.fn().mockResolvedValue({ accounts: [cashAcc("ca1", "BOX1"), cashAcc("ca2", "BOX2")], branches: [{ id: "b1", code: "MAIN", nameAr: "الرئيسي", nameEn: "Main", isActive: true }], can: { create: [], update: [], activate: [], revealNumber: [] } }),
  ...extra,
}, [...ALL_PERMISSIONS, `company.${code}.view`, `company.${code}.create`, "company.cashaccounts.view", "company.accounts.view"]);

interface Scr {
  name: string;
  mount(g: ReturnType<typeof gate>, extra?: Record<string, unknown>): ReturnType<typeof vi.fn>;
  nav(): Promise<void>;
  row(i: number): string;
  /** Changes what the list is filtered by, from the screen's own control. */
  filter(): Promise<void>;
}
const toHash = async (hash: string) => { await screen.findByTestId("company-name"); window.location.hash = hash; fireEvent(window, new HashChangeEvent("hashchange")); };

const SCREENS: Scr[] = [
  {
    name: "journal", row: (i) => `jrn-row-j${i}`,
    mount(g) {
      const list = vi.fn((q: Q) => g.call((i, s) => header({ id: `j${i}`, number: `JV-${i}`, status: s as JournalHeader["status"] }), "entries", { can: JCAN })(q));
      mountApp(journalClient({ listJournal: list }));
      return list;
    },
    nav: () => goJournal("#/accounting/journal"),
    async filter() { await userEvent.selectOptions(await screen.findByLabelText(new RegExp(`^${A("jrn.filter_status")}`)), "posted"); await userEvent.click(screen.getByRole("button", { name: A("jrn.apply_filters") })); },
  },
  {
    name: "cash vouchers", row: (i) => `cv-v${i}`,
    mount(g, extra = {}) { const list = vi.fn(g.call(voucher, "vouchers")); renderApp(cashClient({ listCashVouchers: list, ...extra }, "cashvouchers")); return list; },
    nav: () => toHash("#/accounting/cash-vouchers"),
    async filter() { await userEvent.selectOptions(await screen.findByLabelText(A("cashd.filter_status")), "submitted"); },
  },
  {
    name: "cash transfers", row: (i) => `cx-t${i}`,
    mount(g, extra = {}) { const list = vi.fn(g.call(transfer, "transfers")); renderApp(cashClient({ listCashTransfers: list, ...extra }, "cashtransfers")); return list; },
    nav: () => toHash("#/accounting/cash-transfers"),
    async filter() { await userEvent.selectOptions(await screen.findByLabelText(A("cashd.filter_status")), "submitted"); },
  },
  {
    name: "stock documents", row: (i) => `doc-d${i}`,
    mount(g) {
      const list = vi.fn(g.call((i) => summaryRow(i), "documents"));
      renderApp(signedIn({
        getStockDocumentCapabilities: vi.fn().mockResolvedValue({ view: ["w1"], create: ["w1"], update: ["w1"], submit: ["w1"], approve: ["w1"], cancel: ["w1"], post: ["w1"], reverse: ["w1"] }),
        listStockWarehouses: vi.fn().mockResolvedValue({ warehouses: [{ id: "w1", branchId: "b", code: "W1", nameAr: "المستودع الأول", nameEn: "First", isActive: true }] }),
        listStockDocuments: list,
      }, [...ALL_PERMISSIONS, "company.stockdocs.view", "company.stockdocs.create"]));
      return list;
    },
    nav: () => toHash("#/inventory/stock-documents"),
    async filter() { await userEvent.type(await screen.findByLabelText(new RegExp(`^${A("stock.search")}`)), "x"); },
  },
  {
    name: "parties", row: (i) => `pty-p${i}`,
    mount(g) {
      const list = vi.fn(g.call((i) => partyRow(i), "parties"));
      renderApp(fakeClient({
        status: vi.fn().mockResolvedValue({ authenticated: true, user: { id: "u1", login: "amal", displayName: "Amal", isIdentityAdministrator: false } }),
        getPartyCapabilities: vi.fn().mockResolvedValue({ view: true, create: true, update: true, submit: true, configure: true }),
        listParties: list,
      }, [...ALL_PERMISSIONS, "company.parties.view", "company.parties.create"]));
      return list;
    },
    nav: () => toHash("#/company/parties"),
    async filter() { await userEvent.type(await screen.findByLabelText(new RegExp(`^${A("pty.search")}`)), "x"); },
  },
];

const bar = () => screen.getByRole("navigation", { name: A("pg.label") });
const status = () => within(bar()).getByRole("status");
const lastHeld = (g: ReturnType<typeof gate>) => g.held[g.held.length - 1]!;

describe.each(SCREENS)("$name: latest request wins", (s) => {
  it("a slow earlier page response never replaces the page the user moved to (rows, range and progress agree)", async () => {
    const g = gate();
    const list = s.mount(g);
    await s.nav();
    await screen.findByTestId(s.row(1));
    g.holdIf((q) => q.offset === 50); // page 2 is slow
    await userEvent.click(within(bar()).getByRole("button", { name: A("pg.next") }));
    await waitFor(() => expect(g.held).toHaveLength(1));
    g.holdIf(() => false);
    await userEvent.click(within(bar()).getByRole("button", { name: A("pg.last") }));
    await screen.findByTestId(s.row(101));
    await waitFor(() => expect(status()).toHaveTextContent("101–120 من 120"));
    await g.release(0); // the stale page 2 answer arrives last
    expect(screen.queryByTestId(s.row(51))).toBeNull();
    expect(screen.getByTestId(s.row(101))).toBeInTheDocument();
    expect(status()).toHaveTextContent("101–120 من 120");
    expect(within(bar()).getByTestId("paging-progress")).toHaveTextContent("صفحة 3 من 3");
    expect(list).toHaveBeenCalled();
  });

  it("a slow response of the old filter never replaces the rows or the total of the new filter", async () => {
    const g = gate();
    s.mount(g);
    await s.nav();
    await screen.findByTestId(s.row(1));
    g.holdIf((q) => q.offset === 50); // page 2 of the UNFILTERED list is slow
    await userEvent.click(within(bar()).getByRole("button", { name: A("pg.next") }));
    await waitFor(() => expect(g.held).toHaveLength(1));
    g.holdIf(() => false);
    await s.filter(); // new filter: the server answers 60 rows at once
    await waitFor(() => expect(status()).toHaveTextContent("من 60"));
    await g.release(0);
    expect(status()).toHaveTextContent("من 60");
    expect(screen.queryByTestId(s.row(51))).toBeNull();
  });

  it("the failure of a superseded request is ignored too (no error state over the newer page)", async () => {
    const g = gate();
    s.mount(g);
    await s.nav();
    await screen.findByTestId(s.row(1));
    g.holdIf((q) => q.offset === 50);
    await userEvent.click(within(bar()).getByRole("button", { name: A("pg.next") }));
    await waitFor(() => expect(g.held).toHaveLength(1));
    g.holdIf(() => false);
    await userEvent.click(within(bar()).getByRole("button", { name: A("pg.last") }));
    await screen.findByTestId(s.row(101));
    await act(async () => { lastHeld(g).reject(apiError(403, "forbidden")); await Promise.resolve(); });
    expect(screen.queryByText(A("error.forbidden"))).toBeNull();
    expect(screen.getByTestId(s.row(101))).toBeInTheDocument();
  });

  it("a response (or a 401) arriving after the screen was left changes nothing", async () => {
    const g = gate();
    s.mount(g);
    await s.nav();
    await screen.findByTestId(s.row(1));
    g.holdIf((q) => q.offset === 50);
    await userEvent.click(within(bar()).getByRole("button", { name: A("pg.next") }));
    await waitFor(() => expect(g.held).toHaveLength(1));
    await toHash("#/"); // leave the list while the request is in flight
    await waitFor(() => expect(screen.queryByRole("navigation", { name: A("pg.label") })).toBeNull());
    await act(async () => { lastHeld(g).reject(apiError(401, "unauthenticated")); await Promise.resolve(); });
    expect(screen.getByTestId("company-name")).toBeInTheDocument(); // an ignored 401 did not end the session
  });
});

describe.each(SCREENS.slice(0, 3))("$name: a response without the server total", (s) => {
  it("is treated as invalid (error with Retry); a total is never estimated on the client", async () => {
    const g = gate();
    g.withoutTotal();
    s.mount(g);
    await s.nav();
    expect(await screen.findByText(A("error.generic"))).toBeInTheDocument();
    expect(screen.queryByRole("navigation", { name: A("pg.label") })).toBeNull();
    expect(screen.getAllByRole("button", { name: A("retry") }).length).toBeGreaterThan(0);
  });
});

const form = (name: string) => within(screen.getByRole("form", { name }));
const COUNTERS = [{ id: "a1", code: "4101", nameAr: "إيرادات", nameEn: "Revenue", postable: true, isActive: true }];
const lineLabel = (n: number, key: string) => `${A("cashv.line_n").replace("{n}", String(n))} — ${A(key)}`;

/** Creates a document through the real form (the same steps a person takes) so the screen's own "created" path reloads the list. */
const creators: Record<string, { extra: Record<string, unknown>; create(): Promise<void> }> = {
  "cash vouchers": {
    extra: {
      listAccounts: vi.fn().mockResolvedValue({ accounts: COUNTERS, settings: null, templates: [], usageChecksImplemented: false, can: {} }),
      createCashVoucher: vi.fn().mockImplementation(async () => ({ ...voucher(900, "draft"), events: [] })),
    },
    async create() {
      await userEvent.click(await screen.findByRole("button", { name: A("cashv.new") }));
      await screen.findByRole("form", { name: A("cashv.form_section") });
      const f = () => form(A("cashv.form_section"));
      await userEvent.selectOptions(f().getByLabelText(new RegExp(A("cashv.account_field"))), "ca1");
      fireEvent.change(f().getByLabelText(new RegExp(A("cashv.date"))), { target: { value: "2026-04-01" } });
      await userEvent.click(f().getByRole("tab", { name: new RegExp(`^${A("cashv.tab.lines")}`) }));
      await userEvent.selectOptions(f().getByLabelText(lineLabel(1, "cashv.line_account")), "a1");
      await userEvent.type(f().getByLabelText(lineLabel(1, "cashv.line_amount")), "5");
      await userEvent.click(f().getByRole("button", { name: A("cashd.save") }));
    },
  },
  "cash transfers": {
    extra: { createCashTransfer: vi.fn().mockImplementation(async () => ({ ...transfer(900, "draft"), events: [] })) },
    async create() {
      await userEvent.click(await screen.findByRole("button", { name: A("cashx.new") }));
      const f = () => form(A("cashx.form_section"));
      await screen.findByRole("form", { name: A("cashx.form_section") });
      await userEvent.selectOptions(f().getByLabelText(new RegExp(`^${A("cashx.from")}`)), "ca1");
      await userEvent.selectOptions(f().getByLabelText(new RegExp(`^${A("cashx.to")}`)), "ca2");
      fireEvent.change(f().getByLabelText(new RegExp(`^${A("cashx.date")}`)), { target: { value: "2026-04-01" } });
      await userEvent.type(f().getByLabelText(new RegExp(`^${A("cashx.amount")}`)), "5");
      await userEvent.click(f().getByRole("button", { name: A("cashd.save") }));
    },
  },
};

describe.each([["cash vouchers", SCREENS[1]!, "createCashVoucher"], ["cash transfers", SCREENS[2]!, "createCashTransfer"]] as const)("%s: reload after a create", (name, s, createFn) => {
  it("reloads the CURRENT page after a create (the notice says it was created) and a slow reload never replaces a newer page", async () => {
    const g = gate();
    const c = creators[name]!;
    s.mount(g, c.extra);
    await s.nav();
    await screen.findByTestId(s.row(1));
    await userEvent.click(within(bar()).getByRole("button", { name: A("pg.next") }));
    await screen.findByTestId(s.row(51));
    g.holdIf((q) => q.offset === 50); // the reload that follows the create is slow
    await c.create();
    await waitFor(() => expect(c.extra[createFn]).toHaveBeenCalledTimes(1));
    await waitFor(() => expect(g.held).toHaveLength(1));
    expect(g.held[0]!.q).toMatchObject({ offset: 50, limit: 50 }); // same page: the new row may be on page 1; the notice tells the user it was created
    expect(await screen.findByTestId("saved")).toBeInTheDocument();
    g.holdIf(() => false);
    await userEvent.click(within(bar()).getByRole("button", { name: A("pg.last") }));
    await screen.findByTestId(s.row(101));
    await g.release(0);
    expect(screen.queryByTestId(s.row(51))).toBeNull();
    expect(status()).toHaveTextContent("101–120 من 120");
  });
});

