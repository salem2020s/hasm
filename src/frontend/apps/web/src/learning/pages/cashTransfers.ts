import type { PageAssistance } from "../types";

/** Transfers between cashboxes and accounts (/accounting/cash-transfers). Facts: the screen's own messages (cashx.*, cashd.*), CashTransfers.tsx and docs/PHASE-3.14.md (slice S3a, no posting; D-214); reviewer checklist: docs/LEARNING-CONTENT-GUIDE.md. */
export const cashTransfersAssistance: PageAssistance = {
  pageId: "accounting.cash-transfers",
  featureId: "cash-transfers",
  availability: "available",
  contentVersion: 1,
  appliesFrom: "1.0.0",
  sources: ["SRS 3.5 and 10.1 (ROADMAP Phase 3.14)", "docs/PHASE-3.14.md (S3a)", "D-214", "D-285"],
  what: {
    ar: "التحويل بين الصناديق والحسابات: نقل مبلغ بين صندوقين أو حسابين بنكيين في الفرع نفسه وبالعملة الأساسية، كمسودة ثم إرساله.",
    en: "Transfers between cashboxes and accounts: move an amount between two cashboxes or bank accounts of the same branch in the base currency, as a draft, then submit it.",
  },
  why: {
    ar: "يوثّق التحويل انتقال الأموال داخل الفرع، مثل إيداع نقد من الصندوق في الحساب البنكي. لا يوجد اعتماد أو ترحيل بعد: لا قيد ولا رقم رسمي ولا أثر على الرصيد.",
    en: "A transfer documents money moving within a branch, such as depositing cash from the cashbox into the bank account. There is no approval or posting yet: no entry, official number or balance effect.",
  },
  when: {
    ar: "عند نقل نقد بين صندوق وحساب بنكي أو بين صندوقين أو حسابين في الفرع نفسه.",
    en: "When you move money between a cashbox and a bank account, or between two cashboxes or two accounts of the same branch.",
  },
  how: {
    ar: [
      "اضغط «تحويل جديد» واختر «من حساب» ثم «إلى حساب»؛ يجب أن يختلف الحسابان وأن يكونا في الفرع نفسه، ولا يتغير أي منهما بعد الحفظ.",
      "أدخل «تاريخ التحويل» و«المبلغ»: موجب بالعملة الأساسية وبعدد الخانات العشرية المسموح لها.",
      "أضف «المرجع» و«ملاحظة» عند الحاجة.",
      "اضغط «حفظ» لحفظه مسودة، ثم «إرسال».",
      "لإلغائه اضغط «إلغاء» واكتب السبب؛ الإلغاء نهائي.",
    ],
    en: [
      "Press \"New transfer\" and choose \"From account\" and \"To account\"; the two must differ and be in the same branch, and neither changes after saving.",
      "Enter the \"Transfer date\" and the \"Amount\": positive, in the base currency, with no more decimals than it allows.",
      "Add a \"Reference\" and a \"Note\" if needed.",
      "Press \"Save\" to keep it as a draft, then \"Submit\".",
      "To cancel it press \"Cancel\" and write the reason; cancellation is final.",
    ],
  },
  example: {
    title: { ar: "إيداع في البنك", en: "A deposit at the bank" },
    story: {
      ar: "ينقل فرع دمشق 1,000,000 ل.س من الصندوق إلى حسابه البنكي. يُنشأ تحويل «من» الصندوق «إلى» الحساب البنكي بمبلغ 1,000,000 ثم يُحفظ ويُرسل.",
      en: "The Damascus branch moves 1,000,000 SYP from the cashbox to its bank account. A transfer is created from the cashbox to the bank account for 1,000,000, then saved and submitted.",
    },
    effect: {
      ar: "يصبح التحويل «مرسلاً» ولا يُعدَّل. لا يُنشأ قيد ولا يتغير رصيد أي من الحسابين في هذه المرحلة.",
      en: "The transfer becomes Submitted and cannot be edited. No entry is created and neither account balance changes at this stage.",
    },
  },
  mistakes: {
    ar: [
      "اختيار الحساب نفسه مصدراً وهدفاً؛ يُرفض.",
      "التحويل بين حسابين في فرعين مختلفين؛ يجب أن يكونا في الفرع نفسه.",
      "توقع أن يُنقل الرصيد فعلاً عند الإرسال؛ لا ترحيل بعد.",
    ],
    en: [
      "Choosing the same account as source and target; it is refused.",
      "Transferring between accounts of different branches; both must be in the same branch.",
      "Expecting the balance to move on submission; there is no posting yet.",
    ],
  },
  tips: {
    ar: [
      "التحويل المرسل لا يُعدَّل، والإلغاء وحده ممكن؛ والملغى لا يُعدَّل أيضاً.",
      "تبويب «السجل» يعرض أحداث التحويل.",
      "الأزرار تتبع صلاحياتك على فرع الحساب.",
    ],
    en: [
      "A submitted transfer cannot be edited, only cancelled; a cancelled one cannot be edited either.",
      "The \"History\" tab shows the transfer's events.",
      "The buttons depend on your permissions on the account's branch.",
    ],
  },
  terms: ["cashbox", "base-currency"],
  related: [{ pageId: "company.cash-accounts" }, { pageId: "accounting.cash-vouchers" }],
  details: {
    ar: [
      "الحالات: مسودة، مرسل، ملغى. الإلغاء يتطلب سبباً ولا يمكن التراجع عنه.",
      "تقول الشاشة صراحة إنه لا اعتماد أو ترحيل في هذه المرحلة. فلا تفترض أن الإرسال يسجّل التحويل في دفتر الأستاذ العام أو يغيّر أرصدة الحسابين.",
    ],
    en: [
      "The statuses are Draft, Submitted and Cancelled. Cancelling needs a reason and cannot be undone.",
      "The screen states plainly that there is no approval or posting at this stage. Do not assume that submitting records the transfer in the ledger or changes the two accounts' balances.",
    ],
  },
};
