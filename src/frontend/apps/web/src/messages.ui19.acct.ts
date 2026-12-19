/** UI-19 sprint (owner directive 2026-12-19), acct track: new texts live here so parallel agents never edit the same catalog file. Keys use the prefix `u19acct.`; both locales are mandatory. */
const rows: readonly (readonly [string, string, string])[] = [
  // QA-037 reversal confirmation
  ["reverse_original", "القيد الأصلي", "Original entry"],
  ["reverse_date_hint", "تاريخ قيد العكس المقترح هو تاريخ اليوم؛ يمكنك تغييره.", "The proposed reversal date is today; you can change it."],
  ["reverse_preview_title", "معاينة قيد العكس (الجانبان معكوسان)", "Reversal preview (debit and credit swapped)"],
  ["reverse_debit_after", "مدين في قيد العكس", "Debit in the reversal"],
  ["reverse_credit_after", "دائن في قيد العكس", "Credit in the reversal"],
  ["reverse_note", "عكس القيد ينشئ قيدًا مستقلًا بحالة مسودة يحتاج إلى ترحيل بعد إنشائه، ويبقى القيد الأصلي دون تعديل. لا يمكن أن يسبق تاريخ العكس تاريخ القيد الأصلي (وقيود عكس إقفال السنة والأرصدة الافتتاحية تحتفظ بتاريخ الأصل).", "Reversing creates an independent entry as a draft that still has to be posted, and leaves the original unchanged. The reversal date cannot precede the original entry's date (year-end and opening reversals keep the original date)."],
  ["account_unknown", "حساب غير متاح في الدليل", "Account not in the chart"],
  ["status_unknown", "حالة غير معروفة", "Unknown status"],
  // QA-039 adjustment entry
  ["adjust_new_title", "قيد تسوية جديد", "New adjustment entry"],
  ["adjust_original", "القيد الأصلي المراد تسويته", "Original entry being adjusted"],
  ["adjust_original_unavailable", "تعذّر عرض بيانات القيد الأصلي (قد لا تملك صلاحية عرضه).", "The original entry could not be shown (you may not be allowed to view it)."],
  ["adjust_source", "المصدر", "Source"],
  ["adjust_source_manual", "يدوي", "Manual"],
  ["adjust_source_automatic", "تلقائي", "Automatic"],
  ["adjust_suggested", "تسوية للقيد {number}", "Adjustment of entry {number}"],
  ["adjust_note", "قيد التسوية قيد مستقل يرجع إلى الأصل؛ لا يُعدَّل القيد الأصلي.", "An adjustment is an independent entry that refers to the original; the original is not changed."],
  // QA-024 information panel totals follow the document state
  ["info_totals_title", "إجماليات أسطر القيد ({status})", "Entry line totals ({status})"],
  ["info_totals_hint", "مجموع أسطر القيد كما هي محفوظة، للعرض فقط؛ إجماليات الخادم أدناه هي المرجع.", "The sum of the entry's lines as recorded: display only; the server totals below are authoritative."],
  // QA-S03 unbalanced entry explanation
  ["unbalanced_why", "القيد غير متوازن: الفرق بين المدين والدائن {difference} {currency}. لا يمكن تقديمه للاعتماد ولا ترحيله قبل أن يتساوى الجانبان.", "The entry is not balanced: debit and credit differ by {difference} {currency}. It cannot be submitted or posted until both sides are equal."],
  // QA-020 user names in history displays
  ["user_unavailable", "مستخدم غير متاح", "Unavailable user"],
  // QA-040 account statement
  ["col_posting_account", "حساب الترحيل", "Posting account"],
  // QA-008 personal notes
  ["back", "رجوع", "Back"],
  // QA-012 localized file input
  ["file_choose", "اختيار ملف", "Choose file"],
  ["file_none", "لم يُختر أي ملف", "No file chosen"],
  // QA-S02 chart template preview
  ["template_confirm", "تطبيق القالب", "Apply template"],
  ["template_preview", "معاينة القالب", "Template preview"],
  ["template_preview_name", "القالب", "Template"],
  ["template_preview_count", "عدد الحسابات التي ستُنشأ", "Accounts that will be created"],
  ["template_preview_current", "عدد الحسابات الحالية في الدليل", "Accounts currently in the chart"],
  ["template_not_applied", "لن يُطبَّق شيء قبل الضغط على «تطبيق القالب»؛ الإلغاء لا يغيّر الدليل.", "Nothing is applied until you press “Apply template”; cancelling leaves the chart unchanged."],
];

export const ui19AcctAr: Record<string, string> = Object.fromEntries(rows.map(([key, ar]) => [`u19acct.${key}`, ar]));
export const ui19AcctEn: Record<string, string> = Object.fromEntries(rows.map(([key, , en]) => [`u19acct.${key}`, en]));
