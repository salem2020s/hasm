import type { PageAssistance } from "../types";

/** Statement classification (/accounting/statement-mapping). Facts: the screen's own messages (sm.*), StatementMapping.tsx and docs/PHASE-3.3.md (S3); reviewer checklist: docs/LEARNING-CONTENT-GUIDE.md. */
export const statementMappingAssistance: PageAssistance = {
  pageId: "accounting.statement-mapping",
  featureId: "statement-classification",
  availability: "available",
  contentVersion: 1,
  appliesFrom: "1.0.0",
  sources: ["docs/PHASE-3.3.md (S3)", "D-285"],
  what: {
    ar: "يحدّد تصنيف القوائم المالية القسم الذي يظهر فيه كل حساب. ويُدار التصنيف بشكل مستقل عن دليل الحسابات.",
    en: "Statement classification determines which section of the financial statements each account appears in. Classification is managed separately from the chart of accounts.",
  },
  why: {
    ar: "تُبنى القوائم المالية على هذا التصنيف. وأي حساب قابل للترحيل بلا تصنيف يظهر تحت «غير مصنّف» ويجعل القوائم غير مكتملة إن كانت له أرصدة.",
    en: "The financial statements are built from this classification. A postable account without a classification appears under \"Unclassified\" and makes the statements incomplete if it has balances.",
  },
  when: {
    ar: "بعد إنشاء دليل الحسابات، وعند إضافة حسابات جديدة، وقبل الاعتماد على القوائم المالية.",
    en: "After you create the chart of accounts, when you add new accounts, and before you rely on the financial statements.",
  },
  how: {
    ar: [
      "راجع «ملخص التصنيف»: عدد الحسابات المصنّفة مباشرة والموروثة والقابلة للترحيل غير المصنّفة.",
      "اضغط «تحميل التصنيف المقترح من القوالب» لملء الأقسام المقترحة، ثم راجعها؛ لا يُحفظ شيء بعد.",
      "لكل حساب اختر «القسم» المناسب لنوعه، أو «يرث من الحساب الأب»؛ ويمكنك البحث بالرمز أو الاسم أو عرض غير المصنّف فقط.",
      "أضف «ملاحظة (اختياري)» ثم اضغط «حفظ كإصدار جديد».",
      "لمراجعة إصدار سابق اختر «عرض» في جدول «الإصدارات»؛ يُعرض للاطلاع فقط.",
    ],
    en: [
      "Review the \"Classification summary\": the number of directly classified, inherited and unclassified postable accounts.",
      "Press \"Load the suggestion derived from the starter templates\" to fill in the suggested sections, then review them; nothing is saved yet.",
      "For each account choose the \"Section\" that fits its type, or \"Inherit from the parent\"; you can search by code or name or show unclassified accounts only.",
      "Add a \"Note (optional)\" and press \"Save as a new version\".",
      "To look at an earlier version choose \"View\" in the \"Versions\" table; it is shown for reference only.",
    ],
  },
  example: {
    title: { ar: "تصنيف حساب مصروف", en: "Classifying an expense account" },
    story: {
      ar: "حساب «مصروف الإيجار» من نوع مصروفات. تختار له القسم «مصروفات تشغيلية» ثم تحفظ. يظهر بعدها في هذا القسم من قائمة الأرباح والخسائر.",
      en: "The account \"Rent expenses\" is of type expense. You choose the section \"Operating expenses\" for it and save. It then appears in that section of the profit and loss statement.",
    },
    effect: {
      ar: "إن لم تصنّفه ظهرت أرصدته تحت «غير مصنّف».",
      en: "If you do not classify it, its balances appear under \"Unclassified\".",
    },
  },
  mistakes: {
    ar: [
      "ترك حسابات قابلة للترحيل بلا تصنيف؛ تُحصى وتُعرض في تنبيه أعلى الشاشة.",
      "اختيار قسم لا يناسب نوع الحساب؛ يُرفض الحفظ بالرسالة «هذا القسم لا يناسب نوع الحساب».",
      "حفظ التصنيف المقترح دون مراجعته.",
    ],
    en: [
      "Leaving postable accounts unclassified; they are counted and shown in a warning at the top of the screen.",
      "Choosing a section that does not suit the account type; saving is refused with \"This section does not fit the account type\".",
      "Saving the suggested classification without reviewing it.",
    ],
  },
  tips: {
    ar: [
      "كل حفظ يُنشئ إصداراً جديداً ثابتاً ومُدقَّقاً، ولا يُعدَّل أي إصدار سابق.",
      "حساب رئيسي بلا قسم أمر طبيعي؛ والحساب غير المصنَّف مباشرة يأخذ قسم أقرب حساب أب مصنَّف، ويبقى «غير مصنّف» إن لم يوجد.",
      "إن تغيّر التصنيف من جهة أخرى أثناء عملك يُعاد تحميله فراجع تعديلاتك.",
    ],
    en: [
      "Every save creates a new immutable, audited version, and an earlier version is never changed.",
      "A group account without a section is normal; an account not classified directly takes the section of its nearest classified parent, and stays Unclassified if none has one.",
      "If the classification is changed elsewhere while you work, it is reloaded, so review your edits.",
    ],
  },
  terms: ["statement-classification", "financial-statements", "chart-of-accounts"],
  related: [{ pageId: "accounting.financial-statements" }, { pageId: "company.chart-of-accounts" }],
  details: {
    ar: [
      "الأقسام المتاحة بحسب نوع الحساب: الأصول (متداولة، غير متداولة)، الخصوم (متداولة، غير متداولة)، حقوق الملكية (رأس المال، أرباح محتجزة، حقوق ملكية أخرى)، الإيرادات (إيرادات تشغيلية، مردودات وخصومات مبيعات، إيرادات أخرى)، المصروفات (تكلفة المبيعات، تكاليف مباشرة للخدمات، مصروفات تشغيلية، مصروفات تمويلية وأخرى).",
      "عمود «مصدر التصنيف» يوضح إن كان التصنيف «مباشراً» أو «موروثاً من حساب أب» أو «غير مصنّف». ويُسجَّل مصدر الإصدار: «يدوي» أو «من القالب» (إذا طابق المحفوظ المقترح تماماً).",
      "التصنيف المقترح يشمل الحسابات التي أتت من القوالب الابتدائية فقط؛ أما الحساب الذي أنشأه المستخدم فلا يُفترض له تصنيف، وعليك تصنيفه بنفسك.",
    ],
    en: [
      "The sections available by account type: assets (current, non-current), liabilities (current, non-current), equity (capital, retained earnings, other equity), revenue (operating revenue, revenue reductions, other income), expenses (cost of sales, direct service costs, operating expenses, finance and other expenses).",
      "The \"Classification origin\" column shows whether a classification is Direct, Inherited from a parent or Unclassified. A version's source is recorded as Manual or From template (when what was saved exactly matches the suggestion).",
      "The suggestion covers only accounts that came from the starter templates; an account created by a user is never assumed to be classified, so you classify it yourself.",
    ],
  },
};
