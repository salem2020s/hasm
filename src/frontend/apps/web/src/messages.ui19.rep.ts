/** UI-19 sprint (owner directive 2026-12-19), rep track: new texts live here so parallel agents never edit the same catalog file. Keys use the prefix `u19rep.`; both locales are mandatory. */
const rows: readonly (readonly [string, string, string])[] = [
  ["date.invalid", "التاريخ غير صالح. استخدم الصيغة yyyy-mm-dd بتاريخ فعلي.", "The date is not valid. Use the format yyyy-mm-dd with a real date."],
  ["date.range", "يجب ألا يسبق تاريخ النهاية تاريخ البداية.", "The end date must not be before the start date."],
  ["picker.id_fallback", "تعذّر تحميل القائمة (قد لا تملك صلاحية عرضها). أدخل المعرّف مباشرة.", "The list could not be loaded (you may not be allowed to view it). Enter the id directly."],
  ["back", "رجوع", "Back"],
];

export const ui19RepAr: Record<string, string> = Object.fromEntries(rows.map(([key, ar]) => [`u19rep.${key}`, ar]));
export const ui19RepEn: Record<string, string> = Object.fromEntries(rows.map(([key, , en]) => [`u19rep.${key}`, en]));
