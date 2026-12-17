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

/**
 * The company business date today (`yyyy-MM-dd`) in the company time zone (A7-M1, D-278). For a configured zone it is the same date as the server's
 * `FiscalCalendarService.TodayAsync`. With no zone or an unknown zone the client gives the UTC date (C8 F-4, D-278 (3): the user confirms the visible date),
 * whereas the server returns null or throws. `now` is injectable for tests.
 */
export function companyToday(timeZone: string | null, now: Date = new Date()): string {
  const p = zonedParts(now, timeZone);
  return `${p.year}-${p.month}-${p.day}`;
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

/** Options of the shared decimal-text engine (the policy classes below are the typed entry points; use them, not this). */
interface DecimalTextOptions {
  /** Fraction digits always shown (zero padded). 0 when the precision source is unknown. */
  minDecimals: number;
  /** True: trailing zeros beyond `minDecimals` are removed. False: the digits are shown exactly as received (exchange rates). */
  trimZeros: boolean;
}

/**
 * THE one engine of every number policy class (docs/NUMBER-FORMATTING-POLICY.md): works on the exact decimal STRING, never converts to floating point and NEVER ROUNDS (the display
 * rounding mode is "none": only trailing zeros beyond the configured precision are removed and missing ones are added, a non-zero digit is never dropped). A real minus for a negative
 * value (no sign for zero), thousands separators, then the company numeral preference. Text that is not a plain decimal is returned unchanged.
 */
function formatDecimalText(text: string, f: Pick<DisplayFormat, "numeralSystem">, o: DecimalTextOptions): string {
  const m = AMOUNT.exec(text.trim());
  if (!m) return text;
  const int = m[2]!.replace(/^0+(?=\d)/, "").replace(/\B(?=(\d{3})+(?!\d))/g, ",");
  let frac = m[3] ?? "";
  if (o.trimZeros) while (frac.length > o.minDecimals && frac.endsWith("0")) frac = frac.slice(0, -1);
  frac = frac.padEnd(o.minDecimals, "0");
  const body = frac ? `${int}.${frac}` : int;
  return applyNumerals(m[1] === "-" && !isZeroAmount(text) ? MINUS + body : body, f);
}

type Numerals = Pick<DisplayFormat, "numeralSystem">;
/** A decimal as the API sends it (exact text). A JS number is accepted for legacy call sites and converted by its shortest decimal text (never by float arithmetic). */
export type DecimalInput = string | number | null | undefined;

function decimalString(v: DecimalInput): string | null {
  if (v === null || v === undefined) return null;
  if (typeof v === "string") return v;
  if (!Number.isFinite(v)) return null;
  return expandExponent(String(v));
}

/** Plain decimal text of a JS number's shortest text ("6.7e-7" -> "0.00000067", "1e+21" -> "1000000000000000000000"): string manipulation only, every digit kept (no float formatting, no rounding). */
export function expandExponent(s: string): string {
  const m = /^(-)?(\d+)(?:\.(\d+))?e([+-]?\d+)$/i.exec(s);
  if (!m) return s;
  const digits = m[2]! + (m[3] ?? "");
  const point = m[2]!.length + Number(m[4]); // position of the decimal point within `digits`
  let int: string, frac: string;
  if (point <= 0) { int = "0"; frac = "0".repeat(-point) + digits; }
  else if (point >= digits.length) { int = digits + "0".repeat(point - digits.length); frac = ""; }
  else { int = digits.slice(0, point); frac = digits.slice(point); }
  int = int.replace(/^0+(?=\d)/, "");
  frac = frac.replace(/0+$/, "");
  return (m[1] ?? "") + int + (frac ? "." + frac : "");
}

/** A precision argument kept to a safe integer range (0..6, the range of every server scale); anything else (NaN, Infinity, fraction, negative) falls back to `fallback`. */
function safeDecimals(n: number | null | undefined, fallback: number): number {
  return typeof n === "number" && Number.isInteger(n) && n >= 0 && n <= 6 ? n : fallback;
}

/**
 * MONEY (policy class 1): fraction digits = minor units of the CURRENCY. Display only. Example JOD (3): "125.5000" -> "125.500"; "1500" -> "1,500.000".
 * `minDecimals` is the currency's minor units (see currencyDecimals).
 */
export function formatAmountText(text: string | null | undefined, f: Numerals, minDecimals = 2): string {
  if (text === null || text === undefined) return "";
  return formatDecimalText(text, f, { minDecimals: safeDecimals(minDecimals, 2), trimZeros: true });
}

/** The minor units that apply to a currency: the configured value of the company currency when known (API `minorUnits`), otherwise the ISO 4217 table. */
export function currencyDecimals(code: string | null | undefined, configured?: number | null): number {
  return typeof configured === "number" && Number.isInteger(configured) && configured >= 0 && configured <= 6 ? configured : isoMinorUnits(code);
}

/** MONEY text for a currency (no code appended): `formatMoneyText("125.5000", f, "JOD")` -> "125.500". */
export function formatMoneyText(value: DecimalInput, f: Numerals, currency: { code?: string | null; minorUnits?: number | null } | string | null | undefined): string {
  const t = decimalString(value);
  if (t === null) return "";
  const c = typeof currency === "string" || currency == null ? { code: currency } : currency;
  return formatDecimalText(t, f, { minDecimals: currencyDecimals(c.code, c.minorUnits), trimZeros: true });
}

/** The company policy scales of a commercial document (all optional: an unknown scale simply does not take part in the maximum). */
export interface CommercialScales { moneyDecimals?: number | null; taxMoneyDecimals?: number | null; priceDecimals?: number | null }

/**
 * The scales that govern a commercial document (owner decision Q-2a, D-352): the document's SEALED policy snapshot when it supplies one, else the CURRENT policy, else nothing (currency only).
 * Per scale, not per object: a snapshot that lacks one scale falls back to the current policy for that scale. Display only.
 */
export function resolveCommercialScales(snapshot: CommercialScales | null | undefined, current: CommercialScales | null | undefined): CommercialScales {
  const pick = (a: number | null | undefined, b: number | null | undefined) => (safeDecimals(a, -1) >= 0 ? a! : safeDecimals(b, -1) >= 0 ? b! : null);
  return {
    moneyDecimals: pick(snapshot?.moneyDecimals, current?.moneyDecimals),
    taxMoneyDecimals: pick(snapshot?.taxMoneyDecimals, current?.taxMoneyDecimals),
    priceDecimals: pick(snapshot?.priceDecimals, current?.priceDecimals),
  };
}

/** Minimum display precision of a commercial amount: the larger of the currency's minor units and the policy scale that applies (an unreadable policy scale counts as 0, so the currency alone governs). */
export function commercialMinDecimals(currency: { code?: string | null; minorUnits?: number | null } | string | null | undefined, policyDecimals: number | null | undefined): number {
  const c = typeof currency === "string" || currency == null ? { code: currency } : currency;
  return Math.max(currencyDecimals(c.code, c.minorUnits), safeDecimals(policyDecimals, 0));
}

/**
 * MONEY of a COMMERCIAL document (Q-2a, D-352): minimum precision = max(currency minor units, policy scale). Never rounds and never drops a significant stored digit (a value stored with more decimals than
 * the minimum shows all of them); only trailing zeros are added or removed. `policyDecimals` is PricingPolicy.moneyDecimals for line and total amounts, TaxPolicy.moneyDecimals for tax amounts.
 */
export function formatCommercialMoneyText(value: DecimalInput, f: Numerals, currency: { code?: string | null; minorUnits?: number | null } | string | null | undefined, policyDecimals: number | null | undefined): string {
  const t = decimalString(value);
  if (t === null) return "";
  return formatDecimalText(t, f, { minDecimals: commercialMinDecimals(currency, policyDecimals), trimZeros: true });
}

/** QUANTITY (policy class 2): fraction digits = `decimals` of the UNIT OF MEASURE. Unknown unit precision: all significant decimals as received (never rounded). */
export function formatQuantityText(value: DecimalInput, f: Numerals, unitDecimals?: number | null): string {
  const t = decimalString(value);
  if (t === null) return "";
  return formatDecimalText(t, f, { minDecimals: safeDecimals(unitDecimals, 0), trimZeros: true });
}

/** UNIT COST / UNIT PRICE (policy class 3): own precision, independent of the currency: `decimals` is the configured price scale when known (default 2); every significant decimal is kept. */
export function formatUnitCostText(value: DecimalInput, f: Numerals, decimals?: number | null): string {
  const t = decimalString(value);
  if (t === null) return "";
  return formatDecimalText(t, f, { minDecimals: safeDecimals(decimals, 2), trimZeros: true });
}

/** EXCHANGE RATE (policy class 4): the digits exactly as the server sent them (up to 10 decimals, never rounded or trimmed); only grouping, minus and numerals apply. */
export function formatRateText(value: DecimalInput, f: Numerals): string {
  const t = decimalString(value);
  if (t === null) return "";
  return formatDecimalText(t, f, { minDecimals: 0, trimZeros: false });
}

/** PERCENTAGE (policy class 5): significant decimals only (trailing zeros removed, at least `minDecimals`), then "%". "12.5000" -> "12.5%"; "100.0000" -> "100%". */
export function formatPercentText(value: DecimalInput, f: Numerals, minDecimals = 0): string {
  const t = decimalString(value);
  if (t === null) return "";
  const body = formatDecimalText(t, f, { minDecimals: safeDecimals(minDecimals, 0), trimZeros: true });
  return AMOUNT.test(t.trim()) ? `${body}%` : body;
}

/** COUNT / INTEGER (policy class 6): whole number with thousands separators; a fractional input is shown with all its significant decimals (never rounded). */
export function formatCountText(value: DecimalInput, f: Numerals): string {
  const t = decimalString(value);
  if (t === null) return "";
  return formatDecimalText(t, f, { minDecimals: 0, trimZeros: true });
}

/**
 * FILE SIZE (count class helper, not monetary): bytes below 1 KB are an exact integer ("512 B"); KB and MB show one decimal (units 1024, as before). The tenth is computed with integer arithmetic
 * (round half up on whole tenths) and the integer part is grouped, numerals follow the company preference. The unit letters stay Latin. Display only.
 */
export function formatFileSizeText(bytes: number | null | undefined, f: Numerals): string {
  if (bytes === null || bytes === undefined || !Number.isSafeInteger(bytes) || bytes < 0) return "";
  const n = bytes;
  if (n < 1024) return `${formatCountText(n, f)} B`;
  const unit = n < 1024 * 1024 ? 1024 : 1024 * 1024;
  const tenths = Math.floor((n * 20 + unit) / (2 * unit)); // round(n * 10 / unit), half up, integers only
  return `${formatDecimalText(`${Math.floor(tenths / 10)}.${tenths % 10}`, f, { minDecimals: 1, trimZeros: false })} ${unit === 1024 ? "KB" : "MB"}`;
}

/** Splits a plain decimal text into a scaled BigInt and its scale (exact; null for anything that is not a plain decimal). */
function scaled(text: string | null): { n: bigint; scale: number } | null {
  const m = /^(-)?(\d+)(?:\.(\d+))?$/.exec((text ?? "").trim());
  if (!m) return null;
  const frac = m[3] ?? "";
  const n = BigInt(m[2]! + frac);
  return { n: m[1] ? -n : n, scale: frac.length };
}

function scaledText(n: bigint, scale: number): string {
  const neg = n < 0n;
  const digits = (neg ? -n : n).toString().padStart(scale + 1, "0");
  const int = digits.slice(0, digits.length - scale);
  const frac = digits.slice(digits.length - scale).replace(/0+$/, "");
  return (neg ? "-" : "") + int + (frac ? "." + frac : "");
}

/** Exact product of two decimals as plain decimal text (BigInt, no floating point; display previews only, the server computes the stored value). Null when an input is not a plain decimal. */
export function multiplyDecimalText(a: DecimalInput, b: DecimalInput): string | null {
  const x = scaled(decimalString(a)), y = scaled(decimalString(b));
  return x && y ? scaledText(x.n * y.n, x.scale + y.scale) : null;
}

/** Exact sum of decimals as plain decimal text (BigInt). Null when any entry is null, undefined or not a plain decimal: nothing is silently skipped, callers pass validated values. */
export function sumDecimalText(values: readonly DecimalInput[]): string | null {
  const parts = values.map((v) => scaled(decimalString(v)));
  if (parts.some((p) => p === null)) return null;
  const ok = parts as { n: bigint; scale: number }[];
  const scale = ok.reduce((m, p) => Math.max(m, p.scale), 0);
  return scaledText(ok.reduce((sum, p) => sum + p.n * 10n ** BigInt(scale - p.scale), 0n), scale);
}

/** Date-only text (yyyy-MM-dd) in the company date format. No time zone is applied: a calendar date never shifts. Other text is returned unchanged. */
export function formatDateOnly(ymd: string, f: DisplayFormat): string {
  const m = /^(\d{4})-(\d{2})-(\d{2})/.exec(ymd);
  return m ? applyNumerals(datePart({ year: m[1]!, month: m[2]!, day: m[3]! }, f.dateFormat), f) : ymd;
}

/** F-112: a digit range in parentheses, such as "(0-9)", is isolated left-to-right (U+2066 .. U+2069) so that it keeps its order inside right-to-left text (otherwise Arabic shows "9-0"). Display only; the text is not otherwise changed. */
export function isolateDigitRange(label: string): string {
  return label.replace(/\(([0-9\u0660-\u0669]-[0-9\u0660-\u0669])\)/g, "(\u2066$1\u2069)");
}
