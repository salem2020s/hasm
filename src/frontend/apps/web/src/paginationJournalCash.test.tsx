import type { CashAccount, CashTransfer, CashVoucher, JournalHeader } from "@hasm/api-client";
import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { journalClient, header, go as goJournal, mountApp } from "./fixtures/journalKit";
import { catalog } from "./messages";
import { ALL_PERMISSIONS, apiError, renderApp, signedIn } from "./test-utils";

/**
 * Pagination adoption slice 8-pag: the journal list, the cash voucher list and the cash transfer list use the shared Pagination with SERVER totals (D-367). The mocks below are a small server:
 * they slice by `offset`/`limit` and return `total`, so these tests prove what the screens ASK for and what they show, never a client-computed total.
 * A status filter narrows the server result to half of the rows (total n/2), so a filter change visibly changes the server total.
 */
const A = (k: string) => catalog.ar[k]!;
const E = (k: string) => catalog.en[k]!;
beforeEach(() => { localStorage.clear(); window.location.hash = ""; });

const GL = { id: "g1", code: "1101", nameAr: "الصندوق", nameEn: "Cash" };
const acc = (id: string, code: string): CashAccount => ({
  id, kind: "cashbox", code, nameAr: `حساب ${code}`, nameEn: `Account ${code}`, branchId: "b1", accountId: "g1", account: GL, currency: "JOD", bankName: null, bankBranchName: null, accountNumberMasked: null,
  hasAccountNumber: false, isActive: true, revision: 1, createdAtUtc: "2026-01-01T00:00:00Z", updatedAtUtc: "2026-01-01T00:00:00Z",
});
const BR1 = { id: "b1", code: "MAIN", nameAr: "الفرع الرئيسي", nameEn: "Main Branch", isActive: true };
const stamp = "2026-03-05T08:00:00Z";
const voucher = (i: number, status: CashVoucher["status"]): CashVoucher => ({
  id: `v${i}`, kind: "receipt", cashAccountId: "ca1", branchId: "b1", currency: "JOD", voucherDate: "2026-03-05", partyId: null, reference: `REF-${i}`, note: null, status, total: 10,
  submittedBy: null, updatedBy: "u1", revision: 1, createdBy: "u1", createdAtUtc: stamp, updatedAtUtc: stamp, replayed: false, lines: [], events: [],
});
const transfer = (i: number, status: CashTransfer["status"]): CashTransfer => ({
  id: `t${i}`, fromAccountId: "ca1", toAccountId: "ca2", branchId: "b1", currency: "JOD", transferDate: "2026-03-05", amount: 5, reference: `TR-${i}`, note: null, status, submittedBy: null, updatedBy: "u1",
  revision: 1, createdBy: "u1", createdAtUtc: stamp, updatedAtUtc: stamp, replayed: false, events: [],
});
const entry = (i: number, status: JournalHeader["status"]) => header({ id: `j${i}`, number: `JV-${i}`, status });

interface Q { offset?: number; limit?: number; status?: string }
interface Cfg { shrinkAtOffset?: { offset: number; total: number; shrunk?: boolean } }
/** One page per call with the exact total of the filter (and the optional total shrink beyond an offset). */
function page<T>(make: (i: number, status: string) => T, n: number, cfg: Cfg, q: Q) {
  const off = q.offset ?? 0;
  const limit = q.limit ?? 100;
  const status = q.status ?? "";
  // the rows are removed elsewhere once the user asks for the last page: from then on the server total is the smaller one
  if (cfg.shrinkAtOffset && off >= cfg.shrinkAtOffset.offset) cfg.shrinkAtOffset.shrunk = true;
  const total = cfg.shrinkAtOffset?.shrunk ? cfg.shrinkAtOffset.total : status ? Math.floor(n / 2) : n;
  const rows = Array.from({ length: Math.max(0, Math.min(limit, total - off)) }, (_, k) => make(off + k + 1, status || "draft"));
  return { rows, total, offset: off, limit };
}

interface Screen {
  name: string;
  hash: string;
  mount(n: number, cfg?: Cfg, fail?: () => unknown): { list: ReturnType<typeof vi.fn> };
  firstRow: string;
  maxLimit: number;
  filter(): Promise<void>;
  filterKept(): void;
  errorShown(): Promise<unknown>;
}

function cashClient(extra: Record<string, unknown>, code: string) {
  return signedIn({
    listCashAccounts: vi.fn().mockResolvedValue({ accounts: [acc("ca1", "BOX1"), acc("ca2", "BOX2")], branches: [BR1], can: { create: [], update: [], activate: [], revealNumber: [] } }),
    ...extra,
  }, [...ALL_PERMISSIONS, `company.${code}.view`, `company.${code}.create`, "company.cashaccounts.view"]);
}
const JOURNAL_CAN = { create: true, approve: false, post: false, reverse: false, rateOverride: false, postInSoftClosed: false };
const statusLabel = (k: string) => screen.findByLabelText(new RegExp(`^${A(k)}`));

const SCREENS: Screen[] = [
  {
    name: "journal", hash: "#/accounting/journal", firstRow: "jrn-row-j1", maxLimit: 500,
    mount(n, cfg = {}, fail) {
      const list = vi.fn(async (q: Q) => { const f = fail?.(); if (f) throw f; const r = page((i, s) => entry(i, s as JournalHeader["status"]), n, cfg, q); return { entries: r.rows, total: r.total, offset: r.offset, limit: r.limit, can: JOURNAL_CAN }; });
      mountApp(journalClient({ listJournal: list }));
      return { list };
    },
    async filter() { await userEvent.selectOptions(await statusLabel("jrn.filter_status"), "posted"); await userEvent.click(screen.getByRole("button", { name: A("jrn.apply_filters") })); },
    filterKept() { expect(screen.getByLabelText(new RegExp(`^${A("jrn.filter_status")}`))).toHaveValue("posted"); },
    errorShown: () => screen.findByTestId("jrn-load-error"),
  },
  {
    name: "cash vouchers", hash: "#/accounting/cash-vouchers", firstRow: "cv-v1", maxLimit: 200,
    mount(n, cfg = {}, fail) {
      const list = vi.fn(async (q: Q) => { const f = fail?.(); if (f) throw f; const r = page((i, s) => voucher(i, s as CashVoucher["status"]), n, cfg, q); return { vouchers: r.rows, total: r.total, offset: r.offset, limit: r.limit }; });
      renderApp(cashClient({ listCashVouchers: list }, "cashvouchers"));
      return { list };
    },
    async filter() { await userEvent.selectOptions(await screen.findByLabelText(A("cashd.filter_status")), "submitted"); },
    filterKept() { expect(screen.getByLabelText(A("cashd.filter_status"))).toHaveValue("submitted"); },
    errorShown: () => screen.findByText(A("error.forbidden")),
  },
  {
    name: "cash transfers", hash: "#/accounting/cash-transfers", firstRow: "cx-t1", maxLimit: 200,
    mount(n, cfg = {}, fail) {
      const list = vi.fn(async (q: Q) => { const f = fail?.(); if (f) throw f; const r = page((i, s) => transfer(i, s as CashTransfer["status"]), n, cfg, q); return { transfers: r.rows, total: r.total, offset: r.offset, limit: r.limit }; });
      renderApp(cashClient({ listCashTransfers: list }, "cashtransfers"));
      return { list };
    },
    async filter() { await userEvent.selectOptions(await screen.findByLabelText(A("cashd.filter_status")), "submitted"); },
    filterKept() { expect(screen.getByLabelText(A("cashd.filter_status"))).toHaveValue("submitted"); },
    errorShown: () => screen.findByText(A("error.forbidden")),
  },
];

const open = async (s: Screen, en = false) => {
  if (s.name === "journal") await goJournal(s.hash);
  else { await screen.findByTestId("company-name"); window.location.hash = s.hash; fireEvent(window, new HashChangeEvent("hashchange")); }
  const bar = await screen.findByRole("navigation", { name: A("pg.label") });
  if (en) { fireEvent.click(screen.getByRole("button", { name: "English" })); return screen.findByRole("navigation", { name: E("pg.label") }); }
  return bar;
};
const lastCall = (list: ReturnType<typeof vi.fn>) => list.mock.calls[list.mock.calls.length - 1]![0] as Q;

describe.each(SCREENS)("$name list pagination", (s) => {
  it("shows the server total in Arabic RTL, pages forward to the last page and asks the server for exactly that window", async () => {
    const { list } = s.mount(120);
    const bar = await open(s);
    expect(within(bar).getByRole("status")).toHaveTextContent("1–50 من 120");
    expect(within(bar).getByTestId("paging-progress")).toHaveTextContent("صفحة 1 من 3");
    expect(lastCall(list)).toMatchObject({ offset: 0, limit: 50 });
    await userEvent.click(within(bar).getByRole("button", { name: A("pg.next") }));
    await waitFor(() => expect(lastCall(list)).toMatchObject({ offset: 50, limit: 50 }));
    await userEvent.click(within(bar).getByRole("button", { name: A("pg.last") }));
    await waitFor(() => expect(lastCall(list)).toMatchObject({ offset: 100, limit: 50 }));
    await waitFor(() => expect(within(bar).getByRole("status")).toHaveTextContent("101–120 من 120"));
    expect(within(bar).getByRole("button", { name: A("pg.next") })).toBeDisabled();
    expect(within(bar).getByRole("button", { name: A("pg.last") })).toBeDisabled();
    await userEvent.click(within(bar).getByRole("button", { name: A("pg.first") }));
    await waitFor(() => expect(lastCall(list)).toMatchObject({ offset: 0 }));
    expect(document.documentElement.dir).toBe("rtl");
  });

  it("shows the same in English LTR", async () => {
    const { list } = s.mount(120);
    const bar = await open(s, true);
    expect(document.documentElement.dir).toBe("ltr");
    expect(within(bar).getByRole("status")).toHaveTextContent("1–50 of 120");
    expect(within(bar).getByTestId("paging-progress")).toHaveTextContent("Page 1 of 3");
    await userEvent.click(within(bar).getByRole("button", { name: E("pg.next") }));
    await waitFor(() => expect(lastCall(list)).toMatchObject({ offset: 50 }));
    await waitFor(() => expect(within(bar).getByRole("status")).toHaveTextContent("51–100 of 120"));
  });

  it("offers 25/50/100/200 (never above the endpoint maximum), applies a new size from page 1 and never sends more than the endpoint allows", async () => {
    const { list } = s.mount(300);
    const bar = await open(s);
    const size = within(bar).getByTestId("paging-size") as HTMLSelectElement;
    const sizes = Array.from(size.options).map((o) => Number(o.value));
    expect(sizes).toEqual([25, 50, 100, 200]);
    expect(Math.max(...sizes)).toBeLessThanOrEqual(s.maxLimit);
    await userEvent.click(within(bar).getByRole("button", { name: A("pg.next") }));
    await waitFor(() => expect(lastCall(list)).toMatchObject({ offset: 50 }));
    await userEvent.selectOptions(size, "200");
    await waitFor(() => expect(lastCall(list)).toMatchObject({ offset: 0, limit: 200 }));
    expect(list.mock.calls.every(([q]) => (q as { limit: number }).limit <= s.maxLimit)).toBe(true);
    await waitFor(() => expect(within(bar).getByRole("status")).toHaveTextContent("1–200 من 300"));
  });

  it("a filter change returns to page 1 (no request with the old offset and the new filter) and the filter survives paging", async () => {
    const { list } = s.mount(120);
    const bar = await open(s);
    await userEvent.click(within(bar).getByRole("button", { name: A("pg.next") }));
    await waitFor(() => expect(lastCall(list)).toMatchObject({ offset: 50 }));
    await s.filter();
    await waitFor(() => expect(within(bar).getByRole("status")).toHaveTextContent("1–50 من 60"));
    const filtered = list.mock.calls.map(([q]) => q as Q).filter((q) => q.status);
    expect(filtered.length).toBeGreaterThan(0);
    expect(filtered.every((q) => q.offset === 0)).toBe(true);
    await userEvent.click(within(bar).getByRole("button", { name: A("pg.next") }));
    await waitFor(() => expect(lastCall(list)).toMatchObject({ offset: 50 }));
    expect(lastCall(list).status).toBeTruthy();
    await waitFor(() => expect(within(bar).getByRole("status")).toHaveTextContent("51–60 من 60"));
    s.filterKept();
  });

  it("the shared toolbar's Clear returns to page 1 with no filter, is absent without one, and the paging size is kept (R4-5)", async () => {
    const { list } = s.mount(120);
    const bar = await open(s);
    expect(screen.queryByRole("button", { name: A("lt.clear_filters") })).toBeNull();
    await userEvent.selectOptions(within(bar).getByLabelText(A("pg.rows")), "25");
    await waitFor(() => expect(lastCall(list)).toMatchObject({ limit: 25, offset: 0 }));
    await s.filter();
    await userEvent.click(within(bar).getByRole("button", { name: A("pg.next") }));
    await waitFor(() => expect(lastCall(list)).toMatchObject({ offset: 25 }));
    await userEvent.click(screen.getByRole("button", { name: A("lt.clear_filters") }));
    await waitFor(() => expect(lastCall(list)).toMatchObject({ status: undefined, offset: 0, limit: 25 }));
    expect(screen.queryByRole("button", { name: A("lt.clear_filters") })).toBeNull();
  });

  it("moves to the last existing page when the server total shrinks below the current page", async () => {
    const { list } = s.mount(120, { shrinkAtOffset: { offset: 100, total: 60 } });
    const bar = await open(s);
    await userEvent.click(within(bar).getByRole("button", { name: A("pg.last") }));
    await waitFor(() => expect(lastCall(list)).toMatchObject({ offset: 50, limit: 50 }));
    await waitFor(() => expect(within(bar).getByRole("status")).toHaveTextContent("51–60 من 60"));
    expect(within(bar).getByTestId("paging-progress")).toHaveTextContent("صفحة 2 من 2");
  });

  it("shows the empty state with every paging control disabled when the server total is 0", async () => {
    s.mount(0);
    const bar = await open(s);
    expect(within(bar).getByRole("status")).toHaveTextContent(A("pg.none"));
    for (const name of ["pg.first", "pg.previous", "pg.next", "pg.last"]) expect(within(bar).getByRole("button", { name: A(name) })).toBeDisabled();
  });

  it("shows a translated error when a page cannot be loaded", async () => {
    let failing = false;
    const { list } = s.mount(120, {}, () => (failing ? apiError(403, "forbidden") : null));
    const bar = await open(s);
    expect(await screen.findByTestId(s.firstRow)).toBeInTheDocument();
    failing = true;
    await userEvent.click(within(bar).getByRole("button", { name: A("pg.next") }));
    await waitFor(() => expect(lastCall(list)).toMatchObject({ offset: 50 }));
    await s.errorShown();
  });
});

describe("journal list: input elsewhere and totals", () => {
  it("keeps typed but unapplied filter values while paging; they are not sent until applied", async () => {
    const s = SCREENS[0]!;
    const { list } = s.mount(120);
    const bar = await open(s);
    await userEvent.type(screen.getByLabelText(new RegExp(`^${A("jrn.filter_text")}`)), "rent");
    await userEvent.click(within(bar).getByRole("button", { name: A("pg.next") }));
    await waitFor(() => expect(lastCall(list)).toMatchObject({ offset: 50 }));
    expect(screen.getByLabelText(new RegExp(`^${A("jrn.filter_text")}`))).toHaveValue("rent");
    expect((lastCall(list) as { text?: string }).text).toBeUndefined();
  });
});

describe.each([[SCREENS[1]!, "cashv"], [SCREENS[2]!, "cashx"]] as const)("$0.name: unsaved editor input", (s, prefix) => {
  it("keeps what is typed in the open form while the list is paged", async () => {
    const { list } = s.mount(120);
    const bar = await open(s);
    await userEvent.click(await screen.findByRole("button", { name: A(`${prefix}.new`) }));
    const form = within(await screen.findByRole("form", { name: A(`${prefix}.form_section`) }));
    await userEvent.type(form.getByLabelText(A(`${prefix}.reference`)), "KEEP-ME");
    await userEvent.click(within(bar).getByRole("button", { name: A("pg.next") }));
    await waitFor(() => expect(lastCall(list)).toMatchObject({ offset: 50 }));
    expect(within(screen.getByRole("form", { name: A(`${prefix}.form_section`) })).getByLabelText(A(`${prefix}.reference`))).toHaveValue("KEEP-ME");
  });
});
