import type { AgeingCurrencyTotal, AgeingPartyRow, ReceivableKind } from "@hasm/api-client";
import { DataTable, Pagination, Tabs, useI18n, usePagination, DateInput } from "@hasm/ui";
import { useCallback, useState } from "react";
import { useAuth } from "../../auth";
import { Field, PageHeader, requireTotal } from "../../components";
import { currencyDecimals, formatAmountText } from "../../format";
import { toLatinDigits } from "../../ledgerCommon";
import { AmountCell, ReportFormatProvider } from "../../reportComponents";
import { useScreenRefresh } from "../../screenRefresh";
import { useRememberedReportTab, EntityFields, ReadError, ReadFilters, maxReadOffset, noEntities, readColumns, readFieldErrors, useReadLookups, useReadView, type EntityFilters, type ReadLookups } from "./readViews";

type ReceivablesTab = "open_items" | "ageing";
interface Filters extends EntityFilters { kind: ReceivableKind; asOf: string; buckets: string }
const emptyFilters: Filters = { ...noEntities, kind: "receivable", asOf: "", buckets: "" };
const itemColumns = ["document", "party", "branch", "document_date", "due_date", "amount", "allocated", "open_amount", "currency"];

export function ReceivablesPage() {
  const { t } = useI18n();
  const [tab, rememberTab] = useRememberedReportTab("receivables");
  const lookups = useReadLookups("company.receivables.view");
  return <section aria-labelledby="page-title">
    <PageHeader title={t("nav.receivables")} />
    <ReportFormatProvider>
      <Tabs label={t("nav.receivables")} value={tab} onChange={rememberTab} tabs={[
        { id: "open_items", label: t("cr.open_items"), content: <OpenItems active={tab === "open_items"} lookups={lookups} /> },
        { id: "ageing", label: t("cr.ageing"), content: <Ageing active={tab === "ageing"} lookups={lookups} /> },
      ]} />
    </ReportFormatProvider>
  </section>;
}

function ReceivablesFilters({ tab, draft, setDraft, apply, error, lookups }: {
  tab: ReceivablesTab;
  draft: Filters;
  setDraft: (value: Filters) => void;
  apply: (value: Filters) => void;
  error: unknown;
  lookups: ReadLookups;
}) {
  const { t } = useI18n();
  const errors = readFieldErrors(t, error);
  const ageing = tab === "ageing";
  return <ReadFilters label={`${t(`cr.${tab}`)} · ${t("cr.filters")}`} submitLabel={ageing ? t("cr.run") : undefined}
    clearLabel={ageing ? t("cr.reset") : undefined}
    onSubmit={() => apply(draft)} onClear={() => { setDraft(emptyFilters); apply(emptyFilters); }}>
    <Field id={`${tab}-kind`} size="M" label={t("cr.kind")} error={errors.kind}>
      {(aria) => <select {...aria} value={draft.kind} onChange={(event) => {
        setDraft({ ...draft, kind: event.target.value === "payable" ? "payable" : "receivable" });
      }}>
        <option value="receivable">{t("cr.receivable")}</option><option value="payable">{t("cr.payable")}</option>
      </select>}
    </Field>
    {ageing && <>
      <Field id="ageing-as-of" size="S" label={t("cr.as_of")} error={errors.asOf}>
        {(aria) => <DateInput pickerLabel={t("u19adopt.pickDate")} {...aria} value={draft.asOf} onChange={(v) => setDraft({ ...draft, asOf: v })} />}
      </Field>
      <Field id="ageing-buckets" size="L" label={t("cr.buckets")} help={t("cr.buckets_hint")} error={errors.buckets}>
        {(aria) => <input {...aria} dir="ltr" placeholder="30, 60, 90" value={draft.buckets} onChange={(event) => setDraft({ ...draft, buckets: event.target.value })} />}
      </Field>
    </>}
    <EntityFields id={tab} value={draft} lookups={lookups} errors={errors} onChange={(entities) => setDraft({ ...draft, ...entities })} />
  </ReadFilters>;
}

function OpenItems({ active, lookups }: { active: boolean; lookups: ReadLookups }) {
  const { t } = useI18n();
  const { api } = useAuth();
  const [draft, setDraft] = useState(emptyFilters);
  const [applied, setApplied] = useState(emptyFilters);
  const pager = usePagination([applied]);
  const { offset, limit } = pager;
  const request = useCallback(async () => {
    const { branchId, partyId, kind } = applied;
    const result = await api.listOpenItems({ branchId, partyId, kind, offset, limit });
    return { ...result, total: requireTotal(result.total) };
  }, [api, applied, offset, limit]);
  const { data, previous, error, loading, retry } = useReadView(request, active);
  useScreenRefresh(retry, active);
  const label = t("cr.open_items");
  return <>
    <ReceivablesFilters tab="open_items" draft={draft} setDraft={setDraft} error={error} lookups={lookups}
      apply={(value) => { pager.reset(); setApplied({ ...value }); }} />
    {error ? <ReadError error={error} retry={retry} /> : <>
      <DataTable label={label} testId="receivables-open-items" density="compact"
        columns={readColumns(t, itemColumns, ["amount", "allocated", "open_amount"])}
        loading={loading} loadingText={t("loading")} isEmpty={data?.items.length === 0} empty={t("cr.empty")}>
        {data?.items.map((item) => {
          const decimals = currencyDecimals(item.currency);
          return <tr key={item.documentId}>
            <td><bdi dir="ltr">{item.number ?? item.docType}</bdi></td>
            <td><bdi>{lookups.partyName(item.partyId)}</bdi></td><td><bdi>{lookups.branchName(item.branchId)}</bdi></td>
            <td><bdi dir="ltr">{lookups.date(item.documentDate)}</bdi></td><td><bdi dir="ltr">{lookups.date(item.dueDate)}</bdi></td>
            <AmountCell value={item.amount} minDecimals={decimals} /><AmountCell value={item.allocated} minDecimals={decimals} />
            <AmountCell value={item.openAmount} minDecimals={decimals} /><td><bdi dir="ltr">{item.currency}</bdi></td>
          </tr>;
        })}
      </DataTable>
      {previous && <>
        <Pagination pager={pager} total={previous.total} loading={loading} maxOffset={maxReadOffset} testId="receivables-open-items-pager" />
        {previous.total > maxReadOffset + limit && <p className="hint">{t("cr.offset_limit")}</p>}
      </>}
    </>}
  </>;
}

function Ageing({ active, lookups }: { active: boolean; lookups: ReadLookups }) {
  const { t } = useI18n();
  const { api } = useAuth();
  const [draft, setDraft] = useState(emptyFilters);
  const [applied, setApplied] = useState(emptyFilters);
  const request = useCallback(() => {
    const { branchId, partyId, kind, asOf, buckets } = applied;
    return api.getReceivablesAgeing({ branchId, partyId, kind, asOf, buckets: toLatinDigits(buckets.replace(/\u060c/g, ",")).trim() });
  }, [api, applied]);
  const { data, error, loading, retry } = useReadView(request, active);
  useScreenRefresh(retry, active);

  const label = t("cr.ageing");
  const bands = data?.bucketLabels ?? [];
  const digits = (value: string) => formatAmountText(value, lookups.format, 0);
  const labels = bands.map((band) => {
    if (band === "current") return t("cr.bucket_current");
    const range = /^(\d+)-(\d+)$/.exec(band);
    if (range) return t("cr.bucket_range", { start: digits(range[1]!), end: digits(range[2]!) });
    const limit = /^over_(\d+)$/.exec(band);
    return limit ? t("cr.bucket_over", { end: digits(limit[1]!) }) : band;
  });
  const columns = [...readColumns(t, ["party", "currency"]),
    ...labels.map((header, index) => ({ key: `bucket-${index}`, header, numeric: true })),
    ...readColumns(t, ["no_due_date", "total"], ["no_due_date", "total"])];
  function row(item: AgeingPartyRow | AgeingCurrencyTotal) {
    const decimals = currencyDecimals(item.currency);
    return <tr key={item.partyId ? `${item.partyId}:${item.currency}` : item.currency}>
      <th scope="row">{item.partyId ? <bdi>{lookups.partyName(item.partyId)}</bdi> : t("cr.currency_total")}</th>
      <td><bdi dir="ltr">{item.currency}</bdi></td>
      {bands.map((band, index) => <AmountCell key={band} value={item.buckets[index]} minDecimals={decimals} />)}
      <AmountCell value={item.noDueDate} minDecimals={decimals} /><AmountCell value={item.total} minDecimals={decimals} />
    </tr>;
  }
  return <>
    <ReceivablesFilters tab="ageing" draft={draft} setDraft={setDraft} error={error} lookups={lookups} apply={(value) => setApplied({ ...value })} />
    {error ? <ReadError error={error} retry={retry} /> : <>
      {data && <p className="hint" role="status">{t("cr.as_of")} <bdi dir="ltr">{lookups.date(data.asOf)}</bdi></p>}
      <DataTable label={label} testId="receivables-ageing" className="read-report-table" wrapClassName="read-report-table-scroll" density="compact" columns={columns}
        loading={loading} loadingText={t("loading")} isEmpty={data?.rows.length === 0} empty={t("cr.empty")} footer={data?.currencyTotals.map(row)}>
        {data?.rows.map(row)}
      </DataTable>
    </>}
  </>;
}
