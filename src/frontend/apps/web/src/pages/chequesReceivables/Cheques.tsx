import { ApiError, type ChequeDirection, type ChequeRecord, type ChequeState } from "@hasm/api-client";
import { DataTable, Pagination, Tabs, useI18n, usePagination, DateInput } from "@hasm/ui";
import { useCallback, useEffect, useRef, useState } from "react";
import { useAuth } from "../../auth";
import { Field, Loading, PageHeader, RowAction, requireTotal } from "../../components";
import { currencyDecimals, formatAmountText, formatDateTime } from "../../format";
import { toLatinDigits } from "../../ledgerCommon";
import { Amount, AmountCell, ReportFormatProvider } from "../../reportComponents";
import { useDocumentRoute } from "../../notifications/DocumentRoute";
import { isDocumentUnavailable, LinkedDocumentUnavailable } from "../../notifications/DocumentActivity";
import { inboxDestination } from "../../notifications/routes";
import { navigate } from "../../router";
import { useScreenRefresh } from "../../screenRefresh";
import { useRememberedReportTab, EntityFields, ReadError, ReadFilters, maxReadOffset, noEntities, readColumns, readFieldErrors, useReadLookups, useReadView, type EntityFilters, type ReadLookups } from "./readViews";

const DIRECTION = ["incoming", "outgoing"] as const;
const STATES = ["portfolio", "deposited", "under_collection", "collected", "returned", "cancelled", "endorsed"] as const;
const REG_COLUMNS = ["number", "direction", "state", "bank", "party", "branch", "issue_date", "due_date", "amount", "currency", "open"];
const DUE_COLUMNS = ["number", "due_date", "time_to_due", "party", "amount", "currency", "open"];
const paneQuery = "(min-width: 76rem)";
type ChequeTab = "register" | "due_soon";
interface Filters extends EntityFilters {
  direction: ChequeDirection | "";
  state: ChequeState | "";
  dueFrom: string;
  dueTo: string;
  openOnly: boolean;
  asOf: string;
  days: string;
}
const emptyFilters: Filters = { ...noEntities, direction: "", state: "", dueFrom: "", dueTo: "", openOnly: false, asOf: "", days: "" };

export function ChequesPage() {
  const { t } = useI18n();
  const [preferredTab, rememberTab] = useRememberedReportTab("cheques");
  const [linkedTab, setLinkedTab] = useState<ChequeTab>("register");
  const [selected, setDetail] = useState<string | null>(null);
  const linked = useDocumentRoute();
  const tab = linked ? linkedTab : preferredTab;
  const detail = linked?.id ?? selected;
  const opener = useRef<HTMLButtonElement>(null);
  const section = useRef<HTMLElement>(null);
  const lookups = useReadLookups("company.cheques.view");
  function open(id: string, button: HTMLButtonElement) {
    if (linked) {
      const path = inboxDestination("cheque_due", "/cheques", id);
      if (path && id !== linked.id) navigate(path);
      return;
    }
    opener.current = button;
    setDetail(id);
  }
  const close = useCallback(() => {
    if (linked) { navigate(linked.base); return; }
    setDetail(null);
    requestAnimationFrame(() => {
      const target = opener.current?.isConnected ? opener.current : section.current?.querySelector<HTMLElement>('[role="tab"][aria-selected="true"]');
      target?.focus();
    });
  }, [linked]);
  const closeOnListRefusal = useCallback(() => { if (!linked) close(); }, [linked, close]);
  return <section ref={section} aria-labelledby="page-title">
    <PageHeader title={t("nav.cheques")} />
    <ReportFormatProvider>
      <div className={detail ? "read-report-with-detail" : undefined}>
        <Tabs label={t("nav.cheques")} value={tab} onChange={(value) => { if (linked) setLinkedTab(value as ChequeTab); else rememberTab(value); setDetail(null); }} tabs={[
          { id: "register", label: t("cr.register"), content: <ChequeList kind="register" active={tab === "register"} lookups={lookups} onOpen={open} onForbidden={closeOnListRefusal} /> },
          { id: "due_soon", label: t("cr.due_soon"), content: <ChequeList kind="due_soon" active={tab === "due_soon"} lookups={lookups} onOpen={open} onForbidden={closeOnListRefusal} /> },
        ]} />
        {detail && <ChequeDetailView id={detail} linkedBase={linked?.base} lookups={lookups} onClose={close} />}
      </div>
    </ReportFormatProvider>
  </section>;
}

function ChequeList({ kind, active, lookups, onOpen, onForbidden }: {
  kind: ChequeTab;
  active: boolean;
  lookups: ReadLookups;
  onOpen: (id: string, button: HTMLButtonElement) => void;
  onForbidden: () => void;
}) {
  const { t } = useI18n();
  const { api } = useAuth();
  const [draft, setDraft] = useState(emptyFilters);
  const [applied, setApplied] = useState(emptyFilters);
  const due = kind === "due_soon";
  const pager = usePagination([applied]);
  const { offset, limit } = pager;
  const request = useCallback(async () => {
    const branchId = applied.branchId;
    const direction = applied.direction || undefined;
    if (due) {
      const result = await api.listDueCheques({ branchId, direction, asOf: applied.asOf, days: toLatinDigits(applied.days.trim()), offset, limit });
      return { rows: result.items, total: requireTotal(result.total), cutoff: { start: result.asOf, end: result.horizon } };
    }
    const result = await api.listCheques({ branchId, direction, state: applied.state || undefined, partyId: applied.partyId,
      dueFrom: applied.dueFrom, dueTo: applied.dueTo, openOnly: applied.openOnly || undefined, offset, limit });
    return { rows: result.items.map((cheque) => ({ cheque, daysToDue: 0, overdue: false })), total: requireTotal(result.total), cutoff: null };
  }, [api, due, applied, offset, limit]);
  const { data, previous, error, loading, retry } = useReadView(request, active);
  useScreenRefresh(retry, active);
  useEffect(() => { if (active && error instanceof ApiError && error.status === 403) onForbidden(); }, [active, error, onForbidden]);
  const errors = readFieldErrors(t, error);
  const update = <K extends keyof Filters>(key: K, value: Filters[K]) => setDraft((current) => ({ ...current, [key]: value }));
  function apply(value: Filters) { pager.reset(); setApplied({ ...value }); }
  function dateField(field: "asOf" | "dueFrom" | "dueTo", label: string) {
    return <Field id={`${kind}-${field}`} size="S" label={t(label)} error={errors[field]}>
      {(aria) => <DateInput pickerLabel={t("u19adopt.pickDate")} {...aria} value={draft[field]} onChange={(v) => update(field, v)} />}
    </Field>;
  }
  const label = t(`cr.${kind}`);
  const date = lookups.date;
  return <div>
    <ReadFilters compact={!due} label={`${label} · ${t("cr.filters")}`} onSubmit={() => apply(draft)} onClear={() => { setDraft(emptyFilters); apply(emptyFilters); }}>
      <EntityFields id={kind} value={draft} lookups={lookups} withParty={!due} errors={errors}
        onChange={(entities) => setDraft((value) => ({ ...value, ...entities }))} />
      <Field id={`${kind}-direction`} size="M" label={t("cr.direction")} error={errors.direction}>
        {(aria) => <select {...aria} value={draft.direction} onChange={(event) => update("direction", event.target.value as Filters["direction"])}>
          <option value="">{t("cr.all")}</option>
          {DIRECTION.map((value) => <option value={value} key={value}>{t(`cr.${value}`)}</option>)}
        </select>}
      </Field>
      {due ? <>
        {dateField("asOf", "cr.as_of")}
        <Field id="due-soon-days" size="XS" label={t("cr.days")} error={errors.days}>
          {(aria) => <input {...aria} inputMode="numeric" dir="ltr" placeholder="7" value={draft.days} onChange={(event) => update("days", event.target.value)} />}
        </Field>
      </> : <>
        <Field id="register-state" size="M" label={t("cr.state")} error={errors.state}>
          {(aria) => <select {...aria} value={draft.state} onChange={(event) => update("state", event.target.value as Filters["state"])}>
            <option value="">{t("cr.all")}</option>
            {STATES.map((state) => <option value={state} key={state}>{t(`cr.${state}`)}</option>)}
          </select>}
        </Field>
        {dateField("dueFrom", "cr.due_from")}
        {dateField("dueTo", "cr.due_to")}
        <Field id="register-open-only" size="XS" label={t("cr.open_only")} error={errors.openOnly}>
          {(aria) => <input {...aria} type="checkbox" checked={draft.openOnly} onChange={(event) => update("openOnly", event.target.checked)} />}
        </Field>
      </>}
    </ReadFilters>
    {error ? <ReadError error={error} retry={retry} /> : <>
      {data?.cutoff && <p className="hint" role="status">{t("cr.horizon", { start: date(data.cutoff.start), end: date(data.cutoff.end) })}</p>}
      <DataTable label={label} testId={`cheques-${kind}`} className="read-report-table" wrapClassName="read-report-table-scroll" density="compact"
        columns={readColumns(t, due ? DUE_COLUMNS : REG_COLUMNS, ["amount"])}
        loading={loading} loadingText={t("loading")} isEmpty={data?.rows.length === 0} empty={t("cr.empty")}>
        {data?.rows.map(({ cheque, daysToDue, overdue }) => {
          const { id, amount, bankName, branchId, chequeNumber, currency, direction, dueDate, issueDate, partyId, state } = cheque;
          const dayText = formatAmountText(String(Math.abs(daysToDue)), lookups.format, 0);
          const time = overdue ? t("cr.overdue", { days: dayText }) : daysToDue === 0 ? t("cr.due_today") : t("cr.in_days", { days: dayText });
          return <tr key={id}>
            <td className="nowrap"><bdi dir="ltr">{chequeNumber}</bdi></td>
            {due ? <>
              <td><bdi dir="ltr">{date(dueDate)}</bdi></td><td>{time}</td><td><bdi>{lookups.partyName(partyId)}</bdi></td>
            </> : <>
              <td>{t(`cr.${direction}`)}</td><td><ChequeStatus state={state} /></td><td><bdi>{bankName}</bdi></td>
              <td><bdi>{lookups.partyName(partyId)}</bdi></td><td><bdi>{lookups.branchName(branchId)}</bdi></td>
              <td><bdi dir="ltr">{date(issueDate)}</bdi></td><td><bdi dir="ltr">{date(dueDate)}</bdi></td>
            </>}
            <AmountCell value={amount} minDecimals={currencyDecimals(currency)} />
            <td><bdi dir="ltr">{currency}</bdi></td>
            <td><RowAction aria-label={t("cr.open_cheque", { number: chequeNumber })} onClick={(event) => onOpen(id, event.currentTarget)}>{t("cr.open")}</RowAction></td>
          </tr>;
        })}
      </DataTable>
      {previous && <>
        <Pagination pager={pager} total={previous.total} loading={loading} maxOffset={maxReadOffset} testId={`cheques-${kind}-pager`} />
        {previous.total > maxReadOffset + limit && <p className="hint">{t("cr.offset_limit")}</p>}
      </>}
    </>}
  </div>;
}

function ChequeStatus({ state }: { state: ChequeState }) {
  const { t } = useI18n();
  const tone = state === "collected" ? "chip-ok" : state === "returned" ? "chip-warn" : "chip-off";
  return <span className={`chip ${tone}`}>{t(`cr.${state}`)}</span>;
}

function ChequeIdentity({ cheque, lookups }: { cheque: ChequeRecord; lookups: ReadLookups }) {
  const { t } = useI18n();
  return <dl className="details">
    <div><dt>{t("cr.number")}</dt><dd><bdi dir="ltr">{cheque.chequeNumber}</bdi></dd></div>
    <div><dt>{t("cr.state")}</dt><dd><ChequeStatus state={cheque.state} /></dd></div>
    <div><dt>{t("cr.direction")}</dt><dd>{t(`cr.${cheque.direction}`)}</dd></div>
    <div><dt>{t("cr.bank")}</dt><dd><bdi>{cheque.bankName}</bdi></dd></div>
    <div><dt>{t("cr.party")}</dt><dd><bdi>{lookups.partyName(cheque.partyId)}</bdi></dd></div>
    <div><dt>{t("cr.branch")}</dt><dd><bdi>{lookups.branchName(cheque.branchId)}</bdi></dd></div>
    <div><dt>{t("cr.issue_date")}</dt><dd><bdi dir="ltr">{lookups.date(cheque.issueDate)}</bdi></dd></div>
    <div><dt>{t("cr.due_date")}</dt><dd><bdi dir="ltr">{lookups.date(cheque.dueDate)}</bdi></dd></div>
    <div className="read-detail-total"><dt>{t("cr.amount")}</dt><dd><Amount value={cheque.amount} minDecimals={currencyDecimals(cheque.currency)} /> <bdi dir="ltr">{cheque.currency}</bdi></dd></div>
  </dl>;
}

function ChequeDetailView({ id, linkedBase, lookups, onClose }: { id: string; linkedBase?: string; lookups: ReadLookups; onClose: () => void }) {
  const { t } = useI18n();
  const { api } = useAuth();
  const request = useCallback(() => api.getCheque(id), [api, id]);
  const { data, error, loading, retry } = useReadView(request, true);
  const [wide, setWide] = useState(() => !!window.matchMedia?.(paneQuery).matches);
  const dialog = useRef<HTMLDialogElement>(null);
  const closeButton = useRef<HTMLButtonElement>(null);

  useEffect(() => {
    const query = window.matchMedia?.(paneQuery);
    if (!query) return;
    const update = () => setWide(query.matches);
    query.addEventListener("change", update);
    return () => query.removeEventListener("change", update);
  }, []);
  useEffect(() => {
    if (!wide && dialog.current && !dialog.current.open) dialog.current.showModal();
    const focus = requestAnimationFrame(() => closeButton.current?.focus({ preventScroll: true }));
    return () => cancelAnimationFrame(focus);
  }, [wide, id]);

  const titleId = "cheque-detail-title";
  const content = <>
    <div className="card-head read-detail-heading">
      <h2 className="card-title" id={titleId}>{t("cr.detail")}</h2>
      <button type="button" ref={closeButton} onClick={onClose}>{t("cr.close")}</button>
    </div>
    <div className="read-detail-body">
      {loading && <Loading />}
      {error !== undefined && (linkedBase && isDocumentUnavailable(error)
        ? <LinkedDocumentUnavailable base={linkedBase} />
        : <ReadError error={error} retry={retry} />)}
      {data && <>
        <ChequeIdentity cheque={data.cheque} lookups={lookups} />
        <h3>{t("cr.transitions")}</h3>
        <DataTable label={t("cr.transitions")} stickyHeader={false} workspaceRail className="read-history-table"
          wrapClassName="read-report-table-scroll" density="compact"
          columns={readColumns(t, ["when", "from_state", "to_state", "actor", "note"])}
          isEmpty={data.transitions.length === 0} empty={t("cr.no_transitions")}>
          {data.transitions.map((row) => <tr key={row.id}>
            <td className="nowrap"><bdi dir="ltr">{formatDateTime(row.occurredAtUtc, lookups.format)}</bdi></td>
            <td>{t(`cr.${row.fromState}`)}</td><td>{t(`cr.${row.toState}`)}</td>
            <td className="nowrap"><bdi dir="ltr">{row.actorId}</bdi></td><td className="history-note"><bdi>{row.note ?? "—"}</bdi></td>
          </tr>)}
        </DataTable>
      </>}
    </div>
  </>;
  if (wide) return <aside className="card read-report-detail" aria-labelledby={titleId}
    onKeyDown={(event) => { if (event.key === "Escape") onClose(); }}>{content}</aside>;
  return <dialog ref={dialog} className="dialog read-report-detail" aria-labelledby={titleId}
    onCancel={(event) => { event.preventDefault(); onClose(); }}>{content}</dialog>;
}
