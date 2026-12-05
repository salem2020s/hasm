import { useI18n } from "@hasm/ui";
import { useEffect, useId, useRef, useState } from "react";
import { MAX_PINS, togglePin } from "./quickAccess/model";

interface Props {
  /** Commands the user may use right now, in registry order: id and localized label. Nothing else is ever offered. */
  candidates: { id: string; label: string }[];
  initial: string[];
  onSave: (ids: string[]) => void;
  onReset: () => void;
  onCancel: () => void;
  /** Element to focus when the dialog closes (the control that led here). */
  returnFocus: () => HTMLElement | null;
}

/** Choose up to six pinned commands (R5-4a). Presentation only: ids of commands the user may already see; saved device-locally by the caller; never grants anything. */
export function PinnedCommandsDialog({ candidates, initial, onSave, onReset, onCancel, returnFocus }: Props) {
  const { t } = useI18n();
  const title = useId();
  const ids = candidates.map((c) => c.id);
  const [sel, setSel] = useState<string[]>(() => initial.filter((x) => ids.includes(x)));
  const first = useRef<HTMLInputElement>(null);
  const back = useRef(returnFocus);
  useEffect(() => {
    first.current?.focus();
    return () => { requestAnimationFrame(() => { back.current()?.focus(); }); };
  }, []);
  const full = sel.length >= MAX_PINS;
  return (
    <div className="dialog-backdrop" data-testid="qa-backdrop">
      <div role="dialog" aria-modal="true" aria-labelledby={title} className="dialog" data-testid="qa-dialog" onKeyDown={(e) => { if (e.key === "Escape") onCancel(); }}>
        <h2 id={title}>{t("qa.dialog_title")}</h2>
        <p className="hint">{t("qa.dialog_hint", { max: String(MAX_PINS) })}</p>
        <fieldset>
          <legend>{t("qa.dialog_legend")}</legend>
          {candidates.map((c, i) => (
            <div key={c.id} className="field"><label className="check"><input ref={i === 0 ? first : undefined} type="checkbox" data-testid={`qa-opt-${c.id.replace(/\./g, "-")}`} checked={sel.includes(c.id)}
              disabled={!sel.includes(c.id) && full} onChange={() => setSel(togglePin(sel, c.id, ids))} /> {c.label}</label></div>
          ))}
        </fieldset>
        <p role="status" data-testid="qa-count">{t("qa.count", { n: String(sel.length), max: String(MAX_PINS) })}</p>
        <div className="actions">
          <button type="button" onClick={onCancel}>{t("cancel")}</button>
          <button type="button" data-testid="qa-reset" onClick={onReset}>{t("qa.reset")}</button>
          <button type="button" className="primary" data-testid="qa-save" onClick={() => onSave(sel)}>{t("qa.save")}</button>
        </div>
      </div>
    </div>
  );
}
