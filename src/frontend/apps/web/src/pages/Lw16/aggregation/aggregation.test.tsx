import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { aggAr, aggEn } from "../../../messages.lwb1.aggregation";
import { reportsEn } from "../../../messages.lwb1.reports";
import { ui19RepEn } from "../../../messages.ui19.rep";
import { createReportTransport } from "../../../../../../packages/api-client/src/lw/reportTransport";
import { matchLwPath } from "../../../../../../packages/api-client/src/lw/routes";
import { apiError, fakeTransport, sameKeys } from "../kit/testKit";
import { buildQuery, type ReportSpec } from "../kit/reportSpec";
import { AggregationTrialBalancePage, aggregationSpec, type AggResponse } from "./AggregationTrialBalancePage";
import { ReportScreen } from "../kit/ReportScreen";
import type { ReportTransport } from "../kit/reportSpec";
const ReportScreenProbe = ({ transport, onSave }: { transport: ReportTransport; onSave: () => void }) => <ReportScreen spec={aggregationSpec} transport={transport} save={onSave} />;
import { I18nProvider, type Catalog } from "@hasm/ui";
import { render } from "@testing-library/react";
import { lwb1Catalog } from "../kit/testKit";
// The existing report specs, to prove the LW route table accepts every path the kit builds for them (screen and export).
import { recurringRunsSpec } from "../../Lw26/recurring-runs/RecurringRunsPage";
import { allocationPanelSpec } from "../../Lw26/allocation-panel/AllocationPanelPage";
import { printLibrarySpec } from "../../Lw26/print-library/PrintLibraryPage";
import { standardTemplatesSpec } from "../../Lw26/print-library/StandardTemplatesPage";
import { reportDesignsSpec } from "../../Lw26/report-designs/ReportDesignsPage";
import { unmatchedSpec, differenceSpec, flagsSpec } from "../../Lw26/bank-workbench/BankWorkbenchPages";
import { chequeDueSpec } from "../../Lw27/cheque-due-alerts/ChequeDueAlertsPage";
import { registerSpec, continuitySpec } from "../numbering-register/NumberingRegisterPage";
import { balancesSpec, expirySpec, traceSpec } from "../tracking-reports/TrackingReportsPage";
import { statementSpec, ageingSpec } from "../receivables-statement/ReceivablesStatementPage";
import { clearingSpec } from "../inter-branch/InterBranchClearingPage";
import { reconciliationSpec } from "../commercial-reconciliation/CommercialReconciliationPage";
import { branchSpec, costCenterSpec, taxSpec } from "../operational-reports/OperationalReportsPage";
import { stockValuationSpec, chequeReportSpec } from "../export-reports/ExportReportPages";
import { flowSpec } from "../document-flow/DocumentFlowPage";
import { movementSpec } from "../document-movement/DocumentMovementPage";
import { dailySpec } from "../daily-transactions/DailyTransactionsPage";
import { bankReportSpec } from "../bank-reconciliation-report/BankReconciliationReportPage";

const catalog: Catalog = { ar: { ...lwb1Catalog.ar, ...aggAr }, en: { ...lwb1Catalog.en, ...aggEn } };
function renderAgg(ui: React.ReactElement, locale: "ar" | "en" = "en") {
  localStorage.setItem("hasm.locale", locale);
  return render(<I18nProvider catalog={catalog} defaultLocale={locale}>{ui}</I18nProvider>);
}
const byLbl = (text: string) => screen.getByLabelText((c, el) => el?.tagName !== "FORM" && el?.tagName !== "SECTION" && (c === text || c === `${text} *`));

const body: AggResponse = {
  from: "2026-01-01", to: "2026-12-31", baseCurrency: "JOD", hasPartialScope: true,
  totals: { opening: "0.0000", debit: "140.3750", credit: "140.3750", closing: "0.0000" },
  companies: [
    { companyId: "c-1", baseCurrency: "JOD", isPartialScope: false, totals: { opening: "0.0000", debit: "100.1250", credit: "100.1250", closing: "0.0000" } },
    { companyId: "c-2", baseCurrency: "JOD", isPartialScope: true, totals: { opening: "0.0000", debit: "40.2500", credit: "40.2500", closing: "0.0000" } },
  ],
};

async function run(locale: "ar" | "en" = "en") {
  const cat = locale === "en" ? aggEn : aggAr;
  await userEvent.type(byLbl(cat["lwb1.agg.from"]!), "2026-01-01");
  await userEvent.type(byLbl(cat["lwb1.agg.to"]!), "2026-12-31");
  await userEvent.click(screen.getByRole("button", { name: catalog[locale]["lwb1.run"]! }));
}

describe("LW-V4 aggregation trial balance screen", () => {
  it("sends only from and to, then shows the server's exact strings, the partial-scope badge and notice", async () => {
    const transport = fakeTransport(() => body);
    renderAgg(<AggregationTrialBalancePage transport={transport} />);
    expect(screen.getByTestId("aggregation-trial-balance-idle")).toBeInTheDocument();
    expect(transport.getJson).not.toHaveBeenCalled();
    await run();
    expect(transport.getJson.mock.calls[0][0]).toBe("/api/v1/aggregation/trial-balance?from=2026-01-01&to=2026-12-31");
    expect((await screen.findAllByText("100.1250")).length).toBe(2);
    expect(screen.getAllByText("140.3750").length).toBe(2);   // totals as given, debit and credit; nothing re-added on the client
    expect(screen.getAllByText("40.2500", { selector: "bdi" }).length).toBe(2);
    expect(screen.getByTestId("agg-partial-c-2")).toHaveTextContent(aggEn["lwb1.agg.scope.partial"]!);
    expect(screen.queryByTestId("agg-partial-c-1")).toBeNull();
    expect(screen.getByText(aggEn["lwb1.agg.partial_notice"]!)).toBeInTheDocument();
  });

  it("export is gated by the server: 501 aggregation_export_not_enabled is shown as that refusal, never as a file", async () => {
    const transport = fakeTransport(() => body);
    transport.download.mockRejectedValue(apiError(501, "aggregation_export_not_enabled"));
    let saved = 0;
    renderAgg(<ReportScreenProbe transport={transport} onSave={() => { saved += 1; }} />);
    await run();
    await screen.findAllByText("100.1250");
    await userEvent.click(screen.getByTestId("aggregation-trial-balance-export-csv"));
    expect(await screen.findByTestId("aggregation-trial-balance-export-error")).toHaveTextContent(aggEn["lwb1.export.error.aggregation_export_not_enabled"]!);
    expect(transport.download.mock.calls[0][0]).toBe("/api/v1/aggregation/trial-balance?from=2026-01-01&to=2026-12-31&format=csv&lang=en");
    expect(saved).toBe(0);
  });

  it("no partial notice for a fully visible answer; an empty company list shows the empty state", async () => {
    renderAgg(<AggregationTrialBalancePage transport={fakeTransport(() => ({ ...body, hasPartialScope: false, companies: [] }))} />);
    await run();
    expect(await screen.findByText(catalog.en["lwb1.state.empty"]!)).toBeInTheDocument();
    expect(screen.queryByText(aggEn["lwb1.agg.partial_notice"]!)).toBeNull();
  });

  it("refuses to send without both dates (required fields) and keeps the input", async () => {
    const transport = fakeTransport(() => body);
    renderAgg(<AggregationTrialBalancePage transport={transport} />);
    await userEvent.type(byLbl(aggEn["lwb1.agg.from"]!), "2026-01-01");
    await userEvent.click(screen.getByRole("button", { name: "Run report" }));
    expect(transport.getJson).not.toHaveBeenCalled();
    expect(screen.getByText(catalog.en["lwb1.field.required"]!)).toBeInTheDocument();
    expect(byLbl(aggEn["lwb1.agg.from"]!)).toHaveValue("2026-01-01");
  });

  it("QA-025: rejects an end date before the start and a non-existent date, keeps the input, sends nothing", async () => {
    const transport = fakeTransport(() => body);
    renderAgg(<AggregationTrialBalancePage transport={transport} />);
    await userEvent.type(byLbl(aggEn["lwb1.agg.from"]!), "2026-02-01");
    await userEvent.type(byLbl(aggEn["lwb1.agg.to"]!), "2026-01-01");
    await userEvent.click(screen.getByRole("button", { name: "Run report" }));
    expect(transport.getJson).not.toHaveBeenCalled();
    expect(screen.getByText(ui19RepEn["u19rep.date.range"]!)).toBeInTheDocument();
    expect(byLbl(aggEn["lwb1.agg.to"]!)).toHaveValue("2026-01-01");
    await userEvent.clear(byLbl(aggEn["lwb1.agg.to"]!));
    await userEvent.type(byLbl(aggEn["lwb1.agg.to"]!), "2026-02-30");
    await userEvent.click(screen.getByRole("button", { name: "Run report" }));
    expect(transport.getJson).not.toHaveBeenCalled();
    expect(screen.getByText(ui19RepEn["u19rep.date.invalid"]!)).toBeInTheDocument();
    await userEvent.clear(byLbl(aggEn["lwb1.agg.to"]!));
    await userEvent.type(byLbl(aggEn["lwb1.agg.to"]!), "2026-02-28");
    await userEvent.click(screen.getByRole("button", { name: "Run report" }));
    expect(transport.getJson).toHaveBeenCalledTimes(1);
  });

  it("403 forbidden shows the forbidden state, never data", async () => {
    renderAgg(<AggregationTrialBalancePage transport={fakeTransport(() => apiError(403, "forbidden"))} />);
    await run();
    expect(await screen.findByTestId("aggregation-trial-balance-forbidden")).toBeInTheDocument();
    expect(screen.queryAllByText("100.1250")).toHaveLength(0);
  });

  it("403 mfa_enrolment_required shows the enrolment text, not the no-permission state", async () => {
    renderAgg(<AggregationTrialBalancePage transport={fakeTransport(() => apiError(403, "mfa_enrolment_required"))} />);
    await run();
    expect(await screen.findByText(catalog.en["error.mfa_enrolment_required"]!)).toBeInTheDocument();
    expect(screen.queryByTestId("aggregation-trial-balance-forbidden")).toBeNull();
    expect(screen.queryByText(catalog.en["lwb1.state.forbidden"]!)).toBeNull();
  });

  it("501 shows the gated state", async () => {
    renderAgg(<AggregationTrialBalancePage transport={fakeTransport(() => apiError(501, "not_implemented"))} />);
    await run();
    expect(await screen.findByTestId("aggregation-trial-balance-gated-state")).toHaveTextContent(reportsEn["lwb1.gated.generic"] ?? catalog.en["lwb1.gated.generic"]!);
  });

  it.each([["mixed_base_currency", 409], ["base_currency_not_set", 409], ["company_database_unavailable", 503], ["invalid_selection", 400]] as const)("%s (%i) shows its own explanation with retry and no figures", async (code, status) => {
    renderAgg(<AggregationTrialBalancePage transport={fakeTransport(() => apiError(status, code))} />);
    await run();
    expect(await screen.findByText(aggEn[`lwb1.error.${code}`]!)).toBeInTheDocument();
    expect(screen.getByTestId("error-retry")).toBeInTheDocument();
  });

  it("QA-026: a failed aggregate run keeps the filter form and the typed dates, shows the reason in the report area and retries", async () => {
    renderAgg(<AggregationTrialBalancePage transport={fakeTransport(() => apiError(409, "mixed_base_currency"))} />);
    await run();
    expect(await screen.findByText(aggEn["lwb1.error.mixed_base_currency"]!)).toBeInTheDocument();
    expect(byLbl(aggEn["lwb1.agg.from"]!)).toHaveValue("2026-01-01");
    expect(screen.getByRole("button", { name: "Run report" })).toBeEnabled();
    expect(screen.queryByTestId("aggregation-trial-balance-table")).toBeNull();
  });

  it("401 mfa_step_up_required (selected company's MFA policy) is explained as a step-up, not as an ended session", async () => {
    renderAgg(<AggregationTrialBalancePage transport={fakeTransport(() => apiError(401, "mfa_step_up_required"))} />);
    await run();
    expect(await screen.findByText(aggEn["lwb1.error.mfa_step_up_required"]!)).toBeInTheDocument();
    expect(screen.queryByText(catalog.en["error.session_expired"]!)).toBeNull();
  });

  it("400 validation_failed on `to` marks the field with the range message", async () => {
    renderAgg(<AggregationTrialBalancePage transport={fakeTransport(() => apiError(400, "validation_failed", [{ field: "to", code: "invalid_range" }]))} />);
    await run();
    expect(await screen.findByText(catalog.en["lwb1.field.invalid_range"]!)).toBeInTheDocument();
    expect(byLbl(aggEn["lwb1.agg.to"]!)).toHaveValue("2026-12-31");
  });

  it("429 export_busy (shared admission gate) is shown as the export admission message", async () => {
    renderAgg(<AggregationTrialBalancePage transport={fakeTransport(() => apiError(429, "export_busy"))} />);
    await run();
    expect(catalog.en["lwb1.export.error.export_busy"]).toBeTruthy();
    expect(await screen.findByText(catalog.en["lwb1.export.error.export_busy"]!)).toBeInTheDocument();
  });

  it("Arabic RTL: labels, run and values stay LTR inside the RTL page", async () => {
    renderAgg(<AggregationTrialBalancePage transport={fakeTransport(() => body)} />, "ar");
    expect(document.documentElement.dir).toBe("rtl");
    expect(screen.getAllByText(aggAr["lwb1.agg.title"]!).length).toBeGreaterThan(0);
    await run("ar");
    const cell = (await screen.findAllByText("100.1250"))[0]!;
    expect(cell.tagName).toBe("BDI");
    expect(cell).toHaveAttribute("dir", "ltr");
    expect(within(screen.getByTestId("agg-partial-c-2")).getByText(aggAr["lwb1.agg.scope.partial"]!)).toBeInTheDocument();
  });

  it("English LTR", () => {
    renderAgg(<AggregationTrialBalancePage transport={fakeTransport(() => body)} />, "en");
    expect(document.documentElement.dir).toBe("ltr");
  });

  it("catalog parity and no collision with the existing catalogs", () => {
    expect(sameKeys(aggAr, aggEn)).toEqual({ onlyAr: [], onlyEn: [] });
    // the aggregation keys are part of the merged kit catalog now (catalog.ts); no other catalog may override their text
    for (const k of Object.keys(aggEn)) { expect(lwb1Catalog.en[k], k).toBe(aggEn[k]); expect(lwb1Catalog.ar[k], k).toBe(aggAr[k]); }
  });

  it("the keyboard alone runs the report (Enter submits the filter form)", async () => {
    const transport = fakeTransport(() => body);
    renderAgg(<AggregationTrialBalancePage transport={transport} />);
    await userEvent.type(byLbl(aggEn["lwb1.agg.from"]!), "2026-01-01");
    await userEvent.type(byLbl(aggEn["lwb1.agg.to"]!), "2026-12-31{Enter}");
    expect(transport.getJson).toHaveBeenCalledTimes(1);
  });

  it("through the LW report transport the aggregation path reaches the authenticated source unchanged", async () => {
    const calls: string[] = [];
    const transport = createReportTransport({ getJson: async <T,>(p: string) => { calls.push(p); return body as T; }, download: async () => new Blob() });
    renderAgg(<AggregationTrialBalancePage transport={transport} />);
    await run();
    expect((await screen.findAllByText("100.1250")).length).toBe(2);
    expect(calls).toEqual(["/api/v1/aggregation/trial-balance?from=2026-01-01&to=2026-12-31"]);
  });
});

describe("LW-V4 route table accepts every path the existing kit specs build", () => {
  const G = "11111111-2222-3333-4444-555555555555";
  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  const specs: ReportSpec<any, any>[] = [aggregationSpec, recurringRunsSpec, allocationPanelSpec, printLibrarySpec, standardTemplatesSpec, reportDesignsSpec, unmatchedSpec, differenceSpec, flagsSpec, chequeDueSpec,
    registerSpec, continuitySpec, balancesSpec, expirySpec, traceSpec, statementSpec, ageingSpec, clearingSpec, reconciliationSpec, branchSpec, costCenterSpec, taxSpec, stockValuationSpec, chequeReportSpec, flowSpec, movementSpec, dailySpec, bankReportSpec];
  it.each(specs.map((s) => [s.id, s] as const))("%s", (_id, spec) => {
    const values = Object.fromEntries(spec.filters.map((f) => [f.key, f.kind === "date" ? "2026-01-01" : f.kind === "checkbox" ? "true" : f.kind === "number" ? "1" : f.kind === "select" ? (f.options?.[0] ?? "x") : f.repeatable ? `${G},${G.replace(/1/g, "9")}` : G]));
    const paths: string[] = [];
    if (!spec.exportOnly) paths.push(buildQuery(spec, values, spec.paging ? { offset: 0, limit: 50 } : undefined));
    for (const format of spec.exports?.formats ?? []) paths.push(buildQuery(spec, values, undefined, { path: spec.exports?.path ?? spec.path, format, lang: "en" }));
    for (const p of paths) expect(matchLwPath(p), p).not.toBeNull();
  });
});
