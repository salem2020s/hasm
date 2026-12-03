import type { Account, JournalEntry } from "@hasm/api-client";
import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { catalog } from "./messages";
import { ALL_PERMISSIONS, apiError, chooseOption, renderApp, signedIn } from "./test-utils";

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

describe("journal entry grid (QA-17)", () => {
  it("has explicit column headers, row headers per line and a labelled, focusable scroll region (Arabic RTL)", async () => {
    renderNew();
    await openNew();
    const grid = screen.getByTestId("jrn-lines");
    const heads = within(grid).getAllByRole("columnheader").map((h) => h.textContent);
    expect(heads).toEqual([A("jrn.line_no"), A("jrn.account"), A("jrn.line_description"), A("jrn.currency"), A("jrn.debit"), A("jrn.credit"), A("jrn.branch"), A("jrn.extras")]);
    expect(within(screen.getByTestId("jrn-line-0")).getByRole("rowheader")).toBeInTheDocument();
    const region = screen.getByRole("group", { name: A("jrn.lines") });
    expect(region).toHaveAttribute("tabindex", "0");           // keyboard users can scroll it when it genuinely overflows
    expect(region).toContainElement(grid);
    expect(grid.className).toContain("jrn-grid");
  });

  it("uses the shared Combobox for the account: searches by code and by Arabic and English names, offers only postable active accounts, never free text", async () => {
    const client = renderNew();
    await openNew();
    expect(screen.queryAllByRole("combobox", { name: A("jrn.account") })).toHaveLength(2);
    const first = screen.getAllByRole("combobox", { name: A("jrn.account") })[0]!;
    await userEvent.click(first);
    const options = within(screen.getAllByRole("listbox", { name: A("jrn.account") })[0]!).getAllByRole("option").map((o) => o.textContent);
    expect(options).toHaveLength(2);                           // the group (a3) and the inactive account (a4) are not offered
    expect(options.join("|")).not.toMatch(/1100|1199/);
    await chooseOption(first, "Cash");                          // English name
    expect(first).toHaveValue("1101 — الصندوق");
    await chooseOption(screen.getAllByRole("combobox", { name: A("jrn.account") })[1]!, "مبيعات");   // Arabic name
    expect(screen.getAllByRole("combobox", { name: A("jrn.account") })[1]).toHaveValue("4101 — المبيعات");
    await userEvent.type(screen.getAllByLabelText(A("jrn.debit"))[0]!, "10");
    await userEvent.type(screen.getAllByLabelText(A("jrn.credit"))[1]!, "10");
    await userEvent.click(screen.getByRole("button", { name: A("jrn.save_draft") }));
    await waitFor(() => expect(client.createJournalEntry).toHaveBeenCalledWith(expect.objectContaining({
      lines: [expect.objectContaining({ accountId: "a1", debit: "10" }), expect.objectContaining({ accountId: "a2", credit: "10" })],
    })));
  });

  it("free text that matches no account never becomes a selection (the line stays invalid, Save disabled)", async () => {
    renderNew();
    await openNew();
    const first = screen.getAllByRole("combobox", { name: A("jrn.account") })[0]!;
    await userEvent.type(first, "zzz-unknown{Enter}");
    await userEvent.tab();
    await userEvent.type(screen.getAllByLabelText(A("jrn.debit"))[0]!, "5");
    await userEvent.type(screen.getAllByLabelText(A("jrn.credit"))[1]!, "5");
    expect(screen.getByRole("button", { name: A("jrn.save_draft") })).toBeDisabled();
  });

  it("keyboard: Tab walks account, description, debit, credit of a line in order and ArrowDown+Enter picks an account", async () => {
    renderNew();
    await openNew();
    const first = screen.getAllByRole("combobox", { name: A("jrn.account") })[0]!;
    first.focus();
    await userEvent.keyboard("{ArrowDown}{Enter}");
    expect(first).toHaveValue("1101 — الصندوق");
    await userEvent.tab();
    expect(screen.getAllByLabelText(A("jrn.line_description"))[0]).toHaveFocus();
    await userEvent.tab();
    expect(screen.getAllByLabelText(A("jrn.debit"))[0]).toHaveFocus();
    await userEvent.tab();
    expect(screen.getAllByLabelText(A("jrn.credit"))[0]).toHaveFocus();
  });

  it("line actions are named after their line and sit in that line's row header; the last two lines cannot be removed", async () => {
    renderNew();
    await openNew();
    const rm = (i: number) => within(screen.getByTestId(`jrn-line-${i}`)).getByRole("button", { name: A("jrn.remove_line_n").replace("{n}", String(i + 1)) });
    expect(rm(0)).toBeDisabled();
    await userEvent.click(screen.getByRole("button", { name: A("jrn.add_line") }));
    expect(rm(2)).toBeEnabled();
    await userEvent.click(rm(2));
    expect(screen.queryByTestId("jrn-line-2")).toBeNull();
  });

  it("English LTR: headers and labels are English and the amounts keep a left-to-right direction", async () => {
    renderNew();
    await go("#/accounting/journal");
    await screen.findByRole("button", { name: A("jrn.new") });
    toEnglish();
    await userEvent.click(await screen.findByRole("button", { name: E("jrn.new") }));
    const grid = await screen.findByTestId("jrn-lines");
    expect(within(grid).getAllByRole("columnheader").map((h) => h.textContent)).toEqual([E("jrn.line_no"), E("jrn.account"), E("jrn.line_description"), E("jrn.currency"), E("jrn.debit"), E("jrn.credit"), E("jrn.branch"), E("jrn.extras")]);
    expect(screen.getAllByLabelText(E("jrn.debit"))[0]).toHaveAttribute("dir", "ltr");
    expect(within(screen.getByTestId("jrn-line-1")).getByRole("button", { name: E("jrn.remove_line_n").replace("{n}", "2") })).toBeInTheDocument();
  });

  it("narrow-width stylesheet: columns have minimum widths, the scroll stays inside the table wrapper and the first column is sticky on the logical start edge", () => {
    const css = readFileSync(join(process.cwd(), "src", "app.css"), "utf8");
    // F-011 (slice 5): the minimums were lowered (16rem to 12rem, 9rem to 7.5rem) so all eight columns fit a 1366 card; the mobile specs and uiRemediationSlice5 pin the fit.
    expect(css).toMatch(/\.jrn-grid \.jrn-col-acct \{[^}]*min-width: 12rem/);
    expect(css).toMatch(/\.jrn-grid \.jrn-col-amt \{[^}]*min-width: 7.5rem/);
    expect(css).toMatch(/\.jrn-grid \.jrn-col-amt input \{[^}]*text-align: end/);
    expect(css).toMatch(/\.jrn-grid tfoot th:first-child \{[^}]*position: static/);          // the wide totals label must not pin over the totals
    expect(css).toMatch(/\.jrn-grid tbody th:first-child \{[^}]*font-weight: var\(--weight-regular\)[^}]*text-transform: none/);
    expect(css).toMatch(/\.jrn-grid tbody tr:hover th:first-child \{/);
    expect(css.indexOf(".jrn-grid tfoot th:first-child")).toBeLessThan(css.indexOf("/* ---- Mobile web slice 3"));
    expect(css).toMatch(/\.table-wrap \{[^}]*overflow-x: auto/);
    expect(css).toMatch(/\.data-table th:first-child[^{]*\{[^}]*position: sticky; inset-inline-start: 0/);
  });
});

describe("currency wording and Trial explanation (QA-13, QA-14)", () => {
  const current = {
    currencies: [
      { code: "SAR", nameEn: "Saudi Riyal", minorUnits: 2, isBase: true, enabled: true, revision: 1 },
      { code: "USD", nameEn: "US Dollar", minorUnits: 2, isBase: false, enabled: false, revision: 3 },
    ],
    baseCurrency: "SAR", baseCurrencySelected: true, baseCurrencyLock: { locked: false, checksImplemented: false, unimplementedDomains: [] },
  };

  it("adding uses Add/إضافة; Enable/تفعيل remains only for reactivating an existing inactive currency (Arabic)", async () => {
    const setCurrency = vi.fn().mockResolvedValue(current);
    renderApp(signedIn({ getCurrencies: vi.fn().mockResolvedValue(current), setCurrency }));
    await go("#/company/currencies");
    await screen.findByLabelText(A("currencies.add"));
    expect(screen.getByRole("button", { name: A("currencies.add_action") })).toBeInTheDocument();
    expect(A("currencies.add_action")).toBe("إضافة");
    await chooseOption(screen.getByLabelText(A("currencies.add")), "USD");
    expect(screen.queryByRole("option", { name: /USD/ })).toBeNull();                     // an existing inactive currency is reactivated per row, never via Add
    expect(screen.getAllByRole("button", { name: "تفعيل" })).toHaveLength(1);           // only the inactive USD row
    await userEvent.click(screen.getByRole("button", { name: "تفعيل" }));
    await waitFor(() => expect(setCurrency).toHaveBeenCalledWith("USD", { enabled: true, isBase: false }, 3));
  });

  it("English: Add for a new currency, Enable only for the inactive one", async () => {
    renderApp(signedIn({ getCurrencies: vi.fn().mockResolvedValue(current) }));
    await go("#/company/currencies");
    await screen.findByLabelText(A("currencies.add"));
    toEnglish();
    expect(await screen.findByRole("button", { name: "Add" })).toBeInTheDocument();
    expect(screen.getAllByRole("button", { name: "Enable" })).toHaveLength(1);
  });

  it("Trial: the restriction is explained next to the add action before any attempt, linked to the control; the server stays authoritative", async () => {
    const setCurrency = vi.fn().mockRejectedValue(apiError(403, "entitlement_denied"));
    renderApp(signedIn({ getCurrencies: vi.fn().mockResolvedValue({ ...current, currencies: [current.currencies[0]!] }), setCurrency }));
    await go("#/company/currencies");
    const box = await screen.findByLabelText(A("currencies.add"));
    const note = await screen.findByTestId("trial-add-note");
    expect(note).toHaveTextContent(A("currencies.trial_add_note"));
    expect(box).toHaveAttribute("aria-describedby", "c-extra-trial");
    expect(setCurrency).not.toHaveBeenCalled();
    toEnglish();
    expect(await screen.findByTestId("trial-add-note")).toHaveTextContent(E("currencies.trial_add_note"));
    await chooseOption(screen.getByLabelText(E("currencies.add")), "USD");
    await userEvent.click(screen.getByRole("button", { name: "Add" }));
    expect(await screen.findByText(E("error.entitlement_denied"))).toBeInTheDocument();     // the backend refusal is still shown and unchanged
  });

  it("a paid edition shows no Trial explanation", async () => {
    renderApp(signedIn({ getCurrencies: vi.fn().mockResolvedValue(current), getEntitlements: vi.fn().mockResolvedValue({ edition: "paid", restrictions: [] }) }));
    await go("#/company/currencies");
    await screen.findByLabelText(A("currencies.add"));
    expect(screen.queryByTestId("trial-add-note")).toBeNull();
  });
});
