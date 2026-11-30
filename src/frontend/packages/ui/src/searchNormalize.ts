/**
 * Search normalisation shared by the Combobox (QA-08). Pure, locale independent, no Intl dependency, so Web and Tauri match identically.
 * - case folding and Latin accent removal (NFD, combining marks dropped);
 * - Arabic diacritics (tashkeel U+064B..U+065F, dagger alef U+0670) and tatweel U+0640 removed;
 * - alef forms (أ إ آ ٱ) -> ا, alef maqsura ى -> ي, ta marbuta ة -> ه, hamza-on-carrier ؤ -> و, ئ -> ي;
 * - Persian yeh ی -> ي and keheh ک -> ك;
 * - Arabic-Indic (U+0660..0669) and Persian (U+06F0..06F9) digits -> 0..9;
 * - runs of whitespace collapsed, ends trimmed.
 */
export function normalizeSearch(text: string): string {
  let out = "";
  for (const ch of text.normalize("NFD")) {
    const c = ch.codePointAt(0) as number;
    if ((c >= 0x0300 && c <= 0x036f) || (c >= 0x064b && c <= 0x065f) || c === 0x0670 || c === 0x0640) continue;
    if (c >= 0x0660 && c <= 0x0669) { out += String(c - 0x0660); continue; }
    if (c >= 0x06f0 && c <= 0x06f9) { out += String(c - 0x06f0); continue; }
    switch (ch) {
      case "أ": case "إ": case "آ": case "ٱ": out += "ا"; break;
      case "ى": case "ئ": case "ی": out += "ي"; break;
      case "ک": out += "ك"; break;
      case "ة": out += "ه"; break;
      case "ؤ": out += "و"; break;
      default: out += ch.toLowerCase();
    }
  }
  return out.replace(/\s+/g, " ").trim();
}
