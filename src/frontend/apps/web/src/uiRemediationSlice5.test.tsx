import type { StatementResponse } from "@hasm/api-client";
import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { catalog } from "./messages";
import { ALL_PERMISSIONS, renderApp, signedIn } from "./test-utils";

const A = (k: string) => catalog.ar[k]!;
const go = async (hash: string) => {
  await screen.findByTestId("company-name");
  window.location.hash = hash;
  fireEvent(window, new HashChangeEvent("hashchange"));
};
beforeEach(() => { localStorage.clear(); sessionStorage.clear(); window.location.hash = ""; });
const css = readFileSync(join(__dirname, "app.css"), "utf8");

const header = (id: string, over: Record<string, unknown>) => ({ id, number: null, type: "normal", status: "draft", entryDate: "2026-03-10", description: "Rent", baseCurrency: "JOD", baseTotal: "100.0000", branchId: "b1", revision: 1, ...over });
const journalClient = (entries: unknown[]) => signedIn({
  listJournal: vi.fn().mockResolvedValue({ entries, total: entries.length, can: { create: true, approve: false, post: false, reverse: false, rateOverride: false, postInSoftClosed: false } }),
  listAccounts: vi.fn().mockResolvedValue({ accounts: [], settings: null, templates: [], usageChecksImplemented: true, can: {} }),
  getCurrencies: vi.fn().mockResolvedValue({ currencies: [{ code: "JOD", nameEn: "Dinar", minorUnits: 3, isBase: true, enabled: true, revision: 1 }], baseCurrency: "JOD", baseCurrencySelected: true, baseCurrencyLock: { locked: false, checksImplemented: true, unimplementedDomains: [] } }),
  listBranches: vi.fn().mockResolvedValue({ branches: [], limit: null, everCreated: null, can: {} }), listAllocatableCostCenters: vi.fn().mockResolvedValue({ costCenters: [] }),
}, [...ALL_PERMISSIONS, "company.accounts.view", "company.journal.view", "company.currencies.view", "company.costcenters.view"]);

describe("F-010 journal list (slice 5)", () => {
  it("shows the status as a shared chip next to a separate type cell, and a draft's missing number as a quiet dash that is still read out", async () => {
    renderApp(journalClient([header("j1", {}), header("j2", { number: "JV-2026-000002", status: "posted" })]));
    await go("#/accounting/journal");
    const draft = await screen.findByTestId("jrn-row-j1");
    const chip = draft.querySelector(".chip") as HTMLElement;
    expect(chip).toHaveTextContent(A("jrn.status.draft"));
    expect(chip.className).toContain("chip-off");
    expect(draft.querySelector(".jrn-col-type")).toHaveTextContent(A("jrn.type_normal"));
    expect(draft.querySelector(".jrn-col-type")).not.toContainElement(chip);
    const numberCell = draft.querySelector(".jrn-col-number") as HTMLElement;
    expect(numberCell.querySelector("[aria-hidden=true]")).toHaveTextContent("—");
    expect(numberCell.querySelector(".visually-hidden")).toHaveTextContent(A("jrn.no_number"));
    const posted = screen.getByTestId("jrn-row-j2");
    expect(posted.querySelector(".chip")!.className).toContain("chip-ok");
    expect(within(posted).getByText("JV-2026-000002")).toBeInTheDocument();
  });

  it("isolates each date of the collapsed filter summary on its own (F-033b)", async () => {
    renderApp(journalClient([header("j1", {})]));
    await go("#/accounting/journal");
    await screen.findByTestId("jrn-row-j1");
    fireEvent.change(screen.getByLabelText(A("jrn.filter_from")), { target: { value: "2026-01-01" } });
    fireEvent.change(screen.getByLabelText(A("jrn.filter_to")), { target: { value: "2026-03-31" } });
    await userEvent.click(screen.getByRole("button", { name: A("jrn.apply_filters") }));
    await userEvent.click(screen.getByTestId("report-filters-toggle"));
    const bdis = Array.from(screen.getByTestId("report-filters-summary").querySelectorAll("bdi"));
    expect(bdis.map((b) => b.textContent)).toEqual(["2026-01-01", "2026-03-31"]);
    expect(bdis.every((b) => b.getAttribute("dir") === "ltr")).toBe(true);
  });
});

describe("F-011 journal grid CSS (slice 5)", () => {
  const rule = (sel: string) => (css.match(new RegExp(`(?:^|\\n)${sel.replace(/[.*+?^${}()|[\]\\]/g, "\\$&")}\\s*\\{([^}]*)\\}`)) ?? [])[1] ?? "";
  it("keeps a minimum width that fits a 1366 card and offers scroll shadows when it still overflows", () => {
    const min = Number(/min-width:\s*([\d.]+)rem/.exec(rule(".jrn-grid"))![1]);
    expect(min).toBeLessThanOrEqual(56);
    expect(rule(".jrn-grid-wrap")).toMatch(/background:[^;]*local/);
    expect(rule(".jrn-grid-wrap")).toMatch(/to left/);
    expect(rule(".jrn-grid-wrap")).toMatch(/to right/);
  });
});

const stmt = (kind: StatementResponse["kind"], key: string): StatementResponse => ({
  kind, applicable: true, notApplicableReason: null, complete: true, asOf: kind === "balance-sheet", baseCurrency: "JOD", hasComparative: false, mapping: null,
  period: { current: { from: "2026-01-01", to: "2026-12-31", fiscalYearId: "y26", fiscalPeriodId: null, label: "FY2026" }, comparative: null, comparativeUnavailable: null }, issues: [], checks: [],
  lines: [{ kind: "total", key, accountId: null, code: null, nameAr: null, nameEn: null, level: 0, current: "5.0000", comparative: null, change: null } as unknown as StatementResponse["lines"][number]],
});

describe("F-033a stale statement guard (slice 5)", () => {
  const setup = (getStatement: ReturnType<typeof vi.fn>) => {
    const client = signedIn({
      listFiscalYears: vi.fn().mockResolvedValue({ years: [], today: "2026-06-01", checksImplemented: false, can: {} }),
      listBranches: vi.fn().mockResolvedValue({ branches: [], limit: null, everCreated: null, can: {} }), listCostCenters: vi.fn().mockResolvedValue({ costCenters: [], can: {} }),
      getReportDefinitions: vi.fn().mockResolvedValue({ reports: [] }), getStatement,
    }, [...ALL_PERMISSIONS, "company.accounts.view", "company.financialstatements.view"]);
    renderApp(client);
  };
  it("ignores a report that finishes after the user switched to another statement", async () => {
    let finishPl!: (r: StatementResponse) => void;
    const getStatement = vi.fn((kind: string) => kind === "profit-and-loss" ? new Promise<StatementResponse>((r) => { finishPl = r; }) : Promise.resolve(stmt("balance-sheet", "total_assets")));
    setup(getStatement);
    await go("#/accounting/statements");
    await userEvent.click(await screen.findByRole("button", { name: A("rep.show") }));
    await waitFor(() => expect(getStatement).toHaveBeenCalledWith("profit-and-loss", expect.anything()));
    await userEvent.click(screen.getByRole("tab", { name: A("st.tab.balance-sheet") }));
    finishPl(stmt("profit-and-loss", "net_result"));
    await new Promise((r) => setTimeout(r, 20));
    expect(screen.queryByTestId("st-report")).not.toBeInTheDocument();     // the old kind's result is not shown under the new tab
    expect(screen.queryByTestId("st-line-net_result")).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: A("rep.show") }));  // not stuck busy: Show works on the new tab
    expect(await screen.findByTestId("st-line-total_assets")).toBeInTheDocument();
    expect(screen.queryByTestId("st-line-net_result")).not.toBeInTheDocument();
  });

  it("ignores a failure of the superseded request too", async () => {
    let failPl!: (e: unknown) => void;
    const getStatement = vi.fn((kind: string) => kind === "profit-and-loss" ? new Promise<StatementResponse>((_, rej) => { failPl = rej; }) : Promise.resolve(stmt("balance-sheet", "total_assets")));
    setup(getStatement);
    await go("#/accounting/statements");
    await userEvent.click(await screen.findByRole("button", { name: A("rep.show") }));
    await userEvent.click(screen.getByRole("tab", { name: A("st.tab.balance-sheet") }));
    failPl(new Error("boom"));
    await new Promise((r) => setTimeout(r, 20));
    expect(screen.queryByTestId("st-error")).not.toBeInTheDocument();
  });

  it("does not show an export failure of the old tab under the new one", async () => {
    let failExport!: (e: unknown) => void;
    const getStatement = vi.fn().mockResolvedValue(stmt("profit-and-loss", "net_result"));
    const client = signedIn({
      listFiscalYears: vi.fn().mockResolvedValue({ years: [], today: "2026-06-01", checksImplemented: false, can: {} }),
      listBranches: vi.fn().mockResolvedValue({ branches: [], limit: null, everCreated: null, can: {} }), listCostCenters: vi.fn().mockResolvedValue({ costCenters: [], can: {} }),
      getReportDefinitions: vi.fn().mockResolvedValue({ reports: [{ id: "profit-and-loss", titleAr: "", titleEn: "", canExport: true, formats: ["csv"], supportsComparison: true, supportsGrouping: false, parameters: [], columns: [] }] }),
      getStatement, exportStatement: vi.fn(() => new Promise((_, rej) => { failExport = rej; })),
    }, [...ALL_PERMISSIONS, "company.accounts.view", "company.financialstatements.view", "company.financialstatements.export"]);
    renderApp(client);
    await go("#/accounting/statements");
    await userEvent.click(await screen.findByRole("button", { name: A("rep.show") }));
    await screen.findByTestId("st-line-net_result");
    await userEvent.click(screen.getAllByRole("button", { name: /CSV/i })[0]!);
    await userEvent.click(screen.getByRole("tab", { name: A("st.tab.balance-sheet") }));
    failExport(new Error("boom"));
    await new Promise((r) => setTimeout(r, 20));
    expect(screen.queryByTestId("st-error")).not.toBeInTheDocument();
  });
});
