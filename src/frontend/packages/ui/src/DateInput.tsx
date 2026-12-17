import type { InputHTMLAttributes } from "react";

/** Arabic-Indic and extended Arabic-Indic digits to Latin, so a typed date is always the ISO text the API reads (the display preference never changes what is sent). */
export function normalizeDateDigits(text: string): string {
  return text.replace(/[\u0660-\u0669]/g, (c) => String(c.charCodeAt(0) - 0x0660)).replace(/[\u06F0-\u06F9]/g, (c) => String(c.charCodeAt(0) - 0x06f0)).replace(/[\u2212\u2010-\u2015]/g, "-");
}

export interface DateInputProps extends Omit<InputHTMLAttributes<HTMLInputElement>, "type" | "value" | "onChange" | "inputMode" | "dir"> {
  /** The ISO date text `yyyy-MM-dd` (or "" / a partial entry). */
  value: string;
  onChange: (value: string) => void;
  /** A neutral pattern (never a real-looking date); pass catalogue text. */
  placeholder?: string;
}

/**
 * Locale-independent date entry (Q-L39, QL34-M3). The native `type="date"` control draws its text from the browser's locale (`mm/dd/yyyy` on an Arabic screen), which contradicts the app's own date
 * handling (D-278: one date helper). This control is a plain left-to-right text field for the ISO form `yyyy-MM-dd` that the API reads; Arabic-Indic digits and unicode minus signs are
 * normalised on input. No `inputMode`: a digit-only pad often has no hyphen. The native calendar picker is not offered (a recorded trade-off). The server stays the validator (a malformed value comes back as a field error). API-additive; nothing else in the design system changes.
 */
export function DateInput({ value, onChange, placeholder = "yyyy-mm-dd", maxLength = 10, ...rest }: DateInputProps) {
  return <input {...rest} type="text" dir="ltr" autoComplete="off" spellCheck={false} placeholder={placeholder} maxLength={maxLength} value={value} onChange={(e) => onChange(normalizeDateDigits(e.target.value))} />;
}
