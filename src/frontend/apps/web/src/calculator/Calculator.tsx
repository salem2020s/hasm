import { useI18n, useWorkspace, useWorkspaceRegion, type ViewMenuItem } from "@hasm/ui";
import { useEffect, useMemo, useReducer, useRef, useState, type KeyboardEvent } from "react";
import { parseAmount } from "../amountInput";
import { applyNumerals, type DisplayFormat } from "../format";
import { useDisplayFormat } from "../useDisplayFormat";
import { MAX_ENTRY_DIGITS } from "./decimal";
import { OP_SIGN, calcReducer, copyText, currentText, initialCalc, MAX_PRECISION, type CalcAction, type CalcState, type Op } from "./calcState";

/** Latin text -> shown text (company numeral preference, real minus sign). The canonical text stays Latin. */
const shown = (text: string, f: Pick<DisplayFormat, "numeralSystem">) => applyNumerals(text.replace(/^-/, "−"), f);
/**
 * Pasted text -> canonical Latin text, with the SAME rules as every amount field (QA-03, amountInput.ts): "." is the decimal mark, "," and spaces are
 * grouping marks that must be well formed ("1,000" is 1000, "1,23" is refused), Arabic-Indic digits and separators are read, ambiguous text is refused.
 * One leading minus (hyphen or U+2212) is allowed. Returns null when the text cannot be read with certainty.
 */
export function parsePasted(text: string): { value: string } | { error: "invalid" | "too_large" } {
  const m = /^[\s\u200e\u200f]*([-\u2212]?)(.*)$/s.exec(text)!;
  const r = parseAmount(m[2]!, { maxFraction: MAX_ENTRY_DIGITS, maxIntegerDigits: MAX_ENTRY_DIGITS });
  if (!r.ok) return { error: r.error === "too_large" || r.error === "too_precise" ? "too_large" : "invalid" };
  if (r.value.replace(".", "").length > MAX_ENTRY_DIGITS) return { error: "too_large" };
  return { value: m[1] ? `-${r.value}` : r.value };
}

const KEY_OPS: Record<string, Op> = { "+": "+", "-": "-", "*": "*", "/": "/", "\u00d7": "*", "\u00f7": "/", "\u2212": "-" };
const PAD: ({ k: "digit"; d: string } | { k: "point" } | { k: "op"; op: Op } | { k: "equals" } | { k: "negate" } | { k: "back" } | { k: "clear" })[][] = [
  [{ k: "clear" }, { k: "back" }, { k: "negate" }, { k: "op", op: "/" }],
  [{ k: "digit", d: "7" }, { k: "digit", d: "8" }, { k: "digit", d: "9" }, { k: "op", op: "*" }],
  [{ k: "digit", d: "4" }, { k: "digit", d: "5" }, { k: "digit", d: "6" }, { k: "op", op: "-" }],
  [{ k: "digit", d: "1" }, { k: "digit", d: "2" }, { k: "digit", d: "3" }, { k: "op", op: "+" }],
  [{ k: "digit", d: "0" }, { k: "point" }, { k: "equals" }],
];

/**
 * Calculator panel (W2-S5, D-291): the figure field is read-only (keys and paste are handled explicitly, so a result is never edited as text); exact decimal arithmetic (BigInt, no floating point), keyboard and keypad operable, copy-result only. It reads no
 * application data and never creates, posts or changes anything; it makes no API call.
 */
export function CalculatorPanel({ state, dispatch }: { state: CalcState; dispatch: (a: CalcAction) => void }) {
  const { t } = useI18n();
  const { format } = useDisplayFormat();
  const [copied, setCopied] = useState<"ok" | "fail" | "paste" | "paste_large" | null>(null);
  const displayRef = useRef<HTMLInputElement>(null);
  const timer = useRef<number | undefined>(undefined);
  useEffect(() => () => window.clearTimeout(timer.current), []);
  const text = currentText(state);
  const copy = copyText(state);
  const label = (p: (typeof PAD)[number][number]): string => {
    switch (p.k) {
      case "digit": return applyNumerals(p.d, format);
      case "point": return ".";
      case "op": return OP_SIGN[p.op];
      case "equals": return "=";
      case "negate": return "±";
      case "back": return "⌫";
      case "clear": return "C";
    }
  };
  const aria = (p: (typeof PAD)[number][number]): string | undefined => {
    switch (p.k) {
      case "point": return t("calc.point");
      case "op": return t(`calc.op.${p.op === "+" ? "add" : p.op === "-" ? "sub" : p.op === "*" ? "mul" : "div"}`);
      case "equals": return t("calc.equals");
      case "negate": return t("calc.negate");
      case "back": return t("calc.backspace");
      case "clear": return t("calc.clear");
      default: return undefined;
    }
  };
  const press = (p: (typeof PAD)[number][number]) => {
    setCopied(null);
    displayRef.current?.focus(); // keys typed after a keypad click go to the display
    switch (p.k) {
      case "digit": return dispatch({ type: "digit", d: p.d });
      case "point": return dispatch({ type: "point" });
      case "op": return dispatch({ type: "op", op: p.op });
      case "equals": return dispatch({ type: "equals" });
      case "negate": return dispatch({ type: "negate" });
      case "back": return dispatch({ type: "backspace" });
      case "clear": return dispatch({ type: "clear" });
    }
  };
  const onKey = (e: KeyboardEvent<HTMLInputElement>) => {
    if (e.ctrlKey || e.metaKey || e.altKey) return;
    const k = e.key;
    const op = KEY_OPS[k];
    const latin = k.replace(/[\u0660-\u0669]/g, (c) => String(c.charCodeAt(0) - 0x0660)).replace(/[\u06f0-\u06f9]/g, (c) => String(c.charCodeAt(0) - 0x06f0));
    if (/^\d$/.test(latin)) { e.preventDefault(); setCopied(null); dispatch({ type: "digit", d: latin }); }
    else if (k === "." || k === "\u066b") { e.preventDefault(); setCopied(null); dispatch({ type: "point" }); }
    else if (k === "Backspace") { e.preventDefault(); setCopied(null); dispatch({ type: "backspace" }); }
    else if (op) {
      e.preventDefault(); setCopied(null);
      if (op === "-" && state.entry === "" && state.acc === null) dispatch({ type: "negate" }); // a leading minus starts a negative number
      else dispatch({ type: "op", op });
    } else if (k === "Enter" || k === "=") { e.preventDefault(); setCopied(null); dispatch({ type: "equals" }); }
    else if (k === "Escape" && (state.entry !== "" || state.acc !== null || state.error)) { e.preventDefault(); e.stopPropagation(); dispatch({ type: "clear" }); }
  };
  const doCopy = async () => {
    if (copy === null) return;
    let ok = false;
    try { await navigator.clipboard.writeText(copy); ok = true; } catch { ok = false; }
    setCopied(ok ? "ok" : "fail");
    window.clearTimeout(timer.current);
    timer.current = window.setTimeout(() => setCopied(null), 3000);
  };
  const pending = state.trace ? shown(state.trace, format) : "";
  return (
    <div className="calc" data-testid="calculator" role="group" aria-label={t("calc.title")}>
      <div className="calc-trace" data-testid="calc-trace" dir="ltr" aria-hidden={pending ? undefined : true}>{pending || " "}</div>
      <input
        ref={displayRef} className="calc-display" data-testid="calc-display" dir="ltr" inputMode="decimal" autoComplete="off" spellCheck={false}
        aria-label={t("calc.display")} value={shown(text, format)}
        readOnly onKeyDown={onKey}
        onPaste={(e) => {
          e.preventDefault();
          const r = parsePasted(e.clipboardData.getData("text"));
          if ("error" in r) { setCopied(r.error === "too_large" ? "paste_large" : "paste"); return; } // refused: nothing changes
          setCopied(null); dispatch({ type: "set", text: r.value });
        }}
      />
      <div className="calc-message" role="status" aria-live="polite" data-testid="calc-message">
        {state.error ? t(`calc.error.${state.error}`) : copied === "ok" ? t("calc.copied") : copied === "fail" ? t("calc.copy_failed") : copied === "paste" ? t("calc.paste_invalid") : copied === "paste_large" ? t("calc.paste_large") : ""}
      </div>
      <div className="visually-hidden" role="status" aria-live="polite" data-testid="calc-result-live">{state.fresh && !state.error ? shown(currentText(state), format) : ""}</div>
      <div className="calc-pad" dir="ltr">
        {PAD.flat().map((p, i) => (
          <button key={i} type="button" className={`calc-key calc-key-${p.k}`} data-testid={`calc-key-${p.k}${p.k === "digit" ? `-${p.d}` : p.k === "op" ? `-${p.op === "*" ? "mul" : p.op === "/" ? "div" : p.op === "+" ? "add" : "sub"}` : ""}`} aria-label={aria(p)} onClick={() => press(p)}>{label(p)}</button>
        ))}
      </div>
      <div className="calc-footer">
        <label className="calc-precision">
          <span>{t("calc.precision")}</span>
          <select data-testid="calc-precision" value={state.precision} onChange={(e) => dispatch({ type: "precision", value: Number(e.target.value) })}>
            {Array.from({ length: MAX_PRECISION + 1 }, (_, n) => <option key={n} value={n}>{applyNumerals(String(n), format)}</option>)}
          </select>
        </label>
        <button type="button" className="btn" data-testid="calc-copy" disabled={copy === null} onClick={doCopy}>{t("calc.copy")}</button>
      </div>
      <p className="calc-note">{t("calc.note")}</p>
    </div>
  );
}

/**
 * Registers the calculator as the bottom workspace region and returns its View menu entry ("Calculator", a checkbox). The calculator state lives here
 * (the always-mounted View menu), so hiding the panel or entering Focus Mode never discards what was typed; signing out unmounts it.
 */
export function useCalculatorViewItem(): ViewMenuItem {
  const { t } = useI18n();
  const ws = useWorkspace();
  const [state, dispatch] = useReducer(calcReducer, undefined, () => initialCalc());
  const title = t("calc.title");
  const content = useMemo(() => <CalculatorPanel state={state} dispatch={dispatch} />, [state]);
  useWorkspaceRegion("bottom", { title, content });
  return { id: "calculator", label: title, checked: ws.layout.bottom.visible, region: "bottom", onSelect: () => ws.toggle("bottom") };
}
