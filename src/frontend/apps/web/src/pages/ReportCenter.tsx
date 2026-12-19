import { useScreenRefresh } from "../screenRefresh";
import type { ReportDefinitionInfo } from "@hasm/api-client";
import { useI18n, contentLanguageOf } from "@hasm/ui";
import { useCallback, useEffect, useRef, useState } from "react";
import { useAuth } from "../auth";
import { Banner, Card, ErrorState, errorText, Loading, PageHeader, useLoadRetry } from "../components";
import { navigate } from "../router";
import { registeredLauncherMap } from "../screenRegistry";

/**
 * Report center (Phase 3.3 S6): discovery of the reports the signed-in user may view, from the server's stable report definitions (the same definitions the future visual Report Designer will build on). Each card
 * shows the report, its parameters, the export formats the server offers and whether this user may export; opening it goes to the one shared screen of that report. The list is decided by the server (permissions),
 * never by this screen. The visual Report Designer itself is a later deliverable.
 */

/** QA-036: each card names its exact tab through the route (`?tab=` on the ledger reports, `?kind=` on the financial statements), so a screen's default tab can never replace the report that was asked for. */
const SCREEN: Record<string, string> = { "trial-balance": "/accounting/reports?tab=tb", "general-ledger": "/accounting/reports?tab=gl", "profit-and-loss": "/accounting/statements?kind=profit-and-loss", "balance-sheet": "/accounting/statements?kind=balance-sheet", "trading-account": "/accounting/statements?kind=trading-account", "cash-movement": "/accounting/cash-movement", ...registeredLauncherMap() };

export function ReportCenterPage() {
  const { t, locale } = useI18n();
  const tRef = useRef(t);
  tRef.current = t;
  const auth = useAuth();
  const [reports, setReports] = useState<ReportDefinitionInfo[] | null>(null);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    try { setReports((await auth.api.getReportDefinitions()).reports); setError(null); }
    catch (e) { if (!auth.handleError(e)) setError(errorText(tRef.current, e, "rep.error.")); }
  }, [auth.api]); // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { void load(); }, [load]);

  useScreenRefresh(load);
  const retry = useLoadRetry(load, !!reports && !error);
  if (error) return <ErrorState title={t("rc.title")} message={error} testId="rc-error" {...retry} />;
  if (!reports) return <Loading />;
  return (
    <>
      <PageHeader title={t("rc.title")} description={t("rc.subtitle")} />
      {reports.length === 0 ? <Banner kind="info" testId="rc-none">{t("rc.none")}</Banner> : (
        <div className="cards" data-testid="rc-list">
          {reports.map((r) => (
            <Card key={r.id} title={contentLanguageOf(locale) === "en" ? r.titleEn : r.titleAr}>
              <div data-testid={`rc-${r.id}`}>
                <p className="hint">{t("rc.formats")}: {r.formats.map((f) => f.toUpperCase()).join(" · ")} — {r.canExport ? t("rc.can_export") : t("rc.cannot_export")}</p>
                <p className="hint">{t("rc.parameters")}: {r.parameters.map((p) => (contentLanguageOf(locale) === "en" ? p.titleEn : p.titleAr) ?? p.name).join(t("list.separator"))}</p>
                <p className="hint">{[r.supportsComparison ? t("rc.comparison") : null, r.supportsGrouping ? t("rc.grouping") : null].filter(Boolean).join(" · ")}</p>
                <button type="button" className="primary" onClick={() => navigate(SCREEN[r.id] ?? "/accounting/reports")}>{t("rc.open")}</button>
              </div>
            </Card>
          ))}
        </div>
      )}
      <Banner kind="info" testId="rc-designer-note">{t("rc.designer_note")}</Banner>
    </>
  );
}
