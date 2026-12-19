import { DateInput, isValidIsoDate, type DateInputProps } from "@hasm/ui";
import { useEffect, useRef, useState } from "react";

export interface FilterDateInputProps extends Omit<DateInputProps, "onChange"> {
  /** Receives "" or a complete valid ISO date `yyyy-MM-dd`, never a partial entry. */
  onCommit: (value: string) => void;
}

/**
 * A date FILTER entry (UI-19 adoption M1). The shared DateInput reports every keystroke (a partial text too, so a form can show the server's refusal); a screen whose date state drives a request
 * would then fire a request per keystroke with an invalid date. This keeps the typed text in a local draft and hands the screen only "" or a complete valid ISO date, as the native date input did.
 * A change from outside (reset, load) replaces the draft.
 */
export function FilterDateInput({ value, onCommit, ...rest }: FilterDateInputProps) {
  const [draft, setDraft] = useState(value);
  const committed = useRef(value);
  useEffect(() => {
    if (value !== committed.current) { committed.current = value; setDraft(value); }
  }, [value]);
  return <DateInput {...rest} value={draft} onChange={(v) => {
    setDraft(v);
    const c = isValidIsoDate(v) ? v : "";
    if (c !== committed.current) { committed.current = c; onCommit(c); }
  }} />;
}
