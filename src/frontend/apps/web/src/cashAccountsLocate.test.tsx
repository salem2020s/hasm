import type { CashAccount, CashAccountsResponse } from "@hasm/api-client";
import { fireEvent, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { mountApp, openPanel } from "./fixtures/journalKit";
import { assistantBus } from "./learning/assistant/events";
import { catalog } from "./messages";
import { ALL_PERMISSIONS, signedIn } from "./test-utils";

/**
 * Revision 4, slice R4-4: guided Locate reveals the owning tab first. The registered guided procedures are replaced by ONE test procedure on the cash accounts page whose only step points at
 * the bank name (a control inside the "Bank details" tab of a bank account). Real screen, real shared Tabs, real GuidedHost: Locate must show the tab and then focus the control, never type, click or save.
 */
vi.mock("./learning/assistant/procedures", () => ({
  PROCEDURES: [{ id: "test.cash-bank", pageId: "company.cash-accounts", steps: [{ id: "bank", target: "cash.bank-name", accepts: { type: "fieldCommitted", target: "cash.bank-name" }, statuses: ["draft"] }] }],
}));

const A = (k: string) => catalog.ar[k]!;
const E = (k: string) => catalog.en[k]!;
const PERMS = [...ALL_PERMISSIONS, "company.cashaccounts.view", "company.cashaccounts.create", "company.cashaccounts.update", "company.cashaccounts.activate", "company.cashaccountssensitive.view"];
const GL = { id: "g2", code: "1102", nameAr: "البنك", nameEn: "Bank" };
const bank = (): CashAccount => ({
  id: "ca2", kind: "bank", code: "NB1", nameAr: "البنك الوطني", nameEn: "National Bank", branchId: "b1", accountId: "g2", account: GL, currency: "JOD", bankName: "National Bank", bankBranchName: "Downtown",
  accountNumberMasked: "****7519", hasAccountNumber: true, isActive: true, revision: 4, createdAtUtc: "2026-01-01T00:00:00Z", updatedAtUtc: "2026-01-01T00:00:00Z",
});
const BR = { id: "b1", code: "MAIN", nameAr: "الفرع الرئيسي", nameEn: "Main Branch", isActive: true };
const response = (): CashAccountsResponse => ({ accounts: [bank()], branches: [BR], can: { create: ["b1"], update: ["b1"], activate: ["b1"], revealNumber: ["b1"] } });

function client() {
  return signedIn({
    listCashAccounts: vi.fn().mockResolvedValue(response()),
    listCashGlCandidates: vi.fn().mockResolvedValue({ accounts: [], total: 0 }),
    createCashAccount: vi.fn(), updateCashAccount: vi.fn(), activateCashAccount: vi.fn(), deactivateCashAccount: vi.fn(), getCashAccount: vi.fn(), revealCashAccountNumber: vi.fn(),
  }, PERMS);
}
const GUIDED = { guided: true } as const;
const go = async () => { await screen.findByTestId("company-name"); window.location.hash = "#/company/cash-accounts"; fireEvent(window, new HashChangeEvent("hashchange")); };
const L = (en: boolean) => (en ? E : A);
const toEnglish = () => fireEvent.click(screen.getByRole("button", { name: "English" }));

async function openBank(en: boolean) {
  const c = client();
  mountApp(c, GUIDED);
  await screen.findByTestId("company-name");
  if (en) toEnglish();
  await go();
  await userEvent.click(within(await screen.findByTestId("cash-NB1")).getByRole("button", { name: L(en)("cash.edit") }));
  await screen.findByTestId("cash-tabs");
  await openPanel();
  await userEvent.click(await screen.findByTestId("guide-primary"));
  await screen.findByTestId("guide-step");
  return c;
}
const tab = (id: string) => document.querySelector(`[role="tab"][data-tab="${id}"]`) as HTMLElement;
const bankName = () => document.getElementById("cash-bankName") as HTMLInputElement;

beforeEach(() => { localStorage.clear(); sessionStorage.clear(); window.location.hash = ""; assistantBus.clear(); });

describe.each([[false, "AR RTL"], [true, "EN LTR"]])("guided Locate reveals the owning tab (%s)", (en, name) => {
  it(`${name}: Details tab open, Locate shows the Bank details tab then focuses the bank name; typed input and the draft are untouched`, async () => {
    const c = await openBank(en);
    expect(document.documentElement.dir || (en ? "ltr" : "rtl")).toBe(en ? "ltr" : "rtl");
    expect(tab("details")).toHaveAttribute("aria-selected", "true");
    expect(bankName().closest("[role=tabpanel]")).toHaveAttribute("hidden");
    // the user types in the Details tab first: this must survive the reveal
    const nameEn = document.getElementById("cash-nameEn") as HTMLInputElement;
    fireEvent.change(nameEn, { target: { value: "Typed before locate" } });
    nameEn.focus();
    await userEvent.click(screen.getByTestId("guide-locate"));
    expect(tab("bank")).toHaveAttribute("aria-selected", "true");
    expect(bankName().closest("[role=tabpanel]")).not.toHaveAttribute("hidden");
    expect(document.activeElement).toBe(bankName());
    expect(bankName().value).toBe("National Bank");                                    // nothing was set
    expect(screen.queryByTestId("guide-locate-note")).toBeNull();
    await userEvent.click(tab("details"));
    expect((document.getElementById("cash-nameEn") as HTMLInputElement).value).toBe("Typed before locate");   // switching tabs never discards input
    expect(c.updateCashAccount).not.toHaveBeenCalled();
    expect(c.createCashAccount).not.toHaveBeenCalled();
  });

  it(`${name}: keyboard only, Enter on Locate reveals and focuses; Locate again from the Bank tab keeps focus on the field`, async () => {
    await openBank(en);
    screen.getByTestId("guide-locate").focus();
    await userEvent.keyboard("{Enter}");
    expect(document.activeElement).toBe(bankName());
    screen.getByTestId("guide-locate").focus();
    await userEvent.keyboard(" ");
    expect(tab("bank")).toHaveAttribute("aria-selected", "true");
    expect(document.activeElement).toBe(bankName());
  });
});

describe("guided Locate: target not available", () => {
  it("the record becomes a cash box after Start: Locate focuses nothing, moves no tab and explains in Arabic and English", async () => {
    const c = client();
    mountApp(c, GUIDED);
    await screen.findByTestId("company-name");
    await go();
    await userEvent.click(await screen.findByRole("button", { name: A("cash.new") }));
    await screen.findByRole("form", { name: A("cash.form_section") });
    await userEvent.selectOptions(within(screen.getByRole("form", { name: A("cash.form_section") })).getByRole("combobox", { name: A("cash.kind_field") }), "bank");
    await screen.findByTestId("cash-tabs");
    await openPanel();
    await userEvent.click(await screen.findByTestId("guide-primary"));
    await screen.findByTestId("guide-step");
    await userEvent.selectOptions(within(screen.getByRole("form", { name: A("cash.form_section") })).getByRole("combobox", { name: A("cash.kind_field") }), "cashbox");   // the bank tab disappears
    expect(document.getElementById("cash-bankName")).toBeNull();
    const locate = screen.getByTestId("guide-locate");
    await userEvent.click(locate);
    expect(screen.getByTestId("guide-locate-note")).toHaveTextContent(A("guide.locate_unavailable"));
    expect(screen.getByTestId("guide-locate-note")).toHaveAttribute("data-reason", "unavailable");
    expect(document.activeElement).toBe(locate);                      // nothing else received focus
    toEnglish();
    await userEvent.click(screen.getByTestId("guide-locate"));
    expect(screen.getByTestId("guide-locate-note")).toHaveTextContent(E("guide.locate_unavailable"));
    expect(c.createCashAccount).not.toHaveBeenCalled();
  });
});
