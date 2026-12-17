import { navigate } from "../router";
import { useDocumentRoute } from "../notifications/DocumentRoute";
import { DocumentActivity, useHistoryActivity, isDocumentUnavailable, LinkedDocumentUnavailable } from "../notifications/DocumentActivity";
import { useInfoPublisher } from "../infoPanel/infoStore";
import { VOUCHERS_PAGE, type VoucherInfo } from "../infoPanel/providers";
import { useScreenCreate, useScreenRefresh } from "../screenRefresh";
import { ApiError, type Account, type CashDocStatus, type CashVoucher, type CashVoucherInput, type CashVoucherKind, type PartyRole } from "@hasm/api-client";
import { TableViewport, Combobox, ListToolbar, Pagination, Tabs, useI18n, usePagination, useLatestRequest, type ComboboxOption, type TabItem } from "@hasm/ui";
import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState, type FormEvent, type MouseEvent } from "react";
import { useAuth } from "../auth";
import { ErrorSummary } from "../ErrorSummary";
import { createErrorRules, tabsWithErrors as errorTabs } from "../formErrors";
import { Banner, Card, ErrorState, errorText, Field, fieldErrors, Loading, PageHeader, RecordHead, RecordNote, RowAction, requireTotal, useLoadRetry } from "../components";
import { useDisplayFormat } from "../useDisplayFormat";
import { useCompanyToday, useFollowCompanyToday } from "../useCompanyToday";
import { sumDecimalText } from "../format";
import { parsePositiveDecimal } from "../numberInput";
import { useReportUnsaved, useUnsaved } from "../unsaved";
import { useStickyActionBar } from "../useStickyActionBar";
import { localName } from "../ledgerCommon";
import { CancelDialog, DATE_SHAPE, EventsTable, StatusChip, blankToNull, newKey, shortId, showDate, showMoney, useCashLabels, useCashLookups, useCreateKey, type CashLookups } from "./cashDocs";
import { cashAccountName } from "./CashAccounts";

/**
 * Cash receipt and payment vouchers (Phase 3.14 slice S4a over the S2a backend). ONE implementation for the Web app and the Windows Desktop app. The server decides everything again (branch RBAC, the active account and
 * base-currency rules, the counter-account rules, optimistic concurrency by If-Match, idempotent creation, PostgreSQL guards); this screen validates for convenience and shows or hides controls from the caller's grants.
 * States: draft, submitted, cancelled ONLY. There is no approval, number, journal entry or balance here (D-214 keeps cash posting closed) and none is offered. A submitted voucher can only be cancelled, with a reason.
 */
type Editor = { mode: "new" } | { mode: "open"; voucher: CashVoucher };
const MAX_LINES = 499;
const P = "company.cashvouchers";

interface LineForm { key: string; accountId: string; amount: string; description: string }
interface Form { kind: CashVoucherKind; cashAccountId: string; date: string; party: { id: string; label: string } | null; reference: string; note: string; lines: LineForm[] }
const blankLine = (): LineForm => ({ key: newKey(), accountId: "", amount: "", description: "" });
const toForm = (v: CashVoucher | null, today: string): Form => v
  ? { kind: v.kind, cashAccountId: v.cashAccountId, date: v.voucherDate, party: v.partyId ? { id: v.partyId, label: shortId(v.partyId) } : null, reference: v.reference ?? "", note: v.note ?? "",
      lines: v.lines.map((l) => ({ key: newKey(), accountId: l.accountId, amount: String(l.amount), description: l.description ?? "" })) }
  : { kind: "receipt", cashAccountId: "", date: today, party: null, reference: "", note: "", lines: [blankLine()] };
const signature = (f: Form) => JSON.stringify({ ...f, party: f.party?.id ?? null, lines: f.lines.map(({ accountId, amount, description }) => ({ accountId, amount, description })) });

export function CashVouchersPage() {
  const linked = useDocumentRoute();
  const { t } = useI18n();
  const tRef = useRef(t);
  tRef.current = t;
  const auth = useAuth();
  const { guard } = useUnsaved();
  const { format } = useDisplayFormat();
  const lookups = useCashLookups();
  const labels = useCashLabels(lookups);
  const [items, setItems] = useState<CashVoucher[] | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [total, setTotal] = useState(0);
  const [status, setStatus] = useState<"all" | CashDocStatus>("all");
  const [kind, setKind] = useState<"all" | CashVoucherKind>("all");
  const [account, setAccount] = useState("all");
  const [editor, setEditor] = useState<Editor | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [linkError, setLinkError] = useState<unknown>(null);
  const [linkAttempt, retryLink] = useState(0);
  const [linkLoaded, setLinkLoaded] = useState(false);
  useEffect(() => {
    if (!linked) return;
    let active = true;
    void auth.api.getCashVoucher(linked.id).then((voucher) => {
      if (active) { setLinkError(null); setEditor({ mode: "open", voucher }); setLinkLoaded(true); }
    }).catch((error: unknown) => {
      if (active && !auth.handleError(error)) setLinkError(error);
    });
    return () => { active = false; };
  }, [auth.api, auth.handleError, linked, linkAttempt]);


  const listHeading = useRef<HTMLDivElement>(null);
  const editorRegion = useRef<HTMLElement>(null);
  const listReturn = useRef<{ trigger?: HTMLButtonElement; scrollTop: number } | null>(null);
  const editing = editor !== null;
  const editorKey = editor?.mode === "open" ? editor.voucher.id : editor?.mode;

  useLayoutEffect(() => {
    if (editing) {
      if (window.scrollY !== 0) window.scrollTo({ top: 0 });
      editorRegion.current?.focus({ preventScroll: true });
    } else if (listReturn.current) {
      const { trigger, scrollTop } = listReturn.current;
      listReturn.current = null;
      const focusTarget = trigger?.isConnected ? trigger : listHeading.current;
      focusTarget?.focus({ preventScroll: true });
      if (window.scrollY !== scrollTop) window.scrollTo({ top: scrollTop });
    }
  }, [editing, editorKey]);

  const begin = useLatestRequest();
  const pager = usePagination([status, kind, account]);
  const query = useMemo(() => ({ status: status === "all" ? undefined : status, kind: kind === "all" ? undefined : kind, cashAccountId: account === "all" ? undefined : account }), [status, kind, account]);
  const load = useCallback(async () => {
    const live = begin();
    try {
      const r = await auth.api.listCashVouchers({ ...query, offset: pager.offset, limit: pager.limit });
      const total = requireTotal(r.total);
      if (!live()) return;
      setItems(r.vouchers); setTotal(total); setLoadError(null);
    } catch (e) {
      if (!live()) return;
      if (!auth.handleError(e)) setLoadError(errorText(tRef.current, e, "cashd.error."));
    }
  }, [auth.api, auth.handleError, begin, query, pager.offset, pager.limit]);
  useEffect(() => { void load(); }, [load]);

  const retry = useLoadRetry(load, !!items && !loadError);
  useScreenRefresh(load, !editor);   // R5-3b: the command "Refresh this list" runs this screen's own reload while the list (not the editor) is shown
  const openNew = (event?: MouseEvent<HTMLButtonElement>) => openEditor({ mode: "new" }, event?.currentTarget);
  useScreenCreate(openNew, !!(!editor && !linked && items && lookups && auth.canAny(`${P}.create`) && creatableAccounts(lookups, auth.canOnBranch).length > 0));
  if (linked && isDocumentUnavailable(linkError)) return <LinkedDocumentUnavailable base={linked.base} />;
  if (linkError) return <ErrorState title={t("nc.document")} message={errorText(t, linkError)} onRetry={() => { setLinkError(null); retryLink((n) => n + 1); }} />;
  if (linked && !linkLoaded) return <Loading />;
  if (loadError && !items) return <ErrorState title={t("cashv.title")} message={loadError} {...retry} />;
  if (!items || !lookups) return <Loading />;

  const creatable = creatableAccounts(lookups, auth.canOnBranch);
  const canNew = auth.canAny(`${P}.create`);

  function openEditor(next: Editor, trigger?: HTMLButtonElement) {
    guard(() => {
      listReturn.current = { trigger, scrollTop: window.scrollY };
      setNotice(null);
      setEditor(next);
    });
  }
  function changed(v: CashVoucher) { if ((items ?? []).some((c) => c.id === v.id)) setItems((cur) => (cur ?? []).map((c) => (c.id === v.id ? v : c))); else void load(); }

  const feedback = <>
    {lookups.denied && <Banner kind="warning" testId="lookup-denied">{t("cashd.lookup_denied")}</Banner>}
    {loadError && <Banner kind="error">{loadError}</Banner>}
    {notice && <Banner kind="success" testId="saved">{notice}</Banner>}
  </>;

  return (
    <>
      {editor && (
        <section className="voucher-editor" ref={editorRegion} tabIndex={-1} aria-label={t(editor.mode === "new" ? "cashv.form_new" : "cashv.form_edit")}>
          {feedback}
          <VoucherForm
            key={editor.mode === "open" ? editor.voucher.id : "new"}
            initial={editor.mode === "open" ? editor.voucher : null}
            lookups={lookups}
            onClose={() => guard(() => { if (linked) navigate(linked.base); else setEditor(null); })}
            onChanged={changed}
            onCreated={(v, message) => { changed(v); setNotice(message); setEditor({ mode: "open", voucher: v }); }}
            onNotice={setNotice}
          />
        </section>
      )}
      <section className="voucher-list" aria-labelledby="page-title" data-testid="cv-list-workspace">
        <div ref={listHeading} tabIndex={-1} aria-label={t("cashv.title")}>
          <PageHeader
            title={t("cashv.title")}
            description={t("cashv.subtitle")}
            actions={canNew && <button type="button" className="primary" disabled={creatable.length === 0} onClick={openNew}>{t("cashv.new")}</button>}
          />
        </div>
        {!editing && feedback}

        <Card title={t("cashv.list")}>
          <ListToolbar pager={pager} testId="cv-toolbar" dirty={status !== "all" || kind !== "all" || account !== "all"} onClear={() => { setStatus("all"); setKind("all"); setAccount("all"); }}
            filters={{ summary: [status !== "all" ? t(`cashd.status.${status}`) : "", kind !== "all" ? t(`cashv.kind.${kind}`) : "", account !== "all" ? labels.account(account) : ""].filter(Boolean).join(" · ") || t("cashd.filter_all"), children: <>
            <Field id="cv-f-status" size="M" label={t("cashd.filter_status")}>
              {(aria) => (
                <select {...aria} value={status} onChange={(e) => setStatus(e.target.value as typeof status)}>
                  <option value="all">{t("cashd.filter_all")}</option>
                  {(["draft", "submitted", "cancelled"] as const).map((s) => <option key={s} value={s}>{t(`cashd.status.${s}`)}</option>)}
                </select>
              )}
            </Field>
            <Field id="cv-f-kind" size="M" label={t("cashv.filter_kind")}>
              {(aria) => (
                <select {...aria} value={kind} onChange={(e) => setKind(e.target.value as typeof kind)}>
                  <option value="all">{t("cashv.filter_kind_all")}</option>
                  <option value="receipt">{t("cashv.kind.receipt")}</option>
                  <option value="payment">{t("cashv.kind.payment")}</option>
                </select>
              )}
            </Field>
            <Field id="cv-f-account" size="L" label={t("cashd.filter_account")}>
              {(aria) => (
                <Combobox id={aria.id} describedBy={aria["aria-describedby"]} value={account} onChange={setAccount}
                  options={[{ value: "all", label: t("cashd.filter_account_all") }, ...lookups.accounts.map((a): ComboboxOption => ({ value: a.id, label: labels.account(a.id) }))]} />
              )}
            </Field>
            </> }} />
          <TableViewport label={t("cashv.list")}>
            <table className="data-table">
              <caption className="visually-hidden">{t("cashv.list")}</caption>
              <thead>
                <tr>
                  <th scope="col">{t("cashv.col.reference")}</th><th scope="col">{t("cashv.col.kind")}</th><th scope="col">{t("cashv.col.date")}</th>
                  <th scope="col">{t("cashv.col.total")}</th><th scope="col">{t("cashd.status")}</th><th scope="col">{t("cashv.col.account")}</th><th scope="col">{t("cashd.actions")}</th>
                </tr>
              </thead>
              <tbody>
                {items.length === 0 && <tr><td colSpan={7}>{status === "all" && kind === "all" && account === "all" ? t("cashv.none") : t("cashv.none_filtered")}</td></tr>}
                {items.map((v) => (
                  <tr key={v.id} data-testid={`cv-${v.id}`}>
                    <th scope="row">{v.reference ? <bdi>{v.reference}</bdi> : "—"}</th>
                    <td>{t(`cashv.kind.${v.kind}`)}</td>
                    <td><bdi dir="ltr">{showDate(v.voucherDate, format)}</bdi></td>
                    <td className="num">{showMoney(v.total, v.currency, format, lookups)}</td>
                    <td><StatusChip status={v.status} /></td>
                    <td><bdi>{labels.account(v.cashAccountId)}</bdi></td>
                    <td><RowAction onClick={(event) => openEditor({ mode: "open", voucher: v }, event.currentTarget)}>{v.status === "draft" && auth.canOnBranch(`${P}.update`, v.branchId) ? t("cashd.edit") : t("cashd.view")}</RowAction></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </TableViewport>
          <Pagination pager={pager} total={total} />
        </Card>

      </section>

    </>
  );
}

/** Active cash and bank accounts of an active branch where the caller holds the create permission (the server decides again). */
function creatableAccounts(lookups: CashLookups, canOnBranch: (p: string, b: string) => boolean) {
  const active = new Set(lookups.branches.filter((b) => b.isActive).map((b) => b.id));
  return lookups.accounts.filter((a) => a.isActive && active.has(a.branchId) && canOnBranch(`${P}.create`, a.branchId));
}

function VoucherForm({ initial, lookups, onClose, onChanged, onCreated, onNotice }: {
  initial: CashVoucher | null; lookups: CashLookups; onClose: () => void; onChanged: (v: CashVoucher) => void; onCreated: (v: CashVoucher, message: string) => void; onNotice: (m: string | null) => void;
}) {
  const { t, locale } = useI18n();
  const auth = useAuth();
  const { format } = useDisplayFormat();
  const labels = useCashLabels(lookups);
  const createKey = useCreateKey();
  const minor = lookups.minor;
  const [current, setCurrent] = useState<CashVoucher | null>(initial);
  const today = useCompanyToday();
  const [baseline, setBaseline] = useState(() => signature(toForm(initial, today)));
  const [form, setForm] = useState<Form>(() => toForm(initial, today));
  // A7-M1 (D-278): a NEW document's default date is the company business date; it follows the zone while untouched (the baseline moves with it, so the form is not dirty) and never overrides a typed or loaded date.
  const [dateTouched, setDateTouched] = useState(false);
  useFollowCompanyToday(today, dateTouched || current !== null, (d) => { setForm((f) => (f.date === d ? f : { ...f, date: d })); setBaseline((b) => { const o = JSON.parse(b) as { date: string }; return o.date === d ? b : JSON.stringify({ ...o, date: d }); }); });
  const linked = useDocumentRoute();
  const [tab, setTab] = useState(linked ? "history" : "lines");
  const historyActivity = useHistoryActivity(current, tab === "history");
  const [noteOpen, setNoteOpen] = useState(() => toForm(initial, today).note !== "");   // the Note is a disclosure: closed until it holds text or an error
  const formRef = useRef<HTMLFormElement>(null);
  const [summaryFocus, setSummaryFocus] = useState(0);
  const fixErrors = () => { setError(t("form.fix_errors")); setSummaryFocus((n) => n + 1); };
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [error, setError] = useState<string | null>(null);
  const [conflict, setConflict] = useState(false);
  const [busy, setBusy] = useState(false);
  const [cancelling, setCancelling] = useState(false);
  const [counter, setCounter] = useState<{ accounts: Account[]; denied: boolean } | null>(null);

  const isNew = current === null;
  const creatable = useMemo(() => creatableAccounts(lookups, auth.canOnBranch), [lookups, auth.canOnBranch]);
  const branchId = current?.branchId ?? lookups.accounts.find((a) => a.id === form.cashAccountId)?.branchId ?? "";
  const canEdit = isNew ? creatable.length > 0 : current.status === "draft" && auth.canOnBranch(`${P}.update`, current.branchId);
  const canSubmit = !!current && current.status === "draft" && auth.canOnBranch(`${P}.submit`, current.branchId);
  const canCancel = !!current && current.status !== "cancelled" && auth.canOnBranch(`${P}.cancel`, current.branchId);
  const currency = current?.currency ?? lookups.accounts.find((a) => a.id === form.cashAccountId)?.currency ?? "";
  const voucherStatus = current?.status ?? "draft";
  const info = useMemo<VoucherInfo>(() => ({ status: voucherStatus, currency }), [voucherStatus, currency]);
  useInfoPublisher(VOUCHERS_PAGE, info);
  const dirty = signature(form) !== baseline;
  useReportUnsaved("cash-voucher-form", dirty, t("cashv.form_section"));

  // the chart is read only to offer counter accounts; without the permission the picker is empty and says so (the server validates every account again)
  useEffect(() => {
    if (!auth.can("company.accounts.view")) { setCounter({ accounts: [], denied: true }); return; }
    let live = true;
    auth.api.listAccounts().then((r) => { if (live) setCounter({ accounts: r.accounts.filter((a) => a.postable && a.isActive), denied: false }); }, (e) => { if (!auth.handleError(e) && live) setCounter({ accounts: [], denied: true }); });
    return () => { live = false; };
  }, [auth.api, auth.handleError, auth.can]);

  const setField = <K extends keyof Form>(k: K, v: Form[K]) => setForm((f) => ({ ...f, [k]: v }));
  const setLine = (key: string, patch: Partial<LineForm>) => setForm((f) => ({ ...f, lines: f.lines.map((l) => (l.key === key ? { ...l, ...patch } : l)) }));
  const parsedLines = form.lines.map((l) => parsePositiveDecimal(l.amount, minor));
  // exact decimal sum (no float addition) of the valid lines, for the displayed total only
  const total = sumDecimalText(parsedLines.filter((a) => Number.isFinite(a))) ?? "0";

  function validate(): Record<string, string> {
    const v: Record<string, string> = {};
    if (isNew && !form.cashAccountId) v.cashAccountId = t("cashv.account_required");
    if (!DATE_SHAPE.test(form.date)) v.voucherDate = t("cashv.date_required");
    form.lines.forEach((l, n) => {
      if (!l.accountId) v[`lines[${n}].accountId`] = t("cashv.line_account_required");
      if (!Number.isFinite(parsedLines[n]!)) v[`lines[${n}].amount`] = t("cashv.amount_invalid");
    });
    return v;
  }
  /** A line error reveals the Lines tab (the header fields belong to no tab, so the summary link focuses them with no tab change). */
  const revealLines = (errs: Record<string, string>) => { if (Object.keys(errs).some((k) => k.startsWith("lines"))) setTab("lines"); };

  function apply(v: CashVoucher) {
    const next = toForm(v, today);
    setCurrent(v); setBaseline(signature(next)); setForm(next); setNoteOpen((o) => o || next.note !== ""); setErrors({}); setConflict(false); onChanged(v);
  }

  function body(): CashVoucherInput {
    return {
      voucherDate: form.date, partyId: form.party?.id ?? null, reference: blankToNull(form.reference), note: blankToNull(form.note),
      lines: form.lines.map((l, n) => ({ accountId: l.accountId || null, amount: Number.isFinite(parsedLines[n]!) ? parsedLines[n]! : null, description: blankToNull(l.description) })),
    };
  }

  function failure(err: unknown) {
    if (auth.handleError(err)) return;
    if (err instanceof ApiError && err.status === 412) setConflict(true);
    else if (err instanceof ApiError && err.status === 400 && err.details.fields?.length) {
      const fe = fieldErrors(t, err, "cashd");
      setErrors(fe); fixErrors(); revealLines(fe);
    } else {
      if (err instanceof ApiError && err.code === "idempotency_key_reused") createKey.rotate();
      setError(errorText(t, err, "cashd.error."));
    }
  }

  async function save(e: FormEvent) {
    e.preventDefault();
    if (!canEdit) return;
    const v = validate();
    setErrors(v);
    if (Object.keys(v).length > 0) { fixErrors(); revealLines(v); return; }
    setBusy(true); setError(null); setConflict(false); onNotice(null);
    try {
      if (current === null) {
        const input: CashVoucherInput = { ...body(), kind: form.kind, cashAccountId: form.cashAccountId };
        const saved = await auth.api.createCashVoucher({ ...input, idempotencyKey: createKey.keyFor(signature(form)) });
        createKey.rotate();
        onCreated(saved, saved.replayed ? t("cashv.replayed") : t("cashv.created"));
      } else {
        const saved = await auth.api.updateCashVoucher(current.id, { ...body(), kind: current.kind, cashAccountId: current.cashAccountId }, current.revision);
        historyActivity.acknowledgeOwnChange(saved);
        apply(saved);
        onNotice(t("cashv.updated"));
      }
    } catch (err) { failure(err); } finally { setBusy(false); }
  }

  async function act(call: (v: CashVoucher) => Promise<CashVoucher>, message: string) {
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
    try { apply(await auth.api.getCashVoucher(current.id)); } catch (err) { if (!auth.handleError(err)) setError(errorText(t, err, "cashd.error.")); }
  }

  // The counter-account list is dynamic and can be long: the shared searchable Combobox (QA-08); code and localized name, searched by either.
  const counterOptions: ComboboxOption[] = useMemo(() => (counter?.accounts ?? []).map((a) => ({ value: a.id, code: a.code, label: localName(a, locale), labelAr: a.nameAr, labelEn: a.nameEn })), [counter, locale]);

  const linesPanel = (
    <div className="voucher-lines" data-testid="cv-lines">
      {counter?.denied && canEdit && <Banner kind="warning" testId="counter-denied">{t("cashv.counter_denied")}</Banner>}
      {errors.lines && <p className="field-error" role="alert">{errors.lines}</p>}
      <TableViewport label={t("cashv.lines")}>
        <table className="data-table">
          <caption className="visually-hidden">{t("cashv.lines")}</caption>
          <thead><tr><th scope="col">#</th><th scope="col">{t("cashv.line_account")}</th><th scope="col">{t("cashv.line_amount")}</th><th scope="col">{t("cashv.line_description")}</th>{canEdit && <th scope="col">{t("cashd.actions")}</th>}</tr></thead>
          <tbody>
            {form.lines.map((l, n) => (
              <tr key={l.key} data-testid={`cv-line-${n}`}>
                <th scope="row">{n + 1}</th>
                <td>
                  <Field id={`cv-l${n}-account`} size="L" label={`${t("cashv.line_n", { n: n + 1 })} — ${t("cashv.line_account")}`} labelHidden error={errors[`lines[${n}].accountId`]}>
                    {(aria) => <Combobox id={aria.id} invalid={aria["aria-invalid"]} describedBy={aria["aria-describedby"]} value={l.accountId} disabled={!canEdit} clearable placeholder={t("cashv.select_account")} options={counterOptions} selectedLabel={l.accountId ? shortId(l.accountId) : undefined} onChange={(v) => setLine(l.key, { accountId: v })} />}
                  </Field>
                </td>
                <td>
                  <Field id={`cv-l${n}-amount`} size="S" label={`${t("cashv.line_n", { n: n + 1 })} — ${t("cashv.line_amount")}`} labelHidden error={errors[`lines[${n}].amount`]}>
                    {(aria) => <input {...aria} type="text" inputMode="decimal" dir="ltr" value={l.amount} readOnly={!canEdit} autoComplete="off" onChange={(e) => setLine(l.key, { amount: e.target.value })} />}
                  </Field>
                </td>
                <td>
                  <Field id={`cv-l${n}-description`} size="L" label={`${t("cashv.line_n", { n: n + 1 })} — ${t("cashv.line_description")}`} labelHidden error={errors[`lines[${n}].description`]}>
                    {(aria) => <input {...aria} type="text" value={l.description} readOnly={!canEdit} maxLength={500} autoComplete="off" onChange={(e) => setLine(l.key, { description: e.target.value })} />}
                  </Field>
                </td>
                {canEdit && <td><button type="button" aria-label={t("cashv.remove_line", { n: n + 1 })} onClick={() => setForm((f) => ({ ...f, lines: f.lines.filter((x) => x.key !== l.key) }))}>×</button></td>}
              </tr>
            ))}
          </tbody>
        </table>
      </TableViewport>
      <div className="voucher-line-footer">
        {canEdit && <button type="button" disabled={form.lines.length >= MAX_LINES} onClick={() => setForm((f) => ({ ...f, lines: [...f.lines, blankLine()] }))}>{t("cashv.add_line")}</button>}
        <p className="hint">{t("cashv.lines_hint")}</p>
      </div>
    </div>
  );

  // the record header (kind, cash account, date, party, reference, note) sits above the tabs (R4-7d): its controls belong to no tab, so the summary links focus them with no tab change
  const rules = createErrorRules<"lines">({
    tabOrder: ["lines"], fallbackTab: null, lineTab: "lines",
    fields: {
      cashAccountId: { tab: null, id: "cv-account", label: t("cashv.account_field") }, voucherDate: { tab: null, id: "cv-date", label: t("cashv.date") },
      partyId: { tab: null, id: "cv-party", label: t("cashv.party") }, reference: { tab: null, id: "cv-reference", label: t("cashv.reference") },
      note: { tab: null, id: "cv-note", label: t("cashv.note") }, lines: { tab: "lines", id: null, label: t("cashv.tab.lines") },
    },
    lineColumns: {
      accountId: { id: (n) => `cv-l${n}-account`, label: t("cashv.line_account") }, amount: { id: (n) => `cv-l${n}-amount`, label: t("cashv.line_amount") },
      description: { id: (n) => `cv-l${n}-description`, label: t("cashv.line_description") },
    },
    lineLabel: (n) => t("form.error_summary.line", { n }),
  });
  const invalidTabs = errorTabs(errors, rules);
  const linesErr = invalidTabs.has("lines");
  const linesDirty = linesChanged(baseline, form);
  const notesError = errors.note;
  useEffect(() => { if (notesError) setNoteOpen(true); }, [notesError]);   // an error on the Note opens its disclosure so the summary link can focus it
  const { barRef, keepFocusAboveBar } = useStickyActionBar(true);   // Save/Cancel stay reachable on every tab (shared with the commercial, stock and stocktake editors)
  const tabs: TabItem[] = [
    { id: "lines", label: t("cashv.tab.lines"), content: linesPanel, invalid: linesErr, dirty: linesDirty },
    ...(current ? [{ id: "history", label: t("cashd.tab.history"), activityLabel: historyActivity.label, content: <>
      <DocumentActivity source="cash_voucher" id={current.id} revision={current.revision} active={tab === "history"} />
      <EventsTable events={current.events} format={format} />
    </> } as TabItem] : []),
  ];

  const accountLabel = isNew ? (() => { const a = creatable.find((x) => x.id === form.cashAccountId); return a ? `${a.code} — ${cashAccountName(a, locale)}` : ""; })() : labels.account(current.cashAccountId);
  const headerSummary = [t(`cashv.kind.${form.kind}`), accountLabel, form.date, `${t("cashv.total")}: ${showMoney(total, currency, format, lookups)}`].filter((x) => !!x).join(" · ");

  return (
    <>
      <div className="voucher-heading">
        <h2>{t(`cashv.form.${form.kind}`)}</h2>
        <button type="button" className="ghost" onClick={onClose}>{t("cashv.back_to_list")}</button>
      </div>
      {!isNew && current.status === "submitted" && <Banner kind="info" testId="form-submitted">{t("cashd.submitted_note")}</Banner>}
      {!isNew && current.status === "cancelled" && <Banner kind="info" testId="form-cancelled">{t("cashd.cancelled_note")}</Banner>}
      {!canEdit && !isNew && current.status === "draft" && <Banner kind="info" testId="form-read-only">{t("form.read_only")}</Banner>}
      {conflict && (
        <Banner kind="error" testId="form-conflict">
          {t("cashd.error.revision_conflict")} <button type="button" onClick={() => void reloadLatest()}>{t("form.reload_latest")}</button>
        </Banner>
      )}
      {error && <Banner kind="error" testId="form-error">{error}</Banner>}
      <form onSubmit={(e) => void save(e)} noValidate aria-label={t("cashv.form_section")} ref={formRef} onFocus={keepFocusAboveBar}>
        {/* the identity of the voucher stays visible whichever tab is open: the record header above the tabs (R4-7d, D-406) */}
        <RecordHead label={t("cashv.header_label")} summary={headerSummary} forceOpen={Object.keys(errors).length > 0} testId="cv-header">
          <div className="voucher-identity">
            <strong>{t("cashv.header_label")}{current?.reference && <> · <bdi>{current.reference}</bdi></>}</strong>
            <span data-testid="cv-status"><StatusChip status={current?.status ?? "draft"} /></span>
          </div>
          <div className="field-row voucher-fields">
            <Field id="cv-kind" size="S" label={t("cashv.kind_field")}>
              {(aria) => isNew
                ? <select {...aria} name="kind" value={form.kind} disabled={!canEdit} onChange={(e) => setField("kind", e.target.value as CashVoucherKind)}><option value="receipt">{t("cashv.kind.receipt")}</option><option value="payment">{t("cashv.kind.payment")}</option></select>
                : <input {...aria} name="kind" value={t(`cashv.kind.${current.kind}`)} readOnly />}
            </Field>
            <Field id="cv-account" size="M" label={t("cashv.account_field")} error={errors.cashAccountId} required={isNew} hint={isNew ? (creatable.length === 0 ? t("cashv.no_account") : t("cashv.account_hint")) : undefined}>
              {(aria) => isNew
                ? (
                  <Combobox id={aria.id} invalid={aria["aria-invalid"]} describedBy={aria["aria-describedby"]} required={aria["aria-required"]} value={form.cashAccountId} disabled={!canEdit} placeholder={t("form.select")}
                    options={creatable.map((a): ComboboxOption => ({ value: a.id, code: a.code, label: cashAccountName(a, locale), labelAr: a.nameAr, labelEn: a.nameEn, searchText: a.bankName ?? undefined }))}
                    onChange={(v) => setField("cashAccountId", v)} />
                )
                : <input {...aria} name="cashAccountId" value={labels.account(current.cashAccountId)} readOnly />}
            </Field>
            <Field id="cv-date" size="S" label={t("cashv.date")} error={errors.voucherDate} required>
              {(aria) => <input {...aria} name="voucherDate" type="date" value={form.date} readOnly={!canEdit} dir="ltr" onChange={(e) => { setDateTouched(true); setField("date", e.target.value); }} />}
            </Field>
            <PartyPicker value={form.party} error={errors.partyId} disabled={!canEdit} onPick={(p) => setField("party", p)} onClear={() => setField("party", null)} />
            <Field id="cv-reference" size="S" label={t("cashv.reference")} error={errors.reference}>
              {(aria) => <input {...aria} name="reference" type="text" value={form.reference} readOnly={!canEdit} maxLength={100} autoComplete="off" onChange={(e) => setField("reference", e.target.value)} />}
            </Field>
          </div>
          <div className="record-foot">
            <p className="hint" data-testid="cv-meta">
              <span data-testid="cv-total"><strong>{t("cashv.total")}:</strong> {showMoney(total, currency, format, lookups)}</span>
              {branchId && <span data-testid="cv-branch"> · {t("cashv.branch")}: <bdi>{labels.branch(branchId)}</bdi>{current && <> · {t("cashv.currency")}: <bdi dir="ltr">{current.currency}</bdi></>}</span>}
            </p>
            <RecordNote label={t("cashv.note")} open={noteOpen} onOpenChange={setNoteOpen}>
              <Field id="cv-note" size="Fluid" label={t("cashv.note")} labelHidden error={errors.note}>
                {(aria) => <textarea {...aria} name="note" value={form.note} readOnly={!canEdit} rows={2} maxLength={500} onChange={(e) => setField("note", e.target.value)} />}
              </Field>
            </RecordNote>
          </div>
        </RecordHead>
        <ErrorSummary errors={errors} rules={rules} availableTabs={new Set(tabs.filter((x) => !x.disabled).map((x) => x.id))} reveal={setTab} rootRef={formRef} focusToken={summaryFocus} />
        <Tabs label={t("cashv.tabs_label")} tabs={tabs} value={tab} onChange={setTab} testId="cv-tabs" initialFocus={linked ? "history" : undefined} />
        <div className="actions jrn-actions voucher-actions" data-testid="cv-actions" ref={barRef}>
          <button type="button" onClick={onClose}>{t("cashd.close_form")}</button>
          {canEdit && <button type="submit" className="primary" disabled={busy}>{busy ? t("loading") : t("cashd.save")}</button>}
          {canSubmit && <button type="button" disabled={busy || dirty} onClick={() => void act((v) => auth.api.submitCashVoucher(v.id, v.revision), t("cashv.submitted"))}>{t("cashd.submit")}</button>}
          {canCancel && <button type="button" className="danger" disabled={busy} onClick={() => setCancelling(true)}>{t("cashd.cancel_doc")}</button>}
        </div>
        <p className="hint">{t("cashd.no_posting")}</p>
        {canSubmit && dirty && <p className="hint" data-testid="save-first">{t("cashd.save_first")}</p>}
      </form>
      {cancelling && <CancelDialog busy={busy} onClose={() => setCancelling(false)} onConfirm={(reason) => void act((v) => auth.api.cancelCashVoucher(v.id, reason, v.revision), t("cashv.cancelled"))} />}
    </>
  );
}

/** Whether the line set differs from the saved one (the Lines tab's unsaved indicator; the header fields are not a tab). */
function linesChanged(baseline: string, form: Form) {
  const saved = JSON.parse(baseline) as { lines: unknown };
  const now = JSON.parse(signature(form)) as typeof saved;
  return JSON.stringify(saved.lines) !== JSON.stringify(now.lines);
}

/** Searches customers and suppliers on the server (the caller needs the party-role view permission, otherwise the lookup is refused and says so). The party is optional. */
function PartyPicker({ value, error, disabled, onPick, onClear }: { value: { id: string; label: string } | null; error?: string; disabled: boolean; onPick: (p: { id: string; label: string }) => void; onClear: () => void }) {
  const { t } = useI18n();
  const auth = useAuth();
  const [term, setTerm] = useState("");
  const [results, setResults] = useState<PartyRole[]>([]);
  const [denied, setDenied] = useState(false);
  useEffect(() => {
    if (!term.trim()) { setResults([]); return; }
    const h = setTimeout(() => {
      void auth.api.listPartyRoles(undefined, { search: term.trim(), limit: 20 }).then((r) => { setDenied(false); setResults(r.items.filter((x) => x.isActive)); })
        .catch((e) => { if (e instanceof ApiError && e.status === 403) setDenied(true); setResults([]); });
    }, 250);
    return () => clearTimeout(h);
  }, [term, auth.api]);
  if (disabled) return value ? <Field id="cv-party" size="M" label={t("cashv.party")}>{(aria) => <input {...aria} readOnly dir="auto" value={value.label} data-testid="party-chosen" />}</Field> : null;
  return (
    <Field id="cv-party" size="M" label={t("cashv.party")} error={error} help={t("cashv.party_search")}>
      {(aria) => (
        <>
          {value && (
            <div data-testid="party-chosen">
              <bdi>{value.label}</bdi>{" "}
              <button type="button" onClick={onClear}>{t("cashv.party_clear")}</button>
            </div>
          )}
          <input {...aria} type="search" value={term} dir="auto" autoComplete="off" onChange={(e) => setTerm(e.target.value)} />
          {denied && <p className="hint" data-testid="party-denied">{t("cashv.party_denied")}</p>}
          {results.length > 0 && (
            <select aria-label={t("cashv.party_pick")} value="" onChange={(e) => { const r = results.find((x) => x.partyId === e.target.value); if (r) { onPick({ id: r.partyId, label: `${r.partyCode} — ${r.partyName}` }); setTerm(""); setResults([]); } }}>
              <option value="">{t("form.select")}</option>
              {results.map((r) => <option key={r.id} value={r.partyId}>{r.partyCode} — {r.partyName}</option>)}
            </select>
          )}
        </>
      )}
    </Field>
  );
}
