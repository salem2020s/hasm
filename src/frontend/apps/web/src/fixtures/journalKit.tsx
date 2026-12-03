import type { Account, JournalEntry, JournalHeader, JournalListResponse } from "@hasm/api-client";
import { I18nProvider, PreferenceStoreProvider, WorkspaceLayoutProvider, createMemoryPreferenceStore } from "@hasm/ui";
import { fireEvent, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { vi } from "vitest";
import { App } from "../App";
import { catalog } from "../messages";
import { ALL_PERMISSIONS, chooseOption, signedIn } from "../test-utils";
import { seed, type Combo } from "./learningKit";

/** Shared fixtures of the journal pilot tests (UI slice 7b): a signed-in app with one company, the journal screen, and the learning preferences of one combination. */
export const A = (k: string) => catalog.ar[k]!;
export const E = (k: string) => catalog.en[k]!;

const acc = (id: string, code: string, nameAr: string, nameEn: string): Account =>
  ({ id, code, nameAr, nameEn, parentId: null, type: "asset", nature: "debit", statement: "balance_sheet", isGroup: false, isActive: true, postable: true, hasChildren: false, currencyPolicy: "any", currencyCode: null, template: null, revision: 1, createdAtUtc: "", updatedAtUtc: "" }) as unknown as Account;
export const ACCOUNTS = [acc("a1", "5101", "مصروف الإيجار", "Rent expenses"), acc("a2", "1101", "الصندوق", "Cash")];

export const header = (over: Partial<JournalHeader> = {}): JournalHeader => ({
  id: "j1", number: null, status: "draft", type: "normal", source: "manual", sourceKey: null, entryDate: "2026-03-10", description: "Rent", branchId: "b1", baseCurrency: "JOD", baseTotal: "100.0000",
  revision: 3, createdBy: "u1", createdAtUtc: "2026-03-10T00:00:00Z", updatedAtUtc: "2026-03-10T00:00:00Z", submittedBy: null, submittedAtUtc: null, postedBy: null, postedAtUtc: null,
  periodId: null, postedInSoftClosedPeriod: false, reversesId: null, adjustsId: null, ...over,
});
export const jline = (over: Record<string, unknown> = {}) => ({
  id: "l1", lineNo: 1, accountId: "a1", description: null, currency: "JOD", debit: "100.0000", credit: "0.0000", rate: "1.0000000000", rateId: null, rateOverrideReason: null,
  baseDebit: "100.0000", baseCredit: "0.0000", branchId: "b1", isRounding: false, reversesLineId: null, allocations: [], ...over,
});
export const savedEntry = (revision: number, status: JournalHeader["status"] = "draft", id = "j1"): JournalEntry => ({
  entry: header({ id, status, revision }), balanced: true, baseDebitTotal: "100.0000", baseCreditTotal: "100.0000", requiredApprovals: 1,
  lines: [jline(), jline({ id: "l2", lineNo: 2, accountId: "a2", debit: "0.0000", credit: "100.0000", baseDebit: "0.0000", baseCredit: "100.0000" })], approvals: [], events: [],
});

export const JOURNAL_PERMS = [...ALL_PERMISSIONS, "company.journal.view", "company.journal.create", "company.currencies.view", "company.costcenters.view", "company.accounts.view"];
export const jcan = (over: Partial<JournalListResponse["can"]> = {}): JournalListResponse["can"] => ({ create: true, approve: false, post: false, reverse: false, rateOverride: false, postInSoftClosed: false, ...over });

export function journalClient(extra: Record<string, unknown> = {}, opts: { existing?: JournalEntry | null; can?: JournalListResponse["can"] } = {}) {
  const existing = opts.existing ?? null;
  return signedIn({
    listJournal: vi.fn().mockResolvedValue({ entries: existing ? [existing.entry] : [], total: (existing ? [existing.entry] : []).length, can: opts.can ?? jcan() } satisfies JournalListResponse),
    getJournalEntry: vi.fn().mockResolvedValue(existing ?? savedEntry(1)),
    listAccounts: vi.fn().mockResolvedValue({ accounts: ACCOUNTS, settings: null, templates: [], usageChecksImplemented: true, can: {} }),
    getCurrencies: vi.fn().mockResolvedValue({ currencies: [{ code: "JOD", nameEn: "Dinar", minorUnits: 3, isBase: true, enabled: true, revision: 1 }], baseCurrency: "JOD", baseCurrencySelected: true, baseCurrencyLock: { locked: false, checksImplemented: true, unimplementedDomains: [] } }),
    listBranches: vi.fn().mockResolvedValue({ branches: [{ id: "b1", code: "MAIN", nameAr: "الرئيسي", nameEn: "Main", isActive: true, isMain: true }], limit: null, everCreated: null, can: { create: false, activate: false, designate: false, update: [] } }),
    listAllocatableCostCenters: vi.fn().mockResolvedValue({ costCenters: [] }),
    createJournalEntry: vi.fn().mockResolvedValue(savedEntry(1)),
    updateJournalEntry: vi.fn().mockResolvedValue(savedEntry(4)),
    ...extra,
  }, JOURNAL_PERMS);
}

export function mountApp(client: ReturnType<typeof journalClient>, combo: Partial<Combo> = {}) {
  const store = createMemoryPreferenceStore(seed(combo));
  return render(<I18nProvider catalog={catalog}><PreferenceStoreProvider store={store}><WorkspaceLayoutProvider><App client={client} /></WorkspaceLayoutProvider></PreferenceStoreProvider></I18nProvider>);
}

export const go = async (hash: string) => {
  await screen.findByTestId("company-name");
  window.location.hash = hash;
  fireEvent(window, new HashChangeEvent("hashchange"));
};
export const toEnglish = () => fireEvent.click(screen.getByRole("button", { name: "English" }));
export const openNew = async (label = A("jrn.new")) => { await go("#/accounting/journal"); await userEvent.click(await screen.findByRole("button", { name: label })); await screen.findByTestId("jrn-lines"); };
export const openExisting = async () => { await go("#/accounting/journal"); await userEvent.click((await screen.findByTestId("jrn-row-j1")).querySelector("button") as HTMLElement); await screen.findByTestId("jrn-lines"); };
/** Opens the shared secondary region (Learning panel) from the View menu, as a user does. */
export const openPanel = async () => { await userEvent.click(screen.getByTestId("view-menu-button")); await userEvent.click(await screen.findByTestId("view-menu-learning")); };

/** The user's own actions on a new entry, in the form (the same calls a person makes: type, choose, tab away). Labels are the Arabic ones unless `en`. */
export const L = (en: boolean) => (en ? E : A);
export async function fillDate(value = "2026-03-11") { fireEvent.change(document.getElementById("jrn-date") as HTMLInputElement, { target: { value } }); }
export async function fillDescription(text = "Office rent paid for November 2026") { const f = document.getElementById("jrn-desc") as HTMLInputElement; await userEvent.click(f); if (text) await userEvent.type(f, text); await userEvent.tab(); }
export async function pickAccount(index: number, text: string, en = false) { await chooseOption(screen.getAllByRole("combobox", { name: L(en)("jrn.account") })[index]!, text); }
export async function typeAmount(side: "debit" | "credit", index: number, value: string, en = false, blur = true) { const f = screen.getAllByLabelText(L(en)(side === "debit" ? "jrn.debit" : "jrn.credit"))[index]!; await userEvent.type(f, value); if (blur) await userEvent.tab(); }
export const clickSave = async (en = false) => { await userEvent.click(screen.getByRole("button", { name: L(en)("jrn.save_draft") })); };
