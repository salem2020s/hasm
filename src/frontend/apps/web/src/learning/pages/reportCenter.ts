import type { PageAssistance } from "../types";

/** Report Center (/accounting/report-center): the list of reports the signed-in user may open, taken from the server's report definitions. UI-19 QA-035. Reviewer checklist: docs/LEARNING-CONTENT-GUIDE.md. */
export const reportCenterAssistance: PageAssistance = {
  pageId: "accounting.report-center",
  featureId: "report-center",
  availability: "available",
  contentVersion: 1,
  appliesFrom: "1.0.0",
  sources: ["docs/PHASE-3.3.md (S6)", "D-285"],
  what: {
    ar: "مركز التقارير قائمة بالتقارير التي يحق لك الاطلاع عليها؛ يعرض كل تقرير صيغ التصدير ومعاملاته، ويفتحه على شاشته.",
    en: "The Report Center lists the reports you may view; each card shows the report's export formats and parameters and opens it on its own screen.",
  },
  why: {
    ar: "للوصول إلى التقارير من مكان واحد ومعرفة ما يتيحه كل تقرير (المقارنة، التجميع، التصدير) قبل فتحه.",
    en: "To reach the reports from one place and see what each offers (comparison, grouping, export) before opening it.",
  },
  when: {
    ar: "عندما تبحث عن تقرير ولا تعرف شاشته، أو تريد التأكد من أن حسابك يملك صلاحية تصديره.",
    en: "When you look for a report and do not know its screen, or want to check whether your account may export it.",
  },
  how: {
    ar: [
      "اقرأ بطاقة التقرير: الصيغ المتاحة وهل تملك صلاحية التصدير والمعاملات التي يقبلها.",
      "اضغط «فتح» لتنتقل إلى شاشة التقرير نفسها (ميزان المراجعة أو كشف الحساب أو القوائم المالية أو حركة الصندوق).",
      "اضبط الفترة والمرشحات في الشاشة ثم شغّل التقرير.",
      "استخدم زر «رجوع» للعودة إلى المركز.",
    ],
    en: [
      "Read the report's card: the available formats, whether you may export, and the parameters it accepts.",
      "Press Open to go to that report's own screen (trial balance, account statement, financial statements or cash movement).",
      "Set the period and filters on that screen, then run the report.",
      "Use the Back button to return to the Center.",
    ],
  },
  example: {
    title: { ar: "الوصول إلى الميزانية العمومية", en: "Finding the balance sheet" },
    story: {
      ar: "يريد محاسب رصيد الشركة في نهاية الشهر بالدينار الأردني (JOD). يفتح مركز التقارير ويضغط «فتح» في بطاقة الميزانية العمومية، فتظهر شاشة القوائم المالية على التبويب المطلوب.",
      en: "An accountant wants the company's position at month end in Jordanian dinars (JOD). They open the Report Center and press Open on the balance sheet card; the financial statements screen opens on the requested tab.",
    },
    currency: "JOD",
  },
  mistakes: {
    ar: [
      "افتراض أن غياب تقرير من القائمة عطل؛ القائمة تتبع صلاحياتك.",
      "الظن أن المركز يعرض أرقاماً؛ الأرقام تظهر في شاشة كل تقرير.",
    ],
    en: [
      "Assuming a report missing from the list is a fault; the list follows your permissions.",
      "Expecting figures in the Center; the figures appear on each report's own screen.",
    ],
  },
  tips: {
    ar: ["صلاحية الاطلاع على تقرير لا تعني صلاحية تصديره؛ البطاقة تذكر ذلك.", "المصمم المرئي للتقارير مرحلة لاحقة ولا يوجد حالياً."],
    en: ["Permission to view a report is not permission to export it; the card says which you hold.", "The visual report designer is a later stage and does not exist yet."],
  },
  terms: ["trial-balance", "financial-statements", "general-ledger"],
  related: [{ pageId: "accounting.ledger-reports" }, { pageId: "accounting.financial-statements" }, { pageId: "accounting.cash-movement" }],
};
