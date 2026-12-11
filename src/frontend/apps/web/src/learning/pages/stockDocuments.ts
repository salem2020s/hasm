import type { PageAssistance } from "../types";

/** Stock documents (/inventory/stock-documents). Facts: the screen's own messages (stock.*), StockDocuments.tsx and the stock phase documents (docs/PHASE-3.5.md, 3.6/3.7 posting); reviewer checklist: docs/LEARNING-CONTENT-GUIDE.md. */
export const stockDocumentsAssistance: PageAssistance = {
  pageId: "inventory.stock-documents",
  featureId: "stock-documents",
  availability: "available",
  contentVersion: 1,
  appliesFrom: "1.0.0",
  sources: ["docs/PHASE-3.5.md", "docs/PHASE-3.7A.md", "docs/PHASE-3.7B.md", "docs/PHASE-3.7C.md", "D-285"],
  what: {
    ar: "تُوثّق مستندات حركة المخزون الاستلام والإخراج والتحويل بين المستودعات، وتتابع حالة المستند من المسودة إلى الاعتماد ثم الترحيل.",
    en: "Stock movement documents record receipts, issues and warehouse transfers and track each document from draft through approval to posting.",
  },
  why: {
    ar: "الاعتماد لا يغيّر المخزون. تتحرك الكميات وتُقيَّم عند ترحيل المستند المعتمد، ويُنشأ عندها قيد محاسبي مسودة يمرّ بمسار الاعتماد والترحيل المعتاد.",
    en: "Approving a document does not change stock. Quantities move and are valued when the approved document is posted, and a draft journal entry is then created that follows the ordinary approval and posting workflow.",
  },
  when: {
    ar: "عند استلام بضاعة في مستودع، أو إخراجها منه، أو نقلها بين مستودعين.",
    en: "When goods are received into a warehouse, issued from it, or moved between two warehouses.",
  },
  how: {
    ar: [
      "اختر «سند استلام جديد» أو «سند إخراج جديد» أو «تحويل جديد»، وحدد المستودع (أو «من مستودع» و«إلى مستودع» للتحويل).",
      "أدخل «تاريخ المستند»، ثم أضف السطور: المادة والوحدة والكمية؛ تُحوَّل الكمية إلى الوحدة الأساسية بدقة تامة.",
      "احفظ المستند مسودة، ثم «إرسال للاعتماد»؛ ويمكن «سحب إلى مسودة» لتعديله.",
      "يعتمد المستند أو يرفضه شخص آخر غير من أرسله، وللرفض ملاحظة مطلوبة.",
      "في المستند المعتمد افتح تبويب «الترحيل» واضغط «ترحيل المستند» (لمن يملك الصلاحية). في الاستلام تُدخل «المبلغ» لكل سطر قبل الترحيل.",
      "لإلغاء مستند مسودة أو بانتظار الاعتماد أو معتمد غير مُرحَّل اضغط «إلغاء المستند» واكتب السبب؛ وللمُرحَّل استخدم «عكس الترحيل».",
    ],
    en: [
      "Choose \"New stock receipt\", \"New stock issue\" or \"New transfer\" and set the warehouse (or \"From warehouse\" and \"To warehouse\" for a transfer).",
      "Enter the \"Document date\", then add the lines: item, unit and quantity; the quantity is converted into the base unit exactly.",
      "Save the document as a draft, then \"Submit for approval\"; you can \"Withdraw to draft\" to edit it.",
      "Someone other than the person who submitted it approves or rejects the document; a rejection requires a note.",
      "On an approved document open the \"Posting\" tab and press \"Post document\" (for users who hold the permission). For a receipt you enter the \"Amount\" of each line before posting.",
      "To cancel a draft, awaiting-approval or approved document that is not posted, press \"Cancel document\" and write the reason; for a posted one use \"Reverse posting\".",
    ],
  },
  example: {
    title: { ar: "استلام بضاعة", en: "Receiving goods" },
    story: {
      ar: "يُنشأ سند استلام لـ 100 قطعة من مادة «قلم» في «المستودع الرئيسي»، ويُحفظ ويُرسل ويعتمده مستخدم آخر. عند الترحيل تُدخل تكلفة السطر، فتتحرك الكمية ويُنشأ قيد مسودة.",
      en: "A receipt for 100 pieces of the item \"Pen\" is created in the \"Main warehouse\", saved, submitted and approved by another user. At posting the line's cost is entered, the quantity moves and a draft journal entry is created.",
    },
    effect: {
      ar: "قبل الترحيل لا تتغير الكمية ولا القيمة ولا القيود، حتى لو كان المستند معتمداً.",
      en: "Before posting, no quantity, value or entry changes, even if the document is approved.",
    },
  },
  mistakes: {
    ar: [
      "توقع أن يغيّر الاعتماد المخزون؛ الكميات تتحرك عند الترحيل فقط.",
      "محاولة اعتماد مستند أرسلتَه بنفسك؛ يلزم شخص آخر.",
      "اختيار تاريخ لا يقع في فترة مالية مفتوحة؛ يجب أن يقع فيها عند الاعتماد.",
      "إدخال خدمة أو مادة متتبَّعة بدفعات أو أرقام تسلسلية أو صلاحية؛ غير مدعومة في هذه المرحلة.",
      "إلغاء مستند مُرحَّل؛ لا يُلغى، بل يُعكس ترحيله.",
    ],
    en: [
      "Expecting approval to change stock; quantities move only at posting.",
      "Trying to approve a document you submitted yourself; someone else is needed.",
      "Choosing a date that is not in an open fiscal period; it must fall in one when approved.",
      "Entering a service or an item tracked by lot, serial number or expiry; they are not supported at this stage.",
      "Cancelling a posted document; it cannot be cancelled, its posting is reversed instead.",
    ],
  },
  tips: {
    ar: [
      "التحويل بين مستودعات فروع مختلفة غير مدعوم بعد.",
      "في الإخراج والتحويل تُحسب تكلفة السطور تلقائياً من المخزون عند الترحيل؛ ولا تُدخل مبالغ.",
      "قد يُرفض الإخراج إذا لم تكفِ الكمية المتاحة.",
      "تبويب «السجل» يعرض الأحداث: الإنشاء والتعديل والإرسال والسحب والاعتماد والرفض والإلغاء.",
      "الأزرار تتبع صلاحياتك على المستودع.",
    ],
    en: [
      "Transfers between warehouses of different branches are not supported yet.",
      "For an issue and a transfer the cost of the lines is computed from the stock at posting; you enter no amounts.",
      "An issue can be refused when the available quantity is not enough.",
      "The \"History\" tab shows the events: created, updated, submitted, withdrawn, approved, rejected, cancelled.",
      "The buttons depend on your permissions on the warehouse.",
    ],
  },
  terms: ["stock-document", "item", "unit-of-measure", "posting", "reversal"],
  related: [{ pageId: "inventory.items" }, { pageId: "accounting.journal" }, { pageId: "company.fiscal-calendar" }],
  details: {
    ar: [
      "الحالات: مسودة، بانتظار الاعتماد، معتمد، مرفوض، ملغى. المستند المرسل لا يُعدَّل إلا بسحبه إلى مسودة.",
      "عند إلغاء مستند معتمد يبقى رقمه مسجلاً ولا يُعاد استخدامه. ويُصدَر رقم المستند عند اعتماده، أما المسودة فبلا رقم.",
      "في الاستلام المبلغ هو تكلفة السطر بالعملة الأساسية، ويجوز صفر للبضاعة المجانية، ولا يمكن تغييره بعد الترحيل.",
      "تعرض الشاشة بعد الترحيل «الحالة المحاسبية» للمستند: بانتظار القيد، أو لا قيد مطلوب، أو القيد مرحَّل، أو تعذّر القيد (وهذا يمنع إقفال الفترة)، أو عُكس المستند. والقيد الذي يُنشأ مسودة يمرّ بالاعتماد والترحيل في شاشة القيود.",
      "عكس الترحيل يتطلب تاريخاً وسبباً: تُعاد الكميات بقيود تعويضية، ويُلغى القيد غير المرحَّل أو يُنشأ قيد عكسي مسودة للقيد المرحَّل. وقد لا يكون العكس ممكناً إذا استُهلكت البضاعة المستلمة أو وُجدت حركات لاحقة.",
      "ترحيل استلام أو إخراج له قيمة يحتاج ضبط حسابات المخزون والحساب المقابل لذلك النوع في «حسابات المخزون»؛ وإلا يُرفض. أما التحويل والمستند الصفري القيمة فلا يحتاجان إلى ضبط.",
    ],
    en: [
      "The statuses are Draft, Awaiting approval, Approved, Rejected and Cancelled. A submitted document can be edited only by withdrawing it to draft.",
      "When an approved document is cancelled its number stays recorded and is never reused. The number is issued on approval; a draft has none.",
      "On a receipt the amount is the line's cost in the base currency; zero is allowed for free goods, and it cannot be changed after posting.",
      "After posting the screen shows the document's accounting state: accounting pending, no journal entry required, journal entry posted, accounting failed (which blocks closing the period) or document reversed. The entry that is created is a draft, and it goes through approval and posting on the journal screen.",
      "Reversing a posting needs a date and a reason: quantities go back through compensating entries, and an unposted journal entry is cancelled while a posted one gets a draft reversal entry. A reversal may be impossible if the received goods were consumed or later movements exist.",
      "Posting a receipt or issue that has a value needs the inventory accounts and that type's counter account configured under \"Inventory accounts\"; otherwise it is refused. A transfer and a zero-value document need no configuration.",
    ],
  },
};
