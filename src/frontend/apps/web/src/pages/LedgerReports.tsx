import { ApiError } from "@hasm/api-client";
import type { Account, Branch, CostCenter, FiscalYear, GeneralLedgerResponse, ReconciliationResponse, ReportComparison, ReportDefinitionInfo, ReportFormat, ReportQuery, TrialBalanceResponse } from "@hasm/api-client";
import { ColumnChooser, Combobox, DateInput, useColumnVisibility, Tabs, useI18n, type ColumnDef, contentLanguageOf } from "@hasm/ui";
import { useEffect, useMemo, useRef, useState, type CSSProperties, type FormEvent } from "react";
import { useRouteSearch } from "../router";
import { dateRangeErrors, isIsoDate } from "./Lw16/kit/reportSpec";
import { BackButton } from "../navHistory";
import { accountPickerOptions, branchPickerOptions, costCenterPickerOptions } from "../reportPickers";
import { useAuth } from "../auth";
import { Banner, Card, errorText, Field, Loading, PageHeader, saveBlob } from "../components";
import { formatDateOnly, formatRateText, isoMinorUnits } from "../format";
import { useDateDefault } from "../useCompanyToday";
import { localName, OPEN_JOURNAL_KEY } from "../ledgerCommon";
import { allZero, Amount, AmountCell, CollapsibleFilters, HideEmptyToggle, isolatedRange, ReportFormatProvider, ReportRow, ReportShell, ReportTable, useReportFormat } from "../reportComponents";

/**
 * Ledger reports (Phase 3.2B S6, completed in 3.3 S2): the trial balance and the general ledger, computed by the server from POSTED entries only (reversals net the originals out; nothing is estimated or cached).
 * The period is a fiscal year, a fiscal period or a date range; the trial balance can be compared with the previous period or year (actual values from the same engine, nothing invented). Amounts are the base-currency
 * amounts stored on the posted lines, shown as exact decimal text. Exports (CSV, and XLSX/PDF when the server offers them) contain the COMPLETE authorized result with the same options as the screen and need the separate
 * export permission. Every figure and every authorization rule comes from the server; nothing here filters data.
 */

type Tab = "tb" | "gl";
/** QA-036: the tab an explicit route asked for (`?tab=`); anything else keeps the default. */
const tabOf = (s: URLSearchParams): Tab | null => { const k = s.get("tab"); return k === "tb" || k === "gl" ? k : null; };
type Mode = "custom" | "year" | "period";
// A7-M1 (D-278): the default range is the company business year to date (useDateDefault), never the browser's or UTC's day.

const TB_COLUMNS = ["code", "name", "opening", "debit", "credit", "closing"] as const;
const TB_CMP_COLUMNS = ["cmpClosing", "change"] as const;
const GL_COLUMNS = ["date", "number", "account", "description", "currency", "debit", "credit", "rate", "baseDebit", "baseCredit", "running"] as const;
/**
 * Optional-column model (W1-S3, presentation only). Required columns (identity and the amounts a reader reconciles) cannot be hidden; hiding never changes the request,
 * the totals row or any amount. Exports follow the visible-column choice (REPORTING-REQUIREMENTS item 11); required columns are always exported.
 */
const TB_OPTIONAL = new Set<string>(["cmpClosing", "change"]);   // opening stays so that closing remains derivable; change needs the comparative column
const GL_OPTIONAL = new Set<string>(["description", "rate"]);     // currency and base amounts stay: foreign amounts need their currency and the running balance must reconcile
const defsOf = (keys: readonly string[], optional: Set<string>, extra: (k: string) => Partial<ColumnDef> = () => ({})): ColumnDef[] => keys.map((key) => ({ key, required: !optional.has(key), ...extra(key) }));

/** Screen column keys → the server's column keys (a screen column can map to several export columns). */
const SERVER_KEYS: Record<string, string[]> = { code: ["code"], name: ["nameAr", "nameEn"], opening: ["opening"], debit: ["debit"], credit: ["credit"], closing: ["closing"], cmpClosing: ["cmpClosing"], change: ["change"],
  date: ["date"], number: ["number"], account: [] /* QA-040: screen-only until the server export has an account column (Local dependency) */, description: ["description", "lineDescription"], currency: ["currency"], rate: ["rate"], baseDebit: ["baseDebit"], baseCredit: ["baseCredit"], running: ["runningBalance"] };

/** A translated message: field-level codes of a refused request first (for example an invalid sort), then the screen's own error texts. */
function reportError(t: (k: string) => string, e: unknown): string {
  if (e instanceof ApiError) {
    const code = e.details.fields?.[0]?.code;
    if (code) { const key = `rep.error.${code}`; if (t(key) !== key) return t(key); }
  }
  return errorText(t, e, "rep.error.");
}

/** Numeric columns: end-aligned, formatted with thousands separators and the currency's minor units (QA-19). */
const NUM_COLUMNS = new Set<string>(["opening", "debit", "credit", "closing", "cmpClosing", "change", "rate", "baseDebit", "baseCredit", "running"]);

export function LedgerReportsPage() {
  return <ReportFormatProvider><LedgerReportsScreen /></ReportFormatProvider>;
}

function LedgerReportsScreen() {
  const { t, locale } = useI18n();
  const fmt = useReportFormat();
  const [hideEmpty, setHideEmpty] = useState(false);
  const tRef = useRef(t);
  tRef.current = t;
  const auth = useAuth();
  const routeSearch = useRouteSearch();
  const requested = tabOf(routeSearch);
  const [tab, setTab] = useState<Tab>(requested ?? "tb");
  useEffect(() => { if (requested) setTab(requested); }, [requested]);
  const toDef = useDateDefault((d) => setF((f) => (f.to === d || f.mode !== "custom" ? f : { ...f, to: d })));
  const fromDef = useDateDefault((d) => setF((f) => (f.from === `${d.slice(0, 4)}-01-01` || f.mode !== "custom" ? f : { ...f, from: `${d.slice(0, 4)}-01-01` })));
  const year = toDef.today.slice(0, 4);
  const [f, setF] = useState({
    mode: "custom" as Mode, from: `${year}-01-01`, to: toDef.today, fiscalYearId: "", fiscalPeriodId: "", comparison: "none" as ReportComparison, branchId: "", costCenterId: "", accountId: "",
    includeZero: false, excludeClosing: false, maxLevel: "", sort: "code", grouping: "none" as "none" | "month",
  });
  const [accounts, setAccounts] = useState<Account[]>([]);
  const [branches, setBranches] = useState<Branch[]>([]);
  const [centers, setCenters] = useState<CostCenter[]>([]);
  const [years, setYears] = useState<FiscalYear[]>([]);
  const [defs, setDefs] = useState<ReportDefinitionInfo[]>([]);
  const [tb, setTb] = useState<TrialBalanceResponse | null>(null);
  const [gl, setGl] = useState<GeneralLedgerResponse | null>(null);
  const [rec, setRec] = useState<ReconciliationResponse | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [ready, setReady] = useState(false);
  const canExport = auth.canAny("company.ledgerreports.export");
  const canOpenEntry = auth.canAny("company.journal.view");

  useEffect(() => {
    void (async () => {
      try { setAccounts((await auth.api.listAccounts()).accounts); } catch { setAccounts([]); }
      try { setBranches((await auth.api.listBranches()).branches); } catch { setBranches([]); }
      try { setYears((await auth.api.listFiscalYears()).years ?? []); } catch { setYears([]); }
      try { setDefs((await auth.api.getReportDefinitions()).reports ?? []); } catch { setDefs([]); }
      try { setCenters((await auth.api.listCostCenters()).costCenters); }
      catch {
        // A cost-center-scoped viewer cannot list the administration tree: offer the cost centers the server allows them instead.
        try { setCenters((await auth.api.listAllocatableCostCenters()).costCenters.map((c) => ({ ...c, isGroup: false, isActive: true, canReceiveAllocations: true, hasChildren: false, revision: 0, createdAtUtc: "", updatedAtUtc: "" }))); } catch { setCenters([]); }
      }
      setReady(true);
    })();
  }, [auth.api]);

  const accountOptions = useMemo(() => accountPickerOptions(accounts, locale), [accounts, locale]);
  const branchOptions = useMemo(() => branchPickerOptions(branches, locale), [branches, locale]);
  const centerOptions = useMemo(() => costCenterPickerOptions(centers, locale), [centers, locale]);
  const def = defs.find((d) => d.id === (tab === "tb" ? "trial-balance" : "general-ledger"));
  const formats = (def?.formats ?? ["csv"]) as ReportFormat[];
  const selectedYear = years.find((y) => y.id === f.fiscalYearId);

  const query = (withPresentation: boolean): ReportQuery => {
    const base: ReportQuery = { branchId: f.branchId || undefined, costCenterId: f.costCenterId || undefined, excludeClosing: f.excludeClosing || undefined };
    if (f.mode === "period" && f.fiscalPeriodId) base.fiscalPeriodId = f.fiscalPeriodId;
    else if (f.mode === "year" && f.fiscalYearId) base.fiscalYearId = f.fiscalYearId;
    else { base.from = f.from; base.to = f.to; }
    if (!withPresentation) return base;
    if (tab === "tb") {
      if (f.comparison !== "none") base.comparison = f.comparison;
      if (f.maxLevel !== "") base.maxLevel = Number(f.maxLevel);
      if (f.sort !== "code") base.sort = f.sort;
    } else if (f.grouping !== "none") base.grouping = f.grouping;
    return base;
  };
  /** Export columns: the on-screen choice of optional columns is kept in the export (required columns are always present). */
  /** QA-040: code and name of an account from the already loaded chart; the code alone when the chart is unavailable (never an identifier). */
  const accountText = (id: string) => { const a = accounts.find((x) => x.id === id); return a ? `${a.code} — ${localName(a, locale)}` : "—"; };
  const exportColumns = (keys: readonly string[], vis: { isSelected(k: string): boolean }) => keys.filter((k) => vis.isSelected(k)).flatMap((k) => SERVER_KEYS[k] ?? []);

  const periodValid = f.mode === "custom" ? isIsoDate(f.from) && isIsoDate(f.to) && f.from <= f.to : f.mode === "year" ? !!f.fiscalYearId : !!f.fiscalPeriodId;
  const dateErr = f.mode === "custom" ? dateRangeErrors(f.from, f.to) : {};
  const valid = periodValid && (tab === "tb" || !!f.accountId);

  const run = async (action: () => Promise<void>) => {
    setBusy(true); setError(null);
    try { await action(); } catch (err) { if (!auth.handleError(err)) setError(reportError(tRef.current, err)); } finally { setBusy(false); }
  };
  async function show(e?: FormEvent, offset = 0) {
    e?.preventDefault();
    if (!valid) return;
    await run(async () => {
      setRec(null);
      if (tab === "tb") setTb(await auth.api.getTrialBalance({ ...query(true), includeZero: f.includeZero }));
      else setGl(await auth.api.getGeneralLedger(f.accountId, query(true), offset));
    });
  }
  async function download(format: ReportFormat) {
    await run(async () => {
      const keys = tab === "tb" ? [...TB_COLUMNS, ...(f.comparison !== "none" ? TB_CMP_COLUMNS : [])] : GL_COLUMNS;
      const q = { ...query(true), columns: exportColumns(keys, tab === "tb" ? tbVis : glVis), lang: (contentLanguageOf(locale) === "ar" ? "ar" : "en") as "ar" | "en" };
      let blob: Blob;
      if (tab === "tb") blob = format === "csv" ? await auth.api.downloadTrialBalanceCsv({ ...q, includeZero: f.includeZero }) : await auth.api.exportTrialBalance({ ...q, includeZero: f.includeZero }, format);
      else blob = format === "csv" ? await auth.api.downloadGeneralLedgerCsv(f.accountId, q) : await auth.api.exportGeneralLedger(f.accountId, q, format);
      saveBlob(blob, `${tab === "tb" ? "trial-balance" : "general-ledger"}-${f.mode === "custom" ? `${f.from}-${f.to}` : f.mode}.${format}`);
    });
  }
  async function reconcile() {
    await run(async () => setRec(await auth.api.getReconciliation(query(false))));
  }
  const openEntry = (entryId: string) => { try { sessionStorage.setItem(OPEN_JOURNAL_KEY, entryId); } catch { /* the journal simply opens its list */ } };

  const cmpOn = tb?.rows.some((r) => r.comparative) ?? false;
  const tbDefs = useMemo(() => defsOf([...TB_COLUMNS, ...TB_CMP_COLUMNS], TB_OPTIONAL, (k) => ({ ...(k === "change" ? { dependsOn: "cmpClosing" } : {}), unavailable: !cmpOn && (k === "cmpClosing" || k === "change") })), [cmpOn]);
  const glDefs = useMemo(() => defsOf(GL_COLUMNS, GL_OPTIONAL), []);
  const tbVis = useColumnVisibility("ledger.tb", tbDefs);
  const glVis = useColumnVisibility("ledger.gl", glDefs);
  const tbCols = tbVis.visibleKeys as (typeof TB_COLUMNS[number] | typeof TB_CMP_COLUMNS[number])[];
  const glCols = glVis.visibleKeys as (typeof GL_COLUMNS[number])[];
  const chooser = (vis: typeof tbVis) => <ColumnChooser visibility={vis} labelOf={(k) => t(`rep.col.${k}`)} testId="rep-columns" />;

  const filterSummary = f.mode === "custom" ? isolatedRange(`${formatDateOnly(f.from, fmt)} .. ${formatDateOnly(f.to, fmt)}`) : (selectedYear?.name ?? "");
  const actions = (
    <>
      <button type="submit" className="primary" disabled={!valid}>{t("rep.show")}</button>
      {canExport && formats.map((ext) => <button key={ext} type="button" disabled={!valid} data-testid={`rep-download-${ext}`} onClick={() => void download(ext)}>{t(`rep.download_${ext}`)}</button>)}
      <button type="button" disabled={!periodValid} data-testid="rep-reconcile" onClick={() => void reconcile()}>{t("rep.reconcile")}</button>
    </>
  );
  const range = (from: string, to: string) => `${formatDateOnly(from, fmt)} .. ${formatDateOnly(to, fmt)}`;

  if (!ready) return <Loading />;
  const body = (
    <>
      <Card>
        <form onSubmit={(e) => void show(e)} className="filters" data-testid="rep-form">
          <fieldset disabled={busy}>
            <CollapsibleFilters summary={filterSummary} actions={actions} persistId="ledger">
            {tab === "gl" && (
              <Field id="rep-account" size="L" label={t("rep.account")} required>
                {(a) => <Combobox id={a.id} describedBy={a["aria-describedby"]} required value={f.accountId} options={accountOptions} placeholder={t("jrn.choose_account")} onChange={(v) => setF({ ...f, accountId: v })} />}
              </Field>
            )}
            {years.length > 0 && (
              <Field id="rep-mode" size="M" label={t("rep.period_mode")}>
                {(a) => <select {...a} value={f.mode} onChange={(x) => setF({ ...f, mode: x.target.value as Mode })}><option value="custom">{t("rep.period_custom")}</option><option value="year">{t("rep.period_year")}</option><option value="period">{t("rep.period_period")}</option></select>}
              </Field>
            )}
            {f.mode !== "custom" && (
              <Field id="rep-year" size="L" label={t("rep.fiscal_year")} required>
                {(a) => <select {...a} value={f.fiscalYearId} onChange={(x) => setF({ ...f, fiscalYearId: x.target.value, fiscalPeriodId: "" })}><option value="">{t("rep.choose")}</option>{years.map((y) => <option key={y.id} value={y.id}>{y.name} ({y.startDate} .. {y.endDate})</option>)}</select>}
              </Field>
            )}
            {f.mode === "period" && (
              <Field id="rep-period" size="L" label={t("rep.fiscal_period")} required>
                {(a) => <select {...a} value={f.fiscalPeriodId} onChange={(x) => setF({ ...f, fiscalPeriodId: x.target.value })}><option value="">{t("rep.choose")}</option>{(selectedYear?.periods ?? []).map((p) => <option key={p.id} value={p.id}>{p.number} ({p.startDate} .. {p.endDate})</option>)}</select>}
              </Field>
            )}
            {f.mode === "custom" && (
              <>
                <Field id="rep-from" size="S" label={t("rep.from")} required error={dateErr.from ? t(dateErr.from) : undefined}>{(a) => <DateInput {...a} value={f.from} onChange={(v) => { fromDef.touch(); setF({ ...f, from: v }); }} />}</Field>
                <Field id="rep-to" size="S" label={t("rep.to")} required error={dateErr.to ? t(dateErr.to) : undefined}>{(a) => <DateInput {...a} value={f.to} onChange={(v) => { toDef.touch(); setF({ ...f, to: v }); }} />}</Field>
              </>
            )}
            {tab === "tb" && (
              <>
                <Field id="rep-comparison" size="M" label={t("rep.comparison")}>
                  {(a) => <select {...a} value={f.comparison} onChange={(x) => setF({ ...f, comparison: x.target.value as ReportComparison })}><option value="none">{t("rep.cmp_none")}</option><option value="previous_period">{t("rep.cmp_previous_period")}</option><option value="previous_year">{t("rep.cmp_previous_year")}</option></select>}
                </Field>
                <Field id="rep-level" size="S" label={t("rep.max_level")}>
                  {(a) => <select {...a} value={f.maxLevel} onChange={(x) => setF({ ...f, maxLevel: x.target.value })}><option value="">{t("rep.level_all")}</option>{[0, 1, 2, 3].map((n) => <option key={n} value={n}>{t("rep.level_n", { n: String(n + 1) })}</option>)}</select>}
                </Field>
                <Field id="rep-sort" size="M" label={t("rep.sort")}>
                  {(a) => <select {...a} value={f.sort} onChange={(x) => setF({ ...f, sort: x.target.value })}>{["code", "name", "closing_desc", "closing_asc"].map((s) => <option key={s} value={s}>{t(`rep.sort_${s}`)}</option>)}</select>}
                </Field>
              </>
            )}
            {tab === "gl" && (
              <Field id="rep-grouping" size="M" label={t("rep.grouping")}>
                {(a) => <select {...a} value={f.grouping} onChange={(x) => setF({ ...f, grouping: x.target.value as "none" | "month" })}><option value="none">{t("rep.group_none")}</option><option value="month">{t("rep.group_month")}</option></select>}
              </Field>
            )}
            <Field id="rep-branch" size="M" label={t("rep.branch")}>{(a) => <Combobox id={a.id} describedBy={a["aria-describedby"]} clearable value={f.branchId} options={branchOptions} placeholder={t("common.all")} onChange={(v) => setF({ ...f, branchId: v })} />}</Field>
            {centers.length > 0 && <Field id="rep-cc" size="M" label={t("rep.cost_center")}>{(a) => <Combobox id={a.id} describedBy={a["aria-describedby"]} clearable value={f.costCenterId} options={centerOptions} placeholder={t("common.all")} onChange={(v) => setF({ ...f, costCenterId: v })} />}</Field>}
            <div className="field"><label><input type="checkbox" checked={f.excludeClosing} onChange={(x) => setF({ ...f, excludeClosing: x.target.checked })} /> {t("rep.exclude_closing")}</label></div>
            {tab === "tb" && <div className="field"><label><input type="checkbox" checked={f.includeZero} onChange={(x) => setF({ ...f, includeZero: x.target.checked })} /> {t("rep.include_zero")}</label></div>}
            </CollapsibleFilters>
          </fieldset>
        </form>
      </Card>
      {error && <Banner kind="error" testId="rep-error">{error}</Banner>}
      {rec && (
        <Card title={t("rep.reconcile_title")}>
          <Banner kind={rec.allPassed ? "success" : "error"} testId="rep-rec-summary">{rec.allPassed ? t("rep.reconcile_ok") : t("rep.reconcile_failed")}</Banner>
          <ul data-testid="rep-rec-checks">
            {rec.checks.map((c) => (
              <li key={c.code} data-testid={`rep-rec-${c.code}`}>
                <strong>{t(`rep.check.${c.code}`)}</strong>: {t(`rep.status.${c.status}`)}{c.differences > 0 ? ` — ${t("rep.differences", { n: String(c.differences) })}` : ""}
                {c.samples.length > 0 && <ul>{c.samples.map((s, i) => <li key={i}><bdi dir="ltr">{s.code}</bdi> {s.item}: <bdi dir="ltr">{s.expected}</bdi> → <bdi dir="ltr">{s.actual}</bdi></li>)}</ul>}
              </li>
            ))}
          </ul>
        </Card>
      )}
      {tab === "tb" && tb && (() => {
        const mu = isoMinorUnits(tb.baseCurrency);
        const rows = hideEmpty ? tb.rows.filter((r) => !allZero(r.opening, r.debit, r.credit, r.closing, r.comparative?.opening, r.comparative?.debit, r.comparative?.credit, r.comparative?.closing, r.change)) : tb.rows;
        const hidden = tb.rows.length - rows.length;
        const cur = tb.period?.current;
        const cmp = tb.period?.comparative;
        return (
          <ReportShell testId="rep-tb-report" title={t("rep.trial_balance")} company={auth.companyName} period={range(cur?.from ?? tb.from, cur?.to ?? tb.to)} currency={tb.baseCurrency}
            facts={cmp ? [{ label: t("rep.comparative_period"), value: <>{isolatedRange(range(cmp.from, cmp.to))} ({cmp.label})</>, testId: "rep-comparative-period" }] : []}>
            {!tb.balanced && <Banner kind="warning" testId="rep-unbalanced">{t("rep.unbalanced_note")}</Banner>}
            <p className="hint">{t("rep.base_currency")}: <bdi dir="ltr">{tb.baseCurrency}</bdi> — {t("rep.posted_only")}</p>
            {tb.period?.comparativeUnavailable && <Banner kind="info" testId="rep-comparative-unavailable">{t(`rep.unavailable.${tb.period.comparativeUnavailable}`)}</Banner>}
            <div className="table-toolbar"><HideEmptyToggle checked={hideEmpty} onChange={setHideEmpty} hiddenCount={hidden} />{chooser(tbVis)}</div>
            <ReportTable testId="rep-tb-table" scrollLabel={t("rep.trial_balance")}>
              <thead><tr>{tbCols.map((k) => <th key={k} className={NUM_COLUMNS.has(k) ? "num" : undefined}>{t(`rep.col.${k}`)}</th>)}</tr></thead>
              <tbody>
                {rows.map((r) => (
                  <ReportRow key={r.accountId} testId={`rep-tb-${r.code}`} kind={r.isGroup ? "group" : "line"}>
                    {tbCols.map((k) => k === "code" ? <td key={k} className="report-code" style={{ "--lvl": r.level } as CSSProperties}><bdi dir="ltr">{r.code}</bdi></td>
                      : k === "name" ? <td key={k} className="report-name">{localName(r, locale)}</td>
                      : k === "cmpClosing" ? <AmountCell key={k} value={r.comparative?.closing} minDecimals={mu} />
                      : k === "change" ? <AmountCell key={k} value={r.change} minDecimals={mu} />
                      : <AmountCell key={k} value={r[k]} minDecimals={mu} />)}
                  </ReportRow>
                ))}
              </tbody>
              <tfoot><ReportRow kind="total" testId="rep-tb-total">{tbCols.map((k) => k === "code" ? <th key={k} colSpan={tbCols.includes("name") ? 2 : 1}>{t("jrn.total")}</th>
                : k === "name" ? null
                : k === "cmpClosing" ? <AmountCell key={k} value={tb.comparativeTotals?.closing} minDecimals={mu} />
                : k === "change" ? <td key={k} />
                : <AmountCell key={k} value={tb.totals[k]} minDecimals={mu} />)}</ReportRow></tfoot>
            </ReportTable>
            {tb.rows.length === 0 && <p data-testid="rep-empty">{t("rep.empty")}</p>}
          </ReportShell>
        );
      })()}
      {tab === "gl" && gl && (() => {
        const mu = isoMinorUnits(gl.baseCurrency);
        return (
          <ReportShell testId="rep-gl-report" title={t("rep.general_ledger")} company={auth.companyName} period={range(gl.from, gl.to)} currency={gl.baseCurrency}
            facts={[
              { label: t("rep.account"), value: <span data-testid="rep-gl-account">{accountText(gl.accountId)}</span> },
              { label: t("rep.opening"), value: <Amount value={gl.opening} minDecimals={mu} /> },
              { label: t("rep.closing"), value: <Amount value={gl.closing} minDecimals={mu} /> },
            ]}>
            <p className="hint">{gl.includesDescendants ? `${t("rep.includes_children")} — ` : ""}{t("rep.total_lines", { n: String(gl.totalLines) })} — {t("rep.posted_only")}</p>
            <div className="table-toolbar">{chooser(glVis)}</div>
            <ReportTable testId="rep-gl-table" scrollLabel={t("rep.general_ledger")}>
              <thead><tr>{glCols.map((k) => <th key={k} className={NUM_COLUMNS.has(k) ? "num" : undefined}>{t(k === "account" ? "u19acct.col_posting_account" : `rep.col.${k}`)}</th>)}</tr></thead>
              <tbody>
                {gl.lines.map((l, i) => (
                  <ReportRow key={`${l.entryId}-${i}`} testId={`rep-gl-row-${i}`}>
                    {glCols.map((k) => k === "date" ? <td key={k}><bdi dir="ltr">{formatDateOnly(l.entryDate, fmt)}</bdi></td>
                      : k === "number" ? <td key={k}>{canOpenEntry ? <a href="#/accounting/journal" data-testid={`rep-gl-open-${i}`} onClick={() => openEntry(l.entryId)}><bdi dir="ltr">{l.number}</bdi></a> : <bdi dir="ltr">{l.number}</bdi>}</td>
                      : k === "account" ? <td key={k} data-testid={`rep-gl-account-${i}`}>{accountText(l.accountId)}</td>
                      : k === "description" ? <td key={k}>{l.lineDescription ?? l.entryDescription ?? ""}</td>
                      : k === "currency" ? <td key={k}><bdi dir="ltr">{l.currency}</bdi></td>
                      : k === "rate" ? <td key={k} className="num"><bdi dir="ltr">{formatRateText(l.rate, fmt)}</bdi></td>
                      : k === "running" ? <AmountCell key={k} value={l.runningBalance} minDecimals={mu} />
                      : k === "debit" || k === "credit" ? <AmountCell key={k} value={l[k]} minDecimals={isoMinorUnits(l.currency)} />
                      : <AmountCell key={k} value={l[k]} minDecimals={mu} />)}
                  </ReportRow>
                ))}
              </tbody>
            </ReportTable>
            {gl.lines.length === 0 && <p data-testid="rep-empty">{t("rep.empty")}</p>}
            {gl.totalLines > gl.offset + gl.lines.length && <button type="button" onClick={() => void show(undefined, gl.offset + gl.lines.length)}>{t("rep.next_page")}</button>}
            {gl.offset > 0 && <button type="button" onClick={() => void show(undefined, Math.max(0, gl.offset - 200))}>{t("rep.prev_page")}</button>}
          </ReportShell>
        );
      })()}
    </>
  );
  return (
    <>
      <PageHeader title={t("rep.title")} description={t("rep.subtitle")} actions={<BackButton fallback="/accounting/report-center" />} />
      <Tabs label={t("rep.title")} value={tab} onChange={(id) => setTab(id as Tab)} testId="rep-tabs" tabs={[
        { id: "tb", label: t("rep.trial_balance"), content: tab === "tb" ? body : null },
        { id: "gl", label: t("rep.general_ledger"), content: tab === "gl" ? body : null },
      ]} />
    </>
  );
}
