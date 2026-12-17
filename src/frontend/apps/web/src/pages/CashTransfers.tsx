import { navigate } from "../router";
import { useDocumentRoute } from "../notifications/DocumentRoute";
import { DocumentActivity, useHistoryActivity, isDocumentUnavailable, LinkedDocumentUnavailable } from "../notifications/DocumentActivity";
import { useScreenCreate, useScreenRefresh } from "../screenRefresh";
import { ApiError, type CashDocStatus, type CashTransfer, type CashTransferInput } from "@hasm/api-client";
import { Tabs, TableViewport, Combobox, ListToolbar, Pagination, useI18n, usePagination, useLatestRequest, type ComboboxOption } from "@hasm/ui";
import { useCallback, useEffect, useMemo, useRef, useState, type FormEvent } from "react";
import { useAuth } from "../auth";
import { Banner, Card, ErrorState, errorText, Field, fieldErrors, Loading, PageHeader, RowAction, requireTotal, useLoadRetry } from "../components";
import { parsePositiveDecimal } from "../numberInput";
import { useReportUnsaved, useUnsaved } from "../unsaved";
import { useDisplayFormat } from "../useDisplayFormat";
import { useCompanyToday, useFollowCompanyToday } from "../useCompanyToday";
import { cashAccountName } from "./CashAccounts";
import { CancelDialog, DATE_SHAPE, EventsTable, StatusChip, blankToNull, showDate, showMoney, useCashLabels, useCashLookups, useCreateKey, type CashLookups } from "./cashDocs";

/**
 * Cash transfers (Phase 3.14 slice S4a over the S3a backend). ONE implementation for the Web app and the Windows Desktop app. A transfer moves ONE amount between two cash or bank accounts of the SAME branch in the base
 * currency (D-211 Q7); the server and PostgreSQL decide that, the branch permission for BOTH accounts, the active-account rules, optimistic concurrency (If-Match) and idempotent creation. States: draft, submitted, cancelled
 * ONLY: there is no approval, number, journal entry or balance (D-214) and none is offered. A submitted transfer can only be cancelled, with a reason. The screen is a simple form: no tabs.
 */
type Editor = { mode: "new"; session: number } | { mode: "open"; transfer: CashTransfer };
const P = "company.cashtransfers";

interface Form { fromAccountId: string; toAccountId: string; date: string; amount: string; reference: string; note: string }
const toForm = (v: CashTransfer | null, today: string): Form => v
  ? { fromAccountId: v.fromAccountId, toAccountId: v.toAccountId, date: v.transferDate, amount: String(v.amount), reference: v.reference ?? "", note: v.note ?? "" }
  : { fromAccountId: "", toAccountId: "", date: today, amount: "", reference: "", note: "" };
const signature = (f: Form) => JSON.stringify(f);

/** Active accounts of an active branch where the caller holds the create permission (the server decides again, and needs the branch permission for BOTH accounts). */
function creatableAccounts(lookups: CashLookups, canOnBranch: (p: string, b: string) => boolean) {
  const active = new Set(lookups.branches.filter((b) => b.isActive).map((b) => b.id));
  return lookups.accounts.filter((a) => a.isActive && active.has(a.branchId) && canOnBranch(`${P}.create`, a.branchId));
}

export function CashTransfersPage() {
  const linked = useDocumentRoute();
  const { t } = useI18n();
  const tRef = useRef(t);
  tRef.current = t;
  const auth = useAuth();
  const { guard } = useUnsaved();
  const { format } = useDisplayFormat();
  const lookups = useCashLookups();
  const labels = useCashLabels(lookups);
  const [items, setItems] = useState<CashTransfer[] | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [total, setTotal] = useState(0);
  const [status, setStatus] = useState<"all" | CashDocStatus>("all");
  const [account, setAccount] = useState("all");
  const [editor, setEditor] = useState<Editor | null>(null);
  const newSession = useRef(0);
  const [notice, setNotice] = useState<string | null>(null);
  const [linkError, setLinkError] = useState<unknown>(null);
  const [linkAttempt, retryLink] = useState(0);
  const [linkLoaded, setLinkLoaded] = useState(false);
  useEffect(() => {
    if (!linked) return;
    let active = true;
    void auth.api.getCashTransfer(linked.id).then((transfer) => {
      if (active) { setLinkError(null); setEditor({ mode: "open", transfer }); setLinkLoaded(true); }
    }).catch((error: unknown) => {
      if (active && !auth.handleError(error)) setLinkError(error);
    });
    return () => { active = false; };
  }, [auth.api, auth.handleError, linked, linkAttempt]);


  const begin = useLatestRequest();
  const pager = usePagination([status, account]);
  const query = useMemo(() => ({ status: status === "all" ? undefined : status, cashAccountId: account === "all" ? undefined : account }), [status, account]);
  const load = useCallback(async () => {
    const live = begin();
    try {
      const r = await auth.api.listCashTransfers({ ...query, offset: pager.offset, limit: pager.limit });
      const total = requireTotal(r.total);
      if (!live()) return;
      setItems(r.transfers); setTotal(total); setLoadError(null);
    } catch (e) {
      if (!live()) return;
      if (!auth.handleError(e)) setLoadError(errorText(tRef.current, e, "cashd.error."));
    }
  }, [auth.api, auth.handleError, begin, query, pager.offset, pager.limit]);
  useEffect(() => { void load(); }, [load]);

  const retry = useLoadRetry(load, !!items && !loadError);
  useScreenRefresh(load, !editor);   // R5-3b: the command "Refresh this list" runs this screen's own reload while the list (not the editor) is shown
  const openNew = () => openEditor({ mode: "new", session: ++newSession.current });
  useScreenCreate(openNew, !!(!editor && !linked && items && lookups && auth.canAny(`${P}.create`) && creatableAccounts(lookups, auth.canOnBranch).length >= 2));
  if (linked && isDocumentUnavailable(linkError)) return <LinkedDocumentUnavailable base={linked.base} />;
  if (linkError) return <ErrorState title={t("nc.document")} message={errorText(t, linkError)} onRetry={() => { setLinkError(null); retryLink((n) => n + 1); }} />;
  if (linked && !linkLoaded) return <Loading />;
  if (loadError && !items) return <ErrorState title={t("cashx.title")} message={loadError} {...retry} />;
  if (!items || !lookups) return <Loading />;

  const creatable = creatableAccounts(lookups, auth.canOnBranch);
  const canNew = auth.canAny(`${P}.create`);

  function openEditor(next: Editor) { guard(() => { setNotice(null); setEditor(next); }); }
  function changed(v: CashTransfer) { if ((items ?? []).some((c) => c.id === v.id)) setItems((cur) => (cur ?? []).map((c) => (c.id === v.id ? v : c))); else void load(); }

  return (
    <section aria-labelledby="page-title">
      <PageHeader
        title={t("cashx.title")}
        description={t("cashx.subtitle")}
        actions={canNew && <button type="button" className="primary" disabled={creatable.length < 2} onClick={openNew}>{t("cashx.new")}</button>}
      />
      {lookups.denied && <Banner kind="warning" testId="lookup-denied">{t("cashd.lookup_denied")}</Banner>}
      {loadError && <Banner kind="error">{loadError}</Banner>}
      {notice && <Banner kind="success" testId="saved">{notice}</Banner>}

      <Card title={t("cashx.list")}>
        <ListToolbar pager={pager} testId="cx-toolbar" dirty={status !== "all" || account !== "all"} onClear={() => { setStatus("all"); setAccount("all"); }}
          filters={{ summary: [status !== "all" ? t(`cashd.status.${status}`) : "", account !== "all" ? labels.account(account) : ""].filter(Boolean).join(" · ") || t("cashd.filter_all"), children: <>
          <Field id="cx-f-status" size="M" label={t("cashd.filter_status")}>
            {(aria) => (
              <select {...aria} value={status} onChange={(e) => setStatus(e.target.value as typeof status)}>
                <option value="all">{t("cashd.filter_all")}</option>
                {(["draft", "submitted", "cancelled"] as const).map((s) => <option key={s} value={s}>{t(`cashd.status.${s}`)}</option>)}
              </select>
            )}
          </Field>
          <Field id="cx-f-account" size="L" label={t("cashd.filter_account")}>
            {(aria) => (
              <Combobox id={aria.id} describedBy={aria["aria-describedby"]} value={account} onChange={setAccount}
                options={[{ value: "all", label: t("cashd.filter_account_all") }, ...lookups.accounts.map((a): ComboboxOption => ({ value: a.id, label: labels.account(a.id) }))]} />
            )}
          </Field>
          </> }} />
        <TableViewport label={t("cashx.list")}>
          <table className="data-table">
            <caption className="visually-hidden">{t("cashx.list")}</caption>
            <thead>
              <tr>
                <th scope="col">{t("cashx.col.date")}</th><th scope="col">{t("cashx.col.from")}</th><th scope="col">{t("cashx.col.to")}</th><th scope="col">{t("cashx.col.amount")}</th>
                <th scope="col">{t("cashx.col.reference")}</th><th scope="col">{t("cashd.status")}</th><th scope="col">{t("cashd.actions")}</th>
              </tr>
            </thead>
            <tbody>
              {items.length === 0 && <tr><td colSpan={7}>{status === "all" && account === "all" ? t("cashx.none") : t("cashx.none_filtered")}</td></tr>}
              {items.map((v) => (
                <tr key={v.id} data-testid={`cx-${v.id}`}>
                  <td><bdi dir="ltr">{showDate(v.transferDate, format)}</bdi></td>
                  <td><bdi>{labels.account(v.fromAccountId)}</bdi></td>
                  <td><bdi>{labels.account(v.toAccountId)}</bdi></td>
                  <td className="num">{showMoney(v.amount, v.currency, format, lookups)}</td>
                  <td>{v.reference ? <bdi>{v.reference}</bdi> : "—"}</td>
                  <td><StatusChip status={v.status} /></td>
                  <td><RowAction onClick={() => openEditor({ mode: "open", transfer: v })}>{v.status === "draft" && auth.canOnBranch(`${P}.update`, v.branchId) ? t("cashd.edit") : t("cashd.view")}</RowAction></td>
                </tr>
              ))}
            </tbody>
          </table>
        </TableViewport>
        <Pagination pager={pager} total={total} />
      </Card>

      {editor && (
        <TransferForm
          key={editor.mode === "open" ? editor.transfer.id : `new-${editor.session}`}
          initial={editor.mode === "open" ? editor.transfer : null}
          lookups={lookups}
          onClose={() => guard(() => { if (linked) navigate(linked.base); else setEditor(null); })}
          onChanged={changed}
          onNotice={setNotice}
        />
      )}
    </section>
  );
}

function TransferForm({ initial, lookups, onClose, onChanged, onNotice }: {
  initial: CashTransfer | null; lookups: CashLookups; onClose: () => void; onChanged: (v: CashTransfer) => void; onNotice: (m: string | null) => void;
}) {
  const { t, locale } = useI18n();
  const auth = useAuth();
  const { format } = useDisplayFormat();
  const labels = useCashLabels(lookups);
  const createKey = useCreateKey();
  const minor = lookups.minor;
  const [current, setCurrent] = useState<CashTransfer | null>(initial);
  const today = useCompanyToday();
  const [baseline, setBaseline] = useState(() => signature(toForm(initial, today)));
  const [form, setForm] = useState<Form>(() => toForm(initial, today));
  // A7-M1 (D-278): a NEW document's default date is the company business date; it follows the zone while untouched (the baseline moves with it, so the form is not dirty) and never overrides a typed or loaded date.
  const [dateTouched, setDateTouched] = useState(false);
  useFollowCompanyToday(today, dateTouched || current !== null, (d) => { setForm((f) => (f.date === d ? f : { ...f, date: d })); setBaseline((b) => { const o = JSON.parse(b) as { date: string }; return o.date === d ? b : JSON.stringify({ ...o, date: d }); }); });
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [error, setError] = useState<string | null>(null);
  const [conflict, setConflict] = useState(false);
  const [busy, setBusy] = useState(false);
  const [cancelling, setCancelling] = useState(false);

  const isNew = current === null;
  const creatable = useMemo(() => creatableAccounts(lookups, auth.canOnBranch), [lookups, auth.canOnBranch]);
  const fromAccount = lookups.accounts.find((a) => a.id === form.fromAccountId);
  // the target is offered from the branch of the source only (D-211 Q7); the server enforces it
  const targets = creatable.filter((a) => a.id !== form.fromAccountId && (!fromAccount || a.branchId === fromAccount.branchId));
  const branchId = current?.branchId ?? fromAccount?.branchId ?? "";
  const currency = current?.currency ?? fromAccount?.currency ?? "";
  const canEdit = isNew ? creatable.length >= 2 : current.status === "draft" && auth.canOnBranch(`${P}.update`, current.branchId);
  const canSubmit = !!current && current.status === "draft" && auth.canOnBranch(`${P}.submit`, current.branchId);
  const canCancel = !!current && current.status !== "cancelled" && auth.canOnBranch(`${P}.cancel`, current.branchId);
  const dirty = signature(form) !== baseline;
  useReportUnsaved("cash-transfer-form", dirty, t("cashx.form_section"));

  const set = <K extends keyof Form>(k: K, v: Form[K]) => setForm((f) => ({ ...f, [k]: v }));
  const amount = parsePositiveDecimal(form.amount, minor);

  function validate(): Record<string, string> {
    const v: Record<string, string> = {};
    if (isNew) {
      if (!form.fromAccountId) v.fromAccountId = t("cashx.from_required");
      if (!form.toAccountId) v.toAccountId = t("cashx.to_required");
      else if (form.toAccountId === form.fromAccountId) v.toAccountId = t("cashx.same_account");
    }
    if (!DATE_SHAPE.test(form.date)) v.transferDate = t("cashx.date_required");
    if (!Number.isFinite(amount)) v.amount = t("cashx.amount_invalid");
    return v;
  }

  function apply(v: CashTransfer) {
    setCurrent(v); setBaseline(signature(toForm(v, today))); setForm(toForm(v, today)); setErrors({}); setConflict(false); onChanged(v);
  }

  const body = (): CashTransferInput => ({ transferDate: form.date, amount: Number.isFinite(amount) ? amount : null, reference: blankToNull(form.reference), note: blankToNull(form.note) });

  function failure(err: unknown) {
    if (auth.handleError(err)) return;
    if (err instanceof ApiError && err.status === 412) setConflict(true);
    else if (err instanceof ApiError && err.status === 400 && err.details.fields?.length) { setErrors(fieldErrors(t, err, "cashd")); setError(t("form.fix_errors")); }
    else {
      if (err instanceof ApiError && err.code === "idempotency_key_reused") createKey.rotate();
      setError(errorText(t, err, "cashd.error."));
    }
  }

  const linked = useDocumentRoute();
  const [tab, setTab] = useState(linked ? "history" : "editor");
  const historyActivity = useHistoryActivity(current, tab === "history");

  async function save(e: FormEvent) {
    setTab("editor");
    e.preventDefault();
    if (!canEdit) return;
    const v = validate();
    setErrors(v);
    if (Object.keys(v).length > 0) { setError(t("form.fix_errors")); return; }
    setBusy(true); setError(null); setConflict(false); onNotice(null);
    try {
      if (current === null) {
        const saved = await auth.api.createCashTransfer({ ...body(), fromAccountId: form.fromAccountId, toAccountId: form.toAccountId, idempotencyKey: createKey.keyFor(signature(form)) });
        createKey.rotate();
        apply(saved);
        onNotice(saved.replayed ? t("cashx.replayed") : t("cashx.created"));
      } else {
        const saved = await auth.api.updateCashTransfer(current.id, { ...body(), fromAccountId: current.fromAccountId, toAccountId: current.toAccountId }, current.revision);
        historyActivity.acknowledgeOwnChange(saved);
        apply(saved);
        onNotice(t("cashx.updated"));
      }
    } catch (err) { failure(err); } finally { setBusy(false); }
  }

  async function act(call: (v: CashTransfer) => Promise<CashTransfer>, message: string) {
    if (!current) return;
    setBusy(true); setError(null); setConflict(false); onNotice(null);
    try {
      const updated = await call(current);
      historyActivity.acknowledgeOwnChange(updated);
      apply(updated); onNotice(message);
    } catch (err) { failure(err); } finally { setBusy(false); setCancelling(false); }
  }

  async function reloadLatest() {
    if (!current) return;
    try { apply(await auth.api.getCashTransfer(current.id)); } catch (err) { if (!auth.handleError(err)) setError(errorText(t, err, "cashd.error.")); }
  }

  const accountSelect = (id: string, field: "fromAccountId" | "toAccountId", label: string, options: typeof creatable, hint: string, err?: string) => (
    <Field id={id} size="L" label={label} error={err} required={isNew} hint={isNew ? (creatable.length < 2 ? t("cashx.no_account") : hint) : undefined}>
      {(aria) => isNew
        ? (
          <Combobox id={aria.id} invalid={aria["aria-invalid"]} describedBy={aria["aria-describedby"]} required={aria["aria-required"]} value={form[field]} disabled={!canEdit} placeholder={t("cashx.select_account")}
            options={options.map((a): ComboboxOption => ({ value: a.id, code: a.code, label: cashAccountName(a, locale), labelAr: a.nameAr, labelEn: a.nameEn, searchText: a.bankName ?? undefined }))}
            onChange={(v) => { set(field, v); if (field === "fromAccountId") set("toAccountId", ""); }} />
        )
        : <input {...aria} name={field} value={labels.account(current![field])} readOnly />}
    </Field>
  );

  const editorFields = <>
    <div className="field-row">
      {accountSelect("cx-from", "fromAccountId", t("cashx.from"), creatable, t("cashx.from_hint"), errors.fromAccountId)}
      {accountSelect("cx-to", "toAccountId", t("cashx.to"), targets, t("cashx.to_hint"), errors.toAccountId)}
    </div>
    {branchId && <p className="hint" data-testid="cx-branch">{t("cashx.branch")}: <bdi>{labels.branch(branchId)}</bdi>{currency && <> · {t("cashx.currency")}: <bdi dir="ltr">{currency}</bdi></>}</p>}
    {current && <p data-testid="cx-status">{t("cashd.status")}: <StatusChip status={current.status} /></p>}
    <div className="field-row">
      <Field id="cx-date" size="S" label={t("cashx.date")} error={errors.transferDate} required>
        {(aria) => <input {...aria} name="transferDate" type="date" value={form.date} readOnly={!canEdit} dir="ltr" onChange={(e) => { setDateTouched(true); set("date", e.target.value); }} />}
      </Field>
      <Field id="cx-amount" size="M" label={t("cashx.amount")} error={errors.amount} required hint={t("cashx.amount_hint")}>
        {(aria) => <input {...aria} name="amount" type="text" inputMode="decimal" dir="ltr" value={form.amount} readOnly={!canEdit} autoComplete="off" onChange={(e) => set("amount", e.target.value)} />}
      </Field>
      <Field id="cx-reference" size="M" label={t("cashx.reference")} error={errors.reference}>
        {(aria) => <input {...aria} name="reference" type="text" value={form.reference} readOnly={!canEdit} maxLength={100} autoComplete="off" onChange={(e) => set("reference", e.target.value)} />}
      </Field>
      <Field id="cx-note" size="Fluid" label={t("cashx.note")} error={errors.note}>
        {(aria) => <textarea {...aria} name="note" value={form.note} readOnly={!canEdit} rows={3} maxLength={500} onChange={(e) => set("note", e.target.value)} />}
      </Field>
    </div>
  </>;

  return (
    <Card title={isNew ? t("cashx.form_new") : t("cashx.form_edit")}>
      {!isNew && current.status === "submitted" && <Banner kind="info" testId="form-submitted">{t("cashd.submitted_note")}</Banner>}
      {!isNew && current.status === "cancelled" && <Banner kind="info" testId="form-cancelled">{t("cashd.cancelled_note")}</Banner>}
      {!canEdit && !isNew && current.status === "draft" && <Banner kind="info" testId="form-read-only">{t("form.read_only")}</Banner>}
      {conflict && (
        <Banner kind="error" testId="form-conflict">
          {t("cashd.error.revision_conflict")} <button type="button" onClick={() => void reloadLatest()}>{t("form.reload_latest")}</button>
        </Banner>
      )}
      {error && <Banner kind="error" testId="form-error">{error}</Banner>}
      <form onSubmit={(e) => void save(e)} noValidate className="form-grid" aria-label={t("cashx.form_section")}>
        <Tabs hideSingleTab label={t("cashx.form_section")} value={tab} onChange={setTab} testId="cx-tabs" initialFocus={linked ? "history" : undefined} tabs={[
          { id: "editor", label: t("nc.editor"), dirty, content: editorFields },
          ...(current ? [{ id: "history", label: t("cashd.history"), activityLabel: historyActivity.label, content: <>
            <DocumentActivity source="cash_transfer" id={current.id} revision={current.revision} active={tab === "history"} />
            <Card title={t("cashd.history")}><EventsTable events={current.events} format={format} /></Card>
          </> }] : []),
        ]} />
        <p className="hint">{t("cashd.no_posting")}</p>
        <div className="actions">
          <button type="button" onClick={onClose}>{t("cashd.close_form")}</button>
          {canEdit && <button type="submit" className="primary" disabled={busy}>{busy ? t("loading") : t("cashd.save")}</button>}
          {canSubmit && <button type="button" disabled={busy || dirty} onClick={() => void act((v) => auth.api.submitCashTransfer(v.id, v.revision), t("cashx.submitted"))}>{t("cashd.submit")}</button>}
          {canCancel && <button type="button" className="danger" disabled={busy} onClick={() => setCancelling(true)}>{t("cashd.cancel_doc")}</button>}
        </div>
        {canSubmit && dirty && <p className="hint" data-testid="save-first">{t("cashd.save_first")}</p>}
      </form>
      {cancelling && <CancelDialog busy={busy} onClose={() => setCancelling(false)} onConfirm={(reason) => void act((v) => auth.api.cancelCashTransfer(v.id, reason, v.revision), t("cashx.cancelled"))} />}
    </Card>
  );
}
