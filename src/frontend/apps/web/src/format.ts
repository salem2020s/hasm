/**
 * Display formatting driven by the company settings (date format, numeral system, business time zone).
 * Display only: stored values and audit data stay UTC / exact and are never altered. No monetary arithmetic happens here.
 */
export interface DisplayFormat {
  dateFormat: string;
  numeralSystem: string;
  /** IANA id, or null while setup is incomplete (then UTC is shown, never the browser's zone). */
  timeZone: string | null;
}

/** Defaults of the configuration model (docs/PHASE-3.1A-2-PROPOSAL.md); used when the settings are unknown or not viewable. */
export const DEFAULT_FORMAT: DisplayFormat = { dateFormat: "yyyy-MM-dd", numeralSystem: "latin", timeZone: null };

const ARABIC_INDIC = "٠١٢٣٤٥٦٧٨٩";

/** Applies the company's numeral preference to already formatted text (digits only; separators are left alone). */
export function applyNumerals(text: string, f: Pick<DisplayFormat, "numeralSystem">): string {
  return f.numeralSystem === "arabic-indic" ? text.replace(/\d/g, (c) => ARABIC_INDIC[Number(c)]) : text;
}

function zonedParts(d: Date, timeZone: string | null): Record<string, string> {
  const make = (tz: string) => new Intl.DateTimeFormat("en-US", {
    timeZone: tz, year: "numeric", month: "2-digit", day: "2-digit", hour: "2-digit", minute: "2-digit", hourCycle: "h23",
  }).formatToParts(d);
  let parts: Intl.DateTimeFormatPart[];
  try { parts = make(timeZone ?? "UTC"); } catch { parts = make("UTC"); } // an id this runtime does not know: fall back to UTC
  const get = (type: string) => parts.find((p) => p.type === type)?.value ?? "";
  return { year: get("year"), month: get("month"), day: get("day"), hour: get("hour") === "24" ? "00" : get("hour"), minute: get("minute") };
}

function datePart(p: Record<string, string>, dateFormat: string): string {
  return dateFormat === "dd/MM/yyyy" ? `${p.day}/${p.month}/${p.year}`
    : dateFormat === "MM/dd/yyyy" ? `${p.month}/${p.day}/${p.year}`
    : `${p.year}-${p.month}-${p.day}`;
}

/** Date and time (24h) in the company time zone using the company date format. */
export function formatDateTime(iso: string, f: DisplayFormat): string {
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return iso;
  const p = zonedParts(d, f.timeZone);
  return applyNumerals(`${datePart(p, f.dateFormat)} ${p.hour}:${p.minute}`, f);
}

/** Date only, in the company time zone and date format. */
export function formatDate(iso: string, f: DisplayFormat): string {
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return iso;
  return applyNumerals(datePart(zonedParts(d, f.timeZone), f.dateFormat), f);
}

/** Grouped number with a fixed number of decimals (Latin grouping, then the company numeral preference). */
export function formatNumber(value: number, f: Pick<DisplayFormat, "numeralSystem">, decimals = 0): string {
  if (!Number.isFinite(value)) return "";
  const text = new Intl.NumberFormat("en-US", { minimumFractionDigits: decimals, maximumFractionDigits: decimals }).format(value);
  return applyNumerals(text, f);
}

/** "12,450.00 SYP": amount in major units with the currency's minor-unit precision, then the ISO code. Display only. */
export function formatMoney(amount: number, currencyCode: string, f: Pick<DisplayFormat, "numeralSystem">, minorUnits = 2): string {
  return `${formatNumber(amount, f, minorUnits)} ${currencyCode}`;
}

/** The printed minus sign: a real U+2212 (the same as the PDF export), never a hyphen that looks like a dash or is lost in right-to-left text. */
export const MINUS = "−";

/** ISO 4217 currencies that do not use two minor-unit digits (the default is two). Display precision only; stored amounts are never rounded. */
const THREE_DECIMALS = new Set(["BHD", "IQD", "JOD", "KWD", "LYD", "OMR", "TND"]);
const NO_DECIMALS = new Set(["BIF", "CLP", "DJF", "GNF", "ISK", "JPY", "KMF", "KRW", "PYG", "RWF", "UGX", "UYI", "VND", "VUV", "XAF", "XOF", "XPF"]);
export function isoMinorUnits(currencyCode: string | null | undefined): number {
  const c = (currencyCode ?? "").toUpperCase();
  return THREE_DECIMALS.has(c) ? 3 : NO_DECIMALS.has(c) ? 0 : 2;
}

const AMOUNT = /^([+-])?(\d+)(?:\.(\d+))?$/;

/** True for an absent or zero amount text ("", "0", "-0.0000"). */
export function isZeroAmount(text: string | null | undefined): boolean {
  const m = AMOUNT.exec((text ?? "").trim());
  return !m ? (text ?? "").trim() === "" : /^0*$/.test(m[2]!) && /^0*$/.test(m[3] ?? "");
}

/**
 * Display text of an exact decimal amount STRING (never converted to floating point): thousands separators, at least `minDecimals` decimals (the currency's minor units) but
 * never fewer than the value needs (a non-zero digit is never dropped), a real minus for a negative amount (no sign for zero), then the company numeral preference.
 * Text that is not a plain decimal is returned unchanged.
 */
export function formatAmountText(text: string, f: Pick<DisplayFormat, "numeralSystem">, minDecimals = 2): string {
  const m = AMOUNT.exec(text.trim());
  if (!m) return text;
  const int = m[2]!.replace(/^0+(?=\d)/, "").replace(/\B(?=(\d{3})+(?!\d))/g, ",");
  let frac = m[3] ?? "";
  while (frac.length > minDecimals && frac.endsWith("0")) frac = frac.slice(0, -1);
  frac = frac.padEnd(minDecimals, "0");
  const body = frac ? `${int}.${frac}` : int;
  return applyNumerals(m[1] === "-" && !isZeroAmount(text) ? MINUS + body : body, f);
}

/** Date-only text (yyyy-MM-dd) in the company date format. No time zone is applied: a calendar date never shifts. Other text is returned unchanged. */
export function formatDateOnly(ymd: string, f: DisplayFormat): string {
  const m = /^(\d{4})-(\d{2})-(\d{2})/.exec(ymd);
  return m ? applyNumerals(datePart({ year: m[1]!, month: m[2]!, day: m[3]! }, f.dateFormat), f) : ymd;
}
