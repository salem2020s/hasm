/** UI-19 sprint (owner directive 2026-12-19), acct track: new texts live here so parallel agents never edit the same catalog file. Keys use the prefix `u19acct.`; both locales are mandatory. */
const rows = [] as unknown as readonly (readonly [string, string, string])[];

export const ui19AcctAr: Record<string, string> = Object.fromEntries(rows.map(([key, ar]) => [`u19acct.${key}`, ar]));
export const ui19AcctEn: Record<string, string> = Object.fromEntries(rows.map(([key, , en]) => [`u19acct.${key}`, en]));
