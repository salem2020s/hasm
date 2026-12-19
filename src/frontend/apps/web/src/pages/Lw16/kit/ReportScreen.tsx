import { ApiError } from "@hasm/api-client";
import { DataTable, DateInput, Field, Pagination, useI18n, usePagination, type DataTableColumn } from "@hasm/ui";
import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { BackButton } from "../../../navHistory";
import { Banner, PageHeader, saveBlob } from "../../../components";
import { EntityPicker, hasLookup, useEntityLookups } from "./EntityPicker";
import { buildQuery, classify, emptyValues, invalidDates, missingRequired, type FilterDef, type FilterValues, type ReportSpec, type ReportTransport, type SummaryItem } from "./reportSpec";

/**
 * LW-M16 declarative read-only report screen (one vertical slice per contract, all states of DS-00 section 3). The server decides everything: the screen sends the filters it was given,
 * renders what comes back and maps refusals to states (forbidden, gated 501/409, validation fields, export admission). No money, status or permission logic lives here.
 * The transport is injected (mock in tests; Cloud wires the authenticated client: see CLOUD-REQUESTS.md). Nothing here edits a shared package.
 */
export interface ReportScreenProps<Resp, Row> {
  spec: ReportSpec<Resp, Row>;
  transport: ReportTransport;
  /** Optional capability probe for display only (the server still decides); a screen the user cannot open at all shows the forbidden state without a request. */
  can?: (permission: string) => boolean;
  /** Test seam for the download; defaults to the shared browser or webview saver. */
  save?: (blob: Blob, name: string) => void;
  /** Initial filter values (a deep link or a test). */
  initial?: FilterValues;
  /** The screen sits inside a page that already owns the H1 (a tabbed page: page title first, then the shared Tabs): this screen's title is then an H2 of the tab panel (Q-L39, QL34-M2). */
  embedded?: boolean;
}

type Phase<Resp> = { state: "idle" } | { state: "loading" } | { state: "ready"; data: Resp } | { state: "failed"; error: unknown };

export function ReportScreen<Resp, Row>({ spec, transport, can, save = saveBlob, initial, embedded = false }: ReportScreenProps<Resp, Row>) {
  const { t, locale } = useI18n();
  const [draft, setDraft] = useState<FilterValues>(() => ({ ...emptyValues(spec.filters), ...initial }));
  const [applied, setApplied] = useState<FilterValues | null>(() => (spec.autoRun === false || missingRequired(spec.filters, { ...emptyValues(spec.filters), ...initial }).length > 0 ? null : { ...emptyValues(spec.filters), ...initial }));
  const [clientErrors, setClientErrors] = useState<string[]>([]);
  const [dateErrors, setDateErrors] = useState<Record<string, string>>({});
  const [phase, setPhase] = useState<Phase<Resp>>({ state: "idle" });
  const [attempt, setAttempt] = useState(0);
  const [exportState, setExportState] = useState<{ kind: "busy" | "done" | "error"; key?: string } | null>(null);
  const pager = usePagination([applied]);
  const forbiddenUpfront = spec.permission !== undefined && can !== undefined && !can(spec.permission);
  const paged = spec.paging !== undefined;
  const offset = paged ? pager.offset : 0;
  const limit = paged ? pager.limit : 0;

  const path = useMemo(() => (applied && !spec.exportOnly ? buildQuery(spec, applied, paged ? { offset, limit } : undefined) : null), [spec, applied, paged, offset, limit]);
  const live = useRef(0);
  useEffect(() => {
    if (path === null || forbiddenUpfront) { setPhase({ state: "idle" }); return; }
    const token = ++live.current;
    setPhase({ state: "loading" });
    transport.getJson<Resp>(path).then(
      (data) => { if (live.current === token) setPhase({ state: "ready", data }); },
      (error: unknown) => { if (live.current === token) setPhase({ state: "failed", error }); },
    );
    return () => { live.current += 1; };
  }, [transport, path, attempt, forbiddenUpfront]);

  const retry = useCallback(() => setAttempt((n) => n + 1), []);
  const apply = () => {
    const missing = missingRequired(spec.filters, draft);
    setClientErrors(missing);
    const bad = invalidDates(spec.filters, draft);
    setDateErrors(bad);
    if (missing.length > 0 || Object.keys(bad).length > 0) return;
    pager.reset();
    setApplied({ ...draft });
    setAttempt((n) => n + 1);
  };
  const clear = () => { const blank = emptyValues(spec.filters); setDraft(blank); setClientErrors([]); setDateErrors({}); setApplied(spec.autoRun === false || missingRequired(spec.filters, blank).length > 0 ? null : blank); pager.reset(); };

  const failure = phase.state === "failed" ? classify(phase.error) : null;
  const fieldErr: Record<string, string> = failure?.kind === "validation"
    ? Object.fromEntries(Object.entries(failure.fields).map(([field, code]) => [field, t(`lwb1.field.${code}`) !== `lwb1.field.${code}` ? t(`lwb1.field.${code}`) : t("lwb1.field.invalid")]))
    : {};
  const title = t(spec.titleKey);

  async function exportAs(format: "csv" | "xlsx" | "pdf") {
    if (!spec.exports || !transport.download) return;
    const source = spec.exportOnly ? draft : applied;
    if (!source) return;
    const missing = missingRequired(spec.filters, source);
    setClientErrors(missing);
    const bad = invalidDates(spec.filters, source);
    setDateErrors(bad);
    if (missing.length > 0 || Object.keys(bad).length > 0) return;
    const exportPath = buildQuery(spec, source, undefined, { path: spec.exports.path ?? spec.path, format, lang: locale });
    setExportState({ kind: "busy", key: format });
    try {
      const blob = await transport.download(exportPath);
      save(blob, `${spec.id}.${format}`);
      setExportState({ kind: "done", key: format });
    } catch (error) {
      const f = classify(error);
      setExportState({ kind: "error", key: f.kind === "export" || f.kind === "forbidden" || f.kind === "gated" ? f.code : "export_failed" });
    }
  }

  const Head = ({ description }: { description?: string }) => embedded
    ? <div className="report-subhead"><h2 className="card-title">{title}</h2>{description && <p className="page-description">{description}</p>}</div>
    : <PageHeader title={title} description={description} actions={<BackButton fallback="/accounting/report-center" />} />;
  if (forbiddenUpfront || failure?.kind === "forbidden") return <section aria-label={title} data-testid={`${spec.id}-forbidden`}><Head /><Banner kind="error"><p>{t("lwb1.state.forbidden")}</p></Banner></section>;
  if (failure?.kind === "gated") return <section aria-label={title} data-testid={`${spec.id}-gated`}><Head description={spec.descriptionKey ? t(spec.descriptionKey) : undefined} />
    <Banner kind="warning" testId={`${spec.id}-gated-state`}><p><strong>{t("lwb1.state.gated")}</strong></p><p>{gatedText(t, failure.code)}</p></Banner></section>;

  const data = phase.state === "ready" ? phase.data : undefined;
  const rows = data ? spec.rowsOf(data) : [];
  const total = data && spec.totalOf ? spec.totalOf(data) : rows.length;
  const columns: DataTableColumn[] = spec.columns.map((c) => ({ key: c.key, header: t(c.headerKey), numeric: c.numeric }));
  const summary: SummaryItem[] = data && spec.summaryOf ? spec.summaryOf(data) : [];
  const notices = data && spec.noticesOf ? spec.noticesOf(data) : [];
  const extra = data && spec.extraTablesOf ? spec.extraTablesOf(data, { t, locale }) : [];

  return <section aria-label={embedded ? title : undefined} aria-labelledby={embedded ? undefined : "page-title"} data-testid={spec.id}>
    <Head description={spec.descriptionKey ? t(spec.descriptionKey) : undefined} />
    {spec.preludeKey && <p className="hint" role="note" data-testid={`${spec.id}-prelude`}>{t(spec.preludeKey)}</p>}
    <form className="report-filters" aria-label={`${title} · ${t("lwb1.filters")}`} onSubmit={(event) => { event.preventDefault(); apply(); }} noValidate>
      <div className="field-row">{spec.filters.map((f) => <FilterField key={f.key} spec={spec} def={f} value={draft[f.key] ?? ""} error={clientErrors.includes(f.key) ? t("lwb1.field.required") : dateErrors[f.key] ? t(dateErrors[f.key]!) : fieldErr[f.key]} onChange={(v) => setDraft((d) => ({ ...d, [f.key]: v }))} />)}</div>
      <div className="actions">
        <button type="submit" className="primary">{t("lwb1.run")}</button>
        <button type="button" className="ghost" onClick={clear}>{t("lwb1.clear")}</button>
        {spec.exports && transport.download && (spec.exportOnly || applied) && spec.exports.formats.map((f) => <button key={f} type="button" disabled={exportState?.kind === "busy"} onClick={() => void exportAs(f)} data-testid={`${spec.id}-export-${f}`}>{t(`lwb1.export.${f}`)}</button>)}
      </div>
    </form>
    {exportState?.kind === "error" && <Banner kind="error" testId={`${spec.id}-export-error`}><p>{exportText(t, exportState.key)}</p></Banner>}
    {exportState?.kind === "done" && <Banner kind="success"><p>{t("lwb1.export.done")}</p></Banner>}
    {failure?.kind === "validation" && <Banner kind="error"><p>{t("lwb1.state.validation")}</p></Banner>}
    {/* QA-026: a load failure is shown in the report area and the filter form above stays editable (the user's filters are never discarded). */}
    {failure?.kind === "other" && <section data-testid={`${spec.id}-error`}><Banner kind="error"><p className="error-state-text"><strong>{t("error.load_failed")}</strong><br />{otherText(t, phase.state === "failed" ? phase.error : undefined)}</p>
      <button type="button" className="primary" data-testid="error-retry" onClick={retry}>{t("retry")}</button></Banner></section>}
    {failure?.kind === "export" && <Banner kind="error"><p>{exportText(t, failure.code)}</p></Banner>}
    {phase.state === "idle" && !forbiddenUpfront && !spec.exportOnly && <p className="hint" role="status" data-testid={`${spec.id}-idle`}>{t("lwb1.state.idle")}</p>}
    {notices.map((n) => <p key={n} className="hint" role="status">{t(n)}</p>)}
    {summary.length > 0 && <dl className="details" data-testid={`${spec.id}-summary`}>{summary.map((s) => <div key={s.labelKey}><dt>{t(s.labelKey)}</dt><dd><bdi dir="ltr">{s.value}</bdi></dd></div>)}</dl>}
    {phase.state !== "idle" && failure?.kind !== "other" && !spec.exportOnly && <DataTable label={title} testId={`${spec.id}-table`} className="read-report-table" wrapClassName="read-report-table-scroll" density="compact"
      columns={columns} loading={phase.state === "loading"} loadingText={t("loading")} isEmpty={phase.state === "ready" && rows.length === 0} empty={t("lwb1.state.empty")}>
      {rows.map((row, i) => <tr key={spec.rowKey(row, i)}>{spec.columns.map((c) => <td key={c.key} className={c.numeric ? "num" : undefined}>{c.cell(row, { t, locale })}</td>)}</tr>)}
    </DataTable>}
    {extra.map((tbl) => <div key={tbl.titleKey}><h2 className="card-title">{t(tbl.titleKey)}</h2>
      <DataTable label={t(tbl.titleKey)} testId={`${spec.id}-${tbl.titleKey}`} className="read-report-table" wrapClassName="read-report-table-scroll" density="compact"
        columns={tbl.columns.map((c) => ({ key: c.key, header: t(c.headerKey), numeric: c.numeric }))} isEmpty={tbl.rows.length === 0} empty={t("lwb1.state.empty")}>
        {tbl.rows.map((r, i) => <tr key={i}>{tbl.columns.map((c, j) => <td key={c.key} className={c.numeric ? "num" : undefined}>{r[j]}</td>)}</tr>)}
      </DataTable></div>)}
    {paged && phase.state === "ready" && <Pagination pager={pager} total={total} loading={false} testId={`${spec.id}-pager`} />}
  </section>;
}

function FilterField<Resp, Row>({ spec, def, value, error, onChange }: { spec: ReportSpec<Resp, Row>; def: FilterDef; value: string; error?: string; onChange: (v: string) => void }) {
  const { t } = useI18n();
  const id = `${spec.id}-${def.key}`;
  const label = t(def.labelKey);
  const lookups = useEntityLookups();
  return <Field id={id} size={def.kind === "date" ? "S" : "M"} label={def.required ? `${label} *` : label} error={error} hint={def.kind === "date" ? t("lwb1.date.hint") : undefined}>
    {(aria) => {
      if (def.kind === "select") return <select {...aria} value={value} onChange={(e) => onChange(e.target.value)}>{!def.required && <option value="">{t("lwb1.all")}</option>}{def.options?.map((o) => <option key={o} value={o}>{t(`${def.optionKeyPrefix ?? `lwb1.opt.${def.key}.`}${o}`)}</option>)}</select>;
      if (def.kind === "checkbox") return <input {...aria} type="checkbox" checked={value === "true"} onChange={(e) => onChange(e.target.checked ? "true" : "")} />;
      if (def.kind === "date") return <DateInput {...aria} value={value} onChange={onChange} />   /* the placeholder is the locale-neutral pattern "yyyy-mm-dd" of DateInput (identical in both languages, so it is not a catalogue text; languageQa forbids an untranslated duplicate) */;
      if (def.entity && hasLookup(lookups, def.entity)) return <EntityPicker kind={def.entity} id={aria.id} label={label} value={value} onChange={onChange} describedBy={aria["aria-describedby"]} invalid={aria["aria-invalid"]} />;
      return <input {...aria} type="text" dir="ltr" maxLength={def.maxLength} inputMode={def.kind === "number" ? "numeric" : undefined} value={value} onChange={(e) => onChange(e.target.value)} />;
    }}
  </Field>;
}

function gatedText(t: (k: string) => string, code: string): ReactNode {
  const specific = `lwb1.gated.${code}`;
  const text = t(specific);
  return text !== specific ? text : t("lwb1.gated.generic");
}

function exportText(t: (k: string) => string, code: string | undefined): string {
  const key = `lwb1.export.error.${code}`;
  const text = t(key);
  return text !== key ? text : t("lwb1.export.error.export_failed");
}

function otherText(t: (k: string) => string, error: unknown): string {
  if (error instanceof ApiError) {
    const own = `lwb1.error.${error.code}`;
    if (t(own) !== own) return t(own);
    if (error.code === "mfa_enrolment_required") return t("error.mfa_enrolment_required");
    if (error.status === 401) return t("error.session_expired");
    return t("error.generic");
  }
  return t("error.network");
}
