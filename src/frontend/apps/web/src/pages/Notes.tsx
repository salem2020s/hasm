import { ApiError, type PersonalNote, type PersonalNoteSummary } from "@hasm/api-client";
import { useI18n } from "@hasm/ui";
import { useCallback, useEffect, useRef, useState, type FormEvent } from "react";
import { useAuth } from "../auth";
import { Banner, Card, ConfirmDialog, errorText, Field, Loading, PageHeader } from "../components";
import { formatDateTime } from "../format";
import { useReportUnsaved } from "../unsaved";
import { useDisplayFormat } from "../useDisplayFormat";

/**
 * Personal notes (W2-S8, D-296 P2, D-306). ONE implementation for the Web app and the Windows Desktop app. The notes belong to the signed-in user alone: the server takes the owner from the session,
 * answers "not found" for anything that is not the caller's own, enforces the limits, the company membership and the revision (optimistic concurrency); this screen only mirrors the limits for convenience.
 * Notes are not accounting records: nothing here posts, reserves or changes any financial or inventory data. The text is shown only here (never in a title, a toast or a log).
 * Several groups of related information do not exist on this screen (a list and one editor), so it has no tabs.
 */
export const MAX_TITLE = 200;
export const MAX_BODY = 15000;
type Filter = "all" | "personal" | "company";
const NEW = "new";

interface Draft { title: string; body: string; scope: "personal" | "company" }
const blank = (): Draft => ({ title: "", body: "", scope: "personal" });

export function NotesPage() {
  const { t } = useI18n();
  const auth = useAuth();
  const { format } = useDisplayFormat();
  const [filter, setFilter] = useState<Filter>("all");
  const [list, setList] = useState<PersonalNoteSummary[] | undefined>(undefined);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [selected, setSelected] = useState<string | null>(null);        // a note id, NEW, or null
  const [loaded, setLoaded] = useState<PersonalNote | null>(null);      // the saved state of the selected note (null for a new one)
  const [draft, setDraft] = useState<Draft>(blank());
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [titleError, setTitleError] = useState<string | null>(null);
  const [conflict, setConflict] = useState(false);
  const [notice, setNotice] = useState<string | null>(null);
  const [askDelete, setAskDelete] = useState(false);
  const [leaving, setLeaving] = useState<null | (() => void)>(null);       // the action waiting for the user to agree to discard the unsaved text
  const seq = useRef(0);
  const titleRef = useRef<HTMLInputElement>(null);
  const companyId = auth.companyId;

  const dirty = selected !== null && (selected === NEW ? draft.title !== "" || draft.body !== "" : !!loaded && (draft.title !== loaded.title || draft.body !== loaded.body));
  useReportUnsaved("notes", dirty, t("notes.unsaved_label"));

  const loadList = useCallback(async (f: Filter) => {
    const n = ++seq.current;
    try {
      const rows = await auth.api.listNotes(f === "personal" ? "personal" : f === "company" && companyId ? { companyId } : "all");
      if (n !== seq.current) return;
      setList(rows); setLoadError(null);
    } catch (e) {
      if (n !== seq.current || auth.handleError(e)) return;
      setLoadError(errorText(t, e));
    }
  }, [auth, companyId, t]);
  useEffect(() => { void loadList(filter); }, [loadList, filter]);

  const fail = (e: unknown) => { if (!auth.handleError(e)) setError(errorText(t, e, "notes.error.")); };

  /** Runs `action` now, or after the user agreed to discard the unsaved text (a click inside the page; leaving the page is guarded by the shell). */
  const guardLeave = (action: () => void) => { if (dirty) setLeaving(() => action); else action(); };

  const open = (id: string) => { if (id !== selected || conflict) guardLeave(() => void load(id)); };
  const load = async (id: string) => {
    setError(null); setTitleError(null); setConflict(false); setNotice(null);
    setBusy(true);
    try {
      const n = await auth.api.getNote(id);
      setLoaded(n); setDraft({ title: n.title, body: n.body, scope: n.companyId ? "company" : "personal" }); setSelected(n.id);
    } catch (e) { fail(e); } finally { setBusy(false); }
  };

  const startNew = () => guardLeave(() => {
    setError(null); setTitleError(null); setConflict(false); setNotice(null);
    setLoaded(null); setDraft(blank()); setSelected(NEW);
    setTimeout(() => titleRef.current?.focus(), 0);
  });

  /** QA-008: leave the editor and return to the list; unsaved text is never discarded silently (the same confirmation as switching notes). */
  const back = () => guardLeave(() => { setError(null); setTitleError(null); setConflict(false); setNotice(null); setLoaded(null); setDraft(blank()); setSelected(null); });

  const discard = () => { setError(null); setTitleError(null); setConflict(false); setDraft(loaded ? { title: loaded.title, body: loaded.body, scope: loaded.companyId ? "company" : "personal" } : blank()); };

  const save = async (e: FormEvent) => {
    e.preventDefault();
    if (busy || selected === null) return;
    setError(null); setNotice(null);
    const title = draft.title.trim();
    if (!title) { setTitleError(t("notes.error.title_required")); titleRef.current?.focus(); return; }
    if (title.length > MAX_TITLE) { setTitleError(t("notes.error.title_too_long")); return; }
    if (draft.body.length > MAX_BODY) { setError(t("notes.error.body_too_long")); return; }
    setTitleError(null);
    setBusy(true);
    try {
      const saved = selected === NEW
        ? await auth.api.createNote({ title, body: draft.body, companyId: draft.scope === "company" ? companyId : null })
        : await auth.api.updateNote(selected, { title, body: draft.body }, loaded!.revision);
      setLoaded(saved); setSelected(saved.id); setDraft({ title: saved.title, body: saved.body, scope: saved.companyId ? "company" : "personal" });
      setConflict(false); setNotice(t("notes.saved"));
      await loadList(filter);
    } catch (err) {
      if (err instanceof ApiError && err.status === 412) setConflict(true);
      else if (err instanceof ApiError && err.code === "title_required") setTitleError(errorText(t, err, "notes.error."));
      else fail(err);
    } finally { setBusy(false); }
  };

  const remove = async () => {
    if (!loaded) return;
    setBusy(true); setAskDelete(false); setError(null);
    try {
      await auth.api.deleteNote(loaded.id, loaded.revision);
      setSelected(null); setLoaded(null); setDraft(blank()); setConflict(false);
      setNotice(t("notes.deleted"));
      await loadList(filter);
    } catch (err) {
      if (err instanceof ApiError && err.status === 412) setConflict(true);
      else fail(err);
    } finally { setBusy(false); }
  };

  const whenText = (iso: string) => formatDateTime(iso, format);
  const scopeText = (id: string | null) => (id === null ? t("notes.scope.personal") : id === companyId ? t("notes.scope.this_company") : t("notes.scope.other_company"));

  if (list === undefined && loadError === null) return <Loading />;
  return (
    <div>
      <PageHeader title={t("notes.title")} description={t("notes.subtitle")} actions={<button type="button" className="primary" data-testid="notes-new" onClick={startNew}>{t("notes.new")}</button>} />
      {loadError !== null && <Banner kind="error" testId="notes-load-error">{t("notes.load_error")} {loadError} <button type="button" className="link" onClick={() => void loadList(filter)}>{t("picker.retry")}</button></Banner>}
      {notice && <Banner kind="success" testId="notes-notice">{notice}</Banner>}
      {error && <Banner kind="error" testId="notes-error">{error}</Banner>}
      <div className="notes-layout">
        <Card title={t("notes.list")} className="notes-list-card">
          <Field id="notes-filter" size="M" label={t("notes.filter")}>
            {(aria) => (
              <select {...aria} data-testid="notes-filter" value={filter} onChange={(e) => setFilter(e.target.value as Filter)}>
                <option value="all">{t("notes.filter.all")}</option>
                <option value="personal">{t("notes.filter.personal")}</option>
                {companyId && <option value="company">{t("notes.filter.company")}</option>}
              </select>
            )}
          </Field>
          {list && list.length === 0 && <p className="hint" data-testid="notes-empty">{t("notes.empty")}</p>}
          {list && list.length > 0 && (
            <ul className="notes-list" aria-label={t("notes.list")} data-testid="notes-list">
              {list.map((n) => (
                <li key={n.id}>
                  <button type="button" className="notes-item" data-testid={`note-${n.id}`} aria-current={n.id === selected ? "true" : undefined} onClick={() => open(n.id)}>
                    <bdi className="notes-item-title" dir="auto">{n.title || t("notes.untitled")}</bdi>
                    <span className="hint notes-item-meta"><bdi dir="ltr">{whenText(n.updatedAtUtc)}</bdi> · {scopeText(n.companyId)}</span>
                  </button>
                </li>
              ))}
            </ul>
          )}
        </Card>
        <Card title={t("notes.editor")} className="notes-editor-card">
          {selected === null && <p className="hint" data-testid="notes-pick">{t("notes.pick")}</p>}
          {selected !== null && (
            <form className="form-grid" onSubmit={(e) => void save(e)} noValidate data-testid="notes-form" aria-busy={busy}>
              {conflict && (
                <Banner kind="warning" testId="notes-conflict">{t("notes.conflict")} {selected !== NEW && <button type="button" className="link" data-testid="notes-reload" onClick={() => { setConflict(false); void load(selected); }}>{t("notes.reload")}</button>}</Banner>
              )}
              <Field id="note-title" size="L" label={t("notes.field.title")} required error={titleError ?? undefined}>
                {(aria) => <input {...aria} ref={titleRef} type="text" dir="auto" maxLength={MAX_TITLE} value={draft.title} data-testid="note-title" onChange={(e) => setDraft({ ...draft, title: e.target.value })} />}
              </Field>
              <Field id="note-body" size="Fluid" label={t("notes.field.body")} hint={t("notes.chars", { n: draft.body.length, max: MAX_BODY })}>
                {(aria) => <textarea {...aria} rows={12} dir="auto" maxLength={MAX_BODY} value={draft.body} data-testid="note-body" onChange={(e) => setDraft({ ...draft, body: e.target.value })} />}
              </Field>
              {selected === NEW ? (
                <Field id="note-scope" size="M" label={t("notes.field.scope")} hint={t("notes.scope.hint")}>
                  {(aria) => (
                    <select {...aria} data-testid="note-scope" value={draft.scope} onChange={(e) => setDraft({ ...draft, scope: e.target.value as Draft["scope"] })}>
                      <option value="personal">{t("notes.scope.personal")}</option>
                      {companyId && <option value="company">{t("notes.scope.company")}</option>}
                    </select>
                  )}
                </Field>
              ) : (
                loaded && <p className="hint" data-testid="note-scope-text">{scopeText(loaded.companyId)} · {t("notes.updated")}: <bdi dir="ltr">{whenText(loaded.updatedAtUtc)}</bdi></p>
              )}
              <div className="actions">
                <button type="button" data-testid="note-back" disabled={busy} onClick={back}>{t("u19acct.back")}</button>
                <button type="submit" className="primary" data-testid="note-save" disabled={busy}>{t("notes.save")}</button>
                <button type="button" data-testid="note-discard" disabled={busy || !dirty} onClick={discard}>{t("notes.cancel")}</button>
                {selected !== NEW && <button type="button" className="danger" data-testid="note-delete" disabled={busy} onClick={() => setAskDelete(true)}>{t("notes.delete")}</button>}
              </div>
            </form>
          )}
        </Card>
      </div>
      {leaving && <ConfirmDialog title={t("unsaved.title")} message={t("unsaved.message", { sections: t("notes.unsaved_label") })} confirmLabel={t("unsaved.discard")} cancelLabel={t("unsaved.stay")} onConfirm={() => { const run = leaving; setLeaving(null); run(); }} onCancel={() => setLeaving(null)} />}
      {askDelete && <ConfirmDialog title={t("notes.delete_title")} message={t("notes.delete_message")} confirmLabel={t("notes.delete_confirm")} onConfirm={() => void remove()} onCancel={() => setAskDelete(false)} />}
    </div>
  );
}
