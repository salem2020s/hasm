/** UI-19 sprint (owner directive 2026-12-19), adoption track: new texts live here. Keys use the prefix `u19adopt.`; both locales are mandatory. */
const rows: readonly (readonly [string, string, string])[] = [
  ["pickDate", "اختيار التاريخ", "Pick a date"],
];

export const ui19AdoptAr: Record<string, string> = Object.fromEntries(rows.map(([key, ar]) => [`u19adopt.${key}`, ar]));
export const ui19AdoptEn: Record<string, string> = Object.fromEntries(rows.map(([key, , en]) => [`u19adopt.${key}`, en]));
