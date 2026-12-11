import type { PageAssistance } from "../types";

/** Item groups and the company valuation policy (/inventory/groups). Facts: the screen's own messages (inv.groups.*, inv.settings.*), InventoryGroups.tsx and docs/PHASE-3.4.md; reviewer checklist: docs/LEARNING-CONTENT-GUIDE.md. */
export const inventoryGroupsAssistance: PageAssistance = {
  pageId: "inventory.groups",
  featureId: "inventory-master-data",
  availability: "available",
  contentVersion: 1,
  appliesFrom: "1.0.0",
  sources: ["docs/PHASE-3.4.md", "D-285"],
  what: {
    ar: "تُنظّم مجموعات المواد سجلات المخزون في شجرة وتحدّد سياسة تقييم المخزون. ويمكن ضبط طريقة التقييم الافتراضية للشركة من السجل نفسه.",
    en: "Item groups organize items in a hierarchy and define the valuation policy. Set the company-wide default valuation method in the same register.",
  },
  why: {
    ar: "تُحدَّد طريقة تقييم المخزون للمادة من مجموعتها، وإلا من أقرب مجموعة أم، وإلا من إعداد الشركة. ولا تُنشأ مادة مخزنية قبل تحديد طريقة.",
    en: "An item's stock valuation method is taken from its group, otherwise from the nearest parent group, otherwise from the company setting. No stock item can be created before a method is decided.",
  },
  when: {
    ar: "عند إعداد المخزون لأول مرة، وقبل إنشاء المواد المخزنية، وعند إضافة تصنيف جديد للمواد.",
    en: "When you first set up inventory, before you create stock items, and when you add a new item category.",
  },
  how: {
    ar: [
      "في بطاقة «سياسة التقييم للشركة» اختر «طريقة التقييم الافتراضية» ثم احفظ.",
      "اضغط «مجموعة جديدة» وأدخل الرمز والاسم، واختر «المجموعة الأم» أو اتركها مجموعة رئيسية.",
      "اختر «طريقة التقييم»: الوارد أولاً صادر أولاً (FIFO) أو المتوسط المرجح المتحرك، أو «وراثة من المجموعة الأم أو الشركة».",
      "من «شجرة المجموعات» استخدم «تعديل» و«إيقاف» و«تفعيل» حسب صلاحياتك.",
    ],
    en: [
      "In the \"Company valuation policy\" card choose the \"Default valuation method\" and save.",
      "Press \"New group\", enter the code and name, and choose the \"Parent group\" or leave it a top-level group.",
      "Choose the \"Valuation method\": First in, first out (FIFO) or Moving weighted average, or \"Inherit from the parent group or the company\".",
      "From the \"Group tree\" use \"Edit\", \"Deactivate\" and \"Activate\" according to your permissions.",
    ],
  },
  example: {
    title: { ar: "وراثة طريقة التقييم", en: "Inheriting the valuation method" },
    story: {
      ar: "تحدد الشركة «المتوسط المرجح المتحرك» طريقة افتراضية. المجموعة «مواد غذائية» لا تحدد طريقة، فترث «المتوسط المرجح المتحرك» وتأخذه مواد المجموعة. أما مجموعة «أدوات» فتختار FIFO لنفسها.",
      en: "The company sets \"Moving weighted average\" as its default. The group \"Food\" sets no method, so it inherits Moving weighted average and its items take it. The group \"Tools\" chooses FIFO for itself.",
    },
    effect: {
      ar: "تعرض شجرة المجموعات «موروثة» مع الطريقة الفعلية لكل مجموعة لا تحدد طريقتها.",
      en: "The group tree shows \"Inherited\" with the effective method for each group that sets none.",
    },
  },
  mistakes: {
    ar: [
      "إيقاف مجموعة فيها مجموعات فرعية نشطة أو مواد نشطة؛ يُرفض.",
      "نقل مجموعة تحت نفسها أو تحت إحدى مجموعاتها الفرعية؛ يُرفض.",
      "تجاوز ثمانية مستويات في الشجرة؛ العمق محدود بثمانية.",
      "اعتبار الصفحة حاسبة للتكلفة؛ هنا تُسجَّل السياسة فقط.",
    ],
    en: [
      "Deactivating a group that has active sub-groups or active items; it is refused.",
      "Moving a group under itself or under one of its sub-groups; it is refused.",
      "Exceeding eight levels in the tree; the depth is limited to eight.",
      "Treating this page as a cost calculator; the policy is only recorded here.",
    ],
  },
  tips: {
    ar: [
      "الرمز لا يتغير بعد الإنشاء.",
      "إن كانت الطريقة غير محددة بعد تظهر «غير محدد بعد»، ولا يمكن عندها إنشاء مادة مخزنية.",
      "قد تُعرض الصفحة لمن يملك صلاحية المواد أو صلاحية المجموعات؛ والأزرار تتبع صلاحياتك.",
    ],
    en: [
      "The code does not change after creation.",
      "While the method is undecided it shows \"Not decided yet\", and no stock item can be created.",
      "The page is open to users who hold either the items permission or the item-groups permission; the buttons depend on your permissions.",
    ],
  },
  terms: ["valuation-method", "item"],
  related: [{ pageId: "inventory.items" }, { pageId: "inventory.units" }, { pageId: "inventory.stock-documents" }],
  details: {
    ar: [
      "في هذه الصفحة تُسجَّل السياسة فقط، ولا تحسب الصفحة أي تكلفة.",
    ],
    en: [
      "Only the policy is recorded on this page; the page does not calculate any cost.",
    ],
  },
};
