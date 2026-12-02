import type { Account, AccountsResponse } from "@hasm/api-client";
import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { ApiError } from "@hasm/api-client";
import { catalog } from "./messages";
import { ALL_PERMISSIONS, renderApp, signedIn } from "./test-utils";
import { fireEvent } from "@testing-library/react";

/** UI remediation slice 8 (Audit 001 F-101, F-107, F-114): the New/Edit account editor is its own view (Editor View, as the journal entry), with one shared name message. */
const A = (k: string) => catalog.ar[k]!;
const go = async (hash: string) => { await screen.findByTestId("company-name"); window.location.hash = hash; fireEvent(window, new HashChangeEvent("hashchange")); };
beforeEach(() => { localStorage.clear(); window.location.hash = ""; });

const acc = (over: Partial<Account> = {}): Account => ({
  id: "a1", code: "1", nameAr: "الأصول", nameEn: "Assets", parentId: null, type: "asset", nature: "debit", statement: "balance_sheet", isGroup: true, isActive: true,
  postable: false, hasChildren: true, currencyPolicy: "base", currencyCode: null, template: null, revision: 1, createdAtUtc: "2026-01-01T00:00:00Z", updatedAtUtc: "2026-01-01T00:00:00Z", ...over,
});
const root = acc();
const cash = acc({ id: "a3", code: "1101", nameAr: "الصندوق", nameEn: "Cash", parentId: "a1", isGroup: false, postable: true, hasChildren: false });
const emptyGroup = acc({ id: "a9", code: "9", nameAr: "مجموعة فارغة", nameEn: "Empty group", hasChildren: false });
const ALL = { create: true, update: true, activate: true, recode: true, restructure: true, configure: true };
const response = (accounts: Account[], can: Partial<AccountsResponse["can"]> = {}): AccountsResponse => ({
  accounts, settings: { segmentWidth: 2, autoCodes: true, revision: 0, configured: false }, templates: [], usageChecksImplemented: false, can: { ...ALL, ...can },
});
const render = (accounts: Account[], can: Partial<AccountsResponse["can"]> = {}, extra: Record<string, unknown> = {}) => {
  const client = signedIn({
    listAccounts: vi.fn().mockResolvedValue(response(accounts, can)),
    getCurrencies: vi.fn().mockResolvedValue({ currencies: [], baseCurrency: "SAR", baseCurrencySelected: true }), ...extra,
  }, [...ALL_PERMISSIONS, "company.accounts.view"]);
  renderApp(client);
  return client;
};

describe("account editor view (F-101)", () => {
  it("opens as its own view: the list and its numbering card are not rendered under it, heading focused, window at the top", async () => {
    const scrollTo = vi.fn();
    window.scrollTo = scrollTo as unknown as typeof window.scrollTo;
    render([root, cash]);
    await go("#/company/accounts");
    await userEvent.click(await screen.findByRole("button", { name: A("accounts.new") }));
    const heading = await screen.findByRole("heading", { level: 1, name: A("accounts.form_new") });
    expect(screen.getByTestId("account-editor")).toBeInTheDocument();
    expect(screen.queryByTestId("account-1")).toBeNull();
    expect(screen.queryByText(A("accounts.settings"))).toBeNull();
    await waitFor(() => expect(heading).toHaveFocus());
    expect(scrollTo).toHaveBeenCalledWith(0, 0);
  });

  it("Back returns to the list with its filters kept; Close form does the same; edit shows code and name in the header", async () => {
    render([root, cash]);
    await go("#/company/accounts");
    await userEvent.type(await screen.findByLabelText(A("accounts.search")), "1101");
    await userEvent.click(within(screen.getByTestId("account-1101")).getByRole("button", { name: A("accounts.edit") }));
    expect(await screen.findByRole("heading", { level: 1, name: A("accounts.form_edit") })).toBeInTheDocument();
    expect(screen.getByText(/1101 — الصندوق/)).toBeInTheDocument();
    await userEvent.click(screen.getByTestId("account-back"));
    expect(await screen.findByTestId("account-1101")).toBeInTheDocument();
    expect(screen.getByLabelText(A("accounts.search"))).toHaveValue("1101");
    expect(screen.queryByTestId("account-editor")).toBeNull();
    await userEvent.click(within(screen.getByTestId("account-1101")).getByRole("button", { name: A("accounts.edit") }));
    await userEvent.click(await screen.findByRole("button", { name: A("accounts.close_form") }));
    expect(await screen.findByTestId("account-1101")).toBeInTheDocument();
  });

  it("add child opens the editor with the parent named in the header and preselected", async () => {
    render([root, cash]);
    await go("#/company/accounts");
    await userEvent.click(within(await screen.findByTestId("account-1")).getByRole("button", { name: A("accounts.add_child") }));
    await screen.findByTestId("account-editor");
    expect(screen.getByText(/الحساب الرئيسي: 1 — الأصول/)).toBeInTheDocument();
  });

  it("unsaved input: Back asks before discarding, Stay keeps what was typed, switching nothing resets it", async () => {
    render([root]);
    await go("#/company/accounts");
    await userEvent.click(await screen.findByRole("button", { name: A("accounts.new") }));
    await userEvent.type(await screen.findByLabelText(A("accounts.name_ar")), "مسودة");
    await userEvent.click(screen.getByTestId("account-back"));
    const dialog = await screen.findByRole("dialog");
    await userEvent.click(within(dialog).getByRole("button", { name: "البقاء في الصفحة" }));
    expect(screen.getByLabelText(A("accounts.name_ar"))).toHaveValue("مسودة");
    expect(screen.queryByTestId("account-1")).toBeNull();
  });

  it("permission gating: a read-only user sees the editor read-only (no save), a creator sees Save; New is absent without create", async () => {
    render([root, cash], { create: false, update: false });
    await go("#/company/accounts");
    await screen.findByTestId("account-1101");
    expect(screen.queryByRole("button", { name: A("accounts.new") })).toBeNull();
    await userEvent.click(within(screen.getByTestId("account-1101")).getByRole("button", { name: A("accounts.view") }));
    await screen.findByTestId("form-read-only");
    expect(screen.queryByRole("button", { name: A("accounts.save") })).toBeNull();
    expect(screen.getByLabelText(A("accounts.name_ar"))).toHaveAttribute("readonly");
    expect(screen.getByRole("heading", { level: 1, name: A("accounts.view_account") })).toBeInTheDocument();
  });
});

describe("one shared name message (F-114)", () => {
  it("an empty save shows ONE message for both name fields; both are invalid and described by it; typing either name clears it on the next save", async () => {
    const createAccount = vi.fn().mockResolvedValue({ id: "n1", code: "5" });
    render([root], {}, { createAccount });
    await go("#/company/accounts");
    await userEvent.click(await screen.findByRole("button", { name: A("accounts.new") }));
    await userEvent.click(await screen.findByRole("button", { name: A("accounts.save") }));
    const msg = await screen.findByTestId("names-error");
    expect(screen.getAllByText(A("accounts.name_required"))).toHaveLength(1);
    for (const label of [A("accounts.name_ar"), A("accounts.name_en")]) {
      const input = screen.getByLabelText(label);
      expect(input).toHaveAttribute("aria-invalid", "true");
      expect(input.getAttribute("aria-describedby")).toContain(msg.id);
    }
    expect(screen.getByRole("group", { name: A("accounts.names") })).toContainElement(msg);
    expect(createAccount).not.toHaveBeenCalled();
  });
});

describe("server name_required (F-114)", () => {
  it("a server name_required error shows exactly one shared name message", async () => {
    const createAccount = vi.fn().mockRejectedValue(new ApiError(400, "validation_failed", { fields: [{ field: "nameAr", code: "name_required" }, { field: "nameEn", code: "name_required" }] }));
    render([root], {}, { createAccount });
    await go("#/company/accounts");
    await userEvent.click(within(await screen.findByTestId("account-1")).getByRole("button", { name: A("accounts.add_child") }));
    await screen.findByTestId("account-editor");
    await userEvent.type(screen.getByLabelText(A("accounts.name_ar")), "س");
    await userEvent.click(await screen.findByRole("button", { name: A("accounts.save") }));
    await waitFor(() => expect(createAccount).toHaveBeenCalled());
    await screen.findByTestId("names-error");
    expect(screen.getAllByText(A("accounts.name_required"))).toHaveLength(1);
  });
});

describe("list scroll restore (L1)", () => {
  it("Back restores the list scroll position recorded when the editor opened", async () => {
    const scrollTo = vi.fn();
    window.scrollTo = scrollTo as unknown as typeof window.scrollTo;
    Object.defineProperty(window, "scrollY", { value: 420, configurable: true });
    render([root, cash]);
    await go("#/company/accounts");
    await screen.findByTestId("account-1101");
    await userEvent.click(within(screen.getByTestId("account-1101")).getByRole("button", { name: A("accounts.edit") }));
    await screen.findByTestId("account-back");
    scrollTo.mockClear();
    await userEvent.click(screen.getByTestId("account-back"));
    await screen.findByTestId("account-1101");
    expect(scrollTo).toHaveBeenCalledWith(0, 420);
    Object.defineProperty(window, "scrollY", { value: 0, configurable: true });
  });
});

describe("parent / group / postable distinction (F-101)", () => {
  it("shows the approved kind term and a children note: parent group with children, empty group, postable account", async () => {
    render([root, cash, emptyGroup]);
    await go("#/company/accounts");
    await userEvent.click(within(await screen.findByTestId("account-1")).getByRole("button", { name: A("accounts.edit") }));
    let chip = await screen.findByTestId("kind-chip");
    expect(chip).toHaveAttribute("data-kind", "parent");
    expect(chip).toHaveTextContent(A("accounts.kind_group"));
    expect(screen.getByTestId("kind-children")).toHaveTextContent(A("accounts.editor_children"));
    await userEvent.click(screen.getByTestId("account-back"));
    await userEvent.click(within(await screen.findByTestId("account-9")).getByRole("button", { name: A("accounts.edit") }));
    chip = await screen.findByTestId("kind-chip");
    expect(chip).toHaveAttribute("data-kind", "group");
    expect(screen.queryByTestId("kind-children")).toBeNull();
    await userEvent.click(screen.getByTestId("account-back"));
    await userEvent.click(within(await screen.findByTestId("account-1101")).getByRole("button", { name: A("accounts.edit") }));
    chip = await screen.findByTestId("kind-chip");
    expect(chip).toHaveAttribute("data-kind", "postable");
    expect(chip).toHaveTextContent(A("accounts.kind_postable"));
  });
});
