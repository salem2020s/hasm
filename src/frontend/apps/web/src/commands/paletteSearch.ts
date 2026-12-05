import { normalizeSearch } from "@hasm/ui";

/** One searchable command: only authorized, available commands are ever passed in (the palette never sees, counts or matches a command the user may not use). */
export interface PaletteEntry {
  readonly id: string;
  /** Localized label shown to the user. */
  readonly label: string;
  /** Localized menu name, shown beside the label; also searchable. */
  readonly group: string;
  /** Localized aliases (may be empty). */
  readonly aliases: readonly string[];
}

/**
 * Local, non-AI command search (Revision 5 slice R5-5a). Pure and locale independent: both the query and the candidates go through the shared `normalizeSearch`
 * (case, Latin accents, Arabic diacritics and tatweel, alef/yeh/heh forms, Arabic-Indic digits), so "اسـتيراد" finds "استيراد" and "IMPORT" finds "Import".
 * Every whitespace-separated word of the query must match (a prefix of a word, otherwise a substring) in the label, alias or group. Ranking: label starts with the query, then a label word
 * starts with it, then a label substring, then alias or group only; ties keep the registry order. An empty query returns every entry in registry order. No network, no storage.
 */
export function searchPalette(entries: readonly PaletteEntry[], query: string): PaletteEntry[] {
  const words = normalizeSearch(query).split(" ").filter(Boolean);
  if (words.length === 0) return [...entries];
  const scored: { e: PaletteEntry; score: number; i: number }[] = [];
  entries.forEach((e, i) => {
    const label = normalizeSearch(e.label);
    const other = [...e.aliases, e.group].map(normalizeSearch);
    let total = 0;
    for (const w of words) {
      let s: number;
      if (label.startsWith(w)) s = 0;
      else if (label.split(" ").some((x) => x.startsWith(w))) s = 1;
      else if (label.includes(w)) s = 2;
      else if (other.some((o) => o.split(" ").some((x) => x.startsWith(w)))) s = 3;
      else if (other.some((o) => o.includes(w))) s = 4;
      else return;
      total += s;
    }
    scored.push({ e, score: total, i });
  });
  return scored.sort((a, b) => a.score - b.score || a.i - b.i).map((x) => x.e);
}
