import { navigate } from "../router";
import { useDocumentRoute } from "../notifications/DocumentRoute";
import { DocumentActivity, useHistoryActivity, isDocumentUnavailable, LinkedDocumentUnavailable } from "../notifications/DocumentActivity";
import {
  ApiError, type StockDocType, type StockDocument, type StockPosting, type StockDocumentCapabilities, type StockDocumentInput, type StockDocumentSummary, type StockItemRef, type StockWarehouseRef,
} from "@hasm/api-client";
import { useScreenCreate, useScreenRefresh } from "../screenRefresh";
import { multiplyDecimalText, sumDecimalText } from "../format";
import { parsePositiveDecimal } from "../numberInput";
import { TableViewport, ColumnChooser, DataTable, ListToolbar, Pagination, Tabs, useColumnVisibility, useI18n, usePagination, useLatestRequest, type ColumnDef, type TabItem, DateInput } from "@hasm/ui";
import { FilterDateInput } from "../FilterDateInput";
import { Fragment, useCallback, useEffect, useMemo, useRef, useState, type FormEvent, type ReactNode } from "react";
import { useAuth } from "../auth";
import { ErrorSummary } from "../ErrorSummary";
import { createErrorRules, firstErrorTab, tabsWithErrors as errorTabs } from "../formErrors";
import { useDisplayFormat } from "../useDisplayFormat";
import { snapshotWithDate, useCompanyToday, useFollowCompanyToday } from "../useCompanyToday";
import { isolatedRange } from "../reportComponents";
import { Banner, Card, ConfirmDialog, ErrorState, errorText, Field, Loading, PageHeader, RecordHead, RecordNote, RowAction, requireTotal, useLoadRetry } from "../components";
import { useReportUnsaved, useUnsaved } from "../unsaved";
import { useStickyActionBar } from "../useStickyActionBar";
import { blankToNull, invName, stockCost, stockQty } from "./inventoryCommon";
import { NegativeExceptionPanel } from "./NegativeExceptionPanel";
import { StockTrackingEditor, trackingEditorRow, trackingEditorInputs, type TrackingEditorRow, type TrackingEditorKind } from "./StockTrackingEditor";

/**
 * Stock movement documents (Phase 3.5): receipt, issue and warehouse-to-warehouse transfer, from draft to approval. ONE implementation for Web and Windows Desktop. The screen only drives the server: every rule
 * (warehouse-scoped permissions, separation of duties, validation against the real items, units and warehouses, exact unit conversion, numbering, fiscal period, life cycle, audit) is enforced by the server and
 * PostgreSQL. These documents change NO stock quantity: nothing is posted, no balance exists and no accounting entry is created; a later slice posts approved documents. The editor uses the shared Tabs standard
 * (General, Lines, History); the document identity and the workflow actions stay visible on every tab and switching tabs never saves or resets input.
 */
const TYPES: StockDocType[] = [1, 2, 3];
/** The user's LOCAL calendar date (not the UTC date: near midnight the UTC date is another day and could pick the wrong fiscal period). */
// A7-M1 (D-278): date defaults are the company business date (useCompanyToday), never the browser's or UTC's day.

interface LineRow { key: number; item: StockItemRef | null; unitId: string; quantity: string; notes: string; tracking: TrackingEditorRow[] }
const trackingKind = (item: StockItemRef | null): TrackingEditorKind | null => item?.isSerial ? "serial" : item?.isLot ? "lot" : item?.hasExpiry ? "expiry" : null;
const lineTracking = (line: LineRow, receipt: boolean) => { const kind = trackingKind(line.item); return kind ? trackingEditorInputs(line.tracking, kind, receipt, !!line.item?.hasExpiry) : null; };
interface Form { docType: StockDocType; source: string; target: string; date: string; reference: string; notes: string; lines: LineRow[] }
let rowKey = 0;
const snapshot = (f: Form) => JSON.stringify({ ...f, lines: f.lines.map((l) => [l.item?.id ?? "", l.unitId, l.quantity, l.notes, l.tracking]) });

type Editor = { mode: "new"; docType: StockDocType } | { mode: "edit"; id: string };

export const whName = (w: Pick<StockWarehouseRef, "code" | "nameAr" | "nameEn"> | undefined, locale: string) => (w ? `${w.code} — ${invName(w, locale)}` : "—");

/** Presentation-only column model (W1-S4, D-295): number, type, date, status and the actions are required (what the document is, when, and its state); warehouse, reference and line count are optional. */
const DOC_COLUMNS: ColumnDef[] = [{ key: "number", required: true }, { key: "type", required: true }, { key: "date", required: true }, { key: "warehouse" }, { key: "reference" }, { key: "lines" }, { key: "status", required: true }];
const DOC_COLUMN_LABEL: Record<string, string> = { number: "stock.number", type: "stock.type", date: "stock.date", warehouse: "stock.warehouse", reference: "stock.reference", lines: "stock.lines_count", status: "stock.status" };

export function StockDocumentsPage() {
  const linked = useDocumentRoute();
  const { t, locale } = useI18n();
  const tRef = useRef(t);
  tRef.current = t;
  const auth = useAuth();
  const { guard } = useUnsaved();
  const [caps, setCaps] = useState<StockDocumentCapabilities | null>(null);
  const [warehouses, setWarehouses] = useState<StockWarehouseRef[] | null>(null);
  const [docs, setDocs] = useState<StockDocumentSummary[] | null>(null);
  const [total, setTotal] = useState(0);
  const [loadError, setLoadError] = useState<string | null>(null);
  /** A failed reference load (capabilities, warehouses, types...) is kept apart from the list's error: a later successful list load must not hide it, and a late reference success must not hide a list failure. */
  const [refError, setRefError] = useState<string | null>(null);
  const [type, setType] = useState("");
  const [status, setStatus] = useState("");
  const [warehouse, setWarehouse] = useState("");
  const [from, setFrom] = useState("");
  const [dateReset, setDateReset] = useState(0);
  const [to, setTo] = useState("");
  const [search, setSearch] = useState("");
  const cols = useColumnVisibility("stock.documents", DOC_COLUMNS);
  const pager = usePagination([search, type, status, warehouse, from, to]);
  const begin = useLatestRequest();
  const [editor, setEditor] = useState<Editor | null>(() => linked ? { mode: "edit", id: linked.id } : null);
  const [notice, setNotice] = useState<string | null>(null);

  const loadRefs = useCallback(async () => {
    try {
      const [c, w] = await Promise.all([auth.api.getStockDocumentCapabilities(), auth.api.listStockWarehouses()]);
      setCaps(c); setWarehouses(w.warehouses);
      setRefError(null);
    } catch (e) { if (!auth.handleError(e)) setRefError(errorText(tRef.current, e, "stock.error.")); }
  }, [auth.api, auth.handleError]);
  useEffect(() => { void loadRefs(); }, [loadRefs]);

  const loadDocs = useCallback(async () => {
    const live = begin();
    try {
      const page = await auth.api.listStockDocuments({
        type: type ? (Number(type) as StockDocType) : undefined, status: status ? (Number(status) as 1) : undefined, warehouseId: warehouse || undefined, from: from || undefined, to: to || undefined,
        search: search.trim() || undefined, offset: pager.offset, limit: pager.limit,
      });
      if (!live()) return;
      const count = requireTotal(page.total); // fail closed: no exact server total, no "x of y" and no paging
      setDocs(page.documents); setTotal(count); setLoadError(null);
    } catch (e) { if (!live()) return; if (!auth.handleError(e)) setLoadError(errorText(tRef.current, e, "stock.error.")); }
  }, [auth.api, auth.handleError, begin, type, status, warehouse, from, to, search, pager.offset, pager.limit]);
  useEffect(() => { void loadDocs(); }, [loadDocs]); // the search is debounced by the shared ListToolbar

  const whById = useMemo(() => new Map((warehouses ?? []).map((w) => [w.id, w])), [warehouses]);
  const shownError = loadError ?? refError;
  const retry = useLoadRetry(() => Promise.all([loadRefs(), loadDocs()]), !!caps && !!warehouses && !!docs && !shownError);
  useScreenRefresh(() => Promise.all([loadRefs(), loadDocs()]), !editor);   // R5-3b: the command "Refresh this list" runs this screen's own reload while the list (not an editor) is shown
  const openNew = (docType: StockDocType) => guard(() => { setNotice(null); setEditor({ mode: "new", docType }); });
  useScreenCreate(() => openNew(1), !!(!editor && !shownError && caps?.create.length && warehouses && docs));
  if (shownError) return <ErrorState title={t("stock.title")} message={shownError} {...retry} />;
  if (!caps || !warehouses || !docs) return <Loading />;

  if (editor) {
    return (
      <DocumentEditor key={editor.mode === "edit" ? editor.id : `new-${editor.docType}`} editor={editor} caps={caps} warehouses={warehouses}
        onClose={() => guard(() => { if (linked) { navigate(linked.base); return; } setEditor(null); void loadDocs(); })} onChanged={(m) => { setNotice(m); void loadDocs(); }} onSwitch={(id) => setEditor({ mode: "edit", id })} />
    );
  }
  const canCreate = caps.create.length > 0;
  const where = (d: StockDocumentSummary) => d.docType === 3 ? `${whName(whById.get(d.sourceWarehouseId!), locale)} ← ${whName(whById.get(d.targetWarehouseId!), locale)}` : whName(whById.get((d.sourceWarehouseId ?? d.targetWarehouseId)!), locale);

  const summaryParts: ReactNode[] = [search.trim(), type ? t(`stock.type.${type}`) : "", status ? t(`stock.status.${status}`) : "", warehouse ? whName(warehouses.find((w) => w.id === warehouse), locale) : "", from || to ? isolatedRange(`${from || "…"} .. ${to || "…"}`) : ""].filter(Boolean);
  const filterSummary: ReactNode = summaryParts.length ? summaryParts.map((x, i) => <Fragment key={i}>{i > 0 && " · "}{x}</Fragment>) : t("inv.filter_all");
  return (
    <section aria-labelledby="page-title">
      <PageHeader title={t("stock.title")} description={t("stock.subtitle")}
        actions={canCreate && <>{TYPES.map((x) => <button key={x} type="button" className={x === 1 ? "primary" : undefined} disabled={x === 3 && caps.create.length < 2} onClick={() => openNew(x)}>{t(`stock.new.${x}`)}</button>)}</>} />
      <Banner kind="info" testId="no-posting-note">{t("stock.no_posting_note")}</Banner>
      {!canCreate && <Banner kind="info" testId="read-only">{t("form.read_only")}</Banner>}
      {notice && <Banner kind="success" testId="saved">{notice}</Banner>}
      <Card title={t("stock.list")}>
        <ListToolbar pager={pager} testId="stockdocs-toolbar" search={{ testId: "sd-search", label: t("stock.search"), hint: t("stock.search_hint"), value: search, onChange: setSearch }}
          dirty={!!(search || type || status || warehouse || from || to)} onClear={() => { setSearch(""); setType(""); setStatus(""); setWarehouse(""); setFrom(""); setTo(""); setDateReset((n) => n + 1); }}
          tools={<ColumnChooser visibility={cols} labelOf={(k) => t(DOC_COLUMN_LABEL[k] ?? k)} testId="stockdocs-columns" />}
          filters={{ persistId: "stock.documents", summary: filterSummary, children: <>
          <Field id="sd-type" size="M" label={t("stock.type")}>
            {(aria) => <select {...aria} value={type} onChange={(e) => { setType(e.target.value); }}><option value="">{t("inv.filter_all")}</option>{TYPES.map((x) => <option key={x} value={x}>{t(`stock.type.${x}`)}</option>)}</select>}
          </Field>
          <Field id="sd-status" size="M" label={t("stock.status")}>
            {(aria) => <select {...aria} value={status} onChange={(e) => { setStatus(e.target.value); }}><option value="">{t("inv.filter_all")}</option>{[1, 2, 3, 4, 5].map((x) => <option key={x} value={x}>{t(`stock.status.${x}`)}</option>)}</select>}
          </Field>
          <Field id="sd-warehouse" size="L" label={t("stock.warehouse")}>
            {(aria) => <select {...aria} value={warehouse} onChange={(e) => { setWarehouse(e.target.value); }}><option value="">{t("inv.filter_all")}</option>{warehouses.map((w) => <option key={w.id} value={w.id}>{whName(w, locale)}</option>)}</select>}
          </Field>
          <Field id="sd-from" size="S" label={t("stock.from")}>{(aria) => <FilterDateInput resetKey={dateReset} pickerLabel={t("u19adopt.pickDate")} {...aria} value={from} onCommit={(v) => { setFrom(v); }} />}</Field>
          <Field id="sd-to" size="S" label={t("stock.to")}>{(aria) => <FilterDateInput resetKey={dateReset} pickerLabel={t("u19adopt.pickDate")} {...aria} value={to} onCommit={(v) => { setTo(v); }} />}</Field>
        </> }} />
        <DataTable label={t("stock.list")} testId="stockdocs-table" density="compact" isEmpty={docs.length === 0} empty={total === 0 && !search && !type && !status && !warehouse && !from && !to ? t("stock.none") : t("stock.none_filtered")} columns={[
          { key: "number", header: t("stock.number") }, { key: "type", header: t("stock.type") }, { key: "date", header: t("stock.date") },
          ...(cols.isVisible("warehouse") ? [{ key: "warehouse", header: t("stock.warehouse"), className: "sd-warehouse" }] : []), ...(cols.isVisible("reference") ? [{ key: "reference", header: t("stock.reference") }] : []),
          ...(cols.isVisible("lines") ? [{ key: "lines", header: t("stock.lines_count"), numeric: true }] : []), { key: "status", header: t("stock.status"), className: "sd-pin-status" }, { key: "actions", header: <span className="visually-hidden">{t("inv.actions")}</span>, className: "sd-pin-actions" },
        ]}>
          {docs.map((d) => (
            <tr key={d.id} data-testid={`doc-${d.id}`}>
              <td className="nowrap"><bdi dir="ltr">{d.number ?? t("stock.unnumbered")}</bdi></td><td className="nowrap">{t(`stock.type.${d.docType}`)}</td><td className="nowrap"><bdi dir="ltr">{d.documentDate}</bdi></td>{cols.isVisible("warehouse") && <td className="sd-warehouse"><bdi>{where(d)}</bdi></td>}
              {cols.isVisible("reference") && <td className="nowrap"><bdi>{d.reference ?? ""}</bdi></td>}{cols.isVisible("lines") && <td className="num">{d.lineCount}</td>}
              <td className="sd-pin-status"><span className={`chip ${d.status === 3 ? "chip-ok" : d.status >= 4 ? "chip-off" : ""}`}>{t(`stock.status.${d.status}`)}</span></td>
              <td className="sd-pin-actions"><RowAction onClick={() => guard(() => { setNotice(null); setEditor({ mode: "edit", id: d.id }); })}>{t("inv.view")}</RowAction></td>
            </tr>
          ))}
        </DataTable>
        <Pagination pager={pager} total={total} />
      </Card>
    </section>
  );
}

const emptyForm = (docType: StockDocType, today: string): Form => ({ docType, source: "", target: "", date: today, reference: "", notes: "", lines: [{ key: ++rowKey, item: null, unitId: "", quantity: "", notes: "", tracking: [] }] });
const fromDoc = (d: StockDocument, items: Map<string, StockItemRef>): Form => ({
  docType: d.docType, source: d.sourceWarehouseId ?? "", target: d.targetWarehouseId ?? "", date: d.documentDate, reference: d.reference ?? "", notes: d.notes ?? "",
  lines: d.lines.map((l) => ({ key: ++rowKey, item: { ...(items.get(l.itemId) ?? { id: l.itemId, code: l.itemCode, nameAr: l.itemNameAr, nameEn: l.itemNameEn, units: [{ id: l.unitId, code: l.unitCode, nameAr: null, nameEn: null, decimals: 10, factor: l.factor, isBase: l.factor === 1 }] }), isLot: l.isLot ?? items.get(l.itemId)?.isLot, isSerial: l.isSerial ?? items.get(l.itemId)?.isSerial, hasExpiry: l.hasExpiry ?? items.get(l.itemId)?.hasExpiry }, unitId: l.unitId, quantity: String(l.quantity), notes: l.notes ?? "", tracking: (l.tracking ?? []).map((r, i) => trackingEditorRow(i + 1, r)) })),
});
type SdTab = "lines" | "posting";
/** Field key to tab/control/label for the shared error summary (R4-3); the control ids are the ones of the Field components below. */
const sdRules = (t: (k: string, p?: Record<string, string | number>) => string) => createErrorRules<SdTab>({
  // The document header (type, warehouses, date, reference, notes) sits above the tabs (R4-7b): its controls belong to no tab, so the summary links focus them with no tab change.
  tabOrder: ["lines"], fallbackTab: null, lineTab: "lines",
  fields: {
    sourceWarehouseId: { tab: null, id: "sd-source", label: t("stock.source") }, targetWarehouseId: { tab: null, id: "sd-target", label: t("stock.target") },
    documentDate: { tab: null, id: "sd-date", label: t("stock.date") }, reference: { tab: null, id: "sd-reference", label: t("stock.reference") },
    notes: { tab: null, id: "sd-notes", label: t("stock.notes") }, lines: { tab: "lines", id: null, label: t("stock.tab.lines") },
  },
  lineColumns: {
    itemId: { id: (i) => `sd-item-${i}`, label: t("stock.item") }, unitId: { id: (i) => `sd-unit-${i}`, label: t("stock.unit") }, quantity: { id: (i) => `sd-qty-${i}`, label: t("stock.quantity") }, tracking: { id: (i) => `sd-tracking-${i}`, label: t("stock.tracking_editor.title") },
  },
  lineLabel: (n) => t("form.error_summary.line", { n }),
});
/** The Posting tab holds the receipt amounts and the post/reverse refusals: while its errors are shown, keys resolve here (`lines` = a missing amount: the first one is focused; `lines[i].amount` by line position). */
const sdPostingRules = (t: (k: string, p?: Record<string, string | number>) => string, amountId: (index: number) => string, firstMissingAmountId: string | null) => createErrorRules<SdTab>({
  tabOrder: ["posting"], fallbackTab: "posting", lineTab: "posting",
  fields: { lines: { tab: "posting", id: firstMissingAmountId, label: t("stock.posting.amount") }, effectiveDate: { tab: "posting", id: null, label: t("stock.posting.effective") } },
  lineColumns: { amount: { id: amountId, label: t("stock.posting.amount") } },
  lineLabel: (n) => t("form.error_summary.line", { n }),
});

function DocumentEditor({ editor, caps, warehouses, onClose, onChanged, onSwitch }: {
  editor: Editor; caps: StockDocumentCapabilities; warehouses: StockWarehouseRef[]; onClose: () => void; onChanged: (m: string) => void; onSwitch: (id: string) => void;
}) {
  const { t, locale } = useI18n();
  const { format } = useDisplayFormat();
  const auth = useAuth();
  const isNew = editor.mode === "new";
  const linked = useDocumentRoute();
  const [refused, setRefused] = useState(false);
  const [doc, setDoc] = useState<StockDocument | null>(null);
  const [loading, setLoading] = useState(!isNew);
  const today = useCompanyToday();
  const [form, setForm] = useState<Form>(() => emptyForm(editor.mode === "new" ? editor.docType : 1, today));
  const [base, setBase] = useState(() => snapshot(form));
  // a NEW document's default date follows the company date while untouched (the baseline moves with it); a typed or loaded date is never overwritten
  const [dateTouched, setDateTouched] = useState(false);
  useFollowCompanyToday(today, dateTouched || !isNew || doc !== null, (d) => { setForm((f) => (f.date === d ? f : { ...f, date: d })); setBase((b) => snapshotWithDate(b, "date", d)); });
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [error, setError] = useState<string | null>(null);
  const [conflict, setConflict] = useState(false);
  const [busy, setBusy] = useState(false);
  const [tab, setTab] = useState(linked ? "history" : "lines");
  const historyActivity = useHistoryActivity(doc, tab === "history");
  const [noteOpen, setNoteOpen] = useState(false);   // the Notes are a disclosure: closed until they hold text or an error
  const [dialog, setDialog] = useState<null | "reject" | "cancel" | "post" | "reverse">(null);
  const [posting, setPosting] = useState<StockPosting | null>(null);
  const [amounts, setAmounts] = useState<Record<number, string>>({});
  const [reverseDate, setReverseDate] = useState(today);
  const [reason, setReason] = useState("");
  const [confirmSubmit, setConfirmSubmit] = useState(false);
  const [openTracking, setOpenTracking] = useState<number | null>(null);
  const trackingHeading = useRef<HTMLHeadingElement>(null);
  const selectedTrackingLine = form.lines.find((l) => l.key === openTracking);
  const selectedTrackingKind = trackingKind(selectedTrackingLine?.item ?? null);
  // The tracking editor is outside the Lines table scrollport (D8). Bring its
  // labelled heading into view when switching lines, without scrolling the table.
  useEffect(() => {
    if (openTracking !== null && selectedTrackingKind && tab === "lines") {
      trackingHeading.current?.focus();
      trackingHeading.current?.scrollIntoView?.({ block: "nearest", inline: "nearest" });
    }
  }, [openTracking, selectedTrackingKind, tab]);

  const load = useCallback(async () => {
    if (editor.mode !== "edit") return;
    try {
      const d = await auth.api.getStockDocument(editor.id);
      const refs = new Map<string, StockItemRef>();
      for (const code of new Set(d.lines.map((l) => l.itemCode))) for (const it of (await auth.api.searchStockItems(code).catch(() => ({ items: [] as StockItemRef[] }))).items) refs.set(it.id, it);
      const f = fromDoc(d, refs);
      let p: StockPosting | null = null;
      if (d.status === 3) { try { p = await auth.api.getStockPosting(d.id); } catch (err) { if (auth.handleError(err)) return; p = null; } }
      setPosting(p);
      setDoc(d); setForm(f); setBase(snapshot(f)); setNoteOpen((o) => o || f.notes !== ""); setErrors({}); setConflict(false); setLoading(false);
    } catch (e) { if (!auth.handleError(e)) { if (linked && isDocumentUnavailable(e)) setRefused(true); else setError(errorText(t, e, "stock.error.")); setLoading(false); } }
  }, [auth.api, auth.handleError, linked, editor, t]);
  useEffect(() => { void load(); }, [load]);

  const dirty = snapshot(form) !== base;
  useReportUnsaved("stock-document-form", dirty, t("stock.form_section"));
  const status = doc?.status ?? 1;
  const docInvolved = doc ? [doc.sourceWarehouseId, doc.targetWarehouseId].filter((x): x is string => !!x) : [];
  const allDoc = (ids: string[]) => docInvolved.length > 0 && docInvolved.every((w) => ids.includes(w));
  const canEdit = isNew ? caps.create.length > 0 : status === 1 && allDoc(caps.update);
  const mine = doc?.submittedBy === auth.user?.id;
  const set = <K extends keyof Form>(k: K, v: Form[K]) => setForm((f) => ({ ...f, [k]: v }));
  const choices = (ids: string[]) => warehouses.filter((w) => w.isActive && ids.includes(w.id));

  function validate(): Record<string, string> {
    const v: Record<string, string> = {};
    if (form.docType !== 1 && !form.source) v.sourceWarehouseId = t("field.required");
    if (form.docType !== 2 && !form.target) v.targetWarehouseId = t("field.required");
    if (form.docType === 3 && form.source && form.source === form.target) v.targetWarehouseId = t("stock.field.same_warehouse");
    if (!form.date) v.documentDate = t("field.required");
    if (form.lines.length === 0) v.lines = t("stock.field.lines_required");
    form.lines.forEach((l, i) => {
      if (!l.item) v[`lines[${i}].itemId`] = t("field.required");
      if (!l.unitId) v[`lines[${i}].unitId`] = t("field.required");
      if (Number.isNaN(parsePositiveDecimal(l.quantity))) v[`lines[${i}].quantity`] = t("stock.field.invalid_quantity");
      const kind = trackingKind(l.item);
      if (kind && (!l.tracking.length || !lineTracking(l, form.docType === 1))) v[`lines[${i}].tracking`] = t("stock.tracking_editor.invalid_input");
      // Do not silently drop stored details if the server metadata is absent or inconsistent.
      if (!kind && l.tracking.length) v[`lines[${i}].tracking`] = t("stock.tracking_editor.invalid_input");
    });
    return v;
  }
  const saveRules = sdRules(t);
  const [postingErrors, setPostingErrors] = useState(false);   // the shown errors come from the Posting tab (amounts, post/reverse refusal), not from Save
  const [summaryFocus, setSummaryFocus] = useState(0);
  const fixErrors = () => { setError(t("form.fix_errors")); setSummaryFocus((n) => n + 1); };
  const formRef = useRef<HTMLFormElement>(null);
  const notesError = errors.notes;
  useEffect(() => { if (notesError) setNoteOpen(true); }, [notesError]);   // an error on the Notes opens its disclosure so the summary link can focus it
  const { barRef, keepFocusAboveBar } = useStickyActionBar(!loading);   // Save/Cancel stay reachable on every tab (shared with the commercial editor)
  const toInput = (): StockDocumentInput => ({
    docType: form.docType, sourceWarehouseId: form.source || null, targetWarehouseId: form.target || null, documentDate: form.date, reference: blankToNull(form.reference), notes: blankToNull(form.notes),
    lines: form.lines.map((l) => ({ itemId: l.item!.id, unitId: l.unitId, quantity: parsePositiveDecimal(l.quantity), notes: blankToNull(l.notes), ...(trackingKind(l.item) ? { tracking: lineTracking(l, form.docType === 1) } : {}) })),
  });

  function showServerError(err: unknown, onPosting = false) {
    if (auth.handleError(err)) return;
    if (err instanceof ApiError && err.status === 412) { setConflict(true); return; }
    if (err instanceof ApiError && err.status === 400) {
      const out: Record<string, string> = {};
      for (const f of err.details.fields ?? []) out[f.field] = t(`stock.field.${f.code}`) === `stock.field.${f.code}` ? (t(`field.${f.code}`) === `field.${f.code}` ? t("field.invalid") : t(`field.${f.code}`)) : t(`stock.field.${f.code}`);
      setErrors(out); setPostingErrors(onPosting); fixErrors();
      if (onPosting) { setTab("posting"); return; }
      const first = firstErrorTab(out, saveRules);
      if (first) setTab(first);
      return;
    }
    setError(errorText(t, err, "stock.error."));
  }

  async function save(e: FormEvent) {
    e.preventDefault();
    if (!canEdit) return;
    const v = validate();
    setErrors(v); setPostingErrors(false);
    if (Object.keys(v).length > 0) { fixErrors(); const first = firstErrorTab(v, saveRules); if (first) setTab(first); return; }
    setBusy(true); setError(null); setConflict(false);
    try {
      if (editor.mode === "new") { const d = await auth.api.createStockDocument(toInput()); onChanged(t("stock.created")); setBase(snapshot(form)); onSwitch(d.id); }
      else { const d = await auth.api.updateStockDocument(editor.id, toInput(), doc!.revision); historyActivity.acknowledgeOwnChange(d); setDoc(d); setBase(snapshot(form)); onChanged(t("stock.saved")); await load(); }
    } catch (err) { showServerError(err); } finally { setBusy(false); }
  }

  async function act(run: () => Promise<StockDocument | StockPosting>, message: string, onPosting = false) {
    setBusy(true); setError(null); setConflict(false); setDialog(null); setConfirmSubmit(false);
    try { const changed = await run(); if ("revision" in changed) historyActivity.acknowledgeOwnChange(changed); onChanged(message); await load(); setReason(""); }
    catch (err) { showServerError(err, onPosting); } finally { setBusy(false); }
  }

  const isReceipt = doc?.docType === 1;
  const AMOUNT = /^\d+(\.\d{1,6})?$/;
  const firstMissing = doc?.lines.find((l) => !AMOUNT.test((amounts[l.lineNo] ?? "").trim()));
  const rules = postingErrors && doc && status === 3
    ? sdPostingRules(t, (i) => `sd-amount-${doc.lines[i]?.lineNo ?? i + 1}`, firstMissing ? `sd-amount-${firstMissing.lineNo}` : null)
    : saveRules;
  /** The receipt amounts are validated here for a fast answer; the server validates them again (scale of the base currency, range). */
  function openPost() {
    if (!doc) return;
    if (isReceipt) {
      const v: Record<string, string> = {};
      if (doc.lines.some((l) => !AMOUNT.test((amounts[l.lineNo] ?? "").trim()))) v.lines = t("stock.field.amount_required_for_every_line");
      if (v.lines) { setErrors(v); setPostingErrors(true); fixErrors(); setTab("posting"); return; }
    }
    setErrors({}); setError(null); setDialog("post");
  }
  const postLines = () => (isReceipt && doc ? doc.lines.map((l) => ({ lineNo: l.lineNo, amount: Number(amounts[l.lineNo]) })) : undefined);
  const previewTotal = isReceipt && doc ? (sumDecimalText(doc.lines.map((l) => (amounts[l.lineNo] ?? "").trim()).filter((a) => a !== "" && AMOUNT.test(a))) ?? "0") : "0";
  const canPost = !!doc && status === 3 && !posting && allDoc(caps.post);
  const canReverse = !!doc && !!posting && !posting.reversal && allDoc(caps.reverse);

  if (loading) return <Loading />;
  const invalid = errorTabs(errors, rules);
  const unitOptions = (item: StockItemRef | null) => item?.units ?? [];
  const tabs: TabItem[] = [
    {
      id: "lines", label: t("stock.tab.lines"), invalid: invalid.has("lines"),
      content: (
        <div>
          {errors.lines && <Banner kind="error">{errors.lines}</Banner>}
          {canEdit && <button type="button" onClick={() => setForm((f) => ({ ...f, lines: [...f.lines, { key: ++rowKey, item: null, unitId: "", quantity: "", notes: "", tracking: [] }] }))}>{t("stock.add_line")}</button>}
          <DataTable label={t("stock.tab.lines")} density="compact" columns={[
            { key: "line", header: "#" },
            { key: "item", header: t("stock.item") },
            { key: "unit", header: t("stock.unit") },
            { key: "quantity", header: t("stock.quantity") },
            { key: "base", header: t("stock.base_quantity") },
            { key: "note", header: t("stock.line_notes") },
            { key: "actions", header: t("inv.actions") },
          ]}>
            {form.lines.map((l, i) => {
              const unit = unitOptions(l.item).find((u) => u.id === l.unitId);
              const q = parsePositiveDecimal(l.quantity);
              const baseQty = unit && Number.isFinite(q) && q > 0 ? multiplyDecimalText(q, unit.factor) : null;
              const preview = baseQty !== null ? `${stockQty(baseQty, format, unitOptions(l.item).find((u) => u.isBase)?.decimals)} ${unitOptions(l.item).find((u) => u.isBase)?.code ?? ""}` : "—";
              const kind = trackingKind(l.item);
              return (
                <tr key={l.key} data-testid={`line-${i}`}>
                  <td>{i + 1}</td>
                  <td className="cell-s">
                    <ItemPicker id={`sd-item-${i}`} item={l.item} disabled={!canEdit} error={errors[`lines[${i}].itemId`]}
                      onPick={(item) => setForm((f) => ({ ...f, lines: f.lines.map((r) => (r.key === l.key ? { ...r, item, tracking: r.item?.id === item.id ? r.tracking : [], unitId: item.units.find((u) => u.isBase)?.id ?? item.units[0]?.id ?? "" } : r)) }))} />
                  </td>
                  <td className="cell-xs">
                    <Field id={`sd-unit-${i}`} size="S" label={t("stock.unit")} labelHidden error={errors[`lines[${i}].unitId`]}>
                      {(aria) => <select {...aria} value={l.unitId} disabled={!canEdit || !l.item} onChange={(e) => setForm((f) => ({ ...f, lines: f.lines.map((r) => (r.key === l.key ? { ...r, unitId: e.target.value } : r)) }))}><option value="">{t("form.select")}</option>{unitOptions(l.item).map((u) => <option key={u.id} value={u.id}>{u.code}{u.isBase ? "" : ` (×${u.factor})`}</option>)}</select>}
                    </Field>
                  </td>
                  <td className="cell-xs">
                    <Field id={`sd-qty-${i}`} size="S" label={t("stock.quantity")} labelHidden error={errors[`lines[${i}].quantity`]}>
                      {(aria) => <input {...aria} value={l.quantity} inputMode="decimal" dir="ltr" readOnly={!canEdit} onChange={(e) => setForm((f) => ({ ...f, lines: f.lines.map((r) => (r.key === l.key ? { ...r, quantity: e.target.value } : r)) }))} />}
                    </Field>
                  </td>
                  <td><bdi dir="ltr" data-testid={`base-${i}`}>{doc && !dirty && doc.lines[i] ? `${stockQty(doc.lines[i]!.baseQuantity, format, l.item?.units.find((u) => u.isBase)?.decimals)} ${doc.lines[i]!.baseUnitCode}` : preview}</bdi></td>
                  <td className="cell-m"><input aria-label={t("stock.line_notes")} value={l.notes} readOnly={!canEdit} maxLength={200} onChange={(e) => setForm((f) => ({ ...f, lines: f.lines.map((r) => (r.key === l.key ? { ...r, notes: e.target.value } : r)) }))} /></td>
                  <td>{(kind || l.tracking.length > 0) && <button type="button" id={`sd-tracking-${i}`} aria-expanded={openTracking === l.key && !!kind} aria-controls={openTracking === l.key && kind ? "sd-tracking-panel" : undefined} onClick={() => setOpenTracking((k) => k === l.key ? null : l.key)}>{t("stock.tracking_editor.title")} ({l.tracking.length})</button>}{errors[`lines[${i}].tracking`] && <p role="alert">{errors[`lines[${i}].tracking`]}</p>}{canEdit && <button type="button" onClick={() => setForm((f) => ({ ...f, lines: f.lines.filter((r) => r.key !== l.key) }))}>{t("inv.item.remove")}</button>}</td>
                </tr>
              );
            })}
          </DataTable>
          {selectedTrackingLine && selectedTrackingKind && <section id="sd-tracking-panel" className="tracking-panel" aria-labelledby="sd-tracking-heading">
            <h2 id="sd-tracking-heading" ref={trackingHeading} tabIndex={-1}>{t("form.error_summary.line", { n: form.lines.indexOf(selectedTrackingLine) + 1 })} — <bdi>{selectedTrackingLine.item?.code}</bdi> — <bdi>{selectedTrackingLine.item ? invName(selectedTrackingLine.item, locale) : ""}</bdi></h2>
            <StockTrackingEditor key={selectedTrackingLine.key} kind={selectedTrackingKind} receipt={form.docType === 1} hasExpiry={!!selectedTrackingLine.item?.hasExpiry} rows={selectedTrackingLine.tracking} readOnly={!canEdit} onChange={(tracking) => setForm((f) => ({ ...f, lines: f.lines.map((r) => r.key === selectedTrackingLine.key ? { ...r, tracking } : r) }))} />
          </section>}
          <p className="hint">{t("stock.lines_hint")}</p>
        </div>
      ),
    },
    ...(doc && status === 3 ? [{
      id: "posting", label: t("stock.tab.posting"), invalid: Object.keys(errors).length > 0,
      content: (
        <div data-testid="posting-panel">
          {Object.keys(errors).length > 0 && <Banner kind="error" testId="posting-error">{[...new Set(Object.values(errors))].join(" ")}</Banner>}
          {!posting ? (
            <div>
              <Banner kind="info" testId="not-executed">{t("stock.posting.not_executed")}</Banner>
              {isReceipt ? (
                <div>
                  <p className="hint">{t("stock.posting.amount_hint")}</p>
                  <TableViewport label={t("stock.posting.lines")}>
                    <table className="data-table">
                      <caption className="visually-hidden">{t("stock.posting.lines")}</caption>
                      <thead><tr><th scope="col">#</th><th scope="col">{t("stock.item")}</th><th scope="col">{t("stock.base_quantity")}</th><th scope="col">{t("stock.posting.amount")}</th></tr></thead>
                      <tbody>
                        {doc.lines.map((l) => (
                          <tr key={l.lineNo} data-testid={`post-line-${l.lineNo}`}>
                            <td>{l.lineNo}</td><td><bdi dir="ltr">{l.itemCode}</bdi> — <bdi>{invName({ code: l.itemCode, nameAr: l.itemNameAr, nameEn: l.itemNameEn }, locale)}</bdi></td><td><bdi dir="ltr">{stockQty(l.baseQuantity, format)} {l.baseUnitCode}</bdi></td>
                            <td>
                              <Field id={`sd-amount-${l.lineNo}`} size="S" label={t("stock.posting.amount")}>
                                {(aria) => <input {...aria} value={amounts[l.lineNo] ?? ""} inputMode="decimal" dir="ltr" readOnly={!canPost} onChange={(e) => setAmounts((a) => ({ ...a, [l.lineNo]: e.target.value }))} />}
                              </Field>
                            </td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </TableViewport>
                  <p data-testid="amount-total">{t("stock.posting.total_preview")}: <bdi dir="ltr" className="money">{stockCost(previewTotal, format)}</bdi></p>
                </div>
              ) : <p className="hint">{t("stock.posting.cost_computed")}</p>}
              {/* Phase 3.8B-3: the negative-stock exception of an approved, not executed issue document (shown only when a line exceeds the stock or approvals exist) */}
              {doc.docType === 2 && <NegativeExceptionPanel doc={doc} onApproved={(m) => onChanged(m)} />}
            </div>
          ) : (
            <div data-testid="posting-summary">
              <p><span className={`chip ${posting.accountingState === 3 || posting.accountingState === 2 ? "chip-ok" : posting.accountingState === 4 ? "chip-off" : ""}`} data-testid="accounting-state">{t(`stock.posting.state.${posting.accountingState}`)}</span></p>
              <dl className="details">
                <dt>{t("stock.posting.total")}</dt><dd><bdi dir="ltr" className="money" data-testid="posting-total">{stockCost(posting.totalValue, format)}</bdi></dd>
                <dt>{t("stock.posting.effective")}</dt><dd><bdi dir="ltr">{posting.effectiveDate}</bdi></dd>
                <dt>{t("stock.posting.at")}</dt><dd><bdi dir="ltr">{posting.postedAtUtc.slice(0, 19).replace("T", " ")}</bdi></dd>
                <dt>{t("stock.posting.journal")}</dt>
                <dd data-testid="posting-journal">{posting.journalEntryId ? <><a href="#/accounting/journal"><bdi dir="ltr">{posting.journalEntryId}</bdi></a> — {posting.journalStatus ? t(`stock.posting.journal_status.${posting.journalStatus}`) : ""}</> : t("stock.posting.no_journal")}</dd>
              </dl>
              <TableViewport label={t("stock.posting.lines")}>
                <table className="data-table">
                  <caption className="visually-hidden">{t("stock.posting.lines")}</caption>
                  <thead><tr><th scope="col">#</th><th scope="col">{t("stock.item")}</th><th scope="col">{t("stock.base_quantity")}</th><th scope="col">{t("stock.posting.amount")}</th></tr></thead>
                  <tbody>
                    {posting.lines.map((l) => {
                      const line = doc.lines.find((x) => x.lineNo === l.lineNo);
                      return <tr key={l.lineNo}><td>{l.lineNo}</td><td><bdi dir="ltr">{line?.itemCode ?? l.itemId}</bdi></td><td><bdi dir="ltr">{stockQty(l.baseQuantity, format)}</bdi></td><td><bdi dir="ltr" className="money">{stockCost(l.amount, format)}</bdi></td></tr>;
                    })}
                  </tbody>
                </table>
              </TableViewport>
              {posting.reversal && (
                <Banner kind="info" testId="reversal-info">
                  {t("stock.reversal")}: <bdi dir="ltr">{posting.reversal.effectiveDate}</bdi> — {t(`stock.reversal.action.${posting.reversal.journalAction}`)} — <bdi>{posting.reversal.reason}</bdi>
                </Banner>
              )}
            </div>
          )}
        </div>
      ),
    } as TabItem] : []),
    ...(doc ? [{
      id: "history", label: t("stock.tab.history"), activityLabel: historyActivity.label,
      content: (
        <>
          <DocumentActivity source="stock_document" id={doc.id} revision={doc.revision} active={tab === "history"} />
          <TableViewport label={t("stock.tab.history")}>
            <table className="data-table" data-testid="history">
              <caption className="visually-hidden">{t("stock.tab.history")}</caption>
              <thead><tr><th scope="col">{t("stock.event")}</th><th scope="col">{t("stock.status")}</th><th scope="col">{t("stock.event_at")}</th><th scope="col">{t("stock.event_note")}</th></tr></thead>
              <tbody>{doc.events.map((e) => <tr key={e.id}><td>{t(`stock.event.${e.kind}`)}</td><td>{t(`stock.status.${e.toStatus}`)}</td><td><bdi dir="ltr">{e.atUtc.slice(0, 19).replace("T", " ")}</bdi></td><td><bdi>{e.note ?? ""}</bdi></td></tr>)}</tbody>
            </table>
          </TableViewport>
        </>
      ),
    } as TabItem] : []),
  ];
  const activeTab = tabs.some((x) => x.id === tab) ? tab : "lines";
  const whLabel = (id: string) => (id ? whName(warehouses.find((w) => w.id === id), locale) : "");
  const headerSummary = [t(`stock.type.${form.docType}`), form.docType !== 1 ? whLabel(form.source) : "", form.docType !== 2 ? whLabel(form.target) : "", form.date, form.reference].filter((x) => !!x).join(" · ");
  const header = (
    <RecordHead label={t("stock.header_label")} summary={headerSummary} forceOpen={!postingErrors && Object.keys(errors).length > 0} testId="sd-header">
      <div className="field-row">
        <Field id="sd-doctype" size="S" label={t("stock.type")}>{(aria) => <input {...aria} readOnly value={t(`stock.type.${form.docType}`)} />}</Field>
        {form.docType !== 1 && (
          <Field id="sd-source" size="M" label={t("stock.source")} error={errors.sourceWarehouseId} required>
            {(aria) => <select {...aria} value={form.source} disabled={!canEdit} onChange={(e) => set("source", e.target.value)}><option value="">{t("form.select")}</option>{choices(isNew ? caps.create : caps.update).concat(warehouses.filter((w) => w.id === form.source && !caps.update.includes(w.id) && !caps.create.includes(w.id))).map((w) => <option key={w.id} value={w.id}>{whName(w, locale)}</option>)}</select>}
          </Field>
        )}
        {form.docType !== 2 && (
          <Field id="sd-target" size="M" label={t("stock.target")} error={errors.targetWarehouseId} required>
            {(aria) => <select {...aria} value={form.target} disabled={!canEdit} onChange={(e) => set("target", e.target.value)}><option value="">{t("form.select")}</option>{choices(isNew ? caps.create : caps.update).concat(warehouses.filter((w) => w.id === form.target && !caps.update.includes(w.id) && !caps.create.includes(w.id))).map((w) => <option key={w.id} value={w.id}>{whName(w, locale)}</option>)}</select>}
          </Field>
        )}
        <Field id="sd-date" size="S" label={t("stock.date")} error={errors.documentDate} required help={t("stock.date_hint")}>{(aria) => <DateInput pickerLabel={t("u19adopt.pickDate")} {...aria} value={form.date} readOnly={!canEdit} onChange={(v) => { setDateTouched(true); set("date", v); }} />}</Field>
        <Field id="sd-reference" size="S" label={t("stock.reference")} error={errors.reference}>{(aria) => <input {...aria} value={form.reference} readOnly={!canEdit} maxLength={100} onChange={(e) => set("reference", e.target.value)} autoComplete="off" />}</Field>
        {doc && (doc.decisionNote || doc.cancelReason) && <Field id="sd-decision" size="L" label={doc.cancelReason ? t("stock.cancel_reason") : t("stock.decision_note")}>{(aria) => <input {...aria} readOnly value={doc.cancelReason ?? doc.decisionNote ?? ""} />}</Field>}
      </div>
      <RecordNote label={t("stock.notes")} open={noteOpen} onOpenChange={setNoteOpen}>
        <Field id="sd-notes" size="Fluid" label={t("stock.notes")} labelHidden error={errors.notes}>{(aria) => <textarea {...aria} value={form.notes} readOnly={!canEdit} rows={2} maxLength={1000} onChange={(e) => set("notes", e.target.value)} />}</Field>
      </RecordNote>
    </RecordHead>
  );
  const rev = doc?.revision ?? 0;

  if (linked && refused) return <LinkedDocumentUnavailable base={linked.base} />;
  return (
    <section aria-labelledby="page-title" data-testid="stock-editor">
      <PageHeader title={doc ? (doc.number ?? t("stock.unnumbered")) : t(`stock.new.${form.docType}`)} description={doc ? `${t(`stock.type.${doc.docType}`)} — ${doc.documentDate}` : t("stock.new_subtitle")}
        actions={doc && <span className={`chip ${status === 3 ? "chip-ok" : status >= 4 ? "chip-off" : ""}`} data-testid="doc-status">{t(`stock.status.${status}`)}</span>} />
      {isNew && <Banner kind="info" testId="no-posting-note">{t("stock.no_posting_note")}</Banner>}
      {!canEdit && status === 1 && !isNew && <Banner kind="info" testId="form-read-only">{t("form.read_only")}</Banner>}
      {conflict && <Banner kind="error" testId="form-conflict">{t("stock.error.revision_conflict")} <button type="button" onClick={() => void load()}>{t("form.reload_latest")}</button></Banner>}
      {error && <Banner kind="error" testId="form-error">{error}</Banner>}
      <form onSubmit={save} noValidate ref={formRef} onFocus={keepFocusAboveBar}>
        <ErrorSummary errors={errors} rules={rules} availableTabs={new Set(tabs.filter((x) => !x.disabled).map((x) => x.id))} reveal={setTab} rootRef={formRef} focusToken={summaryFocus} />
        {header}
        <Tabs label={t("stock.tabs_label")} tabs={tabs} value={activeTab} onChange={setTab} testId="stock-tabs" initialFocus={linked ? "history" : undefined} />
        {!isNew && <Banner kind="info" testId="no-posting-note">{t("stock.no_posting_note")}</Banner>}
        <div className="actions jrn-actions" data-testid="stock-actions" ref={barRef}>
          <button type="button" onClick={onClose}>{t("inv.cancel")}</button>
          {canEdit && <button type="submit" className="primary" disabled={busy}>{busy ? t("loading") : t("inv.save")}</button>}
          {doc && status === 1 && allDoc(caps.submit) && <button type="button" disabled={busy || dirty || form.lines.some((l) => trackingKind(l.item) ? !l.tracking.length || !lineTracking(l, form.docType === 1) : l.tracking.length > 0)} title={dirty ? t("stock.save_first") : undefined} onClick={() => setConfirmSubmit(true)}>{t("stock.submit")}</button>}
          {doc && status === 2 && allDoc(caps.update) && <button type="button" disabled={busy} onClick={() => void act(() => auth.api.withdrawStockDocument(doc.id, rev), t("stock.withdrawn"))}>{t("stock.withdraw")}</button>}
          {doc && status === 2 && allDoc(caps.approve) && <button type="button" className="primary" data-testid="approve" disabled={busy || mine} title={mine ? t("stock.self_approval") : undefined} onClick={() => void act(() => auth.api.approveStockDocument(doc.id, rev), t("stock.approved"))}>{t("stock.approve")}</button>}
          {doc && status === 2 && allDoc(caps.approve) && <button type="button" disabled={busy || mine} onClick={() => { setReason(""); setDialog("reject"); }}>{t("stock.reject")}</button>}
          {canPost && <button type="button" className="primary" data-testid="post" disabled={busy || dirty} onClick={openPost}>{t("stock.post")}</button>}
          {canReverse && <button type="button" className="danger" data-testid="reverse" disabled={busy} onClick={() => { setReason(""); setReverseDate(today); setDialog("reverse"); }}>{t("stock.reverse")}</button>}
          {doc && (status === 1 || status === 2 || status === 3) && !posting && allDoc(caps.cancel) && <button type="button" className="danger" disabled={busy} onClick={() => { setReason(""); setDialog("cancel"); }}>{t("stock.cancel_document")}</button>}
        </div>
        {doc && status === 2 && mine && allDoc(caps.approve) && <p className="hint" data-testid="self-approval-note">{t("stock.self_approval")}</p>}
      </form>
      {confirmSubmit && doc && <ConfirmDialog title={t("stock.submit")} message={t("stock.submit_message")} confirmLabel={t("form.confirm")} onCancel={() => setConfirmSubmit(false)} onConfirm={() => void act(() => auth.api.submitStockDocument(doc.id, rev), t("stock.submitted"))} />}
      {dialog === "post" && doc && <ConfirmDialog title={t("stock.post")} message={t("stock.post_message")} confirmLabel={t("form.confirm")} onCancel={() => setDialog(null)} onConfirm={() => void act(() => auth.api.postStockDocument(doc.id, rev, postLines()), t("stock.posted"), true)} />}
      {dialog === "reverse" && doc && (
        <ConfirmDialog title={t("stock.reverse")} message={t("stock.reverse_message")} confirmLabel={t("form.confirm")} onCancel={() => setDialog(null)}
          onConfirm={() => { if (!reason.trim() || !reverseDate) { setError(t("stock.reverse_required")); setDialog(null); return; } void act(() => auth.api.reverseStockDocument(doc.id, reverseDate, reason.trim()), t("stock.reversed"), true); }}>
          <Field id="sd-reverse-date" size="S" label={t("stock.reverse_date")} required>{(aria) => <DateInput pickerLabel={t("u19adopt.pickDate")} {...aria} value={reverseDate} onChange={(v) => setReverseDate(v)} />}</Field>
          <Field id="sd-reverse-reason" size="Fluid" label={t("stock.reverse_reason")} required>{(aria) => <textarea {...aria} value={reason} rows={3} maxLength={500} onChange={(e) => setReason(e.target.value)} />}</Field>
        </ConfirmDialog>
      )}
      {(dialog === "reject" || dialog === "cancel") && doc && (
        <ConfirmDialog title={dialog === "reject" ? t("stock.reject") : t("stock.cancel_document")} message={dialog === "reject" ? t("stock.reject_message") : t("stock.cancel_message")} confirmLabel={t("form.confirm")}
          onCancel={() => setDialog(null)} onConfirm={() => { if (!reason.trim()) { setError(t(dialog === "reject" ? "stock.note_required" : "stock.reason_required")); setDialog(null); return; } void act(() => (dialog === "reject" ? auth.api.rejectStockDocument(doc.id, reason.trim(), rev) : auth.api.cancelStockDocument(doc.id, reason.trim(), rev)), dialog === "reject" ? t("stock.rejected") : t("stock.cancelled")); }}>
          <Field id="sd-reason" size="Fluid" label={dialog === "reject" ? t("stock.decision_note") : t("stock.cancel_reason")} required>{(aria) => <textarea {...aria} value={reason} rows={3} maxLength={500} onChange={(e) => setReason(e.target.value)} />}</Field>
        </ConfirmDialog>
      )}
    </section>
  );
}

/** Searches the stockable items on the server (code, name or exact barcode) and lets the user pick one; the picked item carries its exact unit factors. */
function ItemPicker({ id, item, disabled, error, onPick }: { id: string; item: StockItemRef | null; disabled: boolean; error?: string; onPick: (i: StockItemRef) => void }) {
  const { t, locale } = useI18n();
  const auth = useAuth();
  const [term, setTerm] = useState("");
  const [results, setResults] = useState<StockItemRef[]>([]);
  useEffect(() => {
    setResults([]);
    if (!term.trim()) return;
    let live = true;
    const h = setTimeout(() => { void auth.api.searchStockItems(term.trim()).then((r) => { if (live) setResults(r.items); }).catch(() => { if (live) setResults([]); }); }, 250);
    return () => { live = false; clearTimeout(h); };
  }, [term, auth.api]);
  return (
    <div>
      {item && <div><bdi className="nowrap" dir="ltr">{item.code}</bdi> — <bdi>{invName(item, locale)}</bdi></div>}
      {!disabled && (
        <Field id={id} size="L" label={t("stock.find_item")} labelHidden error={error}>
          {(aria) => <input {...aria} type="search" value={term} placeholder={item ? `${item.code} — ${invName(item, locale)}` : t("stock.find_item")} dir="auto" autoComplete="off" onChange={(e) => setTerm(e.target.value)} />}
        </Field>
      )}
      {!disabled && results.length > 0 && (
        <select aria-label={t("stock.pick_item")} value="" onChange={(e) => { const it = results.find((r) => r.id === e.target.value); if (it) { onPick(it); setTerm(""); setResults([]); } }}>
          <option value="">{t("form.select")}</option>
          {results.map((r) => <option key={r.id} value={r.id}>{r.code} — {invName(r, locale)}</option>)}
        </select>
      )}
      {disabled && error && <p className="field-error">{error}</p>}
    </div>
  );
}
