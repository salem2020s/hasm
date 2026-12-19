import type { Account, ExchangeRate, ExchangeRatesOverview, LedgerSettings } from "@hasm/api-client";
import { TableViewport, Combobox, useI18n, type ComboboxOption, DateInput } from "@hasm/ui";
import { useCallback, useEffect, useRef, useState, type FormEvent } from "react";
import { useAuth } from "../auth";
import { Banner, Card, errorText, Field, Loading, PageHeader, ErrorState, useLoadRetry } from "../components";
import { isDecimal, localName, toLatinDigits, useRunner } from "../ledgerCommon";
import { useReportUnsaved } from "../unsaved";
import { companyToday, formatDateTime, formatRateText } from "../format";
import { useDisplayFormat } from "../useDisplayFormat";
import { AmountInput, keepAmount } from "../AmountInput";

/**
 * Exchange rates (Phase 3.2B S2). A rate is the number of BASE-currency units for ONE unit of the foreign currency. Rates are entered manually, are append-only (a correction is
 * a new entry for the date; the earlier one stays in history) and a posted journal keeps its own copy of the rate it applied, so nothing here ever changes posted amounts.
 */

function RateForm({ overview, onSaved }: { overview: ExchangeRatesOverview; onSaved: () => Promise<void> }) {
  const { t } = useI18n();
  const auth = useAuth();
  const runner = useRunner("fx.error.", onSaved);
  const first = overview.currencies[0]?.currencyCode ?? "";
  const { format: displayFormat } = useDisplayFormat();
  // A7-M1 (D-278): the default "Effective from" is the company business date in the company time zone, not the UTC date. It follows the zone while the user has not touched the field.
  const [f, setF] = useState({ currency: first, rate: "", validFrom: companyToday(displayFormat.timeZone), note: "" });
  const [touched, setTouched] = useState(false);
  const [dateTouched, setDateTouched] = useState(false);
  useEffect(() => { if (!dateTouched) setF((cur) => (cur.validFrom === companyToday(displayFormat.timeZone) ? cur : { ...cur, validFrom: companyToday(displayFormat.timeZone) })); }, [displayFormat.timeZone, dateTouched]);
  const dirty = touched && (f.rate !== "" || f.note !== "");
  useReportUnsaved("fx-form", dirty, t("fx.enter"));
  const rate = toLatinDigits(f.rate.trim());
  const rateValid = isDecimal(rate, 10) && Number(rate) > 0;
  const current = overview.currencies.find((c) => c.currencyCode === f.currency);
  const set = (patch: Partial<typeof f>) => { setTouched(true); setF({ ...f, ...patch }); };

  async function submit(e: FormEvent) {
    e.preventDefault();
    if (!rateValid || !current || !f.validFrom) return;
    const saved = await runner.run(() => auth.api.enterExchangeRate({ currencyCode: f.currency, rate, validFrom: f.validFrom, note: f.note.trim() || null }, current.latestId), t("fx.saved"));
    if (saved) { setF({ ...f, rate: "", note: "" }); setTouched(false); }
  }

  return (
    <Card title={t("fx.enter")}>
      <form onSubmit={submit} noValidate data-testid="fx-form">
        <fieldset disabled={runner.busy}>
          <Field id="fx-currency" size="S" label={t("fx.currency")} required>
            {(a) => <Combobox id={a.id} invalid={a["aria-invalid"]} describedBy={a["aria-describedby"]} required={a["aria-required"]} value={f.currency} options={overview.currencies.map((c): ComboboxOption => ({ value: c.currencyCode, code: c.currencyCode, label: c.nameEn ?? "", labelEn: c.nameEn ?? undefined }))} onChange={(v) => set({ currency: v })} />}
          </Field>
          <Field id="fx-rate" size="M" label={t("fx.rate")} required hint={t("fx.rate_hint").replace("{base}", overview.baseCurrency).replace("{foreign}", f.currency)} error={runner.fields.rate ?? (f.rate && !rateValid ? t("fx.rate_invalid") : undefined)}>
            {(a) => <AmountInput {...a} value={f.rate} minFraction={0} maxFraction={10} onAmountChange={(v) => set({ rate: keepAmount(v) })} />}
          </Field>
          <Field id="fx-from" size="S" label={t("fx.valid_from")} required error={runner.fields.validFrom}>
            {(a) => <DateInput pickerLabel={t("u19adopt.pickDate")} {...a} value={f.validFrom} onChange={(v) => { setDateTouched(true); set({ validFrom: v }); }} />}
          </Field>
          <Field id="fx-note" size="Fluid" label={t("fx.note")} error={runner.fields.note}>
            {(a) => <input {...a} maxLength={200} value={f.note} onChange={(e) => set({ note: e.target.value })} />}
          </Field>
          <button type="submit" className="primary" disabled={!rateValid || !f.validFrom || !current}>{t("fx.save")}</button>
        </fieldset>
        {runner.error && <Banner kind="error" testId="fx-error">{runner.error}</Banner>}
        {runner.conflict && <Banner kind="warning" testId="fx-conflict">{t("fx.conflict")}</Banner>}
        {runner.notice && <Banner kind="success">{runner.notice}</Banner>}
      </form>
    </Card>
  );
}

function RoundingSettings() {
  const { t, locale } = useI18n();
  const auth = useAuth();
  const [settings, setSettings] = useState<LedgerSettings | null>(null);
  const [accounts, setAccounts] = useState<Account[]>([]);
  const [value, setValue] = useState("");
  const load = useCallback(async () => {
    try {
      const s = await auth.api.getLedgerSettings();
      setSettings(s); setValue(s.roundingAccountId ?? "");
      if (auth.can("company.accounts.view")) setAccounts((await auth.api.listAccounts()).accounts.filter((a) => a.postable));
    } catch (e) { auth.handleError(e); }
  }, [auth.api]); // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { void load(); }, [load]);
  const runner = useRunner("fx.error.", load);
  if (!settings) return null;
  const canConfigure = auth.can("company.ledgersettings.configure");
  const dirty = value !== (settings.roundingAccountId ?? "");
  return (
    <Card title={t("lset.title")} hint={t("lset.hint")}>
      <form onSubmit={(e) => { e.preventDefault(); void runner.run(() => auth.api.putLedgerSettings(value || null, settings.revision), t("lset.saved")); }} data-testid="lset-form">
        <fieldset disabled={!canConfigure || runner.busy}>
          <Field id="lset-account" size="L" label={t("lset.rounding_account")}>
            {(a) => (
              <Combobox id={a.id} describedBy={a["aria-describedby"]} value={value} clearable placeholder={t("lset.none")} onChange={setValue}
                options={accounts.map((x): ComboboxOption => ({ value: x.id, code: x.code, label: localName(x, locale), labelAr: x.nameAr, labelEn: x.nameEn }))} />
            )}
          </Field>
          {canConfigure && <button type="submit" className="primary" disabled={!dirty}>{t("lset.save")}</button>}
        </fieldset>
        {runner.error && <Banner kind="error">{runner.error}</Banner>}
        {runner.conflict && <Banner kind="warning">{t("common.conflict")}</Banner>}
        {runner.notice && <Banner kind="success">{runner.notice}</Banner>}
      </form>
    </Card>
  );
}

export function ExchangeRatesPage() {
  const { t } = useI18n();
  const { format } = useDisplayFormat();
  const tRef = useRef(t);
  tRef.current = t;
  const auth = useAuth();
  const [data, setData] = useState<ExchangeRatesOverview | null>(null);
  const [history, setHistory] = useState<ExchangeRate[]>([]);
  const [filter, setFilter] = useState("");
  const [loadError, setLoadError] = useState<string | null>(null);

  const load = useCallback(async () => {
    try {
      setData(await auth.api.getExchangeRates());
      setHistory((await auth.api.getExchangeRateHistory(filter || undefined)).rates);
      setLoadError(null);
    } catch (e) { if (!auth.handleError(e)) setLoadError(errorText(tRef.current, e, "fx.error.")); }
  }, [auth.api, auth.handleError, filter]); // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { void load(); }, [load]);

  const retry = useLoadRetry(load, !!data && !loadError);
  if (loadError) return <ErrorState title={t("fx.title")} message={loadError} testId="fx-load-error" {...retry} />;
  if (!data) return <Loading />;
  return (
    <>
      <PageHeader title={t("fx.title")} description={t("fx.subtitle").replace("{base}", data.baseCurrency)} />
      <Banner kind="info">{t("fx.direction_note").replace("{base}", data.baseCurrency)}</Banner>
      {data.currencies.length === 0 ? <Banner kind="warning" testId="fx-none">{t("fx.no_foreign")}</Banner> : (
        <Card title={t("fx.latest")}>
          <TableViewport label={t("fx.latest")}><table className="data-table" data-testid="fx-table">
            <thead><tr><th>{t("fx.currency")}</th><th>{t("fx.rate")}</th><th>{t("fx.valid_from")}</th><th>{t("fx.entered")}</th></tr></thead>
            <tbody>
              {data.currencies.map((c) => (
                <tr key={c.currencyCode} data-testid={`fx-row-${c.currencyCode}`}>
                  <td className="nowrap"><bdi dir="ltr">{c.currencyCode}</bdi></td>
                  <td className="nowrap"><bdi dir="ltr">{c.latest ? formatRateText(c.latest.rate, format) : "—"}</bdi>{!c.latest && <span className="hint"> {t("fx.missing")}</span>}</td>
                  <td className="nowrap">{c.latest?.validFrom ?? "—"}</td>
                  <td className="nowrap">{c.latest ? formatDateTime(c.latest.enteredAtUtc, format) : "—"}</td>
                </tr>
              ))}
            </tbody>
          </table></TableViewport>
        </Card>
      )}
      {data.can.create && data.currencies.length > 0 && <RateForm overview={data} onSaved={load} />}
      {auth.can("company.ledgersettings.view") && <RoundingSettings />}
      <Card title={t("fx.history")}>
        <p className="hint" data-testid="time-zone-note">{t("history.time_note", { zone: format.timeZone ?? "UTC" })}</p>
        <Field id="fx-filter" size="S" label={t("fx.filter_currency")}>
          {(a) => <Combobox id={a.id} describedBy={a["aria-describedby"]} value={filter} clearable placeholder={t("common.all")} options={data.currencies.map((c): ComboboxOption => ({ value: c.currencyCode, code: c.currencyCode, label: c.nameEn ?? "", labelEn: c.nameEn ?? undefined }))} onChange={setFilter} />}
        </Field>
        <TableViewport label={t("fx.history")}><table className="data-table" data-testid="fx-history">
          <thead><tr><th>{t("fx.currency")}</th><th>{t("fx.rate")}</th><th>{t("fx.valid_from")}</th><th>{t("fx.entered")}</th><th>{t("fx.note")}</th></tr></thead>
          <tbody>
            {history.map((r) => (
              <tr key={r.id}>
                <td className="nowrap"><bdi dir="ltr">{r.currencyCode}</bdi></td><td className="nowrap"><bdi dir="ltr">{formatRateText(r.rate, format)}</bdi></td><td className="nowrap">{r.validFrom}</td>
                <td className="nowrap"><bdi dir="ltr">{formatDateTime(r.enteredAtUtc, format)}</bdi></td><td>{r.note ?? ""}</td>
              </tr>
            ))}
            {history.length === 0 && <tr><td colSpan={5}>{t("fx.history_empty")}</td></tr>}
          </tbody>
        </table></TableViewport>
      </Card>
    </>
  );
}
