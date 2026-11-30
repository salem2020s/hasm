import { useI18n, useWorkspace, useWorkspaceRegion, type ViewMenuItem } from "@hasm/ui";
import { useEffect, useMemo, useReducer, useRef, useState, type KeyboardEvent } from "react";
import { applyNumerals, type DisplayFormat } from "../format";
import { useDisplayFormat } from "../useDisplayFormat";
import { OP_SIGN, calcReducer, copyText, currentText, initialCalc, MAX_PRECISION, type CalcAction, type CalcState, type Op } from "./calcState";

/** Latin text -> shown text (company numeral preference, real minus sign). The canonical text stays Latin. */
const shown = (text: string, f: Pick<DisplayFormat, "numeralSystem">) => applyNumerals(text.replace(/^-/, "−"), f);
/** Typed or pasted text -> canonical Latin text: Arabic-Indic digits, the Arabic decimal mark and a minus sign are read; grouping marks are ignored. */
export function canonicalEntry(text: string): string {
  return text
    .replace(/[\u0660-\u0669]/g, (c) => String(c.charCodeAt(0) - 0x0660)).replace(/[\u06f0-\u06f9]/g, (c) => String(c.charCodeAt(0) - 0x06f0))
    .replace(/\u066b/g, ".").replace(/[\u2212\u2013]/g, "-").replace(/[\s,\u066c\u200e\u200f]/g, "");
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
  const [copied, setCopied] = useState<"ok" | "fail" | null>(null);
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
    const latin = canonicalEntry(k);
    if (/^\d$/.test(latin)) { e.preventDefault(); setCopied(null); dispatch({ type: "digit", d: latin }); }
    else if (k === "." || k === "," || k === "\u066b") { e.preventDefault(); setCopied(null); dispatch({ type: "point" }); }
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
        className="calc-display" data-testid="calc-display" dir="ltr" inputMode="decimal" autoComplete="off" spellCheck={false}
        aria-label={t("calc.display")} value={shown(text, format)}
        readOnly onKeyDown={onKey}
        onPaste={(e) => { e.preventDefault(); setCopied(null); dispatch({ type: "set", text: canonicalEntry(e.clipboardData.getData("text")) }); }}
      />
      <div className="calc-message" role="status" aria-live="polite" data-testid="calc-message">
        {state.error ? t(`calc.error.${state.error}`) : copied === "ok" ? t("calc.copied") : copied === "fail" ? t("calc.copy_failed") : ""}
      </div>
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
