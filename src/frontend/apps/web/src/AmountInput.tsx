import { useEffect, useRef, useState, type InputHTMLAttributes } from "react";
import { formatAmount, parseAmount, type AmountErrorCode } from "./amountInput";
import { useDisplayFormat } from "./useDisplayFormat";

/**
 * QA-021: the shared amount text input. The user types or pastes any accepted notation (Latin or Arabic-Indic digits, thousands separators);
 * `onAmountChange` receives the canonical exact decimal STRING ("1234.50", digits and "." only) or `null` with the refusal code. Nothing goes through
 * floating point and nothing is rounded: a value with more fraction digits than `maxFraction` is refused. On blur a valid value is shown grouped,
 * padded to `minFraction` and in the company numerals. `null` means "invalid, do not submit": the parent keeps its previous canonical value unless it clears it on `null`, so a caller must treat `null` as a blocking error.
 * The decimal mark read is "." (grouping ",") until a company decimal-separator setting exists (D-276). Always left-to-right so digits never reorder inside Arabic text. The stored/sent value is the canonical string only.
 */
export interface AmountInputProps extends Omit<InputHTMLAttributes<HTMLInputElement>, "value" | "onChange" | "type" | "dir" | "inputMode"> {
  /** Canonical decimal string, or "" for no value. */
  value: string;
  onAmountChange(value: string | null, error?: AmountErrorCode): void;
  /** Fraction digits shown at least on blur (the currency's minor units); default 2. */
  minFraction?: number;
  /** Maximum fraction digits accepted; default 4. */
  maxFraction?: number;
}

/** Only "" or a canonical decimal string is ever shown: a screen that must remember "typed but not a valid amount" stores any other text (see {@link keepAmount}); it never rewrites what the user is typing. */
const isShowable = (v: string) => v === "" || /^\d+(\.\d+)?$/.test(v);
/** For screens whose state is one text per field and whose validation reads it: a refused entry is kept as this marker (never a valid amount, so the screen's own validation message shows). */
export const keepAmount = (value: string | null): string => value ?? "?";

export function AmountInput({ value, onAmountChange, minFraction = 2, maxFraction = 4, onBlur, ...rest }: AmountInputProps) {
  const { format } = useDisplayFormat();
  const show = (canonical: string) => (canonical === "" ? "" : formatAmount(canonical, { minFraction, numeralSystem: format.numeralSystem }));
  const [text, setText] = useState(() => show(value));
  const typed = useRef<string | null>(null);   // the canonical value of what the user typed: an echo of it from the parent must not overwrite the text mid-typing
  useEffect(() => { if (value !== typed.current && isShowable(value)) { typed.current = value; setText(show(value)); } }, [value, minFraction, format.numeralSystem]);   // eslint-disable-line react-hooks/exhaustive-deps

  const report = (raw: string) => {
    if (raw.trim() === "") { typed.current = ""; onAmountChange(""); return; }
    const r = parseAmount(raw, { maxFraction });
    if (r.ok) { typed.current = r.value; onAmountChange(r.value); } else { typed.current = null; onAmountChange(null, r.error); }
  };
  return <input {...rest} type="text" inputMode="decimal" dir="ltr" autoComplete="off" value={text}
    onChange={(e) => { setText(e.target.value); report(e.target.value); }}
    onBlur={(e) => {
      const r = parseAmount(text, { maxFraction });
      if (r.ok) setText(show(r.value));
      onBlur?.(e);
    }} />;
}
