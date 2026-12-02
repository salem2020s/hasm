import type { Tour } from "./types";

/**
 * Walkthrough: create and submit a journal entry, and where Post is (W4-S2). The wording is taken from the reviewed W3-S3 page content (`learning/pages/journal.ts`, contentVersion 2)
 * and from the labels and hints of the implemented screen; it adds no accounting rule. The tour only points at controls; it never presses Post or any other button.
 * Steps whose control is not on the screen now (for example Post before the entry is approved) or whose permission the user lacks are skipped by the engine.
 */
export const journalTour: Tour = {
  id: "journal-entry",
  pageId: "accounting.journal",
  featureId: "journal-entries",
  contentVersion: 1,
  appliesFrom: "1.0.0",
  sources: ["SRS section 5", "docs/PHASE-3.2B.md (items 5, 6 and S5)", "docs/PHASE-3.1D.md", "learning/pages/journal.ts (W3-S3, A29 reviewed)", "D-285", "D-324"],
  title: { ar: "قيد يومية: من الإنشاء إلى الترحيل", en: "A journal entry, from creation to posting" },
  steps: [
    {
      target: "journal.new", requiresPermission: "company.journal.create",
      title: { ar: "قيد جديد", en: "New entry" },
      body: { ar: "من هنا تنشئ قيداً جديداً، ثم تحدد تاريخه والفرع.", en: "Create a new entry here, then set its date and branch." },
    },
    {
      target: "journal.date", requiresPermission: "company.journal.create",
      title: { ar: "التاريخ", en: "Date" },
      body: {
        ar: "التاريخ يحدد الفترة المالية؛ الترحيل يتم في الفترة المالية المناسبة للتاريخ. راجع التاريخ والفرع قبل التقديم.",
        en: "The date decides the fiscal period; posting happens in the fiscal period that matches the date. Check the date and the branch before submitting.",
      },
    },
    {
      target: "journal.description", requiresPermission: "company.journal.create",
      title: { ar: "البيان", en: "Description" },
      body: { ar: "بيان القيد حقل اختياري.", en: "The description of the entry is optional." },
    },
    {
      target: "journal.lines", requiresPermission: "company.journal.create",
      title: { ar: "سطور القيد", en: "Lines" },
      body: {
        ar: "أضف سطرين على الأقل، وفي كل سطر اختر حساباً وأدخل مبلغاً مديناً أو دائناً (وليس الاثنين).",
        en: "Add at least two lines; on each line choose an account and enter a debit or a credit amount (not both).",
      },
    },
    {
      target: "journal.add-line", requiresPermission: "company.journal.create",
      title: { ar: "إضافة سطر", en: "Add line" },
      body: { ar: "استخدم هذا الزر لإضافة سطر آخر.", en: "Use this button to add another line." },
    },
    {
      target: "journal.balance",
      title: { ar: "مؤشر التوازن", en: "Balance indicator" },
      body: {
        ar: "يبيّن هذا السطر ما إذا كان القيد متوازناً بالعملة الأساسية. لا يُقدَّم القيد قبل أن يتساوى مجموع المدين مع مجموع الدائن.",
        en: "This line shows whether the entry is balanced in the base currency. The entry cannot be submitted until total debits equal total credits.",
      },
    },
    {
      target: "journal.save-draft", requiresPermission: "company.journal.create",
      title: { ar: "حفظ المسودة", en: "Save draft" },
      body: {
        ar: "احفظ المسودة؛ يمكن حفظها غير متوازنة، لكن لا يُقدَّم القيد قبل أن يتساوى مجموع المدين مع مجموع الدائن.",
        en: "Save the draft; it can be saved unbalanced, but the entry cannot be submitted until total debits equal total credits.",
      },
    },
    {
      target: "journal.submit", requiresPermission: "company.journal.create",
      title: { ar: "تقديم القيد", en: "Submit" },
      body: {
        ar: "قدّم القيد؛ وإن كانت سياسة الاعتماد تتطلب موافقة يقرر المعتمدون.",
        en: "Submit the entry; where an approval policy applies the approvers decide.",
      },
    },
    {
      target: "journal.post", requiresPermission: "company.journal.post",
      title: { ar: "الترحيل", en: "Post" },
      body: {
        ar: "هذا هو زر الترحيل: يرحّل القيد من يملك صلاحية الترحيل. الجولة تشير إليه فقط ولا تضغطه. لا يُعدَّل القيد المرحَّل ولا يُحذف؛ للتصحيح تُنشئ قيداً عكسياً أو قيد تسوية.",
        en: "This is the Post button: a user with the post permission posts the entry. This walkthrough only points at it and never presses it. A posted entry cannot be edited or deleted; to correct it you create a reversing entry or an adjusting entry.",
      },
    },
  ],
};
