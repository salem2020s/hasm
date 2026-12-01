import { PREFERENCE_KEYS, useI18n, usePreferenceStore, usePreferenceVersion } from "@hasm/ui";
import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from "react";
import { useAuth } from "../auth";
import { WIDGETS, type WidgetDef } from "./registry";
import { addWidget, effectiveIds, moveWidget, readWidgetIds, removeWidget } from "./widgetsModel";

/** The widgets the signed-in user may use (permission-filtered; an unavailable widget is never offered). */
export function useAvailableWidgets(defs: readonly WidgetDef[] = WIDGETS): WidgetDef[] {
  const auth = useAuth();
  return useMemo(() => defs.filter((d) => d.allowed(auth.canAny)), [defs, auth]);
}

function useWidgetIds() {
  const store = usePreferenceStore();
  const version = usePreferenceVersion();
  const read = useCallback((): string[] | null => { try { return readWidgetIds(store?.get(PREFERENCE_KEYS.workspaceWidgets)); } catch { return null; } }, [store]);
  const [stored, setStored] = useState<string[] | null>(read);
  // The server answer after sign-in, or another user's cache wiped at sign-out / user switch: read again (never write here).
  useEffect(() => { if (version > 0) setStored(read()); }, [version, read]);
  const commit = useCallback((next: string[] | null) => {
    setStored(next);
    try { if (next === null) store?.remove(PREFERENCE_KEYS.workspaceWidgets); else store?.set(PREFERENCE_KEYS.workspaceWidgets, { ids: next }); } catch { /* best effort */ }
  }, [store]);
  return [stored, commit] as const;
}

/**
 * Widget framework (W2-S6, D-307): the bottom-panel widget area. Shows the user's widgets in their order (default: every available one); add, remove, reorder (buttons: keyboard and pointer operable) and reset
 * are presentation only and are stored per user through the preference store. Only widgets the user may use are rendered or offered; values come only from each widget's authorized service.
 */
export function WidgetsPanel({ defs = WIDGETS }: { defs?: readonly WidgetDef[] }) {
  const { t } = useI18n();
  const auth = useAuth();
  const available = useAvailableWidgets(defs);
  const [stored, commit] = useWidgetIds();
  const ids = useMemo(() => available.map((d) => d.id), [available]);
  const shown = effectiveIds(stored, ids);
  const byId = useMemo(() => new Map(available.map((d) => [d.id, d] as const)), [available]);
  const owner = `${auth.user?.id ?? ""}:${auth.companyId ?? ""}`;
  const authRef = useRef(auth);
  authRef.current = auth;
  const onError = useCallback((e: unknown) => { authRef.current.handleError(e); }, []);
  const root = useRef<HTMLDivElement>(null);
  const hidden = ids.filter((id) => !shown.includes(id));
  const set = (next: string[]) => commit(next);
  // After a move the pressed button may become disabled (first/last position): keep focus on a control that is still enabled (the opposite move button of the same widget).
  const focusAfter = useRef<string | null>(null);
  useLayoutEffect(() => {
    const id = focusAfter.current;
    focusAfter.current = null;
    if (id) document.querySelector<HTMLElement>(`[data-testid="${id}"]`)?.focus();
  });
  const move = (id: string, delta: -1 | 1) => {
    const next = moveWidget(shown, id, delta), at = next.indexOf(id);
    const edge = delta < 0 ? at === 0 : at === next.length - 1;
    focusAfter.current = `widget-${edge ? (delta < 0 ? "down" : "up") : delta < 0 ? "up" : "down"}-${id}`;
    set(next);
  };

  return (
    <div className="widgets" data-testid="widgets-panel" ref={root} tabIndex={-1}>
      <div className="widgets-toolbar" role="group" aria-label={t("widgets.customize")}>
        {hidden.map((id) => (
          <button key={id} type="button" className="ghost" data-testid={`widget-add-${id}`} onClick={() => set(addWidget(shown, id, ids))}>{t("widgets.add", { name: t(byId.get(id)!.titleKey) })}</button>
        ))}
        {stored !== null && <button type="button" className="ghost" data-testid="widgets-reset" onClick={() => commit(null)}>{t("widgets.reset")}</button>}
      </div>
      {shown.length === 0 && <p data-testid="widgets-empty">{t("widgets.empty")}</p>}
      {shown.map((id, i) => {
        const def = byId.get(id)!;
        const name = t(def.titleKey);
        return (
          <section key={id} className="widget" aria-labelledby={`widget-title-${id}`} data-testid={`widget-${id}`}>
            <header className="widget-header">
              <h3 id={`widget-title-${id}`} className="widget-title">{name}</h3>
              <span className="widget-actions">
                <button type="button" className="ghost" data-testid={`widget-up-${id}`} disabled={i === 0} aria-label={t("widgets.move_up", { name })} title={t("widgets.move_up", { name })} onClick={() => move(id, -1)}><span aria-hidden="true">↑</span></button>
                <button type="button" className="ghost" data-testid={`widget-down-${id}`} disabled={i === shown.length - 1} aria-label={t("widgets.move_down", { name })} title={t("widgets.move_down", { name })} onClick={() => move(id, 1)}><span aria-hidden="true">↓</span></button>
                <button type="button" className="ghost" data-testid={`widget-remove-${id}`} aria-label={t("widgets.remove", { name })} title={t("widgets.remove", { name })} onClick={() => { set(removeWidget(shown, id)); root.current?.focus(); }}><span aria-hidden="true">✕</span></button>
              </span>
            </header>
            <div className="widget-body">{def.render({ api: auth.api, owner, onError })}</div>
          </section>
        );
      })}
    </div>
  );
}
