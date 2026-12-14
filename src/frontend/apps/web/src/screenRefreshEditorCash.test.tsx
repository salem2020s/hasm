import type { CashAccount } from "@hasm/api-client";
import { fireEvent, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { screenCapabilities } from "./commands";
import { catalog } from "./messages";
import { ALL_PERMISSIONS, renderApp, signedIn } from "./test-utils";

/** R5-3b (D-432; PR 517 F1, PR 518 F5): on the cash voucher and cash transfer screens "Refresh this list" is advertised on the list and withdrawn while the editor is open. */
beforeEach(() => { localStorage.clear(); window.location.hash = ""; localStorage.setItem("hasm.locale", "en"); });
const E = (k: string) => catalog.en[k]!;
const BR1 = { id: "b1", code: "MAIN", nameAr: "الفرع الرئيسي", nameEn: "Main Branch", isActive: true };
const GL = { id: "g1", code: "1101", nameAr: "الصندوق", nameEn: "Cash" };
const box = (id: string, code: string): CashAccount => ({
  id, kind: "cashbox", code, nameAr: code, nameEn: code, branchId: "b1", accountId: "g1", account: GL, currency: "JOD", bankName: null, bankBranchName: null, accountNumberMasked: null,
  hasAccountNumber: false, isActive: true, revision: 1, createdAtUtc: "2026-01-01T00:00:00Z", updatedAtUtc: "2026-01-01T00:00:00Z",
} as CashAccount);
const ACCOUNTS = [box("ca1", "BOX1"), box("ca2", "BOX2")];
const chart = (id: string, code: string) => ({ id, code, nameAr: code, nameEn: code, postable: true, isActive: true });
const cashAccounts = vi.fn().mockResolvedValue({ accounts: ACCOUNTS, branches: [BR1], can: { create: [], update: [], activate: [], revealNumber: [] } });
const go = async (hash: string) => { await screen.findByTestId("company-name"); window.location.hash = hash; fireEvent(window, new HashChangeEvent("hashchange")); };

describe.each([
  { name: "cash vouchers", hash: "#/accounting/cash-vouchers", perms: ["company.cashvouchers.view", "company.cashvouchers.create", "company.cashaccounts.view", "company.accounts.view"], button: "cashv.new",
    mocks: () => ({ listCashVouchers: vi.fn().mockResolvedValue({ vouchers: [], total: 0 }), listCashAccounts: cashAccounts, listAccounts: vi.fn().mockResolvedValue({ accounts: [chart("a1", "4101")], settings: null, templates: [], usageChecksImplemented: false, can: {} }),
      listPartyRoles: vi.fn().mockResolvedValue({ items: [], total: 0 }) }) },
  { name: "cash transfers", hash: "#/accounting/cash-transfers", perms: ["company.cashtransfers.view", "company.cashtransfers.create", "company.cashaccounts.view"], button: "cashx.new",
    mocks: () => ({ listCashTransfers: vi.fn().mockResolvedValue({ transfers: [], total: 0 }), listCashAccounts: cashAccounts }) },
])("no Refresh while the editor is open: $name", (s) => {
  it("is advertised on the list and withdrawn once the editor is open", async () => {
    renderApp(signedIn(s.mocks(), [...ALL_PERMISSIONS, ...s.perms]));
    await go(s.hash);
    await screen.findByRole("button", { name: E(s.button) });
    await waitFor(() => expect(screenCapabilities().sort()).toEqual(["view.create", "view.refresh"]));
    await userEvent.click(await screen.findByRole("button", { name: E(s.button) }));   // looked up again: the list re-renders after loading
    await waitFor(() => expect(screenCapabilities()).toEqual([]));                 // the editor opens below the list on these two screens: the list stays, the command goes
    expect(screen.getByRole("button", { name: E(s.button) })).toBeInTheDocument();        // and the page did not fail
    expect(screen.queryByTestId("not-found")).toBeNull();
    expect(screen.queryByTestId("forbidden")).toBeNull();
  });
});
