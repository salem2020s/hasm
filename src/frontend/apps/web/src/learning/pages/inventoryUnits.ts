import type { PageAssistance } from "../types";

/** Units of measure (/inventory/units). Facts: the screen's own messages (inv.units.*), InventoryUnits.tsx and docs/PHASE-3.4.md; reviewer checklist: docs/LEARNING-CONTENT-GUIDE.md. */
export const inventoryUnitsAssistance: PageAssistance = {
  pageId: "inventory.units",
  featureId: "inventory-master-data",
  availability: "available",
  contentVersion: 1,
  appliesFrom: "1.0.0",
  sources: ["docs/PHASE-3.4.md", "D-285"],
  what: {
    ar: "يُستخدم سجل وحدات القياس لتعريف الوحدات التي تُقاس بها المواد، مثل القطعة والكيلوغرام والعلبة.",
    en: "The units register defines how items are measured, for example by piece, kilogram or box.",
  },
  why: {
    ar: "لكل مادة وحدة أساسية، ويحدد عدد الخانات العشرية للوحدة دقة الكميات المسموح بها فيها.",
    en: "Every item has a base unit, and a unit's decimal places decide the precision of the quantities allowed in it.",
  },
  when: {
    ar: "قبل إنشاء المواد، وعند الحاجة إلى وحدة جديدة.",
    en: "Before you create items, and when you need a new unit.",
  },
  how: {
    ar: [
      "اضغط «وحدة جديدة» وأدخل الرمز والاسم بالعربية و/أو الإنجليزية.",
      "حدد «الخانات العشرية» من 0 إلى 6.",
      "احفظ الوحدة.",
      "من «قائمة الوحدات» استخدم «تعديل» أو «إيقاف» أو «تفعيل» حسب صلاحياتك.",
    ],
    en: [
      "Press \"New unit\" and enter the code and the name in Arabic and/or English.",
      "Set the \"Decimal places\" from 0 to 6.",
      "Save the unit.",
      "From the \"Units\" list use \"Edit\", \"Deactivate\" or \"Activate\" according to your permissions.",
    ],
  },
  example: {
    title: { ar: "قطعة وكيلوغرام", en: "Piece and kilogram" },
    story: {
      ar: "وحدة «قطعة» بصفر خانات عشرية فلا تقبل إلا أعداداً صحيحة، ووحدة «كيلوغرام» بثلاث خانات عشرية فتقبل كميات مثل 2.500 (أرقام توضيحية).",
      en: "A unit \"Piece\" with zero decimal places accepts whole numbers only, and a unit \"Kilogram\" with three decimal places accepts quantities such as 2.500 (illustrative figures).",
    },
  },
  mistakes: {
    ar: [
      "توقع تغيير الرمز أو الخانات العشرية بعد الإنشاء؛ الرمز والخانات العشرية ثابتان.",
      "اختيار خانات عشرية أقل مما تحتاجه الكميات.",
    ],
    en: [
      "Expecting to change the code or the decimal places after creation; both are fixed.",
      "Choosing fewer decimal places than your quantities need.",
    ],
  },
  tips: {
    ar: [
      "إيقاف وحدة لا يغيّر المواد التي تستخدمها.",
      "الوحدات البديلة وعوامل التحويل تُضبط في بطاقة المادة وليس هنا.",
    ],
    en: [
      "Deactivating a unit does not change the items that use it.",
      "Alternate units and conversion factors are set on the item card, not here.",
    ],
  },
  terms: ["unit-of-measure", "item"],
  related: [{ pageId: "inventory.items" }, { pageId: "inventory.groups" }],
};
