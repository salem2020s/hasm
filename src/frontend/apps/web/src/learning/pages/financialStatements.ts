import type { PageAssistance } from "../types";

/** Financial statements (/accounting/statements). Facts: docs/PHASE-3.3.md (S3) and the screen's own messages; reviewer checklist: docs/LEARNING-CONTENT-GUIDE.md. */
export const financialStatementsAssistance: PageAssistance = {
  pageId: "accounting.financial-statements",
  featureId: "financial-statements",
  availability: "available",
  contentVersion: 1,
  appliesFrom: "1.0.0",
  sources: ["SRS section 5", "docs/PHASE-3.3.md (S3)", "D-285"],
  what: {
    ar: "تعرض القوائم المالية الأرباح والخسائر والميزانية العمومية وحساب المتاجرة وتكلفة المبيعات بناءً على القيود المرحّلة وتصنيف حسابات الشركة.",
    en: "The financial statements show profit and loss, the balance sheet, and the trading account and cost of sales using posted entries and the company’s account classifications.",
  },
  why: {
    ar: "تلخّص نتيجة النشاط في فترة والمركز المالي في تاريخ محدد، وتُظهر فحوص مطابقة مع ميزان المراجعة.",
    en: "They summarize the result of activity over a period and the financial position at a date, and show reconciliation checks against the trial balance.",
  },
  when: {
    ar: "عند مراجعة نتيجة فترة أو سنة مالية، وبعد التأكد من ميزان المراجعة وتصنيف الحسابات.",
    en: "When you review the result of a period or fiscal year, after checking the trial balance and the account classification.",
  },
  how: {
    ar: [
      "اختر التبويب: الأرباح والخسائر، أو الميزانية العمومية، أو حساب المتاجرة.",
      "حدد الفترة (سنة مالية أو فترة مالية أو نطاق تواريخ) وعند الحاجة الفرع أو مركز التكلفة والمقارنة.",
      "راجع شريط التنبيه: إن ظهر أن القائمة غير مكتملة فهناك حسابات بأرصدة غير مصنّفة.",
      "راجع «فحوص المطابقة» أسفل القائمة.",
      "التصنيف يُدار من شاشة «تصنيف القوائم المالية» لمن يملك صلاحيتها.",
    ],
    en: [
      "Choose the tab: Profit and loss, Balance sheet or Trading account.",
      "Set the period (a fiscal year, a fiscal period or a date range) and, if needed, the branch or cost center and a comparison.",
      "Read the warning banner: if it says the statement is incomplete, some accounts with balances are unclassified.",
      "Review the \"Reconciliation checks\" below the statement.",
      "Classification is managed on the \"Statement classification\" screen by users who hold its permission.",
    ],
  },
  example: {
    title: { ar: "من الإيجار إلى صافي النتيجة", en: "From rent to the net result" },
    story: {
      ar: "مثال حسابي مبسّط: إيرادات تشغيلية 3,000,000 ل.س ومصروف إيجار 500,000 ل.س مصنَّف ضمن المصروفات التشغيلية. صافي الربح في قائمة الأرباح والخسائر = 3,000,000 - 500,000 = 2,500,000 ل.س.",
      en: "A simplified calculation: operating revenue of 3,000,000 SYP and rent expenses of 500,000 SYP classified under operating expenses. The profit in the profit and loss = 3,000,000 - 500,000 = 2,500,000 SYP.",
    },
    effect: {
      ar: "لو لم يكن حساب الإيجار مصنَّفاً لظهر في كتلة «غير مصنّفة» وعُلّمت القائمة غير مكتملة، دون حذفه من الأرقام.",
      en: "If the rent account were unclassified it would appear in the \"Unclassified\" block and the statement would be marked incomplete; it is never dropped from the figures.",
    },
  },
  mistakes: {
    ar: [
      "اعتماد قائمة مُعلَّمة «غير مكتملة» كأنها نهائية قبل تصنيف الحسابات.",
      "الخلط بين دليل الحسابات وتصنيف القوائم: التصنيف منفصل عنه ويُحفظ كإصدارات.",
      "قراءة حساب المتاجرة كأنه ينطبق على كل شركة؛ ينطبق فقط عند وجود حسابات مصنّفة كتكلفة مبيعات.",
      "قراءة قائمة مقيَّدة بفرع أو مركز تكلفة كأنها قائمة الشركة كلها.",
    ],
    en: [
      "Treating a statement marked incomplete as final before classifying the accounts.",
      "Confusing the chart of accounts with the statement classification: the classification is separate and saved as versions.",
      "Reading the trading account as if it applied to every company; it applies only when accounts are classified as cost of sales.",
      "Reading a statement restricted to a branch or cost center as the whole company's.",
    ],
  },
  tips: {
    ar: [
      "الأرقام مصدرها الخادم؛ الشاشة لا تحسب ولا تُرشِّح أي رقم.",
      "كل قائمة تذكر إصدار التصنيف المستخدم، فلا يغيّر تصنيف لاحق قائمة سابقة.",
      "التصدير يتطلب صلاحية تصدير مستقلة عن صلاحية العرض.",
    ],
    en: [
      "Figures come from the server; the screen does not compute or filter any figure.",
      "Every statement names the classification version it used, so a later classification change does not reinterpret an earlier statement.",
      "Export needs an export permission separate from the view permission.",
    ],
  },
  terms: ["financial-statements", "profit-and-loss", "balance-sheet", "accounting-equation", "statement-classification", "trial-balance"],
  related: [{ pageId: "accounting.ledger-reports" }, { pageId: "company.chart-of-accounts" }, { pageId: "company.fiscal-calendar" }],
  details: {
    ar: [
      "قائمة الأرباح والخسائر تعرض الإيرادات التشغيلية ومردودات وخصومات المبيعات وتكلفة المبيعات والتكاليف المباشرة للخدمات والمصروفات التشغيلية والإيرادات الأخرى ومصروفات تمويلية وأخرى، وتنتهي بصافي الربح أو الخسارة؛ ويظهر مجمل الربح فقط عندما توجد أرصدة مصنّفة ضمن تكلفة المبيعات أو التكاليف المباشرة للخدمات.",
      "الميزانية العمومية تعرض الأصول والخصوم المتداولة وغير المتداولة وحقوق الملكية كما في تاريخ محدد. بند «ربح أو خسارة لم تُقفل بعد» يُشتق من حسابات الإيرادات والمصروفات التي لم تُقفل بعد إلى حقوق الملكية، وليس قيداً مرحَّلاً.",
      "فحوص المطابقة: اكتمال التصنيف، وتطابق النتيجة والمبيعات والميزانية مع ميزان المراجعة، والمعادلة المحاسبية (الأصول = الخصوم + حقوق الملكية). لا تنطبق بعض الفحوص على العرض المقيَّد بفرع أو مركز تكلفة.",
    ],
    en: [
      "The profit and loss shows operating revenue, revenue reductions (returns and discounts), cost of sales, direct service costs, operating expenses, other income and finance and other expenses, and ends in the profit or loss; gross profit appears only when cost of sales or direct service costs hold classified balances.",
      "The balance sheet shows current and non-current assets and liabilities and equity as of a date. The \"Profit or loss not yet closed to equity\" line is derived from revenue and expense accounts not yet closed to equity; it is not a posted entry.",
      "The reconciliation checks are: classification complete, result, sales and balance sheet agreeing with the trial balance, and the accounting equation (assets = liabilities + equity). Some checks do not apply to a view restricted to a branch or cost center.",
    ],
  },
};
