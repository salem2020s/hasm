/** UI-19 sprint (owner directive 2026-12-19), shell track: new texts live here so parallel agents never edit the same catalog file. Keys use the prefix `u19shell.`; both locales are mandatory. */
const rows: readonly (readonly [string, string, string])[] = [
  ["companyLoading", "جارٍ تحميل الشركة…", "Loading company…"],
  ["companyNone", "لا توجد شركة نشطة", "No active company"],
  ["companySelect", "اختر شركة للمتابعة", "Select a company to continue"],
  ["companyUnnamed", "شركة بلا اسم", "Unnamed company"],
  ["notificationsLoading", "جارٍ تحميل الإشعارات…", "Loading notifications…"],
  ["versionUnavailable", "غير متاح", "Unavailable"],
  ["build", "البناء", "Build"],
  ["channel", "القناة", "Channel"],
];

export const ui19ShellAr: Record<string, string> = Object.fromEntries(rows.map(([key, ar]) => [`u19shell.${key}`, ar]));
export const ui19ShellEn: Record<string, string> = Object.fromEntries(rows.map(([key, , en]) => [`u19shell.${key}`, en]));
