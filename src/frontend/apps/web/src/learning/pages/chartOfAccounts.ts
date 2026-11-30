import type { PageAssistance } from "../types";

/** Chart of accounts (/company/accounts). Facts are limited to the implemented behaviour (docs/PHASE-3.2A.md, docs/PHASE-3.2B.md). */
export const chartOfAccountsAssistance: PageAssistance = {
  pageId: "company.chart-of-accounts",
  featureId: "chart-of-accounts",
  availability: "available",
  contentVersion: 2,
  appliesFrom: "1.0.0",
  sources: ["SRS section 5", "docs/PHASE-3.2A.md", "docs/PHASE-3.2B.md", "docs/PHASE-3.2B.md (S5)", "D-285"],
  what: {
    ar: "دليل الحسابات: شجرة حسابات الشركة، لكل حساب رمز واسم وموقع في التسلسل الهرمي.",
    en: "The chart of accounts: the company's tree of accounts, where each account has a code, a name and a place in the hierarchy.",
  },
  why: {
    ar: "القيود لا تُسجَّل إلا على حسابات هذا الدليل، وتبنى عليه الأرصدة والتقارير المالية.",
    en: "Journal entries can only be recorded on accounts of this chart, and balances and financial reports are built on it.",
  },
  when: {
    ar: "عند إعداد الشركة، أو عندما تحتاج حساباً جديداً لتسجيل نوع من العمليات.",
    en: "When you set up the company, or when you need a new account to record a kind of transaction.",
  },
  how: {
    ar: [
      "افتح الشجرة وابحث عن الحساب الأب المناسب.",
      "أضف حساباً تحته وأدخل الاسم.",
      "الرمز: خيار «تعيين الرمز تلقائياً» في نموذج الإنشاء يُولِّده من الحساب الرئيسي عند الحفظ (وقيمته الافتراضية من إعدادات الدليل)، ويمكنك دائماً إدخال الرمز يدوياً (لا يتكرر).",
      "استخدم حساب «رئيسي (مجموعة)» لتنظيم الفروع، والحسابات «الفرعية (القابلة للترحيل)» النشطة لتسجيل القيود.",
    ],
    en: [
      "Open the tree and find the right parent account.",
      "Add an account under it and enter the name.",
      "Code: the \"Assign the code automatically\" option on the create form generates it from the parent when you save (its default comes from the chart settings), and you can always type the code manually (codes cannot repeat).",
      "Use Group accounts to organize branches of the tree and active Postable accounts to record entries.",
    ],
  },
  example: {
    title: { ar: "مثال توضيحي للترقيم", en: "Illustrative numbering" },
    story: {
      ar: "5 المصروفات، 52 المصروفات التشغيلية، 5217 مصروفات الإنترنت. هذا مثال توضيحي فقط ولا يفرض أي ترقيم إلزامي؛ اختر الترقيم الذي يناسب شركتك.",
      en: "5 Expenses, 52 Operating expenses, 5217 Internet expenses. This is an illustration only and imposes no mandatory numbering; choose the numbering that suits your company.",
    },
  },
  mistakes: {
    ar: [
      "محاولة تسجيل قيد على حساب مجموعة.",
      "تكرار رمز حساب موجود.",
      "افتراض أن الأمثلة التوضيحية للترقيم إلزامية.",
    ],
    en: [
      "Trying to record an entry on a group account.",
      "Repeating the code of an existing account.",
      "Assuming the illustrative numbering examples are mandatory.",
    ],
  },
  tips: {
    ar: [
      "صمّم التسلسل الهرمي قبل إدخال الحسابات بكثرة.",
      "يظهر لك من الأزرار ما تسمح به صلاحياتك فقط.",
    ],
    en: [
      "Plan the hierarchy before entering many accounts.",
      "You only see the buttons your permissions allow.",
    ],
  },
  terms: ["chart-of-accounts", "account", "group-account", "postable-account"],
  related: [{ pageId: "accounting.journal" }, { pageId: "accounting.ledger-reports" }, { pageId: "accounting.financial-statements" }],
  details: {
    ar: [
      "الحساب «الفرعي (القابل للترحيل)» هو حساب نشط وليس مجموعة. حسابات «رئيسي (مجموعة)» تنظّم الشجرة وتجمع الحسابات الفرعية.",
      "لكل حساب نوع (أصول أو خصوم أو حقوق ملكية أو إيرادات أو مصروفات) يرثه الحساب الفرعي من حسابه الرئيسي، ولا يتغير بعد الإنشاء، وطبيعة رصيد مدينة أو دائنة يمكن عكسها للحسابات المقابلة (المعاكسة) مثل مجمع الإهلاك.",
      "رمز الحساب غير ثابت: تغييره عملية مستقلة بصلاحية خاصة وتُدوَّن في السجل. بعد وجود قيود مرحَّلة على الحساب لا تتغير طبيعته ولا كونه مجموعة ولا سياسة عملته. يمكن إيقاف الحساب بدل حذفه، فتبقى حركاته محفوظة.",
    ],
    en: [
      "A Postable account is an active account that is not a group. Group accounts organize the tree and gather their child accounts.",
      "Every account has a type (asset, liability, equity, revenue or expense) that a child account inherits from its parent and that cannot change after creation, and a debit or credit nature that can be reversed for contra accounts such as accumulated depreciation.",
      "An account code is not fixed: changing it is a separate operation behind its own permission and is recorded in the history. Once posted entries exist on an account, its nature, its group flag and its currency policy no longer change. An account is deactivated rather than deleted, so its history stays.",
    ],
  },
};
