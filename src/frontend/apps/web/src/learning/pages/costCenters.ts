import type { PageAssistance } from "../types";

/** Cost centers (/company/cost-centers). Facts: the screen's own messages (cc.*, ccp.*), CostCenters.tsx and docs/PHASE-3.2B.md (S3); reviewer checklist: docs/LEARNING-CONTENT-GUIDE.md. */
export const costCentersAssistance: PageAssistance = {
  pageId: "company.cost-centers",
  featureId: "cost-centers",
  availability: "available",
  contentVersion: 1,
  appliesFrom: "1.0.0",
  sources: ["docs/PHASE-3.2B.md (S3)", "D-285"],
  what: {
    ar: "مراكز التكلفة: شجرة متعددة المستويات مستقلة عن الفروع، يُوزَّع عليها جزء من بنود القيود لمتابعة التكاليف.",
    en: "Cost centers: a multi-level tree separate from branches, to which part of entry lines is allocated so that costs can be followed.",
  },
  why: {
    ar: "التوزيع على المراكز الفرعية النشطة وحدها يمنع احتساب أي مبلغ مرتين في التقارير، لأن المراكز الرئيسية (المجموعات) للتنظيم فقط.",
    en: "Allocation to active leaf centers only prevents any amount from being counted twice in reports, because parent (group) centers only organize.",
  },
  when: {
    ar: "عند تنظيم الجهات التي تريد متابعة تكاليفها (قسم أو مشروع أو نشاط)، وقبل توزيع بنود القيود عليها.",
    en: "When you organize the units whose costs you want to follow (a department, project or activity), before allocating entry lines to them.",
  },
  how: {
    ar: [
      "اضغط «مركز تكلفة جديد» وأدخل الرمز والاسم بالعربية و/أو الإنجليزية.",
      "حدد المركز الأعلى، أو اتركه «(مستوى أعلى)»؛ ويجب أن يكون المركز الأعلى رئيسياً (مجموعة) وغير موقوف.",
      "فعّل «مركز رئيسي (مجموعة)» إن كان المركز لتنظيم مراكز تحته فقط؛ فلا يستقبل توزيعاً.",
      "اختر عند الحاجة فرعاً؛ الربط بالفرع معلوماتي فقط.",
      "من أزرار الصف استخدم «إضافة تحته» و«تعديل» و«تغيير الرمز» و«نقل» و«إيقاف» أو «تفعيل»، حسب صلاحياتك.",
      "عند إدخال قيد يومية وزّع بند القيد على المراكز بمبلغ أو بنسبة من شاشة القيد.",
    ],
    en: [
      "Press \"New cost center\" and enter the code and the name in Arabic and/or English.",
      "Choose the parent center, or leave it \"(top level)\"; a parent must be a parent (group) center and not inactive.",
      "Tick \"Parent cost center (group)\" if the center only organizes the centers under it; it then receives no allocation.",
      "Optionally choose a branch; the link to the branch is informational only.",
      "From the row buttons use \"Add under it\", \"Edit\", \"Change code\", \"Move\" and \"Deactivate\" or \"Activate\", according to your permissions.",
      "When you enter a journal entry, allocate a line to the centers by amount or by percentage on the entry screen.",
    ],
  },
  example: {
    title: { ar: "هيكل بسيط", en: "A simple structure" },
    story: {
      ar: "مركز رئيسي «المبيعات» (مجموعة) تحته مركزان فرعيان: «المعرض» و«المستودع». يُوزَّع مصروف على «المعرض» أو «المستودع»، ولا يُوزَّع على «المبيعات» نفسه.",
      en: "A parent center \"Sales\" (a group) with two leaf centers under it: \"Showroom\" and \"Warehouse\". An expense is allocated to \"Showroom\" or \"Warehouse\", never to \"Sales\" itself.",
    },
    effect: {
      ar: "تعرض التقارير المجموع تحت «المبيعات» دون عدّ مزدوج لأن التوزيع يقع على المراكز الفرعية فقط.",
      en: "Reports can show the total under \"Sales\" without double counting because allocation falls on the leaf centers only.",
    },
  },
  mistakes: {
    ar: [
      "محاولة التوزيع على مركز رئيسي (مجموعة)؛ لا يستقبل توزيعاً.",
      "نقل مركز تحت نفسه أو تحت أحد فروعه؛ يُرفض.",
      "تحويل مركز له مراكز تحته إلى مركز فرعي، أو إيقاف مركز له مراكز فرعية نشطة؛ يُرفض.",
      "الخلط بين الفرع ومركز التكلفة؛ هما مفهومان منفصلان.",
    ],
    en: [
      "Trying to allocate to a parent (group) center; it receives no allocation.",
      "Moving a center under itself or under one of its descendants; this is refused.",
      "Turning a center that has centers under it into a leaf, or deactivating a center with active child centers; both are refused.",
      "Confusing a branch with a cost center; they are separate concepts.",
    ],
  },
  tips: {
    ar: [
      "المركز الموقوف لا يستقبل ترحيلات جديدة وتبقى حركاته السابقة كما هي.",
      "مراكز التكلفة اختيارية افتراضياً؛ وتوجد صفحة «سياسات مراكز التكلفة» لإلزام حسابات محددة بمركز تكلفة وتقييد مركز بفروع معينة.",
      "الأزرار التي تراها تتبع صلاحياتك.",
    ],
    en: [
      "An inactive center receives no new postings, and its earlier postings stay as they are.",
      "Cost centers are optional by default; the \"Cost center policies\" page lets you require a cost center for specific accounts and restrict a center to certain branches.",
      "The buttons you see depend on your permissions.",
    ],
  },
  terms: ["cost-center", "journal-entry", "posting"],
  related: [{ pageId: "accounting.journal" }, { pageId: "accounting.ledger-reports" }, { pageId: "company.chart-of-accounts" }],
  details: {
    ar: [
      "يمكن تصفية ميزان المراجعة وكشف حساب الأستاذ بمركز تكلفة؛ وعندها قد لا يتساوى المدين والدائن لأن العرض يشمل جزءاً من القيود فقط.",
    ],
    en: [
      "The trial balance and the general ledger can be filtered by cost center; in that view debits and credits may differ because only part of the entries is shown.",
    ],
  },
};
