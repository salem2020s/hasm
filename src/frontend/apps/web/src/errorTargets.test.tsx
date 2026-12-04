import type { CashAccount } from "@hasm/api-client";
import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { catalog } from "./messages";
import { ALL_PERMISSIONS, renderApp, signedIn } from "./test-utils";

/**
 * R4-3 on the converted editors: a validation error in an inactive tab is listed in the error summary; its link reveals the tab and focuses the invalid field; nothing is
 * saved by tab switches or link use; the draft survives. Cash vouchers (header + two tabs) and commercial documents (two tabs), Arabic RTL and English LTR.
 */
const L = (locale: "ar" | "en") => (k: string, p: Record<string, string> = {}) => Object.entries(p).reduce((s, [a, b]) => s.replace(`{${a}}`, b), catalog[locale][k]!);
const CASH = ["company.cashvouchers.view", "company.cashvouchers.create", "company.cashvouchers.update"];
const box: CashAccount = {
  id: "ca1", kind: "cashbox", code: "BOX1", nameAr: "الصندوق الرئيسي", nameEn: "Main cash", branchId: "b1", accountId: "g1", account: { id: "g1", code: "1101", nameAr: "الصندوق", nameEn: "Cash" }, currency: "JOD", bankName: null,
  bankBranchName: null, accountNumberMasked: null, hasAccountNumber: false, isActive: true, revision: 1, createdAtUtc: "2026-01-01T00:00:00Z", updatedAtUtc: "2026-01-01T00:00:00Z",
};
const go = async (hash: string) => { await screen.findByTestId("company-name"); window.location.hash = hash; fireEvent(window, new HashChangeEvent("hashchange")); };
beforeEach(() => { localStorage.clear(); sessionStorage.clear(); window.location.hash = ""; });

describe.each(["ar", "en"] as const)("cash voucher error links (%s)", (locale) => {
  const t = L(locale);
  it("reveals the Lines tab for a line error and the Details tab for the date, focuses the field, keeps the draft and writes nothing", async () => {
    localStorage.setItem("hasm.locale", locale);
    const create = vi.fn();
    const client = signedIn({
      listCashVouchers: vi.fn().mockResolvedValue({ vouchers: [], total: 0 }),
      listCashAccounts: vi.fn().mockResolvedValue({ accounts: [box], branches: [{ id: "b1", code: "MAIN", nameAr: "الفرع الرئيسي", nameEn: "Main", isActive: true }], can: { create: [], update: [], activate: [], revealNumber: [] } }),
      listAccounts: vi.fn().mockResolvedValue({ accounts: [], settings: null, templates: [], usageChecksImplemented: false, can: {} }),
      listPartyRoles: vi.fn().mockResolvedValue({ items: [], total: 0 }),
      createCashVoucher: create, updateCashVoucher: vi.fn(),
    }, [...ALL_PERMISSIONS, ...CASH]);
    renderApp(client);
    await go("#/accounting/cash-vouchers");
    await userEvent.click(await screen.findByRole("button", { name: t("cashv.new") }));
    const form = within(await screen.findByRole("form", { name: t("cashv.form_section") }));

    fireEvent.change(form.getByLabelText(new RegExp(t("cashv.date"))), { target: { value: "" } });
    await userEvent.type(form.getByLabelText(new RegExp(`^${t("cashv.reference")}`)), "REF-77");
    await userEvent.click(form.getByRole("button", { name: t("cashd.save") }));
    const summary = await screen.findByTestId("error-summary");
    expect(summary).toHaveFocus();   // a failed Save hands the focus to the summary once (the banner stays as it was)
    expect(create).not.toHaveBeenCalled();
    expect(within(summary).getAllByRole("button")).toHaveLength(4);   // account (header), date (Details), line account and amount (Lines)

    // the failed save revealed Details (it holds an error); open Lines by hand, then use the date link from there: Lines is the inactive tab at that moment
    await userEvent.click(form.getByRole("tab", { name: new RegExp(`^${t("cashv.tab.lines")}`) }));
    await userEvent.click(within(summary).getByRole("button", { name: new RegExp(t("cashv.date")) }));
    expect(form.getByRole("tab", { name: new RegExp(`^${t("cashv.tab.details")}`) })).toHaveAttribute("aria-selected", "true");
    expect(form.getByLabelText(new RegExp(t("cashv.date")))).toHaveFocus();
    expect(form.getByLabelText(new RegExp(t("cashv.date")))).toHaveAttribute("aria-invalid", "true");

    const amount = `${t("cashv.line_n", { n: "1" })} — ${t("cashv.line_amount")}`;
    await userEvent.click(within(summary).getByRole("button", { name: new RegExp(`^${t("form.error_summary.line", { n: "1" })} — ${t("cashv.line_amount")}`) }));   // the one line wording of every summary
    expect(form.getByRole("tab", { name: new RegExp(`^${t("cashv.tab.lines")}`) })).toHaveAttribute("aria-selected", "true");
    expect(form.getByLabelText(amount)).toHaveFocus();

    await userEvent.click(within(summary).getByRole("button", { name: new RegExp(t("cashv.account_field")) }));   // header control: no tab change
    expect(form.getByLabelText(new RegExp(t("cashv.account_field")))).toHaveFocus();
    expect(form.getByRole("tab", { name: new RegExp(`^${t("cashv.tab.lines")}`) })).toHaveAttribute("aria-selected", "true");

    await userEvent.click(form.getByRole("tab", { name: new RegExp(`^${t("cashv.tab.details")}`) }));
    expect(form.getByLabelText(new RegExp(`^${t("cashv.reference")}`))).toHaveValue("REF-77");   // the draft survived every reveal
    expect(create).not.toHaveBeenCalled();
    expect(client.updateCashVoucher).not.toHaveBeenCalled();
  });
});

describe("commercial document error links (Arabic)", () => {
  it("lists header and line errors, focuses a header field with no tab change and reveals Lines with the quantity focused; typed values stay and no save is made", async () => {
    const t = L("ar");
    const create = vi.fn();
    const client = signedIn({
      listCommercialDocumentTypes: vi.fn().mockResolvedValue(["commercial_test"]), listCommercialDocuments: vi.fn().mockResolvedValue({ documents: [], total: 0 }),
      listBranches: vi.fn().mockResolvedValue({ branches: [{ id: "b1", code: "BA", nameAr: "الفرع الأول", nameEn: "First", isActive: true, isMain: true, activationEpoch: 1, seeded: true }], limit: null, everCreated: null, can: { create: false, activate: false, designate: false, update: [] } }),
      listPartyRoles: vi.fn().mockResolvedValue({ items: [], total: 0 }), listInventoryItems: vi.fn().mockResolvedValue({ items: [], total: 0 }), createCommercialDocument: create,
    }, [...ALL_PERMISSIONS, "company.commercialdocs.view", "company.commercialdocs.create", "company.commercialdocs.update", "company.partyroles.view", "company.items.view", "company.branches.view"]);
    renderApp(client);
    await go("#/commercial/documents");
    await userEvent.click(await screen.findByRole("button", { name: t("commdoc.new") }));
    await screen.findByTestId("commercial-editor");
    await userEvent.type(screen.getByLabelText(new RegExp(`^${t("commdoc.note")}`)), "ملاحظة محفوظة في المسودة");
    await userEvent.click(screen.getByRole("button", { name: t("inv.save") }));
    const summary = await screen.findByTestId("error-summary");
    expect(create).not.toHaveBeenCalled();
    expect(screen.getByRole("tab", { name: new RegExp(`^${t("commdoc.tab.lines")}`) })).toHaveAttribute("aria-selected", "true");   // the header is above the tabs: only Lines can be revealed

    const qty = `${t("form.error_summary.line", { n: "1" })} — ${t("commdoc.quantity")}`;
    await userEvent.click(within(summary).getByRole("button", { name: new RegExp(qty) }));
    expect(screen.getByRole("tab", { name: new RegExp(`^${t("commdoc.tab.lines")}`) })).toHaveAttribute("aria-selected", "true");
    expect(screen.getByLabelText(t("commdoc.quantity"))).toHaveFocus();
    expect(screen.getByLabelText(t("commdoc.quantity"))).toHaveAttribute("aria-invalid", "true");

    await userEvent.click(within(summary).getByRole("button", { name: new RegExp(t("commdoc.branch")) }));
    expect(screen.getByLabelText(new RegExp(`^${t("commdoc.branch")}`))).toHaveFocus();
    expect(screen.getByLabelText(new RegExp(`^${t("commdoc.note")}`))).toHaveValue("ملاحظة محفوظة في المسودة");
    await waitFor(() => expect(create).not.toHaveBeenCalled());
  });
});
