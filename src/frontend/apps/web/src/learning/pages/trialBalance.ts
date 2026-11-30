import type { PageAssistance } from "../types";

/** Ledger reports (/accounting/reports): trial balance tab (and the general ledger tab in brief). Facts: docs/PHASE-3.2B.md (S6) and docs/PHASE-3.3.md (S2); reviewer checklist: docs/LEARNING-CONTENT-GUIDE.md. */
export const trialBalanceAssistance: PageAssistance = {
  pageId: "accounting.ledger-reports",
  featureId: "trial-balance",
  availability: "available",
  contentVersion: 2,
  appliesFrom: "1.0.0",
  sources: ["SRS section 5", "docs/PHASE-3.2B.md (S6)", "docs/PHASE-3.3.md (S2)", "D-285"],
  what: {
    ar: "تقارير الأستاذ العام: ميزان المراجعة وكشف حساب الأستاذ، تُحسب في الخادم من القيود المرحَّلة فقط وبالمبالغ الأساسية.",
    en: "General ledger reports: the trial balance and the general ledger, computed by the server from posted entries only, using base-currency amounts.",
  },
  why: {
    ar: "يعرض ميزان المراجعة لكل حساب الرصيد الافتتاحي وحركة المدين والدائن والرصيد الختامي، ويُظهر هل إجمالي المدين يساوي إجمالي الدائن.",
    en: "The trial balance shows each account's opening balance, debit and credit movement and closing balance, and whether total debits equal total credits.",
  },
  when: {
    ar: "قبل إعداد القوائم المالية أو إقفال فترة، وعند مراجعة الأرصدة أو البحث عن سبب فرق في حساب.",
    en: "Before preparing the financial statements or closing a period, and when you review balances or look for the cause of a difference in an account.",
  },
  how: {
    ar: [
      "افتح تبويب «ميزان المراجعة» واختر الفترة: سنة مالية أو فترة مالية أو نطاق تواريخ.",
      "اختر عند الحاجة الفرع أو مركز التكلفة، والمقارنة بالفترة أو السنة السابقة، ثم شغّل التقرير.",
      "قارن إجمالي المدين بإجمالي الدائن في صف الإجمالي؛ ويظهر تنبيه إن لم يتساويا.",
      "للتحقق من حساب افتح «كشف حساب الأستاذ» وراجع حركاته، أو استخدم «مطابقة الأستاذ مع الميزان».",
      "في تبويب «كشف حساب الأستاذ» اختر «الحساب» (مطلوب) والفترة ثم «عرض»: تظهر حركات الحساب سطراً بسطر مع الرصيد الجاري.",
      "التصدير يظهر لمن يملك صلاحية التصدير، بالصيغ التي يعرضها الخادم.",
    ],
    en: [
      "Open the Trial balance tab and choose the period: a fiscal year, a fiscal period or a date range.",
      "If needed, choose the branch or cost center and a comparison with the previous period or year, then run the report.",
      "Compare total debits with total credits in the total row; a warning appears if they differ.",
      "To investigate an account, open the General ledger tab and review its movements, or use \"Reconcile ledger with trial balance\".",
      "In the General ledger tab choose the \"Account\" (required) and the period, then \"Show\": the account's movements are listed line by line with a running balance.",
      "Export appears only for users who hold the export permission, in the formats the server offers.",
    ],
  },
  example: {
    title: { ar: "الإيجار في ميزان المراجعة", en: "Rent in the trial balance" },
    story: {
      ar: "مثال مبسّط لحركة فترة واحدة: رأس مال 2,000,000 ل.س أُودع نقداً، ثم دُفع إيجار 500,000 ل.س نقداً. يعرض الميزان لكل حساب الرصيد الافتتاحي ومدين الفترة ودائنها والرصيد الختامي.",
      en: "A simplified example of one period's movements: capital of 2,000,000 SYP is contributed in cash, then rent of 500,000 SYP is paid in cash. For each account the report shows the opening balance, the period debit and credit, and the closing balance.",
    },
    currency: "SYP",
    lines: [
      { account: { ar: "النقدية في الصندوق (مدين الفترة)", en: "Cash on hand (period debit)" }, debit: "2000000" },
      { account: { ar: "مصروف الإيجار (مدين الفترة)", en: "Rent expenses (period debit)" }, debit: "500000" },
      { account: { ar: "النقدية في الصندوق (دائن الفترة)", en: "Cash on hand (period credit)" }, credit: "500000" },
      { account: { ar: "رأس المال (دائن الفترة)", en: "Capital (period credit)" }, credit: "2000000" },
    ],
    effect: {
      ar: "إجمالي مدين الفترة 2,500,000 وإجمالي دائنها 2,500,000: الفرق صفر. يظهر لكل حساب رصيد ختامي واحد، ومجموع الأرصدة الختامية صفر.",
      en: "Total period debits are 2,500,000 and total period credits are 2,500,000: the difference is zero. Each account shows a single closing balance, and the closing balances total zero.",
    },
  },
  mistakes: {
    ar: [
      "توقع ظهور قيد لم يُرحَّل بعد: المسودات والقيود بانتظار الاعتماد أو المعتمدة غير المرحَّلة والملغاة لا تظهر.",
      "اعتبار ميزان مقيَّد بفرع أو مركز تكلفة ميزان الشركة كلها.",
      "التحقق من الفترة والتواريخ بعد قراءة الأرقام بدلاً من قبلها.",
      "تعديل رقم في التقرير؛ التقرير للقراءة، والتصحيح يتم بقيد عكسي أو قيد تسوية.",
    ],
    en: [
      "Expecting an entry that is not posted yet: drafts, entries pending approval, approved but unposted entries and cancelled entries do not appear.",
      "Treating a trial balance restricted to a branch or cost center as the whole company's.",
      "Checking the period and dates after reading the figures instead of before.",
      "Trying to change a figure in the report; it is read-only, and corrections are made with a reversing or adjusting entry.",
    ],
  },
  tips: {
    ar: [
      "ما تراه يتبع صلاحياتك: من يملك صلاحية فرع واحد يرى حركة ذلك الفرع داخل التقرير فقط.",
      "المبالغ بالعملة الأساسية للشركة كما حُفظت على بنود القيود.",
      "فحص «المطابقة» يعرض الفروق إن وُجدت ولا يعدّل أي رقم.",
    ],
    en: [
      "What you see follows your permissions: a user with a single-branch grant sees only that branch's activity in the report.",
      "Amounts are in the company's base currency as stored on the entry lines.",
      "The reconciliation check lists differences if any exist and never changes a figure.",
    ],
  },
  terms: ["trial-balance", "general-ledger", "running-balance", "opening-balance", "closing-balance", "base-currency", "posting", "reversal"],
  related: [{ pageId: "accounting.journal" }, { pageId: "company.chart-of-accounts" }, { pageId: "accounting.financial-statements" }, { pageId: "company.fiscal-calendar" }],
  details: {
    ar: [
      "تُحسب الأرقام في طلب واحد من لقطة متسقة للبيانات: القيود المرحَّلة والمعكوسة فقط، ويلغي القيد العكسي أثر أصله دون حذفه. لا يوجد تقدير أو تخزين مؤقت للأرقام.",
      "المجموعات (الحسابات الرئيسية) تعرض مجموع حساباتها الفرعية دون عدّ مزدوج، ويمكن تحديد عمق المستويات وترتيب الصفوف.",
      "قيود إقفال السنة تُحتسب افتراضياً في الميزان، ويمكن استبعادها بخيار «استبعاد قيود إقفال السنة» لإظهار نشاط السنة؛ أما قيود الأرصدة الافتتاحية فلا تُحتسب أبداً لأنها تعيد عرض أرصدة موجودة في السجل أصلاً.",
      "المقارنة بالفترة أو السنة السابقة تستخدم أرقاماً فعلية من المحرك نفسه؛ وإن لم يوجد ما يقابل الفترة تُعرض رسالة بالسبب ولا تُخترع أرقام.",
      "في العرض المقيَّد بفرع أو مركز تكلفة قد لا يتساوى المدين والدائن لأن القيد الواحد قد يمتد إلى جهات أخرى؛ لذلك لا ينطبق فحص التساوي على هذا العرض.",
      "كشف حساب الأستاذ يعرض الرصيد الافتتاحي ثم بنود الحساب المرحَّلة مرتبة بالتاريخ ثم رقم القيد، وفي كل سطر المدين والدائن بعملة السطر (عمود «العملة») وسعر الصرف والمدين والدائن الأساسيان والرصيد الجاري، ثم الرصيد الختامي. إن اخترت حساباً رئيسياً (مجموعة) شمل الكشف حساباته الفرعية. رقم القيد رابط يفتح القيد لمن يملك صلاحية القيود، وتُعرض الصفحات بمئتي سطر، ويمكن اختيار «مجاميع شهرية» وإظهار الأعمدة أو إخفاؤها.",
    ],
    en: [
      "Figures are computed in one request from a consistent snapshot of the data: posted and reversed entries only, and a reversing entry cancels the effect of its original without deleting it. Nothing is estimated or cached.",
      "Groups (parent accounts) show the total of their child accounts without double counting; you can limit the depth of levels and choose the row order.",
      "Year-end closing entries count in the trial balance by default; the \"Exclude year-end closing entries\" option removes them to show the year's activity. Opening-balance entries never count, because they only restate balances the ledger history already holds.",
      "A comparison with the previous period or year uses actual figures from the same engine; when no counterpart exists a message gives the reason and nothing is invented.",
      "In a view restricted to a branch or cost center, debits and credits may differ because one entry can extend to other branches or cost centers; the equality check does not apply to such a view.",
      "The general ledger shows the opening balance, then the account's posted lines ordered by date and then entry number; each line shows the debit and credit in the line's currency (Currency column), the exchange rate, the base debit and credit and the running balance, then the closing balance. If you pick a group (parent) account, the report includes its child accounts. The entry number is a link that opens the entry for users who hold the journal permission, pages hold 200 lines, and you can choose \"Monthly subtotals\" and show or hide columns.",
    ],
  },
};
