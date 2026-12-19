import { WorkspaceLayoutProvider, I18nProvider, PreferenceStoreProvider, PREFERENCE_KEYS, clearWorkspacePreferences, createMemoryPreferenceStore } from "@hasm/ui";
import type { JournalEntry } from "@hasm/api-client";
import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { App } from "./App";
import { catalog } from "./messages";
import { publishInfo } from "./infoPanel/infoStore";
import { ACCOUNTS_PAGE, JOURNAL_PAGE } from "./infoPanel/providers";
import { ALL_PERMISSIONS, signedIn } from "./test-utils";

const base = "JOD";
const account = (over: Record<string, unknown> = {}) => ({ id: "a1", code: "1100", nameAr: "الصندوق", nameEn: "Cash", parentId: "a0", type: "asset", nature: "debit", statement: "balance_sheet", isGroup: false, isActive: true, postable: true, hasChildren: false, currencyPolicy: "base", currencyCode: null, template: null, revision: 1, createdAtUtc: "", updatedAtUtc: "", ...over });
const parent = account({ id: "a0", code: "1000", nameAr: "الأصول المتداولة", nameEn: "Current assets", parentId: null, isGroup: true, postable: false, hasChildren: true });
const accountsResp = { accounts: [parent, account()], templates: [], settings: null, usageChecksImplemented: true, can: { create: false, update: false, activate: false, recode: false, restructure: false, configure: false } };
const header = (over: Record<string, unknown> = {}) => ({ id: "e1", number: "JV-0001", status: "posted", type: "normal", source: "manual", sourceKey: null, entryDate: "2026-11-10", description: "d", branchId: "b1", baseCurrency: base, baseTotal: "100.0000", revision: 3, createdBy: "u1", createdAtUtc: "", updatedAtUtc: "", submittedBy: null, submittedAtUtc: null, postedBy: null, postedAtUtc: null, periodId: "p11", postedInSoftClosedPeriod: false, reversesId: null, adjustsId: null, ...over });
const line = (n: number, accountId: string, debit: string, credit: string) => ({ id: `l${n}`, lineNo: n, accountId, description: null, currency: base, debit, credit, rate: "1", rateId: null, rateOverrideReason: null, baseDebit: debit, baseCredit: credit, branchId: "b1", isRounding: false, reversesLineId: null, allocations: [] });
const entry = (): JournalEntry => ({ entry: header() as never, balanced: true, baseDebitTotal: "123.4560", baseCreditTotal: "123.4560", requiredApprovals: 2, lines: [line(1, "a1", "123.4560", "0"), line(2, "a1", "0", "123.4560")] as never, approvals: [], events: [], plan: [{ stage: 1, required: 1, approved: 1, roleId: null }, { stage: 2, required: 1, approved: 0, roleId: null }] });
const year = { id: "y1", name: "FY2026", startDate: "2026-01-01", endDate: "2026-12-31", periodType: "monthly", timeZone: "UTC", closed: false, closedAtUtc: null, revision: 1, createdAtUtc: "", periods: [{ id: "p11", yearId: "y1", number: 11, startDate: "2026-11-01", endDate: "2026-11-30", status: "open", statusChangedAtUtc: null, revision: 1 }] };

let prefs = createMemoryPreferenceStore();
const client = (perms: string[], over: Record<string, unknown> = {}) => signedIn({
  selectCompany: vi.fn().mockResolvedValue({ companyId: "c1" }),
  listAccounts: vi.fn().mockResolvedValue(accountsResp),
  getJournalEntry: vi.fn().mockResolvedValue(entry()),
  listJournal: vi.fn().mockResolvedValue({ entries: [header()], total: ([header()]).length, can: { create: true, approve: false, post: false, reverse: false, rateOverride: false, postInSoftClosed: false } }),
  listFiscalYears: vi.fn().mockResolvedValue({ years: [year], today: "2026-11-09", closeChecksImplemented: false, can: {} }),
  ...over,
}, [...ALL_PERMISSIONS, ...perms]);
async function enter(hash: string, c: ReturnType<typeof client>) {
  window.location.hash = hash;
  render(<I18nProvider catalog={catalog}><PreferenceStoreProvider store={prefs}><WorkspaceLayoutProvider preferences={prefs}><App client={c} /></WorkspaceLayoutProvider></PreferenceStoreProvider></I18nProvider>);
  await screen.findByTestId("view-menu-button");
}
const choose = async (id: string) => { await userEvent.click(screen.getByTestId("view-menu-button")); await userEvent.click(await screen.findByTestId(`view-menu-${id}`)); };
const checked = async (id: string) => { await userEvent.click(screen.getByTestId("view-menu-button")); const v = screen.getByTestId(`view-menu-${id}`).getAttribute("aria-checked"); await userEvent.keyboard("{Escape}"); return v === "true"; };

beforeEach(() => { prefs = createMemoryPreferenceStore(); localStorage.clear(); window.location.hash = ""; });

describe("Information panel (W2-S2)", () => {
  it("is off by default, makes no request, and the View entry is an unchecked checkbox", async () => {
    const c = client(["company.accounts.view"]);
    await enter("#/company/accounts", c);
    expect(screen.queryByTestId("info-panel")).toBeNull();
    await userEvent.click(screen.getByTestId("view-menu-button"));
    expect(screen.getByTestId("view-menu-info")).toHaveAttribute("role", "menuitemcheckbox");
    expect(screen.getByTestId("view-menu-info")).toHaveAttribute("aria-checked", "false");
  });

  it("chart of accounts: shows the opened account and its parent from the list already loaded, with no extra API call; no tabs for a single panel", async () => {
    const c = client(["company.accounts.view"]);
    await enter("#/company/accounts", c);
    await screen.findByTestId("account-1100");
    await choose("info");
    expect(screen.getByTestId("info-empty")).toBeInTheDocument();
    expect(screen.queryByRole("tablist")).toBeNull();
    expect(screen.getByTestId("workspace-secondary")).toHaveAttribute("aria-label", "لوحة المعلومات");
    const before = { accounts: (c.listAccounts as ReturnType<typeof vi.fn>).mock.calls.length, journal: (c.getJournalEntry as ReturnType<typeof vi.fn>).mock.calls.length, fy: (c.listFiscalYears as ReturnType<typeof vi.fn>).mock.calls.length };
    await userEvent.click(within(screen.getByTestId("account-1100")).getByRole("button", { name: /عرض|تعديل/ }));
    const panel = await screen.findByTestId("info-panel");
    expect(within(panel).getByTestId("info-code")).toHaveTextContent("1100");
    expect(within(panel).getByTestId("info-name")).toHaveTextContent("الصندوق");
    expect(within(panel).getByTestId("info-parent")).toHaveTextContent("1000");
    expect(within(panel).getByTestId("info-kind")).toHaveTextContent("فرعي");
    expect((c.listAccounts as ReturnType<typeof vi.fn>).mock.calls.length).toBe(before.accounts);
    expect((c.getJournalEntry as ReturnType<typeof vi.fn>).mock.calls.length).toBe(before.journal);
    expect((c.listFiscalYears as ReturnType<typeof vi.fn>).mock.calls.length).toBe(before.fy);
  });

  it("shows only the neutral line for a page that has no provider", async () => {
    const c = client(["company.accounts.view"]);
    await enter("#/company/currencies", c);
    await choose("info");
    expect(screen.getByTestId("info-none")).toBeInTheDocument();
    expect(screen.queryByTestId("info-code")).toBeNull();
  });

  it("journal: exact server figures and typed totals, period only with fiscal permission (one existing read)", async () => {
    const c = client(["company.journal.view", "company.fiscalyears.view"]);
    await enter("#/accounting/journal", c);
    await choose("info");
    expect(screen.getByTestId("info-empty")).toBeInTheDocument();
    await userEvent.click(await screen.findByRole("button", { name: "فتح" }));
    const panel = await screen.findByTestId("info-panel");
    await waitFor(() => expect(within(panel).getByTestId("info-period")).toHaveTextContent("FY2026"));
    expect(within(panel).getByTestId("info-status")).toHaveTextContent("مرحّل");
    expect(within(panel).getByTestId("info-number")).toHaveTextContent("JV-0001");
    expect(within(panel).getByTestId("info-base-totals")).toHaveTextContent("123.456 / 123.456 JOD");
    const baseTotals = within(panel).getByTestId("info-base-totals");   // F3b: both amounts carry the shared no-wrap class, the currency code does not
    expect([...baseTotals.querySelectorAll("bdi.money")].map((b) => b.textContent)).toEqual(["123.456", "123.456"]);
    expect(within(panel).getByTestId("info-total-JOD")).toHaveTextContent("123.456");
    // QA-024: a posted entry's totals are not called a draft
    const totals = within(panel).getByTestId("info-draft-totals");
    expect(totals).toHaveTextContent("مرحّل");
    expect(totals).not.toHaveTextContent("مسودة");
    expect(within(panel).getByTestId("info-approval")).toHaveTextContent("2");
    expect(within(panel).getByTestId("info-plan-2")).toHaveTextContent("0/1");
    expect(within(panel).getByTestId("info-balanced")).toBeInTheDocument();
    expect(c.listFiscalYears).toHaveBeenCalledTimes(1);
    expect(c.getJournalEntry).toHaveBeenCalledTimes(1);
  });

  it("journal: no period section and no fiscal request without the fiscal permission", async () => {
    const c = client(["company.journal.view"]);
    await enter("#/accounting/journal", c);
    await choose("info");
    await userEvent.click(await screen.findByRole("button", { name: "فتح" }));
    const panel = await screen.findByTestId("info-panel");
    await within(panel).findByTestId("info-base-totals");
    expect(within(panel).queryByTestId("info-period")).toBeNull();
    expect(c.listFiscalYears).not.toHaveBeenCalled();
  });

  it("shares the region with Learning Mode through the shared Tabs, keyboard accessible, without losing input", async () => {
    const c = client(["company.journal.view", "company.accounts.view"]);
    await enter("#/company/accounts", c);
    await screen.findByTestId("account-1100");
    await choose("learning");
    expect(screen.queryByRole("tablist")).toBeNull();
    await choose("info");
    const tabs = await screen.findAllByRole("tab");
    expect(tabs.map((x) => x.textContent)).toEqual(["وضع التعلّم", "لوحة المعلومات"]);
    expect(screen.getByTestId("workspace-secondary")).toHaveAttribute("aria-label", "أدوات مساحة العمل");
    const search = screen.getByLabelText("بحث بالرمز أو الاسم");
    await userEvent.type(search, "1100");
    tabs[1]!.focus();
    await userEvent.keyboard("{ArrowRight}"); // RTL: ArrowRight moves to the previous tab
    expect(screen.getAllByRole("tab")[0]).toHaveAttribute("aria-selected", "true");
    expect(search).toHaveValue("1100");
    expect(await checked("learning")).toBe(true);
    expect(await checked("info")).toBe(true);
    await choose("learning"); // learning off: info remains, the tabs disappear
    expect(screen.queryByRole("tablist")).toBeNull();
    expect(screen.getByTestId("info-panel")).toBeInTheDocument();
    expect(screen.queryByTestId("learning-panel")).toBeNull();
    await choose("info"); // last panel off: region hidden
    expect(screen.queryByTestId("workspace-secondary")).toBeNull();
  });

  it("is hidden by Focus Mode without being changed, and persists through the preference store", async () => {
    const c = client(["company.accounts.view"]);
    await enter("#/company/accounts", c);
    await choose("info");
    expect(prefs.get(PREFERENCE_KEYS.workspacePanels)).toEqual({ learning: false, info: true });
    await choose("focus");
    expect(screen.queryByTestId("info-panel")).toBeNull();
    expect(await checked("info")).toBe(false);
    await choose("focus");
    expect(screen.getByTestId("info-panel")).toBeInTheDocument();
    clearWorkspacePreferences(prefs);
    expect(prefs.get(PREFERENCE_KEYS.workspacePanels)).toBeUndefined();
  });

  it("restores the choice from a stored value and ignores a malformed one", async () => {
    prefs = createMemoryPreferenceStore({ [PREFERENCE_KEYS.workspacePanels]: { learning: "yes", info: true }, "workspace.layout": { secondary: { visible: true, collapsed: false, size: 320 } } });
    await enter("#/company/accounts", client(["company.accounts.view"]));
    expect(await screen.findByTestId("info-panel")).toBeInTheDocument();
    expect(screen.queryByTestId("learning-panel")).toBeNull();
  });
  it("journal (new entry): the panel's typed totals are the screen's own footer figures, updated as the user types, and no request is made for them", async () => {
    const c = client(["company.journal.view", "company.fiscalyears.view"], { getCurrencies: vi.fn().mockResolvedValue({ currencies: [{ code: "JOD", nameEn: "Jordanian Dinar", minorUnits: 3, isBase: true, enabled: true, revision: 1 }], baseCurrency: "JOD", baseCurrencySelected: true, baseCurrencyLock: { locked: false, checksImplemented: false, unimplementedDomains: [] } }) });
    await enter("#/accounting/journal", c);
    await choose("info");
    await userEvent.click(await screen.findByRole("button", { name: "قيد جديد" }));
    const grid = await screen.findByTestId("jrn-lines");
    await userEvent.type(screen.getAllByLabelText("مدين")[0]!, "1234.5");
    await userEvent.type(screen.getAllByLabelText("دائن")[1]!, "0.25");
    const panel = screen.getByTestId("info-panel");
    const footer = within(grid).getByTestId("jrn-total-JOD");
    const row = within(panel).getByTestId("info-total-JOD");
    expect(row.textContent!.replace(/^\s*JOD/, "")).toBe(footer.textContent!.replace(/^[^0-9]*JOD/, ""));
    expect(row).toHaveTextContent("1,234.500"); // JOD has 3 minor units (central number policy), not the raw 4 decimals
    expect(row).toHaveTextContent("0.250");
    expect(within(panel).queryByTestId("info-server-totals")).toBeNull(); // nothing from the server for an unsaved entry
    expect(c.listFiscalYears).not.toHaveBeenCalled();
    expect(c.getJournalEntry).not.toHaveBeenCalled();
  });
  it("chart: the panel follows the account open in the editor view and clears when the editor returns to the list", async () => {
    const can = { create: false, update: true, activate: true, recode: false, restructure: false, configure: false };
    const inactive = { ...accountsResp, can, accounts: [parent, account({ isActive: false, revision: 2 })] };
    const listAccounts = vi.fn().mockResolvedValueOnce({ ...accountsResp, can }).mockResolvedValue(inactive);
    const c = client(["company.accounts.view"], { listAccounts, deactivateAccount: vi.fn().mockResolvedValue(account({ isActive: false })), getCurrencies: vi.fn().mockResolvedValue({ currencies: [], baseCurrency: null, baseCurrencySelected: false, baseCurrencyLock: { locked: false, checksImplemented: false, unimplementedDomains: [] } }) });
    await enter("#/company/accounts", c);
    await screen.findByTestId("account-1100");
    await choose("info");
    const row = screen.getByTestId("account-1100");
    await userEvent.click(within(row).getByRole("button", { name: "تعديل" }));
    expect(await screen.findByTestId("info-status")).toHaveTextContent("نشط");
    expect(screen.queryByTestId("account-1100")).toBeNull();   // Editor View: the list is not shown under the editor
    await userEvent.click(screen.getByTestId("account-back"));
    expect(await screen.findByTestId("info-empty")).toBeInTheDocument();
  });

  it("journal: leaving the entry back to the list clears the panel (no stale entry)", async () => {
    const c = client(["company.journal.view"]);
    await enter("#/accounting/journal", c);
    await choose("info");
    await userEvent.click(await screen.findByRole("button", { name: "فتح" }));
    await screen.findByTestId("info-base-totals");
    await userEvent.click(screen.getByRole("button", { name: "رجوع إلى القائمة" }));
    expect(await screen.findByTestId("info-empty")).toBeInTheDocument();
    expect(screen.queryByTestId("info-base-totals")).toBeNull();
  });

  it("permission gate: a published snapshot is never rendered for a page whose permission the user lacks", async () => {
    const c = client([]); // no journal grant: the route itself is refused
    await enter("#/accounting/journal", c);
    await choose("info");
    act(() => publishInfo(JOURNAL_PAGE, { entry: entry(), baseCurrency: base, entryDate: "2026-11-10", draftTotals: [{ currency: base, debit: "1.0000", credit: "1.0000" }] }));
    expect(screen.getByTestId("info-none")).toBeInTheDocument();
    expect(screen.queryByTestId("info-base-totals")).toBeNull();
    expect(screen.queryByTestId("info-status")).toBeNull();
    act(() => publishInfo(JOURNAL_PAGE, null));
  });

  it("branch-scoped journal grant (any-scope path): the panel works for a user with company.journal.view only in a branch", async () => {
    const c = client([], { accessMe: vi.fn().mockResolvedValue({ companyId: "c1", grants: [{ roleId: "r", scope: "company", scopeId: null, permissions: ALL_PERMISSIONS }, { roleId: "r2", scope: "branch", scopeId: "b1", permissions: ["company.journal.view"] }] }) });
    await enter("#/accounting/journal", c);
    await choose("info");
    await userEvent.click(await screen.findByRole("button", { name: "فتح" }));
    expect(await screen.findByTestId("info-base-totals")).toHaveTextContent("123.456 / 123.456 JOD");
    expect(c.listFiscalYears).not.toHaveBeenCalled(); // no fiscal permission in any scope: no read
  });

  it("a snapshot published for another page is never shown on this route", async () => {
    const c = client(["company.journal.view", "company.accounts.view"]);
    await enter("#/accounting/journal", c);
    await choose("info");
    act(() => publishInfo(ACCOUNTS_PAGE, { account: account(), parent: null }));
    expect(screen.getByTestId("info-empty")).toBeInTheDocument();
    expect(screen.queryByTestId("info-code")).toBeNull();
    act(() => publishInfo(ACCOUNTS_PAGE, null));
  });

  it("upgrade path: a stored visible secondary region with no recorded panel choice shows Learning Mode (no Information panel, no tabs)", async () => {
    prefs = createMemoryPreferenceStore({ "workspace.layout": { secondary: { visible: true, collapsed: false, size: 320 } }, "learning.mode": true });   // Learning Mode is the user's own opt-in since slice 6a (D-368)
    await enter("#/company/accounts", client(["company.accounts.view"]));
    expect(await screen.findByTestId("learning-panel")).toBeInTheDocument();
    expect(screen.queryByTestId("info-panel")).toBeNull();
    expect(screen.queryByRole("tablist")).toBeNull();
    expect(await checked("learning")).toBe(true);
    expect(await checked("info")).toBe(false);
  });
});
