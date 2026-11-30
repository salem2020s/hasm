import type { PageAssistance } from "../types";

/** Parties (/company/parties). Facts: the screen's own messages (pty.*), Parties.tsx and docs/PHASE-3.9A.md; reviewer checklist: docs/LEARNING-CONTENT-GUIDE.md. */
export const partiesAssistance: PageAssistance = {
  pageId: "company.parties",
  featureId: "parties",
  availability: "available",
  contentVersion: 1,
  appliesFrom: "1.0.0",
  sources: ["SRS 3.3 and 3.4 (ROADMAP Phase 3.9A)", "docs/PHASE-3.9A.md", "D-285"],
  what: {
    ar: "الأطراف: سجل الشركة المحلي للجهات التي تتعامل معها (منشآت وأفراد)، وربط كل طرف بهوية مشتركة معتمدة مركزياً.",
    en: "Parties: the company's local record of the organizations and individuals it deals with, and the link of each party to a centrally approved shared identity.",
  },
  why: {
    ar: "تبقى بياناتك المحلية (الرمز والاسم لدى الشركة) خاصة بشركتك، بينما تُعتمد البيانات التعريفية مركزياً. الهوية المشتركة لا تتضمن أي رصيد ولا تُظهر بيانات الشركات الأخرى.",
    en: "Your local data (code and name in this company) stays with your company, while the identifying data is approved centrally. The shared identity never includes a balance and never shows other companies' data.",
  },
  when: {
    ar: "عند التعامل مع جهة جديدة، وعند تصحيح اسمها القانوني أو أرقامها الرسمية.",
    en: "When you start dealing with a new party, and when you correct its legal name or official numbers.",
  },
  how: {
    ar: [
      "اضغط «طرف جديد»؛ في «البيانات المحلية» أدخل الرمز (حروف إنجليزية كبيرة وأرقام و . _ -) و«الاسم لدى الشركة».",
      "في «الهوية المشتركة» اختر نوع الطرف (منشأة أو فرد) وأدخل الاسم القانوني بالعربية، والإنجليزية والرقم الضريبي ورقم السجل التجاري عند وجودها.",
      "اضغط «إنشاء واقتراح»؛ يُنشأ الطرف محلياً وتُرسل الهوية للاعتماد المركزي.",
      "تعرض «حالة الربط» إن كان الطرف بانتظار الاعتماد المركزي أو مرتبطاً أو مرفوضاً.",
      "لتعديل بيانات مشتركة اضغط «اقتراح تعديل البيانات المشتركة» واكتب المبرر إن شئت؛ لا يُطبَّق التعديل إلا بعد الاعتماد المركزي.",
      "تبويب «الطلبات» في الطرف يعرض طلباته وحالتها. وفي قائمة الأطراف أزرار «مزامنة الطلبات» و«فحص التطابق» بحسب صلاحياتك.",
    ],
    en: [
      "Press \"New party\"; under \"Local data\" enter the code (capital letters, digits and . _ -) and the \"Name in this company\".",
      "Under \"Shared identity\" choose the party type (Organization or Individual) and enter the Arabic legal name, plus the English name, tax number and commercial registration number if any.",
      "Press \"Create and propose\"; the party is created locally and its identity is sent for central approval.",
      "\"Link state\" shows whether the party is awaiting central approval, linked or rejected.",
      "To change shared data, press \"Propose a change of the shared data\" and, if you wish, write a justification; the change applies only after central approval.",
      "A party's \"Requests\" tab shows its requests and their status. The parties list has \"Synchronize requests\" and \"Check consistency\" buttons, according to your permissions.",
    ],
  },
  example: {
    title: { ar: "طرف جديد", en: "A new party" },
    story: {
      ar: "تُنشئ الشركة طرفاً برمز «P-001» واسم «مؤسسة النور»، وتقترح هويته المشتركة باسمه القانوني. يظهر الطرف «بانتظار الاعتماد المركزي» حتى يُتخذ القرار.",
      en: "The company creates a party with code \"P-001\" and the name \"Al Nour Est.\", and proposes its shared identity with its legal name. The party shows as awaiting central approval until a decision is made.",
    },
    effect: {
      ar: "يبقى الرمز والاسم المحليان ملكاً للشركة؛ أما الهوية فتتغير فقط بعد الاعتماد المركزي.",
      en: "The local code and name remain the company's own; the identity changes only after central approval.",
    },
  },
  mistakes: {
    ar: [
      "توقع أن يغيّر تعديل الهوية المشتركة قيمتها فوراً؛ هو اقتراح ينتظر الاعتماد المركزي ويظهر لكل شركة مرتبطة بالهوية نفسها.",
      "تكرار رمز مستخدم لطرف آخر؛ يُرفض.",
      "اقتراح تعديل بينما يوجد طلب قيد المعالجة لنفس الطرف؛ يُسمح بطلب واحد مفتوح.",
    ],
    en: [
      "Expecting a change to the shared identity to apply at once; it is a proposal awaiting central approval and it is seen by every company linked to the same identity.",
      "Reusing a code that belongs to another party; it is refused.",
      "Proposing a change while a request is in progress for the same party; only one open request is allowed.",
    ],
  },
  tips: {
    ar: [
      "إن كان السجل المركزي غير متاح تظهر البيانات المحلية دون الهوية المشتركة، وتبقى الطلبات بانتظار المزامنة.",
      "إن تغيّرت الهوية المشتركة بعد اطلاعك عليها تُطلب منك مراجعة آخر نسخة قبل الاقتراح؛ وتبقى تعديلاتك المحلية.",
      "الأزرار والحقول القابلة للتعديل تتبع صلاحياتك.",
    ],
    en: [
      "If the central registry is unavailable, local data is shown without the shared identity and requests wait for synchronization.",
      "If the shared identity changed after you viewed it, you are asked to load and review the latest version before proposing; your local edits are kept.",
      "The buttons and editable fields depend on your permissions.",
    ],
  },
  terms: ["party", "shared-identity"],
  related: [],
  details: {
    ar: [
      "«فحص التطابق» يقارن ما في الشركة بالسجل المركزي ويعرض الفروقات؛ و«فحص وإصلاح» يصلح ما يمكن إصلاحه ويترك بقية النتائج للمراجعة.",
      "قد تُرفض هوية الطرف من الجهة المركزية؛ وتعرض الشاشة نتيجة كل طلب: معتمد أو مرفوض أو مرفوض من السجل.",
    ],
    en: [
      "\"Check consistency\" compares the company with the central registry and lists the differences; \"Check and repair\" repairs what can be repaired and leaves the other findings for review.",
      "A party's identity can be rejected centrally; the screen shows each request's outcome: Approved, Rejected or Refused by the registry.",
    ],
  },
};
