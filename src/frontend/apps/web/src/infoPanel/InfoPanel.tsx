import type { FiscalPeriod, FiscalYear } from "@hasm/api-client";
import { journalStatusLabel } from "../journalStatusLabel";
import { useI18n } from "@hasm/ui";
import { useEffect, useRef, useState } from "react";
import { useAuth } from "../auth";
import { formatDateOnly, formatMoneyText } from "../format";
import { PAGES } from "../learning/registry";
import { localName } from "../ledgerCommon";
import { useRoute } from "../router";
import { useDisplayFormat } from "../useDisplayFormat";
import { useInfoSnapshot } from "./infoStore";
import { ACCOUNTS_PAGE, JOURNAL_PAGE, PROVIDERS, VOUCHERS_PAGE, type AccountInfo, type JournalInfo, type VoucherInfo } from "./providers";

/** Page id of a route (the registry is the light Learning page map: no content is imported). */
export function infoPageIdForRoute(path: string): string | undefined {
  const clean = (path.split(/[?#]/)[0] ?? "").replace(/\/+$/, "") || "/";
  return PAGES.find((p) => p.route === clean)?.id;
}

const Row = ({ id, label, children }: { id: string; label: string; children: React.ReactNode }) => (
  <div className="info-row" data-testid={`info-${id}`}><dt>{label}</dt><dd>{children}</dd></div>
);

/** Period of a posted entry. Needs the fiscal read permission and ONE existing authorized read (fiscal years), made only when the entry has a period id. */
function usePeriod(periodId: string | null | undefined): { year: FiscalYear; period: FiscalPeriod } | null {
  const auth = useAuth();
  const apiRef = useRef(auth.api);
  apiRef.current = auth.api;
  const allowed = auth.can("company.fiscalyears.view");
  const [found, setFound] = useState<{ year: FiscalYear; period: FiscalPeriod } | null>(null);
  useEffect(() => {
    setFound(null);
    if (!allowed || !periodId) return;
    let live = true;
    apiRef.current.listFiscalYears().then((r) => {
      if (!live) return;
      for (const year of r.years) { const period = year.periods.find((p) => p.id === periodId); if (period) { setFound({ year, period }); return; } }
    }, () => { /* the section is simply omitted */ });
    return () => { live = false; };
  }, [allowed, periodId]);
  return found;
}

function JournalSections({ info }: { info: JournalInfo }) {
  const { t } = useI18n();
  const { format } = useDisplayFormat();
  const e = info.entry;
  const h = e?.entry;
  const period = usePeriod(h?.periodId);
  const money = (v: string, currency: string | null | undefined) => formatMoneyText(v, format, { code: currency, minorUnits: currency ? info.minorUnits?.[currency] : null }); // currency decimals (central number policy)
  // QA-024: the wording follows the document state; only a draft (or a new entry) is called a draft. The sums themselves are untouched.
  const state = h?.status ?? "draft";
  const totalsTitle = state === "draft" ? t("info.journal.draft_totals") : t("u19acct.info_totals_title", { status: journalStatusLabel(t, state) });
  const totalsHint = state === "draft" ? t("info.journal.draft_hint") : t("u19acct.info_totals_hint");
  const currencies = [...new Set(info.draftTotals.map((x) => x.currency).filter(Boolean))];
  return (
    <>
      <dl className="info-list">
        <Row id="status" label={t("common.status")}>{h ? t(`jrn.status.${h.status}`) : t("jrn.new")}</Row>
        {h && <Row id="number" label={t("jrn.number")}><bdi dir="ltr">{h.number ?? t("jrn.no_number")}</bdi></Row>}
        <Row id="date" label={t("jrn.date")}><bdi dir="ltr">{info.entryDate ? formatDateOnly(info.entryDate, format) : ""}</bdi></Row>
        {period && <Row id="period" label={t("status.period")}>{period.year.name} {t("status.period_n", { n: period.period.number })} <bdi dir="ltr">{formatDateOnly(period.period.startDate, format)} - {formatDateOnly(period.period.endDate, format)}</bdi></Row>}
        {info.baseCurrency && <Row id="base-currency" label={t("status.base_currency")}><bdi dir="ltr">{info.baseCurrency}</bdi></Row>}
        {currencies.length > 0 && <Row id="currencies" label={t("jrn.currency")}><bdi dir="ltr">{currencies.join(", ")}</bdi></Row>}
        {e && <Row id="approval" label={t("info.journal.approvals_required")}><bdi dir="ltr">{e.requiredApprovals}</bdi></Row>}
      </dl>
      {e?.plan && e.plan.length > 1 && (
        <ol className="info-plan" data-testid="info-plan">
          {e.plan.map((s) => <li key={s.stage} data-testid={`info-plan-${s.stage}`}>{t("jrn.plan_stage", { n: String(s.stage) })}: <bdi dir="ltr">{s.approved}/{s.required}</bdi></li>)}
        </ol>
      )}
      <section className="info-section" data-testid="info-draft-totals" aria-label={totalsTitle}>
        <h3>{totalsTitle}</h3>
        <p className="hint">{totalsHint}</p>
        <table className="data-table info-totals">
          <thead><tr><th scope="col">{t("jrn.currency")}</th><th scope="col" className="num">{t("jrn.debit")}</th><th scope="col" className="num">{t("jrn.credit")}</th></tr></thead>
          <tbody>
            {info.draftTotals.map((s) => (
              <tr key={s.currency} data-testid={`info-total-${s.currency}`}><th scope="row"><bdi dir="ltr">{s.currency}</bdi></th><td className="num"><bdi dir="ltr">{money(s.debit, s.currency)}</bdi></td><td className="num"><bdi dir="ltr">{money(s.credit, s.currency)}</bdi></td></tr>
            ))}
          </tbody>
        </table>
      </section>
      {e && (
        <section className="info-section" data-testid="info-server-totals" aria-label={t("info.journal.server_totals")}>
          <h3>{t("info.journal.server_totals")}</h3>
          <p className={e.balanced ? "hint" : "field-error"} data-testid="info-balanced">{e.balanced ? t("jrn.balanced") : t("jrn.unbalanced")}</p>
          <p data-testid="info-base-totals"><bdi dir="ltr" className="money">{money(e.baseDebitTotal, h?.baseCurrency)}</bdi> / <bdi dir="ltr" className="money">{money(e.baseCreditTotal, h?.baseCurrency)}</bdi> <bdi dir="ltr">{h?.baseCurrency}</bdi></p>
        </section>
      )}
    </>
  );
}

function AccountSections({ info }: { info: AccountInfo }) {
  const { t, locale } = useI18n();
  const a = info.account;
  return (
    <dl className="info-list">
      <Row id="code" label={t("accounts.col_code")}><bdi dir="ltr">{a.code}</bdi></Row>
      <Row id="name" label={t("accounts.col_name")}><bdi>{localName(a, locale)}</bdi></Row>
      <Row id="type" label={t("accounts.col_type")}>{t(`accounts.type.${a.type}`)} · {t(`accounts.nature.${a.nature}`)}</Row>
      <Row id="kind" label={t("accounts.col_kind")}>{a.isGroup ? t("accounts.kind_group") : t("accounts.kind_postable")}</Row>
      <Row id="status" label={t("accounts.col_status")}>{a.isActive ? t("accounts.active") : t("accounts.inactive")}</Row>
      {info.parent && <Row id="parent" label={t("info.accounts.parent")}><bdi dir="ltr">{info.parent.code}</bdi> <bdi>{localName(info.parent, locale)}</bdi></Row>}
      <Row id="currency" label={t("info.accounts.currency")}>{a.currencyPolicy === "base" ? t("info.accounts.currency_base") : <bdi dir="ltr">{a.currencyCode ?? a.currencyPolicy}</bdi>}</Row>
    </dl>
  );
}

function VoucherSections({ info }: { info: VoucherInfo }) {
  const { t } = useI18n();
  return <dl className="info-list">
    <Row id="voucher-status" label={t("cashd.status")}>{t(`cashd.status.${info.status}`)}</Row>
    {info.currency && <Row id="voucher-currency" label={t("cashv.currency")}><bdi dir="ltr">{info.currency}</bdi></Row>}
  </dl>;
}

/**
 * Information Panel body (W2-S2). It shows only what the current screen published, and only when the user holds the provider's permission; otherwise nothing
 * about the page is rendered. No request is made here except the period lookup of the journal provider (authorized, permission-gated, once per entry).
 */
export default function InfoPanel() {
  const { t } = useI18n();
  const auth = useAuth();
  const route = useRoute();
  const snap = useInfoSnapshot();
  const pageId = infoPageIdForRoute(route);
  const def = pageId ? PROVIDERS.find((p) => p.pageId === pageId) : undefined;
  const allowed = !!def && (def.anyScope ? auth.canAny(def.permission) || auth.can(def.permission) : auth.can(def.permission));
  let body: React.ReactNode;
  if (!def || !allowed) body = <p className="info-empty" data-testid="info-none">{t("info.none")}</p>;
  else if (!snap || snap.pageId !== def.pageId) body = <p className="info-empty" data-testid="info-empty">{t(def.emptyKey)}</p>;
  else if (def.pageId === JOURNAL_PAGE) body = <JournalSections info={snap.data as JournalInfo} />;
  else if (def.pageId === ACCOUNTS_PAGE) body = <AccountSections info={snap.data as AccountInfo} />;
  else if (def.pageId === VOUCHERS_PAGE) body = <VoucherSections info={snap.data as VoucherInfo} />;
  return (
    <div className="info-panel" data-testid="info-panel" data-page-id={pageId ?? ""}>
      {def && allowed && <h3 className="info-heading">{t(def.titleKey)}</h3>}
      {body}
    </div>
  );
}
