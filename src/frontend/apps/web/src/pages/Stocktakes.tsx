import { navigate } from "../router";
import { useDocumentRoute } from "../notifications/DocumentRoute";
import { DocumentActivity, useHistoryActivity, isDocumentUnavailable, LinkedDocumentUnavailable } from "../notifications/DocumentActivity";
import { useScreenCreate, useScreenRefresh } from "../screenRefresh";
import { ApiError, type StockAdjustment, type StockItemRef, type StockWarehouseRef, type Stocktake, type StocktakeCapabilities, type StocktakeInput, type StocktakeStatus, type StocktakeSummary } from "@hasm/api-client";
import { expandExponent, isZeroAmount, multiplyDecimalText, sumDecimalText } from "../format";
import { parseDecimalInput } from "../numberInput";
import { ListToolbar, Pagination, TableViewport, Tabs, useI18n, useLatestRequest, usePagination, type TabItem, DateInput } from "@hasm/ui";
import { FilterDateInput } from "../FilterDateInput";
import { Fragment, useCallback, useEffect, useMemo, useRef, useState, type FormEvent } from "react";
import { useAuth } from "../auth";
import { ErrorSummary } from "../ErrorSummary";
import { createErrorRules, firstErrorTab, tabsWithErrors as errorTabs } from "../formErrors";
import { useDisplayFormat } from "../useDisplayFormat";
import { snapshotWithDate, useCompanyToday, useFollowCompanyToday } from "../useCompanyToday";
import { Banner, Card, ConfirmDialog, ErrorState, Field, Loading, PageHeader, RecordHead, RecordNote, RowAction, useLoadRetry } from "../components";
import { useReportUnsaved, useUnsaved } from "../unsaved";
import { useStickyActionBar } from "../useStickyActionBar";
import { blankToNull, invName, stockQty } from "./inventoryCommon";
import { whName } from "./StockDocuments";
import { StockAdjustmentPanel } from "./StockAdjustmentPanel";
import { StocktakeTrackingEditor, countKind, countRow, countInputs, type CountRow } from "./StocktakeTrackingEditor";

/**
 * Stocktake (Phase 3.8B-1): the count sheet of one warehouse with the book quantity of the costing ledger as of the count date and the exact variance per item, from draft to approval. ONE implementation for
 * Web and Windows Desktop; the screen only drives the server, which enforces every rule (warehouse-scoped permissions, separation of duties, exact conversion, numbering, fiscal period, life cycle, audit).
 * A stocktake changes NO stock and creates NO journal entry. The editor uses the shared Tabs standard (Lines, History, Adjustment) under the shared record header (R4-7c, D-404: warehouse, count date, reference, notes and the decision note are a header above the tabs, no Details tab);
 * a NEW stocktake shows the header only until a saved count exists, the Adjustment tab only when an adjustment is linked. The identity and the workflow actions stay outside the tabs, and switching tabs
 * never saves or resets input.
 */
const PAGE = 25;
const STATUSES: StocktakeStatus[] = [1, 2, 3, 4, 5];
// A7-M1 (D-278): the count date default is the company business date (useCompanyToday), never the browser's or UTC's day.
/** A counted quantity: zero is a valid count, so this is a non-negative decimal with at most 10 decimals (NaN when invalid). */
const parseCount = (s: string): number => { const n = parseDecimalInput(s); return Number.isFinite(n) && n >= 0 && Number(n.toFixed(10)) === n ? n : Number.NaN; };

interface LineRow { key: number; item: StockItemRef; unitId: string; counted: string; reason: string; book: number | null; tracking: CountRow[] }
const trackingValid = (l: LineRow) => { const kind = countKind(l.item); return kind ? countInputs(l.tracking, kind, !!l.item.hasExpiry) !== null : l.tracking.length === 0; };
const trackingReady = (l: LineRow) => trackingValid(l) && (!countKind(l.item) || l.tracking.length > 0);
interface Form { countDate: string; reference: string; notes: string; lines: LineRow[] }
let rowKey = 0;
const snap = (f: Form) => JSON.stringify({ ...f, lines: f.lines.map((l) => [l.item.id, l.unitId, l.counted, l.reason, l.tracking]) });

type Editor = { mode: "new" } | { mode: "edit"; id: string };

/** Server error texts: the stocktake's own, then the shared stock document texts (period, warehouse, item and unit codes). */
function useErrorText() {
  const { t } = useI18n();
  return useCallback((e: unknown) => {
    if (e instanceof ApiError) {
      for (const k of [`stk.error.${e.code}`, `stock.error.${e.code}`]) if (t(k) !== k) return t(k);
      if (e.status === 403) return t("error.forbidden");
      return t("error.generic");
    }
    return t("error.network");
  }, [t]);
}
/** A 403 while LOADING the page means no stocktake warehouse is available to this user (permissions are warehouse-scoped; a company without warehouses has none): explain it instead of the generic denial. Nothing is granted by this. */
const loadErrorText = (t: (k: string) => string, e: unknown, generic: (e: unknown) => string) => (e instanceof ApiError && e.status === 403 ? t("stk.error.no_warehouse_access") : generic(e));
function fieldText(t: (k: string) => string, code: string) {
  for (const k of [`stk.field.${code}`, `stock.field.${code}`, `field.${code}`]) if (t(k) !== k) return t(k);
  return t("field.invalid");
}

export function StocktakesPage() {
  const linked = useDocumentRoute();
  const { t, locale } = useI18n();
  const auth = useAuth();
  const errText = useErrorText();
  const errRef = useRef(errText);
  errRef.current = errText;
  const { guard } = useUnsaved();
  const [caps, setCaps] = useState<StocktakeCapabilities | null>(null);
  const [warehouses, setWarehouses] = useState<StockWarehouseRef[] | null>(null);
  const [rows, setRows] = useState<StocktakeSummary[] | null>(null);
  const [total, setTotal] = useState(0);
  const [loadError, setLoadError] = useState<string | null>(null);
  /** A failed reference load (capabilities, warehouses, types...) is kept apart from the list's error: a later successful list load must not hide it, and a late reference success must not hide a list failure. */
  const [refError, setRefError] = useState<string | null>(null);
  const [status, setStatus] = useState("");
  const [warehouse, setWarehouse] = useState("");
  const [from, setFrom] = useState("");
  const [dateReset, setDateReset] = useState(0);
  const [to, setTo] = useState("");
  const [search, setSearch] = useState("");
  const pager = usePagination([status, warehouse, from, to, search], PAGE);
  const { offset, limit } = pager;
  const beginList = useLatestRequest();
  const [editor, setEditor] = useState<Editor | null>(() => linked ? { mode: "edit", id: linked.id } : null);
  const [notice, setNotice] = useState<string | null>(null);

  const loadRefs = useCallback(async () => {
    try {
      const [c, w] = await Promise.all([auth.api.getStocktakeCapabilities(), auth.api.listStocktakeWarehouses()]);
      setCaps(c); setWarehouses(w.warehouses);
      setRefError(null);
    } catch (e) { if (!auth.handleError(e)) setRefError(loadErrorText(t, e, errRef.current)); }
  }, [auth.api, auth.handleError, t]);
  useEffect(() => { void loadRefs(); }, [loadRefs]);

  const loadList = useCallback(async () => {
    const live = beginList();
    try {
      const page = await auth.api.listStocktakes({ status: status ? (Number(status) as StocktakeStatus) : undefined, warehouseId: warehouse || undefined, from: from || undefined, to: to || undefined, search: search.trim() || undefined, offset, limit });
      if (!live()) return;
      setRows(page.stocktakes); setTotal(page.total); setLoadError(null);
    } catch (e) { if (live() && !auth.handleError(e)) setLoadError(loadErrorText(t, e, errRef.current)); }
  }, [auth.api, auth.handleError, beginList, t, status, warehouse, from, to, search, offset, limit]);
  useEffect(() => { void loadList(); }, [loadList]);

  const whById = useMemo(() => new Map((warehouses ?? []).map((w) => [w.id, w])), [warehouses]);
  const shownError = loadError ?? refError;
  const retry = useLoadRetry(() => Promise.all([loadRefs(), loadList()]), !!caps && !!warehouses && !!rows && !shownError);
  useScreenRefresh(() => Promise.all([loadRefs(), loadList()]), !editor);   // R5-3b: the command "Refresh this list" runs this screen's own reload while the list (not an editor) is shown
  const openNew = () => guard(() => { setNotice(null); setEditor({ mode: "new" }); });
  useScreenCreate(openNew, !!(!editor && !shownError && caps?.create.length && warehouses && rows));
  if (shownError) return <ErrorState title={t("stk.title")} message={shownError} {...retry} />;
  if (!caps || !warehouses || !rows) return <Loading />;

  if (editor) {
    return (
      <StocktakeEditor key={editor.mode === "edit" ? editor.id : "new"} editor={editor} caps={caps} warehouses={warehouses}
        onClose={() => guard(() => { if (linked) { navigate(linked.base); return; } setEditor(null); void loadList(); })} onChanged={(m) => { setNotice(m); void loadList(); }} onSwitch={(id) => setEditor({ mode: "edit", id })} />
    );
  }
  const canCreate = caps.create.length > 0;
  return (
    <section aria-labelledby="page-title">
      <PageHeader title={t("stk.title")} description={t("stk.subtitle")}
        actions={canCreate && <button type="button" className="primary" onClick={openNew}>{t("stk.new")}</button>} />
      <Banner kind="info" testId="stk-no-posting">{t("stk.no_posting_note")}</Banner>
      {!canCreate && <Banner kind="info" testId="read-only">{t("form.read_only")}</Banner>}
      {notice && <Banner kind="success" testId="saved">{notice}</Banner>}
      <Card title={t("stk.list")}>
        <ListToolbar pager={pager}
          search={{ testId: "stk-search", label: t("stk.search"), hint: t("stk.search_hint"), value: search, onChange: setSearch }}
          dirty={!!(search || status || warehouse || from || to)}
          onClear={() => { setSearch(""); setStatus(""); setWarehouse(""); setFrom(""); setTo(""); setDateReset((n) => n + 1); }}
          filters={{ children: <div className="field-row">
            <Field id="stk-status" size="M" label={t("stk.status")}>
              {(aria) => <select {...aria} value={status} onChange={(e) => setStatus(e.target.value)}><option value="">{t("inv.filter_all")}</option>{STATUSES.map((x) => <option key={x} value={x}>{t(`stk.status.${x}`)}</option>)}</select>}
            </Field>
            <Field id="stk-warehouse" size="M" label={t("stk.warehouse")}>
              {(aria) => <select {...aria} value={warehouse} onChange={(e) => setWarehouse(e.target.value)}><option value="">{t("inv.filter_all")}</option>{warehouses.map((w) => <option key={w.id} value={w.id}>{whName(w, locale)}</option>)}</select>}
            </Field>
            <Field id="stk-from" size="S" label={t("stk.from")}>{(aria) => <FilterDateInput resetKey={dateReset} pickerLabel={t("u19adopt.pickDate")} {...aria} value={from} onCommit={(v) => setFrom(v)} />}</Field>
            <Field id="stk-to" size="S" label={t("stk.to")}>{(aria) => <FilterDateInput resetKey={dateReset} pickerLabel={t("u19adopt.pickDate")} {...aria} value={to} onCommit={(v) => setTo(v)} />}</Field>
          </div> }} />
        <TableViewport label={t("stk.list")}>
          <table className="data-table">
            <caption className="visually-hidden">{t("stk.list")}</caption>
            <thead><tr><th scope="col">{t("stk.number")}</th><th scope="col">{t("stk.count_date")}</th><th scope="col">{t("stk.warehouse")}</th><th scope="col">{t("stk.reference")}</th><th scope="col">{t("stk.lines_counted")}</th><th scope="col">{t("stk.variance_lines")}</th><th scope="col">{t("stk.status")}</th><th scope="col">{t("inv.actions")}</th></tr></thead>
            <tbody>
              {rows.length === 0 && <tr><td colSpan={8}>{total === 0 && !search && !status && !warehouse && !from && !to ? t("stk.none") : t("stk.none_filtered")}</td></tr>}
              {rows.map((d) => (
                <tr key={d.id} data-testid={`stk-${d.id}`}>
                  <td><bdi dir="ltr">{d.number ?? t("stk.unnumbered")}</bdi></td><td><bdi dir="ltr">{d.countDate}</bdi></td><td><bdi>{whName(whById.get(d.warehouseId), locale)}</bdi></td><td><bdi>{d.reference ?? ""}</bdi></td>
                  <td className="num">{t("stk.counted_of", { counted: String(d.countedLines), total: String(d.lineCount) })}</td><td className="num">{d.varianceLines}</td>
                  <td><span className={`chip ${d.status === 3 ? "chip-ok" : d.status >= 4 ? "chip-off" : ""}`}>{t(`stk.status.${d.status}`)}</span></td>
                  <td><RowAction onClick={() => guard(() => { setNotice(null); setEditor({ mode: "edit", id: d.id }); })}>{t("inv.view")}</RowAction></td>
                </tr>
              ))}
            </tbody>
          </table>
        </TableViewport>
        <Pagination pager={pager} total={total} />
      </Card>
    </section>
  );
}

const lineOf = (l: Stocktake["lines"][number], known: Map<string, StockItemRef>): LineRow => ({
  key: ++rowKey, unitId: l.unitId, counted: l.countedQuantity === null ? "" : expandExponent(String(l.countedQuantity)), reason: l.reason ?? "", book: l.bookQuantity, tracking: (l.tracking ?? []).map((r, i) => countRow(i + 1, r)),
  // the server returns the units of every line (follow-up M2 of the 3.8B-1 review), so a reloaded line can be counted in any unit of its item, not only the saved one
  item: { isLot: l.isLot ?? known.get(l.itemId)?.isLot, isSerial: l.isSerial ?? known.get(l.itemId)?.isSerial, hasExpiry: l.hasExpiry ?? known.get(l.itemId)?.hasExpiry, id: l.itemId, code: l.itemCode, nameAr: l.itemNameAr, nameEn: l.itemNameEn, units: l.units?.length ? l.units : known.get(l.itemId)?.units ?? [{ id: l.unitId, code: l.unitCode, nameAr: null, nameEn: null, decimals: 10, factor: l.factor, isBase: l.factor === 1 }] },
});
const formOf = (d: Stocktake, known: Map<string, StockItemRef>): Form => ({ countDate: d.countDate, reference: d.reference ?? "", notes: d.notes ?? "", lines: d.lines.map((l) => lineOf(l, known)) });
type StkTab = "lines";
/** Field key to tab/control/label for the shared error summary (R4-3). A line's item error is shown on its counted-quantity control. */
const stkRules = (t: (k: string, p?: Record<string, string | number>) => string) => createErrorRules<StkTab>({
  // the record header (warehouse, date, reference, notes) sits above the tabs (R4-7c): its controls belong to no tab, so the summary links focus them with no tab change
  tabOrder: ["lines"], fallbackTab: null, lineTab: "lines",
  fields: {
    warehouseId: { tab: null, id: "stk-wh", label: t("stk.warehouse") }, countDate: { tab: null, id: "stk-date", label: t("stk.count_date") },
    reference: { tab: null, id: "stk-ref", label: t("stk.reference") }, notes: { tab: null, id: "stk-notes", label: t("stk.notes") },
    lines: { tab: "lines", id: null, label: t("stk.tab.lines") }, itemIds: { tab: "lines", id: null, label: t("stk.tab.lines") },
  },
  lineColumns: {
    itemId: { id: (i) => `stk-qty-${i}`, label: t("stk.counted") }, unitId: { id: (i) => `stk-unit-${i}`, label: t("stk.unit") },
    countedQuantity: { id: (i) => `stk-qty-${i}`, label: t("stk.counted") }, reason: { id: (i) => `stk-reason-${i}`, label: t("stk.reason") }, tracking: { id: (i) => `stk-tracking-${i}`, label: t("stock.tracking_editor.title") },
  },
  lineLabel: (n) => t("form.error_summary.line", { n }),
});

function StocktakeEditor({ editor, caps, warehouses, onClose, onChanged, onSwitch }: {
  editor: Editor; caps: StocktakeCapabilities; warehouses: StockWarehouseRef[]; onClose: () => void; onChanged: (m: string) => void; onSwitch: (id: string) => void;
}) {
  const { t, locale } = useI18n();
  const { format } = useDisplayFormat();
  const auth = useAuth();
  const errText = useErrorText();
  const isNew = editor.mode === "new";
  const linked = useDocumentRoute();
  const [refused, setRefused] = useState(false);
  const [doc, setDoc] = useState<Stocktake | null>(null);
  const [loading, setLoading] = useState(!isNew);
  const [warehouseId, setWarehouseId] = useState("");
  const today = useCompanyToday();
  const [form, setForm] = useState<Form>({ countDate: today, reference: "", notes: "", lines: [] });
  const [base, setBase] = useState(() => snap(form));
  // a NEW count's default date follows the company date while untouched (the baseline moves with it); a typed or loaded date is never overwritten
  const [dateTouched, setDateTouched] = useState(false);
  useFollowCompanyToday(today, dateTouched || !isNew || doc !== null, (d) => { setForm((f) => (f.countDate === d ? f : { ...f, countDate: d })); setBase((b) => snapshotWithDate(b, "countDate", d)); });
  const [known] = useState(() => new Map<string, StockItemRef>());
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [error, setError] = useState<string | null>(null);
  const [conflict, setConflict] = useState(false);
  const [busy, setBusy] = useState(false);
  const [tab, setTab] = useState(linked ? "history" : "lines");
  const historyActivity = useHistoryActivity(doc, tab === "history");
  const [noteOpen, setNoteOpen] = useState(false);   // the Notes are a disclosure: closed until they hold text or an error
  const [dialog, setDialog] = useState<null | "submit" | "reject" | "cancel" | "adjust">(null);
  const [reason, setReason] = useState("");
  const [openTracking, setOpenTracking] = useState<number | null>(null);
  const trackingHeading = useRef<HTMLHeadingElement>(null);
  const trackedLine = form.lines.find((l) => l.key === openTracking);
  const trackedKind = trackedLine ? countKind(trackedLine.item) : null;
  // The panel is outside the Lines table scrollport (D8): bring its heading into view without scrolling the table.
  useEffect(() => {
    if (openTracking !== null && trackedKind && tab === "lines") {
      trackingHeading.current?.focus();
      trackingHeading.current?.scrollIntoView?.({ block: "nearest", inline: "nearest" });
    }
  }, [openTracking, trackedKind, tab]);

  const load = useCallback(async () => {
    if (editor.mode !== "edit") return;
    try {
      const d = await auth.api.getStocktake(editor.id);
      const f = formOf(d, known);
      setDoc(d); setWarehouseId(d.warehouseId); setForm(f); setBase(snap(f)); setNoteOpen((o) => o || f.notes !== ""); setErrors({}); setConflict(false); setLoading(false);
    } catch (e) { if (!auth.handleError(e)) { if (linked && isDocumentUnavailable(e)) setRefused(true); else setError(errText(e)); setLoading(false); } }
  }, [auth.api, auth.handleError, linked, editor, errText, known]);
  useEffect(() => { void load(); }, [load]);

  const dirty = snap(form) !== base;
  useReportUnsaved("stocktake-form", dirty, t("stk.form_section"));
  const status = doc?.status ?? 1;
  const on = (ids: string[]) => !!doc && ids.includes(doc.warehouseId);
  const canEdit = isNew ? caps.create.length > 0 : status === 1 && on(caps.update);
  const mine = doc?.submittedBy === auth.user?.id;
  const setLine = (key: number, patch: Partial<LineRow>) => setForm((f) => ({ ...f, lines: f.lines.map((r) => (r.key === key ? { ...r, ...patch } : r)) }));

  function validate(): Record<string, string> {
    const v: Record<string, string> = {};
    if (isNew && !warehouseId) v.warehouseId = t("field.required");
    if (!form.countDate) v.countDate = t("field.required");
    form.lines.forEach((l, i) => { if (!countKind(l.item) && l.counted.trim() && Number.isNaN(parseCount(l.counted))) v[`lines[${i}].countedQuantity`] = fieldText(t, "invalid_quantity"); if (!trackingValid(l)) v[`lines[${i}].tracking`] = t("stock.tracking_editor.invalid_input"); });
    return v;
  }
  const rules = stkRules(t);
  const formRef = useRef<HTMLFormElement>(null);
  const notesError = errors.notes;
  useEffect(() => { if (notesError) setNoteOpen(true); }, [notesError]);   // an error on the Notes opens its disclosure so the summary link can focus it
  const { barRef, keepFocusAboveBar } = useStickyActionBar(!loading);   // Save/Cancel stay reachable on every tab (shared with the commercial and stock editors)
  const [summaryFocus, setSummaryFocus] = useState(0);
  const fixErrors = () => { setError(t("form.fix_errors")); setSummaryFocus((n) => n + 1); };
  const toInput = (): StocktakeInput => ({
    warehouseId, countDate: form.countDate, reference: blankToNull(form.reference), notes: blankToNull(form.notes),
    lines: form.lines.map((l) => { const kind = countKind(l.item); return { itemId: l.item.id, unitId: l.unitId, countedQuantity: kind ? null : l.counted.trim() ? parseCount(l.counted) : null, reason: blankToNull(l.reason), ...(kind && l.tracking.length ? { tracking: countInputs(l.tracking, kind, !!l.item.hasExpiry) } : {}) }; }),
  });

  function showServerError(err: unknown) {
    if (auth.handleError(err)) return;
    if (err instanceof ApiError && err.status === 412) { setConflict(true); return; }
    if (err instanceof ApiError && err.status === 400) {
      const out: Record<string, string> = {};
      for (const f of err.details.fields ?? []) out[f.field] = fieldText(t, f.code);
      setErrors(out); fixErrors();
      const first = firstErrorTab(out, rules);
      if (first) setTab(first);
      return;
    }
    setError(errText(err));
  }

  async function save(e: FormEvent) {
    e.preventDefault();
    if (!canEdit) return;
    const v = validate();
    setErrors(v);
    if (Object.keys(v).length > 0) { fixErrors(); const first = firstErrorTab(v, rules); if (first) setTab(first); return; }
    setBusy(true); setError(null); setConflict(false);
    try {
      if (editor.mode === "new") { const d = await auth.api.createStocktake(toInput()); onChanged(t("stk.created")); setBase(snap(form)); onSwitch(d.id); }
      else { historyActivity.acknowledgeOwnChange(await auth.api.updateStocktake(editor.id, toInput(), doc!.revision)); onChanged(t("stk.saved")); await load(); }
    } catch (err) { showServerError(err); } finally { setBusy(false); }
  }

  async function act(run: () => Promise<Stocktake | StockAdjustment>, message: string) {
    setBusy(true); setError(null); setConflict(false); setDialog(null);
    try { const changed = await run(); if ("revision" in changed) historyActivity.acknowledgeOwnChange(changed); onChanged(message); await load(); setReason(""); }
    catch (err) { showServerError(err); } finally { setBusy(false); }
  }

  if (loading) return <Loading />;
  const invalid = errorTabs(errors, rules);
  const rev = doc?.revision ?? 0;
  const tabs: TabItem[] = [
    ...(doc ? [{
      id: "lines", label: t("stk.tab.lines"), invalid: invalid.has("lines"),
      content: (
        <div>
          {errors.lines && <Banner kind="error">{errors.lines}</Banner>}
          {errors.itemIds && <Banner kind="error">{errors.itemIds}</Banner>}
          {canEdit && <details className="record-note" data-testid="stk-line-tools">
            <summary>{t("inv.actions")}</summary>
            <div className="toolbar">
              <button type="button" data-testid="generate" disabled={busy || dirty} title={dirty ? t("stk.save_first") : t("stk.generate_hint")} onClick={() => void act(() => auth.api.generateStocktakeSheet(doc.id, rev), t("stk.generated"))}>{t("stk.generate")}</button>
              <ItemPicker onPick={(item) => { known.set(item.id, item); if (!form.lines.some((l) => l.item.id === item.id)) setForm((f) => ({ ...f, lines: [...f.lines, { key: ++rowKey, item, unitId: item.units.find((u) => u.isBase)?.id ?? item.units[0]?.id ?? "", counted: "", reason: "", book: null, tracking: [] }] })); }} />
            </div>
          </details>}
          <TableViewport label={t("stk.tab.lines")}>
            <table className="data-table">
              <caption className="visually-hidden">{t("stk.tab.lines")}</caption>
              <thead><tr><th scope="col">#</th><th scope="col">{t("stk.item")}</th><th scope="col">{t("stk.unit")}</th><th scope="col">{t("stk.counted")}</th><th scope="col">{t("stk.counted_base")}</th><th scope="col">{t("stk.book")}</th><th scope="col">{t("stk.variance")}</th><th scope="col">{t("stk.reason")}</th><th scope="col">{t("inv.actions")}</th></tr></thead>
              <tbody>
                {form.lines.map((l, i) => {
                  const saved = !dirty ? doc.lines[i] : undefined;
                  const kind = countKind(l.item);
                  const unit = l.item.units.find((u) => u.id === l.unitId);
                  const c = l.counted.trim();
                  const previewBase = !kind && unit && !Number.isNaN(parseCount(c)) ? multiplyDecimalText(parseCount(c), unit.factor) : null;
                  const countedBase = saved ? saved.countedBaseQuantity : previewBase;
                  const book = saved ? saved.bookQuantity : l.book;
                  const variance = saved ? saved.variance : countedBase !== null && book !== null ? sumDecimalText([countedBase, multiplyDecimalText(book, -1)]) : null;
                  const baseCode = saved?.baseUnitCode ?? l.item.units.find((u) => u.isBase)?.code ?? "";
                  return (
                    <Fragment key={l.key}><tr data-testid={`stk-line-${i}`}>
                      <td>{i + 1}</td>
                      <td><bdi className="nowrap" dir="ltr">{l.item.code}</bdi> — <bdi>{invName(l.item, locale)}</bdi></td>
                      <td className="cell-unit">
                        <Field id={`stk-unit-${i}`} size="S" label={t("stk.unit")} labelHidden error={errors[`lines[${i}].unitId`]}>
                          {(aria) => <select {...aria} value={l.unitId} disabled={!canEdit} onChange={(e) => setLine(l.key, { unitId: e.target.value })}>{l.item.units.map((u) => <option key={u.id} value={u.id}>{u.code}{u.isBase ? "" : ` (×${u.factor})`}</option>)}</select>}
                        </Field>
                      </td>
                      <td>
                        <Field id={`stk-qty-${i}`} size="S" label={t("stk.counted")} labelHidden error={errors[`lines[${i}].countedQuantity`] ?? errors[`lines[${i}].itemId`]}>
                          {(aria) => <input {...aria} value={kind && dirty ? "" : l.counted} inputMode="decimal" dir="ltr" readOnly={!canEdit || !!kind} onChange={(e) => setLine(l.key, { counted: e.target.value })} />}
                        </Field>
                      </td>
                      <td><bdi dir="ltr" data-testid={`stk-base-${i}`}>{countedBase === null || countedBase === undefined ? "—" : `${stockQty(countedBase, format)} ${baseCode}`}</bdi></td>
                      <td>
                        <bdi dir="ltr" data-testid={`stk-book-${i}`}>{book === null ? "—" : `${stockQty(book, format)} ${baseCode}`}</bdi>
                        {saved?.stale && status <= 3 && <> <span className="chip chip-off" title={`${t("stk.current_book")}: ${stockQty(saved.currentBookQuantity, format)}`} data-testid={`stk-stale-${i}`}>{t("stk.stale_chip")}</span></>}
                      </td>
                      <td><bdi dir="ltr" data-testid={`stk-variance-${i}`} className={variance !== null && variance !== undefined && !isZeroAmount(String(variance)) ? "field-error" : undefined}>{variance === null || variance === undefined ? "—" : stockQty(variance, format)}</bdi></td>
                      <td className="cell-m">
                        <Field id={`stk-reason-${i}`} size="M" label={t("stk.reason")} labelHidden error={errors[`lines[${i}].reason`]}>
                          {(aria) => <input {...aria} value={l.reason} readOnly={!canEdit} maxLength={200} onChange={(e) => setLine(l.key, { reason: e.target.value })} />}
                        </Field>
                      </td>
                      <td>{(kind || l.tracking.length > 0) && <button type="button" id={`stk-tracking-${i}`} aria-expanded={openTracking === l.key && !!kind} aria-controls={openTracking === l.key && kind ? "stk-tracking-panel" : undefined} onClick={() => setOpenTracking(k => k === l.key ? null : l.key)}>{t("stock.tracking_editor.title")} ({l.tracking.length})</button>}{errors[`lines[${i}].tracking`] && <p role="alert">{errors[`lines[${i}].tracking`]}</p>}{canEdit && <button type="button" onClick={() => setForm((f) => ({ ...f, lines: f.lines.filter((r) => r.key !== l.key) }))}>{t("stk.remove")}</button>}</td>
                    </tr></Fragment>
                  );
                })}
              </tbody>
            </table>
          </TableViewport>
          {trackedLine && trackedKind && <section id="stk-tracking-panel" className="tracking-panel" aria-labelledby="stk-tracking-heading" data-testid="stk-tracking-panel">
            <h2 id="stk-tracking-heading" ref={trackingHeading} tabIndex={-1}>{t("form.error_summary.line", { n: form.lines.indexOf(trackedLine) + 1 })} — <bdi dir="ltr">{trackedLine.item.code}</bdi> — <bdi>{invName(trackedLine.item, locale)}</bdi></h2>
            <StocktakeTrackingEditor key={trackedLine.key} kind={trackedKind} hasExpiry={!!trackedLine.item.hasExpiry} rows={trackedLine.tracking} readOnly={!canEdit} onChange={tracking => setLine(trackedLine.key, { tracking })} />
          </section>}
          <p className="hint">{t("stk.lines_hint")}</p>
        </div>
      ),
    } as TabItem, {
      id: "history", label: t("stk.tab.history"), activityLabel: historyActivity.label,
      content: (
        <>
          <DocumentActivity source="stocktake" id={doc.id} revision={doc.revision} active={tab === "history"} />
          <TableViewport label={t("stk.tab.history")}>
            <table className="data-table" data-testid="stk-history">
              <caption className="visually-hidden">{t("stk.tab.history")}</caption>
              <thead><tr><th scope="col">{t("stk.event")}</th><th scope="col">{t("stk.status")}</th><th scope="col">{t("stk.event_at")}</th><th scope="col">{t("stk.event_note")}</th></tr></thead>
              <tbody>{doc.events.map((e) => <tr key={e.id}><td>{t(`stk.event.${e.kind}`)}</td><td>{t(`stk.status.${e.toStatus}`)}</td><td><bdi dir="ltr">{e.atUtc.slice(0, 19).replace("T", " ")}</bdi></td><td><bdi>{e.note ?? ""}</bdi></td></tr>)}</tbody>
            </table>
          </TableViewport>
        </>
      ),
    } as TabItem] : []),
    // Phase 3.8B-2: the one adjustment of the approved stocktake (generated with the action outside the tabs; posted and reversed here)
    ...(doc?.adjustmentId ? [{
      id: "adjustment", label: t("stk.tab.adjustment"),
      content: <StockAdjustmentPanel id={doc.adjustmentId} canPost={on(caps.post ?? [])} canReverse={on(caps.reverse ?? [])} onChanged={onChanged} />,
    } as TabItem] : []),
  ];
  const activeTab = tabs.some((x) => x.id === tab) ? tab : "lines";
  const whLabel = whName(warehouses.find((w) => w.id === warehouseId), locale);
  const headerSummary = [whLabel, form.countDate, form.reference].filter((x) => !!x).join(" · ");
  const header = (
    <RecordHead label={t("stk.header_label")} summary={headerSummary} forceOpen={Object.keys(errors).length > 0} testId="stk-header">
      <div className="field-row">
        <Field id="stk-wh" size="M" label={t("stk.warehouse")} error={errors.warehouseId} required={isNew} hint={isNew ? t("stk.warehouse_hint") : undefined} help={isNew ? undefined : t("stk.warehouse_hint")}>
          {(aria) => isNew
            ? <select {...aria} value={warehouseId} onChange={(e) => setWarehouseId(e.target.value)}><option value="">{t("form.select")}</option>{warehouses.filter((w) => w.isActive && caps.create.includes(w.id)).map((w) => <option key={w.id} value={w.id}>{whName(w, locale)}</option>)}</select>
            : <input {...aria} readOnly value={whName(warehouses.find((w) => w.id === warehouseId), locale)} />}
        </Field>
        <Field id="stk-date" size="S" label={t("stk.count_date")} error={errors.countDate} required help={t("stk.count_date_hint")}>{(aria) => <DateInput pickerLabel={t("u19adopt.pickDate")} {...aria} value={form.countDate} readOnly={!canEdit} onChange={(v) => { setDateTouched(true); setForm((f) => ({ ...f, countDate: v })); }} />}</Field>
        <Field id="stk-ref" size="S" label={t("stk.reference")} error={errors.reference}>{(aria) => <input {...aria} value={form.reference} readOnly={!canEdit} maxLength={100} onChange={(e) => setForm((f) => ({ ...f, reference: e.target.value }))} autoComplete="off" />}</Field>
        {doc && <Field id="stk-snap" size="L" label={t("stk.snapshot_at")}>{(aria) => <input {...aria} readOnly dir="ltr" value={doc.snapshotAtUtc.slice(0, 19).replace("T", " ")} />}</Field>}
        {doc && (doc.decisionNote || doc.cancelReason) && <Field id="stk-decision" size="L" label={doc.cancelReason ? t("stk.cancel_reason") : t("stk.decision_note")}>{(aria) => <input {...aria} readOnly value={doc.cancelReason ?? doc.decisionNote ?? ""} />}</Field>}
      </div>
      <RecordNote label={t("stk.notes")} open={noteOpen} onOpenChange={setNoteOpen}>
        <Field id="stk-notes" size="Fluid" label={t("stk.notes")} labelHidden error={errors.notes}>{(aria) => <textarea {...aria} value={form.notes} readOnly={!canEdit} rows={2} maxLength={1000} onChange={(e) => setForm((f) => ({ ...f, notes: e.target.value }))} />}</Field>
      </RecordNote>
    </RecordHead>
  );

  if (linked && refused) return <LinkedDocumentUnavailable base={linked.base} />;
  return (
    <section aria-labelledby="page-title" data-testid="stk-editor">
      <PageHeader title={doc ? (doc.number ?? t("stk.unnumbered")) : t("stk.new")} description={doc ? `${whName(warehouses.find((w) => w.id === doc.warehouseId), locale)} — ${doc.countDate}` : t("stk.new_subtitle")}
        actions={doc && <span className={`chip ${status === 3 ? "chip-ok" : status >= 4 ? "chip-off" : ""}`} data-testid="stk-status">{t(`stk.status.${status}`)}</span>} />
      {!doc && <Banner kind="info" testId="stk-no-posting">{t("stk.no_posting_note")}</Banner>}
      {doc?.stale && status <= 3 && <Banner kind="warning" testId="stk-stale">{t("stk.stale")}</Banner>}
      {conflict && <Banner kind="error" testId="form-conflict">{t("stk.error.revision_conflict")} <button type="button" onClick={() => void load()}>{t("form.reload_latest")}</button></Banner>}
      {error && <Banner kind="error" testId="form-error">{error}</Banner>}
      <form onSubmit={save} noValidate ref={formRef} onFocus={keepFocusAboveBar}>
        <ErrorSummary errors={errors} rules={rules} availableTabs={new Set(tabs.filter((x) => !x.disabled).map((x) => x.id))} reveal={setTab} rootRef={formRef} focusToken={summaryFocus} />
        {header}
        {tabs.length > 0 && <Tabs label={t("stk.tabs_label")} tabs={tabs} value={activeTab} onChange={setTab} testId="stk-tabs" initialFocus={linked ? "history" : undefined} />}   {/* a NEW stocktake: the header only, no placeholder tab, until a saved count exists */}
        {doc && <Banner kind="info" testId="stk-no-posting">{t("stk.no_posting_note")}</Banner>}
        <div className="actions jrn-actions" data-testid="stk-actions" ref={barRef}>
          <button type="button" onClick={onClose}>{t("inv.cancel")}</button>
          {canEdit && <button type="submit" className="primary" disabled={busy}>{busy ? t("loading") : isNew ? t("stk.create") : t("inv.save")}</button>}
          {doc && status === 1 && on(caps.submit) && <button type="button" disabled={busy || dirty || form.lines.some(l => !trackingReady(l))} title={dirty ? t("stk.save_first") : undefined} onClick={() => setDialog("submit")}>{t("stk.submit")}</button>}
          {doc && status === 2 && on(caps.update) && <button type="button" disabled={busy} onClick={() => void act(() => auth.api.withdrawStocktake(doc.id, rev), t("stk.withdrawn"))}>{t("stk.withdraw")}</button>}
          {doc && status === 2 && on(caps.approve) && <button type="button" className="primary" data-testid="stk-approve" disabled={busy || mine} title={mine ? t("stk.self_approval") : undefined} onClick={() => void act(() => auth.api.approveStocktake(doc.id, rev), t("stk.approved"))}>{t("stk.approve")}</button>}
          {doc && status === 2 && on(caps.approve) && <button type="button" disabled={busy || mine} onClick={() => { setReason(""); setDialog("reject"); }}>{t("stk.reject")}</button>}
          {doc && status === 3 && !doc.adjustmentId && on(caps.adjust ?? []) && <button type="button" className="primary" data-testid="stk-adjust" disabled={busy} title={t("stk.adjust_message")} onClick={() => setDialog("adjust")}>{t("stk.adjust")}</button>}
          {doc && status <= 3 && !doc.adjustmentId && on(caps.cancel) && <button type="button" className="danger" disabled={busy} onClick={() => { setReason(""); setDialog("cancel"); }}>{t("stk.cancel")}</button>}
        </div>
        {doc && status === 2 && mine && on(caps.approve) && <p className="hint" data-testid="stk-self-approval">{t("stk.self_approval")}</p>}
        {doc?.adjustmentId && on(caps.cancel) && <p className="hint" data-testid="stk-cancel-blocked">{t("stk.adj.cancel_blocked")}</p>}
      </form>
      {dialog === "adjust" && doc && <ConfirmDialog title={t("stk.adjust")} message={t("stk.adjust_message")} confirmLabel={t("form.confirm")} onCancel={() => setDialog(null)} onConfirm={() => void act(() => auth.api.generateStockAdjustment(doc.id, rev), t("stk.adjusted")).then(() => setTab("adjustment"))} />}
      {dialog === "submit" && doc && <ConfirmDialog title={t("stk.submit")} message={t("stk.submit_message")} confirmLabel={t("form.confirm")} onCancel={() => setDialog(null)} onConfirm={() => void act(() => auth.api.submitStocktake(doc.id, rev), t("stk.submitted"))} />}
      {(dialog === "reject" || dialog === "cancel") && doc && (
        <ConfirmDialog title={dialog === "reject" ? t("stk.reject") : t("stk.cancel")} message={dialog === "reject" ? t("stk.reject_message") : t("stk.cancel_message")} confirmLabel={t("form.confirm")}
          onCancel={() => setDialog(null)} onConfirm={() => { if (!reason.trim()) { setError(t(dialog === "reject" ? "stk.note_required" : "stk.reason_required")); setDialog(null); return; } void act(() => (dialog === "reject" ? auth.api.rejectStocktake(doc.id, reason.trim(), rev) : auth.api.cancelStocktake(doc.id, reason.trim(), rev)), dialog === "reject" ? t("stk.rejected") : t("stk.cancelled")); }}>
          <Field id="stk-dialog-reason" size="Fluid" label={dialog === "reject" ? t("stk.decision_note") : t("stk.cancel_reason")} required>{(aria) => <textarea {...aria} value={reason} rows={3} maxLength={500} onChange={(e) => setReason(e.target.value)} />}</Field>
        </ConfirmDialog>
      )}
    </section>
  );
}

/** Searches the countable items on the server (code, name or exact barcode); the picked item carries its exact unit factors. */
function ItemPicker({ onPick }: { onPick: (i: StockItemRef) => void }) {
  const { t, locale } = useI18n();
  const auth = useAuth();
  const [term, setTerm] = useState("");
  const [results, setResults] = useState<StockItemRef[]>([]);
  useEffect(() => {
    if (!term.trim()) { setResults([]); return; }
    const h = setTimeout(() => { void auth.api.searchStocktakeItems(term.trim()).then((r) => setResults(r.items)).catch(() => setResults([])); }, 250);
    return () => clearTimeout(h);
  }, [term, auth.api]);
  return (
    <div>
      <Field id="stk-find" size="L" label={t("stk.find_item")}>{(aria) => <input {...aria} type="search" value={term} dir="auto" autoComplete="off" onChange={(e) => setTerm(e.target.value)} />}</Field>
      {results.length > 0 && (
        <select aria-label={t("stk.pick_item")} value="" onChange={(e) => { const it = results.find((r) => r.id === e.target.value); if (it) { onPick(it); setTerm(""); setResults([]); } }}>
          <option value="">{t("form.select")}</option>
          {results.map((r) => <option key={r.id} value={r.id}>{r.code} — {invName(r, locale)}</option>)}
        </select>
      )}
    </div>
  );
}
