import { useCallback, useEffect, useRef, useState, type KeyboardEvent } from "react";
import { assistantBus, assistantDocuments, type OpenDocument } from "./events";
import { END_TEXT, JOURNAL_EXPLANATIONS, JOURNAL_GUIDE, JOURNAL_GUIDE_VERSION, type Lang } from "./guideContent";
import { createDomHighlighter, locateTarget, targetPresent, type LocateOutcome } from "./highlight";
import { currentStep, type State } from "./procedure";
import { PROCEDURES } from "./procedures";
import { createSession, docKey, type Session } from "./session";

/**
 * The guided-procedure host (UI slice 7a-1 engine, 7b journal pilot, D-370/D-371). A LAZY chunk requested only while "Interactive guided assistance" is on, so the engine, the journal procedure and its
 * bilingual content exist only for a user who chose them. It only READS the open document (a registered projection) and the typed events; it renders the procedure in the assistance panel with
 * pause / resume / skip / restart / dismiss and an explicit Locate. It never presses, types into or submits a host control: the user does every action, and a step completes only from the matching event.
 * Text comes from `guideContent` (bilingual data) and from `t` (interface strings of the catalog, passed in so this folder keeps its strict import allowlist).
 *
 * The session outlives the panel: closing, folding or hiding the panel (Focus Mode, the Information tab) PAUSES it, and reopening shows the same step to resume. Ending is explicit: dismiss, finish,
 * the document closing, switching the choice off, sign-out or a company switch (`assistantBus.clear()`; paused sessions listen through `onClear`).
 */
export type Translate = (key: string, params?: Record<string, string | number>) => string;
interface Props {
  pageId: string | undefined;
  t: Translate;
  lang: Lang;
  /** False while the panel is hidden behind another tab: the running procedure pauses (hidden activity completes nothing). */
  active?: boolean;
}

/** State of the one guidance session of this browser tab (the lazy module is a singleton). */
interface Shared { session: Session | undefined; dismissed: Set<string>; listener: ((s: State | undefined) => void) | undefined; last: "completed" | "completedWithSkips" | undefined; offClear: (() => void) | undefined }
const shared: Shared = { session: undefined, dismissed: new Set(), listener: undefined, last: undefined, offClear: undefined };

const pick = <T,>(v: { readonly ar: T; readonly en: T }, lang: Lang): T => v[lang];

function release(): void {
  shared.offClear?.(); shared.offClear = undefined;
  shared.session?.teardown("document_closed");
  shared.session = undefined;
}

export default function GuidedHost({ pageId, t, lang, active = true }: Props) {
  const procedure = PROCEDURES.find((p) => p.pageId === pageId);
  const [open, setOpen] = useState<OpenDocument | undefined>(() => assistantDocuments.current());
  const [view, setView] = useState<State | undefined>(() => shared.session?.state);
  const [last, setLastState] = useState(shared.last);
  const [startFailed, setStartFailed] = useState(false);
  const [locateFailed, setLocateFailed] = useState<Exclude<LocateOutcome, "located"> | null>(null);
  const rootRef = useRef<HTMLDivElement>(null);
  const setLast = (v: Shared["last"]) => { shared.last = v; setLastState(v); };

  useEffect(() => { setOpen(assistantDocuments.current()); return assistantDocuments.watch(() => setOpen(assistantDocuments.current())); }, []);
  // The panel closing or being replaced PAUSES a running procedure (same step on return); it stays subscribed to nothing while paused.
  useEffect(() => {
    shared.listener = setView; setView(shared.session?.state);
    return () => { if (shared.listener === setView) shared.listener = undefined; shared.session?.pause(); };
  }, []);
  useEffect(() => { if (!active) shared.session?.pause(); }, [active]);

  const doc = open && open.pageId === pageId ? open : undefined;
  const docId = doc ? docKey(doc.doc) : null;

  // The document the session belongs to was closed or replaced (a saved new entry opens under its real id): end the session; a verified result is remembered for the user to read.
  useEffect(() => {
    const s = shared.session;
    if (!s?.state || docKey(s.state.doc) === docId) return;
    const phase = s.state.phase;
    release();
    if (phase === "completed" || phase === "completedWithSkips") setLast(phase);
    setView(undefined);
  }, [docId]);

  const shown = view && docId !== null && docKey(view.doc) === docId ? view : undefined;
  useEffect(() => { setLocateFailed(null); }, [shown?.cursor, shown?.phase]);   // an explanation belongs to the step it answered

  const start = useCallback(() => {
    if (!doc || !procedure) return;
    release();
    const target = doc.doc;
    const adapter = {
      doc: target,
      snapshot: () => {
        const cur = assistantDocuments.current();
        if (!cur || docKey(cur.doc) !== docKey(target)) return undefined;
        const p = cur.projection();
        return { status: p.status, revision: p.revision, targetPresent: (id: string) => targetPresent(id) };
      },
      highlight: createDomHighlighter(),
    };
    const s = createSession({ bus: assistantBus, adapter, enabled: () => true, onChange: (st) => shared.listener?.(st), dismissed: shared.dismissed });
    shared.session = s;
    // A reset of guidance (switching the choice off, sign-out, a company switch) ends even a paused session.
    shared.offClear = assistantBus.onClear(() => { shared.dismissed.clear(); shared.last = undefined; s.teardown("assistance_disabled"); if (shared.session === s) shared.session = undefined; });
    setLast(undefined);
    const created = s.start(procedure);
    setStartFailed(!created);
    setView(created);
  }, [doc, procedure]);

  const session = shared.session;
  const onKey = (e: KeyboardEvent) => { if (e.key === "Escape" && shown?.phase === "active") { e.stopPropagation(); session?.pause(); } };

  // ---- what to say when there is nothing to run
  const hidden = <span hidden data-testid="assist-guided-engine" data-procedures={PROCEDURES.filter((p) => p.pageId === pageId).length} />;
  if (!procedure) return <>{hidden}<p data-testid="guide-none">{t("guide.none_page")}</p></>;
  if (!doc) return <>{hidden}<p data-testid="guide-nodoc">{t("guide.open_doc")}</p>{last && <p role="status" data-testid="guide-last">{t(last === "completed" ? "guide.completed" : "guide.completed_skips")}</p>}</>;

  const proj = doc.projection();
  const dismissed = shared.dismissed.has(docId as string);
  const phase = shown?.phase;
  const offer = !shown && !dismissed && proj.editable && proj.status === "draft";
  const step = shown ? currentStep(shown) : undefined;
  const stepText = step ? JOURNAL_GUIDE.steps[step.id] : undefined;
  const total = procedure.steps.length;
  const explanation = shown?.rejection?.code ? JOURNAL_EXPLANATIONS[shown.rejection.code] : undefined;
  const running = phase === "active" || phase === "paused";
  const finished = phase === "completed" || phase === "completedWithSkips" || phase === "ended";

  // The ONE primary control keeps its place (and so the keyboard focus) while its meaning follows the state: Start, Pause, Resume, Restart.
  const primary = offer ? { label: "guide.start", run: start }
    : phase === "active" ? { label: "guide.pause", run: () => session?.pause() }
    : phase === "paused" ? { label: "guide.resume", run: () => session?.resume() }
    : finished ? { label: "guide.restart", run: () => session?.restart() }
    : undefined;

  const live = phase === "active" && step ? `${t("guide.step_of", { n: (shown?.cursor ?? 0) + 1, total })}: ${pick(stepText?.title ?? JOURNAL_GUIDE.title, lang)}`
    : phase === "paused" ? t("guide.paused")
    : phase === "completed" ? t("guide.completed")
    : phase === "completedWithSkips" ? t("guide.completed_skips")
    : phase === "ended" && shown?.endReason ? pick(END_TEXT[shown.endReason] ?? END_TEXT.document_closed!, lang)
    : phase === "dismissed" || (!shown && dismissed) ? t("guide.dismissed")
    : !shown && last ? t(last === "completed" ? "guide.completed" : "guide.completed_skips")   // the procedure just finished on this entry's earlier (unsaved) form: its result stays readable
    : "";

  return (
    <div className="guide" ref={rootRef} tabIndex={-1} data-testid="guide" data-phase={phase ?? "idle"} lang={lang} dir={lang === "ar" ? "rtl" : "ltr"} onKeyDown={onKey}>
      {hidden}
      <h4 className="guide-title">{pick(JOURNAL_GUIDE.title, lang)}</h4>
      {!shown && <p className="guide-intro" data-testid="guide-intro">{pick(JOURNAL_GUIDE.intro, lang)}</p>}
      {!shown && !offer && !dismissed && <p data-testid="guide-unavailable">{t(proj.status !== "draft" ? "guide.not_draft" : "guide.read_only")}</p>}
      {startFailed && !shown && <p data-testid="guide-start-failed">{t("guide.start_failed")}</p>}
      {running && shown && (
        <div className="guide-step" data-testid="guide-step" data-step={step?.id}>
          <p className="guide-progress" data-testid="guide-progress">{t("guide.step_of", { n: shown.cursor + 1, total })}</p>
          {stepText && <><h5 className="guide-step-title">{pick(stepText.title, lang)}</h5><p className="guide-step-body">{pick(stepText.body, lang)}</p></>}
          {shown.blocked === "target_missing" && <p className="field-error" data-testid="guide-blocked">{t("guide.blocked")}</p>}
        </div>
      )}
      <p className={phase === "active" ? "guide-status visually-hidden" : "guide-status"} role="status" aria-live="polite" data-testid="guide-live">{live}</p>   {/* while a step is shown the visible heading says the same; the region still announces it */}
      {explanation && shown && (
        <div className="guide-explain" role="status" aria-live="polite" data-testid="guide-explain" data-code={shown.rejection?.code}>
          <p className="guide-explain-head">{t("guide.explain")}</p>
          <p>{pick(explanation.meaning, lang)}</p>
          <p><strong>{t("guide.fix")}</strong> {pick(explanation.fix, lang)}</p>
        </div>
      )}
      {locateFailed && phase === "active" && <p className="hint" role="status" data-testid="guide-locate-note" data-reason={locateFailed}>{t(locateFailed === "unauthorized" ? "guide.locate_unauthorized" : "guide.locate_unavailable")}</p>}
      {(primary || (running && shown)) && (
        <div className="guide-actions" role="group" aria-label={t("guide.controls")}>
          {primary && <button key="primary" type="button" className={offer ? "primary" : undefined} data-testid="guide-primary" onClick={primary.run}>{t(primary.label)}</button>}
          {phase === "active" && <button type="button" data-testid="guide-skip" onClick={() => session?.skip()}>{t("guide.skip")}</button>}
          {phase === "active" && step && <button type="button" data-testid="guide-locate" onClick={() => { const r = locateTarget(step.target, doc); setLocateFailed(r === "located" ? null : r); }}>{t("guide.locate")}</button>}
          {running && <button type="button" data-testid="guide-restart" onClick={() => session?.restart()}>{t("guide.restart")}</button>}
          {running && <button type="button" data-testid="guide-dismiss" onClick={() => { session?.dismiss(); rootRef.current?.focus(); }}>{t("guide.dismiss")}</button>}
        </div>
      )}
      <p className="guide-note" data-testid="guide-unreviewed" data-content-status={JOURNAL_GUIDE_VERSION.status} data-content-version={JOURNAL_GUIDE_VERSION.version}>{t("guide.unreviewed")}</p>
    </div>
  );
}

// The engine travels with this lazy chunk (a host created for another module reaches it through the same dynamic import).
export * from "./engine";
