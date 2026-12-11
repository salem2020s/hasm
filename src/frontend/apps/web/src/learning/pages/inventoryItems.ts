import type { PageAssistance } from "../types";

/** Items (/inventory/items). Facts: the screen's own messages (inv.*), InventoryItems.tsx and docs/PHASE-3.4.md; reviewer checklist: docs/LEARNING-CONTENT-GUIDE.md. */
export const inventoryItemsAssistance: PageAssistance = {
  pageId: "inventory.items",
  featureId: "inventory-master-data",
  availability: "available",
  contentVersion: 1,
  appliesFrom: "1.0.0",
  sources: ["docs/PHASE-3.4.md", "D-285"],
  what: {
    ar: "تعرّف بطاقة المادة بيانات الصنف المخزني أو الخدمة، بما فيها الوحدات والتحويلات والباركود وإعدادات التتبّع.",
    en: "An item record defines the stock item or service, including its units, conversions, barcodes and tracking settings.",
  },
  why: {
    ar: "تُستخدم بطاقة المادة في مستندات المخزون. والبطاقة بيانات أساسية فقط؛ لا تحمل كميات ولا تكاليف بنفسها.",
    en: "The item card is used on stock documents. It is master data only; it holds no quantities or costs itself.",
  },
  when: {
    ar: "قبل أول استلام لمادة جديدة، وعند إضافة وحدة بديلة أو باركود.",
    en: "Before the first receipt of a new item, and when you add an alternate unit or a barcode.",
  },
  how: {
    ar: [
      "اضغط «مادة جديدة» واختر «النوع»: مادة مخزنية أو خدمة؛ لا يتغير النوع بعد الإنشاء.",
      "أدخل الاسم بالعربية و/أو الإنجليزية، واختر «المجموعة» و«الوحدة الأساسية»؛ وتُترك «الرمز» فارغاً لتوليد رمز تلقائي.",
      "في «الوحدات والتحويلات» أضف وحدة بديلة ومعامل التحويل: كم وحدة أساسية في الوحدة البديلة (حتى 10 خانات عشرية).",
      "في «إعدادات التتبع» حدّد التتبع بالدفعات أو بالأرقام التسلسلية أو وجود تاريخ انتهاء، للمواد المخزنية فقط.",
      "احفظ البطاقة ثم افتح «الباركود» لإضافة باركود؛ يُطبَّق كل تغيير فيه فوراً دون زر الحفظ.",
    ],
    en: [
      "Press \"New item\" and choose the \"Type\": Stock item or Service; the type does not change after creation.",
      "Enter the name in Arabic and/or English and choose the \"Group\" and the \"Base unit\"; leave the \"Code\" empty to generate an automatic code.",
      "Under \"Units and conversions\" add an alternate unit with its conversion factor: how many base units are in the alternate unit (up to 10 decimals).",
      "Under \"Tracking settings\" mark tracking by lot, by serial number or an expiry date, for stock items only.",
      "Save the card, then open \"Barcodes\" to add a barcode; each change there applies at once, without the Save button.",
    ],
  },
  example: {
    title: { ar: "مادة تُباع بالقطعة وبالعلبة", en: "An item counted by piece and by box" },
    story: {
      ar: "مادة «قلم» وحدتها الأساسية «قطعة»، وتُضاف وحدة بديلة «علبة» بمعامل 12 (العلبة = 12 قطعة، رقم توضيحي). يمكن بعدها استخدام أي من الوحدتين في مستندات المخزون.",
      en: "An item \"Pen\" with the base unit \"Piece\" gets an alternate unit \"Box\" with a factor of 12 (a box = 12 pieces, an illustrative number). Either unit can then be used on stock documents.",
    },
    effect: {
      ar: "تُحوَّل الكمية إلى الوحدة الأساسية بدقة تامة في المستند.",
      en: "The quantity is converted exactly into the base unit on the document.",
    },
  },
  mistakes: {
    ar: [
      "إنشاء مادة مخزنية قبل تحديد طريقة التقييم في الشركة أو في مجموعتها؛ لا يُسمح بذلك.",
      "جعل الوحدة البديلة هي الوحدة الأساسية أو تكرارها؛ يُرفض.",
      "تحديد تتبع بالدفعات أو الأرقام التسلسلية أو الصلاحية لخدمة؛ الخدمة لا تُخزَّن ولا تُقيَّم ولا تُتتبَّع.",
      "إعادة استخدام باركود موجود، حتى لو كان موقوفاً؛ الباركود فريد على مستوى الشركة.",
    ],
    en: [
      "Creating a stock item before a valuation method is decided for the company or its group; this is not allowed.",
      "Making an alternate unit the base unit, or repeating one; it is refused.",
      "Setting lot, serial or expiry tracking on a service; a service is never stocked, valued or tracked.",
      "Reusing an existing barcode, even a deactivated one; a barcode is unique across the company.",
    ],
  },
  tips: {
    ar: [
      "الرمز والنوع والوحدة الأساسية ثابتة بعد الإنشاء.",
      "الباركود: EAN-13 أو EAN-8 أو UPC-A (يُتحقق من رقم المراجعة) أو رمز داخلي.",
      "إعدادات التتبع تُحفظ كخصائص للمادة؛ والمواد المتتبَّعة غير مدعومة بعد في مستندات المخزون.",
      "يمكن البحث بالرمز أو الاسم أو باركود مطابق تماماً.",
    ],
    en: [
      "The code, the type and the base unit are fixed after creation.",
      "A barcode is EAN-13, EAN-8 or UPC-A (the check digit is verified) or an internal code.",
      "Tracking settings are saved as attributes of the item; tracked items are not supported on stock documents yet.",
      "You can search by code, name or an exact barcode.",
    ],
  },
  terms: ["item", "unit-of-measure", "barcode", "valuation-method"],
  related: [{ pageId: "inventory.groups" }, { pageId: "inventory.units" }, { pageId: "inventory.stock-documents" }],
  details: {
    ar: [
      "طريقة تقييم المادة تُحدَّد تلقائياً من مجموعتها، كما تنص الشاشة؛ ولا تُدخل على بطاقة المادة.",
      "المادة المخزنية والخدمة: الخدمة لا تظهر في مستندات المخزون، وتطلب الشاشة اختيار مادة مخزنية عند إدخال سطر.",
    ],
    en: [
      "An item's valuation method is resolved automatically from its group, as the screen states; it is not entered on the item card.",
      "Stock item and service: a service does not belong on stock documents, and the screen asks you to pick a stock item when you enter a line.",
    ],
  },
};
