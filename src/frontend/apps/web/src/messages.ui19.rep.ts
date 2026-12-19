/** UI-19 sprint (owner directive 2026-12-19), rep track: new texts live here so parallel agents never edit the same catalog file. Keys use the prefix `u19rep.`; both locales are mandatory. */
const rows = [] as unknown as readonly (readonly [string, string, string])[];

export const ui19RepAr: Record<string, string> = Object.fromEntries(rows.map(([key, ar]) => [`u19rep.${key}`, ar]));
export const ui19RepEn: Record<string, string> = Object.fromEntries(rows.map(([key, , en]) => [`u19rep.${key}`, en]));
