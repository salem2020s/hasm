import type { Account, AccountsResponse } from "@hasm/api-client";
import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { catalog } from "./messages";
import { ALL_PERMISSIONS, renderApp, signedIn } from "./test-utils";

/** QA-16 / QA-21: chart of accounts tree usability (levels, indentation, controls, compact actions, new-account highlight, code modes) and the offer to review the template classification. */
const A = (k: string) => catalog.ar[k]!;
const E = (k: string) => catalog.en[k]!;
const go = async (hash: string) => { await screen.findByTestId("company-name"); window.location.hash = hash; fireEvent(window, new HashChangeEvent("hashchange")); };
beforeEach(() => { localStorage.clear(); window.location.hash = ""; });

const acc = (over: Partial<Account> = {}): Account => ({
  id: "a1", code: "1", nameAr: "الأصول", nameEn: "Assets", parentId: null, type: "asset", nature: "debit", statement: "balance_sheet", isGroup: true, isActive: true,
  postable: false, hasChildren: true, currencyPolicy: "base", currencyCode: null, template: null, revision: 1, createdAtUtc: "2026-01-01T00:00:00Z", updatedAtUtc: "2026-01-01T00:00:00Z", ...over,
});
const root = acc();
const current = acc({ id: "a2", code: "11", nameAr: "الأصول المتداولة", nameEn: "Current assets", parentId: "a1" });
const cash = acc({ id: "a3", code: "1101", nameAr: "الصندوق", nameEn: "Cash", parentId: "a2", isGroup: false, postable: true, hasChildren: false });
const ALL = { create: true, update: true, activate: true, recode: true, restructure: true, configure: true };
const response = (accounts: Account[], over: Partial<AccountsResponse> = {}): AccountsResponse => ({
  accounts, settings: { segmentWidth: 2, autoCodes: true, revision: 0, configured: false },
  templates: [{ key: "generic", nameAr: "دليل حسابات عام", nameEn: "Generic chart of accounts", accounts: 38 }], usageChecksImplemented: false, can: ALL, ...over,
});
const render = (listAccounts: unknown, extra: Record<string, unknown> = {}, permissions = [...ALL_PERMISSIONS, "company.accounts.view", "company.statementmapping.view"]) => {
  const client = signedIn({ listAccounts, getCurrencies: vi.fn().mockResolvedValue({ currencies: [], baseCurrency: "SAR", baseCurrencySelected: true }), ...extra }, permissions);
  renderApp(client);
  return client;
};

describe("chart of accounts: hierarchy and controls", () => {
  it("shows the level of every account, indents with logical properties and keeps group vs postable distinct", async () => {
    render(vi.fn().mockResolvedValue(response([root, current, cash])));
    await go("#/company/accounts");
    await screen.findByTestId("account-1101");
    expect(screen.getByTestId("account-1")).toHaveAttribute("data-level", "1");
    expect(screen.getByTestId("account-11")).toHaveAttribute("data-level", "2");
    expect(screen.getByTestId("account-1101")).toHaveAttribute("data-level", "3");
    expect(within(screen.getByTestId("account-1101")).getByText(A("accounts.level_short").replace("{n}", "3"))).toBeInTheDocument();
    // F-115: the abbreviation is also exposed with its full text as the accessible name (not only a title tooltip)
    expect(within(screen.getByTestId("account-1101")).getByLabelText(A("accounts.level").replace("{n}", "3"))).toHaveClass("level-tag");
    const cell = within(screen.getByTestId("account-1101")).getByText("1101").closest(".tree-cell") as HTMLElement;
    expect(cell.style.paddingInlineStart).toBe("3rem");
    expect(screen.getByTestId("account-1")).toHaveClass("row-group");
    expect(screen.getByTestId("account-1101")).not.toHaveClass("row-group");
    expect(within(screen.getByTestId("account-1")).getByText(A("accounts.kind_group"))).toBeInTheDocument();
    expect(within(screen.getByTestId("account-1101")).getByText(A("accounts.kind_postable"))).toBeInTheDocument();
  });

  it("expand/collapse controls expose aria-expanded and work with Enter and Space", async () => {
    render(vi.fn().mockResolvedValue(response([root, current, cash])));
    await go("#/company/accounts");
    const toggle = await screen.findByRole("button", { name: `${A("accounts.collapse")} 11` });
    expect(toggle).toHaveAttribute("aria-expanded", "true");
    toggle.focus();
    await userEvent.keyboard("{Enter}");
    expect(screen.queryByTestId("account-1101")).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: `${A("accounts.expand")} 11` })).toHaveAttribute("aria-expanded", "false");
    await userEvent.keyboard(" ");
    expect(screen.getByTestId("account-1101")).toBeInTheDocument();
  });

  it("groups the row actions in one compact container", async () => {
    render(vi.fn().mockResolvedValue(response([root, current, cash])));
    await go("#/company/accounts");
    const actions = (await screen.findByTestId("account-11")).querySelector(".row-actions") as HTMLElement;
    expect(within(actions).getAllByRole("button").map((b) => b.textContent)).toEqual([A("accounts.edit"), A("accounts.add_child"), A("accounts.deactivate")]);
  });
});

describe("chart of accounts: creation", () => {
  it("states automatic vs manual code entry unambiguously", async () => {
    render(vi.fn().mockResolvedValue(response([root])));
    await go("#/company/accounts");
    await userEvent.click(await screen.findByRole("button", { name: A("accounts.new") }));
    expect(screen.getByTestId("code-mode")).toHaveTextContent(A("accounts.code_mode_auto"));
    const code = screen.getByLabelText(/^الرمز\s*\*?$/);
    expect(code).toBeDisabled();
    expect(code).toHaveAttribute("placeholder", A("accounts.code_auto_placeholder"));
    await userEvent.click(screen.getByRole("checkbox", { name: A("accounts.code_auto") }));
    expect(screen.getByTestId("code-mode")).toHaveTextContent(A("accounts.code_mode_manual"));
    expect(screen.getByLabelText(/^الرمز\s*\*?$/)).toBeEnabled();
  });

  it("highlights, announces and scrolls to the newly created account and opens its parent", async () => {
    const created = acc({ id: "a9", code: "1103", nameAr: "بنك", nameEn: "Bank", parentId: "a2", isGroup: false, postable: true, hasChildren: false });
    const createAccount = vi.fn().mockResolvedValue(created);
    const list = vi.fn().mockResolvedValueOnce(response([root, current, cash])).mockResolvedValue(response([root, current, cash, created]));
    const scroll = vi.fn();
    Element.prototype.scrollIntoView = scroll;
    render(list, { createAccount });
    await go("#/company/accounts");
    await userEvent.click(within(await screen.findByTestId("account-11")).getByRole("button", { name: A("accounts.add_child") }));
    await userEvent.type(screen.getByLabelText("الاسم بالإنجليزية"), "Bank");
    await userEvent.click(screen.getByRole("button", { name: "حفظ الحساب" }));
    expect(await screen.findByTestId("saved")).toHaveTextContent(`${A("accounts.created")} 1103`);
    const row = await screen.findByTestId("account-1103");
    expect(row).toHaveAttribute("data-new", "true");
    expect(row).toHaveClass("row-new");
    expect(within(row).getByTestId("new-account-badge")).toHaveTextContent(A("accounts.new_badge"));
    await waitFor(() => expect(scroll).toHaveBeenCalled());
    expect(scroll).toHaveBeenCalledTimes(1);
    await waitFor(() => expect(screen.getByTestId("account-1103")).not.toHaveAttribute("data-new"), { timeout: 9000 });   // the highlight fades; it does not recur
    expect(within(screen.getByTestId("account-1103")).queryByTestId("new-account-badge")).not.toBeInTheDocument();
  }, 15000);
});

describe("chart template then classification (QA-21)", () => {
  const applied = async (permissions?: string[]) => {
    const applyChartTemplate = vi.fn().mockResolvedValue({ accounts: [] });
    const list = vi.fn().mockResolvedValueOnce(response([])).mockResolvedValue(response([root]));
    const client = render(list, { applyChartTemplate, saveStatementMapping: vi.fn() }, permissions);
    await go("#/company/accounts");
    await userEvent.click(await screen.findByRole("button", { name: A("accounts.template_apply") }));
    await userEvent.click(within(screen.getByRole("dialog")).getByRole("button", { name: "تطبيق القالب" }));
    await screen.findByTestId("saved");
    return client;
  };
  it("offers to review the suggested classification, saving nothing, and opens the classification screen on request", async () => {
    const client = await applied();
    expect(await screen.findByTestId("offer-classification")).toHaveTextContent(A("accounts.offer_classification"));
    expect(client.saveStatementMapping).not.toHaveBeenCalled();
    await userEvent.click(screen.getByTestId("offer-classification-open"));
    expect(window.location.hash).toBe("#/accounting/statement-mapping");
  });
  it("does not make the offer to a user without the classification permission, and the English text exists", async () => {
    await applied([...ALL_PERMISSIONS, "company.accounts.view"].filter((p) => p !== "company.statementmapping.view"));
    expect(screen.queryByTestId("offer-classification")).not.toBeInTheDocument();
    expect(E("accounts.offer_classification")).toMatch(/nothing is saved/);
  });
});
