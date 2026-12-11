import type { PageAssistance } from "../types";

/** Exchange rates (/company/exchange-rates). Facts: docs/PHASE-3.2A.md; the screen's own messages (fx.*, lset.*) and the rate form/history in ExchangeRates.tsx; reviewer checklist: docs/LEARNING-CONTENT-GUIDE.md. */
export const exchangeRatesAssistance: PageAssistance = {
  pageId: "company.exchange-rates",
  featureId: "exchange-rates",
  availability: "available",
  contentVersion: 1,
  appliesFrom: "1.0.0",
  sources: ["docs/PHASE-3.2A.md", "D-285"],
  what: {
    ar: "يُسجّل جدول أسعار الصرف سعر كل عملة أجنبية مفعّلة مقابل العملة الأساسية وتاريخ سريانه، ويحتفظ بسجل الأسعار السابقة.",
    en: "The exchange-rate register records the effective rate for each enabled foreign currency against the base currency and keeps the history of earlier rates.",
  },
  why: {
    ar: "يحتاج القيد بعملة أجنبية إلى سعر صرف لتحويل مبالغه إلى العملة الأساسية. والقيود المرحّلة تحتفظ بالسعر الذي طُبّق عليها.",
    en: "An entry in a foreign currency needs an exchange rate to convert its amounts to the base currency. Posted entries keep the rate that was applied to them.",
  },
  when: {
    ar: "عند تفعيل عملة أجنبية، وكلما تغيّر السعر الذي تعتمده الشركة.",
    en: "When you enable a foreign currency, and whenever the rate your company uses changes.",
  },
  how: {
    ar: [
      "فعّل العملة الأجنبية أولاً من صفحة «العملات»؛ بدونها تظهر رسالة بعدم وجود عملة أجنبية مفعّلة.",
      "في «إدخال سعر صرف» اختر العملة وأدخل السعر وتاريخ «ساري من» وملاحظة اختيارية، ثم اضغط «حفظ السعر».",
      "السعر هو عدد وحدات العملة الأساسية مقابل وحدة واحدة من العملة الأجنبية، بحد أقصى 10 منازل عشرية.",
      "راجع «سجل الأسعار» وصفِّه بالعملة عند الحاجة.",
      "لتحديد حساب فروقات التقريب اختره في بطاقة «حساب فروقات التقريب» واضغط «حفظ الإعداد»؛ الحفظ لمن يملك صلاحية ضبط الإعداد.",
    ],
    en: [
      "Enable the foreign currency first on the Currencies page; without one the screen says no foreign currency is enabled.",
      "Under \"Enter an exchange rate\" choose the currency, enter the rate, the \"Effective from\" date and an optional note, then press \"Save rate\".",
      "A rate is the number of base-currency units for one unit of the foreign currency, with at most 10 decimal places.",
      "Review the \"Rate history\" and filter it by currency if needed.",
      "To choose the rounding difference account, pick it in the \"Rounding difference account\" card and press \"Save setting\"; saving needs the permission to configure the setting.",
    ],
  },
  example: {
    title: { ar: "سعر الدولار", en: "The dollar rate" },
    story: {
      ar: "الأساس ليرة سورية. إدخال سعر 13,000 للدولار (رقم توضيحي) يعني 13,000 ل.س مقابل 1 دولار أمريكي، ابتداءً من تاريخ «ساري من» الذي تختاره.",
      en: "The base is the Syrian pound. Entering a rate of 13,000 for the dollar (an illustrative figure) means 13,000 SYP for 1 US dollar, from the \"Effective from\" date you choose.",
    },
    effect: {
      ar: "إن تغيّر السعر لاحقاً تُدخل سعراً جديداً؛ يبقى السعر القديم في السجل، والقيود المرحّلة تحتفظ بما طُبّق عليها.",
      en: "If the rate changes later, you enter a new rate; the old one stays in the history and posted entries keep the rate they applied.",
    },
  },
  mistakes: {
    ar: [
      "عكس اتجاه السعر؛ السعر دائماً عدد الوحدات الأساسية مقابل وحدة أجنبية واحدة.",
      "محاولة تعديل سعر مُدخل؛ التصحيح يكون بإدخال سعر جديد لنفس التاريخ.",
      "محاولة إدخال سعر للعملة الأساسية؛ سعرها 1 دائماً ولا يُدخل.",
    ],
    en: [
      "Reversing the direction of the rate; it is always the number of base units for one foreign unit.",
      "Trying to edit an entered rate; correct it by entering a new rate for the same date.",
      "Trying to enter a rate for the base currency; its rate is always 1 and is not entered.",
    ],
  },
  tips: {
    ar: [
      "الأسعار تُدخل يدوياً؛ لا تجلب الشاشة أسعاراً من أي مصدر.",
      "إدخال سعر مطابق للسعر الساري لذلك التاريخ يُرفض.",
      "إن أُدخل سعر آخر لنفس العملة أثناء عملك تُحدَّث الصفحة وتطلب منك مراجعة آخر سعر ثم إعادة المحاولة.",
    ],
    en: [
      "Rates are entered by hand; the screen does not fetch rates from any source.",
      "Entering a rate identical to the one already effective for that date is refused.",
      "If another rate is entered for the same currency while you work, the page refreshes and asks you to review the latest rate and try again.",
    ],
  },
  terms: ["exchange-rate", "base-currency", "posting"],
  related: [{ pageId: "company.currencies" }, { pageId: "accounting.journal" }, { pageId: "company.chart-of-accounts" }],
  details: {
    ar: [
      "حساب فروقات التقريب يستوعب فرق التقريب (وحدة صغرى لكل سطر أجنبي) في القيود متعددة العملات. بدونه يبقى القيد غير متوازن ولا يُرحَّل، كما تنص الشاشة.",
      "يعرض سجل الأسعار لكل سعر العملة والقيمة وتاريخ «ساري من» ووقت الإدخال والملاحظة.",
    ],
    en: [
      "The rounding difference account absorbs the rounding difference (one minor unit per foreign line) of multi-currency entries. Without it such an entry stays unbalanced and cannot post, as the screen states.",
      "For each rate the history shows the currency, the value, the \"Effective from\" date, the time it was entered and the note.",
    ],
  },
};
