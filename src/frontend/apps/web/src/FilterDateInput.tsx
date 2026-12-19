import { DateInput, isValidIsoDate, type DateInputProps } from "@hasm/ui";
import { useEffect, useRef, useState } from "react";

export interface FilterDateInputProps extends Omit<DateInputProps, "onChange"> {
  /** Receives "" or a complete valid ISO date `yyyy-MM-dd`, never a partial entry. */
  onCommit: (value: string) => void;
  /**
   * Change this (e.g. a counter bumped by "Clear filters") to discard a partial draft even when the committed value does not change (it was already ""), so no stale partial text stays visible in a cleared filter.
   */
  resetKey?: number;
}

/**
 * A date FILTER entry (UI-19 adoption M1). The shared DateInput reports every keystroke (a partial text too, so a form can show the server's refusal); a screen whose date state drives a request
 * would then fire a request per keystroke with an invalid date. This keeps the typed text in a local draft and hands the screen only "" or a complete valid ISO date, as the native date input did.
 * A change from outside (reset, load) replaces the draft.
 * Note: DateInput accepts a one-digit month or day ("2026-03-3", "2026-3-3") as a real date and pads it, so typing 2026-03-31 passes through the valid 2026-03-03 and may commit it once on the way (a valid date, never an error).
 */
export function FilterDateInput({ value, onCommit, resetKey, ...rest }: FilterDateInputProps) {
  const [draft, setDraft] = useState(value);
  const committed = useRef(value);
  useEffect(() => {
    if (value !== committed.current) { committed.current = value; setDraft(value); }
  }, [value]);
  const lastReset = useRef(resetKey);
  useEffect(() => {
    if (resetKey !== lastReset.current) { lastReset.current = resetKey; committed.current = value; setDraft(value); }
  }, [resetKey, value]);
  return <DateInput {...rest} value={draft} onChange={(v) => {
    setDraft(v);
    const c = isValidIsoDate(v) ? v : "";
    if (c !== committed.current) { committed.current = c; onCommit(c); }
  }} />;
}
