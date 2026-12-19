import { ApiError, createReportTransport, type LwReportTransport } from "@hasm/api-client";
import { contentLanguageOf, useI18n } from "@hasm/ui";
import { useEffect, useMemo, useState, type ComponentType } from "react";
import { useAuth } from "../auth";
import { cashAccountName } from "./CashAccounts";
import { EntityLookupProvider, type EntityLookups } from "./Lw16/kit/EntityPicker";
import { OperationalReportsPage } from "./Lw16/operational-reports/OperationalReportsPage";
import { ReceivablesStatementPage, AgeingExportPage } from "./Lw16/receivables-statement/ReceivablesStatementPage";
import { ChequeReportPage, StockValuationExportPage } from "./Lw16/export-reports/ExportReportPages";
import { AggregationTrialBalancePage } from "./Lw16/aggregation/AggregationTrialBalancePage";
import { BankReconciliationReportPage } from "./Lw16/bank-reconciliation-report/BankReconciliationReportPage";
import { CommercialReconciliationPage } from "./Lw16/commercial-reconciliation/CommercialReconciliationPage";
import { DailyTransactionsPage } from "./Lw16/daily-transactions/DailyTransactionsPage";
import { DocumentMovementPage } from "./Lw16/document-movement/DocumentMovementPage";
import { DocumentFlowPage } from "./Lw16/document-flow/DocumentFlowPage";
import { TrackingReportsPage } from "./Lw16/tracking-reports/TrackingReportsPage";
import { NumberingRegisterPage } from "./Lw16/numbering-register/NumberingRegisterPage";
import { ChequeDueAlertsPage } from "./Lw27/cheque-due-alerts/ChequeDueAlertsPage";
import { RecurringRunsPage } from "./Lw26/recurring-runs/RecurringRunsPage";
import { PrintLibraryPage } from "./Lw26/print-library/PrintLibraryPage";
import { StandardTemplatesPage } from "./Lw26/print-library/StandardTemplatesPage";
import { StatementImportPage, type BankAccountOption } from "./Lw26/bank-workbench/StatementImportPage";

/**
 * Route hosts of the registered Lw16/Lw26/Lw27 screens (CLEARANCE-C1 section 4 item 2, Q-L34). A registry entry's `element` is a plain node built at module load and cannot
 * hold the authenticated client, so each entry is a thin host: it reads the session client inside the route, builds the report transport over it
 * (`createReportTransport`, never a raw fetch) and renders the delivered page UNCHANGED with `auth.can` as the display-only capability probe. Nothing here decides
 * a permission: the route gate of the shell and the server decide, the probe only hides controls.
 */
type Probe = (permission: string) => boolean;
type ReportPage = ComponentType<{ transport: LwReportTransport; can?: Probe }>;

function useTransport(): LwReportTransport {
  const { api } = useAuth();
  return useMemo(() => createReportTransport(api), [api]);
}

/** QA-L34-M5: record lookups for the id filters of the report screens, built on the existing authenticated loaders only (a viewer who may not list a kind: the picker detects the refused or failed lookup and falls back to the plain id field with a hint, for list kinds and for parties and items alike). */
function useReportLookups(): EntityLookups {
  const { api } = useAuth();
  const { locale } = useI18n();
  return useMemo<EntityLookups>(() => {
    const line = (code: string, a: string | null, b: string | null) => `${code} — ${(contentLanguageOf(locale) === "en" ? b || a : a || b) ?? code}`;
    return {
      list: {
        branch: async () => (await api.listBranches()).branches.map((x) => ({ id: x.id, label: line(x.code, x.nameAr, x.nameEn) })),
        warehouse: async () => (await api.listWarehouses()).warehouses.map((x) => ({ id: x.id, label: line(x.code, x.nameAr, x.nameEn) })),
        costCenter: async () => (await api.listCostCenters()).costCenters.map((x) => ({ id: x.id, label: line(x.code, x.nameAr, x.nameEn) })),
      },
      search: {
        party: async (text) => { const r = await api.listParties({ search: text || undefined, limit: 50, offset: 0 }); return { items: r.parties.map((x) => ({ id: x.id, label: `\u2068${x.code}\u2069 — \u2068${x.displayName}\u2069` })), total: r.total }; },
        item: async (text) => { const r = await api.listInventoryItems({ search: text || undefined, limit: 50 }); return { items: r.items.map((x) => ({ id: x.id, label: line(x.code, x.nameAr, x.nameEn) })), total: r.total }; },
      },
    };
  }, [api, locale]);
}

function reportHost(Page: ReportPage, displayName: string): ComponentType {
  const Host = () => {
    const transport = useTransport();
    const { can } = useAuth();
    const lookups = useReportLookups();
    return <EntityLookupProvider value={lookups}><Page transport={transport} can={can} /></EntityLookupProvider>;
  };
  Host.displayName = displayName;
  return Host;
}

export const OperationalReportsRoute = reportHost(OperationalReportsPage, "OperationalReportsRoute");
export const ReceivablesStatementRoute = reportHost(ReceivablesStatementPage, "ReceivablesStatementRoute");
export const AgeingExportRoute = reportHost(AgeingExportPage, "AgeingExportRoute");
export const ChequeReportRoute = reportHost(ChequeReportPage, "ChequeReportRoute");
export const ChequeDueAlertsRoute = reportHost(ChequeDueAlertsPage, "ChequeDueAlertsRoute");
export const BankReconciliationReportRoute = reportHost(BankReconciliationReportPage, "BankReconciliationReportRoute");
export const CommercialReconciliationRoute = reportHost(CommercialReconciliationPage, "CommercialReconciliationRoute");
export const DailyTransactionsRoute = reportHost(DailyTransactionsPage, "DailyTransactionsRoute");
export const DocumentMovementRoute = reportHost(DocumentMovementPage, "DocumentMovementRoute");
export const DocumentFlowRoute = reportHost(DocumentFlowPage, "DocumentFlowRoute");
export const StockValuationRoute = reportHost(StockValuationExportPage, "StockValuationRoute");
export const TrackingReportsRoute = reportHost(TrackingReportsPage, "TrackingReportsRoute");
export const NumberingRegisterRoute = reportHost(NumberingRegisterPage, "NumberingRegisterRoute");
export const RecurringRunsRoute = reportHost(RecurringRunsPage, "RecurringRunsRoute");
export const PrintLibraryRoute = reportHost(PrintLibraryPage, "PrintLibraryRoute");
export const StandardTemplatesRoute = reportHost(StandardTemplatesPage, "StandardTemplatesRoute");

/** The aggregation page takes no probe: it serves one cross-company report that has no company of its own (the server decides alone). */
export function AggregationRoute() {
  return <AggregationTrialBalancePage transport={useTransport()} />;
}

const STATEMENT_PATH = /^\/api\/v1\/company\/bank-reconciliation\/accounts\/([^/]+)\/statements$/;

/** Statement import (Screen A): the upload goes through the shared client (cookie on Web, bearer on Desktop), the bank accounts come from the company's cash-account list. */
export function StatementImportRoute() {
  const auth = useAuth();
  const { locale } = useI18n();
  const [accounts, setAccounts] = useState<readonly BankAccountOption[]>([]);
  const transport = useMemo(() => ({
    postCsv: async <T,>(path: string, file: Blob) => {
      const m = STATEMENT_PATH.exec(path);
      if (!m) throw new ApiError(400, "path_not_allowed");
      return auth.api.postStatementCsv<T>(m[1]!, file);
    },
  }), [auth.api]);
  useEffect(() => {
    let live = true;
    void (async () => {
      try {
        const r = await auth.api.listCashAccounts();
        if (live) setAccounts(r.accounts.filter((a) => a.kind === "bank" && a.isActive).map((a) => ({ id: a.id, code: a.code, label: cashAccountName(a, locale) })));
      } catch (e) {
        auth.handleError(e);                                                                   // the list needs its own permission: without it the chooser stays empty and the server still decides the upload
      }
    })();
    return () => { live = false; };
  }, [auth.api, locale]);                                                                      // eslint-disable-line react-hooks/exhaustive-deps
  return <StatementImportPage transport={transport} accounts={accounts} can={auth.can} />;
}
