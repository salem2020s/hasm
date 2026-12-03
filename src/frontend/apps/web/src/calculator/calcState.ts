import { DecimalError, MAX_ENTRY_DIGITS, MAX_SCALE, add, div, mul, neg, parseDec, sub, toDisplayText, toText, type CalcError, type Dec } from "./decimal";

export type Op = "+" | "-" | "*" | "/";
export const DEFAULT_PRECISION = 4;
export const MAX_PRECISION = 10;

/**
 * Pure state of the calculator (immediate-execution model, like a handheld calculator): `entry` is the number being typed (canonical Latin text),
 * `acc` the running value, `op` the pending operator. Nothing here reads or writes any application data.
 */
export interface CalcState {
  entry: string;
  acc: Dec | null;
  op: Op | null;
  /** True right after "=" or an error: the next digit starts a new number. */
  fresh: boolean;
  error: CalcError | null;
  precision: number;
  /** A short trace of the pending operation, for display. */
  trace: string;
  /** The last completed operation (operator and right operand): pressing "=" again repeats it on the result (repeated equals). */
  last: { op: Op; operand: Dec } | null;
  /** Finished calculations, newest first (session memory only: never stored, never sent anywhere). Canonical Latin text. */
  history: HistoryRow[];
}
export interface HistoryRow { expr: string; result: string }
export const HISTORY_MAX = 20;
export const initialCalc = (precision = DEFAULT_PRECISION): CalcState => ({ entry: "", acc: null, op: null, fresh: false, error: null, precision, trace: "", last: null, history: [] });

export type CalcAction =
  | { type: "digit"; d: string }
  | { type: "point" }
  | { type: "negate" }
  | { type: "op"; op: Op }
  | { type: "equals" }
  | { type: "clear" }
  | { type: "backspace" }
  | { type: "set"; text: string }
  | { type: "percent" }
  | { type: "clear_history" }
  | { type: "precision"; value: number };

const digitCount = (s: string) => s.replace(/[^0-9]/g, "").length;
const OPS: Record<Op, (a: Dec, b: Dec) => Dec> = { "+": add, "-": sub, "*": mul, "/": div };
export const OP_SIGN: Record<Op, string> = { "+": "+", "-": "−", "*": "×", "/": "÷" };

/** The number currently typed, or null when nothing (or only "-" / ".") has been typed. */
export function entryValue(entry: string): Dec | null {
  try { return /\d/.test(entry) ? parseDec(entry) : null; } catch { return null; }
}

function apply(s: CalcState, b: Dec): { acc: Dec } | { error: CalcError } {
  if (s.acc === null || s.op === null) return { acc: b };
  try { return { acc: OPS[s.op](s.acc, b) }; } catch (e) { if (e instanceof DecimalError) return { error: e.code }; throw e; }
}

export function calcReducer(s: CalcState, a: CalcAction): CalcState {
  const base = s.error || s.fresh ? { ...s, entry: "", error: null, fresh: false, acc: s.error ? null : s.acc, op: s.error ? null : s.op, trace: s.error ? "" : s.trace } : s;
  switch (a.type) {
    case "digit": {
      const start = s.fresh && !s.error && s.op === null ? { ...base, acc: null, trace: "", last: null } : base;
      if (digitCount(start.entry) >= MAX_ENTRY_DIGITS) return s;
      const entry = start.entry === "0" ? a.d : start.entry === "-0" ? `-${a.d}` : start.entry + a.d;
      return { ...start, entry };
    }
    case "point": {
      const start = s.fresh && !s.error && s.op === null ? { ...base, acc: null, trace: "", last: null } : base;
      if (start.entry.includes(".") || digitCount(start.entry) >= MAX_ENTRY_DIGITS) return s;
      return { ...start, entry: start.entry === "" ? "0." : start.entry === "-" ? "-0." : `${start.entry}.` };
    }
    case "negate": {
      if (s.entry !== "" && !s.fresh) return { ...s, entry: s.entry.startsWith("-") ? s.entry.slice(1) : `-${s.entry}` };
      if (s.acc !== null && s.op === null && !s.error) return { ...s, acc: neg(s.acc), fresh: true };
      return s.error ? s : { ...s, entry: "-" };
    }
    case "backspace": {
      if (s.fresh || s.error) return s;
      const e = s.entry.slice(0, -1);
      return { ...s, entry: e === "-" ? "" : e };
    }
    case "set": {
      if (!/^-?\d*\.?\d*$/.test(a.text) || digitCount(a.text) > MAX_ENTRY_DIGITS) return s;
      const text = a.text.replace(/^(-?)0+(?=\d)/, "$1");
      return { ...base, acc: s.fresh && s.op === null ? null : base.acc, trace: s.fresh && s.op === null ? "" : base.trace, last: s.fresh && s.op === null ? null : base.last, entry: text };
    }
    case "percent": {
      // The shown value divided by 100 (exact: the decimal point moves two places, nothing is rounded), placed back as the number being typed (package semantics: with an operator pending and nothing typed
      // yet, the running value is the one percented, so "200 x %" makes the operand 2 and "=" gives 400). A very small result keeps every digit (leading zeros do not count against the typing limit);
      // it is refused only when it cannot be held exactly (more than MAX_SCALE fraction digits).
      if (s.error) return s;
      const src = s.entry !== "" ? entryValue(s.entry) : s.acc;
      if (src === null) return s;
      if (src.s + 2 > MAX_SCALE) return { ...s, error: "overflow", entry: "", acc: null, op: null, fresh: true, trace: "", last: null };
      const text = toText(parseDec(toText({ n: src.n, s: src.s + 2 })));   // exact; re-parsed to drop trailing zeros
      const newNumber = s.entry === "" && s.op === null;
      return { ...base, entry: text, acc: newNumber ? null : base.acc, trace: newNumber ? "" : base.trace, last: newNumber ? null : base.last, fresh: false };
    }
    case "clear_history": return { ...s, history: [] };
    case "clear": return { ...initialCalc(s.precision), history: s.history };
    case "precision": return { ...s, precision: Math.min(MAX_PRECISION, Math.max(0, Math.trunc(a.value))) };
    case "op": {
      if (s.error) return s;
      const v = entryValue(s.entry);
      if (v === null) { // no number typed: change the pending operator, or start from the running value
        if (s.acc === null) return s;
        return { ...s, op: a.op, fresh: false, trace: `${toDisplayText(s.acc, s.precision)} ${OP_SIGN[a.op]}` };
      }
      const r = apply(s, v);
      if ("error" in r) return { ...s, error: r.error, entry: "", acc: null, op: null, fresh: true, trace: "", last: null };
      return { ...s, acc: r.acc, op: a.op, entry: "", fresh: false, trace: `${toDisplayText(r.acc, s.precision)} ${OP_SIGN[a.op]}` };
    }
    case "equals": {
      if (s.error) return s;
      const fail = (code: CalcError): CalcState => ({ ...s, error: code, entry: "", acc: null, op: null, fresh: true, trace: "", last: null });
      const v = entryValue(s.entry);
      if (v === null) {
        // Repeated equals: "=" again right after a result repeats the last operation on it (2 + 3 = = is 8).
        if (s.op === null && s.fresh && s.acc !== null && s.last) {
          let acc: Dec;
          try { acc = OPS[s.last.op](s.acc, s.last.operand); } catch (e) { if (e instanceof DecimalError) return fail(e.code); throw e; }
          const expr = `${toText(s.acc)} ${OP_SIGN[s.last.op]} ${toText(s.last.operand)}`;
          return { ...s, acc, history: record(s, expr, acc) };
        }
        return s;
      }
      const r = apply(s, v);
      if ("error" in r) return fail(r.error);
      const pending = s.acc !== null && s.op !== null;
      return {
        ...s, acc: r.acc, op: null, entry: "", fresh: true, trace: "",
        last: pending ? { op: s.op!, operand: v } : null,
        history: pending ? record(s, `${toText(s.acc!)} ${OP_SIGN[s.op!]} ${toText(v)}`, r.acc) : s.history,
      };
    }
  }
}

/** History keeps the EXACT operands and result (the display precision only affects the main figure); its Copy copies the exact result. */
const record = (s: CalcState, expr: string, result: Dec): HistoryRow[] => [{ expr, result: toText(result) }, ...s.history].slice(0, HISTORY_MAX);

/** Canonical text shown as the current figure: the typed entry, else the running value rounded to the display precision, else "0". */
export function currentText(s: CalcState): string {
  if (s.entry !== "") return s.entry;
  if (s.acc !== null) return toDisplayText(s.acc, s.precision);
  return "0";
}
/** What "Copy" copies: the shown figure (a typed number exactly as typed; a result rounded to the display precision; Latin digits and "."), or null on error / while typing an incomplete number. */
export function copyText(s: CalcState): string | null {
  if (s.error) return null;
  if (s.entry !== "") { const v = entryValue(s.entry); return v ? toText(v) : null; }
  return s.acc !== null ? toDisplayText(s.acc, s.precision) : null;
}
/**
 * What "Insert into field" would insert: the EXACT canonical value (a finished result is not rounded to the display precision; the field own validation then decides whether its precision accepts it),
 * or null on error, while an operation is pending (the figure shown is not final) or while an incomplete number is typed.
 */
export function insertText(s: CalcState): string | null {
  if (s.error || s.op !== null) return null;
  if (s.entry !== "") { const v = entryValue(s.entry); return v ? toText(v) : null; }
  return s.acc !== null ? toText(s.acc) : null;
}
