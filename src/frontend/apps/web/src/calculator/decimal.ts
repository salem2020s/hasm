/**
 * Exact decimal arithmetic for the workspace calculator (W2-S5, D-291). BigInt only: no binary floating point anywhere, so 0.1 + 0.2 is exactly 0.3.
 * A value is `n / 10^s` (n a BigInt, s >= 0). Add, subtract and multiply are exact; division is computed to DIVISION_DIGITS fraction digits and rounded
 * HALF AWAY FROM ZERO (the only rounding mode of this module; the plan and decisions specify none, so it is the documented rule). Results whose scale exceeds
 * MAX_SCALE are rounded to MAX_SCALE the same way; results over MAX_DIGITS significant digits are refused (never wrapped or approximated).
 */
export interface Dec { n: bigint; s: number }

export const DIVISION_DIGITS = 20;
export const MAX_SCALE = 40;
export const MAX_DIGITS = 80;
/** Most digits a user may type in one number (integer and fraction together). */
export const MAX_ENTRY_DIGITS = 30;

export type CalcError = "div0" | "overflow";
export class DecimalError extends Error { constructor(readonly code: CalcError) { super(code); } }

const TEN = 10n;
const pow10 = (k: number): bigint => TEN ** BigInt(k);
const abs = (x: bigint): bigint => (x < 0n ? -x : x);

/** Parses canonical text ("-12.50", "7", ".5", "3."); throws on anything else. */
export function parseDec(text: string): Dec {
  const m = /^(-?)(\d*)(?:\.(\d*))?$/.exec(text);
  if (!m || (m[2] === "" && (m[3] ?? "") === "")) throw new Error("invalid decimal");
  const frac = m[3] ?? "";
  const n = BigInt(`${m[2] || "0"}${frac}`);
  return norm({ n: m[1] === "-" ? -n : n, s: frac.length });
}

/** Removes trailing zero fraction digits so equal values have one representation. */
function norm(d: Dec): Dec {
  let { n, s } = d;
  while (s > 0 && n % TEN === 0n) { n /= TEN; s--; }
  return { n, s };
}

/** Divides a by b (b > 0) rounding half away from zero. */
function divRound(a: bigint, b: bigint): bigint {
  const q = abs(a) / b, r = abs(a) % b;
  const up = r * 2n >= b ? 1n : 0n;
  const v = q + up;
  return a < 0n ? -v : v;
}

/** Rounds to `digits` fraction digits (half away from zero). */
export function round(d: Dec, digits: number): Dec {
  if (d.s <= digits) return d;
  return norm({ n: divRound(d.n, pow10(d.s - digits)), s: digits });
}

function guard(d: Dec): Dec {
  const r = round(d, MAX_SCALE);
  if (abs(r.n).toString().length - r.s > MAX_DIGITS) throw new DecimalError("overflow");
  return r;
}

const align = (a: Dec, b: Dec): [bigint, bigint, number] => {
  const s = Math.max(a.s, b.s);
  return [a.n * pow10(s - a.s), b.n * pow10(s - b.s), s];
};

export const add = (a: Dec, b: Dec): Dec => { const [x, y, s] = align(a, b); return guard(norm({ n: x + y, s })); };
export const sub = (a: Dec, b: Dec): Dec => { const [x, y, s] = align(a, b); return guard(norm({ n: x - y, s })); };
export const mul = (a: Dec, b: Dec): Dec => guard(norm({ n: a.n * b.n, s: a.s + b.s }));
export const neg = (a: Dec): Dec => ({ n: -a.n, s: a.s });
export function div(a: Dec, b: Dec): Dec {
  if (b.n === 0n) throw new DecimalError("div0");
  // a/b = (a.n * 10^(b.s + D)) / (b.n * 10^a.s) at scale D
  const num = a.n * pow10(b.s + DIVISION_DIGITS), den = b.n * pow10(a.s);
  const sign = den < 0n ? -1n : 1n;
  return guard(norm({ n: divRound(num * sign, abs(den)), s: DIVISION_DIGITS }));
}

/** Plain canonical text of the exact value ("-0.3", "12"), Latin digits and "." (never exponent notation, never "-0"). */
export function toText(d: Dec): string {
  if (d.n === 0n) return "0";
  const digits = abs(d.n).toString().padStart(d.s + 1, "0");
  const int = digits.slice(0, digits.length - d.s), frac = digits.slice(digits.length - d.s);
  return `${d.n < 0n ? "-" : ""}${int}${frac ? `.${frac}` : ""}`;
}

/** The value rounded (half away from zero) to at most `precision` fraction digits, trailing zeros trimmed. */
export function toDisplayText(d: Dec, precision: number): string {
  return toText(round(d, precision));
}
