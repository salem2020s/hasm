/**
 * Pinned commands (Revision 5 slice R5-4a): pure model. Pins are shown first in the Command Palette. Which commands a user pinned is presentation only; it never grants, reveals or runs anything:
 * every pin is resolved against the shared command registry at render time and run through `executeCommand`, so an unauthorized or unavailable command is simply absent.
 * Stored device-locally (key `workspace.quickAccess`); a server-backed per-user copy needs a backend registry key (R5-4b) and is NOT done here.
 */
/** At most this many pins are CHOSEN among the commands visible to the user. */
export const MAX_PINS = 6;
/** Stored list bound: visible pins plus pins of existing commands hidden in the current company (kept so they return in another company). */
export const MAX_STORED = 64;
export const DEFAULT_PINS: readonly string[] = ["go.journal", "go.accounts"];
export const TOOLBAR_DEFAULTS = ["find-commands", "calculator", "info"] as const;
export const TOOLBAR_GLYPHS: Readonly<Record<string, string>> = {
  "find-commands": "⌕", calculator: "±", info: "ⓘ", "view.create": "▤", "view.refresh": "↻", "go.reports": "▧", "file.import": "↓",
};
const ID = /^[a-z][a-z0-9.-]{0,39}$/;

/** Reads a stored value (untrusted): `{ v: 1, ids }`; anything else is "never chosen" (null = use the defaults). An explicit empty list is kept as empty. */
export function readPins(raw: unknown): string[] | null {
  if (typeof raw !== "object" || raw === null) return null;
  const o = raw as { v?: unknown; ids?: unknown };
  if (o.v !== 1 || !Array.isArray(o.ids)) return null;
  const out: string[] = [];
  for (const x of o.ids) if (typeof x === "string" && ID.test(x) && !out.includes(x)) out.push(x);
  return out.slice(0, MAX_STORED);
}

export const effectivePins = (raw: unknown): string[] => readPins(raw) ?? [...DEFAULT_PINS];

/** Toggles one pin, keeping the cap and the order of `candidates` (the chooser's order). Returns the same list when the cap would be exceeded. */
export function togglePin(current: readonly string[], id: string, candidates: readonly string[]): string[] {
  if (current.includes(id)) return current.filter((x) => x !== id);
  if (current.length >= MAX_PINS) return [...current];
  const next = [...current, id];
  return [...candidates.filter((c) => next.includes(c)), ...next.filter((c) => !candidates.includes(c))];
}
