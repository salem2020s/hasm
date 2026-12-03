import type { L, PageId } from "./types";

/**
 * Field-level help content (UI slice 7b, D-371; the choice `learningFieldHelp` of slice 6a). DATA ONLY, requested lazily by the panel only while Field-level help is on and a field is focused.
 * Keyed by the stable field id carried by `data-field-help` in the screen. Terminology of slice 1b (البيان, سطور القيد). Follows INTERACTIVE-EDITORIAL-STANDARD section 2: what belongs in the field and
 * the consequence of the choice; optional fields are said to be optional.
 * CONTENT STATUS: UNREVIEWED (no accountant and no native-language editor has signed this text; see `FIELD_HELP_VERSION`).
 */
export interface FieldHelpEntry { title: L<string>; text: L<string> }

export const FIELD_HELP_VERSION = {
  version: 1,
  sources: ["SRS section 5", "docs/PHASE-3.2B.md", "D-285", "D-371", "Codex Revision 3 Final: assistant.js fieldHelp (memo, date, account, debit, credit)"],
  appliesFrom: "1.0.0",
  status: "UNREVIEWED",
  accountingReviewer: "",
  editorialReviewer: "",
  reviewedOn: "",
} as const;

export const FIELD_HELP: Readonly<Record<PageId, Readonly<Record<string, FieldHelpEntry>>>> = {
  "accounting.journal": {
    "journal.date": {
      title: { ar: "التاريخ", en: "Date" },
      text: { ar: "يحدّد تاريخ القيد الفترة المالية التي ينتمي إليها. اختر تاريخ العملية نفسها لا تاريخ إدخالها.", en: "The entry date decides the fiscal period the entry belongs to. Choose the date of the transaction itself, not the day you enter it." },
    },
    "journal.branch": {
      title: { ar: "الفرع", en: "Branch" },
      text: { ar: "اختر الفرع الذي تنتمي إليه العملية. يمكن لسطر القيد أن يستعمل فرعاً آخر عندما تتوفر للشركة عدة فروع.", en: "Choose the branch the transaction belongs to. An entry line can use another branch when the company has several." },
    },
    "journal.description": {
      title: { ar: "البيان", en: "Description" },
      text: { ar: "اكتب وصفاً مختصراً للعملية المالية، بحيث يسهل التعرّف على سبب تسجيل القيد ومراجعته لاحقاً. مثال: «دفع إيجار المكتب عن شهر نوفمبر 2026». حقل البيان اختياري، ويُستحسن تعبئته لتسهيل المراجعة المحاسبية.", en: "Write a short description of the financial transaction, so that the reason for the entry can be identified and reviewed later. For example, “Office rent paid for November 2026.” The description is optional, but filling it in is recommended because it makes the accounting review easier." },
    },
    "journal.line-account": {
      title: { ar: "الحساب", en: "Account" },
      text: { ar: "اختر حساباً يقبل الترحيل؛ فالحساب الرئيسي يجمع أرصدة الحسابات التابعة له ولا تُسجَّل عليه المبالغ. ابحث بالرمز أو بالاسم.", en: "Choose a postable account; a group account summarizes its child accounts and does not take amounts. Search by code or by name." },
    },
    "journal.line-description": {
      title: { ar: "بيان السطر", en: "Line description" },
      text: { ar: "ملاحظة اختيارية على هذا السطر وحده؛ أما «البيان» في أعلى القيد فيشرح القيد كله.", en: "An optional note on this line only; the entry’s Description at the top explains the whole entry." },
    },
    "journal.line-debit": {
      title: { ar: "مدين", en: "Debit" },
      text: { ar: "سجّل في «مدين» مبلغ الحساب المدين. عند دفع الإيجار نقداً، يزيد المبلغ المدين رصيد مصروف الإيجار. لا يُجمع المدين والدائن في السطر نفسه.", en: "Use Debit for the account being debited. When rent is paid in cash, the debit increases rent expense. A line takes a debit or a credit, not both." },
    },
    "journal.line-credit": {
      title: { ar: "دائن", en: "Credit" },
      text: { ar: "عند الدفع نقداً، أدخل المبلغ المدفوع في «دائن» في سطر حساب الصندوق لإثبات انخفاض النقدية، بالمبلغ نفسه المسجَّل مديناً في حساب المصروف.", en: "For a cash payment, enter the amount paid in Credit on the Cash line to record the decrease in cash, equal to the amount debited to the expense account." },
    },
    "journal.save-draft": {
      title: { ar: "حفظ المسودة", en: "Save draft" },
      text: { ar: "يحفظ القيد مسودة يمكنك الرجوع إليها واستكمالها. يمكن حفظ مسودة غير متوازنة، لكن لا يُقدَّم القيد قبل أن يتساوى المدين والدائن. حفظ المسودة ليس تقديماً ولا اعتماداً ولا ترحيلاً.", en: "Keeps the entry as a draft you can return to and complete. An unbalanced draft can be saved, but the entry cannot be submitted until debits equal credits. Saving a draft is not submission, approval or posting." },
    },
  },
};

export const hasFieldHelp = (pageId: PageId | undefined): boolean => !!pageId && Object.hasOwn(FIELD_HELP, pageId);
export const fieldHelpFor = (pageId: PageId | undefined, fieldId: string | null): FieldHelpEntry | undefined => (pageId && fieldId ? FIELD_HELP[pageId]?.[fieldId] : undefined);
