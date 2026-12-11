import type { PageAssistance } from "../types";

/** Receipt and payment vouchers (/accounting/cash-vouchers). Facts: the screen's own messages (cashv.*, cashd.*), CashVouchers.tsx and docs/PHASE-3.14.md (slice S2a, no posting; D-214); reviewer checklist: docs/LEARNING-CONTENT-GUIDE.md. */
export const cashVouchersAssistance: PageAssistance = {
  pageId: "accounting.cash-vouchers",
  featureId: "cash-vouchers",
  availability: "available",
  contentVersion: 1,
  appliesFrom: "1.0.0",
  sources: ["SRS 3.5 and 10.1 (ROADMAP Phase 3.14)", "docs/PHASE-3.14.md (S2a)", "D-214", "D-285"],
  what: {
    ar: "تُستخدم سندات القبض والصرف لتوثيق المقبوضات والمدفوعات النقدية والبنكية. تُحفظ كمسودات ثم تُرسل. لا يتوفر اعتمادها أو ترحيلها بعد.",
    en: "Receipt and payment vouchers document cash and bank receipts and payments. Save them as drafts, then submit them. Approval and posting are not yet available.",
  },
  why: {
    ar: "يوثّق السند الأموال الداخلة (قبض) أو الخارجة (صرف) على صندوق أو حساب بنكي. وفي هذه المرحلة لا يُنشأ قيد ولا رقم رسمي ولا أثر على الرصيد.",
    en: "A voucher documents money coming in (receipt) or going out (payment) on a cashbox or bank account. At this stage no entry, official number or balance effect is created.",
  },
  when: {
    ar: "عند استلام مبلغ نقدي أو بنكي أو دفعه وتريد توثيقه بسند.",
    en: "When you receive or pay a cash or bank amount and want to document it with a voucher.",
  },
  how: {
    ar: [
      "اضغط «سند جديد» واختر «النوع»: قبض أو صرف، ثم «الصندوق أو الحساب البنكي»؛ هو يحدد فرع السند وعملته ولا يتغير بعد الحفظ.",
      "أدخل «تاريخ السند»، وعند الحاجة «الطرف (اختياري)» من العملاء أو الموردين، و«المرجع» و«ملاحظة».",
      "في تبويب «الأسطر» أضف سطراً لكل «حساب مقابل» مع «المبلغ» الموجب بالعملة الأساسية؛ إجمالي الأسطر هو مبلغ السند.",
      "اضغط «حفظ» لحفظ السند مسودة، ثم «إرسال» عندما يكتمل.",
      "لإلغاء سند اضغط «إلغاء» واكتب سبب الإلغاء؛ الإلغاء نهائي.",
    ],
    en: [
      "Press \"New voucher\" and choose the \"Kind\": Receipt or Payment, then the \"Cashbox or bank account\"; it decides the voucher's branch and currency and does not change after saving.",
      "Enter the \"Voucher date\" and, if needed, the \"Party (optional)\" from customers or suppliers, the \"Reference\" and a \"Note\".",
      "On the \"Lines\" tab add one line per \"Counter account\" with a positive \"Amount\" in the base currency; the total of the lines is the voucher amount.",
      "Press \"Save\" to keep the voucher as a draft, then \"Submit\" when it is complete.",
      "To cancel a voucher press \"Cancel\" and write the reason; cancellation is final.",
    ],
  },
  example: {
    title: { ar: "دفع إيجار نقداً", en: "Paying rent in cash" },
    story: {
      ar: "تدفع الشركة إيجاراً قدره 500,000 ل.س نقداً. تُنشئ سند صرف على الصندوق، وتضيف سطراً بحساب مقابل «مصروف الإيجار» ومبلغ 500,000، ثم تحفظ وترسل.",
      en: "The company pays rent of 500,000 SYP in cash. It creates a payment voucher on the cashbox, adds a line with the counter account \"Rent expenses\" and the amount 500,000, then saves and submits.",
    },
    effect: {
      ar: "يصبح السند «مرسلاً» ولا يُعدَّل. لا يُنشأ قيد ولا يتغير رصيد الصندوق في هذه المرحلة.",
      en: "The voucher becomes Submitted and cannot be edited. No entry is created and the cashbox balance does not change at this stage.",
    },
  },
  mistakes: {
    ar: [
      "اختيار صندوق أو حساب بنكي كحساب مقابل؛ للنقل بينهما استخدم «تحويل».",
      "اختيار حساب مراقبة للعملاء أو الموردين كحساب مقابل؛ لا يُقبل هنا.",
      "توقع أن يغيّر السند المرسل رصيد الصندوق؛ لا ترحيل بعد.",
      "الإرسال بلا أسطر؛ يلزم سطر واحد على الأقل.",
    ],
    en: [
      "Choosing a cashbox or bank account as the counter account; to move money between them use a transfer.",
      "Choosing a customer or supplier control account as the counter account; it is not accepted here.",
      "Expecting a submitted voucher to change the cashbox balance; there is no posting yet.",
      "Submitting with no lines; at least one line is required.",
    ],
  },
  tips: {
    ar: [
      "السند المرسل لا يُعدَّل، والإلغاء وحده ممكن؛ والسند الملغى لا يُعدَّل أيضاً.",
      "تبويب «السجل» يعرض أحداث السند: الإنشاء والتعديل والإرسال والإلغاء.",
      "إن كان فرع الحساب موقوفاً لا يُحفظ السند ولا يُرسل، لكن يمكن إلغاؤه.",
      "الأزرار تتبع صلاحياتك على فرع الحساب.",
    ],
    en: [
      "A submitted voucher cannot be edited, only cancelled; a cancelled voucher cannot be edited either.",
      "The \"History\" tab shows the voucher's events: created, updated, submitted, cancelled.",
      "If the account's branch is inactive the voucher cannot be saved or submitted, but it can be cancelled.",
      "The buttons depend on your permissions on the account's branch.",
    ],
  },
  terms: ["cashbox", "counter-account", "base-currency"],
  related: [{ pageId: "company.cash-accounts" }, { pageId: "accounting.cash-transfers" }],
  details: {
    ar: [
      "الحالات: مسودة، مرسل، ملغى. الإلغاء يتطلب سبباً ولا يمكن التراجع عنه.",
      "تقول الشاشة صراحة إنه لا قيد ولا رقم رسمي ولا أثر على الرصيد، وإنه لا اعتماد أو ترحيل في هذه المرحلة. فلا تفترض أن إرسال السند يسجّله في دفتر الأستاذ العام.",
    ],
    en: [
      "The statuses are Draft, Submitted and Cancelled. Cancelling needs a reason and cannot be undone.",
      "The screen states plainly that there is no entry, official number or balance effect, and no approval or posting at this stage. Do not assume that submitting a voucher records it in the ledger.",
    ],
  },
};
