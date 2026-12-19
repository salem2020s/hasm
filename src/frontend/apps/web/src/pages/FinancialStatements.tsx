import { ApiError } from "@hasm/api-client";
import type { Branch, CostCenter, FiscalYear, ReportComparison, ReportDefinitionInfo, ReportFormat, StatementKind, StatementMappingVersionInfo, StatementQuery, StatementResponse } from "@hasm/api-client";
import { ColumnChooser, Combobox, DateInput, useColumnVisibility, Tabs, useI18n, type ColumnDef, contentLanguageOf } from "@hasm/ui";
import { useEffect, useMemo, useRef, useState, type FormEvent } from "react";
import { useAuth } from "../auth";
import { Banner, Card, errorText, Field, Loading, PageHeader, saveBlob } from "../components";
import { formatAmountText, formatDateOnly, isoMinorUnits, isZeroAmount } from "../format";
import { useDateDefault } from "../useCompanyToday";
import { localName } from "../ledgerCommon";
import { Amount, AmountCell, CollapsibleFilters, HideEmptyToggle, isolatedRange, ReportFormatProvider, ReportRow, ReportSectionRow, ReportShell, ReportTable, useReportFormat, visibleStatementLines } from "../reportComponents";
import { dateRangeErrors, isIsoDate } from "./Lw16/kit/reportSpec";
import { navigate, useRouteSearch } from "../router";
import { branchPickerOptions, costCenterPickerOptions } from "../reportPickers";
import { BackButton } from "../navHistory";

/**
 * Financial statements (Phase 3.3 S3): Profit and Loss, Balance Sheet and Trading Account / Cost of Sales, computed by the server from POSTED ledger data with the company's versioned classification. A statement whose
 * accounts are not all classified is shown as INCOMPLETE (unclassified accounts appear in their own block, never dropped), a statement that does not apply says why, and the reconciliation checks are shown. Exports
 * (CSV, XLSX, PDF as offered by the server) hold the complete authorized result and need the separate export permission. Nothing here computes or filters a figure.
 */

type Mode = "custom" | "year" | "period";
const KINDS: StatementKind[] = ["profit-and-loss", "balance-sheet", "trading-account"];
/** QA-036: the statement an explicit route asked for (`?kind=`); anything else keeps the default. */
const kindOf = (s: URLSearchParams): StatementKind | null => { const k = s.get("kind"); return KINDS.find((x) => x === k) ?? null; };
/** Presentation-only column model (W1-S3): the item and amount columns are required; the comparative and change columns are optional and never affect totals or exports. */
const COMPARATIVE_DEFS: ColumnDef[] = [{ key: "item", required: true }, { key: "amount", required: true }, { key: "comparative" }, { key: "change", dependsOn: "comparative" }];
// A7-M1 (D-278): the default range is the company business year to date (useDateDefault), never the browser's or UTC's day.

/** QA-032: a statement line key without a catalogue title is never shown as a raw snake_case id; words are split and capitalised (the server owns the real title: recorded dependency). */
const humanKey = (key: string) => { const w = key.replace(/^total_/, "").replace(/[_-]+/g, " ").trim(); return (key.startsWith("total_") ? "Total " : "") + w.charAt(0).toUpperCase() + w.slice(1); };

function statementError(t: (k: string) => string, e: unknown): string {
  if (e instanceof ApiError) {
    const code = e.details.fields?.[0]?.code;
    if (code) { const key = `rep.error.${code}`; if (t(key) !== key) return t(key); }
    const own = `st.error.${e.code}`;
    if (t(own) !== own) return t(own);
  }
  return errorText(t, e, "rep.error.");
}

export function FinancialStatementsPage() {
  return <ReportFormatProvider><FinancialStatementsScreen /></ReportFormatProvider>;
}

function FinancialStatementsScreen() {
  const { t, locale } = useI18n();
  const fmt = useReportFormat();
  const [hideEmpty, setHideEmpty] = useState(false);
  const tRef = useRef(t);
  tRef.current = t;
  const auth = useAuth();
  const toDef = useDateDefault((d) => setF((f) => (f.to === d || f.mode !== "custom" ? f : { ...f, to: d })));
  const fromDef = useDateDefault((d) => setF((f) => (f.from === `${d.slice(0, 4)}-01-01` || f.mode !== "custom" ? f : { ...f, from: `${d.slice(0, 4)}-01-01` })));
  const year = toDef.today.slice(0, 4);
  const routeSearch = useRouteSearch();
  const requested = kindOf(routeSearch);
  const [kind, setKind] = useState<StatementKind>(requested ?? "profit-and-loss");
  useEffect(() => { if (requested) setKind((k) => { if (k === requested) return k; showSeq.current += 1; tabSeq.current += 1; setData(null); setBusy(false); setError(null); return requested; }); }, [requested]);
  const [f, setF] = useState({ mode: "custom" as Mode, from: `${year}-01-01`, to: toDef.today, fiscalYearId: "", fiscalPeriodId: "", comparison: "none" as ReportComparison, branchId: "", costCenterId: "", mappingVersion: "" });
  const [years, setYears] = useState<FiscalYear[]>([]);
  const [branches, setBranches] = useState<Branch[]>([]);
  const [centers, setCenters] = useState<CostCenter[]>([]);
  const [versions, setVersions] = useState<StatementMappingVersionInfo[]>([]);
  const [defs, setDefs] = useState<ReportDefinitionInfo[]>([]);
  const [data, setData] = useState<StatementResponse | null>(null);
  const tabSeq = useRef(0); // bumped on a tab switch: an export still running for the old tab reports nothing under the new one
  const showSeq = useRef(0); // stale-response guard (F-033): a switched tab or a newer Show supersedes any report still loading
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [ready, setReady] = useState(false);
  const colDefs = useMemo(() => COMPARATIVE_DEFS, []);
  const cols = useColumnVisibility("statements", colDefs);
  const canExport = auth.canAny("company.financialstatements.export");
  const canMap = auth.can("company.statementmapping.view");

  useEffect(() => {
    void (async () => {
      try { setYears((await auth.api.listFiscalYears()).years ?? []); } catch { setYears([]); }
      try { setBranches((await auth.api.listBranches()).branches); } catch { setBranches([]); }
      try { setCenters((await auth.api.listCostCenters()).costCenters); } catch { setCenters([]); }
      try { setDefs((await auth.api.getReportDefinitions()).reports ?? []); } catch { setDefs([]); }
      if (canMap) { try { setVersions((await auth.api.listStatementMappingVersions()).versions ?? []); } catch { setVersions([]); } }
      setReady(true);
    })();
  }, [auth.api, canMap]);

  const branchOptions = useMemo(() => branchPickerOptions(branches, locale), [branches, locale]);
  const centerOptions = useMemo(() => costCenterPickerOptions(centers, locale), [centers, locale]);
  const formats = (defs.find((d) => d.id === kind)?.formats ?? ["csv"]) as ReportFormat[];
  const selectedYear = years.find((y) => y.id === f.fiscalYearId);
  const periodValid = f.mode === "custom" ? (kind === "balance-sheet" || isIsoDate(f.from)) && isIsoDate(f.to) && f.from <= f.to : f.mode === "year" ? !!f.fiscalYearId : !!f.fiscalPeriodId;
  const asOf = kind === "balance-sheet";
  const dateErr = f.mode === "custom" ? dateRangeErrors(asOf ? "" : f.from, f.to) : {};

  const query = (): StatementQuery => {
    const q: StatementQuery = { branchId: f.branchId || undefined, costCenterId: f.costCenterId || undefined };
    if (f.mode === "period" && f.fiscalPeriodId) q.fiscalPeriodId = f.fiscalPeriodId;
    else if (f.mode === "year" && f.fiscalYearId) q.fiscalYearId = f.fiscalYearId;
    else { q.from = f.from; q.to = f.to; }
    if (f.comparison !== "none") q.comparison = f.comparison;
    if (f.mappingVersion) q.mappingVersion = Number(f.mappingVersion);
    return q;
  };
  const run = async (action: () => Promise<void>, stale: () => boolean = () => false) => {
    setBusy(true); setError(null);
    try { await action(); } catch (err) { if (!auth.handleError(err) && !stale()) setError(statementError(tRef.current, err)); } finally { if (!stale()) setBusy(false); }
  };
  const show = async (e?: FormEvent) => { e?.preventDefault(); if (!periodValid) return; const seq = ++showSeq.current; await run(async () => { const r = await auth.api.getStatement(kind, query()); if (seq === showSeq.current) setData(r); }, () => seq !== showSeq.current); };
  const download = async (format: ReportFormat) => { const tab = tabSeq.current; await run(async () => saveBlob(await auth.api.exportStatement(kind, { ...query(), lang: contentLanguageOf(locale) === "ar" ? "ar" : "en" }, format), `${kind}-${f.mode === "custom" ? `${f.from}-${f.to}` : f.mode}.${format}`), () => tab !== tabSeq.current); };

  const lineTitle = (key: string) => {
    const k = `st.line.${key}`;
    if (t(k) !== k) return t(k);
    if (key.startsWith("total_")) { const base = `st.line.${key.slice(6)}`; return t(base) !== base ? `${t("st.total")} ${t(base)}` : humanKey(key); }
    return humanKey(key);
  };
  const statusText = (s: string) => t(`st.status.${s}`);
  const mappingLabel = data?.mapping ? t("st.mapping_version_n", { n: String(data.mapping.versionNo) }) : t("st.mapping_none");

  const range = (from: string, to: string) => `${formatDateOnly(from, fmt)} .. ${formatDateOnly(to, fmt)}`;
  const filterSummary = f.mode === "custom" ? isolatedRange(asOf ? formatDateOnly(f.to, fmt) : range(f.from, f.to)) : (selectedYear?.name ?? "");
  const actions = (
    <>
      <button type="submit" className="primary" disabled={!periodValid}>{t("rep.show")}</button>
      {canExport && formats.map((ext) => <button key={ext} type="button" disabled={!periodValid} data-testid={`st-download-${ext}`} onClick={() => void download(ext)}>{t(`rep.download_${ext}`)}</button>)}
    </>
  );

  if (!ready) return <Loading />;
  const body = (
    <>
      <Card>
        <form onSubmit={(e) => void show(e)} className="filters" data-testid="st-form">
          <fieldset disabled={busy}>
            <CollapsibleFilters summary={filterSummary} actions={actions} persistId="statements">
            {years.length > 0 && (
              <Field id="st-mode" size="M" label={t("rep.period_mode")}>
                {(a) => <select {...a} value={f.mode} onChange={(x) => setF({ ...f, mode: x.target.value as Mode })}><option value="custom">{t("rep.period_custom")}</option><option value="year">{t("rep.period_year")}</option><option value="period">{t("rep.period_period")}</option></select>}
              </Field>
            )}
            {f.mode !== "custom" && (
              <Field id="st-year" size="L" label={t("rep.fiscal_year")} required>
                {(a) => <select {...a} value={f.fiscalYearId} onChange={(x) => setF({ ...f, fiscalYearId: x.target.value, fiscalPeriodId: "" })}><option value="">{t("rep.choose")}</option>{years.map((y) => <option key={y.id} value={y.id}>{y.name} ({y.startDate} .. {y.endDate})</option>)}</select>}
              </Field>
            )}
            {f.mode === "period" && (
              <Field id="st-period" size="L" label={t("rep.fiscal_period")} required>
                {(a) => <select {...a} value={f.fiscalPeriodId} onChange={(x) => setF({ ...f, fiscalPeriodId: x.target.value })}><option value="">{t("rep.choose")}</option>{(selectedYear?.periods ?? []).map((p) => <option key={p.id} value={p.id}>{p.number} ({p.startDate} .. {p.endDate})</option>)}</select>}
              </Field>
            )}
            {f.mode === "custom" && (
              <>
                {!asOf && <Field id="st-from" size="S" label={t("rep.from")} required error={dateErr.from ? t(dateErr.from) : undefined}>{(a) => <DateInput {...a} value={f.from} onChange={(v) => { fromDef.touch(); setF({ ...f, from: v }); }} />}</Field>}
                <Field id="st-to" size="S" label={asOf ? t("st.as_of") : t("rep.to")} required error={dateErr.to ? t(dateErr.to) : undefined}>{(a) => <DateInput {...a} value={f.to} onChange={(v) => { toDef.touch(); setF({ ...f, to: v }); }} />}</Field>
              </>
            )}
            <Field id="st-comparison" size="M" label={t("rep.comparison")}>
              {(a) => <select {...a} value={f.comparison} onChange={(x) => setF({ ...f, comparison: x.target.value as ReportComparison })}><option value="none">{t("rep.cmp_none")}</option><option value="previous_period">{t("rep.cmp_previous_period")}</option><option value="previous_year">{t("rep.cmp_previous_year")}</option></select>}
            </Field>
            <Field id="st-branch" size="M" label={t("rep.branch")}>{(a) => <Combobox id={a.id} describedBy={a["aria-describedby"]} clearable value={f.branchId} options={branchOptions} placeholder={t("common.all")} onChange={(v) => setF({ ...f, branchId: v })} />}</Field>
            {centers.length > 0 && <Field id="st-cc" size="M" label={t("rep.cost_center")}>{(a) => <Combobox id={a.id} describedBy={a["aria-describedby"]} clearable value={f.costCenterId} options={centerOptions} placeholder={t("common.all")} onChange={(v) => setF({ ...f, costCenterId: v })} />}</Field>}
            {versions.length > 0 && (
              <Field id="st-version" size="M" label={t("st.mapping_version")}>
                {(a) => <select {...a} value={f.mappingVersion} onChange={(x) => setF({ ...f, mappingVersion: x.target.value })}><option value="">{t("st.mapping_current")}</option>{versions.map((v) => <option key={v.id} value={v.versionNo}>{t("st.mapping_version_n", { n: String(v.versionNo) })} — {v.createdAtUtc.slice(0, 10)}</option>)}</select>}
              </Field>
            )}
            </CollapsibleFilters>
          </fieldset>
        </form>
      </Card>
      {error && <Banner kind="error" testId="st-error">{error}</Banner>}
      {data && (() => {
        const mu = isoMinorUnits(data.baseCurrency);
        const shown = visibleStatementLines(data.lines, hideEmpty);
        const showCmp = data.hasComparative && cols.isVisible("comparative");
        const showChange = data.hasComparative && cols.isVisible("change");
        const colSpan = 2 + (showCmp ? 1 : 0) + (showChange ? 1 : 0);
        const cmp = data.period.comparative;
        return (
          <ReportShell testId="st-report" title={t(`st.tab.${data.kind}`)} company={auth.companyName} periodLabel={data.asOf ? t("st.as_of") : t("st.period")}
            period={data.asOf ? formatDateOnly(data.period.current.to, fmt) : range(data.period.current.from, data.period.current.to)} currency={data.baseCurrency}
            facts={[
              { label: t("st.mapping_version"), value: <span data-testid="st-mapping">{mappingLabel}</span>, testId: "st-meta" },
              ...(cmp ? [{ label: t("rep.comparative_period"), value: <>{isolatedRange(data.asOf ? formatDateOnly(cmp.to, fmt) : range(cmp.from, cmp.to))} ({cmp.label})</>, testId: "st-comparative-period" }] : []),
            ]}>
            {data.period.comparativeUnavailable && <Banner kind="info" testId="st-comparative-unavailable">{t(`rep.unavailable.${data.period.comparativeUnavailable}`)}</Banner>}
            {!data.applicable && <Banner kind="info" testId="st-not-applicable">{t(`st.not_applicable.${data.notApplicableReason ?? "unknown"}`)}</Banner>}
            {data.applicable && !data.complete && (
              <Banner kind="warning" testId="st-incomplete">
                {data.issues.some((i) => i.code === "no_mapping") ? t("st.no_mapping_banner") : t("st.incomplete_banner")}
                {" "}{canMap && <button type="button" data-testid="st-open-mapping" onClick={() => navigate("/accounting/statement-mapping")}>{t("st.open_mapping")}</button>}
              </Banner>
            )}
            {data.applicable && (
              <>
                <div className="table-toolbar"><HideEmptyToggle checked={hideEmpty} onChange={setHideEmpty} hiddenCount={shown.hidden} />{data.hasComparative && <ColumnChooser visibility={cols} labelOf={(k) => t(`st.col.${k}`)} testId="st-columns" />}</div>
                <ReportTable testId="st-table" scrollLabel={t(`st.tab.${data.kind}`)}>
                  <thead><tr><th>{t("st.col.item")}</th><th className="num">{t("st.col.amount")}</th>{showCmp && <th className="num">{t("st.col.comparative")}</th>}{showChange && <th className="num">{t("st.col.change")}</th>}</tr></thead>
                  <tbody>
                    {shown.lines.map((l, i) => {
                      const label = l.accountId || l.key === "unclosed_result" ? localName({ nameAr: l.nameAr, nameEn: l.nameEn, code: l.code ?? "" }, locale) : lineTitle(l.key);
                      const id = `st-line-${l.accountId ? l.code : l.key}`;
                      if (l.kind === "header") return <ReportSectionRow key={`${l.key}-${i}`} colSpan={colSpan} testId={id}>{label}</ReportSectionRow>;
                      const kind = l.kind === "total" ? "total" : l.kind === "subtotal" ? "subtotal" : "line";
                      return (
                        <ReportRow key={`${l.key}-${l.accountId ?? i}-${i}`} kind={kind} testId={id}>
                          <td className="report-name">{l.accountId ? <><bdi dir="ltr">{l.code}</bdi> {label}</> : label}</td>
                          <AmountCell value={l.current} minDecimals={mu} />
                          {showCmp && <AmountCell value={l.comparative} minDecimals={mu} />}{showChange && <AmountCell value={l.change} minDecimals={mu} />}
                        </ReportRow>
                      );
                    })}
                  </tbody>
                </ReportTable>
                {data.lines.length === 0 && <p data-testid="st-empty">{t("rep.empty")}</p>}
                {data.issues.filter((i) => i.code === "unclassified_accounts").map((i) => <p key={i.code} className="hint" data-testid="st-issue">{t("st.issue.unclassified_accounts", { n: String(i.count), amount: formatAmountText(i.amount, fmt, mu) })}</p>)}
              </>
            )}
            {data.checks.length > 0 && (
              <>
                <h3>{t("st.checks_title")}</h3>
                <ul data-testid="st-checks">{data.checks.map((c) => <li key={c.code} data-testid={`st-check-${c.code}`}>{t(`st.check.${c.code}`)}: <strong>{statusText(c.status)}</strong>{c.status === "failed" && !isZeroAmount(c.difference) ? <> (<Amount value={c.difference} minDecimals={mu} />)</> : null}</li>)}</ul>
              </>
            )}
          </ReportShell>
        );
      })()}
    </>
  );
  return (
    <>
      <PageHeader title={t("st.title")} description={t("st.subtitle")} actions={<BackButton fallback="/accounting/report-center" />} />
      <Tabs label={t("st.title")} value={kind} onChange={(id) => { showSeq.current += 1; tabSeq.current += 1; setKind(id as StatementKind); setData(null); setBusy(false); setError(null); }} testId="st-tabs"
        tabs={KINDS.map((k) => ({ id: k, label: t(`st.tab.${k}`), content: kind === k ? body : null }))} />
    </>
  );
}
