import { ApiError, type CashAccount, type CashVoucher } from "@hasm/api-client";
import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { listboxOptions, offeredOptions, pickOption } from "./comboTestKit";
import { catalog } from "./messages";
import { ALL_PERMISSIONS, renderApp, signedIn } from "./test-utils";
import { BEFORE_MIDNIGHT, expectFollowsZone, expectKeepsTyped, expectLoadedKept, expectNoMidnightFlip, slowSettings, withLateClock } from "./lateZone.testkit";

/**
 * The cash voucher screen (Phase 3.14 slice S4a, shared by Web and Desktop) over the merged S2a backend: list, create and edit a draft, detail with history, submit, cancel with a reason. Only draft, submitted and cancelled
 * exist (D-214): no approve, reject, number, journal or withdraw control is ever offered. The server decides everything; these tests prove the screen fails closed without the codes, sends exactly what the API accepts
 * (If-Match revision, idempotency key, no branch or currency), keeps its input across tabs and failures, and shows every refusal translated, in Arabic RTL and English LTR.
 */
const A = (k: string, p: Record<string, string> = {}) => Object.entries(p).reduce((s, [a, b]) => s.replace(`{${a}}`, b), catalog.ar[k]!);
const E = (k: string) => catalog.en[k]!;
const VIEW = ["company.cashvouchers.view"];
const ALL = ["company.cashvouchers.view", "company.cashvouchers.create", "company.cashvouchers.update", "company.cashvouchers.submit", "company.cashvouchers.cancel", "company.cashaccounts.view", "company.accounts.view"];

const BR1 = { id: "b1", code: "MAIN", nameAr: "الفرع الرئيسي", nameEn: "Main Branch", isActive: true };
const BR2 = { id: "b2", code: "NORTH", nameAr: "فرع الشمال", nameEn: "North", isActive: true };
const GL = { id: "g1", code: "1101", nameAr: "الصندوق", nameEn: "Cash" };
const box = (over: Partial<CashAccount> = {}): CashAccount => ({
  id: "ca1", kind: "cashbox", code: "BOX1", nameAr: "الصندوق الرئيسي", nameEn: "Main cash", branchId: "b1", accountId: "g1", account: GL, currency: "JOD", bankName: null, bankBranchName: null, accountNumberMasked: null,
  hasAccountNumber: false, isActive: true, revision: 1, createdAtUtc: "2026-01-01T00:00:00Z", updatedAtUtc: "2026-01-01T00:00:00Z", ...over,
});
const north = box({ id: "ca2", code: "NBOX", nameAr: "صندوق الشمال", nameEn: "North cash", branchId: "b2" });
const chart = (id: string, code: string, nameAr: string, over: Record<string, unknown> = {}) => ({ id, code, nameAr, nameEn: nameAr, postable: true, isActive: true, ...over });
const COUNTERS = [chart("a1", "4101", "إيرادات"), chart("a2", "5101", "مصروفات"), chart("a3", "1000", "مجموعة", { postable: false })];

const voucher = (over: Partial<CashVoucher> = {}): CashVoucher => ({
  id: "11111111-2222-3333-4444-555555555555", kind: "receipt", cashAccountId: "ca1", branchId: "b1", currency: "JOD", voucherDate: "2026-03-05", partyId: null, reference: "REF-1", note: "ملاحظة", status: "draft", total: 150,
  submittedBy: null, updatedBy: "u1", revision: 2, createdBy: "u1", createdAtUtc: "2026-03-05T08:00:00Z", updatedAtUtc: "2026-03-05T09:00:00Z", replayed: false,
  lines: [{ lineNo: 1, accountId: "a1", amount: 100, description: "بند 1" }, { lineNo: 2, accountId: "a2", amount: 50, description: null }],
  events: [{ kind: 1, fromStatus: null, toStatus: "draft", revision: 1, actorUserId: "aaaaaaaa-0000-0000-0000-000000000000", reason: null, atUtc: "2026-03-05T08:00:00Z" }, { kind: 2, fromStatus: "draft", toStatus: "draft", revision: 2, actorUserId: "aaaaaaaa-0000-0000-0000-000000000000", reason: null, atUtc: "2026-03-05T09:00:00Z" }],
  ...over,
});

const go = async (hash = "#/accounting/cash-vouchers") => {
  await screen.findByTestId("company-name");
  window.location.hash = hash;
  fireEvent(window, new HashChangeEvent("hashchange"));
};

function setup(list: CashVoucher[] = [voucher()], extra: Record<string, unknown> = {}, permissions: string[] = [...ALL_PERMISSIONS, ...ALL], accounts: CashAccount[] = [box(), north]) {
  const client = signedIn({
    listCashVouchers: vi.fn().mockResolvedValue({ vouchers: list, total: list.length }),
    getCashVoucher: vi.fn().mockResolvedValue(voucher({ revision: 5, reference: "SERVER" })),
    listCashAccounts: vi.fn().mockResolvedValue({ accounts, branches: [BR1, BR2], can: { create: [], update: [], activate: [], revealNumber: [] } }),
    listAccounts: vi.fn().mockResolvedValue({ accounts: COUNTERS, settings: null, templates: [], usageChecksImplemented: false, can: {} }),
    listPartyRoles: vi.fn().mockResolvedValue({ items: [{ id: "r1", partyId: "p1", partyCode: "C001", partyName: "عميل أول", role: 1, isActive: true }], total: 1 }),
    createCashVoucher: vi.fn().mockImplementation(async () => voucher({ id: "new-1", revision: 1, status: "draft", events: [] })),
    updateCashVoucher: vi.fn().mockImplementation(async () => voucher({ revision: 3 })),
    submitCashVoucher: vi.fn().mockImplementation(async () => voucher({ status: "submitted", revision: 3, submittedBy: "u1" })),
    cancelCashVoucher: vi.fn().mockImplementation(async () => voucher({ status: "cancelled", revision: 3 })),
    ...extra,
  }, permissions);
  renderApp(client);
  return client;
}

const apiErr = (status: number, code: string, details: ConstructorParameters<typeof ApiError>[2] = {}) => new ApiError(status, code, details);
const form = () => within(screen.getByRole("form", { name: A("cashv.form_section") }));
const open = async (id = "11111111-2222-3333-4444-555555555555") => { await userEvent.click(within(await screen.findByTestId(`cv-${id}`)).getByRole("button")); await screen.findByRole("form", { name: A("cashv.form_section") }); };
const lineLabel = (n: number, key: string) => `${A("cashv.line_n", { n: String(n) })} — ${A(key)}`;
const setDate = (value: string) => fireEvent.change(form().getByLabelText(new RegExp(A("cashv.date"))), { target: { value } });
const COUNTER_CODE: Record<string, string> = { a1: "4101", a2: "5101" };
const fillNewLine = async (n: number, account: string, amount: string) => {
  await pickOption(form().getByLabelText(lineLabel(n, "cashv.line_account")), new RegExp(`^${COUNTER_CODE[account] ?? account}`));
  const amountBox = form().getByLabelText(lineLabel(n, "cashv.line_amount"));
  await userEvent.clear(amountBox); await userEvent.type(amountBox, amount);
};
const newVoucher = async () => { await userEvent.click(await screen.findByRole("button", { name: A("cashv.new") })); await screen.findByRole("form", { name: A("cashv.form_section") }); };
const tabNamed = (name: string) => form().getByRole("tab", { name: new RegExp(`^${name}`) });
const openLines = () => userEvent.click(tabNamed(A("cashv.tab.lines")));

let setItem: ReturnType<typeof vi.spyOn>;
beforeEach(() => { localStorage.clear(); sessionStorage.clear(); window.location.hash = ""; setItem = vi.spyOn(Storage.prototype, "setItem"); });
afterEach(() => { setItem.mockRestore(); });

describe("cash vouchers screen: permission gating (fails closed)", () => {
  it("without any cash voucher code the screen is not offered and the API is never called", async () => {
    const client = setup([], {}, ALL_PERMISSIONS);
    await go();
    await waitFor(() => expect(screen.queryByRole("heading", { name: A("cashv.title"), level: 1 })).toBeNull());
    expect(client.listCashVouchers).not.toHaveBeenCalled();
    expect(screen.queryByText(A("nav.cash_vouchers"))).toBeNull();
  });

  it("holding the view code through a single branch offers the screen in the menu", async () => {
    const client = signedIn({ listCashVouchers: vi.fn().mockResolvedValue({ vouchers: [], total: 0 }), listCashAccounts: vi.fn().mockResolvedValue({ accounts: [box()], branches: [BR1], can: {} }) }, ALL_PERMISSIONS);
    (client as unknown as { accessMe: unknown }).accessMe = vi.fn().mockResolvedValue({ companyId: "c1", grants: [{ roleId: "r", scope: "branch", scopeId: "b1", permissions: VIEW }] });
    renderApp(client);
    await go();
    expect(await screen.findByRole("heading", { name: A("cashv.title"), level: 1 })).toBeInTheDocument();
  });

  it("view only: no new button, the row opens read-only without save, submit or cancel", async () => {
    setup([voucher()], {}, [...ALL_PERMISSIONS, ...VIEW, "company.cashaccounts.view"]);
    await go();
    await screen.findByTestId("cv-11111111-2222-3333-4444-555555555555");
    expect(screen.queryByRole("button", { name: A("cashv.new") })).toBeNull();
    await open();
    expect(screen.getByTestId("form-read-only")).toBeInTheDocument();
    for (const k of ["cashd.save", "cashd.submit", "cashd.cancel_doc"]) expect(screen.queryByRole("button", { name: A(k) })).toBeNull();
    expect(form().getByLabelText(new RegExp(A("cashv.date")))).toHaveAttribute("readonly");
  });

  it("create on another branch only: accounts of a branch the caller does not hold are not offered, and without any the new button is disabled", async () => {
    const client = signedIn({
      listCashVouchers: vi.fn().mockResolvedValue({ vouchers: [], total: 0 }),
      listCashAccounts: vi.fn().mockResolvedValue({ accounts: [box(), north], branches: [BR1, BR2], can: {} }),
      listAccounts: vi.fn().mockResolvedValue({ accounts: COUNTERS }),
    }, ALL_PERMISSIONS);
    (client as unknown as { accessMe: unknown }).accessMe = vi.fn().mockResolvedValue({ companyId: "c1", grants: [{ roleId: "r", scope: "company", scopeId: null, permissions: [...ALL_PERMISSIONS, "company.cashvouchers.view", "company.cashaccounts.view"] }, { roleId: "r2", scope: "branch", scopeId: "b2", permissions: ["company.cashvouchers.create"] }] });
    renderApp(client);
    await go();
    await newVoucher();
    const offered = await offeredOptions(form().getByLabelText(new RegExp(A("cashv.account_field"))));
    expect(offered.some((o) => /BOX1/.test(o))).toBe(false);
    expect(offered.some((o) => /NBOX/.test(o))).toBe(true);
  });

  it("without the account view permission the lookup is reported and no voucher can be started", async () => {
    setup([], { listCashAccounts: vi.fn().mockRejectedValue(apiErr(403, "forbidden")) });
    await go();
    expect(await screen.findByTestId("lookup-denied")).toBeInTheDocument();
    expect(await screen.findByRole("button", { name: A("cashv.new") })).toBeDisabled();
  });
});

describe("cash vouchers screen: list", () => {
  it("lists vouchers with kind, account, reference, total and status, and filters on the server", async () => {
    const client = setup([voucher(), voucher({ id: "v2", kind: "payment", status: "submitted", reference: "PAY-9", total: 20 })]);
    await go();
    expect(await screen.findByRole("heading", { name: A("cashv.title"), level: 1 })).toBeInTheDocument();
    const row = screen.getByTestId("cv-11111111-2222-3333-4444-555555555555");
    expect(within(row).getByText(A("cashv.kind.receipt"))).toBeInTheDocument();
    expect(within(row).getByText(/BOX1/)).toBeInTheDocument();
    expect(within(row).getByText("REF-1")).toBeInTheDocument();
    expect(row).toHaveTextContent("150.000 JOD"); // JOD: 3 minor units from the ISO table (no configured currency in this mock)
    expect(within(row).getByText(A("cashd.status.draft"))).toBeInTheDocument();
    expect(within(screen.getByTestId("cv-v2")).getByText(A("cashd.status.submitted"))).toBeInTheDocument();
    await userEvent.selectOptions(screen.getByLabelText(A("cashd.filter_status")), "submitted");
    await waitFor(() => expect(client.listCashVouchers).toHaveBeenLastCalledWith(expect.objectContaining({ status: "submitted" })));
    await userEvent.selectOptions(screen.getByLabelText(A("cashv.filter_kind")), "payment");
    await waitFor(() => expect(client.listCashVouchers).toHaveBeenLastCalledWith(expect.objectContaining({ status: "submitted", kind: "payment" })));
  });

  it("shows a translated error when the list cannot be loaded", async () => {
    setup([], { listCashVouchers: vi.fn().mockRejectedValue(apiErr(403, "forbidden")) });
    await go();
    expect(await screen.findByText(A("error.forbidden"))).toBeInTheDocument();
  });

  it("offers no approval, rejection, number, journal or withdrawal anywhere, whatever the state", async () => {
    setup([voucher(), voucher({ id: "v2", status: "submitted" }), voucher({ id: "v3", status: "cancelled" })]);
    await go();
    await screen.findByTestId("cv-v2");
    for (const id of ["11111111-2222-3333-4444-555555555555", "v2", "v3"]) {
      await open(id);
      const text = document.getElementById("content")!.textContent!;
      expect(text).not.toMatch(/اعتماد\s*السند|رفض|سحب|ترحيل السند|approve|reject|withdraw|journal entry no/i);
      const names = screen.getAllByRole("button").map((b) => b.textContent);
      for (const bad of ["approve", "reject", "withdraw", "اعتماد", "رفض", "سحب"]) expect(names.join("|")).not.toContain(bad);
    }
  });
});

describe("cash vouchers screen: exact displayed totals and currency precision (number policy)", () => {
  const sumTwo = async (accounts: CashAccount[], first: string, second: string) => {
    setup([], {}, undefined, accounts);
    await go();
    await newVoucher();
    await pickOption(form().getByLabelText(new RegExp(A("cashv.account_field"))), /^BOX1/);
    await openLines();
    await fillNewLine(1, "a1", first);
    await userEvent.click(form().getByRole("button", { name: A("cashv.add_line") }));
    await fillNewLine(2, "a2", second);
  };
  it("0.1 + 0.2 in JOD is exactly 0.300 (no float residue)", async () => {
    await sumTwo([box(), north], "0.1", "0.2");
    expect(screen.getByTestId("cv-total")).toHaveTextContent("0.300 JOD");
  });
  it("10.1 + 20.2 in USD is exactly 30.30", async () => {
    await sumTwo([box({ currency: "USD" }), north], "10.1", "20.2");
    expect(screen.getByTestId("cv-total")).toHaveTextContent("30.30 USD");
  });
  it("a configured currency precision (JOD configured with 2) wins over the ISO table in the list", async () => {
    const currencies = { currencies: [{ code: "JOD", nameEn: "Jordanian dinar", minorUnits: 2, isBase: true }], baseCurrency: "JOD", baseCurrencySelected: true };
    setup([voucher()], { getCurrencies: vi.fn().mockResolvedValue(currencies) });
    await go();
    expect(await screen.findByTestId("cv-11111111-2222-3333-4444-555555555555")).toHaveTextContent("150.00 JOD");
  });
});

describe("cash vouchers screen: create", () => {
  it("creates a draft with exactly the accepted body: kind, cash account, date, party, lines, an idempotency key and no branch or currency", async () => {
    const client = setup([]);
    await go();
    await newVoucher();
    await userEvent.selectOptions(form().getByLabelText(new RegExp(A("cashv.kind_field"))), "payment");
    await pickOption(form().getByLabelText(new RegExp(A("cashv.account_field"))), /^BOX1/);
    setDate("2026-04-01");
    await userEvent.type(form().getByLabelText(A("cashv.reference")), " R-77 ");
    await userEvent.type(form().getByLabelText(A("cashv.party")), "عميل");
    await userEvent.selectOptions(await screen.findByRole("combobox", { name: A("cashv.party_pick") }), "p1");
    await openLines();
    await fillNewLine(1, "a1", "٢٥٫٥");
    await userEvent.click(form().getByRole("button", { name: A("cashv.add_line") }));
    await fillNewLine(2, "a2", "4.5");
    expect(screen.getByTestId("cv-total")).toHaveTextContent("30.000 JOD");
    await userEvent.click(form().getByRole("button", { name: A("cashd.save") }));
    await waitFor(() => expect(client.createCashVoucher).toHaveBeenCalledTimes(1));
    const body = (client.createCashVoucher as ReturnType<typeof vi.fn>).mock.calls[0]![0];
    expect(body).toMatchObject({ kind: "payment", cashAccountId: "ca1", voucherDate: "2026-04-01", partyId: "p1", reference: "R-77", note: null, lines: [{ accountId: "a1", amount: 25.5, description: null }, { accountId: "a2", amount: 4.5, description: null }] });
    expect(typeof body.idempotencyKey).toBe("string");
    expect(body.idempotencyKey.length).toBeGreaterThan(8);
    for (const k of ["branchId", "currency", "status", "number", "createdBy"]) expect(body).not.toHaveProperty(k);
    expect(await screen.findByTestId("saved")).toHaveTextContent(A("cashv.created"));
    // the created voucher is now open as a draft that can be submitted
    expect(await screen.findByRole("button", { name: A("cashd.submit") })).toBeEnabled();
  });

  it("validates before calling the API: required account, a positive amount within the currency decimals, a counter account for every line", async () => {
    const client = setup([]);
    await go();
    await newVoucher();
    await userEvent.click(form().getByRole("button", { name: A("cashd.save") }));
    expect(await form().findByText(A("cashv.account_required"))).toBeInTheDocument();
    await pickOption(form().getByLabelText(new RegExp(A("cashv.account_field"))), /^BOX1/);
    await openLines();
    await userEvent.type(form().getByLabelText(lineLabel(1, "cashv.line_amount")), "1.234");
    await userEvent.click(form().getByRole("button", { name: A("cashd.save") }));
    expect(await form().findByText(A("cashv.line_account_required"))).toBeInTheDocument();
    expect(form().getByText(A("cashv.amount_invalid"))).toBeInTheDocument();
    expect(client.createCashVoucher).not.toHaveBeenCalled();
  });

  it("the counter-account list offers only active postable accounts", async () => {
    setup([]);
    await go();
    await newVoucher();
    await openLines();
    const offered = await offeredOptions(form().getByLabelText(lineLabel(1, "cashv.line_account")));
    expect(offered.some((o) => /4101/.test(o))).toBe(true);
    expect(offered.some((o) => /5101/.test(o))).toBe(true);
    expect(offered.some((o) => /1000/.test(o))).toBe(false);     // a group account is not offered
  });

  it("keeps what was typed when a tab is switched, and Save and the identity stay visible from every tab", async () => {
    setup([]);
    await go();
    await newVoucher();
    await pickOption(form().getByLabelText(new RegExp(A("cashv.account_field"))), /^BOX1/);
    await userEvent.type(form().getByLabelText(A("cashv.reference")), "KEEP-ME");
    await openLines();
    await fillNewLine(1, "a2", "9");
    expect(form().getByRole("button", { name: A("cashd.save") })).toBeVisible();
    expect((form().getByLabelText(new RegExp(A("cashv.account_field"))) as HTMLInputElement).value).toMatch(/^BOX1/);
    expect(form().getByLabelText(A("cashv.reference"))).toHaveValue("KEEP-ME");   // R4-7d: the header is on screen from the Lines tab, no tab change needed
    expect(form().getByLabelText(lineLabel(1, "cashv.line_amount"))).toHaveValue("9");
    expect(form().getByRole("button", { name: A("cashd.save") })).toBeVisible();
  });

  it("a failed save keeps the input and a retry of the SAME payload replays the same idempotency key; a changed payload gets a new key", async () => {
    const create = vi.fn().mockRejectedValueOnce(apiErr(500, "boom")).mockRejectedValueOnce(apiErr(500, "boom")).mockResolvedValue(voucher({ id: "n", revision: 1 }));
    setup([], { createCashVoucher: create });
    await go();
    await newVoucher();
    await pickOption(form().getByLabelText(new RegExp(A("cashv.account_field"))), /^BOX1/);
    await openLines();
    await fillNewLine(1, "a1", "10");
    await userEvent.click(form().getByRole("button", { name: A("cashd.save") }));
    expect(await screen.findByTestId("form-error")).toHaveTextContent(A("error.generic"));
    expect(form().getByLabelText(lineLabel(1, "cashv.line_amount"))).toHaveValue("10");
    await userEvent.click(form().getByRole("button", { name: A("cashd.save") }));
    await waitFor(() => expect(create).toHaveBeenCalledTimes(2));
    expect(create.mock.calls[1]![0].idempotencyKey).toBe(create.mock.calls[0]![0].idempotencyKey);
    await userEvent.type(form().getByLabelText(lineLabel(1, "cashv.line_amount")), "5");
    await userEvent.click(form().getByRole("button", { name: A("cashd.save") }));
    await waitFor(() => expect(create).toHaveBeenCalledTimes(3));
    expect(create.mock.calls[2]![0].idempotencyKey).not.toBe(create.mock.calls[0]![0].idempotencyKey);
    expect(create.mock.calls[2]![0].lines[0].amount).toBe(105);
  });

  it("shows server field refusals on the right tab, translated", async () => {
    const create = vi.fn().mockRejectedValue(apiErr(400, "validation_failed", { fields: [{ field: "lines[0].accountId", code: "counter_account_is_cash_account" }] }));
    setup([], { createCashVoucher: create });
    await go();
    await newVoucher();
    await pickOption(form().getByLabelText(new RegExp(A("cashv.account_field"))), /^BOX1/);
    await openLines();
    await fillNewLine(1, "a1", "10");
    await userEvent.click(form().getByRole("button", { name: A("cashd.save") }));
    expect(await form().findByText(A("field.cashd.counter_account_is_cash_account"))).toBeInTheDocument();
  });

  it("a replayed creation says so and creates nothing else", async () => {
    setup([], { createCashVoucher: vi.fn().mockResolvedValue(voucher({ id: "old", replayed: true })) });
    await go();
    await newVoucher();
    await pickOption(form().getByLabelText(new RegExp(A("cashv.account_field"))), /^BOX1/);
    await openLines();
    await fillNewLine(1, "a1", "10");
    await userEvent.click(form().getByRole("button", { name: A("cashd.save") }));
    expect(await screen.findByTestId("saved")).toHaveTextContent(A("cashv.replayed"));
  });
});

describe("cash vouchers screen: edit, submit, cancel", () => {
  it("edits a draft sending the revision as If-Match and no idempotency key, kind or account change", async () => {
    const client = setup();
    await go();
    await open();
    expect(form().getByLabelText(A("cashv.reference"))).toHaveValue("REF-1");
    await userEvent.clear(form().getByLabelText(A("cashv.reference")));
    await userEvent.type(form().getByLabelText(A("cashv.reference")), "REF-2");
    await userEvent.click(form().getByRole("button", { name: A("cashd.save") }));
    await waitFor(() => expect(client.updateCashVoucher).toHaveBeenCalledTimes(1));
    const [id, body, revision] = (client.updateCashVoucher as ReturnType<typeof vi.fn>).mock.calls[0]!;
    expect(id).toBe("11111111-2222-3333-4444-555555555555");
    expect(revision).toBe(2);
    expect(body).toMatchObject({ kind: "receipt", cashAccountId: "ca1", reference: "REF-2" });
    expect(body).not.toHaveProperty("idempotencyKey");
    expect(await screen.findByTestId("saved")).toHaveTextContent(A("cashv.updated"));
  });

  it("shows the history tab with the events and shows the account and status as the identity", async () => {
    setup();
    await go();
    await open();
    expect(screen.getByTestId("cv-status")).toHaveTextContent(A("cashd.status.draft"));
    const activityToggle = within(screen.getByTestId("nc-activity")).getByText(A("nc.activity"));
    expect(activityToggle).not.toBeVisible();
    await userEvent.click(tabNamed(A("cashd.tab.history")));
    expect(activityToggle).toBeVisible();
    const rows = within(screen.getByTestId("cashd-history")).getAllByRole("row");
    expect(rows.length).toBe(3);
    expect(within(rows[1]!).getByText(A("cashd.event.1"))).toBeInTheDocument();
  });

  it("submit is disabled while there are unsaved edits, then submits with the revision and becomes read-only", async () => {
    const client = setup();
    await go();
    await open();
    await userEvent.type(form().getByLabelText(A("cashv.note")), "x");
    expect(form().getByRole("button", { name: A("cashd.submit") })).toBeDisabled();
    expect(screen.getByTestId("save-first")).toBeInTheDocument();
    await userEvent.click(form().getByRole("button", { name: A("cashd.save") }));
    await waitFor(() => expect(client.updateCashVoucher).toHaveBeenCalled());
    const submit = await waitFor(() => { const b = form().getByRole("button", { name: A("cashd.submit") }); expect(b).toBeEnabled(); return b; });
    await userEvent.click(submit);
    await waitFor(() => expect(client.submitCashVoucher).toHaveBeenCalledWith("11111111-2222-3333-4444-555555555555", 3));
    expect(await screen.findByTestId("form-submitted")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: A("cashd.save") })).toBeNull();
    expect(screen.queryByRole("button", { name: A("cashd.submit") })).toBeNull();
    expect(form().getByRole("button", { name: A("cashd.cancel_doc") })).toBeInTheDocument();    // a submitted voucher can only be cancelled
  });

  it("cancelling needs a reason, sends it with the revision and makes the voucher final", async () => {
    const client = setup([voucher({ status: "submitted", revision: 3 })]);
    await go();
    await open();
    await userEvent.click(form().getByRole("button", { name: A("cashd.cancel_doc") }));
    const dialog = await screen.findByRole("dialog");
    await userEvent.click(within(dialog).getByRole("button", { name: A("cashd.confirm_cancel") }));
    expect(within(dialog).getByText(A("cashd.reason_required"))).toBeInTheDocument();
    expect(client.cancelCashVoucher).not.toHaveBeenCalled();
    await userEvent.type(within(dialog).getByLabelText(new RegExp(A("cashd.reason"))), "  خطأ في الإدخال ");
    await userEvent.click(within(dialog).getByRole("button", { name: A("cashd.confirm_cancel") }));
    await waitFor(() => expect(client.cancelCashVoucher).toHaveBeenCalledWith("11111111-2222-3333-4444-555555555555", "خطأ في الإدخال", 3));
    expect(await screen.findByTestId("form-cancelled")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: A("cashd.cancel_doc") })).toBeNull();
    expect(screen.queryByRole("button", { name: A("cashd.save") })).toBeNull();
  });

  it("a stale revision (412) keeps the user's edits, offers a reload and reloads the latest on request", async () => {
    setup([voucher()], { updateCashVoucher: vi.fn().mockRejectedValue(apiErr(412, "revision_conflict", { currentRevision: 5 })) });
    await go();
    await open();
    await userEvent.clear(form().getByLabelText(A("cashv.reference")));
    await userEvent.type(form().getByLabelText(A("cashv.reference")), "MINE");
    await userEvent.click(form().getByRole("button", { name: A("cashd.save") }));
    expect(await screen.findByTestId("form-conflict")).toHaveTextContent(A("cashd.error.revision_conflict"));
    expect(form().getByLabelText(A("cashv.reference"))).toHaveValue("MINE");
    await userEvent.click(within(screen.getByTestId("form-conflict")).getByRole("button", { name: A("form.reload_latest") }));
    await waitFor(() => expect(form().getByLabelText(A("cashv.reference"))).toHaveValue("SERVER"));
    expect(screen.queryByTestId("form-conflict")).toBeNull();
  });

  it.each([
    [409, "cash_voucher_not_draft", "cashd.error.cash_voucher_not_draft"],
    [409, "branch_inactive", "cashd.error.branch_inactive"],
    [404, "cash_voucher_not_found", "cashd.error.cash_voucher_not_found"],
    [428, "precondition_required", "cashd.error.precondition_required"],
    [403, "forbidden", "error.forbidden"],
  ])("translates the refusal %s %s on submit", async (status, code, key) => {
    setup([voucher()], { submitCashVoucher: vi.fn().mockRejectedValue(apiErr(status, code)) });
    await go();
    await open();
    await userEvent.click(form().getByRole("button", { name: A("cashd.submit") }));
    expect(await screen.findByTestId("form-error")).toHaveTextContent(A(key));
    expect(document.body.textContent).not.toContain(code);
  });

  it("an unsaved draft is protected: leaving the form through Close asks before discarding (shared unsaved guard)", async () => {
    setup();
    await go();
    await open();
    await userEvent.type(form().getByLabelText(A("cashv.note")), "x");
    await userEvent.click(form().getByRole("button", { name: A("cashd.close_form") }));
    expect(await screen.findByRole("dialog")).toBeInTheDocument();
  });
});

describe("cash vouchers screen: languages, direction and no web storage", () => {
  it.each([["ar", "rtl", A], ["en", "ltr", E]] as const)("renders in %s (%s) with translated labels and numerals", async (locale, dir, T) => {
    localStorage.setItem("hasm.locale", locale);
    setup();
    await go();
    expect(await screen.findByRole("heading", { name: T("cashv.title"), level: 1 })).toBeInTheDocument();
    expect(document.documentElement.dir).toBe(dir);
    await userEvent.click(within(await screen.findByTestId("cv-11111111-2222-3333-4444-555555555555")).getByRole("button"));
    await screen.findByRole("form", { name: T("cashv.form_section") });
    expect(screen.getByRole("tab", { name: new RegExp(`^${T("cashv.tab.lines")}`) })).toBeInTheDocument();
    expect(document.getElementById("content")!.textContent).not.toMatch(/\b(cashv|cashd|cashx)\.[a-z_.]+/);
  });

  it("keyboard: the tabs are reachable and operable with the arrow keys", async () => {
    setup();
    await go();
    await open();
    const lines = tabNamed(A("cashv.tab.lines"));
    lines.focus();
    await userEvent.keyboard("{ArrowLeft}");   // RTL: left moves to the next tab
    expect(form().getByRole("tab", { selected: true })).toHaveTextContent(A("cashd.tab.history"));
  });

  it("never writes voucher data to web storage", async () => {
    setup();
    await go();
    await open();
    await userEvent.type(form().getByLabelText(A("cashv.note")), "سري");
    expect(setItem.mock.calls.map((c: unknown[]) => String(c[1])).join("|")).not.toMatch(/سري|REF-1/);
  });
});

describe("cash voucher record header (R4-7d)", () => {
  const tabs = () => form().getAllByRole("tab");
  const actions = () => screen.getByTestId("cv-actions");

  it("a saved voucher has the tabs Lines (default) and History, no Details tab; the header is on screen from every tab, Save/Cancel stay in the sticky row, and tab switches keep input and send nothing", async () => {
    const update = vi.fn();
    setup([voucher()], { updateCashVoucher: update });
    await go();
    await open();
    expect(tabs().map((x) => x.textContent)).toEqual([A("cashv.tab.lines"), A("cashd.tab.history")]);
    expect(tabNamed(A("cashv.tab.lines"))).toHaveAttribute("aria-selected", "true");
    const header = screen.getByTestId("cv-header");
    expect(screen.getByTestId("cv-tabs").contains(header)).toBe(false);
    expect(screen.getByTestId("cv-tabs").contains(actions())).toBe(false);
    expect(actions()).toHaveClass("jrn-actions");
    await userEvent.clear(form().getByLabelText(A("cashv.reference")));
    await userEvent.type(form().getByLabelText(A("cashv.reference")), "KEEP");
    for (const name of [A("cashd.tab.history"), A("cashv.tab.lines")]) {
      await userEvent.click(tabNamed(name));
      for (const id of ["cv-kind", "cv-account", "cv-date", "cv-reference"]) expect(document.getElementById(id), `${id} on ${name}`).toBeVisible();
      expect(screen.getByTestId("cv-status")).toBeVisible();
      expect(screen.getByTestId("cv-total")).toHaveTextContent("150.000");   // the total stays visible from every tab
      expect(within(actions()).getByRole("button", { name: A("cashd.save") })).toBeVisible();
      expect(within(actions()).getByRole("button", { name: A("cashd.close_form") })).toBeVisible();
      expect(form().getByLabelText(A("cashv.reference"))).toHaveValue("KEEP");
    }
    expect(update).not.toHaveBeenCalled();   // switching tabs never saves
  });

  it("a new voucher keeps its header, lines and Save in one screen (Lines only: no History before a first save)", async () => {
    setup([]);
    await go();
    await newVoucher();
    expect(tabs().map((x) => x.textContent)).toEqual([A("cashv.tab.lines")]);
    for (const id of ["cv-kind", "cv-account", "cv-date", "cv-party", "cv-reference"]) expect(screen.getByTestId("cv-header").contains(document.getElementById(id))).toBe(true);
    expect(within(actions()).getByRole("button", { name: A("cashd.save") })).toBeVisible();
  });

  it("field roles: kind S, cash account M, date S, party M, reference S in one sized field row; the note is Fluid inside its disclosure", async () => {
    setup([voucher()]);
    await go();
    await open();
    const wrap = (id: string) => document.getElementById(id)!.closest("[data-field-size]") as HTMLElement;
    const row = wrap("cv-kind").parentElement!;
    expect(row).toHaveClass("field-row");
    for (const [id, role] of Object.entries({ "cv-kind": "s", "cv-account": "m", "cv-date": "s", "cv-reference": "s" })) { expect(wrap(id), id).toHaveAttribute("data-field-size", role); expect(wrap(id).parentElement, id).toBe(row); }
    expect(wrap("cv-note")).toHaveAttribute("data-field-size", "fluid");
  });

  it("a header error: the summary link focuses the header control with NO tab change, the header is forced open, Save sends nothing, and the Lines tab is not marked for a header-only error", async () => {
    const create = vi.fn();
    setup([], { createCashVoucher: create });
    await go();
    await newVoucher();
    await userEvent.click(screen.getByTestId("record-head-toggle"));
    expect(document.getElementById("cv-account")).not.toBeVisible();
    await pickOption(form().getByLabelText(lineLabel(1, "cashv.line_account")), /^4101/);   // a valid line, so the only errors are the header's
    await userEvent.type(form().getByLabelText(lineLabel(1, "cashv.line_amount")), "5");
    await userEvent.click(within(actions()).getByRole("button", { name: A("cashd.save") }));
    const summary = await screen.findByTestId("error-summary");
    expect(document.getElementById("cv-account")).toBeVisible();
    expect(screen.getByTestId("record-head-toggle")).toBeDisabled();
    expect(tabNamed(A("cashv.tab.lines"))).not.toHaveTextContent(A("tabs.has_errors"));
    await userEvent.click(within(summary).getByRole("button", { name: new RegExp(`^${A("cashv.account_field")}`) }));
    expect(document.getElementById("cv-account")).toHaveFocus();
    expect(tabNamed(A("cashv.tab.lines"))).toHaveAttribute("aria-selected", "true");
    expect(create).not.toHaveBeenCalled();
  });

  it("a line error marks the Lines tab and reveals it from History; a server error on the Note opens the closed disclosure; the unsaved marker sits on Lines only for line edits", async () => {
    const update = vi.fn().mockRejectedValue(apiErr(400, "validation_failed", { fields: [{ field: "note", code: "required" }] }));
    setup([voucher({ note: null })], { updateCashVoucher: update });
    await go();
    await open();
    expect(screen.getByTestId("note-disclosure")).not.toHaveAttribute("open");
    await userEvent.click(tabNamed(A("cashd.tab.history")));
    await userEvent.click(within(actions()).getByRole("button", { name: A("cashd.save") }));
    await screen.findByTestId("error-summary");
    await waitFor(() => expect(screen.getByTestId("note-disclosure")).toHaveAttribute("open"));
    expect(tabNamed(A("cashv.tab.lines"))).not.toHaveTextContent(A("tabs.has_errors"));
    expect(tabNamed(A("cashd.tab.history"))).toHaveAttribute("aria-selected", "true");   // header-only errors never move the tab
    await userEvent.type(form().getByLabelText(A("cashv.note")), "x");   // a header edit: not a tab marker
    expect(tabNamed(A("cashv.tab.lines"))).not.toHaveTextContent(A("tabs.unsaved"));
    await userEvent.click(tabNamed(A("cashv.tab.lines")));
    await userEvent.clear(form().getByLabelText(lineLabel(1, "cashv.line_amount")));
    expect(tabNamed(A("cashv.tab.lines"))).toHaveTextContent(A("tabs.unsaved"));
    await userEvent.click(tabNamed(A("cashd.tab.history")));
    await userEvent.click(within(actions()).getByRole("button", { name: A("cashd.save") }));
    await waitFor(() => expect(tabNamed(A("cashv.tab.lines"))).toHaveAttribute("aria-selected", "true"));   // a line error reveals Lines
    expect(tabNamed(A("cashv.tab.lines"))).toHaveTextContent(A("tabs.has_errors"));
  });

  it("an existing note opens the disclosure, and the header collapses to a summary line without losing input while Save/Cancel stay", async () => {
    setup([voucher()]);
    await go();
    await open();
    expect(screen.getByTestId("note-disclosure")).toHaveAttribute("open");
    await userEvent.type(form().getByLabelText(A("cashv.reference")), "X");
    await userEvent.click(screen.getByTestId("record-head-toggle"));
    expect(screen.getByTestId("record-head-summary")).toHaveTextContent("2026-03-05");
    expect(form().getByLabelText(A("cashv.reference"))).not.toBeVisible();
    expect(within(actions()).getByRole("button", { name: A("cashd.save") })).toBeVisible();
    await userEvent.click(screen.getByTestId("record-head-toggle"));
    expect(form().getByLabelText(A("cashv.reference"))).toHaveValue("REF-1X");
  });

  it("English LTR: the same header, tabs and sticky row", async () => {
    localStorage.setItem("hasm.locale", "en");
    setup([voucher()]);
    await go();
    await userEvent.click(within(await screen.findByTestId("cv-11111111-2222-3333-4444-555555555555")).getByRole("button"));
    await screen.findByRole("form", { name: E("cashv.form_section") });
    expect(screen.getAllByRole("tab").map((x) => x.textContent)).toEqual([E("cashv.tab.lines"), E("cashd.tab.history")]);
    expect(screen.getByTestId("cv-header")).toHaveAttribute("aria-label", "Voucher details");
    expect(screen.getByTestId("cv-actions")).toHaveClass("jrn-actions");
  });
});

describe("QA-08: the account pickers are the shared searchable Combobox", () => {
  it("the cash-account picker filters by typed code or name and Enter chooses; free text is never committed", async () => {
    const client = setup([]);
    await go();
    await newVoucher();
    const field = form().getByLabelText(new RegExp(A("cashv.account_field")));
    expect(field).toHaveAttribute("role", "combobox");
    expect(field).toHaveAttribute("aria-required", "true");                           // a required field stays announced as required (PR 498 review M1)
    await userEvent.click(field);
    await userEvent.type(field, "NBOX");
    await waitFor(async () => expect(await listboxOptions()).toHaveLength(1));
    await userEvent.keyboard("{Enter}");
    expect((field as HTMLInputElement).value).toMatch(/^NBOX/);
    await userEvent.clear(field);
    await userEvent.type(field, "zzz-no-such");
    await userEvent.keyboard("{Escape}");
    expect((field as HTMLInputElement).value).toMatch(/^NBOX/);                     // the selection comes back; the typed text was never an account
    await openLines();
    await fillNewLine(1, "a1", "10");
    await userEvent.type(form().getByLabelText(A("cashv.reference")), "R");
    await userEvent.click(form().getByRole("button", { name: A("cashd.save") }));
    await waitFor(() => expect(client.createCashVoucher).toHaveBeenCalled());
    expect((client.createCashVoucher as ReturnType<typeof vi.fn>).mock.calls[0]![0]).toMatchObject({ cashAccountId: "ca2", lines: [expect.objectContaining({ accountId: "a1" })] });
  });

  it("the counter-account picker finds an account by its code or name in a line", async () => {
    setup([]);
    await go();
    await newVoucher();
    await openLines();
    const field = form().getByLabelText(lineLabel(1, "cashv.line_account"));
    await userEvent.click(field);
    await userEvent.type(field, "مصروفات");
    await waitFor(async () => expect(await listboxOptions()).toHaveLength(1));
    expect((await listboxOptions())[0]).toHaveTextContent(/5101/);
  });

  it("the list filter by account is a combobox with an All entry and narrows the request", async () => {
    const client = setup();
    await go();
    const filter = await screen.findByLabelText(A("cashd.filter_account"));
    expect(filter).toHaveAttribute("role", "combobox");
    expect((filter as HTMLInputElement).value).toBe(A("cashd.filter_account_all"));
    await pickOption(filter, /NBOX/);
    await waitFor(() => expect(client.listCashVouchers).toHaveBeenLastCalledWith(expect.objectContaining({ cashAccountId: "ca2" })));
  });
});

describe("Q-L41 (A7-M1, D-278): the new voucher date is the company business date", () => {
  const read = () => document.querySelector('input[name="voucherDate"]') as HTMLInputElement;
  const type = (el: HTMLInputElement, v: string) => fireEvent.change(el, { target: { value: v } });
  it("follows the company zone while untouched (UTC date first, company date when the zone arrives late)", async () => {
    await withLateClock(async () => { const s = slowSettings(); setup([voucher()], { getSettings: s.fn }); await go(); await newVoucher(); await expectFollowsZone(read, s); });
  });
  it("never overwrites a date the user typed", async () => {
    await withLateClock(async () => { const s = slowSettings(); setup([voucher()], { getSettings: s.fn }); await go(); await newVoucher(); await expectKeepsTyped(read, type, s); });
  });
  it("never overwrites the date of a loaded voucher when the zone arrives", async () => {
    await withLateClock(async () => { const s = slowSettings(); setup([voucher()], { getSettings: s.fn }); await go(); await open(); await expectLoadedKept(read, "2026-03-05", s); });
  });
  it("does not flip to the next day at company midnight and the untouched form stays clean", async () => {
    await withLateClock(async () => {
      const s = slowSettings(); setup([voucher()], { getSettings: s.fn }); await go(); await newVoucher();
      await expectNoMidnightFlip(read, s, () => { fireEvent.change(form().getByLabelText(A("cashv.note")), { target: { value: "n" } }); });
    }, BEFORE_MIDNIGHT);
  });
  it("moves the dirty baseline with the zone-driven default: Close on the untouched form does not ask, after a real edit it does", async () => {
    await withLateClock(async () => {
      const s = slowSettings(); setup([voucher()], { getSettings: s.fn }); await go(); await newVoucher();
      s.arrive(); await waitFor(() => expect(read().value).toBe("2026-12-18"));
      fireEvent.change(form().getByLabelText(A("cashv.note")), { target: { value: "x" } });
      await userEvent.click(form().getByRole("button", { name: A("cashd.close_form") }));
      expect(await screen.findByRole("dialog")).toBeInTheDocument();                       // a real edit is still dirty
    });
  });
  it("Close on the untouched zone-driven form asks nothing (the baseline moved with the date)", async () => {
    await withLateClock(async () => {
      const s = slowSettings(); setup([voucher()], { getSettings: s.fn }); await go(); await newVoucher();
      s.arrive(); await waitFor(() => expect(read().value).toBe("2026-12-18"));
      await userEvent.click(form().getByRole("button", { name: A("cashd.close_form") }));
      expect(screen.queryByRole("dialog")).toBeNull();
    });
  });
});
