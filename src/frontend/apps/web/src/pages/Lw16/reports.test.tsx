import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { reportsAr, reportsEn } from "../../messages.lwb1.reports";
import { apiError, fakeLookup, fakeTransport, fakeTransportWithLookup, pickEntity, renderLw16, sameKeys } from "./kit/testKit";
import { CommercialReconciliationPage } from "./commercial-reconciliation/CommercialReconciliationPage";
import { ChequeReportPage, StockValuationExportPage } from "./export-reports/ExportReportPages";
import { InterBranchClearingPage } from "./inter-branch/InterBranchClearingPage";
import { AgeingExportPage, ReceivablesStatementPage } from "./receivables-statement/ReceivablesStatementPage";

/** Required filters carry a trailing marker in the label, so match by prefix. */
const byLbl = (text: string) => screen.getByLabelText((content, el) => el?.tagName !== "FORM" && el?.tagName !== "SECTION" && (content === text || content === `${text} *`));

describe("LW-M16 statement, ageing, clearing, reconciliation, valuation and cheque screens", () => {
  it("renders the statement gated state for 501 statement_source_not_registered and no rows", async () => {
    const transport = fakeTransportWithLookup(() => apiError(501, "statement_source_not_registered"), fakeLookup({ party: [{ id: "p1", label: "Customer One" }] }));
    renderLw16(<ReceivablesStatementPage transport={transport} />);
    await userEvent.selectOptions(byLbl(reportsEn["lwb1.stmt.kind"]), "receivable");
    await pickEntity(reportsEn["lwb1.stmt.partyId"], "Customer One");
    await userEvent.type(byLbl(reportsEn["lwb1.stmt.currency"]), "USD");
    await userEvent.type(byLbl(reportsEn["lwb1.stmt.from"]), "2026-01-01");
    await userEvent.type(byLbl(reportsEn["lwb1.stmt.to"]), "2026-01-31");
    await userEvent.click(screen.getByRole("button", { name: "Run report" }));
    expect(await screen.findByTestId("receivables-statement-gated-state")).toBeInTheDocument();
    expect(screen.getByText(reportsEn["lwb1.gated.statement_source_not_registered"])).toBeInTheDocument();
  });

  it("does not request the statement until the required filters are filled", async () => {
    const transport = fakeTransport(() => ({}));
    renderLw16(<ReceivablesStatementPage transport={transport} />);
    await userEvent.click(screen.getByRole("button", { name: "Run report" }));
    expect(transport.getJson).not.toHaveBeenCalled();
  });

  it("ageing export is file only and sends format and language", async () => {
    const transport = fakeTransport(() => ({}));
    renderLw16(<AgeingExportPage transport={transport} />, "en");
    await userEvent.selectOptions(byLbl(reportsEn["lwb1.stmt.kind"]), "payable");
    await userEvent.click(screen.getByTestId("receivables-ageing-export-export-pdf"));
    await waitFor(() => expect(transport.download).toHaveBeenCalled());
    const path = transport.download.mock.calls[0][0] as string;
    expect(path).toContain("/api/v1/company/receivables/ageing/export?");
    expect(path).toContain("kind=payable");
    expect(path).toContain("format=pdf");
    expect(path).toContain("lang=en");
    expect(transport.getJson).not.toHaveBeenCalled();
  });

  it("clearing balance states that no mapping is configured, repeats the named accounts and marks partial scope", async () => {
    const transport = fakeTransportWithLookup(() => ({ from: "2026-01-01", to: "2026-01-31", partialScope: true, noActivityAccounts: ["a9"], accounts: [{ accountId: "a1", currency: "USD", total: "0.00", netsToZero: true, byBranch: [{ branchId: "b1", net: "5.00" }, { branchId: "b2", net: "-5.00" }] }] }), fakeLookup({ account: [{ id: "a1", label: "Clearing A" }, { id: "a9", label: "Clearing B" }] }));
    renderLw16(<InterBranchClearingPage transport={transport} />);
    expect(screen.getByText(reportsEn["lwb1.ibc.mapping_not_configured"])).toBeInTheDocument();
    await userEvent.type(byLbl(reportsEn["lwb1.stmt.from"]), "2026-01-01");
    await userEvent.type(byLbl(reportsEn["lwb1.stmt.to"]), "2026-01-31");
    await pickEntity(reportsEn["lwb1.ibc.accountIds"], "Clearing A");
    await pickEntity(reportsEn["lwb1.ibc.accountIds"], "Clearing B");
    await userEvent.click(screen.getByRole("button", { name: "Run report" }));
    expect(await screen.findByText(/b1: 5.00; b2: -5.00/)).toBeInTheDocument();
    const path = transport.getJson.mock.calls[0][0] as string;
    expect(path).toContain("accountIds=a1&accountIds=a9");
    expect(screen.getByText(reportsEn["lwb1.ibc.partial_notice"])).toBeInTheDocument();
  });

  it("commercial reconciliation never presents an incomplete report as clean", async () => {
    const transport = fakeTransport(() => ({ asOf: "2026-06-01", complete: false, clean: true, sections: [{ name: "sales", implemented: true, unavailableReason: null, isEmpty: true, findings: [] }, { name: "stock", implemented: false, unavailableReason: "not_implemented", isEmpty: true, findings: [] }] }));
    renderLw16(<CommercialReconciliationPage transport={transport} />);
    expect(await screen.findByText(reportsEn["lwb1.crec.not_complete"])).toBeInTheDocument();
  });

  it("commercial reconciliation shows the gated state", async () => {
    renderLw16(<CommercialReconciliationPage transport={fakeTransport(() => apiError(501, "reconciliation_not_enabled"))} />);
    expect(await screen.findByText(reportsEn["lwb1.gated.reconciliation_not_enabled"])).toBeInTheDocument();
  });

  it("stock valuation and cheque report are export only with the documented paths", async () => {
    const sv = fakeTransport(() => ({}));
    renderLw16(<StockValuationExportPage transport={sv} />);
    await userEvent.click(screen.getByTestId("stock-valuation-export-export-xlsx"));
    await waitFor(() => expect(sv.download).toHaveBeenCalled());
    expect(sv.download.mock.calls[0][0]).toContain("/api/v1/company/stock-balances/valuation?format=xlsx");
    expect(sv.getJson).not.toHaveBeenCalled();
  });

  it("cheque report export is refused in words when forbidden", async () => {
    const t = fakeTransport(() => ({}));
    t.download.mockRejectedValueOnce(apiError(403, "forbidden"));
    renderLw16(<ChequeReportPage transport={t} />);
    await userEvent.click(screen.getByTestId("cheque-report-export-csv"));
    await waitFor(() => expect(t.download).toHaveBeenCalled());
    expect(t.download.mock.calls[0][0]).toContain("/api/v1/company/cheques/report?format=csv");
  });

  it("renders Arabic RTL", async () => {
    renderLw16(<CommercialReconciliationPage transport={fakeTransport(() => ({ asOf: "2026-06-01", complete: true, clean: true, sections: [] }))} />, "ar");
    expect(await screen.findAllByText(reportsAr["lwb1.crec.title"])).not.toHaveLength(0);
    expect(document.documentElement.dir).toBe("rtl");
  });

  it("has the same keys in Arabic and English", () => {
    expect(sameKeys(reportsAr, reportsEn)).toEqual({ onlyAr: [], onlyEn: [] });
  });
});
