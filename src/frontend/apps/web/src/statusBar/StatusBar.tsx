import type { CurrenciesResponse, HealthResponse, EntitlementsResponse, FiscalPeriod, FiscalYear } from "@hasm/api-client";
import { useI18n, useWorkspace, useWorkspaceRegion, type ViewMenuItem } from "@hasm/ui";
import { useEffect, useMemo, useRef, useState } from "react";
import { useAuth } from "../auth";
import { currencyName } from "../countries";
import { formatDateOnly } from "../format";
import { useDisplayFormat } from "../useDisplayFormat";
import { onNetworkError } from "./networkSignal";

/** Minimum gap between readiness checks, whatever the trigger (focus, visibility or network error; plan section 2.3). */
export const READINESS_MIN_INTERVAL_MS = 60_000;

export type Readiness = "ready" | "database_unavailable" | "unreachable" | "answered" | "checking";

/**
 * Connection readiness from `/api/v1/health/ready`: one check on mount, then only when the window gains focus or becomes visible, or after a network error
 * (rate limited). There is NO timer and no continuous polling. A check never overlaps another one. Runs only while the status bar is mounted (shown).
 */
export function useReadiness(check: () => Promise<Exclude<Readiness, "checking">>, enabled: boolean): Readiness {
  const [state, setState] = useState<Readiness>("checking");
  const checkRef = useRef(check);
  checkRef.current = check;
  useEffect(() => {
    if (!enabled) return;
    let live = true, busy = false, last = -Infinity;
    const run = (minGap: number) => {
      const now = Date.now();
      if (busy || now - last < minGap) return;
      busy = true; last = now;
      checkRef.current().then((r) => { if (live) setState(r); }, () => { if (live) setState("unreachable"); }).finally(() => { busy = false; });
    };
    run(0);
    const onFocus = () => run(READINESS_MIN_INTERVAL_MS);
    const onVisible = () => { if (document.visibilityState === "visible") run(READINESS_MIN_INTERVAL_MS); };
    window.addEventListener("focus", onFocus);
    document.addEventListener("visibilitychange", onVisible);
    const off = onNetworkError(() => run(READINESS_MIN_INTERVAL_MS));
    return () => { live = false; window.removeEventListener("focus", onFocus); document.removeEventListener("visibilitychange", onVisible); off(); };
  }, [enabled]);
  return state;
}

/** The fiscal period that contains `today` (the company's business date from the server). Nothing is guessed: no `today` or no matching period means none. */
export function currentFiscalPeriod(years: FiscalYear[], today: string | null): { year: FiscalYear; period: FiscalPeriod } | null {
  if (!today) return null;
  for (const year of years) for (const period of year.periods) if (period.startDate <= today && today <= period.endDate) return { year, period };
  return null;
}

/** Display body of the status bar. Each value appears only when the user may read it and the server returned it; nothing is invented. */
export function StatusBarContent() {
  const { t, locale } = useI18n();
  const auth = useAuth();
  const { format } = useDisplayFormat();
  const canCurrencies = auth.can("company.currencies.view");
  const canEdition = auth.can("company.settings.view");
  const canFiscal = auth.can("company.fiscalyears.view");
  const [currencies, setCurrencies] = useState<CurrenciesResponse | null>(null);
  const [entitlements, setEntitlements] = useState<EntitlementsResponse | null>(null);
  const [build, setBuild] = useState<HealthResponse | "unavailable" | null>(null);
  const [fiscal, setFiscal] = useState<{ year: FiscalYear; period: FiscalPeriod } | null>(null);
  const apiRef = useRef(auth.api);
  apiRef.current = auth.api;
  const errRef = useRef(auth.handleError);
  errRef.current = auth.handleError;

  const readiness = useReadiness(() => apiRef.current.getReadiness(), !auth.locked);

  useEffect(() => {
    let live = true;
    const api = apiRef.current;
    const swallow = (e: unknown) => { errRef.current(e); };
    api.getHealth().then((h) => { if (live) setBuild(h); }, (e) => { if (live) setBuild("unavailable"); swallow(e); });
    if (canCurrencies) api.getCurrencies().then((c) => { if (live) setCurrencies(c); }, swallow);
    if (canEdition) api.getEntitlements().then((e) => { if (live) setEntitlements(e); }, swallow);
    if (canFiscal) api.listFiscalYears().then((r) => { if (live) setFiscal(currentFiscalPeriod(r.years, r.today)); }, swallow);
    return () => { live = false; };
  }, [canCurrencies, canEdition, canFiscal]);

  const base = currencies?.baseCurrency ? currencyName(currencies.baseCurrency, currencies.currencies.find((c) => c.isBase)?.nameEn ?? currencies.baseCurrency, locale) : null;
  const editionKey = entitlements ? `dash.edition.${entitlements.edition}` : null;
  const edition = entitlements && editionKey ? (t(editionKey) === editionKey ? entitlements.edition : t(editionKey)) : null;
  /** Each value (user data, a date) is its own bidi-isolated run, so a Latin year name or number never reorders the rest of an Arabic line. */
  const item = (id: string, label: string, ...values: string[]) => (
    <span className="status-item" data-testid={`status-${id}`}><span className="status-label">{label}</span>{values.map((v, i) => <span key={i}> <bdi className="status-value">{v}</bdi></span>)}</span>
  );

  return (
    <div className="status-bar" role="status" aria-live="off">
      <span className={`status-item status-connection is-${readiness}`} data-testid="status-connection">
        <span className="status-dot" aria-hidden="true" />{t(`status.conn.${readiness}`)}
      </span>
      {auth.companyName && item("company", t("dash.company"), auth.companyName)}
      {base && item("currency", t("status.base_currency"), base)}
      {edition && item("edition", t("dash.edition"), edition)}
      {fiscal && item("period", t("status.period"), fiscal.year.name, t("status.period_n", { n: fiscal.period.number }), formatDateOnly(fiscal.period.startDate, format), formatDateOnly(fiscal.period.endDate, format))}
      {/* QA-011: the version, build id and channel exactly as the running server reports them (/api/v1/health); a missing value is said to be unavailable, never replaced by a default. */}
      {build && (build === "unavailable" || !build.version
        ? item("version", t("status.version"), t("u19shell.versionUnavailable"))
        : item("version", t("status.version"), build.version, ...(build.buildId ? [`${t("u19shell.build")} ${build.buildId}`] : []), ...(build.channel ? [`${t("u19shell.channel")} ${build.channel}`] : [])))}
    </div>
  );
}

/**
 * Registers the status bar as the `status` workspace region content and returns its View menu entry (a checkbox). Visibility is the workspace layout flag
 * `status.visible`, persisted through the PreferenceStore with the other layout flags; Focus Mode hides the bar without changing it.
 */
export function useStatusBarViewItem(): ViewMenuItem {
  const { t } = useI18n();
  const ws = useWorkspace();
  const title = t("workspace.status");
  const content = useMemo(() => <StatusBarContent />, []);
  useWorkspaceRegion("status", { title, content });
  return { id: "status", label: title, checked: ws.layout.status.visible, region: "status", onSelect: () => ws.toggle("status") };
}
