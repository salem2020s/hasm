import type { PageAssistance } from "../types";

/** Currencies (/company/currencies). Facts: the screen's own messages (currencies.*), CompanyConfigurationService (base-currency lock), ConfigurationPolicies (multi_currency); reviewer checklist: docs/LEARNING-CONTENT-GUIDE.md. */
export const currenciesAssistance: PageAssistance = {
  pageId: "company.currencies",
  featureId: "currencies",
  availability: "available",
  contentVersion: 1,
  appliesFrom: "1.0.0",
  sources: ["docs/PHASE-3.2A.md", "D-285"],
  what: {
    ar: "حدّد العملة الأساسية للشركة من سجل العملات، وفعّل أو عطّل العملات الأخرى حسب الحاجة.",
    en: "Use the currency register to set the company’s base currency and enable or disable other currencies.",
  },
  why: {
    ar: "العملة الأساسية هي العملة التي تُعرض بها مبالغ التقارير، ويجب تحديدها قبل أي ترحيل مالي. والعملات المفعّلة هي التي يمكن استخدامها إلى جانبها.",
    en: "The base currency is the currency in which report amounts are shown, and it must be selected before any financial posting. Enabled currencies are the ones that can be used alongside it.",
  },
  when: {
    ar: "عند إعداد الشركة لأول مرة، وعند الحاجة إلى التعامل بعملة أجنبية.",
    en: "When you set up the company for the first time, and when you need to work in a foreign currency.",
  },
  how: {
    ar: [
      "اختر العملة الأساسية من القائمة (اكتب الرمز أو الاسم بالعربية أو الإنجليزية) ثم اضغط «تعيين كعملة أساسية».",
      "لإضافة عملة أخرى اخترها تحت «إضافة عملة» ثم اضغط «إضافة»؛ يظهر هذا الخيار بعد تحديد العملة الأساسية.",
      "في جدول «العملات المفعّلة» استخدم «تعطيل» أو «تفعيل» لكل عملة؛ العملة الأساسية لا يظهر لها هذا الزر.",
      "لكل عملة أجنبية مفعّلة أدخل سعر صرفها في صفحة «أسعار الصرف».",
      "لتغيير العملة الأساسية استخدم «تغيير العملة الأساسية» ثم أكّد في نافذة التأكيد؛ لا يتغير شيء قبل التأكيد.",
    ],
    en: [
      "Choose the base currency from the list (type the code or the name in Arabic or English) and press \"Set as base currency\".",
      "To add another currency, choose it under \"Add a currency\" and press \"Add\"; this appears once the base currency is selected.",
      "In the \"Enabled currencies\" table use \"Disable\" or \"Enable\" for each currency; the base currency has no such button.",
      "For each enabled foreign currency, enter its exchange rate on the Exchange rates page.",
      "To change the base currency use \"Change base currency\" and confirm in the dialog; nothing changes before you confirm.",
    ],
  },
  example: {
    title: { ar: "شركة أساسها الليرة السورية", en: "A company whose base is the Syrian pound" },
    story: {
      ar: "تختار الشركة «الليرة السورية» عملةً أساسية، ثم تضيف «الدولار الأمريكي» لتتعامل به. بعد ذلك تُدخل سعر الدولار في صفحة أسعار الصرف.",
      en: "The company chooses the Syrian pound as its base currency, then adds the US dollar to work in it. It then enters the dollar's rate on the Exchange rates page.",
    },
    effect: {
      ar: "تبقى الليرة السورية عملة التقارير، ويصبح الدولار متاحاً بعد تفعيله وإدخال سعره.",
      en: "The Syrian pound stays the reporting currency, and the dollar becomes available once it is enabled and its rate is entered.",
    },
  },
  mistakes: {
    ar: [
      "تأجيل تحديد العملة الأساسية؛ تظهر رسالة أنها مطلوبة قبل أي ترحيل مالي.",
      "محاولة تغيير العملة الأساسية بعد وجود قيد يومية مُرحَّل أو معكوس؛ يُرفض التغيير.",
      "توقع تفعيل عملات إضافية في النسخة التجريبية؛ هي تسمح بالعملة الأساسية فقط.",
    ],
    en: [
      "Postponing the base currency; the screen warns that it is required before any financial posting.",
      "Trying to change the base currency once a posted or reversed journal entry exists; the change is refused.",
      "Expecting extra currencies in the Trial edition; it allows the base currency only.",
    ],
  },
  tips: {
    ar: [
      "تغيير العملة الأساسية إجراء حساس؛ تقرأ الشاشة تنبيهاً بأن فحوصات تقييم المخزون والأرصدة الافتتاحية غير مُنفَّذة بعد، فلا تعدّ القفل ضماناً كاملاً.",
      "إن كانت لديك صلاحية العرض فقط تظهر الشاشة للقراءة ولا تظهر أزرار التعديل.",
      "إضافة عملة أخرى تتطلب ترخيصاً مدفوعاً، ويرفض الخادم المحاولة في النسخة التجريبية.",
    ],
    en: [
      "Changing the base currency is a sensitive action; the screen warns that the inventory-valuation and opening-balance checks are not implemented yet, so do not treat the lock as a complete guarantee.",
      "With view-only access the screen is read-only and the editing buttons are not shown.",
      "Adding another currency requires a paid license; in the Trial edition the server refuses the attempt.",
    ],
  },
  terms: ["base-currency", "exchange-rate", "posting"],
  related: [{ pageId: "company.exchange-rates" }, { pageId: "accounting.journal" }],
  details: {
    ar: [
      "تعطيل عملة لا يحذفها: تبقى في الجدول بحالة «معطّلة» ويمكن تفعيلها من جديد.",
      "يُرفض تغيير العملة الأساسية في الحالات التالية: وجود قيد يومية مُرحَّل أو معكوس؛ أو وجود أي سعر صرف لعملة غير العملة الجديدة (الأسعار لا تُحذف، لذا يُغيَّر الأساس قبل إدخال أول سعر)؛ أو وجود قيد غير مرحّل (مسودة أو بانتظار الاعتماد أو معتمد) بعملة غير العملة الأساسية الحالية (يُلغى أولاً). وتنبّه الشاشة إلى أن فحصي تقييم المخزون والأرصدة الافتتاحية لم يُنفَّذا بعد.",
    ],
    en: [
      "Disabling a currency does not delete it: it stays in the table as Disabled and can be enabled again.",
      "A change of the base currency is refused when a posted or reversed journal entry exists; when any exchange rate exists for a currency other than the new base (rates cannot be deleted, so change the base before entering the first rate); or when an unposted journal entry (draft, pending approval or approved) holds a currency other than the current base (cancel it first). The screen points out that the inventory-valuation and opening-balance checks are not implemented yet.",
    ],
  },
};
