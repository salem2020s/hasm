/** UI-19 sprint (owner directive 2026-12-19), acct track: new texts live here so parallel agents never edit the same catalog file. Keys use the prefix `u19acct.`; both locales are mandatory. */
const rows: readonly (readonly [string, string, string])[] = [
  // QA-037 reversal confirmation
  ["reverse_original", "القيد الأصلي", "Original entry"],
  ["reverse_date_hint", "تاريخ قيد العكس المقترح هو تاريخ اليوم؛ يمكنك تغييره.", "The proposed reversal date is today; you can change it."],
  ["reverse_preview_title", "معاينة قيد العكس (الجانبان معكوسان)", "Reversal preview (debit and credit swapped)"],
  ["reverse_debit_after", "مدين في قيد العكس", "Debit in the reversal"],
  ["reverse_credit_after", "دائن في قيد العكس", "Credit in the reversal"],
  ["reverse_note", "عكس القيد ينشئ قيدًا محاسبيًا مستقلًا ويُبقي القيد الأصلي كما هو دون تعديل.", "Reversing creates an independent accounting entry and preserves the original entry unchanged."],
];

export const ui19AcctAr: Record<string, string> = Object.fromEntries(rows.map(([key, ar]) => [`u19acct.${key}`, ar]));
export const ui19AcctEn: Record<string, string> = Object.fromEntries(rows.map(([key, , en]) => [`u19acct.${key}`, en]));
