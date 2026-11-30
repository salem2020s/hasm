import type { PageAssistance } from "../types";

/** Fiscal calendar (/company/fiscal-years). Facts: docs/PHASE-3.1D.md, docs/PHASE-3.2B.md (item 6, S5, S6) and the screen's own messages; reviewer checklist: docs/LEARNING-CONTENT-GUIDE.md. */
export const fiscalCalendarAssistance: PageAssistance = {
  pageId: "company.fiscal-calendar",
  featureId: "fiscal-calendar",
  availability: "available",
  contentVersion: 1,
  appliesFrom: "1.0.0",
  sources: ["SRS sections 5 and 9", "docs/PHASE-3.1D.md", "docs/PHASE-3.2B.md", "D-285"],
  what: {
    ar: "السنوات والفترات المالية: تقويم الشركة المالي، سنوات من اثني عشر شهراً تنقسم إلى فترات شهرية أو ربع سنوية، ولكل فترة حالة.",
    en: "Fiscal years and periods: the company's fiscal calendar, years of twelve months divided into monthly or quarterly periods, each period with a status.",
  },
  why: {
    ar: "تاريخ القيد يحدد الفترة التي يُرحَّل إليها، وحالة الفترة تحدد هل يُقبل الترحيل فيها. وتعتمد التقارير والقوائم على السنوات والفترات.",
    en: "An entry's date decides the period it is posted to, and the period status decides whether posting is accepted. Reports and statements rely on years and periods.",
  },
  when: {
    ar: "عند إعداد الشركة لتحديد تقويمها المالي، وعند إنشاء سنة جديدة، وعند إقفال فترة بعد انتهاء العمل عليها.",
    en: "When you set up the company's fiscal calendar, when you create a new year, and when you close a period after the work on it is finished.",
  },
  how: {
    ar: [
      "حدد المنطقة الزمنية للشركة في بيانات الشركة أولاً؛ لا تُنشأ سنة مالية قبل ذلك.",
      "أنشئ سنة مالية: الاسم وشهر البداية والتقسيم (شهري أو ربع سنوي). تبدأ السنة في أول الشهر وتمتد اثني عشر شهراً.",
      "يجب أن تبدأ السنة مباشرة بعد آخر سنة قائمة أو تنتهي مباشرة قبل أول سنة قائمة، دون فجوة أو تداخل.",
      "تُولَّد الفترات مع السنة ولا تُعدَّل لاحقاً، وتبدأ كلها «مفتوحة».",
      "لكل فترة إجراءات تظهر حسب حالتها وصلاحياتك: إقفال مؤقت، إعادة فتح، إقفال نهائي.",
      "إقفال السنة متاح بعد الإقفال النهائي لكل فتراتها.",
    ],
    en: [
      "Set the company time zone in the company details first; no fiscal year can be created before that.",
      "Create a fiscal year: name, start month and division (monthly or quarterly). A year starts on the first of a month and runs twelve months.",
      "It must start directly after the latest existing year or end directly before the earliest one, with no gap or overlap.",
      "Periods are generated with the year and are not edited later; all start as Open.",
      "Each period shows actions according to its status and your permissions: Soft close, Reopen, Final close.",
      "Closing the year becomes available once all its periods are Final closed.",
    ],
  },
  example: {
    title: { ar: "قيد إيجار في فترة مقفلة", en: "A rent entry in a closed period" },
    story: {
      ar: "سنة تبدأ في 1 كانون الثاني بفترات شهرية. قيد إيجار 500,000 ل.س بتاريخ 15 آذار يُرحَّل إلى الفترة 3. إن كانت مفتوحة قُبل الترحيل، وإن كانت مقفلة مؤقتاً فلا يرحّل فيها إلا من يملك الصلاحية الخاصة، وإن كانت مقفلة نهائياً رُفض.",
      en: "A year starting on 1 January with monthly periods. A rent entry of 500,000 SYP dated 15 March is posted to period 3. If it is Open, posting is accepted; if Soft closed, only a user with the special permission can post; if Final closed, posting is refused.",
    },
    effect: {
      ar: "غيّر تاريخ القيد إلى فترة مفتوحة فقط إذا كان التاريخ الجديد صحيحاً فعلاً؛ لا يُغيَّر لمجرد الالتفاف على الإقفال.",
      en: "Move the entry to an open period only if the new date is genuinely correct; never change it just to get around a closing.",
    },
  },
  mistakes: {
    ar: [
      "محاولة إنشاء سنة بفجوة أو تداخل مع سنة قائمة؛ التقويم متصل دائماً.",
      "الإقفال النهائي لفترة قبل ترحيل قيودها أو حسم القيود المعلقة فيها.",
      "افتراض أن إعادة فتح فترة مقفلة نهائياً خطوة واحدة؛ إنها طلب يوافق عليه مستخدم آخر مخوَّل.",
    ],
    en: [
      "Trying to create a year with a gap or an overlap with an existing year; the calendar is always contiguous.",
      "Final-closing a period before its entries are posted or its pending entries are resolved.",
      "Assuming reopening a Final closed period is a single step; it is a request that another authorized user must approve.",
    ],
  },
  tips: {
    ar: [
      "الإقفال المؤقت يمكن التراجع عنه بإعادة الفتح؛ أما الإقفال النهائي فلا يُرحَّل إليه أي قيد.",
      "قد يُرفض الإقفال ما دامت هناك بنود معلّقة؛ ومنها قيود مسودة أو بانتظار الاعتماد أو معتمدة غير مرحَّلة بتاريخ داخل الفترة.",
      "الأزرار التي تراها تتبع صلاحياتك وحالة الفترة.",
    ],
    en: [
      "A Soft close can be undone by reopening; in a Final closed period no entry can be posted.",
      "Closing can be refused while items are pending, including draft, pending-approval or approved but unposted entries dated inside the period.",
      "The buttons you see depend on your permissions and on the period's status.",
    ],
  },
  terms: ["fiscal-year", "fiscal-period", "period-status", "posting"],
  related: [{ pageId: "accounting.journal" }, { pageId: "accounting.ledger-reports" }, { pageId: "accounting.financial-statements" }],
  details: {
    ar: [
      "الحالات: مفتوحة، مقفلة مؤقتاً، مقفلة نهائياً. الانتقال يكون بين مفتوحة ومقفلة مؤقتاً، وبين مقفلة مؤقتاً ومقفلة نهائياً، ولا تنتقل الفترة من مفتوحة إلى مقفلة نهائياً مباشرة.",
      "الترحيل إلى فترة مقفلة مؤقتاً يتطلب صلاحية مستقلة، ويُسجَّل ذلك على القيد. الترحيل إلى فترة مقفلة نهائياً لا يقبله النظام، وكذلك التاريخ الذي لا تغطيه أي فترة.",
      "إعادة فتح فترة مقفلة نهائياً أو سنة مقفلة إجراء استثنائي: طلب بسبب مدوّن (10 أحرف على الأقل) يوافق عليه مستخدم مخوَّل ليس مقدّم الطلب ولا من أقفل العنصر. عند الموافقة تعود الفترة مقفلة مؤقتاً، وتبقى فترات السنة المعاد فتحها مقفلة نهائياً.",
    ],
    en: [
      "The statuses are Open, Soft closed and Final closed. A period moves between Open and Soft closed and between Soft closed and Final closed; it never goes directly from Open to Final closed.",
      "Posting into a Soft closed period needs a separate permission, and this is recorded on the entry. A Final closed period never accepts posting, and neither does a date that no period covers.",
      "Reopening a Final closed period or a closed year is exceptional: a request with a written reason (at least 10 characters) that an authorized user approves, who is neither the requester nor the person who closed the item. On approval the period returns to Soft closed, and the periods of a reopened year stay Final closed.",
    ],
  },
};
