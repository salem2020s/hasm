import { useI18n } from "@hasm/ui";
import { useEffect, useReducer, useRef, useState, type KeyboardEvent, type MutableRefObject } from "react";
import { parseAmount } from "../amountInput";
import { applyNumerals, type DisplayFormat } from "../format";
import { useDisplayFormat } from "../useDisplayFormat";
import { MAX_ENTRY_DIGITS } from "./decimal";
import { OP_SIGN, calcReducer, copyText, currentText, initialCalc, insertText, MAX_PRECISION, type CalcAction, type CalcState, type Op } from "./calcState";
import { checkInsert, insertInto, targetLabel } from "./insertTarget";
import type { CalcFocusControl, CalcPlacement } from "./calcWindow";

/** Latin text -> shown text (company numeral preference, real minus sign). The canonical text stays Latin. */
const shown = (text: string, f: Pick<DisplayFormat, "numeralSystem">) => applyNumerals(text.replace(/^-/, "−"), f);
/**
 * Pasted text -> canonical Latin text, with the SAME rules as every amount field (QA-03, amountInput.ts): "." is the decimal mark, "," and spaces are
 * grouping marks that must be well formed ("1,000" is 1000, "1,23" is refused), Arabic-Indic digits and separators are read, ambiguous text is refused.
 * One leading minus (hyphen or U+2212) is allowed. Returns null when the text cannot be read with certainty.
 */
export function parsePasted(text: string): { value: string } | { error: "invalid" | "too_large" } {
  const m = /^[\s‎‏]*([-−]?)(.*)$/s.exec(text)!;
  const r = parseAmount(m[2]!, { maxFraction: MAX_ENTRY_DIGITS, maxIntegerDigits: MAX_ENTRY_DIGITS });
  if (!r.ok) return { error: r.error === "too_large" || r.error === "too_precise" ? "too_large" : "invalid" };
  if (r.value.replace(".", "").length > MAX_ENTRY_DIGITS) return { error: "too_large" };
  return { value: m[1] ? `-${r.value}` : r.value };
}

const KEY_OPS: Record<string, Op> = { "+": "+", "-": "-", "*": "*", "/": "/", "×": "*", "÷": "/", "−": "-" };
type Key = { k: "digit"; d: string } | { k: "point" } | { k: "op"; op: Op } | { k: "equals" } | { k: "negate" } | { k: "back" } | { k: "clear" } | { k: "percent" };
/** The approved keypad (Revision 3 package): four columns, left to right in both languages (digits and operators are never mirrored). */
const PAD: Key[][] = [
  [{ k: "clear" }, { k: "back" }, { k: "negate" }, { k: "op", op: "/" }],
  [{ k: "digit", d: "7" }, { k: "digit", d: "8" }, { k: "digit", d: "9" }, { k: "op", op: "*" }],
  [{ k: "digit", d: "4" }, { k: "digit", d: "5" }, { k: "digit", d: "6" }, { k: "op", op: "-" }],
  [{ k: "digit", d: "1" }, { k: "digit", d: "2" }, { k: "digit", d: "3" }, { k: "op", op: "+" }],
  [{ k: "percent" }, { k: "digit", d: "0" }, { k: "point" }, { k: "equals" }],
];
const OP_ID: Record<Op, string> = { "+": "add", "-": "sub", "*": "mul", "/": "div" };

type Note = { key: string; params?: Record<string, string> } | null;

const writeClipboard = async (text: string): Promise<boolean> => { try { await navigator.clipboard.writeText(text); return true; } catch { return false; } };

interface PanelProps {
  state: CalcState;
  dispatch: (a: CalcAction) => void;
  /** Placement controls live in the floating title bar or the docked panel header. */
  mode: CalcPlacement;
  onOtherDock?: () => void;
  onToggleMode?: () => void;
  /** No free room beside the editor for the default floating place: Float is unavailable (aria-disabled) and says why, the calculator stays docked. */
  floatBlocked?: boolean;
  /** Message key shown once when the panel appears (for example why the calculator was docked). */
  notice?: string | null;
  /** When set, the Float button takes focus once (after a mode switch moved the panel). */
  focusRef?: MutableRefObject<CalcFocusControl | null>;
  /** The opted-in numeric field the user last focused (tracked above the panel, so it is known when the panel opens), or null. */
  target: HTMLInputElement | null;
}

/**
 * Calculator panel (W2-S5, D-291; redesigned in UI slice 5 on the approved Revision 3 package): the figure field is read-only (keys and paste are handled explicitly, so a result is never edited as text);
 * exact decimal arithmetic (BigInt, no floating point), keyboard / Numpad and keypad operable, copy, history and an EXPLICIT "Insert into field" for opted-in numeric fields (insertTarget.ts). It reads no
 * application data and never creates, posts or changes anything by itself; it makes no API call.
 */
export function CalculatorPanel({ state, dispatch, mode, onToggleMode, onOtherDock, floatBlocked, notice, focusRef, target }: PanelProps) {
  const { t } = useI18n();
  const { format } = useDisplayFormat();
  const [note, setNote] = useState<Note>(null);
  const displayRef = useRef<HTMLInputElement>(null);
  const panelRef = useRef<HTMLDivElement>(null);
  const timer = useRef<number | undefined>(undefined);
  useEffect(() => () => window.clearTimeout(timer.current), []);
  useEffect(() => {
    const control = focusRef?.current;
    if (!control || mode === "floating") return;
    focusRef.current = null;
    panelRef.current?.querySelector<HTMLElement>(`[data-testid="${control}"]`)?.focus();
  }, [focusRef, mode]);

  useEffect(() => { if (notice) flash({ key: notice }); }, [notice]);   // eslint-disable-line react-hooks/exhaustive-deps
  const text = currentText(state);
  const copy = copyText(state);
  const insertValue = insertText(state);
  const check = checkInsert(target, insertValue);
  const label = (p: Key): string => {
    switch (p.k) {
      case "digit": return applyNumerals(p.d, format);
      case "point": return ".";
      case "op": return OP_SIGN[p.op];
      case "equals": return "=";
      case "negate": return "±";
      case "back": return "⌫";
      case "clear": return "C";
      case "percent": return "%";
    }
  };
  const aria = (p: Key): string | undefined => {
    switch (p.k) {
      case "point": return t("calc.point");
      case "op": return t(`calc.op.${OP_ID[p.op]}`);
      case "equals": return t("calc.equals");
      case "negate": return t("calc.negate");
      case "back": return t("calc.backspace");
      case "clear": return t("calc.clear");
      case "percent": return t("calc.percent");
      default: return undefined;
    }
  };
  const act = (a: CalcAction) => { setNote(null); dispatch(a); };
  const press = (p: Key) => {
    displayRef.current?.focus(); // keys typed after a keypad click go to the display
    switch (p.k) {
      case "digit": return act({ type: "digit", d: p.d });
      case "point": return act({ type: "point" });
      case "op": return act({ type: "op", op: p.op });
      case "equals": return act({ type: "equals" });
      case "negate": return act({ type: "negate" });
      case "back": return act({ type: "backspace" });
      case "clear": return act({ type: "clear" });
      case "percent": return act({ type: "percent" });
    }
  };
  const flash = (n: Note) => { setNote(n); window.clearTimeout(timer.current); timer.current = window.setTimeout(() => setNote(null), 3000); };
  const doCopy = async (value: string | null = copy) => {
    if (value === null) return;
    flash({ key: (await writeClipboard(value)) ? "calc.copied" : "calc.copy_failed" });
  };
  /** EXPLICIT insertion (button or Ctrl+Enter): through the field's normal onChange; refused (with the reason) for anything that is not an opted-in, editable field. */
  const doInsert = () => {
    const r = insertInto(target, insertValue);
    if (r.ok) flash({ key: "calc.inserted", params: { field: targetLabel(r.el) } });
    else flash({ key: `calc.refused.${r.reason}` });
  };
  const onKey = (e: KeyboardEvent<HTMLInputElement>) => {
    const k = e.key;
    if ((e.ctrlKey || e.metaKey) && k === "Enter") { e.preventDefault(); doInsert(); return; }
    if (e.ctrlKey || e.metaKey || e.altKey) return;
    const op = KEY_OPS[k];
    const latin = k.replace(/[٠-٩]/g, (c) => String(c.charCodeAt(0) - 0x0660)).replace(/[۰-۹]/g, (c) => String(c.charCodeAt(0) - 0x06f0));
    if (/^\d$/.test(latin)) { e.preventDefault(); act({ type: "digit", d: latin }); }
    // The Numpad decimal key sends a comma on some keyboard layouts: it is the decimal point here, like the period key.
    else if (k === "." || k === "\u066b" || e.code === "NumpadDecimal") { e.preventDefault(); act({ type: "point" }); }
    else if (k === "Backspace") { e.preventDefault(); act({ type: "backspace" }); }
    else if (k === "%") { e.preventDefault(); act({ type: "percent" }); }
    else if (op) {
      e.preventDefault(); setNote(null);
      if (op === "-" && state.entry === "" && state.acc === null) dispatch({ type: "negate" }); // a leading minus starts a negative number
      else dispatch({ type: "op", op });
    } else if (k === "Enter" || k === "=") { e.preventDefault(); act({ type: "equals" }); }
    else if (k === "Escape" && (state.entry !== "" || state.acc !== null || state.error)) { e.preventDefault(); e.stopPropagation(); act({ type: "clear" }); }
  };
  const pending = state.trace ? shown(state.trace, format) : "";
  const exact = insertValue !== null && check.ok && insertValue !== text ? insertValue : null;
  const hint = (() => {
    if (!target) return t("calc.target_none");
    if (!check.ok && insertValue !== null && (check.reason === "read_only" || check.reason === "negative" || check.reason === "not_opted_in")) return t(`calc.refused.${check.reason}`);
    return t("calc.target", { field: targetLabel(target) });
  })();
  const noteText = state.error ? t(`calc.error.${state.error}`) : note ? t(note.key, note.params) : "";

  return (
    <div ref={panelRef} className="calc" data-testid="calculator" data-calc-root data-mode={mode} role="group" aria-label={t("calc.title")}>
      <div className="calc-body">
        <div className="calc-main">
          <div className="calc-top">
            {mode !== "floating" && onToggleMode && <button type="button" className="calc-bar-btn" data-testid="calc-mode" aria-disabled={floatBlocked || undefined} title={floatBlocked ? t("calc.float_no_room") : undefined} onClick={floatBlocked ? () => flash({ key: "calc.float_no_room" }) : onToggleMode}>{t("calc.float")}</button>}
            {onOtherDock && <button type="button" className="calc-bar-btn" data-testid="calc-placement" onClick={onOtherDock}>{t(mode === "side" ? "calc.placement.bottom" : "calc.placement.side")}</button>}
            <div className="calc-trace" data-testid="calc-trace" dir="ltr" aria-hidden={pending ? undefined : true}>{pending || " "}</div>
          </div>
          <input
            ref={displayRef} className="calc-display" data-testid="calc-display" dir="ltr" inputMode="decimal" autoComplete="off" spellCheck={false}
            aria-label={t("calc.display")} value={shown(text, format)}
            readOnly onKeyDown={onKey}
            onCopy={(e) => { if (copy !== null) { e.preventDefault(); e.clipboardData.setData("text/plain", copy); } }}
            onPaste={(e) => {
              e.preventDefault();
              const r = parsePasted(e.clipboardData.getData("text"));
              if ("error" in r) { setNote({ key: r.error === "too_large" ? "calc.paste_large" : "calc.paste_invalid" }); return; } // refused: nothing changes
              act({ type: "set", text: r.value });
            }}
          />
          <div className="visually-hidden" role="status" aria-live="polite" data-testid="calc-result-live">{state.fresh && !state.error ? shown(currentText(state), format) : ""}</div>
          <div className="calc-actions">
            <button type="button" className="btn" data-testid="calc-copy" disabled={copy === null} onClick={() => void doCopy()}>{t("calc.copy")}</button>
            <button type="button" className="btn primary" data-testid="calc-insert" aria-describedby="calc-target-hint" disabled={!check.ok} onClick={doInsert}>{t("calc.insert")}</button>
          </div>
          <div className="calc-message" role="status" aria-live="polite" data-testid="calc-message">{noteText}</div>
          <p className="calc-target" id="calc-target-hint" data-testid="calc-target">
            {hint}
            {exact !== null && <> <bdi dir="ltr" data-testid="calc-exact">{t("calc.insert_exact", { value: shown(exact, format) })}</bdi></>}
          </p>
        </div>
        <div className="calc-pad" dir="ltr">
          {PAD.flat().map((p, i) => (
            <button key={i} type="button" className={`calc-key calc-key-${p.k}`} data-testid={`calc-key-${p.k}${p.k === "digit" ? `-${p.d}` : p.k === "op" ? `-${OP_ID[p.op]}` : ""}`} aria-label={aria(p)} onClick={() => press(p)}>{label(p)}</button>
          ))}
        </div>
      </div>
      {mode === "bottom" && <p className="calc-bottom-fallback" role="status">{t("calc.bottom_no_room")}</p>}
      <details className="calc-more" data-testid="calc-more">
        <summary>{t("calc.more")}</summary>
        <div className="calc-more-body">
          <label className="calc-precision">
            <span>{t("calc.precision")}</span>
            <select data-testid="calc-precision" value={state.precision} onChange={(e) => dispatch({ type: "precision", value: Number(e.target.value) })}>
              {Array.from({ length: MAX_PRECISION + 1 }, (_, n) => <option key={n} value={n}>{applyNumerals(String(n), format)}</option>)}
            </select>
          </label>
          <div className="calc-history-head">
            <strong>{t("calc.history")}</strong>
            <button type="button" className="ghost" data-testid="calc-history-clear" disabled={state.history.length === 0} onClick={() => dispatch({ type: "clear_history" })}>{t("calc.history_clear")}</button>
          </div>
          {state.history.length === 0 ? <p className="calc-note" data-testid="calc-history-empty">{t("calc.history_empty")}</p> : (
            <ol className="calc-history" data-testid="calc-history" dir="ltr">
              {state.history.map((h, i) => (
                <li key={`${i}-${h.expr}`} data-testid={`calc-history-${i}`}>
                  <span className="calc-history-text">{shown(h.expr, format)} = <strong>{shown(h.result, format)}</strong></span>
                  <button type="button" className="ghost" aria-label={t("calc.history_copy", { result: shown(h.result, format) })} onClick={() => void doCopy(h.result)}><span aria-hidden="true">⧉</span></button>
                </li>
              ))}
            </ol>
          )}
          <p className="calc-note">{t("calc.note")}</p>
        </div>
      </details>
    </div>
  );
}

/** The calculator's state, kept above the panel so it survives docking, floating, switching panels and hiding. */
export function useCalculatorState(): { state: CalcState; dispatch: (a: CalcAction) => void } {
  const [state, dispatch] = useReducer(calcReducer, undefined, () => initialCalc());
  return { state, dispatch };
}
