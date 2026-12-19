import { ApiError } from "@hasm/api-client";
import { dateRangeErrors, isIsoDate } from "./Lw16/kit/reportSpec";
import { BackButton } from "../navHistory";
import type { CashAccount, CashMovementResponse, ReportFormat, ReportQuery } from "@hasm/api-client";
import { Combobox, DateInput, useI18n, type ComboboxOption, contentLanguageOf } from "@hasm/ui";
import { useEffect, useRef, useState, type FormEvent } from "react";
import { useAuth } from "../auth";
import { Banner, Card, errorText, Field, Loading, PageHeader, saveBlob } from "../components";
import { formatDateOnly, isoMinorUnits } from "../format";
import { useDateDefault } from "../useCompanyToday";
import { localName, OPEN_JOURNAL_KEY } from "../ledgerCommon";
import { Amount, AmountCell, CollapsibleFilters, isolatedRange, ReportFormatProvider, ReportRow, ReportShell, ReportTable, useReportFormat } from "../reportComponents";

/**
 * Cash account movement report (Phase 3.14 slice S5, RR-4; docs/PHASE-3.14.md). The movement of ONE cashbox or bank account for a date range, read by the server from the ledger (the same engine as the account statement),
 * so the closing balance is the ledger's. The server authorizes twice on every call (the cash account on its branch, and the ledger report permission); an account of a branch the caller does not hold is simply absent
 * from the picker and answers like an unknown id. The bank number is shown ONLY as the masked form the server returns, in the screen and in every export. Every line is labelled a non-voucher entry until voucher
 * posting exists (plan I2). Exports (CSV, XLSX, PDF) are the server's complete result and need the separate ledger-report export permission. Nothing here filters or computes data.
 */
// A7-M1 (D-278): the default range is the company business year to date (useDateDefault), never the browser's or UTC's day.
/** Amounts come right after the identifying columns (RM-7c-8): at 960x600 the table scrolls inside its wrapper, and the debit, credit and running balance must be visible before any scrolling; source and description (min 12rem, PR 495 M2) follow and scroll. */
const COLUMNS = ["date", "number", "debit", "credit", "running", "source", "description"] as const;
const NUM = new Set<string>(["debit", "credit", "running"]);

export function CashMovementPage() {
  return <ReportFormatProvider><CashMovementScreen /></ReportFormatProvider>;
}

function movementError(t: (k: string) => string, e: unknown): string {
  if (e instanceof ApiError) {
    const code = e.details.fields?.[0]?.code;
    if (code) { const key = `rep.error.${code}`; if (t(key) !== key) return t(key); }
  }
  return errorText(t, e, "rep.error.");
}

function CashMovementScreen() {
  const { t, locale } = useI18n();
  const fmt = useReportFormat();
  const auth = useAuth();
  const tRef = useRef(t);
  tRef.current = t;
  const toDef = useDateDefault((d) => setF((f) => (f.to === d ? f : { ...f, to: d })));
  const fromDef = useDateDefault((d) => setF((f) => (f.from === `${d.slice(0, 4)}-01-01` ? f : { ...f, from: `${d.slice(0, 4)}-01-01` })));
  const year = toDef.today.slice(0, 4);
  const [f, setF] = useState({ cashAccountId: "", from: `${year}-01-01`, to: toDef.today, excludeClosing: false });
  const [accounts, setAccounts] = useState<CashAccount[] | null>(null);
  const [data, setData] = useState<CashMovementResponse | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const canLedger = auth.canAny("company.ledgerreports.view");
  const canExport = auth.canAny("company.ledgerreports.export");
  const canOpenEntry = auth.canAny("company.journal.view");

  useEffect(() => {
    void (async () => {
      try { setAccounts((await auth.api.listCashAccounts()).accounts); }
      catch (err) { setAccounts([]); if (!auth.handleError(err)) setError(movementError(tRef.current, err)); }
    })();
  }, [auth.api]); // eslint-disable-line react-hooks/exhaustive-deps

  const query = (): ReportQuery => ({ from: f.from, to: f.to, excludeClosing: f.excludeClosing || undefined });
  const dateErr = dateRangeErrors(f.from, f.to);
  const valid = !!f.cashAccountId && isIsoDate(f.from) && isIsoDate(f.to) && f.from <= f.to;

  const run = async (action: () => Promise<void>) => {
    setBusy(true); setError(null);
    try { await action(); } catch (err) { if (!auth.handleError(err)) setError(movementError(tRef.current, err)); } finally { setBusy(false); }
  };
  async function show(e?: FormEvent, offset = 0) {
    e?.preventDefault();
    if (!valid) return;
    await run(async () => setData(await auth.api.getCashMovement(f.cashAccountId, query(), offset)));
  }
  async function download(format: ReportFormat) {
    await run(async () => {
      const blob = await auth.api.exportCashMovement(f.cashAccountId, { ...query(), lang: contentLanguageOf(locale) === "ar" ? "ar" : "en" }, format);
      saveBlob(blob, `cash-movement-${f.from}-${f.to}.${format}`);
    });
  }
  const openEntry = (entryId: string) => { try { sessionStorage.setItem(OPEN_JOURNAL_KEY, entryId); } catch { /* the journal simply opens its list */ } };

  if (accounts === null) return <Loading />;
  // The picker is a shared searchable Combobox (QA-08: the list is dynamic): "code — name (kind)", searched by code, either language's name, the kind and the bank name.
  const options: ComboboxOption[] = accounts.map((x) => ({
    value: x.id, code: x.code, label: `${localName(x, locale)} (${t(x.kind === "bank" ? "cashmov.kind_bank" : "cashmov.kind_cashbox")})${x.isActive ? "" : ` ${t("cashmov.inactive")}`}`,
    labelAr: x.nameAr, labelEn: x.nameEn, searchText: [x.bankName ?? "", x.bankBranchName ?? ""].filter((v) => v !== ""),
  }));
  if (!canLedger) return <><PageHeader title={t("cashmov.title")} description={t("cashmov.subtitle")} actions={<BackButton fallback="/accounting/report-center" />} /><Banner kind="error" testId="cashmov-needs-ledger">{t("cashmov.needs_ledger")}</Banner></>;

  const range = (from: string, to: string) => `${formatDateOnly(from, fmt)} .. ${formatDateOnly(to, fmt)}`;
  const acct = data?.cashAccount;
  const mu = data ? isoMinorUnits(data.baseCurrency) : 2;
  const actions = (
    <>
      <button type="submit" className="primary" disabled={!valid}>{t("rep.show")}</button>
      {canExport && (["csv", "xlsx", "pdf"] as ReportFormat[]).map((ext) => <button key={ext} type="button" disabled={!valid} data-testid={`cashmov-download-${ext}`} onClick={() => void download(ext)}>{t(`rep.download_${ext}`)}</button>)}
    </>
  );

  return (
    <>
      <PageHeader title={t("cashmov.title")} description={t("cashmov.subtitle")} actions={<BackButton fallback="/accounting/report-center" />} />
      {accounts.length === 0 && !error ? <Banner kind="info" testId="cashmov-no-accounts">{t("cashmov.no_accounts")}</Banner> : (
        <Card>
          <form onSubmit={(e) => void show(e)} className="filters" data-testid="cashmov-form">
            <fieldset disabled={busy}>
              <CollapsibleFilters summary={isolatedRange(`${formatDateOnly(f.from, fmt)} .. ${formatDateOnly(f.to, fmt)}`)} actions={actions}>
                <Field id="cashmov-account" size="L" label={t("cashmov.account")} required>
                  {(a) => <Combobox id={a.id} describedBy={a["aria-describedby"]} value={f.cashAccountId} options={options} placeholder={t("cashmov.choose")} onChange={(v) => { setF({ ...f, cashAccountId: v }); setData(null); }} />}
                </Field>
                <Field id="cashmov-from" size="S" label={t("rep.from")} required error={dateErr.from ? t(dateErr.from) : undefined}>{(a) => <DateInput {...a} value={f.from} onChange={(v) => { fromDef.touch(); setF({ ...f, from: v }); }} />}</Field>
                <Field id="cashmov-to" size="S" label={t("rep.to")} required error={dateErr.to ? t(dateErr.to) : undefined}>{(a) => <DateInput {...a} value={f.to} onChange={(v) => { toDef.touch(); setF({ ...f, to: v }); }} />}</Field>
                <div className="field"><label><input type="checkbox" checked={f.excludeClosing} onChange={(x) => setF({ ...f, excludeClosing: x.target.checked })} /> {t("rep.exclude_closing")}</label></div>
              </CollapsibleFilters>
            </fieldset>
          </form>
        </Card>
      )}
      {error && <Banner kind="error" testId="cashmov-error">{error}</Banner>}
      {data && acct && (
        <ReportShell testId="cashmov-report" title={t("cashmov.title")} company={auth.companyName} period={range(data.from, data.to)} currency={data.baseCurrency}
          facts={[
            { label: t("cashmov.account"), value: <><bdi dir="ltr">{acct.code}</bdi> — {localName(acct, locale)}</>, testId: "cashmov-account-name" },
            { label: t("cashmov.kind"), value: t(acct.kind === "bank" ? "cashmov.kind_bank" : "cashmov.kind_cashbox") },
            ...(acct.kind === "bank" && acct.bankName ? [{ label: t("cashmov.bank"), value: acct.bankName }] : []),
            ...(acct.kind === "bank" && acct.bankBranchName ? [{ label: t("cashmov.bank_branch"), value: acct.bankBranchName }] : []),
            ...(acct.kind === "bank" && acct.accountNumberMasked ? [{ label: t("cashmov.number_masked"), value: <bdi dir="ltr">{acct.accountNumberMasked}</bdi>, testId: "cashmov-number-masked" }] : []),
            { label: t("rep.opening"), value: <Amount value={data.opening} minDecimals={mu} />, testId: "cashmov-opening" },
            { label: t("rep.closing"), value: <Amount value={data.closing} minDecimals={mu} />, testId: "cashmov-closing" },
          ]}>
          <p className="hint" data-testid="cashmov-note">{t("rep.total_lines", { n: String(data.totalLines) })} — {t("rep.posted_only")}. {t("cashmov.note")}</p>
          <ReportTable testId="cashmov-table" scrollLabel={t("cashmov.title")}>
            <thead><tr>{COLUMNS.map((k) => <th key={k} className={NUM.has(k) ? "num" : undefined}>{t(k === "source" ? "cashmov.col.source" : `rep.col.${k}`)}</th>)}</tr></thead>
            <tbody>
              {data.lines.map((l, i) => (
                <ReportRow key={`${l.entryId}-${i}`} testId={`cashmov-row-${i}`}>
                  <td className="nowrap"><bdi dir="ltr">{formatDateOnly(l.entryDate, fmt)}</bdi></td>
                  <td className="nowrap">{canOpenEntry ? <a href="#/accounting/journal" data-testid={`cashmov-open-${i}`} onClick={() => openEntry(l.entryId)}><bdi dir="ltr">{l.number}</bdi></a> : <bdi dir="ltr">{l.number}</bdi>}</td>
                  <AmountCell value={l.debit} minDecimals={isoMinorUnits(l.currency)} />
                  <AmountCell value={l.credit} minDecimals={isoMinorUnits(l.currency)} />
                  <AmountCell value={l.runningBalance} minDecimals={mu} />
                  <td className="nowrap" data-testid={`cashmov-source-${i}`}>{t(`cashmov.source.${l.source}`) === `cashmov.source.${l.source}` ? l.source : t(`cashmov.source.${l.source}`)}</td>
                  <td className="cell-text">{l.lineDescription ?? l.entryDescription ?? ""}</td>
                </ReportRow>
              ))}
            </tbody>
            <tfoot><ReportRow kind="total" testId="cashmov-total"><th colSpan={2}>{t("jrn.total")}</th><AmountCell value={data.totalDebit} minDecimals={mu} /><AmountCell value={data.totalCredit} minDecimals={mu} /><AmountCell value={data.closing} minDecimals={mu} /><td colSpan={2} /></ReportRow></tfoot>
          </ReportTable>
          {data.lines.length === 0 && <p data-testid="cashmov-empty">{t("rep.empty")}</p>}
          {data.totalLines > data.offset + data.lines.length && <button type="button" onClick={() => void show(undefined, data.offset + data.lines.length)}>{t("rep.next_page")}</button>}
          {data.offset > 0 && <button type="button" onClick={() => void show(undefined, Math.max(0, data.offset - 200))}>{t("rep.prev_page")}</button>}
        </ReportShell>
      )}
    </>
  );
}
