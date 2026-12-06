import { useI18n } from "@hasm/ui";
import { useEffect, useId, useRef, useState, type KeyboardEvent } from "react";
import { MAX_PINS, togglePin } from "./quickAccess/model";
import "./PinnedCommandsDialog.css";

interface Props {
  /** Commands the user may use right now, in registry order: id and localized label. Nothing else is ever offered. */
  candidates: { id: string; label: string }[];
  initial: string[];
  /** Ids of every command that exists in the registry (any company, any permission). A pinned id outside this set is stale (the command no longer exists) and is dropped on save. */
  known: ReadonlySet<string>;
  onSave: (ids: string[]) => void;
  onReset: () => void;
  onCancel: () => void;
  /** Element to focus when the dialog closes (the control that led here). */
  returnFocus: () => HTMLElement | null;
}

/** Choose up to six pinned commands (R5-4a). Presentation only: ids of commands the user may already see; saved device-locally by the caller; never grants anything. */
export function PinnedCommandsDialog({ candidates, initial, known, onSave, onReset, onCancel, returnFocus }: Props) {
  const { t } = useI18n();
  const title = useId();
  const ids = candidates.map((c) => c.id);
  const [sel, setSel] = useState<string[]>(() => initial.filter((x) => ids.includes(x)));
  // Pins this user may not use in the current company but that EXIST are kept in storage when saving (they may be allowed in another company) but are neither shown nor counted; pins of commands that no longer exist are dropped, so they never take an invisible slot.
  const hidden = initial.filter((x) => !ids.includes(x) && known.has(x));
  const root = useRef<HTMLDivElement>(null);
  const back = useRef(returnFocus);
  useEffect(() => {
    // The page behind a modal dialog is inert (no focus, pointer or keyboard); it is not remounted and its input and selection stay.
    const shell = document.querySelector<HTMLElement>(".app-shell");
    shell?.setAttribute("inert", "");
    root.current?.querySelector<HTMLElement>("input")?.focus();
    return () => { shell?.removeAttribute("inert"); requestAnimationFrame(() => { back.current()?.focus(); }); };
  }, []);
  const onKey = (e: KeyboardEvent) => {
    if (e.key === "Escape") { e.preventDefault(); e.stopPropagation(); onCancel(); return; }
    if (e.key !== "Tab") return;
    const items = Array.from(root.current?.querySelectorAll<HTMLElement>("button:not([disabled]), input:not([disabled])") ?? []);
    if (items.length === 0) return;
    const first = items[0]!; const last = items[items.length - 1]!;
    if (e.shiftKey && document.activeElement === first) { e.preventDefault(); last.focus(); }
    else if (!e.shiftKey && document.activeElement === last) { e.preventDefault(); first.focus(); }
  };
  const full = sel.length >= MAX_PINS;                       // the cap counts only the pins this user can see and tick here; hidden ones never take a slot
  return (
    <div className="dialog-backdrop" data-testid="qa-backdrop">
      <div ref={root} role="dialog" aria-modal="true" aria-labelledby={title} className="dialog pinned-dialog" data-testid="qa-dialog" onKeyDown={onKey}>
        <h2 id={title}>{t("qa.dialog_title")}</h2>
        <p className="hint">{t("qa.dialog_hint", { max: String(MAX_PINS) })}</p>
        <div className="pinned-dialog-options">
          <fieldset>
            <legend>{t("qa.dialog_legend")}</legend>
            {candidates.map((c) => (
              <div key={c.id} className="field"><label className="check"><input type="checkbox" data-testid={`qa-opt-${c.id.replace(/\./g, "-")}`} checked={sel.includes(c.id)}
                disabled={!sel.includes(c.id) && full} onChange={() => setSel(togglePin(sel, c.id, ids))} /> {c.label}</label></div>
            ))}
          </fieldset>
        </div>
        <p role="status" data-testid="qa-count">{t("qa.count", { n: String(sel.length), max: String(MAX_PINS) })}</p>
        <div className="actions">
          <button type="button" onClick={onCancel}>{t("cancel")}</button>
          <button type="button" data-testid="qa-reset" onClick={onReset}>{t("qa.reset")}</button>
          <button type="button" className="primary" data-testid="qa-save" onClick={() => onSave([...sel, ...hidden])}>{t("qa.save")}</button>
        </div>
      </div>
    </div>
  );
}
