import { ApiError, type FlowModeDraft, type FlowModeDraftInput, type FlowModePolicy } from "@hasm/api-client";
import { UserName, useUserNames } from "../components/UserName";
import { TableViewport, Tabs, useI18n } from "@hasm/ui";
import { useCallback, useEffect, useRef, useState, type FormEvent } from "react";
import { useAuth } from "../auth";
import { Banner, Card, ConfirmDialog, errorText, Field, fieldErrors, Loading, PageHeader, useFailureText } from "../components";
import { formatDateTime } from "../format";
import { useReportUnsaved } from "../unsaved";
import { useDisplayFormat } from "../useDisplayFormat";

/**
 * Company mode policy per business flow (Phase 3.13 G7, D-314, D-317, D-321). ONE implementation for the Web app and the Windows Desktop app. The screen only manages policy DRAFTS and their approval:
 * it activates nothing (no document flow is activated yet). Every decision that matters is the server's: permissions (company.flowmode.view / .configure / .approve), the closed list of flows, the allowed
 * modes, the independence of the approver (never the creator, last editor or submitter), the refusal of "both modes" until the reconciliation-evidence mechanism exists, and the revision (If-Match).
 * The screen mirrors what it can for convenience and shows the server's refusal text. Permission checks here only decide what is SHOWN.
 * Tabs: "Policies and drafts" (effective policy per flow, the drafts and the editor) and "History" (the approved versions): two meaningful groups.
 * Stale-user isolation: the screen is keyed by user and company (a new instance for another user or company), and every await re-checks an epoch that also ends on unmount, before any state change.
 */
export const FLOWS = ["sales_outbound", "purchase_inbound"] as const;   // the closed list owned by the server (BusinessFlows); the server validates it again
const MAX_REASON = 500;
const NEW = "new";
type Mode = "" | "direct" | "separate" | "both";
interface Form { flow: string; mode: Mode; reason: string; ack: string }
const blank = (): Form => ({ flow: "", mode: "", reason: "", ack: "" });
const modeOf = (d: { allowDirect: boolean; allowSeparate: boolean }): Mode => (d.allowDirect && d.allowSeparate ? "both" : d.allowDirect ? "direct" : d.allowSeparate ? "separate" : "");
const toForm = (d: FlowModeDraft): Form => ({ flow: d.flow, mode: modeOf(d), reason: d.reason, ack: d.acknowledgementText ?? "" });
const toInput = (f: Form): FlowModeDraftInput => ({ flow: f.flow, allowDirect: f.mode === "direct" || f.mode === "both", allowSeparate: f.mode === "separate" || f.mode === "both", reason: f.reason.trim(), acknowledgementText: f.mode === "both" && f.ack.trim() !== "" ? f.ack.trim() : null });
type Dialog = null | "approve" | "reject" | "cancel";

function FlowModeScreen() {
  const { t } = useI18n();
  const auth = useAuth();
  const { format } = useDisplayFormat();
  const canConfigure = auth.can("company.flowmode.configure");
  const canApprove = auth.can("company.flowmode.approve");
  const epoch = useRef(0);
  useEffect(() => { epoch.current++; return () => { epoch.current++; }; }, []);   // ends every call still in flight when the screen goes away

  const [policies, setPolicies] = useState<FlowModePolicy[] | undefined>(undefined);
  const [drafts, setDrafts] = useState<FlowModeDraft[]>([]);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [tab, setTab] = useState("policies");
  const [historyFlow, setHistoryFlow] = useState("");
  const [selected, setSelected] = useState<string | null>(null);   // a draft id, NEW, or null
  const [loaded, setLoaded] = useState<FlowModeDraft | null>(null);
  const [form, setForm] = useState<Form>(blank());
  const [busy, setBusy] = useState(false);
  const { text: error, fail, set: setError } = useFailureText();
  const [fieldFailure, setFieldFailure] = useState<unknown>(null);
  const [conflict, setConflict] = useState(false);
  const [notice, setNotice] = useState<string | null>(null);
  const [localErrors, setLocalErrors] = useState<Record<string, string>>({});
  const [dialog, setDialog] = useState<Dialog>(null);
  const [rejectReason, setRejectReason] = useState("");
  const [leaving, setLeaving] = useState<null | (() => void)>(null);
  const flowRef = useRef<HTMLSelectElement>(null);

  const readOnly = selected !== NEW && (loaded === null || loaded.status !== "draft" || !canConfigure);
  const dirty = selected !== null && !readOnly && (selected === NEW ? form.flow !== "" || form.mode !== "" || form.reason !== "" || form.ack !== "" : loaded !== null && JSON.stringify(form) !== JSON.stringify(toForm(loaded)));
  useReportUnsaved("flow-mode", dirty, t("fm.unsaved_label"));
  const fields = fieldFailure === null ? {} : fieldErrors(t, fieldFailure, "fm");
  const fieldError = (k: string): string | undefined => localErrors[k] ?? (readOnly && k === "reason" ? undefined : fields[k]);

  const clearMessages = () => { setError(null); setFieldFailure(null); setConflict(false); setNotice(null); setLocalErrors({}); };

  const loadAll = useCallback(async () => {
    const mine = epoch.current;
    try {
      const [p, d] = await Promise.all([auth.api.listFlowModePolicies(), auth.api.listFlowModeDrafts()]);
      if (mine !== epoch.current) return;
      setPolicies(p); setDrafts(d); setLoadError(null);
    } catch (e) {
      if (mine !== epoch.current || auth.handleError(e)) return;
      setLoadError(errorText(t, e, "fm.error."));
    }
  }, [auth, t]);
  useEffect(() => { void loadAll(); }, [loadAll]);

  const show = (d: FlowModeDraft) => { setLoaded(d); setForm(toForm(d)); setSelected(d.id); };

  /** One mutation: busy flag, messages, 412 handling, and the epoch check after EVERY await before any state change. */
  const run = async <T,>(action: () => Promise<T>, onDone: (r: T) => string): Promise<boolean> => {
    if (busy) return false;
    const mine = epoch.current;
    clearMessages(); setBusy(true);
    try {
      const r = await action();
      if (mine !== epoch.current) return false;
      const message = onDone(r);
      await loadAll();
      if (mine !== epoch.current) return false;
      setNotice(message);
      return true;
    } catch (e) {
      if (mine !== epoch.current) return false;
      if (auth.handleError(e)) return false;
      if (e instanceof ApiError && e.status === 412) { setConflict(true); setDialog(null); }
      else { fail(e, "fm.error."); setFieldFailure(e); }
      return false;
    } finally { if (mine === epoch.current) setBusy(false); }
  };

  const guardLeave = (action: () => void) => { if (dirty) setLeaving(() => action); else action(); };

  const load = async (id: string) => {
    if (busy) return;
    const mine = epoch.current;
    clearMessages(); setBusy(true);
    try {
      const d = await auth.api.getFlowModeDraft(id);
      if (mine !== epoch.current) return;
      show(d);
    } catch (e) {
      if (mine !== epoch.current || auth.handleError(e)) return;
      fail(e, "fm.error.");
    } finally { if (mine === epoch.current) setBusy(false); }
  };
  const open = (id: string) => { if (id !== selected || conflict) guardLeave(() => void load(id)); };
  const startNew = () => guardLeave(() => { clearMessages(); setLoaded(null); setForm(blank()); setSelected(NEW); setTab("policies"); setTimeout(() => flowRef.current?.focus(), 0); });
  const discard = () => { clearMessages(); setForm(loaded ? toForm(loaded) : blank()); };

  const validate = (): boolean => {
    const errs: Record<string, string> = {};
    if (!form.flow) errs.flow = t("field.required");
    if (!form.mode) errs.allowedModes = t("field.at_least_one_mode");
    if (form.reason.trim() === "") errs.reason = t("field.required");
    else if (form.reason.trim().length > MAX_REASON) errs.reason = t("field.fm.invalid_text");
    setLocalErrors(errs);
    return Object.keys(errs).length === 0;
  };

  const save = (e: FormEvent) => {
    e.preventDefault();
    if (busy || readOnly || selected === null) return;
    setNotice(null); setError(null); setFieldFailure(null); setConflict(false);
    if (!validate()) return;
    const input = toInput(form);
    void run(() => (selected === NEW ? auth.api.createFlowModeDraft(input) : auth.api.updateFlowModeDraft(selected, input, loaded!.revision)), (d) => { show(d); return t("fm.saved"); });
  };

  const submit = () => { if (loaded) void run(() => auth.api.submitFlowModeDraft(loaded.id, loaded.revision), (d) => { show(d); return t("fm.submitted"); }); };
  const approve = () => { const d = loaded; setDialog(null); if (d) void run(() => auth.api.approveFlowModeDraft(d.id, d.revision), (p) => { setLoaded({ ...d, status: "approved" }); return t("fm.approved_ok", { version: p.version }); }).then((ok) => { if (ok) void reloadSelected(d.id); }); };
  /** The dialog stays open until the server accepted the rejection, so a refusal of the reason is shown there (never on the read-only Reason field). */
  const reject = () => { const d = loaded; const r = rejectReason.trim(); if (d) void run(() => auth.api.rejectFlowModeDraft(d.id, d.revision, r), (x) => { show(x); return t("fm.rejected_ok"); }).then((ok) => { if (ok) { setDialog(null); setRejectReason(""); } }); };
  const cancel = () => { const d = loaded; setDialog(null); if (d) void run(() => auth.api.cancelFlowModeDraft(d.id, d.revision), (x) => { show(x); return t("fm.cancelled_ok"); }); };

  /** After an approval the draft is read again so the decision data shown comes from the server, not from this screen. */
  const reloadSelected = async (id: string) => {
    const mine = epoch.current;
    try {
      const d = await auth.api.getFlowModeDraft(id);
      if (mine !== epoch.current) return;
      show(d);
    } catch { /* the notice stays; the list was already reloaded */ }
  };

  const userNames = useUserNames(!!loaded && selected !== NEW);
  const whenText = (iso: string | null) => (iso ? formatDateTime(iso, format) : "");
  const who = (id: string | null) => (id ? <UserName id={id} names={userNames} /> : null);
  const modesText = (d: { allowDirect: boolean; allowSeparate: boolean }) => (modeOf(d) ? t(`fm.mode.short.${modeOf(d)}`) : "\u2014");
  const flowText = (f: string) => { const k = `fm.flow.${f}`; return t(k) === k ? f : t(k); };

  if (policies === undefined && loadError === null) return <Loading />;
  const effective = (flow: string) => (policies ?? []).filter((p) => p.flow === flow).sort((a, b) => b.version - a.version)[0];
  const sortedDrafts = [...drafts].sort((a, b) => b.updatedAtUtc.localeCompare(a.updatedAtUtc));
  const history = (policies ?? []).filter((p) => historyFlow === "" || p.flow === historyFlow).sort((a, b) => a.flow.localeCompare(b.flow) || b.version - a.version);
  const modeOptions: Array<"direct" | "separate" | "both"> = form.mode === "both" ? ["direct", "separate", "both"] : ["direct", "separate"];   // "both" is never offered, only shown when an existing draft (made outside this screen) already has it
  const policiesInvalid = Object.keys(localErrors).length > 0 || Object.keys(fields).length > 0;

  const policiesTab = (
    <div>
      <div className="notes-layout">
        <div>
          {FLOWS.map((f) => {
            const e = effective(f);
            return (
              <Card key={f} title={`${t("fm.current")}: ${flowText(f)}`}>
                <div data-testid={`fm-effective-${f}`}>
                  {!e ? <p className="hint">{t("fm.current_none")}</p> : (
                    <dl className="detail-list">
                      <dt>{t("fm.version")}</dt><dd><bdi dir="ltr">{e.version}</bdi></dd>
                      <dt>{t("fm.modes")}</dt><dd>{modesText(e)}</dd>
                      <dt>{t("fm.reason")}</dt><dd><bdi dir="auto">{e.reason}</bdi></dd>
                      <dt>{t("fm.approved_by")}</dt><dd>{who(e.approvedBy)} · <bdi dir="ltr">{whenText(e.approvedAtUtc)}</bdi></dd>
                    </dl>
                  )}
                </div>
              </Card>
            );
          })}
          <Card title={t("fm.drafts")}>
            {sortedDrafts.length === 0 ? <p className="hint" data-testid="fm-drafts-empty">{t("fm.drafts_empty")}</p> : (
              <TableViewport label={t("fm.drafts")}><table className="data-table" data-testid="fm-drafts">
                <thead><tr><th>{t("fm.flow")}</th><th>{t("fm.modes")}</th><th>{t("fm.status")}</th><th>{t("fm.updated")}</th></tr></thead>
                <tbody>
                  {sortedDrafts.map((d) => (
                    <tr key={d.id} data-testid={`fm-draft-row-${d.id}`} aria-current={d.id === selected ? "true" : undefined}>
                      <td><button type="button" className="link" data-testid={`fm-draft-${d.id}`} onClick={() => open(d.id)}>{flowText(d.flow)}</button></td>
                      <td>{modesText(d)}</td>
                      <td>{t(`fm.status.${d.status}`)}</td>
                      <td className="nowrap"><bdi dir="ltr">{whenText(d.updatedAtUtc)}</bdi></td>
                    </tr>
                  ))}
                </tbody>
              </table></TableViewport>
            )}
          </Card>
        </div>
        <Card title={selected === null ? t("fm.editor") : `${t("fm.editor")}${loaded ? ` · ${t(`fm.status.${loaded.status}`)}` : ""}`}>
          {selected === null && <p className="hint" data-testid="fm-pick">{t("fm.pick")}</p>}
          {selected !== null && (
            <form className="form-grid" onSubmit={save} noValidate data-testid="fm-form" aria-busy={busy}>
              {conflict && <Banner kind="warning" testId="fm-conflict">{t("fm.conflict")} {selected !== NEW && <button type="button" className="link" data-testid="fm-reload" onClick={() => guardLeave(() => void load(selected))}>{t("fm.reload")}</button>}</Banner>}
              {!canConfigure && <p className="hint" data-testid="fm-view-only">{t("fm.view_only")}</p>}
              <Field id="fm-flow" size="M" label={t("fm.flow")} required error={fieldError("flow")}>
                {(aria) => (
                  <select {...aria} ref={flowRef} data-testid="fm-flow" value={form.flow} disabled={readOnly || selected !== NEW} onChange={(e) => setForm({ ...form, flow: e.target.value })}>
                    <option value="">{t("picker.none")}</option>
                    {FLOWS.map((f) => <option key={f} value={f}>{flowText(f)}</option>)}
                  </select>
                )}
              </Field>
              <fieldset className="field" aria-describedby="fm-modes-hint" data-testid="fm-modes">
                <legend>{t("fm.field.modes")}<span aria-hidden="true" className="required"> *</span></legend>
                {modeOptions.map((m) => (
                  <label key={m} className="radio-row">
                    <input type="radio" name="fm-mode" value={m} data-testid={`fm-mode-${m}`} checked={form.mode === m} disabled={readOnly || m === "both"} onChange={() => setForm({ ...form, mode: m, ack: m === "both" ? form.ack : "" })} /> {t(`fm.mode.${m}`)}
                  </label>
                ))}
                <p id="fm-modes-hint" className="hint" data-testid="fm-both-unavailable">{t("fm.both_unavailable")}</p>
                {form.mode === "both" && <Banner kind="warning" testId="fm-both-existing">{t("fm.both_existing")}</Banner>}
                {fieldError("allowedModes") && <p className="field-error" role="alert">{fieldError("allowedModes")}</p>}
              </fieldset>
              <Field id="fm-reason" size="Fluid" label={t("fm.field.reason")} required error={fieldError("reason")} hint={t("fm.chars", { n: form.reason.length, max: MAX_REASON })}>
                {(aria) => <textarea {...aria} rows={4} dir="auto" maxLength={MAX_REASON} data-testid="fm-reason" value={form.reason} readOnly={readOnly} onChange={(e) => setForm({ ...form, reason: e.target.value })} />}
              </Field>
              {form.mode === "both" && (
                <Field id="fm-ack" size="Fluid" label={t("fm.field.ack")} error={fieldError("acknowledgementText")}>
                  {(aria) => <textarea {...aria} rows={3} dir="auto" maxLength={1000} data-testid="fm-ack" value={form.ack} readOnly={readOnly} onChange={(e) => setForm({ ...form, ack: e.target.value })} />}
                </Field>
              )}
              {loaded && selected !== NEW && (
                <dl className="detail-list" data-testid="fm-meta">
                  <dt>{t("fm.created_by")}</dt><dd>{who(loaded.createdBy)} · <bdi dir="ltr">{whenText(loaded.createdAtUtc)}</bdi></dd>
                  <dt>{t("fm.last_edited_by")}</dt><dd>{who(loaded.lastEditedBy)} · <bdi dir="ltr">{whenText(loaded.updatedAtUtc)}</bdi></dd>
                  {loaded.submittedBy && <><dt>{t("fm.submitted_by")}</dt><dd>{who(loaded.submittedBy)} · <bdi dir="ltr">{whenText(loaded.submittedAtUtc)}</bdi></dd></>}
                  {loaded.decidedBy && <><dt>{t("fm.decided_by")}</dt><dd>{who(loaded.decidedBy)} · <bdi dir="ltr">{whenText(loaded.decidedAtUtc)}</bdi></dd></>}
                  {loaded.decisionReason && <><dt>{t("fm.decision_reason")}</dt><dd><bdi dir="auto">{loaded.decisionReason}</bdi></dd></>}
                </dl>
              )}
              {loaded?.status === "submitted" && canApprove && <p className="hint" data-testid="fm-independence">{t("fm.independence_hint")}</p>}
              <div className="actions">
                {!readOnly && <button type="submit" className="primary" data-testid="fm-save" disabled={busy || conflict}>{t("fm.save")}</button>}
                {!readOnly && <button type="button" data-testid="fm-discard" disabled={busy || conflict || !dirty} onClick={discard}>{t("fm.discard")}</button>}
                {loaded?.status === "draft" && canConfigure && <button type="button" data-testid="fm-submit" disabled={busy || conflict || dirty} title={dirty ? t("fm.save_first") : undefined} onClick={submit}>{t("fm.submit")}</button>}
                {loaded?.status === "submitted" && canApprove && <button type="button" className="primary" data-testid="fm-approve" disabled={busy || conflict} onClick={() => setDialog("approve")}>{t("fm.approve")}</button>}
                {loaded?.status === "submitted" && canApprove && <button type="button" data-testid="fm-reject" disabled={busy || conflict} onClick={() => { setError(null); setFieldFailure(null); setDialog("reject"); }}>{t("fm.reject")}</button>}
                {(loaded?.status === "draft" || loaded?.status === "submitted") && canConfigure && <button type="button" className="danger" data-testid="fm-cancel" disabled={busy || conflict} onClick={() => setDialog("cancel")}>{t("fm.cancel_draft")}</button>}
              </div>
            </form>
          )}
        </Card>
      </div>
    </div>
  );

  const historyTab = (
    <Card title={t("fm.history_title")}>
      <Field id="fm-history-flow" size="M" label={t("fm.history_filter")}>
        {(aria) => (
          <select {...aria} data-testid="fm-history-flow" value={historyFlow} onChange={(e) => setHistoryFlow(e.target.value)}>
            <option value="">{t("fm.history_all")}</option>
            {FLOWS.map((f) => <option key={f} value={f}>{flowText(f)}</option>)}
          </select>
        )}
      </Field>
      {history.length === 0 ? <p className="hint" data-testid="fm-history-empty">{t("fm.history_empty")}</p> : (
        <TableViewport label={t("fm.history_title")}><table className="data-table" data-testid="fm-history">
          <thead><tr><th>{t("fm.flow")}</th><th>{t("fm.version")}</th><th>{t("fm.modes")}</th><th>{t("fm.reason")}</th><th>{t("fm.approved_by")}</th><th>{t("fm.approved_at")}</th></tr></thead>
          <tbody>
            {history.map((p) => (
              <tr key={p.id} data-testid={`fm-policy-${p.flow}-${p.version}`}>
                <td>{flowText(p.flow)}</td><td className="nowrap"><bdi dir="ltr">{p.version}</bdi></td><td>{modesText(p)}</td><td><bdi dir="auto">{p.reason}</bdi></td><td>{who(p.approvedBy)}</td><td className="nowrap"><bdi dir="ltr">{whenText(p.approvedAtUtc)}</bdi></td>
              </tr>
            ))}
          </tbody>
        </table></TableViewport>
      )}
    </Card>
  );

  return (
    <div>
      <PageHeader title={t("fm.title")} description={t("fm.subtitle")} actions={canConfigure ? <button type="button" className="primary" data-testid="fm-new" onClick={startNew}>{t("fm.new")}</button> : undefined} />
      <Banner kind="info" testId="fm-inert">{t("fm.inert")}</Banner>
      {loadError !== null && <Banner kind="error" testId="fm-load-error">{t("fm.load_error")} {loadError} <button type="button" className="link" onClick={() => void loadAll()}>{t("picker.retry")}</button></Banner>}
      {notice && <Banner kind="success" testId="fm-notice">{notice}</Banner>}
      {error && <Banner kind="error" testId="fm-error">{error}</Banner>}
      <Tabs label={t("fm.tabs_label")} value={tab} onChange={setTab} testId="fm-tabs"
        tabs={[
          { id: "policies", label: t("fm.tab.policies"), content: policiesTab, dirty, invalid: policiesInvalid },
          { id: "history", label: t("fm.tab.history"), content: historyTab },
        ]} />
      {leaving && <ConfirmDialog title={t("unsaved.title")} message={t("unsaved.message", { sections: t("fm.unsaved_label") })} confirmLabel={t("unsaved.discard")} cancelLabel={t("unsaved.stay")} onConfirm={() => { const go = leaving; setLeaving(null); go(); }} onCancel={() => setLeaving(null)} />}
      {dialog === "approve" && loaded && <ConfirmDialog title={t("fm.approve_title")} message={t("fm.approve_message", { flow: flowText(loaded.flow), modes: modesText(loaded) })} confirmLabel={t("fm.approve")} onConfirm={approve} onCancel={() => setDialog(null)} />}
      {dialog === "cancel" && loaded && <ConfirmDialog title={t("fm.cancel_title")} message={t("fm.cancel_message")} confirmLabel={t("fm.cancel_draft")} onConfirm={cancel} onCancel={() => setDialog(null)} />}
      {dialog === "reject" && loaded && (
        <ConfirmDialog title={t("fm.reject_title")} message={t("fm.reject_message")} confirmLabel={t("fm.reject")} confirmDisabled={rejectReason.trim() === ""} onConfirm={reject} onCancel={() => { setDialog(null); setRejectReason(""); }}>
          <Field id="fm-reject-reason" size="Fluid" label={t("fm.reject_reason")} required>
            {(aria) => <input {...aria} dir="auto" maxLength={MAX_REASON} data-testid="fm-reject-reason" value={rejectReason} onChange={(e) => setRejectReason(e.target.value)} />}
          </Field>
          {error && <Banner kind="error" testId="fm-reject-error">{error}</Banner>}
        </ConfirmDialog>
      )}
    </div>
  );
}

/** The screen is a NEW instance for every user and company (nothing of an earlier user or company survives in its state). */
export function FlowModePolicyPage() {
  const auth = useAuth();
  return <FlowModeScreen key={`${auth.user?.id ?? ""}|${auth.companyId ?? ""}`} />;
}
