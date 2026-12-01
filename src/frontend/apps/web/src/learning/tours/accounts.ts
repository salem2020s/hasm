import type { Tour } from "./types";

/**
 * Walkthrough: add an account to the chart of accounts (W4-S2). The wording is taken from the reviewed W3-S3 page content (`learning/pages/chartOfAccounts.ts`, contentVersion 2) and from the
 * labels and hints of the implemented form; it adds no accounting rule and no numbering. The tour only points at controls; it never saves or changes a field.
 */
export const accountsTour: Tour = {
  id: "add-account",
  pageId: "company.chart-of-accounts",
  featureId: "chart-of-accounts",
  contentVersion: 1,
  appliesFrom: "1.0.0",
  sources: ["SRS section 5", "docs/PHASE-3.2A.md", "docs/PHASE-3.2B.md", "learning/pages/chartOfAccounts.ts (W3-S3, A29 reviewed)", "D-285", "D-324"],
  title: { ar: "إضافة حساب إلى دليل الحسابات", en: "Adding an account to the chart of accounts" },
  steps: [
    {
      target: "account.new", requiresPermission: "company.accounts.create",
      title: { ar: "حساب جديد", en: "New account" },
      body: {
        ar: "من هنا تبدأ حساباً جديداً. لإضافة حساب تحت حساب رئيسي استخدم زر «إضافة فرعي» في صف الحساب الرئيسي.",
        en: "Start a new account here. To add an account under a parent, use the \"Add child\" button on the parent's row.",
      },
    },
    {
      target: "account.code", requiresPermission: "company.accounts.create",
      title: { ar: "الرمز", en: "Code" },
      body: {
        ar: "خيار «تعيين الرمز تلقائياً» يُولِّد الرمز من الحساب الرئيسي عند الحفظ، ويمكنك دائماً إدخال الرمز يدوياً (لا يتكرر).",
        en: "The \"Assign the code automatically\" option generates the code from the parent when you save, and you can always type the code manually (codes cannot repeat).",
      },
    },
    {
      target: "account.name-ar", requiresPermission: "company.accounts.create",
      title: { ar: "الاسم بالعربية", en: "Name (Arabic)" },
      body: { ar: "أدخل اسم الحساب بالعربية.", en: "Enter the account name in Arabic." },
    },
    {
      target: "account.name-en", requiresPermission: "company.accounts.create",
      title: { ar: "الاسم بالإنجليزية", en: "Name (English)" },
      body: { ar: "أدخل اسم الحساب بالإنجليزية.", en: "Enter the account name in English." },
    },
    {
      target: "account.parent", requiresPermission: "company.accounts.create",
      title: { ar: "الحساب الرئيسي", en: "Parent account" },
      body: {
        ar: "يجب أن يكون الأب حساباً رئيسياً (مجموعة) نشطاً من النوع نفسه. اترك الحقل فارغاً لحساب على المستوى الأعلى.",
        en: "The parent must be an active group account of the same type. Leave it empty for a top-level account.",
      },
    },
    {
      target: "account.type", requiresPermission: "company.accounts.create",
      title: { ar: "النوع", en: "Type" },
      body: {
        ar: "يرث الحساب النوع من الحساب الرئيسي ولا يتغير بعد الإنشاء. تختاره بنفسك للحساب على المستوى الأعلى فقط.",
        en: "The account inherits its type from the parent, and it cannot change after creation. You choose it yourself only for a top-level account.",
      },
    },
    {
      target: "account.nature", requiresPermission: "company.accounts.create",
      title: { ar: "طبيعة الرصيد", en: "Normal balance" },
      body: {
        ar: "الجانب الطبيعي لرصيد الحساب: مدين أو دائن. يمكن عكسه للحسابات المقابلة (المعاكسة) مثل مجمع الإهلاك.",
        en: "The natural debit or credit side of the account. It can be reversed for contra accounts such as accumulated depreciation.",
      },
    },
    {
      target: "account.group", requiresPermission: "company.accounts.create",
      title: { ar: "حساب رئيسي أم فرعي", en: "Group or postable" },
      body: {
        ar: "الحساب الرئيسي (المجموعة) يضم حسابات فرعية ولا يُرحَّل إليه. استخدم الحسابات الفرعية (القابلة للترحيل) النشطة لتسجيل القيود.",
        en: "A group account holds child accounts and cannot be posted to. Use active postable accounts to record entries.",
      },
    },
    {
      target: "account.currency-policy", requiresPermission: "company.accounts.create",
      title: { ar: "سياسة العملة", en: "Currency policy" },
      body: {
        ar: "اختر سياسة العملة للحساب من الخيارات التي يعرضها النموذج: العملة الأساسية فقط، أو أي عملة مفعّلة، أو عملة محددة.",
        en: "Choose the currency policy of the account from the options the form shows: base currency only, any enabled currency or one specific currency.",
      },
    },
    {
      target: "account.save", requiresPermission: "company.accounts.create",
      title: { ar: "حفظ الحساب", en: "Save account" },
      body: { ar: "يُنشأ الحساب عند الحفظ. الجولة تشير إلى الزر فقط ولا تضغطه.", en: "The account is created when you save. This walkthrough only points at the button and never presses it." },
    },
  ],
};
