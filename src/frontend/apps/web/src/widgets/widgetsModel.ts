/**
 * Pure model of the widget layout (W2-S6, D-307). The stored value is `{ ids: string[] }` (widget ids in the user's order). Absent = default = every widget the user may use.
 * A store is untrusted input: ids are validated, de-duplicated and capped; ids of widgets the user may not use now are never shown (and are dropped at the next change).
 */
export const MAX_WIDGETS = 12;
const ID = /^[a-z0-9][a-z0-9._-]{0,39}$/;

/** `null` = no recorded choice (default layout). A malformed value is treated as no choice. */
export function readWidgetIds(raw: unknown): string[] | null {
  const ids = raw && typeof raw === "object" ? (raw as { ids?: unknown }).ids : undefined;
  if (!Array.isArray(ids)) return null;
  const out: string[] = [];
  for (const x of ids) if (typeof x === "string" && ID.test(x) && !out.includes(x) && out.length < MAX_WIDGETS) out.push(x);
  return out;
}

/** The widgets shown: the stored order restricted to the available ones, or all available ones (in registry order) when nothing is recorded. */
export function effectiveIds(stored: string[] | null, available: readonly string[]): string[] {
  if (stored === null) return [...available];
  return stored.filter((id) => available.includes(id));
}

export const removeWidget = (shown: readonly string[], id: string): string[] => shown.filter((x) => x !== id);
export const addWidget = (shown: readonly string[], id: string, available: readonly string[]): string[] => (shown.includes(id) || !available.includes(id) || shown.length >= MAX_WIDGETS ? [...shown] : [...shown, id]);
export function moveWidget(shown: readonly string[], id: string, delta: -1 | 1): string[] {
  const i = shown.indexOf(id), j = i + delta;
  if (i < 0 || j < 0 || j >= shown.length) return [...shown];
  const next = [...shown];
  [next[i], next[j]] = [next[j]!, next[i]!];
  return next;
}
