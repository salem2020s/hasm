import { pickOption } from "./comboTestKit";
import type { StatementLineInfo, StatementResponse, TrialBalanceResponse } from "@hasm/api-client";
import { cleanup, fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { catalog } from "./messages";
import { ALL_PERMISSIONS, renderApp, signedIn } from "./test-utils";

/** QA-19 on the four reports (trial balance, general ledger, balance sheet, profit and loss): identity, formatting, negatives, collapsible filters, hide-empty, Arabic RTL and English LTR. */
const A = (k: string) => catalog.ar[k]!;
const E = (k: string) => catalog.en[k]!;
const go = async (hash: string) => {
  await screen.findByTestId("company-name");
  window.location.hash = hash;
  fireEvent(window, new HashChangeEvent("hashchange"));
};
beforeEach(() => { localStorage.clear(); sessionStorage.clear(); window.location.hash = ""; });

const L = (over: Partial<StatementLineInfo> & Pick<StatementLineInfo, "kind" | "key">): StatementLineInfo => ({ accountId: null, code: null, nameAr: null, nameEn: null, level: 0, current: "0.0000", comparative: null, change: null, ...over });
const acct = (code: string, nameEn: string, current: string) => L({ kind: "account", key: "operating_revenue", accountId: `id${code}`, code, nameAr: `ح${code}`, nameEn, level: 1, current });
const stmt = (lines: StatementLineInfo[], over: Partial<StatementResponse> = {}): StatementResponse => ({
  kind: "profit-and-loss", applicable: true, notApplicableReason: null, complete: true, asOf: false, baseCurrency: "JOD", hasComparative: false, mapping: null,
  period: { current: { from: "2026-01-01", to: "2026-12-31", fiscalYearId: null, fiscalPeriodId: null, label: "FY2026" }, comparative: null, comparativeUnavailable: null },
  issues: [], checks: [], lines, ...over,
});
const statementLines = [
  L({ kind: "header", key: "operating_revenue" }), acct("4101", "Sales", "1234567.5000"), acct("4102", "Unused revenue", "0.0000"), L({ kind: "subtotal", key: "total_operating_revenue", current: "1234567.5000" }),
  L({ kind: "header", key: "operating_expenses" }), acct("5101", "Rent", "-250.1250"), L({ kind: "subtotal", key: "total_operating_expenses", current: "-250.1250" }),
  L({ kind: "total", key: "net_result", current: "-0.0000" }),
];
const perms = [...ALL_PERMISSIONS, "company.accounts.view", "company.financialstatements.view", "company.ledgerreports.view", "company.journal.view"];
const base = {
  listFiscalYears: vi.fn().mockResolvedValue({ years: [], today: "2026-06-01", checksImplemented: false, can: {} }),
  listBranches: vi.fn().mockResolvedValue({ branches: [], limit: null, everCreated: null, can: {} }), listCostCenters: vi.fn().mockResolvedValue({ costCenters: [], can: {} }),
  getReportDefinitions: vi.fn().mockResolvedValue({ reports: [] }),
  listAccounts: vi.fn().mockResolvedValue({ accounts: [], settings: null, templates: [], usageChecksImplemented: true, can: {} }),
};

async function showStatement(locale: "ar" | "en", lines = statementLines) {
  localStorage.setItem("hasm.locale", locale);
  const client = signedIn({ ...base, getStatement: vi.fn().mockResolvedValue(stmt(lines)) }, perms);
  renderApp(client);
  await go("#/accounting/statements");
  const tx = locale === "ar" ? A : E;
  await userEvent.click(await screen.findByRole("button", { name: tx("rep.show") }));
  return { client, tx };
}

describe("financial statements: report design (QA-19)", () => {
  it("states the report identity and formats amounts with separators, a real minus and bold subtotal and total rows (Arabic, RTL)", async () => {
    await showStatement("ar");
    expect(document.documentElement.dir).toBe("rtl");
    await screen.findByTestId("st-table");
    expect(screen.getByRole("heading", { level: 2, name: A("st.tab.profit-and-loss") })).toBeInTheDocument();
    expect(screen.getByTestId("report-company")).toHaveTextContent("شركة الأمل");
    expect(screen.getByTestId("report-period")).toHaveTextContent("2026-01-01 .. 2026-12-31");
    expect(screen.getByTestId("report-currency")).toHaveTextContent("JOD");
    expect(screen.getByTestId("st-line-4101")).toHaveTextContent("1,234,567.500");                  // JOD: three minor units
    const neg = within(screen.getByTestId("st-line-5101")).getByText("−250.125");              // a non-zero digit is never dropped
    expect(neg).toHaveAttribute("data-negative", "true");
    expect(within(screen.getByTestId("st-line-4101")).getByText("1,234,567.500")).not.toHaveAttribute("data-negative");
    expect(screen.getByTestId("st-line-operating_revenue")).toHaveClass("report-row-section");      // a visually distinct section heading
    expect(screen.getByTestId("st-line-total_operating_revenue")).toHaveClass("report-row-subtotal");
    expect(screen.getByTestId("st-line-net_result")).toHaveClass("report-row-total");
    expect(screen.getByTestId("st-line-net_result")).toHaveTextContent("0.000");                    // negative zero carries no sign
    expect(screen.getByTestId("st-line-net_result")).not.toHaveTextContent("−");
    for (const th of within(screen.getByTestId("st-table")).getAllByRole("columnheader").slice(1)) if (th.className.includes("num")) expect(th).toHaveClass("num");
    expect(within(screen.getByTestId("st-table")).getByText(A("st.col.amount"))).toHaveClass("num");  // header aligned like the figures
  });

  it("shows the same in English (LTR)", async () => {
    await showStatement("en");
    expect(document.documentElement.dir).toBe("ltr");
    await screen.findByTestId("st-table");
    expect(screen.getByTestId("report-company")).toHaveTextContent("Amal Co");
    expect(within(screen.getByTestId("st-line-5101")).getByText("−250.125")).toHaveClass("amount-negative");
    expect(screen.getByText(E("rd.company"))).toBeInTheDocument();
  });

  it("shows everything by default; hide-empty hides only the all-zero account and states the count, keeping every non-zero balance and total", async () => {
    await showStatement("ar");
    await screen.findByTestId("st-table");
    expect(screen.getByTestId("st-line-4102")).toBeInTheDocument();                                  // default: nothing is hidden
    expect(screen.queryByTestId("report-hidden-count")).not.toBeInTheDocument();
    await userEvent.click(screen.getByTestId("report-hide-empty"));
    expect(screen.queryByTestId("st-line-4102")).not.toBeInTheDocument();
    expect(screen.getByTestId("report-hidden-count")).toHaveTextContent("1");
    for (const id of ["4101", "5101", "total_operating_revenue", "total_operating_expenses", "net_result", "operating_revenue", "operating_expenses"]) expect(screen.getByTestId(`st-line-${id}`)).toBeInTheDocument();
    await userEvent.click(screen.getByTestId("report-hide-empty"));
    expect(screen.getByTestId("st-line-4102")).toBeInTheDocument();
  });

  it("collapses the filters after generating without losing the report, and keeps Show and the typed dates", async () => {
    const { client } = await showStatement("ar");
    await screen.findByTestId("st-table");
    const from = screen.getByDisplayValue(/^\d{4}-01-01$/);
    await userEvent.click(screen.getByTestId("report-filters-toggle"));
    expect(screen.getByTestId("report-filters-toggle")).toHaveAttribute("aria-expanded", "false");
    expect(screen.getByTestId("report-filters-summary")).toHaveTextContent("..");
    expect(screen.getByTestId("st-table")).toBeInTheDocument();
    expect(from.closest("[hidden]")).not.toBeNull();
    await userEvent.click(screen.getByRole("button", { name: A("rep.show") }));                      // the action stays reachable
    await waitFor(() => expect(client.getStatement).toHaveBeenCalledTimes(2));
    await userEvent.click(screen.getByTestId("report-filters-toggle"));
    expect(screen.getByDisplayValue(from.getAttribute("value") ?? "")).toBeInTheDocument();
  });

  it("keeps a failed check difference signed and the unclassified amount formatted", async () => {
    localStorage.setItem("hasm.locale", "en");
    const client = signedIn({ ...base, getStatement: vi.fn().mockResolvedValue(stmt(statementLines, { complete: false, issues: [{ code: "unclassified_accounts", count: 2, amount: "-1500.0000" }], checks: [{ code: "classification_complete", status: "failed", difference: "-1500.0000" }] })) }, perms);
    renderApp(client);
    await go("#/accounting/statements");
    await userEvent.click(await screen.findByRole("button", { name: E("rep.show") }));
    expect(await screen.findByTestId("st-issue")).toHaveTextContent("−1,500.000");
    expect(screen.getByTestId("st-check-classification_complete")).toHaveTextContent("−1,500.000");
  });
});

const tbOf = (rows: TrialBalanceResponse["rows"], over: Partial<TrialBalanceResponse> = {}): TrialBalanceResponse => ({
  from: "2026-01-01", to: "2026-12-31", baseCurrency: "SYP", balanced: true,
  totals: { opening: "0.0000", debit: "2000000.0000", credit: "2000000.0000", closing: "0.0000" }, rows, ...over,
});
const tbRow = (code: string, over: Partial<TrialBalanceResponse["rows"][number]>): TrialBalanceResponse["rows"][number] => ({
  accountId: `a${code}`, code, nameAr: `ح${code}`, nameEn: `Acc ${code}`, parentId: null, level: 0, isGroup: false, opening: "0.0000", debit: "0.0000", credit: "0.0000", closing: "0.0000", ...over,
});

describe("trial balance and general ledger: report design (QA-19)", () => {
  const rows = [tbRow("1101", { debit: "2000000.0000", closing: "2000000.0000" }), tbRow("2101", { credit: "2000000.0000", closing: "-2000000.0000" }), tbRow("9999", {})];
  const render = (locale: "ar" | "en", extra: Record<string, unknown> = {}) => {
    localStorage.setItem("hasm.locale", locale);
    const client = signedIn({ ...base, getTrialBalance: vi.fn().mockResolvedValue(tbOf(rows)), ...extra }, [...perms, "company.ledgerreports.export"]);
    renderApp(client);
    return client;
  };

  it("shows the trial balance with separators, a signed negative closing, a bold total row and the identity block (Arabic and English)", async () => {
    for (const locale of ["ar", "en"] as const) {
      render(locale);
      await go("#/accounting/reports");
      const tx = locale === "ar" ? A : E;
      await userEvent.click(await screen.findByRole("button", { name: tx("rep.show") }));
      const r1 = await screen.findByTestId("rep-tb-1101");
      expect(within(r1).getAllByText("2,000,000.00")).toHaveLength(2);                              // debit and closing, SYP two minor units
      expect(within(screen.getByTestId("rep-tb-2101")).getByText("−2,000,000.00")).toHaveAttribute("data-negative", "true");
      expect(screen.getByTestId("rep-tb-total")).toHaveClass("report-row-total");
      expect(screen.getByTestId("rep-tb-total")).toHaveTextContent("2,000,000.00");
      expect(screen.getByTestId("report-currency")).toHaveTextContent("SYP");
      expect(screen.getByTestId("report-company")).toHaveTextContent(locale === "ar" ? "شركة الأمل" : "Amal Co");
      expect(screen.getByTestId("report-period")).toHaveTextContent("2026-01-01 .. 2026-12-31");
      expect(within(screen.getByTestId("rep-tb-table")).getByText(tx("rep.col.debit"))).toHaveClass("num");
      expect(document.documentElement.dir).toBe(locale === "ar" ? "rtl" : "ltr");
      cleanup();
    }
  });

  it("hide-empty hides the all-zero row only, shows everything by default, and never changes the totals or the request", async () => {
    const client = render("ar");
    await go("#/accounting/reports");
    await userEvent.click(await screen.findByRole("button", { name: A("rep.show") }));
    await screen.findByTestId("rep-tb-1101");
    expect(screen.getByTestId("rep-tb-9999")).toBeInTheDocument();
    const before = vi.mocked(client.getTrialBalance).mock.calls.length;
    await userEvent.click(screen.getByTestId("report-hide-empty"));
    expect(screen.queryByTestId("rep-tb-9999")).not.toBeInTheDocument();
    expect(screen.getByTestId("rep-tb-1101")).toBeInTheDocument();
    expect(screen.getByTestId("rep-tb-2101")).toBeInTheDocument();                                  // a non-zero (credit) balance is never hidden
    expect(screen.getByTestId("rep-tb-total")).toHaveTextContent("2,000,000.00");
    expect(screen.getByTestId("report-hidden-count")).toHaveTextContent("1");
    expect(vi.mocked(client.getTrialBalance).mock.calls.length).toBe(before);
  });

  it("collapses the filters and keeps the generated trial balance; Show and the exports stay available", async () => {
    render("en");
    await go("#/accounting/reports");
    await userEvent.click(await screen.findByRole("button", { name: E("rep.show") }));
    await screen.findByTestId("rep-tb-table");
    await userEvent.click(screen.getByTestId("report-filters-toggle"));
    expect(screen.getByTestId("rep-tb-table")).toBeInTheDocument();
    expect(screen.getByTestId("rep-form")).toContainElement(screen.getByRole("button", { name: E("rep.show") }));
    expect(screen.getByTestId("rep-reconcile")).toBeVisible();
  });

  it("formats the general ledger: dates in the company format, amounts per currency, the exchange rate untouched", async () => {
    const gl = { from: "2026-01-01", to: "2026-12-31", baseCurrency: "JOD", accountId: "a1", includesDescendants: false, opening: "-1250.5000", totalDebit: "100.0000", totalCredit: "0.0000", closing: "-1179.5000", totalLines: 1, offset: 0,
      lines: [{ entryId: "j1", number: "JV-1", entryDate: "2026-03-10", entryType: "normal", entryDescription: "Rent", lineDescription: null, accountId: "a1", currency: "USD", debit: "100.0000", credit: "0.0000", rate: "0.7100000000", rateId: 1, baseDebit: "71.0000", baseCredit: "0.0000", branchId: "b1", isRounding: false, runningBalance: "-1179.5000" }] };
    render("ar", { getGeneralLedger: vi.fn().mockResolvedValue(gl), listAccounts: vi.fn().mockResolvedValue({ accounts: [{ id: "a1", code: "1101", nameAr: "الصندوق", nameEn: "Cash", isGroup: false }], settings: null, templates: [], usageChecksImplemented: true, can: {} }) });
    await go("#/accounting/reports");
    await userEvent.click(await screen.findByRole("tab", { name: A("rep.general_ledger") }));
    await pickOption(screen.getByLabelText(new RegExp(A("rep.account"))), /1101/);
    await userEvent.click(screen.getByRole("button", { name: A("rep.show") }));
    const row = await screen.findByTestId("rep-gl-row-0");
    expect(row).toHaveTextContent("2026-03-10");
    expect(row).toHaveTextContent("100.00");                                                        // USD: two minor units
    expect(row).toHaveTextContent("71.000");                                                        // base JOD: three
    expect(row).toHaveTextContent("0.7100000000");                                                  // a rate is not money: never rounded
    expect(within(row).getByText("−1,179.500")).toHaveAttribute("data-negative", "true");
    expect(screen.getByTestId("report-currency")).toHaveTextContent("JOD");
    expect(within(screen.getByTestId("rep-gl-report")).getByText("−1,250.500")).toBeInTheDocument();   // opening balance in the identity block
  });
});
