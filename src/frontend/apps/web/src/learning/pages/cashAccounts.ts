import type { PageAssistance } from "../types";

/** Cash and bank accounts (/company/cash-accounts). Facts: the screen's own messages (cash.*), CashAccounts.tsx and docs/PHASE-3.14.md (slice S1); reviewer checklist: docs/LEARNING-CONTENT-GUIDE.md. */
export const cashAccountsAssistance: PageAssistance = {
  pageId: "company.cash-accounts",
  featureId: "cash-accounts",
  availability: "available",
  contentVersion: 1,
  appliesFrom: "1.0.0",
  sources: ["SRS 3.5 and 10.1 (ROADMAP Phase 3.14)", "docs/PHASE-3.14.md (S1)", "D-259", "D-285"],
  what: {
    ar: "الصناديق والحسابات البنكية: سجل صناديق النقد والحسابات البنكية لكل فرع، يُربط كل منها بحساب أصل واحد في دليل الحسابات.",
    en: "Cash and bank accounts: the register of the cashboxes and bank accounts of each branch, each bound to a single asset account of the chart of accounts.",
  },
  why: {
    ar: "تُنشأ السندات والتحويلات النقدية على هذه الحسابات. ولا تُنشأ هنا قيود ولا أرصدة؛ الرصيد يُقرأ من دفتر الأستاذ العام.",
    en: "Cash vouchers and transfers are created on these accounts. No entries or balances are created here; the balance is read from the ledger.",
  },
  when: {
    ar: "عند إعداد الصناديق والبنوك لأول مرة، وعند فتح صندوق أو حساب بنكي جديد، وعند إيقاف حساب لم يعد مستخدماً.",
    en: "When you first set up cashboxes and banks, when you open a new cashbox or bank account, and when you deactivate an account that is no longer used.",
  },
  how: {
    ar: [
      "اضغط «صندوق أو حساب بنكي جديد» واختر النوع: صندوق نقد أو حساب بنكي؛ لا يتغير النوع بعد الحفظ.",
      "أدخل الرمز (حروف لاتينية كبيرة وأرقام و . _ -) واسماً بلغة واحدة على الأقل، واختر الفرع.",
      "اختر «حساب الأستاذ»: حساب أصل فعّال غير رئيسي يقبل العملة الأساسية ولا يخدم صندوقاً أو حساباً بنكياً آخر.",
      "للحساب البنكي افتح تبويب «البيانات البنكية» وأدخل اسم البنك والفرع ورقم الحساب.",
      "العملة هي العملة الأساسية للشركة؛ الحسابات بالعملات الأجنبية تنتظر مرحلة فروق العملة.",
      "من القائمة استخدم «تعديل» أو «تعطيل» أو «تفعيل»؛ ويمكن تصفية القائمة بالنوع والفرع والحالة.",
    ],
    en: [
      "Press \"New cashbox or bank account\" and choose the kind: Cashbox or Bank account; the kind never changes after saving.",
      "Enter the code (capital Latin letters, digits and . _ -) and a name in at least one language, and choose the branch.",
      "Choose the \"Ledger account\": an active, non-group asset account that admits the base currency and serves no other cashbox or bank account.",
      "For a bank account open the \"Bank details\" tab and enter the bank name, branch name and account number.",
      "The currency is the company's base currency; foreign-currency accounts wait for the exchange-difference phase.",
      "From the list use \"Edit\", \"Deactivate\" or \"Activate\"; you can filter the list by kind, branch and status.",
    ],
  },
  example: {
    title: { ar: "صندوق فرع دمشق", en: "A cashbox for the Damascus branch" },
    story: {
      ar: "تنشئ الشركة صندوقاً برمز «CB-DM1» لفرع دمشق وتربطه بحساب «النقدية في الصندوق» من دليل الحسابات. يمكن بعدها اختياره في سندات القبض والصرف وفي التحويلات.",
      en: "The company creates a cashbox with code \"CB-DM1\" for the Damascus branch and binds it to the \"Cash on hand\" account of the chart. It can then be chosen on receipt and payment vouchers and on transfers.",
    },
    effect: {
      ar: "لا يُنشأ بذلك أي قيد ولا رصيد؛ فهذه الشاشة تسجّل الصندوق فقط.",
      en: "No entry or balance is created by this; the screen only registers the cashbox.",
    },
  },
  mistakes: {
    ar: [
      "ربط حساب أستاذ مرتبط أصلاً بصندوق أو حساب بنكي آخر؛ يُرفض.",
      "اختيار حساب ليس أصلاً أو رئيسياً (مجموعة) أو موقوفاً أو لا يقبل العملة الأساسية.",
      "محاولة تغيير الفرع أو حساب الأستاذ بعد استخدام الحساب في سند أو تحويل؛ يُرفض، وتُنشأ بدلاً من ذلك حساباً جديداً.",
      "محاولة إدخال رقم الحساب البنكي بصيغته المقنّعة؛ أدخل الرقم الكامل.",
    ],
    en: [
      "Binding a ledger account that already serves another cashbox or bank account; it is refused.",
      "Choosing an account that is not an asset, is a group, is inactive or does not admit the base currency.",
      "Trying to change the branch or the ledger account after the account was used in a voucher or transfer; it is refused, so create a new account instead.",
      "Typing the bank account number in its masked form; enter the full number.",
    ],
  },
  tips: {
    ar: [
      "الفرع يحدد من يرى الحساب ويستخدمه.",
      "رقم الحساب البنكي يُخزَّن مشفّراً ولا يظهر كاملاً في القوائم أو التقارير أو السجل؛ ولا يُعرض كاملاً إلا لمن يملك الصلاحية، ويُسجَّل كل إظهار له.",
      "لا يُعطَّل الحساب ما دام عليه سند أو تحويل مفتوح.",
    ],
    en: [
      "The branch decides who sees and uses the account.",
      "The bank account number is stored encrypted and never shown in full in lists, reports or the audit trail; only users with the permission see it in full, and each reveal is recorded.",
      "An account cannot be deactivated while a voucher or transfer on it is still open.",
    ],
  },
  terms: ["cashbox", "account", "chart-of-accounts", "base-currency"],
  related: [{ pageId: "accounting.cash-vouchers" }, { pageId: "accounting.cash-transfers" }, { pageId: "company.chart-of-accounts" }],
  details: {
    ar: [
      "تعطيل الحساب يمنع استخدامه في عمليات جديدة، ولا يُشترط أن يكون رصيده صفراً كما تنص رسالة التأكيد. ويمكن تفعيله من جديد.",
      "الرقم الكامل للحساب البنكي لا يُحفظ إلا بإدخاله كاملاً (من 4 إلى 34 حرفاً أو رقماً، وتُتجاهل المسافات والشرطات)؛ وترك الحقل فارغاً يُبقي الرقم الحالي.",
    ],
    en: [
      "Deactivating an account stops its use in new operations, and its balance need not be zero, as the confirmation message says. It can be activated again.",
      "The full bank account number is recorded only when you type it in full (4 to 34 letters or digits; spaces and hyphens are ignored); leaving the field empty keeps the current number.",
    ],
  },
};
