import { useDocumentRoute } from "../notifications/DocumentRoute";
import { isDocumentUnavailable, LinkedDocumentUnavailable } from "../notifications/DocumentActivity";
import { ApiError, ImportRowStatus } from "@hasm/api-client";
import type { ImportRowItem, ImportAdaptersResponse, ImportBatch, ImportDecision, ImportEvent, ImportFieldDef, ImportFieldsResponse, ImportMapping, ImportRowsPage, ImportSettings, ImportStatus, ImportTemplate } from "@hasm/api-client";
import { DataTable, Pagination, TableViewport, Tabs, useI18n, usePagination } from "@hasm/ui";
import { useCallback, useEffect, useImperativeHandle, useMemo, useRef, useState, type ReactNode, type RefObject } from "react";
import { useAuth } from "../auth";
import { Banner, Card, ConfirmDialog, ErrorState, errorText, Field, Loading, PageHeader, RowAction, useLoadRetry } from "../components";
import { localName } from "../ledgerCommon";
import { importBatchPath, requestedAdapter, requestedImportBatch } from "../importLinks";
import { duplicateColumns, sampleCells, SAMPLE_ROWS, sampleText, unmappedRequired } from "../importMapping";
import { navigate, useRouteSearch } from "../router";
import { useScreenRefresh } from "../screenRefresh";

/**
 * Imports (Phase 3.2D): ONE shared screen for the Web app and the Windows Desktop app. The screen only drives the server: it uploads the raw file, shows what the server found and records the user's
 * explicit choices. Every rule (file validation and security scan, encryption, normalization, duplicate and conflict detection, the plan, independent approval, atomic application, retention) is enforced
 * by the server and PostgreSQL; nothing here decides anything. Imported values are only ever rendered as text.
 */

const STATUSES: ImportStatus[] = ["uploaded", "staged", "mapped", "validated", "submitted", "approved", "applying", "applied", "failed", "rejected", "cancelled", "expired"];
const LIST_LIMIT = 100;
const TERMINAL: ImportStatus[] = ["applied", "rejected", "cancelled", "expired"];
const APPROVAL_STATUSES: ImportStatus[] = ["validated", "submitted", "approved", "failed", "applied", "rejected"];
const PAGE = 50;
const STEPS = ["upload", "read", "map", "validate", "approve", "apply", "final"] as const;
type ImportStep = (typeof STEPS)[number];
const stepTarget = (step: ImportStep) => `import-step-${step}`;
const DONE_STEPS: Record<ImportStatus, number> = { uploaded: 1, staged: 2, mapped: 3, validated: 4, submitted: 4, approved: 5, applying: 6, applied: 7, failed: 5, rejected: 5, cancelled: 1, expired: 1 };

function ImportStage({ step, current, children }: { step: ImportStep; current: ImportStep; children: ReactNode }) {
  const { t } = useI18n();
  const active = step === current;
  return <section id={stepTarget(step)} aria-label={t(`imp.step.${step}`)} className="import-stage" hidden={!active} inert={!active}>
    {children}
  </section>;
}

function ImportWizard({ step, title, busy, onClose, footer, children }: {
  step: ImportStep; title: string; busy?: boolean; onClose: () => void; footer: ReactNode; children: ReactNode;
}) {
  const { t } = useI18n();
  const dialog = useRef<HTMLDialogElement>(null);
  const heading = useRef<HTMLHeadingElement>(null);
  const body = useRef<HTMLDivElement>(null);
  useEffect(() => {
    const element = dialog.current;
    if (element?.showModal) element.showModal();
    else element?.setAttribute("open", "");
    return () => { if (element?.open) element.close?.(); };
  }, []);
  useEffect(() => {
    if (body.current) body.current.scrollTop = 0;
    heading.current?.focus({ preventScroll: true });
  }, [step]);
  const current = STEPS.indexOf(step) + 1;
  const position = t("imp.stage.position", { current, total: STEPS.length });

  return <dialog ref={dialog} className="import-wizard" aria-label={t("imp.title")} data-testid="imp-wizard"
    onCancel={(event) => { event.preventDefault(); if (!busy) onClose(); }}
    onKeyDown={(event) => {
      // The confirmation's own Escape handler dismisses it without closing the outer wizard.
      if (event.key === "Escape" && event.currentTarget.querySelector(".dialog-backdrop")) event.preventDefault();
    }}>
    <header className="import-wizard-header">
      <h2><bdi>{title}</bdi></h2>
      <button type="button" disabled={busy} onClick={onClose}>{t("common.close")}</button>
      <div className="import-steps" data-testid="imp-steps" role="progressbar" aria-label={t("imp.stage.progress")}
        aria-valuemin={1} aria-valuemax={STEPS.length} aria-valuenow={current} aria-valuetext={position}>
        {STEPS.map((item, index) => <span key={item} data-complete={index < current || undefined} aria-hidden="true" />)}
      </div>
      <h3 ref={heading} tabIndex={-1}>{t(`imp.step.${step}`)} <span className="hint" aria-hidden="true">· {position}</span></h3>
    </header>
    <div ref={body} className="import-wizard-body">{children}</div>
    <footer className="import-wizard-footer">{footer}</footer>
  </dialog>;
}

/** Translated message for a failed call: field-level codes (for example the refusal reason of a file) first, then the screen's own error texts, then the generic ones. */
function importError(t: (k: string, v?: Record<string, string>) => string, e: unknown): string {
  if (e instanceof ApiError) {
    const fields = e.details.fields ?? [];
    if (fields.length > 0) {
      const seen = new Set<string>();
      for (const f of fields) { const key = `imp.error.${f.code}`; seen.add(t(key) === key ? t("field.invalid") : t(key)); }
      return [...seen].join(" ");
    }
    return errorText(t, e, "imp.error.");
  }
  return errorText(t, e);
}

function useAction(reload: () => Promise<void>) {
  const { t } = useI18n();
  const auth = useAuth();
  const tRef = useRef(t);
  tRef.current = t;
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const run = useCallback(async <T,>(action: () => Promise<T>, message: string): Promise<T | undefined> => {
    setBusy(true); setError(null); setNotice(null);
    try {
      const result = await action();
      await reload();
      setNotice(message);
      return result;
    } catch (e) {
      if (auth.handleError(e)) return undefined;
      setError(importError(tRef.current, e));
      if (e instanceof ApiError && e.status === 412) await reload().catch(() => undefined);
      return undefined;
    } finally { setBusy(false); }
  }, [auth, reload]);
  return { busy, error, notice, run, setError, setNotice };
}

const shortHash = (h: string | null) => (h ? h.slice(0, 16) : "—");
const mb = (bytes: number) => String(Math.max(1, Math.round(bytes / 1024 / 1024)));

function Status({ status }: { status: ImportStatus }) {
  const { t } = useI18n();
  return <span className={`badge badge-${status}`} data-testid="imp-status">{t(`imp.status.${status}`)}</span>;
}

// ============================================================================================================================================================== page

export function ImportsPage() {
  const { t, locale } = useI18n();
  const tRef = useRef(t);
  tRef.current = t;
  const auth = useAuth();
  const [adapters, setAdapters] = useState<ImportAdaptersResponse | null>(null);
  const [list, setList] = useState<ImportBatch[] | null>(null);
  const [filter, setFilter] = useState<ImportStatus | "">("");
  const [adapterFilter, setAdapterFilter] = useState("");
  const [more, setMore] = useState(false);   // the server holds more than the LIST_LIMIT rows shown (one extra row is requested to know)
  const loadSeq = useRef(0);
  const search = useRouteSearch();
  const linked = useDocumentRoute();
  const openId = linked?.id ?? requestedImportBatch(search);
  const adapterContext = requestedAdapter(search);
  const newButton = useRef<HTMLButtonElement>(null);
  const opener = useRef<HTMLElement | null>(null);
  const [creating, setCreating] = useState(() => !!adapterContext && !openId);
  const canCreate = auth.can("company.imports.upload") && !!adapters?.adapters.some((a) => a.canUpload);
  const openBatch = (id: string | null) => navigate(linked && !id ? linked.base : importBatchPath(id, adapterContext));
  useEffect(() => { if (adapterContext && !openId) setCreating(true); }, [adapterContext]); // eslint-disable-line react-hooks/exhaustive-deps -- a followed link opens the new-import stage with its permitted adapter
  const wizardOpen = (creating && canCreate) || !!openId;
  const wasOpen = useRef(false);
  useEffect(() => {
    if (!wizardOpen && wasOpen.current) {
      const target = opener.current?.isConnected ? opener.current : newButton.current;
      target?.focus();
    }
    wasOpen.current = wizardOpen;
  }, [wizardOpen]);
  const [loadError, setLoadError] = useState<string | null>(null);

  const load = useCallback(async () => {
    const seq = ++loadSeq.current;   // a slower answer for an earlier filter must never replace the list of the current one
    try {
      const [a, l] = await Promise.all([auth.api.importAdapters(), auth.api.listImports({ status: filter || undefined, adapter: adapterFilter || undefined, limit: LIST_LIMIT + 1 })]);
      if (seq !== loadSeq.current) return;
      setAdapters(a); setMore(l.imports.length > LIST_LIMIT); setList(l.imports.slice(0, LIST_LIMIT)); setLoadError(null);
    } catch (e) { if (seq === loadSeq.current && !auth.handleError(e)) setLoadError(importError(tRef.current, e)); }
  }, [auth.api, auth.handleError, filter, adapterFilter]); // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { void load(); }, [load]);

  useScreenRefresh(load, !openId);
  const retry = useLoadRetry(load, !!adapters && !!list && !loadError);
  if (loadError) return <ErrorState title={t("imp.title")} message={loadError} testId="imp-load-error" {...retry} />;
  if (!adapters || !list) return <Loading />;
  return (
    <>
      <PageHeader title={t("imp.title")} description={t("imp.subtitle")} />
      <Banner kind="info">{t("imp.retention_note")}</Banner>
      {canCreate
        ? <button ref={newButton} type="button" className="primary" onClick={(event) => {
          opener.current = event.currentTarget;
          setCreating(true);
        }}>{t("imp.new_title")}</button>
        : <Card title={t("imp.new_title")}><p data-testid="imp-no-adapter">{t("imp.no_adapter")}</p></Card>}
      <Card title={t("imp.history_title")}>
        <div className="toolbar" data-testid="imp-filters">
          <Field id="imp-filter" size="M" label={t("imp.filter_status")}>
            {(a) => (
              <select {...a} value={filter} onChange={(e) => setFilter(e.target.value as ImportStatus | "")}>
                <option value="">{t("imp.all_statuses")}</option>
                {STATUSES.map((s) => <option key={s} value={s}>{t(`imp.status.${s}`)}</option>)}
              </select>
            )}
          </Field>
          <Field id="imp-filter-adapter" size="M" label={t("imp.col.adapter")}>
            {(a) => (
              <select {...a} value={adapterFilter} onChange={(e) => setAdapterFilter(e.target.value)}>
                <option value="">{t("imp.all_adapters")}</option>
                {adapters.adapters.map((x) => <option key={x.code} value={x.code}>{localName(x, locale)}</option>)}
              </select>
            )}
          </Field>
          {(filter || adapterFilter) && <button type="button" data-testid="imp-filter-clear" onClick={() => { setFilter(""); setAdapterFilter(""); document.getElementById("imp-filter")?.focus(); }}>{t("imp.filter_clear")}</button>}
        </div>
        {list.length === 0 ? <p role="status" data-testid="imp-none">{filter || adapterFilter ? t("imp.none_filtered") : t("imp.none")}</p> : (
          <TableViewport label={t("imp.history_title")}><table className="data-table" data-testid="imp-list">
            <thead><tr><th>{t("imp.col.file")}</th><th>{t("imp.col.adapter")}</th><th>{t("imp.col.status")}</th><th>{t("imp.col.rows")}</th><th>{t("imp.col.created")}</th><th>{t("imp.col.expires")}</th><th /></tr></thead>
            <tbody>
              {list.map((b) => {
                const adapter = adapters.adapters.find((a) => a.code === b.adapter);
                return (
                  <tr key={b.id} data-testid={`imp-row-${b.id}`}>
                    <td><bdi dir="auto">{b.fileName}</bdi></td>
                    <td>{adapter ? localName(adapter, locale) : b.adapter}</td>
                    <td><Status status={b.status} /></td>
                    <td>{b.rowCount}</td>
                    <td className="nowrap"><bdi dir="ltr">{b.createdAtUtc.slice(0, 10)}</bdi></td>
                    <td className="nowrap"><bdi dir="ltr">{b.expiresAtUtc.slice(0, 10)}</bdi></td>
                    <td><RowAction onClick={(event) => { opener.current = event.currentTarget; openBatch(b.id); }}>{t("imp.open")}</RowAction></td>
                  </tr>
                );
              })}
            </tbody>
          </table></TableViewport>
        )}
        {more && <p className="hint" role="status" data-testid="imp-limit-note">{t("imp.list_limit", { n: String(LIST_LIMIT) })}</p>}
      </Card>
      <SettingsCard />
      {creating && canCreate && !openId && <UploadCard adapters={adapters} onClose={() => setCreating(false)} onUploaded={async (b, close) => {
        if (!close) openBatch(b.id);
        setCreating(false);
        await load();
      }} />}
      {openId && <BatchPanel key={openId} id={openId} adapters={adapters} onChanged={load} onClose={() => openBatch(null)} />}
    </>
  );
}

// ============================================================================================================================================================== upload

function UploadCard({ adapters, onClose, onUploaded }: {
  adapters: ImportAdaptersResponse; onClose: () => void; onUploaded: (b: ImportBatch, close: boolean) => Promise<void>;
}) {
  const { t, locale } = useI18n();
  const auth = useAuth();
  const usable = adapters.adapters.filter((a) => a.canUpload && auth.can("company.imports.upload"));
  const wanted = requestedAdapter(useRouteSearch());
  const [adapter, setAdapter] = useState(usable.find((u) => u.code === wanted)?.code ?? usable[0]?.code ?? "");
  const [step, setStep] = useState<ImportStep>("upload");
  useEffect(() => { if (wanted && usable.some((u) => u.code === wanted)) setAdapter(wanted); }, [wanted]); // eslint-disable-line react-hooks/exhaustive-deps
  const [file, setFile] = useState<File | null>(null);
  const key = useRef("");
  const noop = useCallback(async () => undefined, []);
  const act = useAction(noop);
  const canUpload = !!file && !!adapter && !act.busy;
  const upload = async (close: boolean) => {
    if (!canUpload || !file) return;
    if (!key.current) key.current = typeof crypto !== "undefined" && "randomUUID" in crypto ? crypto.randomUUID() : `${Date.now()}-${Math.random()}`;
    const batch = await act.run(() => auth.api.uploadImport(adapter, file, file.name, key.current), t("imp.uploaded"));
    if (batch) await onUploaded(batch, close);
  };
  return <ImportWizard step={step} title={t("imp.new_title")} busy={act.busy} onClose={onClose} footer={<>
    <div className="actions">
      <button type="button" disabled={step !== "read" || !canUpload} onClick={() => void upload(true)}>{t("imp.stage.save_close")}</button>
      <button type="button" disabled={act.busy} onClick={onClose}>{t("imp.stage.cancel_operation")}</button>
    </div>
    <div className="actions">
      <button type="button" disabled={step === "upload" || act.busy} onClick={() => setStep("upload")}>{t("imp.stage.previous")}</button>
      {step === "upload"
        ? <button type="button" className="primary" disabled={!adapter} onClick={() => setStep("read")}>{t("imp.stage.continue")}</button>
        : <button type="button" className="primary" disabled={!canUpload} onClick={() => void upload(false)}>{t("imp.upload")}</button>}
    </div>
  </>}>
    {act.error && <Banner kind="error" testId="imp-upload-error">{act.error}</Banner>}
    <ImportStage step="upload" current={step}>
      <Field id="imp-adapter" size="L" label={t("imp.adapter")} required>
        {(a) => <select {...a} value={adapter} onChange={(e) => { setAdapter(e.target.value); key.current = ""; }}>
          {usable.map((u) => <option key={u.code} value={u.code}>{localName(u, locale)}</option>)}
        </select>}
      </Field>
    </ImportStage>
    <ImportStage step="read" current={step}>
      <p className="hint">{t("imp.file_hint", { mb: mb(adapters.limits.maxFileBytes), rows: String(adapters.limits.maxRows) })}</p>
      <Field id="imp-file" size="Fluid" label={t("imp.file")} required>
        {(a) => <input {...a} type="file" accept=".xlsx,.csv" onChange={(e) => { setFile(e.target.files?.[0] ?? null); key.current = ""; }} />}
      </Field>
    </ImportStage>
  </ImportWizard>;
}

// ============================================================================================================================================================== batch panel

function BatchPanel({ id, adapters, onChanged, onClose }: { id: string; adapters: ImportAdaptersResponse; onChanged: () => Promise<void>; onClose: () => void }) {
  const { t, locale } = useI18n();
  const tRef = useRef(t);
  tRef.current = t;
  const auth = useAuth();
  const linked = useDocumentRoute();
  const [refused, setRefused] = useState(false);
  const [batch, setBatch] = useState<ImportBatch | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [confirm, setConfirm] = useState<"apply" | "cancel" | null>(null);
  const [selection, select] = useState<{ status: ImportStatus; step: ImportStep } | null>(null);
  const saveMapping = useRef<((requireSavedMapping?: boolean) => Promise<boolean>) | null>(null);

  const reload = useCallback(async () => {
    try { setBatch(await auth.api.getImport(id)); setLoadError(null); await onChanged(); }
    catch (e) { if (!auth.handleError(e)) { if (linked && isDocumentUnavailable(e)) setRefused(true); else setLoadError(importError(tRef.current, e)); } }
  }, [auth.api, auth.handleError, id, linked, onChanged]); // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { void reload(); }, [reload]);
  const act = useAction(reload);

  const retry = useLoadRetry(reload, !!batch && !loadError);
  if (linked && refused) return <LinkedDocumentUnavailable base={linked.base} />;
  if (loadError) return <>
    <ErrorState title={t("imp.title")} message={loadError} testId="imp-batch-error" {...retry} />
    <button type="button" onClick={onClose}>{t("imp.back")}</button>
  </>;
  if (!batch) return <Loading />;
  const adapter = adapters.adapters.find((a) => a.code === batch.adapter);
  const canUpload = auth.can("company.imports.upload") && (adapter?.canUpload ?? false);
  const canSubmit = auth.can("company.imports.submit") && (adapter?.canUpload ?? false);
  const canApply = auth.can("company.imports.apply") && (adapter?.canUpload ?? false);
  const canCancel = auth.can("company.imports.cancel") && (adapter?.canUpload ?? false);
  const status = batch.status;
  const finished = TERMINAL.includes(status);
  const canRead = canUpload && batch.originalAvailable && ["uploaded", "staged", "mapped", "validated", "failed"].includes(status);
  const canMap = canUpload && batch.rowsAvailable && ["staged", "mapped", "validated", "failed"].includes(status);
  const canValidate = canUpload && !!batch.mapping && ["mapped", "validated", "failed"].includes(status);
  const showApply = (status === "approved" && canApply) || status === "failed" || status === "applying";
  const stepLinks: Partial<Record<ImportStep, boolean>> = {
    upload: true, read: true, map: canMap, validate: canValidate || !!batch.plan,
    approve: APPROVAL_STATUSES.includes(status), apply: showApply, final: finished,
  };
  const available = STEPS.filter((step) => stepLinks[step]);
  const resume = finished ? "final"
    : status === "validated" && stepLinks.validate ? "validate"
    : STEPS[Math.min(DONE_STEPS[status], STEPS.length - 1)]!;
  const step = selection?.status === status && stepLinks[selection.step] ? selection.step
    : stepLinks[resume] ? resume : [...available].reverse().find((item) => STEPS.indexOf(item) < STEPS.indexOf(resume)) ?? "read";
  const index = available.indexOf(step);
  const previous = available[index - 1];
  const next = available[index + 1];
  const choose = (target: ImportStep) => select({ status, step: target });
  const canAdvance = step === "map" || (next && (step !== "validate" || !!batch.plan?.canApply));
  const advance = async () => {
    if (step === "map" && saveMapping.current && !await saveMapping.current(true)) return;
    if (next) choose(next);
  };
  const canManage = !finished && status !== "applying";
  const saveAndClose = async () => {
    if (!saveMapping.current || await saveMapping.current()) onClose();
  };

  return <ImportWizard step={step} title={batch.fileName} busy={act.busy} onClose={onClose} footer={<>
    <div className="actions">
      <button type="button" disabled={act.busy} onClick={() => void saveAndClose()}>{t("imp.stage.save_close")}</button>
      {canManage && canCancel && <button type="button" className="danger" disabled={act.busy} data-testid="imp-cancel" onClick={() => setConfirm("cancel")}>{t("imp.stage.cancel_operation")}</button>}
    </div>
    <div className="actions">
      <button type="button" disabled={act.busy || !previous} onClick={() => previous && choose(previous)}>{t("imp.stage.previous")}</button>
      {step === "final" ? <button type="button" className="primary" onClick={onClose}>{t("imp.stage.open_center")}</button>
        : <button type="button" className="primary" disabled={act.busy || !canAdvance} onClick={() => void advance()}>{t("imp.stage.continue")}</button>}
    </div>
  </>}>
      {act.error && <Banner kind="error" testId="imp-error">{act.error}</Banner>}
      {act.notice && <Banner kind="success" testId="imp-notice">{act.notice}</Banner>}
      <ImportStage step="upload" current={step}>
        <Card><p><bdi dir="auto">{adapter ? localName(adapter, locale) : batch.adapter}</bdi></p></Card>
      </ImportStage>
      <ImportStage step="read" current={step}>
        <Card><dl className="facts" data-testid="imp-facts">
          <dt>{t("imp.col.status")}</dt><dd><Status status={status} /></dd>
          <dt>{t("imp.fact.size")}</dt><dd><bdi dir="ltr">{batch.fileSize}</bdi></dd>
          <dt>{t("imp.fact.sha")}</dt><dd><bdi dir="ltr" title={batch.fileSha256}>{shortHash(batch.fileSha256)}</bdi></dd>
          <dt>{t("imp.fact.rows")}</dt><dd>{batch.rowCount}</dd>
          <dt>{t("imp.fact.plan")}</dt><dd><bdi dir="ltr" data-testid="imp-plan-hash" title={batch.planHash ?? ""}>{shortHash(batch.planHash)}</bdi></dd>
          <dt>{t("imp.fact.expires")}</dt><dd><bdi dir="ltr">{batch.expiresAtUtc.slice(0, 10)}</bdi></dd>
          {batch.purgeAfterUtc && <><dt>{t("imp.fact.purge")}</dt><dd><bdi dir="ltr">{batch.purgeAfterUtc.slice(0, 10)}</bdi></dd></>}
        </dl></Card>
        {canRead && <StageCard batch={batch} act={act} />}
        {canManage && canUpload && status !== "approved" && <button type="button" disabled={act.busy} onClick={() => void act.run(() => auth.api.renewImport(batch.id, batch.revision), t("imp.renewed"))}>{t("imp.renew")}</button>}
        {!finished && <EventsCard id={batch.id} revision={batch.revision} />}
      </ImportStage>

      {canMap && <ImportStage step="map" current={step}><MappingCard key={batch.rowsHash} batch={batch} act={act} saveOnExit={saveMapping} /></ImportStage>}
      {stepLinks.validate && <ImportStage step="validate" current={step}>
        {canValidate && (
          <Card title={t("imp.validate_title")} hint={t("imp.validate_hint")}>
            <button type="button" className="primary" disabled={act.busy} onClick={() => void act.run(() => auth.api.dryRunImport(batch.id, batch.revision), t("imp.validated"))}>{t("imp.validate_button")}</button>
          </Card>
        )}
        {batch.plan && <PlanCard batch={batch} />}
        {batch.plan && batch.rowsAvailable && <RowsCard batch={batch} act={act} canDecide={canUpload && status === "validated"} />}
      </ImportStage>}

      {stepLinks.approve && <ImportStage step="approve" current={step}><ApprovalCard batch={batch} act={act} canSubmit={canSubmit} /></ImportStage>}
      {showApply && <ImportStage step="apply" current={step}>
        {status === "applying" && <Card><Status status={status} /></Card>}
        {(status === "approved" || status === "failed") && canApply && (
          <Card title={t("imp.apply_title")} hint={t("imp.apply_hint")}>
            {status === "failed" && <FailureBlock batch={batch} />}
            <button type="button" className="primary" data-testid="imp-apply" disabled={act.busy} onClick={() => setConfirm("apply")}>{t("imp.apply")}</button>
          </Card>
        )}
        {status === "failed" && !canApply && <Card><FailureBlock batch={batch} /></Card>}
      </ImportStage>}
      {finished && <ImportStage step="final" current={step}>
        {status === "applied" && batch.result ? (
          <Card title={t("imp.result_title")}>
            <dl className="facts" data-testid="imp-result">
              <dt>{t("imp.result.operations")}</dt><dd>{String(batch.result["operations"] ?? "")}</dd>
              <dt>{t("imp.result.applied_at")}</dt><dd><bdi dir="ltr">{String(batch.result["appliedAtUtc"] ?? "").slice(0, 19).replace("T", " ")}</bdi></dd>
            </dl>
          </Card>
        ) : <Card><Status status={status} /></Card>}
        <EventsCard id={batch.id} revision={batch.revision} />
      </ImportStage>}

      {confirm === "apply" && (
        <ConfirmDialog title={t("imp.apply_confirm_title")} message={t("imp.apply_confirm_message", { n: String(batch.plan?.summary.operations ?? 0) })} confirmLabel={t("imp.apply")}
          onCancel={() => setConfirm(null)} onConfirm={() => { setConfirm(null); void act.run(() => auth.api.applyImport(batch.id, batch.revision), t("imp.applied")); }} />
      )}
      {confirm === "cancel" && (
        <ConfirmDialog title={t("imp.cancel_confirm_title")} message={t("imp.cancel_confirm_message")} confirmLabel={t("imp.cancel")}
          onCancel={() => setConfirm(null)} onConfirm={() => { setConfirm(null); void act.run(() => auth.api.cancelImport(batch.id, batch.revision), t("imp.cancelled")); }} />
      )}
  </ImportWizard>;
}

type Act = ReturnType<typeof useAction>;

function FailureBlock({ batch }: { batch: ImportBatch }) {
  const { t } = useI18n();
  const code = String(batch.result?.["code"] ?? "");
  const key = `imp.error.${code}`;
  return (
    <div data-testid="imp-failure">
      <Banner kind="error"><strong>{t("imp.failed_title")}.</strong> {t("imp.failed_hint")} <span>{t("imp.failure_code")}: {code && t(key) !== key ? t(key) : code}</span></Banner>
    </div>
  );
}

// ============================================================================================================================================================== stage

const ENCODINGS = ["utf-8", "utf-16", "windows-1256"];
const DELIMS: [string, string][] = [["", "imp.delim.auto"], [",", "imp.delim.comma"], [";", "imp.delim.semicolon"], ["\t", "imp.delim.tab"], ["|", "imp.delim.pipe"]];

function StageCard({ batch, act }: { batch: ImportBatch; act: Act }) {
  const { t } = useI18n();
  const auth = useAuth();
  const [sheet, setSheet] = useState(batch.options.sheet ?? 0);
  const [header, setHeader] = useState(String(batch.options.headerRow ?? 1));
  const [encoding, setEncoding] = useState(batch.options.encoding ?? "utf-8");
  const [delimiter, setDelimiter] = useState(batch.options.delimiter ?? "");
  const csv = batch.fileKind === "csv";
  const headerValid = /^\d{1,4}$/.test(header) && Number(header) >= 1 && Number(header) <= 1000;
  return (
    <Card title={t("imp.stage_title")} hint={t("imp.stage_hint")}>
      {!csv && (
        <Field id="imp-sheet" size="L" label={t("imp.sheet")}>
          {(a) => (
            <select {...a} value={sheet} onChange={(e) => setSheet(Number(e.target.value))}>
              {batch.sheets.map((s) => <option key={s.index} value={s.index}>{s.name}{s.hidden ? ` ${t("imp.sheet_hidden")}` : ""} ({s.rows})</option>)}
            </select>
          )}
        </Field>
      )}
      <Field id="imp-header" size="S" label={t("imp.header_row")} error={headerValid ? undefined : t("field.invalid")}>
        {(a) => <input {...a} inputMode="numeric" value={header} onChange={(e) => setHeader(e.target.value)} />}
      </Field>
      {csv && (
        <>
          <Field id="imp-encoding" size="M" label={t("imp.encoding")}>
            {(a) => <select {...a} value={encoding} onChange={(e) => setEncoding(e.target.value)}>{ENCODINGS.map((x) => <option key={x} value={x}>{x}</option>)}</select>}
          </Field>
          <Field id="imp-delimiter" size="S" label={t("imp.delimiter")}>
            {(a) => <select {...a} value={delimiter} onChange={(e) => setDelimiter(e.target.value)}>{DELIMS.map(([v, k]) => <option key={k} value={v}>{t(k)}</option>)}</select>}
          </Field>
        </>
      )}
      <button type="button" className="primary" disabled={act.busy || !headerValid} data-testid="imp-stage"
        onClick={() => void act.run(() => auth.api.stageImport(batch.id, csv ? { headerRow: Number(header), encoding, delimiter: delimiter || undefined } : { sheet, headerRow: Number(header) }, batch.revision), t("imp.staged"))}>{t("imp.stage_button")}</button>
    </Card>
  );
}

// ============================================================================================================================================================== mapping

interface MapState { cols: Record<string, string>; defaults: Record<string, string>; decimal: string; thousands: string; date: string }

function fromMapping(m: ImportMapping | null): MapState {
  const cols: Record<string, string> = {}; const defaults: Record<string, string> = {};
  for (const [k, v] of Object.entries(m?.fields ?? {})) { cols[k] = v.column === null || v.column === undefined ? "" : String(v.column); defaults[k] = v.default ?? ""; }
  return { cols, defaults, decimal: m?.options?.decimalSeparator ?? ".", thousands: m?.options?.thousandsSeparator ?? ",", date: m?.options?.dateFormat ?? "yyyy-MM-dd" };
}

function toMapping(fields: ImportFieldDef[], s: MapState): ImportMapping {
  const out: ImportMapping["fields"] = {};
  for (const f of fields) {
    const col = s.cols[f.key] ?? ""; const def = (s.defaults[f.key] ?? "").trim();
    if (col !== "" || def !== "") out[f.key] = { column: col === "" ? null : Number(col), default: def === "" ? null : def };
  }
  return { fields: out, options: { decimalSeparator: s.decimal, thousandsSeparator: s.thousands, dateFormat: s.date } };
}

function MappingCard({ batch, act, saveOnExit }: { batch: ImportBatch; act: Act; saveOnExit: RefObject<((requireSavedMapping?: boolean) => Promise<boolean>) | null> }) {
  const { t, locale } = useI18n();
  const auth = useAuth();
  const [defs, setDefs] = useState<ImportFieldsResponse | null>(null);
  const [state, setState] = useState<MapState>(() => fromMapping(batch.mapping));
  const headers = batch.options.headers ?? [];
  const tRef = useRef(t);
  tRef.current = t;
  // reusable mapping templates (by header name): applying one only PRE-FILLS the form below; saving the mapping, validation, dry run and approval are unchanged
  const [templates, setTemplates] = useState<ImportTemplate[]>([]);
  const [tplName, setTplName] = useState("");
  const [tplPick, setTplPick] = useState("");
  const [tplNote, setTplNote] = useState<string | null>(null);
  const [tplBusy, setTplBusyState] = useState(false);
  const [tplRetire, setTplRetire] = useState(false);
  const tplInFlight = useRef(false);                      // synchronous guard: a double click must not send two requests on the same version
  const setTplBusy = (v: boolean) => { tplInFlight.current = v; setTplBusyState(v); };
  const loadTemplates = useCallback(async () => { try { setTemplates((await auth.api.listImportTemplates(batch.adapter)).templates); } catch { setTemplates([]); } }, [auth.api, batch.adapter]);
  useEffect(() => { void loadTemplates(); }, [loadTemplates]);

  useEffect(() => {
    let alive = true;
    void (async () => {
      try {
        const d = await auth.api.importFields(batch.id);
        if (!alive) return;
        setDefs(d);
        if (!batch.mapping) { const s = await auth.api.suggestImportMapping(batch.id); if (alive) setState(fromMapping(s.mapping)); }
      } catch (e) { if (!auth.handleError(e) && alive) act.setError(importError(tRef.current, e)); }
    })();
    return () => { alive = false; };
  }, [batch.id]); // eslint-disable-line react-hooks/exhaustive-deps

  // R5-B7: opt-in sample values (off by default; read through the existing rows endpoint, never saved)
  const [showSample, setShowSample] = useState(false);
  const sampleRequest = useMemo(() => ({ id: batch.id, revision: batch.revision, showSample }), [batch.id, batch.revision, showSample]);
  const [sampleResponse, setSampleResponse] = useState<{ request: typeof sampleRequest; rows: ImportRowItem[] | null } | null>(null);
  const currentSample = showSample && sampleResponse?.request === sampleRequest ? sampleResponse : null;
  const sample = currentSample?.rows ?? null;
  const sampleFailed = currentSample !== null && sample === null;
  useEffect(() => {
    if (!sampleRequest.showSample) return;
    let alive = true;
    void (async () => {
      try {
        const p = await auth.api.importRows(sampleRequest.id, { offset: 0, limit: SAMPLE_ROWS });
        if (alive) setSampleResponse({ request: sampleRequest, rows: p.rows });
      } catch (e) {
        if (!auth.handleError(e) && alive) setSampleResponse({ request: sampleRequest, rows: null });
      }
    })();
    return () => { alive = false; };
  }, [sampleRequest]); // eslint-disable-line react-hooks/exhaustive-deps

  const save = async () => {
    if (!defs || act.busy || tplBusy) return false;
    return !!await act.run(() => auth.api.setImportMapping(batch.id, toMapping(defs.fields, state), batch.revision), t("imp.mapped"));
  };
  useImperativeHandle(saveOnExit, () => async (requireSavedMapping) => {
    if (!defs || act.busy || tplBusy) return false;
    const changed = JSON.stringify(toMapping(defs.fields, state))
      !== JSON.stringify(toMapping(defs.fields, fromMapping(batch.mapping)));
    return (!changed && (!requireSavedMapping || !!batch.mapping)) || save();
  });

  if (!defs) return <Loading />;
  const dups = duplicateColumns(state.cols, defs.fields);
  const missing = unmappedRequired(state.cols, state.defaults, defs.fields);
  const previewCurrent = !!batch.plan && JSON.stringify(toMapping(defs.fields, state))
    === JSON.stringify(toMapping(defs.fields, fromMapping(batch.mapping)));
  const assignColumn = (column: string, previous: string | undefined, target: string) => {
    setState((current) => {
      const cols = { ...current.cols };
      if (previous) delete cols[previous];
      if (target) cols[target] = column;
      return { ...current, cols };
    });
  };
  const nameOf = (k: string) => { const d = defs.fields.find((f) => f.key === k); return d ? localName(d, locale) : k; };
  const readsAs = (f: ImportFieldDef) => f.type === "decimal" ? t("imp.mapx.type.decimal", { dec: `\u2068${state.decimal}\u2069` }) : f.type === "date" ? t("imp.mapx.type.date", { fmt: state.date }) : t(`imp.mapx.type.${f.type}`);
  const suggest = async () => { try { const s = await auth.api.suggestImportMapping(batch.id); setState(fromMapping(s.mapping)); } catch (e) { if (!auth.handleError(e)) act.setError(importError(tRef.current, e)); } };
  return (
    <Card title={t("imp.map_title")} hint={t("imp.map_hint")}>
      <label className="check"><input type="checkbox" checked={showSample} onChange={(e) => setShowSample(e.target.checked)} data-testid="imp-sample-toggle" aria-describedby="imp-sample-hint" /> {t("imp.mapx.sample_show")}</label>
      <p className="hint" id="imp-sample-hint">{t("imp.mapx.sample_hint")}</p>
      {showSample && sample === null && !sampleFailed && <p role="status">{t("imp.mapx.sample_loading")}</p>}
      {showSample && sampleFailed && <p role="status" data-testid="imp-sample-failed">{t("imp.mapx.sample_failed")}</p>}
      {missing.length > 0 && <Banner kind="warning" testId="imp-map-missing">{t("imp.mapx.missing_summary", { fields: missing.map(nameOf).join(t("list.separator")) })}</Banner>}
      {dups.size > 0 && <Banner kind="warning" testId="imp-map-dup-summary">{t("imp.mapx.dup_summary")}</Banner>}
      {!previewCurrent && <p className="hint">{t("imp.mapx.preview_pending")}</p>}
      {previewCurrent && !showSample && <p className="hint">{t("imp.mapx.preview_sample")}</p>}
      <TableViewport label={t("imp.mapx.region")} role="region"><table className="data-table import-source-mapping" data-testid="imp-mapping">
        <thead><tr>
          <th scope="col">{t("imp.mapx.source")}</th><th scope="col">{t("imp.mapx.sample")}</th>
          <th scope="col">{t("imp.mapx.target")}</th><th scope="col">{t("imp.mapx.preview")}</th>
        </tr></thead>
        <tbody>
          {headers.map((header, i) => {
            const column = String(i);
            const source = header || `#${i + 1}`;
            const targets = defs.fields.filter((f) => state.cols[f.key] === column);
            const target = targets[0];
            return <tr key={column}>
              <th scope="row"><bdi dir="auto">{source}</bdi></th>
              <td data-testid={showSample && sample ? `imp-source-sample-${i}` : undefined}>{sample?.length
                ? sample.map((row) => <div key={row.rowNo}><bdi dir="auto">{sampleText(row.cells[i] || "—")}</bdi></div>)
                : <span className="hint">{sample ? t("imp.mapx.sample_none") : "—"}</span>}</td>
              <td>{targets.length > 1
                ? <span>{targets.map((f) => localName(f, locale)).join(t("list.separator"))}</span>
                : <select aria-label={t("imp.mapx.source_target", { source: `${i + 1} · ⁨${source}⁩` })} value={target?.key ?? ""} onChange={(e) => assignColumn(column, target?.key, e.target.value)}>
                  <option value="">{t("imp.map_none")}</option>
                  {defs.fields.map((f) => <option key={f.key} value={f.key} disabled={!!state.cols[f.key] && state.cols[f.key] !== column}>{localName(f, locale)} · {t(f.required ? "imp.mapx.required" : "imp.mapx.optional")}</option>)}
                </select>}</td>
              <td>{targets.map((f) => <div key={f.key}>
                  {targets.length > 1 && <strong>{localName(f, locale)}</strong>}
                  {!(previewCurrent && sample) && <div className="hint">{readsAs(f)}</div>}
                  {previewCurrent && sample?.map((row) => {
                    const value = row.normalized?.[f.key];
                    const issue = row.issues?.find((issue) => issue.field === f.key);
                    const issueKey = issue ? `imp.issue.${issue.code}` : "";
                    const note = issue ? (t(issueKey) === issueKey ? t("imp.mapx.preview_issue") : t(issueKey)) : null;
                    return <div key={row.rowNo}><bdi dir="auto">{value == null ? "—" : sampleText(value)}</bdi>{note && <span className="hint"> · {note}</span>}</div>;
                  })}
                </div>)}
              </td>
            </tr>;
          })}
        </tbody>
      </table></TableViewport>
      <details className="import-field-assignments">
        <summary>{t("imp.mapx.field_assignments")}</summary>
        <TableViewport label={t("imp.mapx.field_assignments")} role="region"><table className="data-table">
        <thead><tr><th>{t("imp.map_field")}</th><th>{t("imp.map_column")}</th>{showSample && sample && <th>{t("imp.mapx.sample")}</th>}<th>{t("imp.map_default")}</th></tr></thead>
        <tbody>
          {defs.fields.map((f) => (
            <tr key={f.key} data-testid={`imp-map-${f.key}`}>
              <td>{localName(f, locale)}{f.required && <span aria-hidden="true" className="required"> *</span>}<p className="hint" id={`imp-req-${f.key}`}>{f.required ? t("imp.mapx.required") : t("imp.mapx.optional")}{t("list.separator")}{readsAs(f)}</p></td>
              <td>
                <div className={dups.has(state.cols[f.key] ?? "") ? "field-invalid" : undefined}>
                <select aria-label={`${localName(f, locale)} — ${t("imp.map_column")}`} aria-invalid={dups.has(state.cols[f.key] ?? "") || undefined} aria-describedby={`imp-req-${f.key}${dups.has(state.cols[f.key] ?? "") ? ` imp-dup-${f.key}` : ""}`} value={state.cols[f.key] ?? ""} onChange={(e) => setState({ ...state, cols: { ...state.cols, [f.key]: e.target.value } })}>
                  <option value="">{t("imp.map_none")}</option>
                  {headers.map((h, i) => <option key={i} value={String(i)}>{h || `#${i + 1}`}</option>)}
                </select>
                {dups.has(state.cols[f.key] ?? "") && <p className="hint" id={`imp-dup-${f.key}`} data-testid={`imp-dup-${f.key}`}>{t("imp.mapx.dup_row", { fields: (dups.get(state.cols[f.key] ?? "") ?? []).filter((k) => k !== f.key).map(nameOf).join(t("list.separator")) })}</p>}
                </div>
              </td>
              {showSample && sample && (() => { const v = sampleCells(sample, state.cols[f.key] ?? ""); return <td data-testid={`imp-sample-${f.key}`}>{v.length === 0 ? <span className="hint">{t("imp.mapx.sample_none")}</span> : v.map((x, i) => <span key={i}>{i > 0 && t("list.separator")}<bdi dir="auto">{x}</bdi></span>)}</td>; })()}
              <td><input size={14} aria-label={`${localName(f, locale)} — ${t("imp.map_default")}`} value={state.defaults[f.key] ?? ""} maxLength={f.maxLength} onChange={(e) => setState({ ...state, defaults: { ...state.defaults, [f.key]: e.target.value } })} /></td>
            </tr>
          ))}
        </tbody>
        </table></TableViewport>
      </details>
      <div className="form-row">
        <Field id="imp-decimal" size="S" label={t("imp.opt.decimal")}>
          {(a) => <select {...a} value={state.decimal} onChange={(e) => setState({ ...state, decimal: e.target.value, thousands: e.target.value === "," ? "." : "," })}>{defs.options.decimalSeparators.map((x) => <option key={x} value={x}>{x}</option>)}</select>}
        </Field>
        <Field id="imp-thousands" size="S" label={t("imp.opt.thousands")}>
          {(a) => <select {...a} value={state.thousands} onChange={(e) => setState({ ...state, thousands: e.target.value })}>{defs.options.thousandsSeparators.map((x) => <option key={x} value={x}>{x === "" ? t("imp.opt.none") : x === " " ? t("imp.opt.space") : x}</option>)}</select>}
        </Field>
        <Field id="imp-date" size="M" label={t("imp.opt.date")}>
          {(a) => <select {...a} value={state.date} onChange={(e) => setState({ ...state, date: e.target.value })}>{defs.options.dateFormats.map((x) => <option key={x} value={x}>{x}</option>)}</select>}
        </Field>
      </div>
      <fieldset disabled={act.busy || tplBusy} data-testid="imp-templates">
        <legend>{t("imp.tpl.title")}</legend>
        <p className="hint">{t("imp.tpl.hint")}</p>
        <div className="form-row">
          <Field id="imp-tpl-pick" size="L" label={t("imp.tpl.apply_label")}>
            {(a) => <select {...a} value={tplPick} onChange={(e) => { setTplPick(e.target.value); setTplNote(null); }}><option value="">{t("imp.map_none")}</option>{templates.filter((x) => !x.isRetired).map((x) => <option key={x.id} value={x.name}>{x.name} (v{x.version})</option>)}</select>}
          </Field>
          <button type="button" disabled={!tplPick} data-testid="imp-tpl-apply" onClick={() => void (async () => {
            if (tplInFlight.current) return;
            setTplBusy(true);
            try {
              const res = await auth.api.applyImportTemplate(batch.id, tplPick);
              setState(fromMapping(res.mapping));
              setTplNote(res.unmatched.length === 0 ? t("imp.tpl.applied") : t("imp.tpl.applied_unmatched", { n: String(res.unmatched.length), fields: res.unmatched.map((k) => { const d = defs.fields.find((f) => f.key === k); return d ? localName(d, locale) : k; }).join(t("list.separator")) }));
            } catch (e) { if (!auth.handleError(e)) act.setError(importError(tRef.current, e)); }
            finally { setTplBusy(false); }
          })()}>{t("imp.tpl.apply")}</button>
          <button type="button" className="danger" disabled={!tplPick} data-testid="imp-tpl-retire" onClick={() => setTplRetire(true)}>{t("imp.tpl.retire")}</button>
        </div>
        {tplNote && <p role="status" data-testid="imp-tpl-note">{tplNote}</p>}
        <div className="form-row">
          <Field id="imp-tpl-name" size="L" label={t("imp.tpl.save_label")} hint={batch.mapping ? t("imp.tpl.save_hint") : t("imp.tpl.save_first")}>
            {(a) => <input {...a} value={tplName} maxLength={100} onChange={(e) => setTplName(e.target.value)} />}
          </Field>
          <button type="button" disabled={!batch.mapping || tplName.trim() === ""} data-testid="imp-tpl-save" onClick={() => void (async () => {
            if (tplInFlight.current) return;
            setTplBusy(true);
            try {
              const name = tplName.trim().normalize("NFC");   // the server stores NFC names; look the version up under the same form
              const current = templates.find((x) => x.name === name)?.version ?? 0;
              await auth.api.saveImportTemplate(batch.id, name, current);
              setTplNote(t("imp.tpl.saved")); setTplName(""); await loadTemplates();
            } catch (e) { if (!auth.handleError(e)) { act.setError(importError(tRef.current, e)); await loadTemplates(); } }
            finally { setTplBusy(false); }
          })()}>{t("imp.tpl.save")}</button>
        </div>
      </fieldset>
      {tplRetire && (
        <ConfirmDialog title={t("imp.tpl.retire_title")} message={t("imp.tpl.retire_message", { name: tplPick })} confirmLabel={t("imp.tpl.retire")}
          onCancel={() => setTplRetire(false)} onConfirm={() => void (async () => {
            setTplRetire(false);
            if (tplInFlight.current) { act.setError(t("imp.tpl.busy")); return; }
            const version = templates.find((x) => x.name === tplPick && !x.isRetired)?.version;   // the version this screen read: the server refuses a stale one
            if (version === undefined) { act.setError(t("imp.tpl.retire_missing")); setTplPick(""); await loadTemplates(); return; }
            setTplBusy(true);
            try {
              await auth.api.retireImportTemplate(batch.adapter, tplPick, version);
              setTplNote(t("imp.tpl.retired")); setTplPick(""); await loadTemplates();
            } catch (e) { if (!auth.handleError(e)) { act.setError(importError(tRef.current, e)); await loadTemplates(); } }
            finally { setTplBusy(false); }
          })()} />
      )}
      <div className="actions">
        <button type="button" disabled={act.busy || tplBusy} onClick={() => void suggest()}>{t("imp.map_suggest")}</button>
        <button type="button" className="primary" disabled={act.busy || tplBusy} data-testid="imp-map-save" onClick={() => void save()}>{t("imp.map_save")}</button>
      </div>
    </Card>
  );
}

// ============================================================================================================================================================== plan and rows

function PlanCard({ batch }: { batch: ImportBatch }) {
  const { t } = useI18n();
  const plan = batch.plan!;
  const s = plan.summary;
  const items: [string, number][] = [["total", s.total], ["valid", s.valid], ["exact", s.exact], ["invalid", s.invalid], ["conflict", s.conflict], ["resolved", s.resolved], ["operations", s.operations], ["blocking", s.blocking]];
  return (
    <Card title={t("imp.validate_title")}>
      <dl className="metric-row" data-testid="imp-summary">
        {items.map(([k, v]) => <div key={k} className="metric-card metric-body">
          <dt className="metric-label">{t(`imp.summary.${k}`)}</dt>
          <dd className="metric-value" data-testid={`imp-summary-${k}`}>{v}</dd>
        </div>)}
      </dl>
      {plan.reconciliation.length > 0 && (
        <>
          <h3>{t("imp.recon_title")}</h3>
          <dl className="info-list" data-testid="imp-recon">
            {plan.reconciliation.map((r) => { const key = `imp.recon.${r.key}`; return <div key={r.key} className="info-row"><dt>{t(key) === key ? r.key : t(key)}</dt><dd><bdi dir="ltr">{r.value}</bdi></dd></div>; })}
          </dl>
        </>
      )}
      <Banner kind={plan.canApply ? "success" : "warning"} testId="imp-can-apply">{plan.canApply ? t("imp.can_apply") : t("imp.cannot_apply")}</Banner>
    </Card>
  );
}

const FILTERS: [string, number][] = [["all", 0], ["invalid", ImportRowStatus.invalid], ["conflict", ImportRowStatus.conflict], ["resolved", ImportRowStatus.resolved], ["exact", ImportRowStatus.exact], ["valid", ImportRowStatus.valid]];
const REPORT_FILTERS: [string, number][] = [["invalid", ImportRowStatus.invalid], ["conflict", ImportRowStatus.conflict]];

function RowsCard({ batch, act, canDecide }: { batch: ImportBatch; act: Act; canDecide: boolean }) {
  const { t } = useI18n();
  const auth = useAuth();
  const tRef = useRef(t);
  tRef.current = t;
  const [tab, setTab] = useState("rows");
  const [rowStatus, setRowStatus] = useState(0);
  const [reportStatus, setReportStatus] = useState<number>(ImportRowStatus.invalid);
  const report = tab === "report";
  const status = report ? reportStatus : rowStatus;
  const pager = usePagination([batch.id, tab, status], PAGE);
  const filterRef = useRef<HTMLSelectElement>(null);
  const { offset, limit } = pager;
  const [decisions, setDecisions] = useState<Record<number, string>>({});
  const [attempt, retry] = useState(0);
  const request = useMemo(() => ({ id: batch.id, revision: batch.revision, status, offset, limit, attempt }), [batch.id, batch.revision, status, offset, limit, attempt]);
  const [result, setResult] = useState<{ request: typeof request; page: ImportRowsPage } | { request: typeof request; error: string } | null>(null);
  const current = result?.request === request ? result : null;
  const page = current && "page" in current ? current.page : null;
  const error = current && "error" in current ? current.error : null;

  useEffect(() => {
    let alive = true;
    void (async () => {
      try {
        const page = await auth.api.importRows(request.id, { offset: request.offset, limit: request.limit, status: request.status || undefined });
        if (alive) setResult({ request, page });
      } catch (e) {
        if (alive && !auth.handleError(e)) setResult({ request, error: importError(tRef.current, e) });
      }
    })();
    return () => { alive = false; };
  }, [auth.api, auth.handleError, request]);

  const pending = useMemo(() => Object.entries(decisions), [decisions]);
  const total = result && "page" in result && result.request.id === request.id && result.request.status === status ? result.page.total : 0;
  const tableLabel = t(report ? "imp.error_report" : "imp.rows_title");
  const content = (
    <>
      <Field id="imp-rows-filter" size="M" label={t("imp.filter")}>
        {(a) => (
          <select {...a} ref={filterRef} value={status} onChange={(e) => (report ? setReportStatus : setRowStatus)(Number(e.target.value))}>
            {(report ? REPORT_FILTERS : FILTERS).map(([k, v]) => <option key={k} value={v}>{t(`imp.filter.${k}`)}</option>)}
          </select>
        )}
      </Field>
      {error ? <><Banner kind="error">{error}</Banner><button type="button" onClick={() => {
        filterRef.current?.focus();
        retry((n) => n + 1);
      }}>{t("retry")}</button></>
        : !page ? <Loading /> : page.rows.length === 0 ? <p role="status" data-testid="imp-no-rows">{t("imp.no_rows")}</p> : (
        <TableViewport label={tableLabel}><table className="data-table" data-testid="imp-rows">
          <thead><tr><th>{t("imp.row_no")}</th><th>{t("imp.row_status")}</th>{!report && <th>{t("imp.row_values")}</th>}<th>{t("imp.row_issues")}</th>{!report && <th>{t("imp.row_resolution")}</th>}</tr></thead>
          <tbody>
            {page.rows.map((r) => {
              const allowed = canDecide && (r.status === ImportRowStatus.conflict || r.status === ImportRowStatus.resolved) ? (r.allowedResolutions ?? []) : [];
              const chosen = decisions[r.rowNo] ?? r.resolution ?? "";
              return (
                <tr key={r.rowNo} data-testid={`imp-r-${r.rowNo}`}>
                  <td><bdi dir="ltr">{r.rowNo}</bdi></td>
                  <td>{t(`imp.rowstatus.${r.status}`)}</td>
                  {!report && <td><bdi dir="auto">{r.cells.slice(0, 6).map((c) => c ?? "").join(" | ")}</bdi></td>}
                  <td>
                    {(r.issues ?? []).map((i, n) => { const key = `imp.issue.${i.code}`; return <div key={n}>{t(key) === key ? t("imp.issues_generic", { code: i.code }) : t(key, { detail: i.detail ?? "" })}</div>; })}
                    {r.explanation && <div className="hint"><bdi dir="auto">{r.explanation}</bdi></div>}
                  </td>
                  {!report && <td>
                    {allowed.length > 0 ? (
                      <select aria-label={`${t("imp.row_resolution")} ${r.rowNo}`} value={chosen} onChange={(e) => setDecisions({ ...decisions, [r.rowNo]: e.target.value })}>
                        <option value="">{t("imp.resolution.none")}</option>
                        {allowed.map((a) => <option key={a} value={a}>{t(`imp.resolution.${a}`)}</option>)}
                      </select>
                    ) : r.resolution ? t(`imp.resolution.${r.resolution}`) : ""}
                  </td>}
                </tr>
              );
            })}
          </tbody>
        </table></TableViewport>
      )}
      <Pagination pager={pager} total={total} loading={!page} testId="imp-page" />
      <div className="actions">
        {!report && canDecide && (
          <button type="button" className="primary" data-testid="imp-decide" disabled={act.busy || pending.length === 0}
            onClick={() => void act.run(async () => { const r = await auth.api.setImportResolutions(batch.id, pending.map(([rowNo, action]) => ({ rowNo: Number(rowNo), action: action === "" ? null : action })), batch.revision); setDecisions({}); return r; }, t("imp.decisions_saved"))}>{t("imp.apply_decisions")}</button>
        )}
      </div>
    </>
  );
  return (
    <Card title={t("imp.rows_title")}>
      <Tabs value={tab} onChange={setTab} label={t("imp.step.validate")} tabs={[
        { id: "rows", label: t("imp.rows_title"), content: !report && content },
        { id: "report", label: t("imp.error_report"), content: report && content },
      ]} />
    </Card>
  );
}

// ============================================================================================================================================================== approval

function ApprovalCard({ batch, act, canSubmit }: { batch: ImportBatch; act: Act; canSubmit: boolean }) {
  const { t } = useI18n();
  const auth = useAuth();
  const [comment, setComment] = useState("");
  const [decisions, setDecisions] = useState<ImportDecision[]>([]);
  const [commentError, setCommentError] = useState(false);
  const status = batch.status;
  const me = auth.user?.id;
  const independent = me !== undefined && batch.createdBy !== me && batch.submittedBy !== me;
  const canApprove = auth.can("company.imports.approve");

  useEffect(() => {
    if (status === "validated") { setDecisions([]); return; }
    let alive = true;
    void auth.api.importDecisions(batch.id).then((d) => { if (alive) setDecisions(d.decisions); }).catch(() => undefined);
    return () => { alive = false; };
  }, [batch.id, batch.revision, status]); // eslint-disable-line react-hooks/exhaustive-deps

  const reject = () => {
    if (comment.trim() === "") { setCommentError(true); return; }
    setCommentError(false);
    void act.run(() => auth.api.rejectImport(batch.id, comment.trim(), batch.revision), t("imp.rejected"));
  };
  return (
    <Card title={t("imp.approval_title")} hint={t("imp.approval_hint")}>
      <div className="actions">
        {status === "validated" && canSubmit && batch.plan?.canApply && (
          <button type="button" className="primary" data-testid="imp-submit" disabled={act.busy} onClick={() => void act.run(() => auth.api.submitImport(batch.id, batch.revision), t("imp.submitted"))}>{t("imp.submit")}</button>
        )}
        {["submitted", "approved", "failed"].includes(status) && canSubmit && (
          <button type="button" data-testid="imp-withdraw" disabled={act.busy} onClick={() => void act.run(() => auth.api.withdrawImport(batch.id, batch.revision), t("imp.withdrawn"))}>{t("imp.withdraw")}</button>
        )}
      </div>
      {status === "submitted" && canApprove && (
        independent ? (
          <>
            <Field id="imp-comment" size="Fluid" label={t("imp.comment")} error={commentError ? t("imp.comment_required_reject") : undefined}>
              {(a) => <textarea {...a} rows={2} maxLength={500} value={comment} onChange={(e) => setComment(e.target.value)} />}
            </Field>
            <div className="actions">
              <button type="button" className="primary" data-testid="imp-approve" disabled={act.busy} onClick={() => void act.run(() => auth.api.approveImport(batch.id, comment.trim() || null, batch.revision), t("imp.approved"))}>{t("imp.approve")}</button>
              <button type="button" className="danger" data-testid="imp-reject" disabled={act.busy} onClick={reject}>{t("imp.reject")}</button>
            </div>
          </>
        ) : <Banner kind="info" testId="imp-sod">{t("imp.sod_note")}</Banner>
      )}
      {decisions.length > 0 && (
        <>
          <h3>{t("imp.decisions_title")}</h3>
          <ul data-testid="imp-decisions">
            {decisions.map((d, i) => <li key={i}><bdi dir="ltr">{d.atUtc.slice(0, 16).replace("T", " ")}</bdi> — {d.approved ? t("imp.decision.approved") : t("imp.decision.rejected")}{d.comment ? <>: <bdi dir="auto">{d.comment}</bdi></> : null}</li>)}
          </ul>
        </>
      )}
    </Card>
  );
}

// ============================================================================================================================================================== history and settings

function EventsCard({ id, revision }: { id: string; revision: number }) {
  const { t } = useI18n();
  const { api } = useAuth();
  const [attempt, setAttempt] = useState(0);
  const [result, setResult] = useState<{ revision: number; attempt: number; events: ImportEvent[] | null }>();
  const statusRef = useRef<HTMLDivElement>(null);
  const current = result?.revision === revision && result.attempt === attempt ? result : undefined;
  useEffect(() => {
    let alive = true;
    const finish = (events: ImportEvent[] | null) => {
      if (alive) setResult({ revision, attempt, events });
    };
    void api.importEvents(id).then(({ events }) => finish(events), () => finish(null));
    return () => { alive = false; };
  }, [api, id, revision, attempt]);
  return (
    <Card title={t("imp.events_title")}>
      <div ref={statusRef} tabIndex={-1} aria-label={t("imp.events_title")}>
        {!current && <p role="status">{t("loading")}</p>}
        {current?.events === null && (
          <Banner kind="error" testId="imp-events-error">
            {t("imp.events_error")}{" "}
            <button type="button" className="primary" onClick={() => { statusRef.current?.focus(); setAttempt((value) => value + 1); }}>{t("retry")}</button>
          </Banner>
        )}
        {current?.events?.length === 0 && <p className="hint" role="status">{t("imp.events_empty")}</p>}
        {current?.events && current.events.length > 0 && (
          <DataTable label={t("imp.events_title")} density="compact" testId="imp-events" columns={[
            { key: "kind", header: t("imp.event.col.event") },
            { key: "time", header: t("imp.event.col.when") },
          ]}>
            {current.events.map((event) => (
              <tr key={event.id}>
                <td><bdi dir="auto">{event.kind}</bdi></td>
                <td className="nowrap"><time dateTime={event.atUtc} dir="ltr">{event.atUtc.slice(0, 19).replace("T", " ")}</time></td>
              </tr>
            ))}
          </DataTable>
        )}
      </div>
    </Card>
  );
}

function SettingsCard() {
  const { t } = useI18n();
  const auth = useAuth();
  const tRef = useRef(t);
  tRef.current = t;
  const [settings, setSettings] = useState<ImportSettings | null>(null);
  const [retention, setRetention] = useState("30");
  const [pending, setPending] = useState("30");
  const canView = auth.can("company.imports.view");
  const canConfigure = auth.can("company.imports.configure");
  const load = useCallback(async () => {
    const s = await auth.api.getImportSettings();
    setSettings(s.settings); setRetention(String(s.settings.retentionDays)); setPending(String(s.settings.pendingExpiryDays));
  }, [auth.api]);
  const act = useAction(load);
  useEffect(() => { if (canView) void load().catch((e) => { if (!auth.handleError(e)) act.setError(importError(tRef.current, e)); }); }, [canView]); // eslint-disable-line react-hooks/exhaustive-deps
  if (!canView || !settings) return null;
  const valid = /^\d{1,4}$/.test(retention) && Number(retention) >= 1 && /^\d{1,4}$/.test(pending) && Number(pending) >= 1;
  return (
    <Card title={t("imp.settings_title")}>
      {act.error && <Banner kind="error" testId="imp-settings-error">{act.error}</Banner>}
      {act.notice && <Banner kind="success">{act.notice}</Banner>}
      <Field id="imp-retention" size="S" label={t("imp.settings_retention")}>
        {(a) => <input {...a} inputMode="numeric" value={retention} disabled={!canConfigure} onChange={(e) => setRetention(e.target.value)} />}
      </Field>
      <Field id="imp-pending" size="S" label={t("imp.settings_pending")}>
        {(a) => <input {...a} inputMode="numeric" value={pending} disabled={!canConfigure} onChange={(e) => setPending(e.target.value)} />}
      </Field>
      {canConfigure && (
        <div className="actions">
          <button type="button" className="primary" disabled={act.busy || !valid} data-testid="imp-settings-save" onClick={() => void act.run(() => auth.api.putImportSettings(Number(retention), Number(pending), settings.revision), t("imp.settings_saved"))}>{t("imp.settings_save")}</button>
          <button type="button" disabled={act.busy} data-testid="imp-maintain" onClick={() => void act.run(async () => { const r = await auth.api.runImportMaintenance(); act.setNotice(t("imp.maintenance_done", { expired: String(r.expired), purged: String(r.purged) })); return r; }, t("imp.maintenance_done", { expired: "0", purged: "0" }))}>{t("imp.run_maintenance")}</button>
        </div>
      )}
    </Card>
  );
}
