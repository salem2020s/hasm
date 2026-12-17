import { ApiError, type CashAccount, type CashTransfer } from "@hasm/api-client";
import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { listboxOptions, offeredOptions, pickOption } from "./comboTestKit";
import { catalog } from "./messages";
import { ALL_PERMISSIONS, renderApp, signedIn } from "./test-utils";
import { expectFollowsZone, expectKeepsTyped, expectLoadedKept, slowSettings, withLateClock } from "./lateZone.testkit";

/**
 * The cash transfer screen (Phase 3.14 slice S4a, shared by Web and Desktop) over the merged S3a backend: list, create and edit a draft, detail with history, submit, cancel with a reason. Only draft, submitted and cancelled
 * exist (D-214). The server decides the same-branch and same-currency rule, the branch permission for both accounts and every other rule; the screen fails closed without the codes and shows each refusal translated.
 */
const A = (k: string) => catalog.ar[k]!;
const E = (k: string) => catalog.en[k]!;
const ALL = ["company.cashtransfers.view", "company.cashtransfers.create", "company.cashtransfers.update", "company.cashtransfers.submit", "company.cashtransfers.cancel", "company.cashaccounts.view"];

const BR1 = { id: "b1", code: "MAIN", nameAr: "الفرع الرئيسي", nameEn: "Main Branch", isActive: true };
const BR2 = { id: "b2", code: "NORTH", nameAr: "فرع الشمال", nameEn: "North", isActive: true };
const GL = { id: "g1", code: "1101", nameAr: "الصندوق", nameEn: "Cash" };
const acc = (id: string, code: string, branchId: string, over: Partial<CashAccount> = {}): CashAccount => ({
  id, kind: "cashbox", code, nameAr: `حساب ${code}`, nameEn: `Account ${code}`, branchId, accountId: "g1", account: GL, currency: "JOD", bankName: null, bankBranchName: null, accountNumberMasked: null,
  hasAccountNumber: false, isActive: true, revision: 1, createdAtUtc: "2026-01-01T00:00:00Z", updatedAtUtc: "2026-01-01T00:00:00Z", ...over,
});
const ACCOUNTS = [acc("ca1", "BOX1", "b1"), acc("ca2", "BOX2", "b1"), acc("ca3", "NBOX", "b2"), acc("ca4", "OLD", "b1", { isActive: false })];

const ID = "99999999-2222-3333-4444-555555555555";
const transfer = (over: Partial<CashTransfer> = {}): CashTransfer => ({
  id: ID, fromAccountId: "ca1", toAccountId: "ca2", branchId: "b1", currency: "JOD", transferDate: "2026-03-05", amount: 75.5, reference: "TR-1", note: null, status: "draft", submittedBy: null, updatedBy: "u1", revision: 2, createdBy: "u1",
  createdAtUtc: "2026-03-05T08:00:00Z", updatedAtUtc: "2026-03-05T09:00:00Z", replayed: false,
  events: [{ kind: 1, fromStatus: null, toStatus: "draft", revision: 1, actorUserId: "aaaaaaaa-0000-0000-0000-000000000000", reason: null, atUtc: "2026-03-05T08:00:00Z" }],
  ...over,
});

const go = async (hash = "#/accounting/cash-transfers") => {
  await screen.findByTestId("company-name");
  window.location.hash = hash;
  fireEvent(window, new HashChangeEvent("hashchange"));
};

function setup(list: CashTransfer[] = [transfer()], extra: Record<string, unknown> = {}, permissions: string[] = [...ALL_PERMISSIONS, ...ALL]) {
  const client = signedIn({
    listCashTransfers: vi.fn().mockResolvedValue({ transfers: list, total: list.length }),
    getCashTransfer: vi.fn().mockResolvedValue(transfer({ revision: 5, reference: "SERVER" })),
    listCashAccounts: vi.fn().mockResolvedValue({ accounts: ACCOUNTS, branches: [BR1, BR2], can: { create: [], update: [], activate: [], revealNumber: [] } }),
    createCashTransfer: vi.fn().mockImplementation(async () => transfer({ id: "new-1", revision: 1, events: [] })),
    updateCashTransfer: vi.fn().mockImplementation(async () => transfer({ revision: 3 })),
    submitCashTransfer: vi.fn().mockImplementation(async () => transfer({ status: "submitted", revision: 3 })),
    cancelCashTransfer: vi.fn().mockImplementation(async () => transfer({ status: "cancelled", revision: 3 })),
    ...extra,
  }, permissions);
  renderApp(client);
  return client;
}

const apiErr = (status: number, code: string, details: ConstructorParameters<typeof ApiError>[2] = {}) => new ApiError(status, code, details);
const form = () => within(screen.getByRole("form", { name: A("cashx.form_section") }));
const open = async () => { await userEvent.click(within(await screen.findByTestId(`cx-${ID}`)).getByRole("button")); await screen.findByRole("form", { name: A("cashx.form_section") }); };
const newTransfer = async () => { await userEvent.click(await screen.findByRole("button", { name: A("cashx.new") })); await screen.findByRole("form", { name: A("cashx.form_section") }); };
const label = (k: string) => new RegExp(`^${A(k)}`);

let setItem: ReturnType<typeof vi.spyOn>;
beforeEach(() => { localStorage.clear(); sessionStorage.clear(); window.location.hash = ""; setItem = vi.spyOn(Storage.prototype, "setItem"); });
afterEach(() => { setItem.mockRestore(); });

describe("cash transfers screen: permission gating (fails closed)", () => {
  it("without any cash transfer code the screen is not offered and the API is never called", async () => {
    const client = setup([], {}, ALL_PERMISSIONS);
    await go();
    await waitFor(() => expect(screen.queryByRole("heading", { name: A("cashx.title"), level: 1 })).toBeNull());
    expect(client.listCashTransfers).not.toHaveBeenCalled();
    expect(screen.queryByText(A("nav.cash_transfers"))).toBeNull();
  });

  it("view only: no new button and the row opens read-only without save, submit or cancel", async () => {
    setup([transfer()], {}, [...ALL_PERMISSIONS, "company.cashtransfers.view", "company.cashaccounts.view"]);
    await go();
    await screen.findByTestId(`cx-${ID}`);
    expect(screen.queryByRole("button", { name: A("cashx.new") })).toBeNull();
    await open();
    expect(screen.getByTestId("form-read-only")).toBeInTheDocument();
    for (const k of ["cashd.save", "cashd.submit", "cashd.cancel_doc"]) expect(screen.queryByRole("button", { name: A(k) })).toBeNull();
  });

  it("without the account view permission nothing can be started", async () => {
    setup([], { listCashAccounts: vi.fn().mockRejectedValue(apiErr(403, "forbidden")) });
    await go();
    expect(await screen.findByTestId("lookup-denied")).toBeInTheDocument();
    expect(await screen.findByRole("button", { name: A("cashx.new") })).toBeDisabled();
  });
});

describe("cash transfers screen: list and create", () => {
  it("lists transfers with both accounts, amount and status and filters on the server", async () => {
    const client = setup([transfer(), transfer({ id: "t2", status: "cancelled", reference: null })]);
    await go();
    const row = await screen.findByTestId(`cx-${ID}`);
    expect(within(row).getByText(/BOX1/)).toBeInTheDocument();
    expect(within(row).getByText(/BOX2/)).toBeInTheDocument();
    expect(row).toHaveTextContent("75.500 JOD"); // JOD: 3 minor units from the ISO table (no configured currency in this mock)
    expect(within(screen.getByTestId("cx-t2")).getByText(A("cashd.status.cancelled"))).toBeInTheDocument();
    await userEvent.selectOptions(screen.getByLabelText(A("cashd.filter_status")), "draft");
    await waitFor(() => expect(client.listCashTransfers).toHaveBeenLastCalledWith(expect.objectContaining({ status: "draft" })));
  });

  it("offers the target only from the branch of the source, never the source itself or an inactive account, and creates with the accepted body", async () => {
    const client = setup([]);
    await go();
    await newTransfer();
    await pickOption(form().getByLabelText(label("cashx.from")), /^BOX1/);
    const to = form().getByLabelText(label("cashx.to"));
    const offered = await offeredOptions(to);
    expect(offered.some((o) => /^BOX2/.test(o))).toBe(true);
    expect(offered.some((o) => /^BOX1/.test(o))).toBe(false);    // never the source itself
    expect(offered.some((o) => /^NBOX/.test(o))).toBe(false);    // another branch
    expect(offered.some((o) => /^OLD/.test(o))).toBe(false);     // inactive
    await pickOption(to, /^BOX2/);
    fireEvent.change(form().getByLabelText(label("cashx.date")), { target: { value: "2026-04-01" } });
    await userEvent.type(form().getByLabelText(label("cashx.amount")), "١٢٫٥");
    const reference = form().getByLabelText(A("cashx.reference"));
    await userEvent.type(reference, "T-1");
    await userEvent.click(form().getByRole("button", { name: A("cashd.save") }));
    await waitFor(() => expect(client.createCashTransfer).toHaveBeenCalledTimes(1));
    const body = (client.createCashTransfer as ReturnType<typeof vi.fn>).mock.calls[0]![0];
    expect(body).toMatchObject({ fromAccountId: "ca1", toAccountId: "ca2", transferDate: "2026-04-01", amount: 12.5, reference: "T-1", note: null });
    expect(typeof body.idempotencyKey).toBe("string");
    for (const k of ["branchId", "currency", "status", "number"]) expect(body).not.toHaveProperty(k);
    expect(await screen.findByTestId("saved")).toHaveTextContent(A("cashx.created"));
    expect(await screen.findByRole("button", { name: A("cashd.submit") })).toBeEnabled();
    expect(form().getByLabelText(A("cashx.reference"))).toBe(reference);
    await newTransfer();
    expect(form().getByLabelText(A("cashx.reference"))).not.toBe(reference);
    expect(form().getByLabelText(A("cashx.reference"))).toHaveValue("");
  });

  it("validates before calling the API: both accounts, a positive amount within the currency decimals", async () => {
    const client = setup([]);
    await go();
    await newTransfer();
    await userEvent.click(form().getByRole("button", { name: A("cashd.save") }));
    expect(await form().findByText(A("cashx.from_required"))).toBeInTheDocument();
    expect(form().getByText(A("cashx.to_required"))).toBeInTheDocument();
    expect(form().getByText(A("cashx.amount_invalid"))).toBeInTheDocument();
    await pickOption(form().getByLabelText(label("cashx.from")), /^BOX1/);
    await pickOption(form().getByLabelText(label("cashx.to")), /^BOX2/);
    await userEvent.type(form().getByLabelText(label("cashx.amount")), "1.234");
    await userEvent.click(form().getByRole("button", { name: A("cashd.save") }));
    expect(form().getByText(A("cashx.amount_invalid"))).toBeInTheDocument();
    expect(client.createCashTransfer).not.toHaveBeenCalled();
  });

  it("a failed save keeps the input; the same payload replays one key and a changed payload gets a new one; server field refusals are translated", async () => {
    const create = vi.fn()
      .mockRejectedValueOnce(apiErr(500, "boom"))
      .mockRejectedValueOnce(apiErr(400, "validation_failed", { fields: [{ field: "toAccountId", code: "branch_mismatch" }] }))
      .mockResolvedValue(transfer({ id: "n", revision: 1 }));
    setup([], { createCashTransfer: create });
    await go();
    await newTransfer();
    await pickOption(form().getByLabelText(label("cashx.from")), /^BOX1/);
    await pickOption(form().getByLabelText(label("cashx.to")), /^BOX2/);
    await userEvent.type(form().getByLabelText(label("cashx.amount")), "10");
    await userEvent.click(form().getByRole("button", { name: A("cashd.save") }));
    expect(await screen.findByTestId("form-error")).toHaveTextContent(A("error.generic"));
    expect(form().getByLabelText(label("cashx.amount"))).toHaveValue("10");
    await userEvent.click(form().getByRole("button", { name: A("cashd.save") }));
    expect(await form().findByText(A("field.cashd.branch_mismatch"))).toBeInTheDocument();
    expect(create.mock.calls[1]![0].idempotencyKey).toBe(create.mock.calls[0]![0].idempotencyKey);
    await userEvent.type(form().getByLabelText(label("cashx.amount")), "5");
    await userEvent.click(form().getByRole("button", { name: A("cashd.save") }));
    await waitFor(() => expect(create).toHaveBeenCalledTimes(3));
    expect(create.mock.calls[2]![0].idempotencyKey).not.toBe(create.mock.calls[0]![0].idempotencyKey);
  });

  it("a replayed creation says so", async () => {
    setup([], { createCashTransfer: vi.fn().mockResolvedValue(transfer({ replayed: true })) });
    await go();
    await newTransfer();
    await pickOption(form().getByLabelText(label("cashx.from")), /^BOX1/);
    await pickOption(form().getByLabelText(label("cashx.to")), /^BOX2/);
    await userEvent.type(form().getByLabelText(label("cashx.amount")), "10");
    await userEvent.click(form().getByRole("button", { name: A("cashd.save") }));
    expect(await screen.findByTestId("saved")).toHaveTextContent(A("cashx.replayed"));
  });
});

describe("cash transfers screen: edit, submit, cancel", () => {
  it("edits a draft with the revision as If-Match; the accounts are fixed and no idempotency key is sent", async () => {
    const client = setup();
    await go();
    await open();
    expect(form().getByLabelText(label("cashx.from"))).toHaveAttribute("readonly");
    expect(form().getByLabelText(label("cashx.to"))).toHaveAttribute("readonly");
    const amount = form().getByLabelText(label("cashx.amount"));
    expect(amount).toHaveValue("75.5");
    await userEvent.clear(amount);
    await userEvent.type(amount, "80");
    await userEvent.click(form().getByRole("button", { name: A("cashd.save") }));
    await waitFor(() => expect(client.updateCashTransfer).toHaveBeenCalledTimes(1));
    const [id, body, revision] = (client.updateCashTransfer as ReturnType<typeof vi.fn>).mock.calls[0]!;
    expect(id).toBe(ID);
    expect(revision).toBe(2);
    expect(body).toMatchObject({ fromAccountId: "ca1", toAccountId: "ca2", amount: 80 });
    expect(body).not.toHaveProperty("idempotencyKey");
  });

  it("submit is disabled with unsaved edits, then submits with the revision and the transfer becomes read-only with only cancel left", async () => {
    const client = setup();
    await go();
    await open();
    await userEvent.type(form().getByLabelText(A("cashx.note")), "x");
    expect(form().getByRole("button", { name: A("cashd.submit") })).toBeDisabled();
    await userEvent.click(form().getByRole("button", { name: A("cashd.save") }));
    await waitFor(() => expect(client.updateCashTransfer).toHaveBeenCalled());
    const submit = await waitFor(() => { const b = form().getByRole("button", { name: A("cashd.submit") }); expect(b).toBeEnabled(); return b; });
    await userEvent.click(submit);
    await waitFor(() => expect(client.submitCashTransfer).toHaveBeenCalledWith(ID, 3));
    expect(await screen.findByTestId("form-submitted")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: A("cashd.save") })).toBeNull();
    expect(form().getByRole("button", { name: A("cashd.cancel_doc") })).toBeInTheDocument();
    expect(document.getElementById("content")!.textContent).not.toMatch(/اعتماد\s*التحويل|رفض|سحب|approve|reject|withdraw/i);
  });

  it("cancelling needs a reason and sends it with the revision", async () => {
    const client = setup([transfer({ status: "submitted", revision: 3 })]);
    await go();
    await open();
    await userEvent.click(form().getByRole("button", { name: A("cashd.cancel_doc") }));
    const dialog = await screen.findByRole("dialog");
    await userEvent.click(within(dialog).getByRole("button", { name: A("cashd.confirm_cancel") }));
    expect(within(dialog).getByText(A("cashd.reason_required"))).toBeInTheDocument();
    expect(client.cancelCashTransfer).not.toHaveBeenCalled();
    await userEvent.type(within(dialog).getByLabelText(new RegExp(A("cashd.reason"))), "مكرر");
    await userEvent.click(within(dialog).getByRole("button", { name: A("cashd.confirm_cancel") }));
    await waitFor(() => expect(client.cancelCashTransfer).toHaveBeenCalledWith(ID, "مكرر", 3));
    expect(await screen.findByTestId("form-cancelled")).toBeInTheDocument();
  });

  it("a stale revision (412) keeps the edits and reloads the latest on request", async () => {
    setup([transfer()], { updateCashTransfer: vi.fn().mockRejectedValue(apiErr(412, "revision_conflict", { currentRevision: 5 })) });
    await go();
    await open();
    await userEvent.clear(form().getByLabelText(A("cashx.reference")));
    await userEvent.type(form().getByLabelText(A("cashx.reference")), "MINE");
    await userEvent.click(form().getByRole("button", { name: A("cashd.save") }));
    expect(await screen.findByTestId("form-conflict")).toBeInTheDocument();
    expect(form().getByLabelText(A("cashx.reference"))).toHaveValue("MINE");
    await userEvent.click(within(screen.getByTestId("form-conflict")).getByRole("button", { name: A("form.reload_latest") }));
    await waitFor(() => expect(form().getByLabelText(A("cashx.reference"))).toHaveValue("SERVER"));
    const history = form().getByRole("tab", { name: new RegExp(A("nc.new_activity")) });
    await userEvent.click(history);
    expect(history).toHaveAccessibleName(A("cashd.history"));
  });

  it.each([
    [409, "cash_transfer_not_draft", "cashd.error.cash_transfer_not_draft"],
    [409, "cash_account_inactive", "cashd.error.cash_account_inactive"],
    [404, "cash_transfer_not_found", "cashd.error.cash_transfer_not_found"],
    [403, "forbidden", "error.forbidden"],
  ])("translates the refusal %s %s on submit", async (status, code, key) => {
    setup([transfer()], { submitCashTransfer: vi.fn().mockRejectedValue(apiErr(status, code)) });
    await go();
    await open();
    await userEvent.click(form().getByRole("button", { name: A("cashd.submit") }));
    expect(await screen.findByTestId("form-error")).toHaveTextContent(A(key));
    expect(document.body.textContent).not.toContain(code);
  });

  it("closing a form with unsaved edits asks first (shared unsaved guard)", async () => {
    setup();
    await go();
    await open();
    await userEvent.type(form().getByLabelText(A("cashx.note")), "x");
    await userEvent.click(form().getByRole("button", { name: A("cashd.close_form") }));
    expect(await screen.findByRole("dialog")).toBeInTheDocument();
  });
});

describe("cash transfers screen: languages and storage", () => {
  it.each([["ar", "rtl", A], ["en", "ltr", E]] as const)("renders in %s (%s) with translated labels", async (locale, dir, T) => {
    localStorage.setItem("hasm.locale", locale);
    setup();
    await go();
    expect(await screen.findByRole("heading", { name: T("cashx.title"), level: 1 })).toBeInTheDocument();
    expect(document.documentElement.dir).toBe(dir);
    await userEvent.click(within(await screen.findByTestId(`cx-${ID}`)).getByRole("button"));
    await screen.findByRole("form", { name: T("cashx.form_section") });
    expect(document.getElementById("content")!.textContent).not.toMatch(/\b(cashv|cashd|cashx)\.[a-z_.]+/);
  });

  it("never writes transfer data to web storage", async () => {
    setup();
    await go();
    await open();
    await userEvent.type(form().getByLabelText(A("cashx.note")), "سري");
    expect(setItem.mock.calls.map((c: unknown[]) => String(c[1])).join("|")).not.toMatch(/سري|TR-1/);
  });
});

describe("QA-08: the account pickers are the shared searchable Combobox", () => {
  it("the source and target pickers filter by typed code and the list filter by account has an All entry", async () => {
    const client = setup([]);
    await go();
    await newTransfer();
    const from = form().getByLabelText(label("cashx.from"));
    expect(from).toHaveAttribute("role", "combobox");
    expect(from).toHaveAttribute("aria-required", "true");
    expect(form().getByLabelText(label("cashx.to"))).toHaveAttribute("aria-required", "true");
    await userEvent.click(from);
    await userEvent.type(from, "NBOX");
    await waitFor(async () => expect(await listboxOptions()).toHaveLength(1));
    await userEvent.keyboard("{Enter}");
    expect((from as HTMLInputElement).value).toMatch(/^NBOX/);
    await userEvent.clear(from);
    await userEvent.type(from, "zzz-none");
    await userEvent.keyboard("{Escape}");
    expect((from as HTMLInputElement).value).toMatch(/^NBOX/);                      // free text is never an account
    const filter = await screen.findByLabelText(A("cashd.filter_account"));
    expect(filter).toHaveAttribute("role", "combobox");
    expect((filter as HTMLInputElement).value).toBe(A("cashd.filter_account_all"));
    await pickOption(filter, /BOX2/);
    await waitFor(() => expect(client.listCashTransfers).toHaveBeenLastCalledWith(expect.objectContaining({ cashAccountId: "ca2" })));
  });

  it("changing the source clears the target (the target list depends on the source's branch)", async () => {
    setup([]);
    await go();
    await newTransfer();
    await pickOption(form().getByLabelText(label("cashx.from")), /^BOX1/);
    await pickOption(form().getByLabelText(label("cashx.to")), /^BOX2/);
    expect((form().getByLabelText(label("cashx.to")) as HTMLInputElement).value).toMatch(/^BOX2/);
    await pickOption(form().getByLabelText(label("cashx.from")), /^BOX2/);
    expect((form().getByLabelText(label("cashx.to")) as HTMLInputElement).value).toBe("");
  });
});

describe("Q-L41 (A7-M1, D-278): the new transfer date is the company business date", () => {
  const read = () => document.querySelector('input[name="transferDate"]') as HTMLInputElement;
  const type = (el: HTMLInputElement, v: string) => fireEvent.change(el, { target: { value: v } });
  it("follows the company zone while untouched (UTC date first, company date when the zone arrives late)", async () => {
    await withLateClock(async () => { const s = slowSettings(); setup([transfer()], { getSettings: s.fn }); await go(); await newTransfer(); await expectFollowsZone(read, s); });
  });
  it("never overwrites a date the user typed", async () => {
    await withLateClock(async () => { const s = slowSettings(); setup([transfer()], { getSettings: s.fn }); await go(); await newTransfer(); await expectKeepsTyped(read, type, s); });
  });
  it("never overwrites the date of a loaded transfer when the zone arrives", async () => {
    await withLateClock(async () => { const s = slowSettings(); setup([transfer()], { getSettings: s.fn }); await go(); await open(); await expectLoadedKept(read, transfer().transferDate, s); });
  });
});
