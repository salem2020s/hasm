import type { PageAssistance } from "../types";

/** Journal entries (/accounting/journal). Facts are limited to the implemented behaviour (docs/PHASE-3.2B.md); reviewer checklist: docs/LEARNING-CONTENT-GUIDE.md. */
export const journalAssistance: PageAssistance = {
  pageId: "accounting.journal",
  featureId: "journal-entries",
  availability: "available",
  contentVersion: 3,
  appliesFrom: "1.0.0",
  sources: ["SRS section 5", "docs/PHASE-3.2B.md (items 5, 6 and S5)", "docs/PHASE-3.1D.md", "D-285", "D-371"],
  review: { status: "UNREVIEWED", accountingReviewer: "", editorialReviewer: "", reviewedOn: "" },
  what: {
    ar: "شاشة قيود اليومية: تسجّل فيها العمليات المحاسبية كقيود مدينة ودائنة وتتابع حالتها حتى الترحيل.",
    en: "The journal entries screen: you record accounting transactions as debit and credit lines and follow their status through to posting.",
  },
  why: {
    ar: "تُسجَّل هنا القيود اليدوية بقيد مزدوج متوازن، وتُبنى دفاتر الأستاذ والتقارير من القيود المرحَّلة. بعض العمليات لها شاشاتها الخاصة، مثل سندات النقدية.",
    en: "Manual entries are recorded here as balanced double entries, and the ledgers and reports are built from posted entries. Some transactions have their own screens, such as cash vouchers.",
  },
  when: {
    ar: "عند تسجيل عملية ليس لها شاشة مخصصة، أو عند تصحيح قيد مرحَّل بقيد عكسي أو قيد تسوية.",
    en: "When you record a transaction that has no dedicated screen, or when you correct a posted entry with a reversal or an adjusting entry.",
  },
  how: {
    ar: [
      "أنشئ قيداً جديداً وحدد التاريخ والفرع، واكتب «البيان» إن أردت تمييز العملية.",
      "في «سطور القيد» أضف سطرين على الأقل، وفي كل سطر اختر حساباً وأدخل مبلغاً مديناً أو دائناً (وليس الاثنين).",
      "احفظ المسودة؛ يمكن حفظها غير متوازنة، لكن لا يُقدَّم القيد قبل أن يتساوى مجموع المدين مع مجموع الدائن.",
      "قدّم القيد؛ وإن كانت سياسة الاعتماد تتطلب موافقة يقرر المعتمدون، ثم يرحّله من يملك صلاحية الترحيل.",
    ],
    en: [
      "Create a new entry, set the date and the branch, and write a Description if you want to identify the transaction.",
      "Under Lines, add at least two lines; on each line choose an account and enter a debit or a credit amount (not both).",
      "Save the draft; it can be saved unbalanced, but the entry cannot be submitted until total debits equal total credits.",
      "Submit the entry; where an approval policy applies the approvers decide, and a user with the post permission then posts it.",
    ],
  },
  example: {
    title: { ar: "دفع إيجار نقداً", en: "Paying rent in cash" },
    story: {
      ar: "دفعت الشركة إيجار المكتب نقداً بمبلغ 500.000 دينار أردني (خمسمئة دينار؛ المنازل الثلاث بعد الفاصلة عشرية)، وكان رصيد الصندوق قبل الدفع 2,000.000 دينار أردني.",
      en: "The company pays office rent of 500.000 JOD (five hundred dinars; the three digits after the point are decimals) in cash. The cash balance was 2,000.000 JOD before the payment.",
    },
    currency: "JOD",
    lines: [
      { account: { ar: "مصروف الإيجار", en: "Rent expenses" }, debit: "500.000" },
      { account: { ar: "الصندوق", en: "Cash" }, credit: "500.000" },
    ],
    effect: {
      ar: "الفرق صفر: القيد متوازن. يزيد مصروف الإيجار بمقدار 500.000 وتنقص النقدية بالمقدار نفسه، فتنخفض من 2,000.000 إلى 1,500.000 دينار أردني.",
      en: "The difference is zero, so the entry is balanced. Rent expense increases by 500.000 and cash decreases by the same amount, from 2,000.000 to 1,500.000 JOD.",
    },
  },
  mistakes: {
    ar: [
      "وضع مبلغ في المدين والدائن معاً في السطر نفسه.",
      "ترك القيد غير متوازن؛ لا يمكن تقديمه ولا ترحيله.",
      "محاولة تعديل قيد مرحَّل بدلاً من عكسه أو تسويته.",
    ],
    en: [
      "Entering both a debit and a credit amount on the same line.",
      "Leaving the entry unbalanced; it cannot be submitted or posted.",
      "Trying to edit a posted entry instead of reversing or adjusting it.",
    ],
  },
  tips: {
    ar: [
      "راجع التاريخ والفرع قبل التقديم؛ الترحيل يتم في الفترة المالية المناسبة للتاريخ.",
      "الأزرار التي تظهر لك تتبع صلاحياتك وحالة القيد.",
    ],
    en: [
      "Check the date and the branch before submitting; posting happens in the fiscal period that matches the date.",
      "The buttons you see depend on your permissions and on the status of the entry.",
    ],
  },
  terms: ["double-entry", "debit", "credit", "balanced-entry", "journal-entry", "posting", "reversal", "adjusting-entry"],
  related: [{ pageId: "company.chart-of-accounts" }, { pageId: "accounting.ledger-reports" }, { pageId: "company.fiscal-calendar" }],
  details: {
    ar: [
      "حالات القيد: مسودة، بانتظار الاعتماد، معتمد، مرحَّل، معكوس، ملغى. تُلغى المسودة ولا تُحذف.",
      "لا يُعدَّل القيد المرحَّل ولا سطوره ولا يُحذف، حفاظاً على سلامة السجل وإمكانية تتبعه. للتصحيح تُنشئ قيداً عكسياً يلغي الأثر، أو قيد تسوية، ويبقى الأصل محفوظاً ومرتبطاً بهما.",
      "يُنشأ القيد العكسي مسودة تمر بدورة العمل نفسها قبل ترحيلها.",
      "التاريخ يحدد الفترة المالية: الفترة المقفلة نهائياً لا تقبل الترحيل، والمقفلة مؤقتاً لا يرحّل فيها إلا من يملك صلاحية خاصة، والتاريخ خارج كل الفترات مرفوض. قد تُرفض أيضاً القيود المتعددة العملات إن تغيّر سعر الصرف الساري بعد حفظ المسودة.",
      "الدقة مهمة: لو كان المبلغ المدفوع 0.125 دينار أردني بدل 500.000، لانخفض رصيد الصندوق من 2,000.000 إلى 1,999.875 دينار أردني، ولا يتوازن القيد إلا إذا سُجّل المبلغ 0.125 نفسه في السطرين. تُدخَل المبالغ كأرقام عشرية دقيقة ولا تُقرَّب نيابةً عنك.",
    ],
    en: [
      "Entry statuses: Draft, Pending approval, Approved, Posted, Reversed, Cancelled. A draft is cancelled, never deleted.",
      "A posted entry and its lines cannot be edited or deleted, which keeps the record intact and traceable. To correct it you create a reversing entry that cancels its effect, or an adjusting entry; the original stays on record and linked to them.",
      "A reversing entry is created as a draft and goes through the same workflow before it is posted.",
      "The date decides the fiscal period: a Final closed period never accepts posting, a Soft closed one only for a user with a special permission, and a date outside every period is refused. A multi-currency entry can also be refused if the effective exchange rate changed after the draft was saved.",
      "Exact amounts matter: if the payment were 0.125 JOD instead of 500.000, cash on hand would fall from 2,000.000 to 1,999.875 JOD, and the entry would balance only with the same 0.125 on both lines. Amounts are entered as exact decimals and are never rounded for you.",
    ],
  },
};
