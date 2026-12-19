import type { PageAssistance } from "../types";

/** Cash account movement report (/accounting/cash-movement): read-only report of one cashbox or bank account from posted ledger lines. UI-19 QA-035. Reviewer checklist: docs/LEARNING-CONTENT-GUIDE.md. */
export const cashMovementAssistance: PageAssistance = {
  pageId: "accounting.cash-movement",
  featureId: "cash-movement-report",
  availability: "available",
  contentVersion: 1,
  appliesFrom: "1.0.0",
  sources: ["docs/PHASE-3.3.md", "D-285"],
  what: {
    ar: "يعرض هذا التقرير حركة صندوق أو حساب مصرفي واحد: الرصيد الافتتاحي ثم السطور المرحَّلة بالمدين والدائن والرصيد الجاري ثم الرصيد الختامي.",
    en: "This report shows the movement of one cashbox or bank account: the opening balance, then the posted lines with debit, credit and running balance, then the closing balance.",
  },
  why: {
    ar: "لمتابعة ما دخل الصندوق أو الحساب المصرفي وما خرج منه ومراجعة مصدر كل حركة.",
    en: "To follow what came into and went out of a cashbox or bank account and to check the source of each movement.",
  },
  when: {
    ar: "عند مطابقة رصيد الصندوق مع الجرد الفعلي، أو عند البحث عن حركة محددة في فترة.",
    en: "When you compare the cashbox balance with a physical count, or look for a specific movement in a period.",
  },
  how: {
    ar: [
      "اختر الصندوق أو الحساب المصرفي من القائمة؛ يمكنك البحث بالرمز أو بالاسم.",
      "أدخل تاريخ البداية والنهاية بالصيغة yyyy-mm-dd، ويجب ألا يسبق تاريخ النهاية تاريخ البداية.",
      "اضغط «عرض» لقراءة الحركات، وافتح رقم القيد لمن يملك صلاحية القيود.",
      "التصدير يظهر لمن يملك صلاحية التصدير بالصيغ التي يقدمها الخادم.",
    ],
    en: [
      "Pick the cashbox or bank account from the list; you can search by code or name.",
      "Enter the start and end dates as yyyy-mm-dd; the end date must not be before the start date.",
      "Press Show to read the movements, and open an entry number if you hold the journal permission.",
      "Export appears for users who hold the export permission, in the formats the server offers.",
    ],
  },
  example: {
    title: { ar: "حركة الصندوق في شهر", en: "Cashbox movement in a month" },
    story: {
      ar: "افتتح الصندوق الشهر برصيد 1,000 دينار (JOD)، ثم قُبض 400 دينار ودُفع 150 دينار. يعرض التقرير سطرين مرحَّلين ورصيداً ختامياً 1,250 ديناراً.",
      en: "A cashbox opened the month with 1,000 dinars (JOD), then 400 were received and 150 paid. The report shows two posted lines and a closing balance of 1,250 dinars.",
    },
    currency: "JOD",
  },
  mistakes: {
    ar: [
      "توقع ظهور قيد غير مرحَّل؛ التقرير للقيود المرحَّلة فقط.",
      "قراءة الرصيد الختامي دون التحقق من الفترة المختارة.",
    ],
    en: [
      "Expecting an entry that is not posted; the report reads posted entries only.",
      "Reading the closing balance without checking the chosen period.",
    ],
  },
  tips: {
    ar: ["الاطلاع على هذا التقرير يتطلب أيضاً صلاحية تقارير دفتر الأستاذ العام.", "التقرير للقراءة ولا يعدّل أي رقم."],
    en: ["Viewing this report also needs the ledger report permission.", "The report is read-only and never changes a figure."],
  },
  terms: ["cashbox", "running-balance", "opening-balance", "closing-balance"],
  related: [{ pageId: "company.cash-accounts" }, { pageId: "accounting.ledger-reports" }, { pageId: "accounting.report-center" }],
};
