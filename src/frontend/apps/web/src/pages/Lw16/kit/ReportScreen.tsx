import { ApiError } from "@hasm/api-client";
import { DataTable, Field, Pagination, SearchPicker, useI18n, usePagination, type DataTableColumn } from "@hasm/ui";
import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { Banner, ErrorState, PageHeader, saveBlob } from "../../../components";
import { MAX_ENTITY_OPTIONS, MAX_ENTITY_SELECTED, buildQuery, classify, emptyValues, missingRequired, type EntityLookup, type EntityOption, type FilterDef, type FilterValues, type ReportSpec, type ReportTransport, type SummaryItem } from "./reportSpec";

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
}

type Phase<Resp> = { state: "idle" } | { state: "loading" } | { state: "ready"; data: Resp } | { state: "failed"; error: unknown };

export function ReportScreen<Resp, Row>({ spec, transport, can, save = saveBlob, initial }: ReportScreenProps<Resp, Row>) {
  const { t, locale } = useI18n();
  const [draft, setDraft] = useState<FilterValues>(() => ({ ...emptyValues(spec.filters), ...initial }));
  const [applied, setApplied] = useState<FilterValues | null>(() => (spec.autoRun === false || missingRequired(spec.filters, { ...emptyValues(spec.filters), ...initial }).length > 0 ? null : { ...emptyValues(spec.filters), ...initial }));
  const [clientErrors, setClientErrors] = useState<string[]>([]);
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

  // scope change: chosen entity values belong to the old scope. Drop them and the result they produced; never keep or widen a filter silently (nothing is requested until the user runs again)
  const scope = transport.lookupScope;
  const lastScope = useRef(scope);
  const [scopeReset, setScopeReset] = useState(false);
  useEffect(() => {
    if (lastScope.current === scope) return;
    lastScope.current = scope;
    if (!spec.filters.some((f) => f.entity)) return;
    setDraft((d) => ({ ...d, ...Object.fromEntries(spec.filters.filter((f) => f.entity).map((f) => [f.key, ""])) }));
    setApplied(null); setClientErrors([]); setScopeReset(true);
  }, [scope, spec.filters]);

  const retry = useCallback(() => setAttempt((n) => n + 1), []);
  const apply = () => {
    const missing = missingRequired(spec.filters, draft);
    setClientErrors(missing);
    if (missing.length > 0) return;
    pager.reset();
    setApplied({ ...draft });
    setAttempt((n) => n + 1);
  };
  const clear = () => { const blank = emptyValues(spec.filters); setDraft(blank); setClientErrors([]); setApplied(spec.autoRun === false || missingRequired(spec.filters, blank).length > 0 ? null : blank); pager.reset(); };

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
    if (missing.length > 0) return;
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

  if (forbiddenUpfront || failure?.kind === "forbidden") return <section aria-labelledby="page-title" data-testid={`${spec.id}-forbidden`}><PageHeader title={title} /><Banner kind="error"><p>{t("lwb1.state.forbidden")}</p></Banner></section>;
  if (failure?.kind === "gated") return <section aria-labelledby="page-title" data-testid={`${spec.id}-gated`}><PageHeader title={title} description={spec.descriptionKey ? t(spec.descriptionKey) : undefined} />
    <Banner kind="warning" testId={`${spec.id}-gated-state`}><p><strong>{t("lwb1.state.gated")}</strong></p><p>{gatedText(t, failure.code)}</p></Banner></section>;
  if (phase.state === "failed" && failure && (failure.kind === "other")) return <ErrorState title={title} message={otherText(t, phase.error)} onRetry={retry} testId={`${spec.id}-error`} />;

  const data = phase.state === "ready" ? phase.data : undefined;
  const rows = data ? spec.rowsOf(data) : [];
  const total = data && spec.totalOf ? spec.totalOf(data) : rows.length;
  const columns: DataTableColumn[] = spec.columns.map((c) => ({ key: c.key, header: t(c.headerKey), numeric: c.numeric }));
  const summary: SummaryItem[] = data && spec.summaryOf ? spec.summaryOf(data) : [];
  const notices = data && spec.noticesOf ? spec.noticesOf(data) : [];
  const extra = data && spec.extraTablesOf ? spec.extraTablesOf(data, { t, locale }) : [];

  return <section aria-labelledby="page-title" data-testid={spec.id}>
    <PageHeader title={title} description={spec.descriptionKey ? t(spec.descriptionKey) : undefined} />
    {spec.preludeKey && <p className="hint" role="note" data-testid={`${spec.id}-prelude`}>{t(spec.preludeKey)}</p>}
    <form className="report-filters" aria-label={`${title} · ${t("lwb1.filters")}`} onSubmit={(event) => { event.preventDefault(); apply(); }} noValidate>
      <div className="field-row">{spec.filters.map((f) => <FilterField key={f.key} spec={spec} def={f} value={draft[f.key] ?? ""} error={clientErrors.includes(f.key) ? t("lwb1.field.required") : fieldErr[f.key]} onChange={(v) => { setScopeReset(false); setDraft((d) => ({ ...d, [f.key]: v })); }} lookup={transport.lookup} scope={scope} />)}</div>
      {scopeReset && <p className="hint" role="status" data-testid={`${spec.id}-scope-reset`}>{t("lwb1.entity.scope_changed")}</p>}
      <div className="actions">
        <button type="submit" className="primary">{t("lwb1.run")}</button>
        <button type="button" className="ghost" onClick={clear}>{t("lwb1.clear")}</button>
        {spec.exports && transport.download && (spec.exportOnly || applied) && spec.exports.formats.map((f) => <button key={f} type="button" disabled={exportState?.kind === "busy"} onClick={() => void exportAs(f)} data-testid={`${spec.id}-export-${f}`}>{t(`lwb1.export.${f}`)}</button>)}
      </div>
    </form>
    {exportState?.kind === "error" && <Banner kind="error" testId={`${spec.id}-export-error`}><p>{exportText(t, exportState.key)}</p></Banner>}
    {exportState?.kind === "done" && <Banner kind="success"><p>{t("lwb1.export.done")}</p></Banner>}
    {failure?.kind === "validation" && <Banner kind="error"><p>{t("lwb1.state.validation")}</p></Banner>}
    {failure?.kind === "export" && <Banner kind="error"><p>{exportText(t, failure.code)}</p></Banner>}
    {phase.state === "idle" && !forbiddenUpfront && !spec.exportOnly && <p className="hint" role="status" data-testid={`${spec.id}-idle`}>{t("lwb1.state.idle")}</p>}
    {notices.map((n) => <p key={n} className="hint" role="status">{t(n)}</p>)}
    {summary.length > 0 && <dl className="details" data-testid={`${spec.id}-summary`}>{summary.map((s) => <div key={s.labelKey}><dt>{t(s.labelKey)}</dt><dd><bdi dir="ltr">{s.value}</bdi></dd></div>)}</dl>}
    {phase.state !== "idle" && !spec.exportOnly && <DataTable label={title} testId={`${spec.id}-table`} className="read-report-table" wrapClassName="read-report-table-scroll" density="compact"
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

/**
 * An entity filter (`def.entity`): chosen through the injected scoped lookup, never typed. The wire value is the id (single, or comma-separated for repeatable filters, so request encoding is unchanged);
 * only the label is shown. No lookup: a localized "unavailable" note and no input. 403: a localized refusal. Unknown label: a safe localized text. Option counts are never shown.
 * Repeatable filters use the documented fallback: the single shared SearchPicker adds one id at a time to a removable list.
 */
function EntityFilter({ def, value, onChange, lookup, scope, label, aria }: { def: FilterDef; value: string; onChange: (v: string) => void; lookup?: EntityLookup; scope?: string; label: string; aria: { id: string; "aria-invalid"?: boolean; "aria-describedby"?: string; "aria-required"?: boolean } }) {
  const { t } = useI18n();
  const [labels, setLabels] = useState<Record<string, string>>({});
  const [denied, setDenied] = useState(false);
  useEffect(() => { setLabels({}); setDenied(false); }, [scope, lookup]);   // a labels cache never outlives its scope or provider
  const ids = def.repeatable ? value.split(",").map((p) => p.trim()).filter(Boolean) : value.trim() ? [value.trim()] : [];
  const nameOf = (id: string) => labels[id] ?? t("lwb1.entity.unresolved");
  const choose = (id: string, item: EntityOption | null) => {
    if (id === "") { if (!def.repeatable) onChange(""); return; }
    if (item) setLabels((l) => ({ ...l, [id]: item.label }));
    if (def.repeatable) { if (!ids.includes(id) && ids.length < MAX_ENTITY_SELECTED) onChange([...ids, id].join(",")); } else onChange(id);
  };
  const remove = (id: string) => onChange(ids.filter((x) => x !== id).join(","));
  const load = async (text: string) => {
    try {
      const r = await lookup!.search(def.entity!, text);
      setDenied(false);
      const seen = new Set<string>();
      const items = r.items.filter((o) => !seen.has(o.id) && !!seen.add(o.id)).slice(0, MAX_ENTITY_OPTIONS);   // unique ids, bounded
      return { items, total: items.length };   // total = shown: the number of matches is never disclosed
    } catch (e) {
      if (e instanceof ApiError && e.status === 403) { setDenied(true); return { items: [], total: 0 }; }
      throw e;
    }
  };
  const chosen = (def.repeatable || !lookup || denied) && ids.length > 0 && <ul className="entity-chosen" data-testid={`${aria.id}-chosen`}>{ids.map((id) => <li key={id}><bdi>{nameOf(id)}</bdi> <button type="button" className="ghost" aria-label={t("lwb1.entity.remove", { label: nameOf(id) })} onClick={() => remove(id)}>×</button></li>)}</ul>;
  if (!lookup) return <div data-testid={`${aria.id}-unavailable`}><p className="hint" role="status">{t("lwb1.entity.unavailable")}</p>{chosen}</div>;
  if (denied) return <div data-testid={`${aria.id}-denied`}><p className="field-error" role="alert">{t("lwb1.entity.denied")}</p>{chosen}</div>;
  return <div>
    <SearchPicker<EntityOption> label={label} id={aria.id} invalid={aria["aria-invalid"]} describedBy={aria["aria-describedby"]} required={aria["aria-required"]} testId={`${aria.id}-picker`}
      value={def.repeatable ? "" : ids[0] ?? ""} selectedLabel={ids[0] ? nameOf(ids[0]) : undefined} noneLabel={def.required ? "—" : t("lwb1.all")}
      load={load} getId={(o) => o.id} getLabel={(o) => o.label} reloadKey={scope} onChange={choose} />
    {chosen}
  </div>;
}

function FilterField<Resp, Row>({ spec, def, value, error, onChange, lookup, scope }: { spec: ReportSpec<Resp, Row>; def: FilterDef; value: string; error?: string; onChange: (v: string) => void; lookup?: EntityLookup; scope?: string }) {
  const { t } = useI18n();
  const id = `${spec.id}-${def.key}`;
  const label = t(def.labelKey);
  return <Field id={id} size={def.kind === "date" ? "S" : def.kind === "checkbox" ? "XS" : "M"} label={def.required ? `${label} *` : label} error={error}>
    {(aria) => {
      if (def.entity) return <EntityFilter def={def} value={value} onChange={onChange} lookup={lookup} scope={scope} label={label} aria={aria} />;
      if (def.kind === "select") return <select {...aria} value={value} onChange={(e) => onChange(e.target.value)}>{!def.required && <option value="">{t("lwb1.all")}</option>}{def.options?.map((o) => <option key={o} value={o}>{t(`${def.optionKeyPrefix ?? `lwb1.opt.${def.key}.`}${o}`)}</option>)}</select>;
      if (def.kind === "checkbox") return <input {...aria} type="checkbox" checked={value === "true"} onChange={(e) => onChange(e.target.checked ? "true" : "")} />;
      return <input {...aria} type={def.kind === "date" ? "date" : "text"} dir="ltr" maxLength={def.maxLength} inputMode={def.kind === "number" ? "numeric" : undefined} value={value} onChange={(e) => onChange(e.target.value)} />;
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
    if (error.status === 401) return t("error.session_expired");
    return t("error.generic");
  }
  return t("error.network");
}
