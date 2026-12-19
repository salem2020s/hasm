import { navigate } from "../router";
import { useDocumentRoute } from "../notifications/DocumentRoute";
import { DocumentActivity, useHistoryActivity, isDocumentUnavailable, LinkedDocumentUnavailable } from "../notifications/DocumentActivity";
import { useScreenCreate, useScreenRefresh } from "../screenRefresh";
import { ApiError, type Branch, type CommercialDocument, type CommercialApprovals, type CommercialDocumentInput, type CommercialLinkPair, type CommercialStatus, type DocumentLink, type DocumentLinkKind, type InventoryItem, type LineQuantity, type PartyRole, type ShortClose } from "@hasm/api-client";
import { TableViewport, ColumnChooser, DataTable, fieldSizeAttrs, ListToolbar, Pagination, SearchPicker, Tabs, useColumnVisibility, useI18n, useLatestRequest, usePagination, type ColumnDef, type PickerPage, type TabItem, DateInput } from "@hasm/ui";
import { Fragment, useCallback, useEffect, useMemo, useRef, useState, type CSSProperties, type FormEvent } from "react";
import { useAuth } from "../auth";
import { ErrorSummary } from "../ErrorSummary";
import { createErrorRules, firstErrorTab, tabsWithErrors as errorTabs } from "../formErrors";
import { Banner, Card, ConfirmDialog, ErrorState, errorText, Field, Loading, PageHeader, RecordHead, RecordNote, RowAction, requireTotal, useLoadRetry } from "../components";
import { useStickyActionBar } from "../useStickyActionBar";
import { parsePositiveDecimal } from "../numberInput";
import { useReportUnsaved, useUnsaved } from "../unsaved";
import { formatCommercialMoneyText, formatRateText, resolveCommercialScales, type CommercialScales, type DecimalInput, type DisplayFormat } from "../format";
import { useDisplayFormat } from "../useDisplayFormat";
import { blankToNull, invName } from "./inventoryCommon";

const COMPACT_QUANTITY_CHARACTERS = 7;
const QUANTITY_GLYPH_ALLOWANCE = 4;
const MAX_VISIBLE_QUANTITY_CHARACTERS = 30;

/**
 * Commercial documents (Phase 3.13 S6, owner decision D-079): the drafts of the commercial documents and their life cycle (submit, withdraw, approve, reject, cancel) with the official number and the server-sealed totals.
 * ONE implementation for Web and Windows Desktop. The screen only DRIVES the server: authorization (branch-scoped permissions, separation of duties), validation, pricing, taxes, numbering, the fiscal period, the life
 * cycle and audit are enforced by the server and PostgreSQL; a button is hidden when the user lacks the permission, which is a convenience, never the security. It works from the server's registry of document types:
 * in production none is activated (the concrete types arrive with 3.15/3.16), and the screen then shows "no document types activated" and offers no creation. The editor follows the shared Tabs standard (Document,
 * Lines, History); the document identity and the workflow actions stay visible on every tab and switching tabs never saves or resets input. Physical and accounting tabs belong to slices S3/S4 and the Links tab
 * to the S2 API after it merges; none is shown as a placeholder.
 */
const STATUSES: CommercialStatus[] = [1, 2, 3, 4, 5];
const todayIso = () => { const d = new Date(); const p = (n: number) => String(n).padStart(2, "0"); return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())}`; };

/**
 * Display precision of commercial amounts (owner decision Q-2a, D-352; docs/NUMBER-FORMATTING-POLICY.md): minimum decimals = the larger of the currency's minor units and the company policy scale that rounded the amount
 * (TaxPolicy.moneyDecimals for the totals and tax amounts, which the server rounds in the tax engine; PricingPolicy.moneyDecimals for the line net, which the pricing engine rounds). The scales come from the document's sealed policy snapshot when the response carries one (it does not today),
 * else from the CURRENT policies, else only the currency applies. Display only: nothing is rounded, no significant stored digit is dropped, no API or stored value changes.
 */
interface Precision { ready: boolean; minorUnits: Record<string, number>; current: CommercialScales }
const NO_PRECISION: Precision = { ready: false, minorUnits: {}, current: {} };

function usePrecision(): Precision {
  const auth = useAuth();
  const [p, setP] = useState<Precision>(NO_PRECISION);
  useEffect(() => {
    let live = true;
    void (async () => {
      // each source is optional and loaded in parallel: a user without the permission to read it (or any failure) simply gets the currency-only (or ISO) precision. A handled error (401, locked session,
      // enrolment, company change) is passed to the central handler but never blocks the page: the precision is marked ready either way, so the list can never stay on Loading because of it.
      const [cur, pricing, tax] = await Promise.allSettled([(async () => auth.api.getCurrencies())(), (async () => auth.api.getPricingPolicy())(), (async () => auth.api.getTaxPolicy())()])   // async wrappers: a synchronous throw is a rejection too;
      for (const r of [cur, pricing, tax]) if (r.status === "rejected") auth.handleError(r.reason);
      const minorUnits: Record<string, number> = {};
      const current: CommercialScales = {};
      if (cur.status === "fulfilled") for (const c of cur.value.currencies) if (c.minorUnits !== null) minorUnits[c.code] = c.minorUnits;
      if (pricing.status === "fulfilled") { current.moneyDecimals = pricing.value.policy.moneyDecimals; current.priceDecimals = pricing.value.policy.priceDecimals; }
      if (tax.status === "fulfilled" && tax.value.policy.configured) current.taxMoneyDecimals = tax.value.policy.moneyDecimals;
      if (live) setP({ ready: true, minorUnits, current });
    })();
    return () => { live = false; };
  }, [auth.api, auth.handleError]);
  return p;
}

/** A commercial amount: the number and the currency code are separate left-to-right isolates. `scale` picks the policy scale (line net: pricing money; net, tax and gross totals: tax money). */
function showAmount(value: DecimalInput, currency: string | null, f: DisplayFormat, prec: Precision, scale: "moneyDecimals" | "taxMoneyDecimals", testId?: string) {
  if (value === null || value === undefined) return "—";
  const s = resolveCommercialScales(undefined, prec.current);   // the document response carries no sealed snapshot today; a snapshot, when it exists, is passed as the first argument
  return (
    <><bdi dir="ltr" className="money" data-testid={testId}>{formatCommercialMoneyText(value, f, { code: currency, minorUnits: currency ? prec.minorUnits[currency] : undefined }, s[scale])}</bdi>{currency ? <> <bdi dir="ltr">{currency}</bdi></> : null}</>
  );
}
const newKey = () => (typeof crypto !== "undefined" && "randomUUID" in crypto ? crypto.randomUUID() : `k-${Date.now()}-${Math.random().toString(16).slice(2)}`);

interface UnitRef { id: string; code: string }
interface ItemRef { id: string; code: string; nameAr: string | null; nameEn: string | null; units: UnitRef[]; defaultUnitId: string }
interface LineRow { key: number; item: ItemRef | null; unitId: string; quantity: string }
interface PartyRef { id: string; code: string; name: string }
interface Form { docType: string; branchId: string; party: PartyRef | null; currency: string; date: string; mode: 1 | 2; note: string; lines: LineRow[] }
let rowKey = 0;
const snapshot = (f: Form) => JSON.stringify({ ...f, party: f.party?.id ?? "", lines: f.lines.map((l) => [l.item?.id ?? "", l.unitId, l.quantity]) });
type Editor = { mode: "new"; docType: string } | { mode: "edit"; id: string };
const statusChip = (s: number) => `chip ${s === 3 ? "chip-ok" : s >= 4 ? "chip-off" : ""}`;
const shortId = (id: string) => id.slice(0, 8);
const branchLabel = (b: Branch | undefined, id: string, locale: string) => (b ? `${b.code} — ${invName(b, locale)}` : shortId(id));

/** The user holds the permission company-wide or in some branch; the server decides for the document's own branch. */
function useCan() {
  const auth = useAuth();
  return (p: string) => auth.can(p) || auth.canAny(p);
}

const PURCHASE_TYPES = ["purchase_order", "goods_receipt", "supplier_invoice", "purchase_return"];

/** Presentation-only column model (W1-S4, D-295): number, document type, date (tells apart unnumbered drafts), gross total (read together with the type), status and the open action are required; branch and party are optional. */
const CD_COLUMNS: ColumnDef[] = [{ key: "number", required: true }, { key: "type", required: true }, { key: "date", required: true }, { key: "branch" }, { key: "party" }, { key: "total", required: true }, { key: "status", required: true }];
const CD_COLUMN_LABEL: Record<string, string> = { number: "commdoc.number", type: "commdoc.type", date: "commdoc.date", branch: "commdoc.branch", party: "commdoc.party", total: "commdoc.total_gross", status: "commdoc.status" };

export function CommercialDocumentsPage() {
  const linked = useDocumentRoute();
  const { t, locale } = useI18n();
  const { format } = useDisplayFormat();
  const prec = usePrecision();
  const tRef = useRef(t);
  tRef.current = t;
  const auth = useAuth();
  const can = useCan();
  const { guard } = useUnsaved();
  const [registeredTypes, setTypes] = useState<string[] | null>(null);
  // Phase 3.15 S2: a purchase document type is offered here only to a holder of the privileged purchasing update (the server enforces it on every call; hiding the type is a convenience, never the control)
  const types = registeredTypes && registeredTypes.filter((x) => !PURCHASE_TYPES.includes(x) || can("company.purchasing.update"));
  const [branches, setBranches] = useState<Branch[]>([]);
  const [docs, setDocs] = useState<CommercialDocument[] | null>(null);
  const [parties, setParties] = useState<Map<string, PartyRole>>(new Map());
  const [loadError, setLoadError] = useState<string | null>(null);
  /** A failed reference load (capabilities, warehouses, types...) is kept apart from the list's error: a later successful list load must not hide it, and a late reference success must not hide a list failure. */
  const [refError, setRefError] = useState<string | null>(null);
  const [type, setType] = useState("");
  const [status, setStatus] = useState("");
  const [branch, setBranch] = useState("");
  const [total, setTotal] = useState(0);
  const begin = useLatestRequest();
  const pager = usePagination([type, status, branch]);
  const cols = useColumnVisibility("commdocs", CD_COLUMNS);
  const [editor, setEditor] = useState<Editor | null>(() => linked ? { mode: "edit", id: linked.id } : null);
  const [notice, setNotice] = useState<string | null>(null);

  const loadRefs = useCallback(async () => {
    try { setTypes(await auth.api.listCommercialDocumentTypes()); setRefError(null); } catch (e) { if (!auth.handleError(e)) setRefError(errorText(tRef.current, e, "commdoc.error.")); }
    try { setBranches((await auth.api.listBranches()).branches); } catch (e) { if (auth.handleError(e)) return; setBranches([]); }   // the branch names are a convenience: without the branch permission the code is shown short
  }, [auth.api, auth.handleError]);
  useEffect(() => { void loadRefs(); }, [loadRefs]);

  const loadDocs = useCallback(async () => {
    const live = begin();
    try {
      const page = await auth.api.listCommercialDocuments({ status: status ? (Number(status) as CommercialStatus) : undefined, docType: type || undefined, branchId: branch || undefined, offset: pager.offset, limit: pager.limit });
      const count = requireTotal(page.total);
      if (!live()) return;
      const list = page.documents;
      setDocs(list); setTotal(count); setLoadError(null);
      const ids = [...new Set(list.map((d) => d.partyId))];
      if (ids.length > 0) {
        try { const r = await auth.api.listPartyRoles(undefined, { ids }); if (!live()) return; setParties(new Map(r.items.map((x) => [x.partyId, x]))); } catch (e) { if (!live()) return; if (auth.handleError(e)) return; setParties(new Map()); }
      }
    } catch (e) { if (!live()) return; if (!auth.handleError(e)) setLoadError(errorText(tRef.current, e, "commdoc.error.")); }
  }, [auth.api, auth.handleError, begin, status, type, branch, pager.offset, pager.limit]);
  useEffect(() => { const h = setTimeout(() => void loadDocs(), 150); return () => clearTimeout(h); }, [loadDocs]);

  const branchById = useMemo(() => new Map(branches.map((b) => [b.id, b])), [branches]);
  const shownError = loadError ?? refError;
  const retry = useLoadRetry(() => Promise.all([loadRefs(), loadDocs()]), !!types && !!docs && !shownError);
  useScreenRefresh(() => Promise.all([loadRefs(), loadDocs()]), !editor);   // R5-3b: the command "Refresh this list" runs this screen's own reload while the list (not an editor) is shown
  const openNew = () => guard(() => { setNotice(null); setEditor({ mode: "new", docType: types![0]! }); });
  useScreenCreate(openNew, !!(!editor && !shownError && docs && prec.ready && types?.length && can("company.commercialdocs.create")));
  if (shownError) return <ErrorState title={t("commdoc.title")} message={shownError} {...retry} />;
  if (!types || !docs || !prec.ready) return <Loading />;

  if (editor) {
    return (
      <DocumentEditor key={editor.mode === "edit" ? editor.id : `new-${editor.docType}`} editor={editor} types={types} branches={branches} prec={prec}
        onClose={() => guard(() => { if (linked) { navigate(linked.base); return; } setEditor(null); void loadDocs(); })} onChanged={(m) => { setNotice(m); void loadDocs(); }} onSwitch={(id) => setEditor({ mode: "edit", id })} />
    );
  }
  const canCreate = types.length > 0 && can("company.commercialdocs.create");
  const partyName = (id: string) => parties.get(id)?.partyName ?? shortId(id);

  const filterSummary = [type, status ? t(`commdoc.status.${status}`) : "", branch ? branchLabel(branchById.get(branch), branch, locale) : ""].filter(Boolean).join(" · ") || t("commdoc.filter_all");
  return (
    <section aria-labelledby="page-title">
      <PageHeader title={t("commdoc.title")} description={t("commdoc.subtitle")}
        actions={canCreate && <button type="button" className="primary" onClick={openNew}>{t("commdoc.new")}</button>} />
      {types.length === 0 && <Banner kind="info" testId="no-types">{t("commdoc.none_activated")}</Banner>}
      {types.length > 0 && !can("company.commercialdocs.create") && <Banner kind="info" testId="read-only">{t("commdoc.read_only")}</Banner>}
      {notice && <Banner kind="success" testId="saved">{notice}</Banner>}
      <Card title={t("commdoc.list")}>
        <ListToolbar pager={pager} testId="commdocs-toolbar" dirty={!!(type || status || branch)} onClear={() => { setType(""); setStatus(""); setBranch(""); }}
          tools={<ColumnChooser visibility={cols} labelOf={(k) => t(CD_COLUMN_LABEL[k] ?? k)} testId="commdocs-columns" />}
          filters={{ persistId: "commdocs", summary: filterSummary, children: <>
          <Field id="cd-type" size="M" label={t("commdoc.type")}>
            {(aria) => <select {...aria} value={type} onChange={(e) => { setType(e.target.value); }}><option value="">{t("commdoc.filter_all")}</option>{[...new Set([...types, ...docs.map((d) => d.docType)])].map((x) => <option key={x} value={x}>{x}</option>)}</select>}
          </Field>
          <Field id="cd-status" size="M" label={t("commdoc.status")}>
            {(aria) => <select {...aria} value={status} onChange={(e) => { setStatus(e.target.value); }}><option value="">{t("commdoc.filter_all")}</option>{STATUSES.map((x) => <option key={x} value={x}>{t(`commdoc.status.${x}`)}</option>)}</select>}
          </Field>
          <Field id="cd-branch" size="M" label={t("commdoc.branch")}>
            {(aria) => <select {...aria} value={branch} onChange={(e) => { setBranch(e.target.value); }}><option value="">{t("commdoc.filter_all")}</option>{branches.map((b) => <option key={b.id} value={b.id}>{branchLabel(b, b.id, locale)}</option>)}</select>}
          </Field>
        </> }} />
        <DataTable label={t("commdoc.list")} testId="commdocs-table" density="compact" isEmpty={docs.length === 0} empty={!type && !status && !branch ? t("commdoc.none") : t("commdoc.none_filtered")} columns={[
          { key: "number", header: t("commdoc.number") }, { key: "type", header: t("commdoc.type") },
          ...(cols.isVisible("date") ? [{ key: "date", header: t("commdoc.date") }] : []), ...(cols.isVisible("branch") ? [{ key: "branch", header: t("commdoc.branch") }] : []), ...(cols.isVisible("party") ? [{ key: "party", header: t("commdoc.party") }] : []),
          { key: "total", header: t("commdoc.total_gross"), numeric: true }, { key: "status", header: t("commdoc.status") }, { key: "open", header: <span className="visually-hidden">{t("commdoc.view")}</span> },
        ]}>
          {docs.map((d) => (
            <tr key={d.id} data-testid={`doc-${d.id}`}>
              <td><bdi dir="ltr">{d.officialNumber ?? t("commdoc.unnumbered")}</bdi></td><td><bdi dir="ltr">{d.docType}</bdi></td>{cols.isVisible("date") && <td><bdi dir="ltr">{d.documentDate}</bdi></td>}
              {cols.isVisible("branch") && <td><bdi>{branchLabel(branchById.get(d.branchId), d.branchId, locale)}</bdi></td>}{cols.isVisible("party") && <td><bdi>{partyName(d.partyId)}</bdi></td>}<td className="num">{showAmount(d.totalGross, d.currency, format, prec, "taxMoneyDecimals")}</td>
              <td><span className={statusChip(d.status)}>{t(`commdoc.status.${d.status}`)}</span></td>
              <td><RowAction onClick={() => guard(() => { setNotice(null); setEditor({ mode: "edit", id: d.id }); })}>{t("commdoc.view")}</RowAction></td>
            </tr>
          ))}
        </DataTable>
        <Pagination pager={pager} total={total} />
      </Card>
      <Banner kind="info" testId="no-effect-note">{t("commdoc.no_effect_note")}</Banner>
    </section>
  );
}

const emptyForm = (docType: string): Form => ({ docType, branchId: "", party: null, currency: "", date: todayIso(), mode: 1, note: "", lines: [{ key: ++rowKey, item: null, unitId: "", quantity: "" }] });
type CdTab = "lines";
/** Field key to tab/control/label for the shared error summary (R4-3); the control ids are the ones of the Field components below. */
const cdRules = (t: (k: string, p?: Record<string, string | number>) => string) => createErrorRules<CdTab>({
  // The document header (type, branch, party, currency, date, mode, note) sits above the tabs (R4-7a): its controls belong to no tab, so the summary links focus them with no tab change.
  tabOrder: ["lines"], fallbackTab: null, lineTab: "lines",
  fields: {
    docType: { tab: null, id: "cd-doctype", label: t("commdoc.type") }, branchId: { tab: null, id: "cd-branch", label: t("commdoc.branch") },
    partyId: { tab: null, id: "cd-party", label: t("commdoc.party") }, currency: { tab: null, id: "cd-currency", label: t("commdoc.currency") },
    documentDate: { tab: null, id: "cd-date", label: t("commdoc.date") }, mode: { tab: null, id: "cd-mode", label: t("commdoc.mode") },
    note: { tab: null, id: "cd-note", label: t("commdoc.note") }, lines: { tab: "lines", id: null, label: t("commdoc.tab.lines") },
  },
  lineColumns: {
    itemId: { id: (i) => `cd-item-${i}`, label: t("commdoc.item") }, unitId: { id: (i) => `cd-unit-${i}`, label: t("commdoc.unit") }, quantity: { id: (i) => `cd-qty-${i}`, label: t("commdoc.quantity") },
  },
  lineLabel: (n) => t("form.error_summary.line", { n }),
});

function DocumentEditor({ editor, types, branches, prec, onClose, onChanged, onSwitch }: {
  editor: Editor; types: string[]; branches: Branch[]; prec: Precision; onClose: () => void; onChanged: (m: string) => void; onSwitch: (id: string) => void;
}) {
  const { t, locale } = useI18n();
  const { format } = useDisplayFormat();
  const auth = useAuth();
  const can = useCan();
  const isNew = editor.mode === "new";
  const linked = useDocumentRoute();
  const [refused, setRefused] = useState(false);
  const [doc, setDoc] = useState<CommercialDocument | null>(null);
  const [loading, setLoading] = useState(!isNew);
  const [form, setForm] = useState<Form>(() => emptyForm(editor.mode === "new" ? editor.docType : ""));
  const [base, setBase] = useState(() => snapshot(form));
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [error, setError] = useState<string | null>(null);
  const [conflict, setConflict] = useState(false);
  const [busy, setBusy] = useState(false);
  const [tab, setTab] = useState<string>(linked ? "history" : "lines");
  const historyActivity = useHistoryActivity(doc, tab === "history");
  const [noteOpen, setNoteOpen] = useState(false);   // the Note is a disclosure: closed until it holds text or an error
  const [dialog, setDialog] = useState<null | "reject" | "cancel">(null);
  const [reason, setReason] = useState("");
  const [reasonError, setReasonError] = useState<string | null>(null);
  const [confirmSubmit, setConfirmSubmit] = useState(false);
  const [key] = useState(newKey);   // one idempotency key per new-draft editor: a retry of the same save never creates a second document
  const [partyNames, setPartyNames] = useState<Map<string, string>>(new Map());
  const [actionNotice, setActionNotice] = useState<string | null>(null);   // what the last workflow action did, shown beside the document (the list shows it too)
  const [approvals, setApprovals] = useState<CommercialApprovals | null>(null);   // the plan of the current revision and its decisions (a submitted document only)

  const load = useCallback(async () => {
    if (editor.mode !== "edit") return;
    try {
      const d = await auth.api.getCommercialDocument(editor.id);
      const items = new Map<string, ItemRef>();
      for (const id of new Set(d.lines.map((l) => l.itemId))) {
        try { items.set(id, await toItemRef(auth.api, await auth.api.getInventoryItem(id))); } catch (e) { if (auth.handleError(e)) return; }
      }
      let party: PartyRef = { id: d.partyId, code: shortId(d.partyId), name: shortId(d.partyId) };
      try { const r = (await auth.api.listPartyRoles(undefined, { ids: [d.partyId] })).items[0]; if (r) party = { id: r.partyId, code: r.partyCode, name: r.partyName }; } catch (e) { if (auth.handleError(e)) return; }
      const f: Form = {
        docType: d.docType, branchId: d.branchId, party, currency: d.currency, date: d.documentDate, mode: d.mode, note: d.note ?? "",
        lines: d.lines.map((l) => ({ key: ++rowKey, item: items.get(l.itemId) ?? { id: l.itemId, code: shortId(l.itemId), nameAr: null, nameEn: null, units: [{ id: l.unitId, code: shortId(l.unitId) }], defaultUnitId: l.unitId }, unitId: l.unitId, quantity: String(l.quantity) })),
      };
      setPartyNames(new Map([[party.id, party.name]])); setNoteOpen((o) => o || f.note !== "");
      let progress: CommercialApprovals | null = null;
      if (d.status === 2) { try { progress = await auth.api.getCommercialApprovals(d.id); } catch (e) { if (auth.handleError(e)) return; } }   // a refusal only hides the progress; the actions stay server-authorized
      setApprovals(progress);
      setDoc(d); setForm(f); setBase(snapshot(f)); setErrors({}); setConflict(false); setLoading(false);
    } catch (e) { if (!auth.handleError(e)) { if (linked && isDocumentUnavailable(e)) setRefused(true); else setError(errorText(t, e, "commdoc.error.")); setLoading(false); } }
  }, [auth.api, auth.handleError, linked, editor, t]);
  useEffect(() => { void load(); }, [load]);
  const noteError = errors.note;
  useEffect(() => { if (noteError) setNoteOpen(true); }, [noteError]);   // an error on the Note opens its disclosure so the summary link can focus it

  const dirty = snapshot(form) !== base;
  useReportUnsaved("commercial-document-form", dirty, t("commdoc.form_section"));
  const status = (doc?.status ?? 1) as CommercialStatus;
  const canEdit = isNew ? can("company.commercialdocs.create") : (status === 1 || status === 3 || status === 4) && can("company.commercialdocs.update");
  // D-066: the approver is never the creator, the last editor or the submitter (the server enforces it; the screen mirrors it to explain the disabled buttons)
  // who may decide NOW (the screen mirrors what it can know; the server stays authoritative for the stage, the role and the independence rule)
  const plan = approvals?.plan ?? [];
  const openStage = plan.find((p) => p.approved < p.required);
  const decidedByMe = !!approvals && approvals.decisions.some((d) => d.approver === auth.user?.id);
  // a role-bound stage is decided (approved OR rejected) only by a holder of its role for the DOCUMENT'S branch: company-wide, or for that very branch
  const stageRoleMissing = !!doc && !!openStage?.roleId && !auth.hasRoleOnBranch(openStage.roleId, doc.branchId);
  const planComplete = plan.length > 0 && !openStage;
  const notEligible: "decided" | "role" | "complete" | null = decidedByMe ? "decided" : planComplete ? "complete" : stageRoleMissing ? "role" : null;
  // Approve and Reject are scoped to the DOCUMENT'S branch on the server (a company-wide grant, or a grant for that very branch): a grant for another branch must not show them.
  const canDecide = !!doc && auth.canOnBranch("company.commercialdocs.approve", doc.branchId);
  const mine = !!doc && [doc.createdBy, doc.lastEditedBy, doc.submittedBy].some((u) => u !== null && u === auth.user?.id);
  const set = <K extends keyof Form>(k: K, v: Form[K]) => setForm((f) => ({ ...f, [k]: v }));
  const activeBranches = branches.filter((b) => b.isActive || b.id === form.branchId);

  function validate(): Record<string, string> {
    const v: Record<string, string> = {};
    if (isNew && !form.docType) v.docType = t("commdoc.field.required");
    if (!form.branchId) v.branchId = t("commdoc.field.required");
    if (!form.party) v.partyId = t("commdoc.field.required");
    if (!/^[A-Za-z]{3}$/.test(form.currency.trim())) v.currency = t("commdoc.field.invalid_currency");
    if (!form.date) v.documentDate = t("commdoc.field.required");
    if (form.lines.length === 0) v.lines = t("commdoc.field.lines_required");
    form.lines.forEach((l, i) => {
      if (!l.item) v[`lines[${i}].itemId`] = t("commdoc.field.required");
      if (!l.unitId) v[`lines[${i}].unitId`] = t("commdoc.field.required");
      if (Number.isNaN(parsePositiveDecimal(l.quantity))) v[`lines[${i}].quantity`] = t("commdoc.field.invalid_quantity");   // Arabic-Indic digits and a decimal separator are accepted; a grouping separator ("1,500") is refused
    });
    return v;
  }
  const rules = cdRules(t);
  const formRef = useRef<HTMLFormElement>(null);
  // The action row is sticky above the workspace footer (shared `useStickyActionBar`): Save/Cancel stay reachable on every tab.
  const { barRef, keepFocusAboveBar } = useStickyActionBar(!loading);
  const [summaryFocus, setSummaryFocus] = useState(0);
  const fixErrors = () => { setError(t("form.fix_errors")); setSummaryFocus((n) => n + 1); };
  const toInput = (): CommercialDocumentInput => ({
    docType: form.docType, branchId: form.branchId, partyId: form.party!.id, currency: form.currency.trim().toUpperCase(), documentDate: form.date, mode: form.mode, note: blankToNull(form.note), idempotencyKey: key,
    lines: form.lines.map((l) => ({ itemId: l.item!.id, unitId: l.unitId, quantity: parsePositiveDecimal(l.quantity) })),
  });

  function showServerError(err: unknown) {
    if (auth.handleError(err)) return;
    if (err instanceof ApiError && err.status === 412) { setConflict(true); return; }
    if (err instanceof ApiError && err.status === 400) {
      const out: Record<string, string> = {};
      for (const f of err.details.fields ?? []) { const k = `commdoc.field.${f.code}`, g = `field.${f.code}`; out[f.field] = t(k) !== k ? t(k) : t(g) !== g ? t(g) : t("field.invalid"); }   // the screen text, else the shared per-field text (e.g. rounding_policy_mismatch), else the generic one
      setErrors(out); fixErrors();
      const first = firstErrorTab(out, rules);
      if (first) setTab(first);
      return;
    }
    setError(errorText(t, err, "commdoc.error."));
  }

  async function save(e: FormEvent) {
    e.preventDefault();
    if (!canEdit) return;
    const v = validate();
    setErrors(v);
    if (Object.keys(v).length > 0) { fixErrors(); const first = firstErrorTab(v, rules); if (first) setTab(first); return; }
    setBusy(true); setError(null); setConflict(false);
    try {
      if (editor.mode === "new") { const d = await auth.api.createCommercialDocument(toInput()); onChanged(t("commdoc.created")); setBase(snapshot(form)); onSwitch(d.id); }
      else { historyActivity.acknowledgeOwnChange(await auth.api.updateCommercialDocument(editor.id, toInput(), doc!.revision)); setBase(snapshot(form)); onChanged(t("commdoc.saved")); await load(); }
    } catch (err) { showServerError(err); } finally { setBusy(false); }
  }

  async function act(run: () => Promise<CommercialDocument>, message: string | ((result: CommercialDocument) => string)) {
    setBusy(true); setError(null); setConflict(false); setDialog(null); setConfirmSubmit(false); setActionNotice(null);
    try { const result = await run(); historyActivity.acknowledgeOwnChange(result); const text = typeof message === "function" ? message(result) : message; onChanged(text); setActionNotice(text); await load(); setReason(""); } catch (err) { showServerError(err); } finally { setBusy(false); }
  }

  if (loading) return <Loading />;
  const invalid = errorTabs(errors, rules);
  const rev = doc?.revision ?? 0;
  const sealed = !!doc && doc.totalGross !== null;
  const tabs: TabItem[] = [
    {
      id: "lines", label: t("commdoc.tab.lines"), invalid: invalid.has("lines"),
      content: (
        <div>
          {errors.lines && <Banner kind="error">{errors.lines}</Banner>}
          <DataTable label={t("commdoc.tab.lines")} className={`commercial-lines${sealed ? " commercial-lines-sealed" : ""}`} wrapClassName="commercial-lines-wrap" density="compact" responsiveRows columns={[
            { key: "line", header: "#" }, { key: "item", header: t("commdoc.item") }, { key: "unit", header: t("commdoc.unit") }, { key: "quantity", header: t("commdoc.quantity") },
            ...(sealed ? [{ key: "net", header: t("commdoc.line_net"), numeric: true }] : []), { key: "actions", header: <span className="visually-hidden">{t("inv.actions")}</span> },
          ]}>
                {form.lines.map((l, i) => (
                  <tr role="row" key={l.key} data-testid={`line-${i}`}>
                    <td role="cell" className="commercial-line-number">{i + 1}</td>
                    <td role="cell" className="cell-m commercial-line-item"><span className="commercial-line-label" aria-hidden="true">{t("commdoc.item")}</span><ItemPicker id={`cd-item-${i}`} item={l.item} disabled={!canEdit} error={errors[`lines[${i}].itemId`]}
                      onPick={(item) => setForm((f) => ({ ...f, lines: f.lines.map((r) => (r.key === l.key ? { ...r, item, unitId: item.defaultUnitId } : r)) }))} /></td>
                    <td role="cell" className="cell-s commercial-line-unit">
                      <span className="commercial-line-label" aria-hidden="true">{t("commdoc.unit")}</span>
                      <Field id={`cd-unit-${i}`} size="S" labelHidden label={t("commdoc.unit")} error={errors[`lines[${i}].unitId`]}>
                        {(aria) => <select {...aria} value={l.unitId} disabled={!canEdit || !l.item} onChange={(e) => setForm((f) => ({ ...f, lines: f.lines.map((r) => (r.key === l.key ? { ...r, unitId: e.target.value } : r)) }))}><option value="">{t("form.select")}</option>{(l.item?.units ?? []).map((u) => <option key={u.id} value={u.id}>{u.code}</option>)}</select>}
                      </Field>
                    </td>
                    <td role="cell" className="commercial-line-quantity" data-expanded-quantity={l.quantity.length > COMPACT_QUANTITY_CHARACTERS || undefined}
                      style={{ "--commercial-quantity-digits": Math.min(l.quantity.length, MAX_VISIBLE_QUANTITY_CHARACTERS) + QUANTITY_GLYPH_ALLOWANCE } as CSSProperties}>
                      <span className="commercial-line-label" aria-hidden="true">{t("commdoc.quantity")}</span>
                      <Field id={`cd-qty-${i}`} size="S" labelHidden label={t("commdoc.quantity")} error={errors[`lines[${i}].quantity`]}>
                        {(aria) => <input {...aria} value={l.quantity} inputMode="decimal" dir="ltr" readOnly={!canEdit} onChange={(e) => setForm((f) => ({ ...f, lines: f.lines.map((r) => (r.key === l.key ? { ...r, quantity: e.target.value } : r)) }))} />}
                      </Field>
                    </td>
                    {sealed && <td role="cell" className="num commercial-line-net"><span className="commercial-line-label" aria-hidden="true">{t("commdoc.line_net")}</span>{showAmount(doc!.lines[i]?.lineNet ?? null, doc!.currency, format, prec, "moneyDecimals", `line-net-${i}`)}</td>}
                    <td role="cell" className="commercial-line-actions">{canEdit && <button type="button" className="commercial-remove-line" aria-label={t("commdoc.remove_line")} title={t("commdoc.remove_line")}
                      onClick={() => setForm((f) => ({ ...f, lines: f.lines.filter((r) => r.key !== l.key) }))}>
                      <span className="commercial-remove-label">{t("commdoc.remove_line")}</span><span className="commercial-remove-icon" aria-hidden="true">×</span>
                    </button>}</td>
                  </tr>
                ))}
          </DataTable>
          {canEdit && <button type="button" onClick={() => setForm((f) => ({ ...f, lines: [...f.lines, { key: ++rowKey, item: null, unitId: "", quantity: "" }] }))}>{t("commdoc.add_line")}</button>}
          <p className="hint">{t("commdoc.lines_hint")}</p>
        </div>
      ),
    },
    ...(doc ? [{
      id: "links", label: t("commdoc.tab.links"),
      content: <LinksPanel doc={doc} canLink={can("company.commercialdocs.update")} canClose={can("company.commercialdocs.close")} />,
    } as TabItem] : []),
    ...(doc ? [{
      id: "history", label: t("commdoc.tab.history"), activityLabel: historyActivity.label,
      content: (
        <>
          <DocumentActivity source="commercial" id={doc.id} revision={doc.revision} active={tab === "history"} />
          <div>
          {doc.status === 2 && approvals && <ApprovalPanel approvals={approvals} myId={auth.user?.id} />}
          <TableViewport label={t("commdoc.tab.history")}>
            <table className="data-table" data-testid="history">
              <caption className="visually-hidden">{t("commdoc.tab.history")}</caption>
              <thead><tr><th scope="col">{t("commdoc.event")}</th><th scope="col">{t("commdoc.event_status")}</th><th scope="col">{t("commdoc.event_at")}</th><th scope="col">{t("commdoc.event_actor")}</th><th scope="col">{t("commdoc.event_reason")}</th></tr></thead>
              <tbody>{doc.events.map((e, i) => <tr key={`${e.revision}-${e.kind}-${i}`}><td>{t(`commdoc.event.${e.kind}`)}</td><td>{t(`commdoc.status.${e.toStatus}`)}</td><td><bdi dir="ltr">{e.atUtc.slice(0, 19).replace("T", " ")}</bdi></td><td><bdi dir="ltr">{shortId(e.actorUserId)}</bdi></td><td><bdi>{e.reason ?? ""}</bdi></td></tr>)}</tbody>
            </table>
          </TableViewport>
          </div>
        </>
      ),
    } as TabItem] : []),
  ];
  // The mode is an irreversible choice until the first approval: its consequence hint stays VISIBLE while it can still be chosen (D-400) and becomes on-demand help once the number locks it.
  const modeLocked = !!doc && doc.officialNumber !== null;
  const branchName = form.branchId ? branchLabel(branches.find((b) => b.id === form.branchId), form.branchId, locale) : "";
  const identity = [form.docType, branchName, form.party?.name, form.currency, form.date, t(`commdoc.mode.${form.mode}`)].filter(Boolean);
  const headerSummary = identity.map((value, i) => <Fragment key={i}>{i > 0 && " · "}<bdi>{value}</bdi></Fragment>);
  const header = (
    <RecordHead label={t("commdoc.header_label")} summary={headerSummary} forceOpen={Object.keys(errors).length > 0} compactInitialHeader={sealed && modeLocked} testId="doc-header">
      <div className="field-row">
        <Field id="cd-doctype" size="M" label={t("commdoc.type")} error={errors.docType} required>
          {(aria) => isNew
            ? <select {...aria} value={form.docType} disabled={!canEdit} onChange={(e) => set("docType", e.target.value)}>{types.map((x) => <option key={x} value={x}>{x}</option>)}</select>
            : <input {...aria} readOnly value={form.docType} dir="ltr" />}
        </Field>
        <Field id="cd-branch" size="M" label={t("commdoc.branch")} error={errors.branchId} required>
          {(aria) => <select {...aria} value={form.branchId} disabled={!canEdit || !isNew} onChange={(e) => set("branchId", e.target.value)}><option value="">{t("form.select")}</option>{activeBranches.map((b) => <option key={b.id} value={b.id}>{branchLabel(b, b.id, locale)}</option>)}</select>}
        </Field>
        <PartyPicker value={form.party} error={errors.partyId} disabled={!canEdit} onPick={(p) => { set("party", p); setPartyNames((m) => new Map(m).set(p.id, p.name)); }} />
        <Field id="cd-currency" size="S" label={t("commdoc.currency")} error={errors.currency} required help={t("commdoc.currency_hint")}>
          {(aria) => <input {...aria} value={form.currency} readOnly={!canEdit} maxLength={3} dir="ltr" autoComplete="off" onChange={(e) => set("currency", e.target.value.toUpperCase())} />}
        </Field>
        <Field id="cd-date" size="S" label={t("commdoc.date")} error={errors.documentDate} required>{(aria) => <DateInput pickerLabel={t("u19adopt.pickDate")} {...aria} value={form.date} readOnly={!canEdit} onChange={(v) => set("date", v)} />}</Field>
        <Field id="cd-mode" size="M" label={t("commdoc.mode")} error={errors.mode} {...(modeLocked ? { help: t("commdoc.mode_hint") } : { hint: t("commdoc.mode_hint") })}>
          {(aria) => <select {...aria} value={form.mode} disabled={!canEdit || modeLocked} onChange={(e) => set("mode", Number(e.target.value) as 1 | 2)}><option value={1}>{t("commdoc.mode.1")}</option><option value={2}>{t("commdoc.mode.2")}</option></select>}
        </Field>
        {doc && (
          <Field id="cd-number" size="S" label={t("commdoc.number")} hint={doc.officialNumber === null ? t("commdoc.not_numbered_yet") : undefined}>{(aria) => <input {...aria} readOnly dir="ltr" value={doc.officialNumber ?? t("commdoc.unnumbered")} />}</Field>
        )}
      </div>
      <div className="record-foot">
        {sealed && doc && (
          <dl className="details" data-testid="seal-meta">
            <div><dt>{t("commdoc.exchange_rate")}</dt><dd><bdi dir="ltr">{doc.exchangeRate === null ? "—" : formatRateText(doc.exchangeRate, format)}</bdi></dd></div>
            {doc.approvedAtUtc && <div><dt>{t("commdoc.approved_at")}</dt><dd><bdi dir="ltr">{doc.approvedAtUtc.slice(0, 19).replace("T", " ")}</bdi></dd></div>}
            {doc.sealedAtUtc && <div><dt>{t("commdoc.sealed_at")}</dt><dd><bdi dir="ltr">{doc.sealedAtUtc.slice(0, 19).replace("T", " ")}</bdi></dd></div>}
          </dl>
        )}
        <RecordNote label={t("commdoc.note")} open={noteOpen} onOpenChange={setNoteOpen}>
          <Field id="cd-note" size="Fluid" label={t("commdoc.note")} labelHidden error={errors.note}>{(aria) => <textarea {...aria} value={form.note} readOnly={!canEdit} rows={2} maxLength={500} onChange={(e) => set("note", e.target.value)} />}</Field>
        </RecordNote>
      </div>
    </RecordHead>
  );
  const activeTab = tabs.some((x) => x.id === tab) ? tab : "lines";

  if (linked && refused) return <LinkedDocumentUnavailable base={linked.base} />;
  return (
    <section aria-labelledby="page-title" data-testid="commercial-editor">
      <PageHeader title={doc ? (doc.officialNumber ?? t("commdoc.unnumbered")) : t("commdoc.new")}
        description={doc ? `${doc.docType} — ${doc.documentDate} — ${partyNames.get(doc.partyId) ?? ""}` : t("commdoc.new_subtitle")}
        actions={doc && <span className={statusChip(status)} data-testid="doc-status">{t(`commdoc.status.${status}`)}</span>} />
      {doc && status === 3 && canEdit && <Banner kind="info" testId="reapproval-note">{t("commdoc.reapproval_note")}</Banner>}
      {!canEdit && !isNew && <Banner kind="info" testId="form-read-only">{t("commdoc.read_only_doc")}</Banner>}
      {conflict && <Banner kind="error" testId="form-conflict">{t("commdoc.error.revision_conflict")} <button type="button" onClick={() => void load()}>{t("form.reload_latest")}</button></Banner>}
      {error && <Banner kind="error" testId="form-error">{error}</Banner>}
      {actionNotice && !error && <Banner kind="success" testId="action-notice">{actionNotice}</Banner>}
      <form onSubmit={save} noValidate ref={formRef} onFocus={keepFocusAboveBar}>
        <ErrorSummary errors={errors} rules={rules} availableTabs={new Set(tabs.filter((x) => !x.disabled).map((x) => x.id))} reveal={setTab} rootRef={formRef} focusToken={summaryFocus} />
        {header}
        {doc && sealed && (
          <section className="jrn-metrics sealed-summary" data-testid="totals" aria-label={t("commdoc.totals")}>
            <span className="hint" data-testid="totals-caption">{t("commdoc.totals")}</span>
            <span className="jrn-metric">{t("commdoc.total_net")}: <b>{showAmount(doc.totalNet, doc.currency, format, prec, "taxMoneyDecimals", "total-net")}</b></span>
            <span className="jrn-metric">{t("commdoc.total_tax")}: <b>{showAmount(doc.totalTax, doc.currency, format, prec, "taxMoneyDecimals", "total-tax")}</b></span>
            <span className="jrn-metric">{t("commdoc.total_gross")}: <b>{showAmount(doc.totalGross, doc.currency, format, prec, "taxMoneyDecimals", "total-gross")}</b></span>
          </section>
        )}
        <Tabs label={t("commdoc.tabs_label")} tabs={tabs} value={activeTab} onChange={setTab} testId="commercial-tabs" initialFocus={linked ? "history" : undefined} />
        <Banner kind="info" testId="no-effect-note">{t("commdoc.no_effect_note")}</Banner>
        <div className="actions jrn-actions" data-testid="commercial-actions" ref={barRef}>
          <button type="button" onClick={onClose}>{t("inv.cancel")}</button>
          {canEdit && <button type="submit" className="primary" disabled={busy}>{busy ? t("loading") : t("inv.save")}</button>}
          {doc && status === 1 && can("company.commercialdocs.submit") && <button type="button" disabled={busy || dirty} title={dirty ? t("commdoc.save_first") : undefined} onClick={() => setConfirmSubmit(true)}>{t("commdoc.submit")}</button>}
          {doc && status === 2 && can("company.commercialdocs.submit") && <button type="button" disabled={busy} onClick={() => void act(() => auth.api.withdrawCommercialDocument(doc.id, rev), t("commdoc.withdrawn"))}>{t("commdoc.withdraw")}</button>}
          {doc && status === 2 && canDecide && !notEligible && <button type="button" className="primary" data-testid="approve" disabled={busy || mine} title={mine ? t("commdoc.self_approval") : undefined}
            onClick={() => void act(() => auth.api.approveCommercialDocument(doc.id, rev), (r) => (r.status === 3 ? t("commdoc.approved") : t("commdoc.decision_recorded")))}>{t("commdoc.approve")}</button>}
          {doc && status === 2 && canDecide && !stageRoleMissing && <button type="button" data-testid="reject" disabled={busy || mine} onClick={() => { setReason(""); setReasonError(null); setDialog("reject"); }}>{t("commdoc.reject")}</button>}
          {doc && status !== 5 && can("company.commercialdocs.cancel") && <button type="button" className="danger" data-testid="cancel-document" disabled={busy} onClick={() => { setReason(""); setReasonError(null); setDialog("cancel"); }}>{t("commdoc.cancel_document")}</button>}
        </div>
        {doc && status === 2 && mine && canDecide && <p className="hint" data-testid="self-approval-note">{t("commdoc.self_approval")}</p>}
        {doc && status === 2 && !mine && canDecide && notEligible && <p className="hint" data-testid="approve-not-eligible">{t(`commdoc.approval.not_eligible.${notEligible}`)}</p>}
      </form>
      {confirmSubmit && doc && <ConfirmDialog title={t("commdoc.submit")} message={t("commdoc.submit_message")} confirmLabel={t("form.confirm")} onCancel={() => setConfirmSubmit(false)} onConfirm={() => void act(() => auth.api.submitCommercialDocument(doc.id, rev), t("commdoc.submitted"))} />}
      {dialog && doc && (
        <ConfirmDialog title={dialog === "reject" ? t("commdoc.reject") : t("commdoc.cancel_document")} message={dialog === "reject" ? t("commdoc.reject_message") : t("commdoc.cancel_message")} confirmLabel={t("form.confirm")}
          onCancel={() => setDialog(null)}
          onConfirm={() => { if (!reason.trim()) { setReasonError(t("commdoc.reason_required")); return; } setReasonError(null); void act(() => (dialog === "reject" ? auth.api.rejectCommercialDocument(doc.id, reason.trim(), rev) : auth.api.cancelCommercialDocument(doc.id, reason.trim(), rev)), t(dialog === "reject" ? "commdoc.rejected" : "commdoc.cancelled")); }}>
          <Field id="cd-reason" size="Fluid" label={t("commdoc.reason")} error={reasonError ?? undefined} required>{(aria) => <textarea {...aria} value={reason} rows={3} maxLength={500} onChange={(e) => { setReason(e.target.value); setReasonError(null); }} />}</Field>
        </ConfirmDialog>
      )}
    </section>
  );
}

type Api = ReturnType<typeof useAuth>["api"];
/** The unit codes of an item come from the units lookup by id (one request, only the ids the item uses). */
async function toItemRef(api: Api, it: InventoryItem): Promise<ItemRef> {
  const ids = [...new Set([it.baseUnitId, it.salesUnitId, it.purchaseUnitId, ...it.alternateUnits.map((u) => u.unitId)].filter((x): x is string => !!x))];
  const codes = new Map((await api.lookupInventoryUnits(ids)).map((u) => [u.id, u.code]));
  return { id: it.id, code: it.code, nameAr: it.nameAr, nameEn: it.nameEn, units: ids.map((id) => ({ id, code: codes.get(id) ?? shortId(id) })), defaultUnitId: it.salesUnitId ?? it.baseUnitId };
}

/** Searches customers and suppliers on the server (the caller needs the party-role view permission, otherwise the lookup is refused and says so). */
function PartyPicker({ value, error, disabled, onPick }: { value: PartyRef | null; error?: string; disabled: boolean; onPick: (p: PartyRef) => void }) {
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
  // The search box is on demand (R4-7b, D-400): a chosen party shows as one line with a Change button; the box is shown while no party is chosen, while the user is changing it, and while the field has an error.
  const [changing, setChanging] = useState(false);
  const changeRef = useRef<HTMLButtonElement>(null);
  const focusAfter = useRef<"search" | "change" | null>(null);
  const showSearch = !disabled && (!value || changing || !!error);
  useEffect(() => {
    if (focusAfter.current === "search") document.getElementById("cd-party")?.focus();
    else if (focusAfter.current === "change") changeRef.current?.focus();
    focusAfter.current = null;
  }, [showSearch]);
  return (
    <div className="field" {...fieldSizeAttrs("L")}>
      {(disabled || value) && <p className="hint" id="cd-party-caption">{t("commdoc.party")}</p>}
      {value && <div data-testid="party-chosen" aria-labelledby={disabled || !showSearch ? "cd-party-caption" : undefined} role={disabled || !showSearch ? "group" : undefined}><bdi dir="ltr">{value.code}</bdi> — <bdi>{value.name}</bdi>
        {!disabled && !showSearch && <> <button type="button" className="record-link-btn" ref={changeRef} data-testid="party-change" onClick={() => { focusAfter.current = "search"; setChanging(true); }}>{t("commdoc.change_party")}</button></>}</div>}
      {showSearch && (
        <Field id="cd-party" label={t("commdoc.select_party")} error={error} required>
          {(aria) => <input {...aria} type="search" value={term} dir="auto" autoComplete="off" onChange={(e) => setTerm(e.target.value)} onKeyDown={(e) => { if (e.key === "Escape" && changing && !error) { e.preventDefault(); setTerm(""); setResults([]); focusAfter.current = "change"; setChanging(false); } }} />}
        </Field>
      )}
      {denied && <p className="hint" data-testid="party-denied">{t("commdoc.party_lookup_denied")}</p>}
      {showSearch && results.length > 0 && (
        <select aria-label={t("commdoc.pick_party")} value="" onChange={(e) => { const r = results.find((x) => x.partyId === e.target.value); if (r) { onPick({ id: r.partyId, code: r.partyCode, name: r.partyName }); setTerm(""); setResults([]); focusAfter.current = "change"; setChanging(false); } }}>
          <option value="">{t("form.select")}</option>
          {results.map((r) => <option key={r.id} value={r.partyId}>{r.partyCode} — {r.partyName}</option>)}
        </select>
      )}
      {disabled && error && <p className="field-error">{error}</p>}
    </div>
  );
}

/** Searches the items on the server (the caller needs the items view permission) and lets the user pick one; the unit codes come from the units lookup by id. */
function ItemPicker({ id, item, disabled, error, onPick }: { id: string; item: ItemRef | null; disabled: boolean; error?: string; onPick: (i: ItemRef) => void }) {
  const { t, locale } = useI18n();
  const auth = useAuth();
  const [term, setTerm] = useState("");
  const [results, setResults] = useState<InventoryItem[]>([]);
  const [denied, setDenied] = useState(false);
  useEffect(() => {
    if (!term.trim()) { setResults([]); return; }
    const h = setTimeout(() => {
      void auth.api.listInventoryItems({ search: term.trim(), active: true, limit: 20 }).then((r) => { setDenied(false); setResults(r.items); })
        .catch((e) => { if (e instanceof ApiError && e.status === 403) setDenied(true); setResults([]); });
    }, 250);
    return () => clearTimeout(h);
  }, [term, auth.api]);
  return (
    <div>
      {item && <div><bdi dir="ltr">{item.code}</bdi> — <bdi>{invName(item, locale)}</bdi></div>}
      {!disabled && (
        <Field id={id} size="M" labelHidden label={t("commdoc.find_item")} error={error}>
          {(aria) => <input {...aria} type="search" value={term} placeholder={t("commdoc.find_item")} dir="auto" autoComplete="off" onChange={(e) => setTerm(e.target.value)} />}
        </Field>
      )}
      {denied && <p className="hint" data-testid="item-denied">{t("commdoc.item_lookup_denied")}</p>}
      {!disabled && results.length > 0 && (
        <select aria-label={t("commdoc.pick_item")} value="" onChange={(e) => { const it = results.find((r) => r.id === e.target.value); if (it) { void toItemRef(auth.api, it).then(onPick); setTerm(""); setResults([]); } }}>
          <option value="">{t("form.select")}</option>
          {results.map((r) => <option key={r.id} value={r.id}>{r.code} — {invName(r, locale)}</option>)}
        </select>
      )}
      {disabled && error && <p className="field-error">{error}</p>}
    </div>
  );
}

/**
 * The approval progress of a SUBMITTED document (S5a): the stages of the plan in order with the decisions counted per stage, the current stage, and the decisions cast so far (who and when). An empty plan says that no
 * policy matches and the single independent approval applies. Read-only: the server decides every stage, role and independence rule.
 */
function ApprovalPanel({ approvals, myId }: { approvals: CommercialApprovals; myId: string | undefined }) {
  const { t } = useI18n();
  const open = approvals.plan.find((p) => p.approved < p.required);
  return (
    <Card title={t("commdoc.approval.title")} hint={approvals.plan.length === 0 ? undefined : t("commdoc.approval.hint")}>
      {approvals.plan.length === 0 ? <p data-testid="approval-no-plan">{t("commdoc.approval.no_plan")}</p> : (
        <TableViewport label={t("commdoc.approval.title")}>
          <table className="data-table" data-testid="approval-plan">
            <caption className="visually-hidden">{t("commdoc.approval.title")}</caption>
            <thead><tr><th scope="col">{t("commdoc.approval.stage")}</th><th scope="col">{t("commdoc.approval.role")}</th><th scope="col">{t("commdoc.approval.progress")}</th><th scope="col">{t("commdoc.approval.state")}</th></tr></thead>
            <tbody>
              {approvals.plan.map((p) => (
                <tr key={p.stage} data-testid={`stage-${p.stage}`} aria-current={open?.stage === p.stage ? "step" : undefined}>
                  <td>{p.stage}</td><td>{p.roleId ? <bdi dir="ltr">{p.roleId.slice(0, 8)}</bdi> : t("commdoc.approval.any_role")}</td>
                  <td className="num"><bdi dir="ltr">{p.approved} / {p.required}</bdi></td>
                  <td><span className={`chip ${p.approved >= p.required ? "chip-ok" : open?.stage === p.stage ? "" : "chip-off"}`}>{p.approved >= p.required ? t("commdoc.approval.done") : open?.stage === p.stage ? t("commdoc.approval.current") : t("commdoc.approval.waiting")}</span></td>
                </tr>
              ))}
            </tbody>
          </table>
        </TableViewport>
      )}
      {approvals.decisions.length > 0 && (
        <TableViewport label={t("commdoc.approval.decisions")}>
          <table className="data-table" data-testid="approval-decisions">
            <caption className="visually-hidden">{t("commdoc.approval.decisions")}</caption>
            <thead><tr><th scope="col">{t("commdoc.approval.stage")}</th><th scope="col">{t("commdoc.approval.by")}</th><th scope="col">{t("commdoc.event_at")}</th></tr></thead>
            <tbody>{approvals.decisions.map((d) => <tr key={d.id}><td>{d.stage}</td><td><bdi dir="ltr">{d.approver === myId ? t("commdoc.approval.you") : d.approver.slice(0, 8)}</bdi></td><td><bdi dir="ltr">{d.decidedAtUtc.slice(0, 19).replace("T", " ")}</bdi></td></tr>)}</tbody>
          </table>
        </TableViewport>
      )}
    </Card>
  );
}

const LINK_KINDS: DocumentLinkKind[] = [1, 2, 3, 4];
const SOURCE_PAGE = 50;   // one bounded page of source candidates; the picker says when more match and the user refines the number search
/** The server field of a refusal to the form field that shows it (the target document is this one, so its refusal is shown on the source). */
const LINK_FIELD: Record<string, string> = { fromDocumentId: "fromDocumentId", toDocumentId: "fromDocumentId", fromLineNo: "fromLineNo", toLineNo: "toLineNo", kind: "kind", quantity: "quantity", idempotencyKey: "quantity" };

/**
 * The Links tab (Phase 3.13 S2 API, S6 screen): the derived line quantities (ordered, fulfilled, invoiced, returned, computed by the server from the links), the links of this document in both directions and, for an APPROVED
 * document and a user who may update it, a form that links a line of another approved document (the SOURCE) to a line of THIS document (the TARGET: the server authorizes on the target's branch). The form never sends a
 * creator, a total or a price. One idempotency key belongs to one form attempt: a retry of the same submit replays the same link, and a new key starts after a success. Every refusal is translated; in production no
 * type pair is registered yet, so the server refuses with `link_not_allowed` and the empty state explains that links appear when linkable types are activated. Links are append-only: there is no remove button.
 */
function LinksPanel({ doc, canLink, canClose }: { doc: CommercialDocument; canLink: boolean; canClose: boolean }) {
  const { t } = useI18n();
  const auth = useAuth();
  const approved = doc.status === 3;
  const [links, setLinks] = useState<DocumentLink[] | null>(null);
  const [quantities, setQuantities] = useState<LineQuantity[]>([]);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [pairs, setPairs] = useState<CommercialLinkPair[] | null>(null);
  const [names, setNames] = useState<Map<string, string>>(new Map());   // the numbers of the documents the source picker has shown (for the links table)
  const [sourceId, setSourceId] = useState("");
  const [source, setSource] = useState<CommercialDocument | null>(null);
  const [sourceLine, setSourceLine] = useState("");
  const [targetLine, setTargetLine] = useState("");
  const [kind, setKind] = useState<DocumentLinkKind | 0>(0);
  const [quantity, setQuantity] = useState("");
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  // ONE idempotency key per payload: it is kept only while the payload stays exactly the same (a retry replays it) and rotates as soon as any field changes, after a success and after a reuse refusal
  const attempt = useRef({ sig: "", key: newKey() });

  const reload = useCallback(async () => {
    if (!approved) { setLinks([]); return; }
    try {
      const [l, q] = await Promise.all([auth.api.listDocumentLinks(doc.id), auth.api.getLineQuantities(doc.id)]);
      setLinks(l); setQuantities(q); setLoadError(null);
    } catch (e) { if (!auth.handleError(e)) setLoadError(errorText(t, e, "commdoc.links.error.")); setLinks([]); }
  }, [auth.api, auth.handleError, doc.id, approved, t]);
  useEffect(() => { void reload(); }, [reload]);

  // the registered link pairs decide whether this document can be a link TARGET at all (production registers none, so the form is hidden and the empty state is shown)
  useEffect(() => {
    if (!approved || !canLink) return;
    void auth.api.listCommercialLinkPairs().then(setPairs).catch((e) => { if (!auth.handleError(e)) setPairs([]); });
  }, [auth.api, auth.handleError, approved, canLink]);
  const targetPairs = (pairs ?? []).filter((p) => p.target === doc.docType);
  const kinds = [...new Set(targetPairs.map((p) => p.kind))].sort();
  const sourceTypes = new Set(targetPairs.filter((p) => p.kind === kind).map((p) => p.source));

  /**
   * One bounded page of source candidates for the search text. EVERY filter runs on the server before paging (status, branch, the party and the currency of this document, the registered source type, and the number search),
   * so the page and its total are exact and an older approved source is reached by searching its number. A kind may have several registered source types: one query per type, merged newest first.
   */
  async function loadSources(search: string): Promise<PickerPage<CommercialDocument>> {
    const pages = await Promise.all([...sourceTypes].map((type) => auth.api.searchCommercialDocuments({ status: 3, branchId: doc.branchId, partyId: doc.partyId, currency: doc.currency, docType: type, search: search || undefined, limit: SOURCE_PAGE })));
    const items = pages.flatMap((p) => p.documents).filter((d) => d.id !== doc.id).sort((x, y) => y.createdAtUtc.localeCompare(x.createdAtUtc)).slice(0, SOURCE_PAGE);
    setNames((m) => { const next = new Map(m); for (const d of items) if (d.officialNumber) next.set(d.id, d.officialNumber); return next; });
    const selfMatches = sourceTypes.has(doc.docType) && (!search || (doc.officialNumber ?? "").toLowerCase().includes(search.toLowerCase()));   // this document is never its own source
    return { items, total: pages.reduce((n, p) => n + p.total, 0) - (selfMatches ? 1 : 0) };
  }

  async function chooseSource(id: string) {
    setSourceId(id); setSource(null); setSourceLine(""); setErrors({}); setError(null);
    if (!id) return;
    try { setSource(await auth.api.getCommercialDocument(id)); } catch (e) { if (!auth.handleError(e)) setError(errorText(t, e, "commdoc.links.error.")); }
  }

  async function create() {
    const v: Record<string, string> = {};
    if (!kind) v.kind = t("commdoc.links.field.required");
    if (!sourceId) v.fromDocumentId = t("commdoc.links.field.required");
    if (!sourceLine) v.fromLineNo = t("commdoc.links.field.required");
    if (!targetLine) v.toLineNo = t("commdoc.links.field.required");
    if (Number.isNaN(parsePositiveDecimal(quantity))) v.quantity = t("commdoc.field.invalid_quantity");
    setErrors(v);
    if (Object.keys(v).length > 0) { setError(t("commdoc.links.fix")); return; }
    setBusy(true); setError(null); setNotice(null);
    const payload = { fromDocumentId: sourceId, fromLineNo: Number(sourceLine), toDocumentId: doc.id, toLineNo: Number(targetLine), kind: kind as DocumentLinkKind, quantity: parsePositiveDecimal(quantity) };
    const sig = JSON.stringify(payload);
    if (attempt.current.sig !== sig) attempt.current = { sig, key: newKey() };   // another payload is another attempt: never reuse a key for it
    try {
      await auth.api.createDocumentLink({ ...payload, idempotencyKey: attempt.current.key });
      attempt.current = { sig: "", key: newKey() }; setNotice(t("commdoc.links.created")); setQuantity(""); setErrors({});
      await reload();
    } catch (err) {
      if (auth.handleError(err)) return;
      if (err instanceof ApiError && err.code === "idempotency_key_reused") {
        // the key already belongs to a link with another payload (a lost response, then an edit): that link exists, so start a new attempt and show what is there now
        attempt.current = { sig: "", key: newKey() };
        setError(errorText(t, err, "commdoc.links.error.")); await reload();
        return;
      }
      if (err instanceof ApiError && err.status === 400) {
        const out: Record<string, string> = {};
        for (const f of err.details.fields ?? []) { const k = `commdoc.links.field.${f.code}`; out[LINK_FIELD[f.field] ?? "quantity"] = t(k) === k ? t("field.invalid") : t(k); }
        setErrors(out); setError(t("commdoc.links.fix"));
      } else setError(errorText(t, err, "commdoc.links.error."));
    } finally { setBusy(false); }
  }

  const lineOf = (d: CommercialDocument | null, no: string) => d?.lines.find((l) => String(l.lineNo) === no);
  const clean = (e: Record<string, string>, k: string) => (e[k] ? e[k] : undefined);
  const otherLabel = (l: DocumentLink) => { const id = l.toDocumentId === doc.id ? l.fromDocumentId : l.toDocumentId; return names.get(id) ?? shortId(id); };
  return (
    <div data-testid="links-panel">
      <p className="hint">{t("commdoc.links.intro")}</p>
      {loadError && <Banner kind="error" testId="links-load-error">{loadError}</Banner>}
      {!approved && <Banner kind="info" testId="links-not-approved">{t("commdoc.links.not_approved")}</Banner>}
      {approved && (
        <Card title={t("commdoc.links.quantities")}>
          <TableViewport label={t("commdoc.links.quantities")}>
            <table className="data-table" data-testid="line-quantities">
              <caption className="visually-hidden">{t("commdoc.links.quantities")}</caption>
              <thead><tr><th scope="col">#</th><th scope="col">{t("commdoc.links.ordered")}</th><th scope="col">{t("commdoc.links.fulfilled")}</th><th scope="col">{t("commdoc.links.invoiced")}</th><th scope="col">{t("commdoc.links.returned")}</th><th scope="col">{t("commdoc.links.remaining")}</th></tr></thead>
              <tbody>{quantities.map((q) => <tr key={q.lineNo} data-testid={`qty-${q.lineNo}`}><td>{q.lineNo}</td><td className="num"><bdi dir="ltr">{q.ordered}</bdi></td><td className="num"><bdi dir="ltr">{q.fulfilled}</bdi></td><td className="num"><bdi dir="ltr">{q.invoiced}</bdi></td><td className="num"><bdi dir="ltr">{q.returned}</bdi></td><td className="num"><bdi dir="ltr">{q.remainingToFulfil}</bdi></td></tr>)}</tbody>
            </table>
          </TableViewport>
        </Card>
      )}
      {approved && <ShortClosePanel doc={doc} quantities={quantities} canClose={canClose} onClosed={reload} />}
      <Card title={t("commdoc.links.list")}>
        <TableViewport label={t("commdoc.links.list")}>
          <table className="data-table" data-testid="links-table">
            <caption className="visually-hidden">{t("commdoc.links.list")}</caption>
            <thead><tr><th scope="col">{t("commdoc.links.direction")}</th><th scope="col">{t("commdoc.links.other")}</th><th scope="col">{t("commdoc.links.line")}</th><th scope="col">{t("commdoc.links.kind")}</th><th scope="col">{t("commdoc.links.quantity")}</th><th scope="col">{t("commdoc.links.at")}</th></tr></thead>
            <tbody>
              {links !== null && links.length === 0 && <tr><td colSpan={6} data-testid="links-empty">{t("commdoc.links.none")} {t("commdoc.links.none_hint")}</td></tr>}
              {(links ?? []).map((l) => {
                const outgoing = l.fromDocumentId === doc.id;
                return (
                  <tr key={l.id} data-testid={`link-${l.id}`}>
                    <td>{outgoing ? t("commdoc.links.out") : t("commdoc.links.in")}</td><td><bdi dir="ltr">{otherLabel(l)}</bdi></td>
                    <td><bdi dir="ltr">{outgoing ? `${l.fromLineNo} → ${l.toLineNo}` : `${l.toLineNo} ← ${l.fromLineNo}`}</bdi></td><td>{t(`commdoc.links.kind.${l.kind}`)}</td>
                    <td className="num"><bdi dir="ltr">{l.quantity}</bdi></td><td><bdi dir="ltr">{l.createdAtUtc.slice(0, 19).replace("T", " ")}</bdi></td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </TableViewport>
      </Card>
      {approved && canLink && pairs !== null && targetPairs.length === 0 && <Banner kind="info" testId="no-link-pairs">{t("commdoc.links.no_pairs")}</Banner>}
      {approved && canLink && targetPairs.length > 0 && (
        <Card title={t("commdoc.links.create")} hint={t("commdoc.links.create_hint")}>
          {notice && <Banner kind="success" testId="link-created">{notice}</Banner>}
          {error && <Banner kind="error" testId="link-error">{error}</Banner>}
          <div className="fields">
            <div className={`field${errors.fromDocumentId ? " field-invalid" : ""}`} data-testid="cl-source-picker" {...fieldSizeAttrs("M")}>
              <label htmlFor="cl-source-list">{t("commdoc.links.source")}<span aria-hidden="true" className="required"> *</span></label>
              <SearchPicker id="cl-source-list" label={t("commdoc.links.source")} value={sourceId} onChange={(id) => void chooseSource(id)} load={loadSources} getId={(c: CommercialDocument) => c.id}
                getLabel={(c) => `\u2068${c.officialNumber ?? shortId(c.id)}\u2069 — \u2068${c.docType}\u2069`} noneLabel={t("form.select")} reloadKey={kind} disabled={!kind} invalid={!!errors.fromDocumentId} required />
              {errors.fromDocumentId && <p className="field-error">{errors.fromDocumentId}</p>}
            </div>
            <Field id="cl-source-line" size="S" label={t("commdoc.links.source_line")} error={clean(errors, "fromLineNo")} required>
              {(aria) => <select {...aria} value={sourceLine} disabled={!source} onChange={(e) => setSourceLine(e.target.value)}><option value="">{t("form.select")}</option>{(source?.lines ?? []).map((l) => <option key={l.lineNo} value={l.lineNo}>#{l.lineNo} — {l.quantity}</option>)}</select>}
            </Field>
            <Field id="cl-target-line" size="S" label={t("commdoc.links.target_line")} error={clean(errors, "toLineNo")} required>
              {(aria) => <select {...aria} value={targetLine} onChange={(e) => setTargetLine(e.target.value)}><option value="">{t("form.select")}</option>{doc.lines.map((l) => <option key={l.lineNo} value={l.lineNo}>#{l.lineNo} — {l.quantity}</option>)}</select>}
            </Field>
            <Field id="cl-kind" size="M" label={t("commdoc.links.kind")} error={clean(errors, "kind")} required>
              {(aria) => <select {...aria} value={kind} onChange={(e) => { setKind(Number(e.target.value) as DocumentLinkKind | 0); setSourceId(""); setSource(null); setSourceLine(""); }}><option value={0}>{t("form.select")}</option>{LINK_KINDS.filter((k) => kinds.includes(k)).map((k) => <option key={k} value={k}>{t(`commdoc.links.kind.${k}`)}</option>)}</select>}
            </Field>
            <Field id="cl-quantity" size="S" label={t("commdoc.links.quantity")} error={clean(errors, "quantity")} required>
              {(aria) => <input {...aria} value={quantity} inputMode="decimal" dir="ltr" autoComplete="off" onChange={(e) => setQuantity(e.target.value)} onKeyDown={(e) => { if (e.key === "Enter") e.preventDefault(); }} />}
            </Field>
          </div>
          {lineOf(source, sourceLine) && <p className="hint" data-testid="source-line-hint">{t("commdoc.links.ordered")}: <bdi dir="ltr">{lineOf(source, sourceLine)!.quantity}</bdi></p>}
          <div className="actions"><button type="button" className="primary" data-testid="create-link" disabled={busy} onClick={() => void create()}>{busy ? t("loading") : t("commdoc.links.submit")}</button></div>
        </Card>
      )}
    </div>
  );
}

/**
 * The short close (Phase 3.13, owner decision D-201), inside the Links tab of an APPROVED document: what was closed short and what is still open on every line (derived by the server), the short-close operations with
 * their reasons (append-only: no edit, no remove), and, for a user who holds `company.commercialdocs.close`, ONE action that closes the whole open remainder with a mandatory reason. The action is offered only when the
 * server's registry names this document type closable (production names none yet), something was already fulfilled or invoiced, and something is still open; the server and PostgreSQL enforce all of it again. It sends
 * no creator, no quantity and no document id in the body, the revision as If-Match and one idempotency key per reason (a retry of the same request replays the same operation). Nothing is delivered, invoiced, moved in
 * stock or posted by a close.
 */
function ShortClosePanel({ doc, quantities, canClose, onClosed }: { doc: CommercialDocument; quantities: LineQuantity[]; canClose: boolean; onClosed: () => Promise<void> }) {
  const { t } = useI18n();
  const auth = useAuth();
  const [closes, setCloses] = useState<ShortClose[] | null>(null);
  const [types, setTypes] = useState<string[] | null>(null);
  const [dialog, setDialog] = useState(false);
  const [reason, setReason] = useState("");
  const [reasonError, setReasonError] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const attempt = useRef({ sig: "", key: newKey() });

  const reload = useCallback(async () => {
    try { setCloses(await auth.api.listShortCloses(doc.id)); } catch (e) { if (!auth.handleError(e)) setError(errorText(t, e, "commdoc.close.error.")); setCloses([]); }
  }, [auth.api, auth.handleError, doc.id, t]);
  useEffect(() => { void reload(); }, [reload]);
  useEffect(() => {
    if (!canClose) return;
    void auth.api.listShortCloseTypes().then(setTypes).catch((e) => { if (!auth.handleError(e)) setTypes([]); });
  }, [auth.api, auth.handleError, canClose]);

  const closable = (types ?? []).includes(doc.docType);
  const partlyFulfilled = quantities.some((q) => q.fulfilled > 0 || q.invoiced > 0);
  const open = quantities.reduce((n, q) => n + (q.open ?? 0), 0);
  const offered = canClose && closable && partlyFulfilled && open > 0;

  async function close() {
    const text = reason.trim();
    if (!text) { setReasonError(t("commdoc.reason_required")); return; }
    setReasonError(null); setBusy(true); setError(null); setNotice(null);
    if (attempt.current.sig !== text) attempt.current = { sig: text, key: newKey() };   // another reason is another request: never reuse a key for it
    try {
      await auth.api.shortCloseDocument(doc.id, { reason: text, idempotencyKey: attempt.current.key }, doc.revision);
      attempt.current = { sig: "", key: newKey() }; setDialog(false); setReason(""); setNotice(t("commdoc.close.done"));
      await Promise.all([reload(), onClosed()]);
    } catch (err) {
      if (auth.handleError(err)) return;
      if (err instanceof ApiError && err.code === "idempotency_key_reused") attempt.current = { sig: "", key: newKey() };
      setDialog(false); setError(errorText(t, err, "commdoc.close.error."));
      await Promise.all([reload(), onClosed()]);   // show what is there now (another user may have closed or linked meanwhile)
    } finally { setBusy(false); }
  }

  return (
    <Card title={t("commdoc.close.title")} hint={t("commdoc.close.intro")}>
      <div data-testid="short-close-panel">
        {notice && <Banner kind="success" testId="short-close-done">{notice}</Banner>}
        {error && <Banner kind="error" testId="short-close-error">{error}</Banner>}
        <TableViewport label={t("commdoc.close.title")}>
          <table className="data-table" data-testid="short-close-quantities">
            <caption className="visually-hidden">{t("commdoc.close.title")}</caption>
            <thead><tr><th scope="col">#</th><th scope="col">{t("commdoc.close.closed")}</th><th scope="col">{t("commdoc.close.open")}</th></tr></thead>
            <tbody>{quantities.map((q) => <tr key={q.lineNo} data-testid={`open-${q.lineNo}`}><td>{q.lineNo}</td><td className="num"><bdi dir="ltr">{q.shortClosed ?? 0}</bdi></td><td className="num"><bdi dir="ltr">{q.open ?? 0}</bdi></td></tr>)}</tbody>
          </table>
        </TableViewport>
        <TableViewport label={t("commdoc.close.list")}>
          <table className="data-table" data-testid="short-closes">
            <caption className="visually-hidden">{t("commdoc.close.list")}</caption>
            <thead><tr><th scope="col">{t("commdoc.close.at")}</th><th scope="col">{t("commdoc.close.by")}</th><th scope="col">{t("commdoc.reason")}</th><th scope="col">{t("commdoc.close.lines")}</th></tr></thead>
            <tbody>
              {closes !== null && closes.length === 0 && <tr><td colSpan={4} data-testid="short-closes-empty">{t("commdoc.close.none")}</td></tr>}
              {(closes ?? []).map((c) => (
                <tr key={c.operationId} data-testid={`short-close-${c.operationId}`}>
                  <td><bdi dir="ltr">{c.createdAtUtc.slice(0, 19).replace("T", " ")}</bdi></td><td><bdi dir="ltr">{shortId(c.createdBy)}</bdi></td><td><bdi>{c.reason}</bdi></td>
                  <td><bdi dir="ltr">{c.lines.map((l) => `#${l.lineNo}: ${l.quantity}`).join(", ")}</bdi></td>
                </tr>
              ))}
            </tbody>
          </table>
        </TableViewport>
        {canClose && types !== null && !closable && <Banner kind="info" testId="short-close-no-type">{t("commdoc.close.no_type")}</Banner>}
        {canClose && closable && !partlyFulfilled && <Banner kind="info" testId="short-close-not-partial">{t("commdoc.close.not_partial")}</Banner>}
        {canClose && closable && partlyFulfilled && open <= 0 && <Banner kind="info" testId="short-close-nothing">{t("commdoc.close.nothing")}</Banner>}
        {offered && <div className="actions"><button type="button" className="danger" data-testid="short-close" disabled={busy} onClick={() => { setReason(""); setReasonError(null); setDialog(true); }}>{t("commdoc.close.action")}</button></div>}
        {dialog && (
          <ConfirmDialog idPrefix="sc-" title={t("commdoc.close.action")} message={t("commdoc.close.message")} confirmLabel={t("form.confirm")} confirmDisabled={busy} onCancel={() => setDialog(false)} onConfirm={() => void close()}>
            <Field id="sc-reason" size="Fluid" label={t("commdoc.reason")} error={reasonError ?? undefined} required>{(aria) => <textarea {...aria} value={reason} rows={3} maxLength={500} onChange={(e) => { setReason(e.target.value); setReasonError(null); }} />}</Field>
          </ConfirmDialog>
        )}
      </div>
    </Card>
  );
}
