import { createContext, useContext, useEffect, useRef, useState, type ChangeEvent, type InputHTMLAttributes } from "react";

/** Arabic-Indic and extended Arabic-Indic digits to Latin, so a typed date is always the ISO text the API reads (the display preference never changes what is sent). */
export function normalizeDateDigits(text: string): string {
  return text.replace(/[\u0660-\u0669]/g, (c) => String(c.charCodeAt(0) - 0x0660)).replace(/[\u06F0-\u06F9]/g, (c) => String(c.charCodeAt(0) - 0x06f0)).replace(/[\u2212\u2010-\u2015]/g, "-");
}

/** The company date formats a date can be SHOWN in (company setting `dateFormat`). The stored and sent text is always ISO `yyyy-MM-dd`. */
export type DateDisplayFormat = "yyyy-MM-dd" | "dd/MM/yyyy" | "MM/dd/yyyy";
const FORMATS: readonly DateDisplayFormat[] = ["yyyy-MM-dd", "dd/MM/yyyy", "MM/dd/yyyy"];
export const asDateDisplayFormat = (text: string | null | undefined): DateDisplayFormat => (FORMATS as readonly string[]).includes(text ?? "") ? text as DateDisplayFormat : "yyyy-MM-dd";

const DateFormatContext = createContext<DateDisplayFormat>("yyyy-MM-dd");
/** The app shell provides the company's date format once; every DateInput below shows and reads dates in it. Without a provider the ISO form is used. */
export const DateFormatProvider = DateFormatContext.Provider;
export const useDateFormat = (): DateDisplayFormat => useContext(DateFormatContext);

/** True for a real calendar date written `yyyy-MM-dd` (no time zone is involved: Feb 30 and month 13 are refused, a leap day is accepted only in a leap year). */
export function isValidIsoDate(iso: string): boolean {
  const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(iso);
  if (!m) return false;
  const y = Number(m[1]), mo = Number(m[2]), d = Number(m[3]);
  if (y < 1 || mo < 1 || mo > 12 || d < 1) return false;
  const leap = (y % 4 === 0 && y % 100 !== 0) || y % 400 === 0;
  return d <= [31, leap ? 29 : 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31][mo - 1]!;
}

/** ISO text to the shown form (string manipulation only; anything that is not a valid ISO date is returned as typed). */
export function isoToDisplayDate(iso: string, format: DateDisplayFormat): string {
  if (!isValidIsoDate(iso) || format === "yyyy-MM-dd") return iso;
  const [y, m, d] = iso.split("-");
  return format === "dd/MM/yyyy" ? `${d}/${m}/${y}` : `${m}/${d}/${y}`;
}

/** The shown form to ISO text, or null when it is not a complete real date in that format. Separators `/`, `-`, `.` and spaces are accepted between the parts. */
export function displayDateToIso(text: string, format: DateDisplayFormat): string | null {
  const t = normalizeDateDigits(text).trim();
  // A year-first entry (`2026-12-31`, also in a day-first company) is unambiguous and always read as ISO.
  const yearFirst = /^(\d{4})[-/. ](\d{1,2})[-/. ](\d{1,2})$/.exec(t);
  const m = yearFirst ?? (format === "yyyy-MM-dd" ? null : /^(\d{1,2})[-/. ](\d{1,2})[-/. ](\d{4})$/.exec(t));
  if (!m) return null;
  const [y, mo, d] = yearFirst || format === "yyyy-MM-dd" ? [m[1]!, m[2]!, m[3]!] : format === "dd/MM/yyyy" ? [m[3]!, m[2]!, m[1]!] : [m[3]!, m[1]!, m[2]!];
  const iso = `${y}-${mo.padStart(2, "0")}-${d.padStart(2, "0")}`;
  return isValidIsoDate(iso) ? iso : null;
}

export interface DateInputProps extends Omit<InputHTMLAttributes<HTMLInputElement>, "type" | "value" | "onChange" | "inputMode" | "dir"> {
  /** The ISO date text `yyyy-MM-dd` (or "" / a partial entry). Always ISO, whatever the shown format is. */
  value: string;
  /** Receives the ISO text when a complete valid date is typed, picked or pasted; otherwise what was typed (normalised) so the server can refuse it. */
  onChange: (value: string) => void;
  /** A neutral pattern (never a real-looking date); pass catalogue text. Defaults to the pattern of the shown format. */
  placeholder?: string;
  /** Overrides the format from {@link DateFormatProvider}. */
  displayFormat?: DateDisplayFormat;
  /** When given, a calendar button with this accessible name is shown; it opens the browser's native date picker. The picker's own text follows the browser/OS locale (a limit this component cannot change); what it returns is always the ISO date. */
  pickerLabel?: string;
}

/**
 * THE shared date entry (Q-L39, QL34-M3, QA-018). The native `type="date"` control draws its text from the browser's locale (`mm/dd/yyyy` on an Arabic screen), which contradicts the app's own date
 * handling (D-278: one date helper). This control is a plain left-to-right text field that shows the date in the COMPANY date format (`yyyy-MM-dd`, `dd/MM/yyyy` or `MM/dd/yyyy`) and always reports
 * the ISO text `yyyy-MM-dd` that the API reads and stores. Arabic-Indic digits and unicode minus signs are normalised, a complete date is checked against the real calendar (no time-zone conversion happens: a
 * calendar date never shifts) and an incomplete or impossible entry marks the field `aria-invalid` once the user leaves it. No `inputMode`: a digit-only pad often has no hyphen. The server stays the validator.
 */
export function DateInput({ value, onChange, placeholder, displayFormat, pickerLabel, maxLength = 10, onBlur, onFocus, ...rest }: DateInputProps) {
  const inherited = useDateFormat();
  const format = displayFormat ?? inherited;
  const [text, setText] = useState(() => isoToDisplayDate(value, format));
  const [touched, setTouched] = useState(false);
  const lastIso = useRef<string>(value);   // the ISO text this field last reported (or received): a parent echo of it must not rewrite what the user is typing
  const shownFormat = useRef<DateDisplayFormat>(format);
  const focused = useRef(false);
  useEffect(() => {
    const formatChanged = shownFormat.current !== format;
    shownFormat.current = format;
    if (value !== lastIso.current) { lastIso.current = value; setText(isoToDisplayDate(value, format)); }
    else if (formatChanged && !focused.current && isValidIsoDate(value)) setText(isoToDisplayDate(value, format));   // only the company format changed (not focused): redraw the same date in the new format   // a change from outside (reset, load); the user's own typing echoes back unchanged and is left alone
  }, [value, format]);
  const picker = useRef<HTMLInputElement>(null);

  const emit = (raw: string) => {
    const iso = displayDateToIso(raw, format);
    const out = iso ?? normalizeDateDigits(raw);
    lastIso.current = out;
    onChange(out);
  };
  const invalid = touched && text.trim() !== "" && displayDateToIso(text, format) === null;
  const input = (
    <input {...rest} type="text" dir="ltr" autoComplete="off" spellCheck={false} placeholder={placeholder ?? format.toLowerCase()} maxLength={maxLength} value={text}
      aria-invalid={rest["aria-invalid"] ?? (invalid ? true : undefined)}
      onChange={(e: ChangeEvent<HTMLInputElement>) => { setText(normalizeDateDigits(e.target.value)); emit(e.target.value); }}
      onFocus={(e) => { focused.current = true; onFocus?.(e); }}
      onBlur={(e) => { focused.current = false; setTouched(true); const iso = displayDateToIso(text, format); if (iso) setText(isoToDisplayDate(iso, format)); onBlur?.(e); }} />
  );
  if (!pickerLabel) return input;
  return (
    <span className="date-input-group">
      {input}
      <button type="button" className="date-picker-button" aria-label={pickerLabel} disabled={rest.disabled || rest.readOnly}
        onClick={() => { const el = picker.current; if (!el) return; el.value = isValidIsoDate(value) ? value : ""; if (typeof el.showPicker === "function") el.showPicker(); else el.click(); }}>
        <svg aria-hidden="true" viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="currentColor" strokeWidth="1.75" strokeLinecap="round" strokeLinejoin="round" focusable="false"><rect x="4" y="5" width="16" height="15" rx="2" /><path d="M4 10h16M9 3v4M15 3v4" /></svg>
      </button>
      <input ref={picker} type="date" className="visually-hidden" tabIndex={-1} aria-hidden="true" onChange={(e) => { if (e.target.value) { setText(isoToDisplayDate(e.target.value, format)); lastIso.current = e.target.value; onChange(e.target.value); } }} />
    </span>
  );
}
