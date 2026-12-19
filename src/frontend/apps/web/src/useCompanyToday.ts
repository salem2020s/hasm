import { useEffect, useMemo, useState } from "react";
import { companyToday } from "./format";
import { useDisplayFormat } from "./useDisplayFormat";

/**
 * Q-L41 (A7-M1, D-278): the company business date, reactive ONLY to the company time zone arriving or changing after the screen mounted (a delayed settings load; C8 F-4: recomputed when the zone arrives).
 * It is deliberately NOT re-read on re-render: the value is fixed per (mount, zone), so an open form never changes its date by itself when company midnight passes (review M1 of Q-L41; same rule as the Exchange
 * Rates screen of Q-L40). A UI DEFAULT only: the date fields stay visible, required and editable, and every date is validated by the server exactly as before.
 */
export function useCompanyToday(): string {
  const { format } = useDisplayFormat();
  const zone = format.timeZone;
  // eslint-disable-next-line react-hooks/exhaustive-deps -- keyed on the zone on purpose: the clock is read when the zone is first known or changes, never on a plain re-render
  return useMemo(() => companyToday(zone), [zone]);
}

/**
 * Keeps an UNTOUCHED date default equal to the company date: when `today` changes (the zone arrived) and the user has not edited the field, `apply` receives the new default.
 * A date the user typed (`touched`) is never overwritten.
 */
export function useFollowCompanyToday(today: string, touched: boolean, apply: (today: string) => void): void {
  useEffect(() => { if (!touched) apply(today); }, [today, touched]); // eslint-disable-line react-hooks/exhaustive-deps -- `apply` is a state setter or closes over one
}

/**
 * The common case: one untouched date default of a form. `apply(today)` is called on mount and whenever the company date changes while the user has not touched the field;
 * `touch()` (call it from the field's change handler) stops that for good, `reset()` (after a save that blanks the form) starts following again.
 */
export function useDateDefault(apply: (today: string) => void): { today: string; touch: () => void; reset: () => void } {
  const today = useCompanyToday();
  const [touched, setTouched] = useState(false);
  useFollowCompanyToday(today, touched, apply);
  return { today, touch: () => setTouched(true), reset: () => setTouched(false) };
}

/** Moves the date inside a JSON form snapshot (the dirty-baseline of a form) so that following the company date never makes an untouched form look edited. */
export function snapshotWithDate(snapshot: string, key: string, date: string): string {
  const o = JSON.parse(snapshot) as Record<string, unknown>;
  return o[key] === date ? snapshot : JSON.stringify({ ...o, [key]: date });
}

/** The first day of the month of `today` (`yyyy-MM-01`) and the last day of that month, from the company date (no browser clock involved). */
export const monthStartOf = (today: string): string => `${today.slice(0, 7)}-01`;
export function monthEndOf(today: string): string {
  const [y, m] = [Number.parseInt(today.slice(0, 4), 10), Number.parseInt(today.slice(5, 7), 10)];
  const last = new Date(Date.UTC(y, m, 0)).getUTCDate();      // day 0 of the next month
  return `${today.slice(0, 7)}-${String(last).padStart(2, "0")}`;
}
