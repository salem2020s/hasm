/**
 * Locale-aware financial amount parsing and formatting (QA-03, docs/DECISIONS.md D-276). ONE implementation for every amount field of the Web and Desktop clients.
 *
 * Authoritative amounts are exact decimal TEXT end to end: parse -> canonical string -> API payload. No binary floating point is used and nothing is ever rounded:
 * an amount with more fraction digits than allowed is REFUSED, not shortened. Anything that cannot be read with certainty is refused with a code (never read as zero).
 *
 * Documented rules (configured decimal separator "." by default, or ","):
 *  - Digits: Latin, Arabic-Indic and Extended Arabic-Indic, also mixed. The Arabic decimal separator (U+066B) is always the decimal mark and the Arabic thousands separator
 *    (U+066C) is always a grouping mark.
 *  - "." and "," : the CONFIGURED decimal separator is the decimal mark; the other one is a grouping mark. So with "." "1,234" is 1234 and "1.234" is 1.234; with "," it is the reverse.
 *  - ONLY space (U+0020), NBSP, narrow NBSP and thin space are grouping marks when between digits and are ignored at the ends (paste from a spreadsheet); bidi marks are ignored; every other whitespace (tab, newline, U+2028, U+3000) is REFUSED, so two pasted cells never merge into one amount.
 *  - Grouping must be well formed (1-3 digits, then groups of exactly 3, one kind of grouping mark, no leading zero group): "1,23", "1,2345", "1 000,000" and "1,000 000" are refused.
 *  - Refused: signs ("-5", "+5", "(5)" parentheses), exponents, letters, a second decimal mark, a grouping mark after the decimal mark, a trailing decimal mark ("5."), empty text.
 */

export type DecimalSeparator = "." | ",";
export type AmountErrorCode = "empty" | "invalid" | "negative" | "grouping" | "too_precise" | "too_large";
export type ParsedAmount = { ok: true; value: string } | { ok: false; error: AmountErrorCode };

export interface AmountOptions {
  /** The configured decimal separator; default ".". */
  decimalSeparator?: DecimalSeparator;
  /** Maximum fraction digits (internal accounting precision); default 4. */
  maxFraction?: number;
  /** Maximum digits before the decimal mark; default 15 (the backend maximum, 999,999,999,999,999). */
  maxIntegerDigits?: number;
}

/** The default decimal separator when the company has no setting (D-276). */
export const DEFAULT_DECIMAL_SEPARATOR: DecimalSeparator = ".";

const IGNORED = /[‎‏؜​﻿]/g;

function toLatin(s: string): string {
  return s.replace(/[٠-٩]/g, (c) => String(c.charCodeAt(0) - 0x0660)).replace(/[۰-۹]/g, (c) => String(c.charCodeAt(0) - 0x06f0));
}

/** Parses typed or pasted text into the canonical decimal string ("10000000", "125.500": digits only, "." as the point, no grouping, fraction digits as typed). */
export function parseAmount(raw: string, opts: AmountOptions = {}): ParsedAmount {
  const dec = opts.decimalSeparator ?? DEFAULT_DECIMAL_SEPARATOR;
  const maxFraction = opts.maxFraction ?? 4;
  const maxInt = opts.maxIntegerDigits ?? 15;
  const text = toLatin((raw ?? "").replace(IGNORED, "").replace(/^[ \u00a0\u202f\u2009]+|[ \u00a0\u202f\u2009]+$/g, ""));
  if (text === "") return { ok: false, error: "empty" };
  if (/^[-−‒-―]/.test(text) || /^\(.*\)$/.test(text)) return { ok: false, error: "negative" };

  // Classify every non-digit character as D (decimal mark) or G (grouping mark, remembering its kind).
  let normalized = "";
  const groupKinds = new Set<string>();
  for (const ch of text) {
    if (ch >= "0" && ch <= "9") normalized += ch;
    else if (ch === "٫") normalized += "D";
    else if (ch === "٬") { normalized += "G"; groupKinds.add("ar"); }
    else if (ch === dec) normalized += "D";
    else if (ch === "." || ch === ",") { normalized += "G"; groupKinds.add(ch); }
    else if (ch === " " || ch === "\u00a0" || ch === "\u202f" || ch === "\u2009") { normalized += "G"; groupKinds.add("space"); }
    else return { ok: false, error: "invalid" };
  }
  const dIndex = normalized.indexOf("D");
  if (dIndex !== normalized.lastIndexOf("D")) return { ok: false, error: "invalid" };
  const intPart = dIndex < 0 ? normalized : normalized.slice(0, dIndex);
  const fracPart = dIndex < 0 ? "" : normalized.slice(dIndex + 1);
  if (dIndex >= 0 && (fracPart === "" || fracPart.includes("G"))) return { ok: false, error: "invalid" };
  if (intPart === "" && dIndex < 0) return { ok: false, error: "invalid" };

  let digits = intPart;
  if (intPart.includes("G")) {
    if (groupKinds.size > 1) return { ok: false, error: "grouping" };
    const groups = intPart.split("G");
    const [first = "", ...rest] = groups;
    if (!/^[1-9]\d{0,2}$/.test(first) || rest.some((g) => !/^\d{3}$/.test(g))) return { ok: false, error: "grouping" };
    digits = groups.join("");
  }
  digits = digits.replace(/^0+(?=\d)/, "");
  if (digits === "") digits = "0";
  if (digits.length > maxInt) return { ok: false, error: "too_large" };
  if (fracPart.length > maxFraction) return { ok: false, error: "too_precise" };
  return { ok: true, value: fracPart ? `${digits}.${fracPart}` : digits };
}

/** True when the canonical decimal string is greater than zero. */
export const isPositiveAmount = (canonical: string): boolean => /[1-9]/.test(canonical);

export interface FormatOptions {
  decimalSeparator?: DecimalSeparator;
  /** "arabic-indic" uses Arabic-Indic digits with the Arabic separators; default "latin". */
  numeralSystem?: string;
  /** Fraction digits shown at least (padded with zeros, e.g. the currency's minor units); default 2. Digits beyond are never dropped. */
  minFraction?: number;
}

/** Formats a canonical decimal string for display (grouped thousands). String based: exact for any size. parseAmount reads the result back to the same value. */
export function formatAmount(canonical: string, opts: FormatOptions = {}): string {
  const dec = opts.decimalSeparator ?? DEFAULT_DECIMAL_SEPARATOR;
  const arabic = opts.numeralSystem === "arabic-indic";
  const [i = "0", f = ""] = canonical.split(".");
  const frac = f.padEnd(opts.minFraction ?? 2, "0");
  const grouped = i.replace(/\B(?=(\d{3})+(?!\d))/g, "G");
  const dMark = arabic ? "٫" : dec;
  const gMark = arabic ? "٬" : dec === "." ? "," : ".";
  const text = grouped.replace(/G/g, gMark) + (frac ? dMark + frac : "");
  return arabic ? text.replace(/\d/g, (c) => "٠١٢٣٤٥٦٧٨٩"[Number(c)] ?? c) : text;
}

/** The i18n key of the validation message for an error code (texts in messages.ledger.ts). */
export const amountErrorKey = (e: AmountErrorCode): string =>
  e === "empty" ? "amt.err.empty" : e === "negative" ? "amt.err.negative" : e === "grouping" ? "amt.err.grouping" : e === "too_precise" ? "amt.err.precision" : e === "too_large" ? "amt.err.too_large" : "amt.err.invalid";
