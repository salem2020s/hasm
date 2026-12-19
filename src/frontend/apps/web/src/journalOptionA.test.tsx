import type { Account, JournalEntry } from "@hasm/api-client";
import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { catalog } from "./messages";
import { ALL_PERMISSIONS, renderApp, signedIn } from "./test-utils";

// QA-17 (journal grid: shared Combobox for the account, explicit columns, line actions tied to their line), QA-13 (Add vs Enable), QA-14 (Trial explained up front).
const A = (k: string) => catalog.ar[k]!;
const E = (k: string) => catalog.en[k]!;
const go = async (hash: string) => {
  await screen.findByTestId("company-name");
  window.location.hash = hash;
  fireEvent(window, new HashChangeEvent("hashchange"));
};
beforeEach(() => { localStorage.clear(); window.location.hash = ""; });
const toEnglish = () => fireEvent.click(screen.getByRole("button", { name: "English" }));

const acc = (id: string, code: string, nameAr: string, nameEn: string, over: Partial<Account> = {}) =>
  ({ id, code, nameAr, nameEn, parentId: null, type: "asset", nature: "debit", statement: "balance_sheet", isGroup: false, isActive: true, postable: true, hasChildren: false, currencyPolicy: "any", currencyCode: null, template: null, revision: 1, createdAtUtc: "", updatedAtUtc: "", ...over }) as unknown as Account;
const accounts = [
  acc("a1", "1101", "الصندوق", "Cash"), acc("a2", "4101", "المبيعات", "Sales"),
  acc("a3", "1100", "الأصول المتداولة", "Current assets", { isGroup: true, postable: false, hasChildren: true }),
  acc("a4", "1199", "حساب موقوف", "Dormant account", { isActive: false, postable: false }),
];

const renderNew = (extra: Record<string, unknown> = {}) => {
  const client = signedIn({
    listJournal: vi.fn().mockResolvedValue({ entries: [], total: ([]).length, can: { create: true, approve: true, post: true, reverse: true, rateOverride: false, postInSoftClosed: false } }),
    listAccounts: vi.fn().mockResolvedValue({ accounts, settings: null, templates: [], usageChecksImplemented: true, can: {} }),
    getCurrencies: vi.fn().mockResolvedValue({ currencies: [{ code: "JOD", nameEn: "Dinar", minorUnits: 3, isBase: true, enabled: true, revision: 1 }], baseCurrency: "JOD", baseCurrencySelected: true, baseCurrencyLock: { locked: false, checksImplemented: true, unimplementedDomains: [] } }),
    listBranches: vi.fn().mockResolvedValue({ branches: [{ id: "b1", code: "MAIN", nameAr: "الرئيسي", nameEn: "Main", isActive: true, isMain: true }], limit: null, everCreated: null, can: { create: false, activate: false, designate: false, update: [] } }),
    listAllocatableCostCenters: vi.fn().mockResolvedValue({ costCenters: [] }),
    createJournalEntry: vi.fn().mockResolvedValue({ entry: { id: "j9", status: "draft", branchId: "b1", entryDate: "2026-03-10", revision: 1 }, lines: [], approvals: [], events: [], balanced: true, requiredApprovals: 1 } as unknown as JournalEntry),
    ...extra,
  }, [...ALL_PERMISSIONS, "company.accounts.view", "company.journal.view", "company.currencies.view", "company.costcenters.view"]);
  renderApp(client);
  return client;
};
const openNew = async (nameOfNew = A("jrn.new")) => {
  await go("#/accounting/journal");
  await userEvent.click(await screen.findByRole("button", { name: nameOfNew }));
  await screen.findByTestId("jrn-lines");
};

describe("journal editor Option A (UI roadmap 3a)", () => {
  it("shows the status chip in the document card and Add line in the lines card header (English LTR)", async () => {
    renderNew();
    await openNew();
    toEnglish();
    const chip = await screen.findByTestId("jrn-status-chip");
    expect(chip).toHaveTextContent(E("jrn.status.draft"));
    expect(chip.closest(".card-head")).toContainElement(screen.getByRole("heading", { name: E("jrn.header") }));
    const add = screen.getByRole("button", { name: E("jrn.add_line") });
    expect(add.closest(".card-head")).toContainElement(screen.getByRole("heading", { name: E("jrn.lines") }));
    expect(document.documentElement.dir).toBe("ltr");
  });

  it("uses the shared DataTable for the lines grid (compact density and focusable region without nested scrolling) in Arabic RTL", async () => {
    renderNew();
    await openNew();
    expect(document.documentElement.dir).toBe("rtl");
    const region = screen.getByRole("group", { name: A("jrn.lines") });
    expect(region.className).toMatch(/dt-wrap/);
    expect(region.className).toMatch(/dt-compact/);
    expect(screen.getByTestId("jrn-lines").className).toMatch(/\bdt\b/);
    const heads = within(screen.getByTestId("jrn-lines")).getAllByRole("columnheader");
    expect(heads[4]).toHaveClass("num");
    expect(heads[5]).toHaveClass("num");
  });

  it("shows a live debit/credit difference bar with an equal/differs indicator, display only", async () => {
    renderNew();
    await openNew();
    const metrics = screen.getByTestId("jrn-metrics");
    expect(within(metrics).queryByTestId("jrn-diff-chip")).toBeNull();      // nothing typed yet
    await userEvent.type(screen.getAllByLabelText(A("jrn.debit"))[0]!, "10");
    expect(screen.getByTestId("jrn-diff-chip")).toHaveTextContent(A("jrn.diff_unequal"));
    expect(screen.getByTestId("jrn-diff-JOD")).toHaveTextContent("10");
    // QA-S03: a visible explanation with the exact difference, not only a disabled button
    expect(screen.getByTestId("jrn-unbalanced-why")).toHaveTextContent("10");
    await userEvent.type(screen.getAllByLabelText(A("jrn.credit"))[1]!, "10");
    expect(screen.getByTestId("jrn-diff-chip")).toHaveTextContent(A("jrn.diff_equal"));
    expect(screen.queryByTestId("jrn-unbalanced-why")).toBeNull();
  });

  it("QA-010: leaving a journal with unsaved input by in-app navigation asks with the in-app Stay / Discard dialog (not the browser's)", async () => {
    renderNew();
    await openNew();
    await userEvent.type(screen.getAllByLabelText(A("jrn.debit"))[0]!, "10");
    window.location.hash = "#/accounting/reports";
    fireEvent(window, new HashChangeEvent("hashchange"));
    const dialog = await screen.findByRole("dialog");
    expect(within(dialog).getByRole("button", { name: A("unsaved.discard") })).toBeInTheDocument();
    expect(window.location.hash).toBe("#/accounting/journal");   // the address is put back; the typed amount stays
    expect(screen.getAllByLabelText(A("jrn.debit"))[0]).toHaveValue("10");
    await userEvent.click(within(dialog).getByRole("button", { name: A("unsaved.stay") }));
    expect(screen.getAllByLabelText(A("jrn.debit"))[0]).toHaveValue("10");
  });

  it("keeps typed input when lines are added (no remount) and keeps Save in a sticky action bar", async () => {
    renderNew();
    await openNew();
    await userEvent.type(screen.getAllByLabelText(A("jrn.debit"))[0]!, "42");
    await userEvent.click(screen.getByRole("button", { name: A("jrn.add_line") }));
    expect(screen.getAllByLabelText(A("jrn.debit"))[0]).toHaveValue("42");
    expect(screen.getAllByLabelText(A("jrn.debit"))).toHaveLength(3);
    expect(screen.getByRole("button", { name: A("jrn.save_draft") }).closest(".actions")).toHaveClass("jrn-actions");
  });

  it("has exactly one layout (Option A is the default; the second layout is not built): no layout switch and no stored choice is consulted", async () => {
    localStorage.setItem("hasm.pref.journal.layout", "B");
    renderNew();
    await openNew();
    expect(screen.queryByRole("button", { name: /Option B|B ·|منظم/ })).toBeNull();
    expect(screen.getByTestId("jrn-metrics")).toBeInTheDocument();
    expect(screen.getByTestId("jrn-status-chip")).toBeInTheDocument();
  });

  it("shows no equal/differs verdict when the lines are in a foreign currency (the server judges balance in the base currency)", async () => {
    renderNew({ getCurrencies: vi.fn().mockResolvedValue({ currencies: [{ code: "JOD", nameEn: "Dinar", minorUnits: 3, isBase: true, enabled: true, revision: 1 }, { code: "USD", nameEn: "Dollar", minorUnits: 2, isBase: false, enabled: true, revision: 1 }], baseCurrency: "JOD", baseCurrencySelected: true, can: {} }) });
    await openNew();
    for (const sel of screen.getAllByRole("combobox", { name: A("jrn.currency") })) await userEvent.selectOptions(sel, "USD");
    await userEvent.type(screen.getAllByLabelText(A("jrn.debit"))[0]!, "10");
    await userEvent.type(screen.getAllByLabelText(A("jrn.credit"))[1]!, "10");
    expect(screen.getByTestId("jrn-diff-USD")).toBeInTheDocument();
    expect(screen.queryByTestId("jrn-diff-chip")).toBeNull();
  });

  it("measures the sticky action bar into the document scroll padding while open and removes it on leaving", async () => {
    renderNew();
    await openNew();
    expect(document.documentElement.style.getPropertyValue("--sticky-bar-height")).toMatch(/^\d+px$/);
    await userEvent.click(screen.getByRole("button", { name: A("jrn.back") }));
    await waitFor(() => expect(document.documentElement.style.getPropertyValue("--sticky-bar-height")).toBe(""));
  });
});
