/**
 * Language QA rules (owner directive 2026-12-01). The official product name is «حسم» in Arabic and «HASM» in English.
 * Known misspellings and brand mistakes are listed here ONCE; branding.test.ts applies them to every catalog string and checks index.html
 * (the Tauri window title is not covered by a test yet). Add a rule whenever a new mistake is found (never delete one).
 */
export const AR_BRAND = "حسم";
export const EN_BRAND = "HASM";

/** Arabic strings must never contain these spellings of the product name (matched after removing tashkeel and tatweel). */
export const AR_FORBIDDEN: readonly { pattern: RegExp; why: string }[] = [
  { pattern: /هسم/u, why: "misspelling of the product name (correct: حسم)" },
  { pattern: /هاسم/u, why: "transliteration of HASM; the Arabic product name is حسم" },
  { pattern: /حاسم(?=\s*(?:ERP|HASM|للمحاسبة|لإدارة))/u, why: "misspelling of the product name (correct: حسم)" },
];

/** English strings must write the product name in capitals; other casings are brand mistakes (code identifiers are not catalog strings). */
export const EN_FORBIDDEN: readonly { pattern: RegExp; why: string }[] = [
  { pattern: /\b(?:Hasm|hasm)\b/u, why: "product name is HASM in English" },
  { pattern: /\bH\.A\.S\.M\b/u, why: "product name is HASM in English" },
];

export const stripTashkeel = (s: string): string => s.replace(/[ـً-ٰٟ]/gu, "");
