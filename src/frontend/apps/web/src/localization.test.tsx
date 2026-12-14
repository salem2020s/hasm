import type { Account, JournalEntry, JournalHeader } from "@hasm/api-client";
import { fireEvent, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { formatDateTime } from "./format";
import { journalEventDetail } from "./journalEventDetail";
import { catalog } from "./messages";
import { ALL_PERMISSIONS, apiError, chooseOption, renderApp, signedIn } from "./test-utils";

// QA-12: language switch without restart, structured localization of generated text, one date format.
const go = async (hash: string) => {
  await screen.findByTestId("company-name");
  window.location.hash = hash;
  fireEvent(window, new HashChangeEvent("hashchange"));
};
beforeEach(() => { localStorage.clear(); window.location.hash = ""; });
const toEnglish = () => fireEvent.click(screen.getByRole("button", { name: "English" }));

// ---------------------------------------------------------------------------------------------- journal history (defect 2, 4)
const header = (over: Partial<JournalHeader> = {}): JournalHeader => ({
  id: "j1", number: null, status: "draft", type: "normal", source: "manual", sourceKey: null, entryDate: "2026-03-10", description: "Rent", branchId: "b1", baseCurrency: "JOD", baseTotal: "100.0000",
  revision: 1, createdBy: "u1", createdAtUtc: "2026-03-10T00:00:00Z", updatedAtUtc: "2026-03-10T00:00:00Z", submittedBy: null, submittedAtUtc: null, postedBy: null, postedAtUtc: null,
  periodId: null, postedInSoftClosedPeriod: false, reversesId: null, adjustsId: null, ...over,
});
const ln = (id: string, no: number, account: string, debit: string, credit: string) => ({
  id, lineNo: no, accountId: account, description: null, currency: "JOD", debit, credit, rate: "1.0000000000", rateId: null, rateOverrideReason: null,
  baseDebit: debit, baseCredit: credit, branchId: "b1", isRounding: false, reversesLineId: null, allocations: [],
});
const accounts = [
  { id: "a1", code: "1101", nameAr: "الصندوق", nameEn: "Cash", parentId: null, type: "asset", nature: "debit", statement: "balance_sheet", isGroup: false, isActive: true, postable: true, hasChildren: false, currencyPolicy: "any", currencyCode: null, template: null, revision: 1, createdAtUtc: "", updatedAtUtc: "" },
  { id: "a2", code: "4101", nameAr: "المبيعات", nameEn: "Sales", parentId: null, type: "revenue", nature: "credit", statement: "profit_and_loss", isGroup: false, isActive: true, postable: true, hasChildren: false, currencyPolicy: "any", currencyCode: null, template: null, revision: 1, createdAtUtc: "", updatedAtUtc: "" },
] as unknown as Account[];
const events = [
  { id: 1, kind: "Created", actor: "u1", atUtc: "2026-03-10T20:30:00Z", revision: 1, detail: "2 lines" },
  { id: 2, kind: "Submitted", actor: "u1", atUtc: "2026-03-10T21:31:00Z", revision: 1, detail: "approved: no approval required" },
  { id: 3, kind: "Rejected", actor: "u1", atUtc: "2026-03-10T21:32:00Z", revision: 2, detail: "approved: because I say so" },
];
const entry = (status: JournalHeader["status"]): JournalEntry => ({
  entry: header({ status }), balanced: true, baseDebitTotal: "100.0000", baseCreditTotal: "100.0000", requiredApprovals: 1,
  lines: [ln("l1", 1, "a1", "100.0000", "0.0000"), ln("l2", 2, "a2", "0.0000", "100.0000")], approvals: [], events,
} as unknown as JournalEntry);

const renderJournal = (current: JournalEntry, extra: Record<string, unknown> = {}, perms: string[] = ALL_PERMISSIONS) => {
  const client = signedIn({
    listJournal: vi.fn().mockResolvedValue({ entries: [current.entry], total: ([current.entry]).length, can: { create: true, approve: true, post: true, reverse: true, rateOverride: false, postInSoftClosed: false } }),
    getJournalEntry: vi.fn().mockResolvedValue(current),
    listAccounts: vi.fn().mockResolvedValue({ accounts, settings: null, templates: [], usageChecksImplemented: true, can: {} }),
    getCurrencies: vi.fn().mockResolvedValue({ currencies: [{ code: "JOD", nameEn: "Dinar", minorUnits: 3, isBase: true, enabled: true, revision: 1 }], baseCurrency: "JOD", baseCurrencySelected: true, baseCurrencyLock: { locked: false, checksImplemented: true, unimplementedDomains: [] } }),
    listBranches: vi.fn().mockResolvedValue({ branches: [{ id: "b1", code: "MAIN", nameAr: "الرئيسي", nameEn: "Main", isActive: true, isMain: true }], limit: null, everCreated: null, can: { create: false, activate: false, designate: false, update: [] } }),
    listAllocatableCostCenters: vi.fn().mockResolvedValue({ costCenters: [] }),
    getSettings: vi.fn().mockResolvedValue({
      settings: { defaultLanguage: "ar", dateFormat: "yyyy-MM-dd", numeralSystem: "latin", timeZone: "Asia/Damascus" }, revision: 1, exists: true, setupComplete: true, updatedAtUtc: null,
      options: { languages: ["ar", "en"], dateFormats: ["yyyy-MM-dd"], numeralSystems: ["latin"] },
    }),
    ...extra,
  }, [...perms, "company.accounts.view", "company.journal.view", "company.currencies.view", "company.costcenters.view"]);
  renderApp(client);
  return client;
};
const openEntry = async () => {
  await go("#/accounting/journal");
  const row = await screen.findByTestId("jrn-row-j1");
  await userEvent.click(row.querySelector("button")!);
  await userEvent.click(await screen.findByRole("tab", { name: new RegExp(`^${catalog.ar["jrn.history"]}$|^${catalog.en["jrn.history"]}$`) }));
};

describe("journal history lifecycle text (QA-12 defect 2)", () => {
  it("is Arabic and right-to-left, with plural rules, in the Arabic UI and keeps user text as typed", async () => {
    renderJournal(entry("draft"));
    await openEntry();
    const list = await screen.findByTestId("jrn-events");
    expect(document.documentElement.dir).toBe("rtl");
    expect(list).toHaveTextContent("سطران");                       // Arabic dual for 2 lines
    expect(list).toHaveTextContent("معتمد: لا يلزم اعتماد");
    expect(list).not.toHaveTextContent(/2 lines|no approval required/);
    expect(list).toHaveTextContent("approved: because I say so");  // a user-entered rejection comment is never translated
  });

  it("switches to English and left-to-right without reloading, and shows business-time-zone dates in one format", async () => {
    renderJournal(entry("draft"));
    await openEntry();
    await screen.findByTestId("jrn-events");
    toEnglish();
    await waitFor(() => expect(screen.getByTestId("jrn-events")).toHaveTextContent("2 lines"));
    const list = screen.getByTestId("jrn-events");
    expect(document.documentElement.dir).toBe("ltr");
    expect(list).toHaveTextContent("Approved: no approval required");
    expect(list).toHaveTextContent("approved: because I say so");
    // 20:30 UTC on 10 March is 23:30 in Damascus (UTC+3): company date format, no browser-locale rendering
    await waitFor(() => expect(list).toHaveTextContent("2026-03-10 23:30"));
  });
});

describe("journalEventDetail", () => {
  const mk = (locale: "ar" | "en") => {
    const t = (k: string, p?: Record<string, string | number>) => (catalog[locale][k] ?? k).replace(/\{(\w+)\}/g, (_m, n: string) => String(p?.[n]));
    const rules = new Intl.PluralRules(locale);
    const tp = (k: string, n: number, p?: Record<string, string | number>) => t(`${k}.${rules.select(n)}`, { count: n, ...p });
    return { t, tp };
  };
  it.each([[1, "سطر واحد"], [2, "سطران"], [3, "3 سطور"], [11, "11 سطراً"], [100, "100 سطر"]])("Arabic plural of %s lines", (n, text) => {
    const { t, tp } = mk("ar");
    expect(journalEventDetail("Created", `${n} lines`, t, tp)).toBe(text);
  });
  it.each([[1, "1 line"], [2, "2 lines"]])("English plural of %s lines", (n, text) => {
    const { t, tp } = mk("en");
    expect(journalEventDetail("Updated", `${n} lines`, t, tp)).toBe(text);
  });
  it("composes the approvals and stages text and leaves unknown or user text untouched", () => {
    const { t, tp } = mk("en");
    expect(journalEventDetail("Submitted", "approvals required: 2 in 2 ordered stages", t, tp)).toBe("2 approvals required, in 2 ordered stages");
    expect(journalEventDetail("Submitted", "approvals required: 1", t, tp)).toBe("1 approval required");
    expect(journalEventDetail("Posted", "JV-2026-000001", t, tp)).toBe("JV-2026-000001");
    expect(journalEventDetail("Rejected", "2 lines", t, tp)).toBe("2 lines");
    expect(journalEventDetail("ReversalDrafted", "reverses JV-1", mk("ar").t, mk("ar").tp)).toBe("يعكس JV-1");
    expect(journalEventDetail("Created", null, t, tp)).toBe("");
  });
});

describe("shared date formatting (QA-12 defect 4)", () => {
  it("renders the company format in the business time zone, independent of the interface language and the browser zone", () => {
    const f = { dateFormat: "dd/MM/yyyy", numeralSystem: "latin", timeZone: "Asia/Damascus" };
    expect(formatDateTime("2026-03-10T20:30:00Z", f)).toBe("10/03/2026 23:30");
    expect(formatDateTime("2026-03-10T20:30:00Z", { ...f, timeZone: null })).toBe("10/03/2026 20:30");
  });
});

// ---------------------------------------------------------------------------------------------- error follows the language (defect 1)
describe("an error already on screen follows the language switch (QA-12 defect 1)", () => {
  it("Trial currency denial: Arabic message becomes English, then Arabic again", async () => {
    const current = {
      currencies: [{ code: "SAR", nameEn: "Saudi Riyal", minorUnits: 2, isBase: true, enabled: true, revision: 1 }], baseCurrency: "SAR", baseCurrencySelected: true,
      baseCurrencyLock: { locked: false, checksImplemented: false, unimplementedDomains: [] },
    };
    renderApp(signedIn({ getCurrencies: vi.fn().mockResolvedValue(current), setCurrency: vi.fn().mockRejectedValue(apiError(403, "entitlement_denied")) }));
    await go("#/company/currencies");
    await chooseOption(await screen.findByLabelText("إضافة عملة"), "USD");
    await userEvent.click(screen.getByRole("button", { name: "إضافة" }));
    const ar = catalog.ar["error.entitlement_denied"]!, en = catalog.en["error.entitlement_denied"]!;
    expect(await screen.findByText(ar)).toBeInTheDocument();
    toEnglish();
    expect(await screen.findByText(en)).toBeInTheDocument();
    expect(screen.queryByText(ar)).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: "العربية" }));
    expect(await screen.findByText(ar)).toBeInTheDocument();
  });

  it("a journal action refusal (shared runner) follows the language too", async () => {
    renderJournal(entry("approved"), { postJournalEntry: vi.fn().mockRejectedValue(apiError(409, "fiscal_period_final_closed")) });
    await openEntry();
    await userEvent.click(await screen.findByRole("button", { name: catalog.ar["jrn.post"]! }));
    expect(await screen.findByTestId("jrn-error")).toHaveTextContent(catalog.ar["jrn.error.fiscal_period_final_closed"]!);
    toEnglish();
    await waitFor(() => expect(screen.getByTestId("jrn-error")).toHaveTextContent(catalog.en["jrn.error.fiscal_period_final_closed"]!));
  });
});

// ---------------------------------------------------------------------------------------------- unsaved data survives; names (defect 5)
describe("switching the language keeps unsaved form data (QA-12)", () => {
  it("keeps a typed journal description", async () => {
    renderJournal(entry("draft"));
    await openEntry();
    const box = await screen.findByLabelText(catalog.ar["jrn.description"]!);
    await userEvent.clear(box);
    await userEvent.type(box, "إيجار آذار");
    toEnglish();
    expect(await screen.findByLabelText(catalog.en["jrn.description"]!)).toHaveValue("إيجار آذار");
  });

  it("fiscal year: the generated default name follows the language; a typed name is user data and is never changed", async () => {
    const perms = [...ALL_PERMISSIONS, "company.fiscalyears.view"];
    const can = { create: true, closeYear: false, softClose: false, reopen: false, finalClose: false, requestReopen: false, approveReopen: false, viewRequests: false };
    renderApp(signedIn({ listFiscalYears: vi.fn().mockResolvedValue({ years: [], today: "2026-11-09", closeChecksImplemented: false, can }) }, perms));
    await go("#/company/fiscal-years");
    await userEvent.click(await screen.findByRole("button", { name: catalog.ar["fiscal.new"]! }));
    expect(screen.getByLabelText(/اسم السنة/)).toHaveValue("سنة مالية 2026");
    toEnglish();
    const name = await screen.findByLabelText(/Fiscal year name|Year name|Name/i);
    expect(name).toHaveValue("FY 2026");                              // untouched default: re-generated in English
    await userEvent.clear(name);
    await userEvent.type(name, "السنة المالية 2026");
    fireEvent.click(screen.getByRole("button", { name: "العربية" }));
    expect(await screen.findByLabelText(/اسم السنة/)).toHaveValue("السنة المالية 2026");
    toEnglish();
    expect(await screen.findByLabelText(/Fiscal year name|Year name|Name/i)).toHaveValue("السنة المالية 2026");   // user data: kept as typed
  });
});

describe("display format source (review of PR 298)", () => {
  it("fetches the settings once per company session, not again when the entry screen is reopened", async () => {
    const client = renderJournal(entry("draft"));
    await openEntry();
    await screen.findByTestId("jrn-events");
    await go("#/company/currencies");
    await go("#/accounting/journal");
    await openEntry();
    await screen.findByTestId("jrn-events");
    expect(client.getSettings).toHaveBeenCalledTimes(1);
  });

  it("without company.settings.view the times carry an explicit zone label (UTC) instead of looking like business time", async () => {
    const perms = ALL_PERMISSIONS.filter((p) => p !== "company.settings.view");
    const client = renderJournal(entry("draft"), {}, perms);
    await openEntry();
    const list = await screen.findByTestId("jrn-events");
    expect(client.getSettings).not.toHaveBeenCalled();
    expect(list).toHaveTextContent("2026-03-10 20:30");
    expect(screen.getByTestId("time-zone-note")).toHaveTextContent("UTC");
  });
});
