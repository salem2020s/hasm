/** Command registry strings (R5-2a, D-399): the Go menu name and the localized explanation of every refusal or disabled reason. Command labels reuse existing keys. */
export const commandsAr: Record<string, string> = {
  "cmd.menu.file": "ملف",
  "cmd.file.import": "استيراد البيانات",
  "cmd.menu.go": "انتقال",
  "cmd.reason.not_authorized": "ليست لديك صلاحية استخدام هذا الأمر، لذلك لم يُنفَّذ شيء.",
  "cmd.reason.unknown": "لم يعد هذا الأمر موجوداً، لذلك لم يُنفَّذ شيء.",
  "cmd.reason.unavailable": "هذا الأمر غير متاح هنا الآن، لذلك لم يُنفَّذ شيء.",
  "cmd.reason.context_changed": "تغيّرت الشركة أو الجلسة بعد عرض هذا الأمر، لذلك لم يُنفَّذ شيء.",
  "cmd.reason.locked": "الجلسة مقفلة. سجّل الدخول مجدداً للمتابعة، ولم يُنفَّذ شيء.",
  "cmd.reason.guard_pending": "توجد تغييرات غير محفوظة تحتاج إلى قرارك أولاً، لذلك لم يُنفَّذ شيء بعد.",
};
export const commandsEn: Record<string, string> = {
  "cmd.menu.file": "File",
  "cmd.file.import": "Import data",
  "cmd.menu.go": "Go",
  "cmd.reason.not_authorized": "You do not have permission to use this command, so nothing was done.",
  "cmd.reason.unknown": "That command no longer exists, so nothing was done.",
  "cmd.reason.unavailable": "That command is not available here right now, so nothing was done.",
  "cmd.reason.context_changed": "The company or session changed after this command was shown, so nothing was done.",
  "cmd.reason.locked": "The session is locked. Sign in again to continue; nothing was done.",
  "cmd.reason.guard_pending": "Unsaved changes need a decision first, so nothing was done yet.",
};
