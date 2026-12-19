/** UI-19 sprint (owner directive 2026-12-19), shell track: new texts live here so parallel agents never edit the same catalog file. Keys use the prefix `u19shell.`; both locales are mandatory. */
const rows = [] as unknown as readonly (readonly [string, string, string])[];

export const ui19ShellAr: Record<string, string> = Object.fromEntries(rows.map(([key, ar]) => [`u19shell.${key}`, ar]));
export const ui19ShellEn: Record<string, string> = Object.fromEntries(rows.map(([key, , en]) => [`u19shell.${key}`, en]));
