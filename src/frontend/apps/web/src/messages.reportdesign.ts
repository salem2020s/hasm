/**
 * Arabic and English texts of the shared report components (QA-19): report identity, collapsible filters and the optional hiding of zero rows. Merged into the main catalog by messages.ts.
 */
export const reportDesignAr: Record<string, string> = {
  "rd.results": "نتائج التقرير", "rd.company": "الشركة", "rd.period": "الفترة", "rd.currency": "العملة",
  "rd.filters": "المرشحات", "rd.filters_hide": "إخفاء المرشحات", "rd.filters_show": "إظهار المرشحات",
  "rd.hide_empty": "إخفاء الصفوف الصفرية", "rd.hidden_count": "أُخفي {n} من الصفوف الصفرية؛ لا تتأثر الإجماليات.",
};

export const reportDesignEn: Record<string, string> = {
  "rd.results": "Report results", "rd.company": "Company", "rd.period": "Period", "rd.currency": "Currency",
  "rd.filters": "Filters", "rd.filters_hide": "Hide filters", "rd.filters_show": "Show filters",
  "rd.hide_empty": "Hide zero rows", "rd.hidden_count": "{n} zero rows are hidden; totals are not affected.",
};
