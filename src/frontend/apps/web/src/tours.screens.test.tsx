import type { Account, AccountsResponse, JournalEntry, JournalHeader, JournalListResponse } from "@hasm/api-client";
import { fireEvent, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { readFileSync, readdirSync } from "node:fs";
import { join } from "node:path";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { FEATURES, PAGES } from "./learning";
import { TOUR_PAGE_IDS } from "./learning/registry";
import { TOURS, TOUR_TARGETS } from "./learning/tours";
import { ALL_PERMISSIONS, renderApp, signedIn } from "./test-utils";

/** W4-S2: the two approved walkthroughs on the real screens. Content checks, anchors rendered on the screens, the full tour in Arabic and English, permission-reduced grants and A17 (no mutation). */
const go = async (hash: string) => {
  await screen.findByTestId("company-name");
  window.location.hash = hash;
  fireEvent(window, new HashChangeEvent("hashchange"));
};
beforeEach(() => { localStorage.clear(); window.location.hash = ""; });

const KNOWN_PERMISSIONS = new Set(["company.journal.create", "company.journal.post", "company.accounts.create"]);

describe("tour content (W4-S2, A29 checks)", () => {
  it("bundles exactly the two approved tours with unique ids", () => {
    expect(TOURS.map((t) => t.id)).toEqual(["journal-entry", "add-account"]);
    expect(new Set(TOURS.map((t) => t.id)).size).toBe(TOURS.length);
  });
  it("the static list of pages with a walkthrough (the Help entry is offered from it without loading any tour content) equals the pages of the real tours", () => {
    expect([...TOUR_PAGE_IDS].sort()).toEqual([...new Set(TOURS.map((t) => t.pageId))].sort());
  });
  it("every tour points at an implemented feature and a registered page, with sources and a content version", () => {
    for (const t of TOURS) {
      const f = FEATURES.find((x) => x.id === t.featureId);
      expect(f?.implemented, t.id).toBe(true);
      expect(f?.pageIds, t.id).toContain(t.pageId);
      expect(PAGES.some((p) => p.id === t.pageId), t.id).toBe(true);
      expect(t.sources.length, t.id).toBeGreaterThan(0);
      expect(t.contentVersion).toBeGreaterThanOrEqual(1);
      expect(t.appliesFrom).toMatch(/^\d+\.\d+\.\d+$/);
    }
  });
  it("every step has Arabic and English title and body (no HTML), a registered target used once per tour, and a known permission", () => {
    for (const t of TOURS) {
      for (const lang of ["ar", "en"] as const) expect(t.title[lang].trim().length, t.id).toBeGreaterThan(0);
      const seen = new Set<string>();
      for (const s of t.steps) {
        expect((TOUR_TARGETS as readonly string[]).includes(s.target), `${t.id}.${s.target} registered`).toBe(true);
        expect(seen.has(s.target), `${t.id}.${s.target} duplicate`).toBe(false);
        seen.add(s.target);
        for (const lang of ["ar", "en"] as const) {
          for (const v of [s.title[lang], s.body[lang]]) { expect(v.trim().length, `${t.id}.${s.target}.${lang}`).toBeGreaterThan(0); expect(v, `${t.id}.${s.target}.${lang}`).not.toMatch(/[<>]/); }
        }
        if (s.requiresPermission) expect(KNOWN_PERMISSIONS.has(s.requiresPermission), s.requiresPermission).toBe(true);
      }
    }
  });
  it("every registered target is used by a tour and carried by a data-tour attribute in the screen sources", () => {
    const used = new Set(TOURS.flatMap((t) => t.steps.map((s) => s.target)));
    expect([...used].sort()).toEqual([...TOUR_TARGETS].sort());
    const src = [join("pages", "Journal.tsx"), join("pages", "ChartOfAccounts.tsx")].map((f) => readFileSync(join(__dirname, f), "utf8")).join("\n");
    for (const id of TOUR_TARGETS) expect(src.includes(`"${id}"`), id).toBe(true);
  });
  it("only the two screens carry data-tour anchors outside the engine", () => {
    const files = readdirSync(join(__dirname, "pages")).filter((f) => f.endsWith(".tsx") && readFileSync(join(__dirname, "pages", f), "utf8").includes("data-tour"));
    expect(files.sort()).toEqual(["ChartOfAccounts.tsx", "Journal.tsx"]);
  });
});

// ------------------------------------------------------------------------------------------------------------------------------ journal
const header = (over: Partial<JournalHeader> = {}): JournalHeader => ({
  id: "j1", number: null, status: "draft", type: "normal", source: "manual", sourceKey: null, entryDate: "2026-03-10", description: "Rent", branchId: "b1", baseCurrency: "JOD", baseTotal: "100.0000",
  revision: 1, createdBy: "u1", createdAtUtc: "2026-03-10T00:00:00Z", updatedAtUtc: "2026-03-10T00:00:00Z", submittedBy: null, submittedAtUtc: null, postedBy: null, postedAtUtc: null,
  periodId: null, postedInSoftClosedPeriod: false, reversesId: null, adjustsId: null, ...over,
});
const line = (over: Record<string, unknown> = {}) => ({
  id: "l1", lineNo: 1, accountId: "a1", description: null, currency: "JOD", debit: "100.0000", credit: "0.0000", rate: "1.0000000000", rateId: null, rateOverrideReason: null,
  baseDebit: "100.0000", baseCredit: "0.0000", branchId: "b1", isRounding: false, reversesLineId: null, allocations: [], ...over,
});
const entry = (status: JournalHeader["status"]): JournalEntry => ({
  entry: header({ status }), balanced: true, baseDebitTotal: "100.0000", baseCreditTotal: "100.0000", requiredApprovals: 1,
  lines: [line(), line({ id: "l2", lineNo: 2, accountId: "a2", debit: "0.0000", credit: "100.0000", baseDebit: "0.0000", baseCredit: "100.0000" })], approvals: [], events: [],
});
const acc = (over: Partial<Account> = {}): Account => ({
  id: "a1", code: "1101", nameAr: "الصندوق", nameEn: "Cash", parentId: null, type: "asset", nature: "debit", statement: "balance_sheet", isGroup: false, isActive: true, postable: true, hasChildren: false,
  currencyPolicy: "any", currencyCode: null, template: null, revision: 1, createdAtUtc: "", updatedAtUtc: "", ...over,
});
const accounts: Account[] = [acc(), acc({ id: "a2", code: "4101", nameAr: "المبيعات", nameEn: "Sales", type: "revenue", nature: "credit", statement: "profit_and_loss" })];
const jcan = (over: Partial<JournalListResponse["can"]> = {}): JournalListResponse["can"] => ({ create: true, approve: true, post: true, reverse: true, rateOverride: false, postInSoftClosed: false, ...over });
const JOURNAL_PERMS = [...ALL_PERMISSIONS, "company.journal.view", "company.journal.create", "company.journal.post", "company.currencies.view", "company.costcenters.view", "company.accounts.view"];

const journalClient = (current: JournalEntry | null, can = jcan(), perms = JOURNAL_PERMS) => {
  const client = signedIn({
    listJournal: vi.fn().mockResolvedValue({ entries: current ? [current.entry] : [], total: (current ? [current.entry] : []).length, can } satisfies JournalListResponse),
    getJournalEntry: vi.fn().mockResolvedValue(current),
    listAccounts: vi.fn().mockResolvedValue({ accounts, settings: null, templates: [], usageChecksImplemented: true, can: {} }),
    getCurrencies: vi.fn().mockResolvedValue({ currencies: [{ code: "JOD", nameEn: "Dinar", minorUnits: 3, isBase: true, enabled: true, revision: 1 }], baseCurrency: "JOD", baseCurrencySelected: true, baseCurrencyLock: { locked: false, checksImplemented: true, unimplementedDomains: [] } }),
    listBranches: vi.fn().mockResolvedValue({ branches: [{ id: "b1", code: "MAIN", nameAr: "الرئيسي", nameEn: "Main", isActive: true, isMain: true }], limit: null, everCreated: null, can: { create: false, activate: false, designate: false, update: [] } }),
    listAllocatableCostCenters: vi.fn().mockResolvedValue({ costCenters: [] }),
    createJournalEntry: vi.fn(), updateJournalEntry: vi.fn(), submitJournalEntry: vi.fn(), withdrawJournalEntry: vi.fn(), cancelJournalEntry: vi.fn(),
    decideJournalEntry: vi.fn(), postJournalEntry: vi.fn(), reverseJournalEntry: vi.fn(),
  }, perms);
  renderApp(client);
  return client;
};
const MUTATIONS = ["createJournalEntry", "updateJournalEntry", "submitJournalEntry", "withdrawJournalEntry", "cancelJournalEntry", "decideJournalEntry", "postJournalEntry", "reverseJournalEntry"] as const;
const anchors = () => [...document.querySelectorAll("[data-tour]")].map((e) => e.getAttribute("data-tour")!).sort();
const openEntry = async () => { await go("#/accounting/journal"); await userEvent.click(await (await screen.findByTestId("jrn-row-j1")).querySelector("button") as HTMLElement); };
const startTour = async (id: string) => { await userEvent.click(await screen.findByTestId("help-menu-button")); await userEvent.click(await screen.findByTestId(`help-tour-${id}`)); return screen.findByTestId("tour-popover"); };
const titles = async () => {
  const out: string[] = [];
  for (let i = 0; i < 20; i++) {
    const pop = screen.queryByTestId("tour-popover");
    if (!pop) break;
    out.push(pop.querySelector("h2")!.textContent!);
    await userEvent.click(pop.querySelector("button.primary") as HTMLElement);   // the user's own click on Next / Finish; the tour never clicks anything itself
  }
  return out;
};

describe("journal walkthrough on the real screen", () => {
  it("renders its anchors: New on the list, and the entry-form anchors on a new entry", async () => {
    journalClient(null);
    await go("#/accounting/journal");
    await screen.findByTestId("jrn-empty");
    expect(anchors()).toEqual(["journal.new"]);
    await userEvent.click(screen.getByRole("button", { name: "قيد جديد" }));
    await screen.findByTestId("jrn-lines");
    // the four guided-procedure anchors (ASSIST_TARGETS, slice 7b) sit beside the walkthrough anchors
    expect(anchors()).toEqual(["journal.add-line", "journal.date", "journal.description", "journal.difference", "journal.line-account", "journal.line-credit", "journal.line-debit", "journal.lines", "journal.save-draft"]);
  });

  it("renders the balance and Submit anchors on a draft and the Post anchor only on an approved entry", async () => {
    journalClient(entry("draft"));
    await openEntry();
    await screen.findByTestId("jrn-balance");
    expect(anchors()).toContain("journal.balance"); expect(anchors()).toContain("journal.submit"); expect(anchors()).not.toContain("journal.post");
  });

  it("walks the whole tour on an approved entry in Arabic, in order, without any mutation (A17), then ends with the Help button focused", async () => {
    const client = journalClient(entry("approved"));
    const fetchSpy = vi.spyOn(globalThis, "fetch");
    await openEntry();
    await screen.findByTestId("jrn-balance");
    const first = await startTour("journal-entry");
    expect(first).toHaveAttribute("aria-modal", "false");
    expect(first.querySelector("h2")).toHaveTextContent("التاريخ");
    await userEvent.keyboard("{ArrowLeft}");                   // Arabic: ArrowLeft is Next
    expect(screen.getByTestId("tour-popover").querySelector("h2")).toHaveTextContent("البيان");
    await userEvent.click(screen.getByRole("button", { name: "التالي" }));   // سطور القيد
    await userEvent.click(screen.getByRole("button", { name: "التالي" }));   // إضافة سطر is skipped when the entry is approved (not editable): the balance indicator follows
    expect(screen.getByTestId("tour-popover").querySelector("h2")).toHaveTextContent("مؤشر التوازن");
    await userEvent.click(screen.getByRole("button", { name: "التالي" }));
    const post = screen.getByTestId("tour-popover");
    expect(post.querySelector("h2")).toHaveTextContent("الترحيل");
    expect(post).toHaveTextContent("الجولة تشير إليه فقط ولا تضغطه");
    await userEvent.click(screen.getByRole("button", { name: "إنهاء" }));
    await waitFor(() => expect(screen.queryByTestId("tour-popover")).toBeNull());
    for (const m of MUTATIONS) expect(client[m], m).not.toHaveBeenCalled();
    expect(fetchSpy.mock.calls.filter(([, init]) => init?.method && init.method !== "GET")).toEqual([]);
    await waitFor(() => expect(screen.getByTestId("help-menu-button")).toHaveFocus());
  });

  it("shows the same tour in English with LTR text and mirrored arrow keys", async () => {
    journalClient(entry("approved"));
    await openEntry();
    await screen.findByTestId("jrn-balance");
    fireEvent.click(screen.getByRole("button", { name: "English" }));
    const pop = await startTour("journal-entry");
    expect(pop).toHaveAttribute("dir", "ltr");
    expect(pop.querySelector("h2")).toHaveTextContent("Date");
    await userEvent.keyboard("{ArrowRight}");                  // English: ArrowRight is Next
    expect(screen.getByTestId("tour-popover").querySelector("h2")).toHaveTextContent("Description");
    await userEvent.keyboard("{Escape}");
    await waitFor(() => expect(screen.queryByTestId("tour-popover")).toBeNull());
  });

  it("skips the Post step for a user without the post permission (A30) and the page tour is not offered without view permission", async () => {
    journalClient(entry("approved"), jcan({ post: false }), JOURNAL_PERMS.filter((p) => p !== "company.journal.post"));
    await openEntry();
    await screen.findByTestId("jrn-balance");
    await startTour("journal-entry");
    const seen = await titles();
    expect(seen).toEqual(["التاريخ", "البيان", "سطور القيد", "مؤشر التوازن"]);   // the Post step is skipped; Add line is not on an approved entry
  });

  it("starts on the list, and when the user clicks New entry the form steps follow instead of the tour ending", async () => {
    journalClient(null);
    await go("#/accounting/journal");
    await screen.findByTestId("jrn-empty");
    fireEvent.click(screen.getByRole("button", { name: "English" }));
    await startTour("journal-entry");
    expect(screen.getByTestId("tour-counter")).toHaveTextContent("Step 1 of 1");
    await userEvent.click(screen.getByRole("button", { name: "New entry" }));
    await screen.findByTestId("jrn-lines");
    await waitFor(() => expect(screen.getByTestId("tour-popover").querySelector("h2")).toHaveTextContent("Date"));
    expect(screen.getByTestId("tour-counter")).toHaveTextContent("Step 1 of 5");
    await userEvent.keyboard("{Escape}");
  });

  it("offers no journal tour to a user who cannot create entries on a list with nothing to point at", async () => {
    journalClient(null, jcan({ create: false }), JOURNAL_PERMS.filter((p) => p !== "company.journal.create" && p !== "company.journal.post"));
    await go("#/accounting/journal");
    await screen.findByTestId("jrn-empty");
    // The tour content is lazy (slice 6a): the Help entry is offered on a page that has a walkthrough and, once asked, says that none can be shown here.
    await userEvent.click(await screen.findByTestId("help-menu-button"));
    expect(await screen.findByTestId("help-menu-none")).toBeInTheDocument();
    expect(screen.queryByTestId("tour-offer")).toBeNull();
  });

  it("offers nothing on a page that has no tour", async () => {
    journalClient(null);
    await go("#/company/currencies");
    expect(screen.queryByTestId("help-menu-button")).toBeNull();
    expect(screen.queryByTestId("tour-offer")).toBeNull();
  });
});

// ------------------------------------------------------------------------------------------------------------------------------ chart of accounts
const ALL = { create: true, update: true, activate: true, recode: true, restructure: true, configure: true };
const coaClient = (can = ALL, perms = [...ALL_PERMISSIONS, "company.accounts.view", "company.accounts.create"]) => {
  const client = signedIn({
    listAccounts: vi.fn().mockResolvedValue({
      accounts: [acc({ id: "g1", code: "1", nameAr: "الأصول", nameEn: "Assets", isGroup: true, postable: false, hasChildren: true })], settings: { segmentWidth: 2, autoCodes: true, revision: 0, configured: false },
      templates: [], usageChecksImplemented: false, can,
    } satisfies AccountsResponse),
    getCurrencies: vi.fn().mockResolvedValue({ currencies: [{ code: "SAR", nameEn: "Riyal", minorUnits: 2, isBase: true, enabled: true, revision: 1 }], baseCurrency: "SAR", baseCurrencySelected: true, baseCurrencyLock: { locked: false, checksImplemented: true, unimplementedDomains: [] } }),
    createAccount: vi.fn(), updateAccount: vi.fn(),
  }, perms);
  renderApp(client);
  return client;
};

describe("add-account walkthrough on the real screen", () => {
  it("shows New on the list and every form anchor on the new-account form", async () => {
    coaClient();
    await go("#/company/accounts");
    await screen.findByTestId("account-1");
    expect(anchors()).toEqual(["account.new"]);
    await userEvent.click(screen.getByRole("button", { name: "حساب جديد" }));
    await screen.findByTestId("code-mode");
    // Editor View (UI slice 8): the editor replaces the list, so the list-only New anchor is gone while the form is open
    expect(anchors()).toEqual(["account.code", "account.currency-policy", "account.group", "account.name-ar", "account.name-en", "account.nature", "account.parent", "account.save", "account.type"]);
  });

  it("walks the whole form tour in English without creating anything (A17)", async () => {
    const client = coaClient();
    const fetchSpy = vi.spyOn(globalThis, "fetch");
    await go("#/company/accounts");
    await screen.findByTestId("account-1");
    await userEvent.click(screen.getByRole("button", { name: "حساب جديد" }));
    await screen.findByTestId("code-mode");
    fireEvent.click(screen.getByRole("button", { name: "English" }));
    await startTour("add-account");
    const seen = await titles();
    expect(seen).toEqual(["Code", "Name (Arabic)", "Name (English)", "Parent account", "Type", "Normal balance", "Group or postable", "Currency policy", "Save account"]);
    expect(client.createAccount).not.toHaveBeenCalled();
    expect(client.updateAccount).not.toHaveBeenCalled();
    expect(fetchSpy.mock.calls.filter(([, init]) => init?.method && init.method !== "GET")).toEqual([]);
  });

  it("offers no tour at all (no Help entry, no banner) to a user who cannot create accounts, and carries no New anchor", async () => {
    coaClient({ ...ALL, create: false }, [...ALL_PERMISSIONS, "company.accounts.view"]);
    await go("#/company/accounts");
    await screen.findByTestId("account-1");
    expect(anchors()).toEqual([]);
    await userEvent.click(await screen.findByTestId("help-menu-button"));
    expect(await screen.findByTestId("help-menu-none")).toBeInTheDocument();
    expect(screen.queryByTestId("tour-offer")).toBeNull();
  });

  it("starts on the list with one step, and when the user follows it and opens the form the form steps follow (the tour is not ended or dismissed)", async () => {
    coaClient();
    await go("#/company/accounts");
    await screen.findByTestId("account-1");
    fireEvent.click(screen.getByRole("button", { name: "English" }));
    await startTour("add-account");
    expect(screen.getByTestId("tour-counter")).toHaveTextContent("Step 1 of 1");
    await userEvent.click(screen.getByRole("button", { name: "New account" }));
    await screen.findByTestId("code-mode");
    await waitFor(() => expect(screen.getByTestId("tour-counter")).toHaveTextContent("Step 1 of 9"));
    expect(screen.getByTestId("tour-popover").querySelector("h2")).toHaveTextContent("Code");
    await userEvent.click(screen.getByRole("button", { name: "Next" }));
    expect(screen.getByTestId("tour-popover").querySelector("h2")).toHaveTextContent("Name (Arabic)");
    await userEvent.keyboard("{Escape}");
    await userEvent.click(screen.getByTestId("help-menu-button"));
    expect(await screen.findByRole("menuitem", { name: /Restart walkthrough/ })).toBeInTheDocument();   // dismissed only now, by the user's Escape
  });

  it("puts no form anchor on the edit form (only the new-account form carries them)", async () => {
    coaClient();
    await go("#/company/accounts");
    await screen.findByTestId("account-1");
    await userEvent.click(screen.getAllByRole("button", { name: "تعديل" })[0]!);
    await waitFor(() => expect(document.querySelector("#ac-nameAr")).not.toBeNull());
    expect(anchors().filter((a) => a !== "account.new")).toEqual([]);
  });
});
