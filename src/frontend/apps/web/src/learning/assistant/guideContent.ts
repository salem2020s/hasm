/**
 * Bilingual content of the journal guided procedure and its known validation explanations (UI slice 7b, D-371). DATA ONLY, bundled with the lazy guided chunk (nothing is fetched).
 * Follows the Codex Revision 3 GUIDE-STANDARD and INTERACTIVE-EDITORIAL-STANDARD: one action per step, the decision first, terminology of slice 1b (البيان, سطور القيد), submission, approval and posting
 * kept apart, synthetic example with exact decimals.
 *
 * CONTENT STATUS: UNREVIEWED. No accountant and no native-language editor has signed this text. The reviewer fields below are EMPTY on purpose; filling them is the job of the independent
 * accounting-aware and bilingual editorial review recorded under `docs/review-records/`. A reviewer's name may never be invented here.
 */
export type Bi<T> = { readonly ar: T; readonly en: T };
export type Lang = keyof Bi<unknown>;

export interface ContentVersion {
  readonly version: number;
  /** Where each claim comes from (SRS section, decision, phase document, package file). */
  readonly sources: readonly string[];
  readonly appliesFrom: string;
  readonly status: "UNREVIEWED";
  /** EMPTY placeholders: set only by the independent reviewers' recorded sign-off. */
  readonly accountingReviewer: string;
  readonly editorialReviewer: string;
  readonly reviewedOn: string;
}

export const JOURNAL_GUIDE_VERSION: ContentVersion = {
  version: 1,
  sources: ["SRS section 5", "docs/PHASE-3.2B.md (items 5, 6 and S5)", "D-285", "D-368", "D-370", "D-371", "Codex Revision 3 Final: assistant.js journal procedure, GUIDE-STANDARD, INTERACTIVE-EDITORIAL-STANDARD"],
  appliesFrom: "1.0.0",
  status: "UNREVIEWED",
  accountingReviewer: "",
  editorialReviewer: "",
  reviewedOn: "",
};

export interface StepText { readonly title: Bi<string>; readonly body: Bi<string> }

export const JOURNAL_GUIDE: {
  readonly title: Bi<string>;
  readonly intro: Bi<string>;
  readonly steps: Readonly<Record<string, StepText>>;
} = {
  title: { ar: "مسودة قيد يومية", en: "A journal entry draft" },
  intro: {
    ar: "سجّل دفع إيجار المكتب نقداً كمسودة قيد. تتحقق كل خطوة مما تفعله في النموذج نفسه؛ فلا يُدخل المساعد قيمة ولا يحفظ نيابةً عنك.",
    en: "Record an office rent payment in cash as a draft entry. Each step is verified from what you do in the form itself; the guide never enters a value or saves for you.",
  },
  steps: {
    date: {
      title: { ar: "حدّد تاريخ القيد", en: "Set the entry date" },
      body: {
        ar: "حدّد في حقل «التاريخ» تاريخ العملية نفسها؛ فالتاريخ يحدّد الفترة المالية التي ينتمي إليها القيد.",
        en: "Set Date to the date of the transaction itself; the date decides the fiscal period the entry belongs to.",
      },
    },
    description: {
      title: { ar: "اكتب البيان", en: "Write the description" },
      body: {
        ar: "اكتب في حقل «البيان» وصفاً مختصراً يوضح سبب تسجيل القيد، مثل «دفع إيجار المكتب عن شهر نوفمبر 2026». الحقل اختياري ويساعد المراجعين على تمييز العملية، ويمكنك تركه فارغاً والمتابعة. تكتمل الخطوة عند مغادرة الحقل.",
        en: "In Description write a short explanation of why the entry was recorded, for example “Office rent paid for November 2026”. The field is optional and helps reviewers identify the transaction; you can leave it blank and continue. The step completes when you leave the field.",
      },
    },
    account: {
      title: { ar: "اختر حساباً في سطور القيد", en: "Choose an account on an entry line" },
      body: {
        ar: "في «سطور القيد» اختر حساباً يقبل الترحيل لكل طرف من العملية. عند دفع إيجار المكتب نقداً، يُسجَّل المبلغ مديناً في حساب مصروف الإيجار لأن المصروف يزيد، ودائناً في حساب الصندوق لأن النقدية تنخفض.",
        en: "In the entry lines choose a postable account for each side of the transaction. When office rent is paid in cash, the amount is debited to Rent expenses because the expense increases, and credited to Cash because the cash balance decreases.",
      },
    },
    amount: {
      title: { ar: "أدخل مبلغاً موجباً في طرف واحد", en: "Enter a positive amount on one side" },
      body: {
        ar: "أدخل مبلغاً موجباً في «مدين» أو «دائن» في السطر، وليس في الاثنين معاً، ثم سجّل المبلغ نفسه في سطر الحساب الآخر. تكتمل الخطوة عند مغادرة حقل المبلغ بمبلغ مقروء وموجب.",
        en: "Enter a positive amount in Debit or Credit on the line, never in both, then enter the same amount on the other account’s line. The step completes when you leave the amount field with a readable, positive amount.",
      },
    },
    balance: {
      title: { ar: "قارن الفرق بين المدين والدائن", en: "Compare debits with credits" },
      body: {
        ar: "تابع «الفرق» أسفل سطور القيد؛ يتوازن القيد عندما يساوي مجموع المدين مجموع الدائن (الفرق صفر). يمكنك حفظ مسودة غير متوازنة إلى حين إضافة السطر الناقص، لكن لا يُقدَّم القيد قبل أن يتوازن؛ تخطَّ هذه الخطوة إن أردت ذلك. تظهر المقارنة للقيود التي تستخدم سطورها العملة الأساسية للشركة وحدها؛ فإن كان القيد بعملة أخرى فتخطَّ هذه الخطوة.",
        en: "Watch the Difference below the entry lines; the entry is balanced when total debits equal total credits (the difference is zero). You can save an unbalanced draft while you add a missing line, but the entry cannot be submitted until it balances; skip this step if you want to do that. The comparison is shown for entries whose lines all use the company’s base currency; for an entry in another currency, skip this step.",
      },
    },
    save: {
      title: { ar: "احفظ المسودة", en: "Save the draft" },
      body: {
        ar: "راجع التاريخ والبيان والحسابات، ثم اضغط «حفظ المسودة» بنفسك. لا تكتمل الخطوة إلا بعد أن يؤكد الخادم الحفظ، وإذا رُفض الحفظ تبقى الخطوة قائمة مع شرح للسبب. حفظ المسودة ليس تقديماً ولا اعتماداً ولا ترحيلاً.",
        en: "Review the date, description and accounts, then press Save draft yourself. The step completes only after the server confirms the save; if the save is refused the step stays with an explanation. Saving a draft is not submission, approval or posting.",
      },
    },
  },
};

/** One known validation outcome: what it means and how to correct it. Shown IN ADDITION to the operational message of the form, never instead of it; an unknown code gets no entry (the form's message stands alone). */
export interface Explanation { readonly meaning: Bi<string>; readonly fix: Bi<string> }
const E = (meaningAr: string, meaningEn: string, fixAr: string, fixEn: string): Explanation => ({ meaning: { ar: meaningAr, en: meaningEn }, fix: { ar: fixAr, en: fixEn } });

/** Keyed by the STABLE code of the event: client codes of the form's own checks (`journalAssist.ts`) and server error codes of the journal API (the `jrn.error.*` messages). */
export const JOURNAL_EXPLANATIONS: Readonly<Record<string, Explanation>> = {
  // ---- the form's own checks before anything is sent
  date_missing: E("لا يمكن حفظ قيد بلا تاريخ، لأن التاريخ يحدّد فترته المالية.", "An entry cannot be saved without a date, because the date decides its fiscal period.", "اختر تاريخ العملية في حقل «التاريخ».", "Choose the transaction date in Date."),
  branch_missing: E("يُسجَّل كل قيد على فرع.", "Every entry is recorded on a branch.", "اختر الفرع من حقل «الفرع».", "Choose the branch in Branch."),
  lines_min_two: E("يسجّل القيد طرفي العملية، لذلك يحتاج إلى سطرين على الأقل.", "An entry records both sides of a transaction, so it needs at least two lines.", "أضف سطراً للطرف المقابل.", "Add a line for the other side."),
  line_account_missing: E("لكل سطر في سطور القيد حساب يُسجَّل عليه المبلغ.", "Every entry line records its amount on an account.", "اختر حساباً لكل سطر.", "Choose an account on every line."),
  line_side_invalid: E("يحمل السطر مبلغاً في طرف واحد فقط: مدين أو دائن، ولا يخلو منهما.", "A line carries an amount on one side only: debit or credit, and never neither.", "أدخل المبلغ في «مدين» أو في «دائن» واترك الآخر فارغاً.", "Enter the amount in Debit or in Credit and leave the other empty."),
  amount_not_positive: E("المبلغ في القيد موجب دائماً؛ اتجاهه تحدده خانة المدين أو الدائن.", "An amount in an entry is always positive; its direction comes from the debit or credit column.", "أدخل مبلغاً أكبر من صفر.", "Enter an amount greater than zero."),
  amount_negative: E("لا تُكتب إشارة سالبة؛ اتجاه المبلغ تحدده خانة المدين أو الدائن.", "A negative sign is not entered; the direction comes from the debit or credit column.", "احذف الإشارة وضع المبلغ في الخانة الصحيحة.", "Remove the sign and put the amount in the right column."),
  amount_grouping: E("فواصل الآلاف في المبلغ غير مرتبة بصورة يمكن قراءتها بيقين.", "The thousands separators in the amount cannot be read with certainty.", "اكتب المبلغ بلا فواصل أو بفواصل ثلاثية منتظمة.", "Type the amount without separators, or with regular groups of three."),
  amount_too_precise: E("يقبل المبلغ عدداً محدداً من المنازل العشرية ولا يُقرَّب تلقائياً.", "The amount accepts a limited number of decimal places and is never rounded for you.", "احذف المنازل الزائدة بنفسك.", "Remove the extra decimal places yourself."),
  amount_too_large: E("المبلغ أكبر من الحد الأقصى المقبول.", "The amount is larger than the maximum accepted.", "تحقق من المبلغ وعدد أرقامه.", "Check the amount and its number of digits."),
  amount_invalid: E("تعذّرت قراءة المبلغ بيقين.", "The amount could not be read with certainty.", "اكتب أرقاماً فقط مع فاصلة عشرية واحدة عند الحاجة.", "Type digits only, with one decimal mark if needed."),
  // ---- answers of the journal API when a draft is saved. The API answers 400 `validation_failed` and names the problem in `fields[]`: the event code is the FIRST field code (`lines.accountId.required` style
  // for the codes whose meaning depends on the field). `rate_override_forbidden` (403) and `entry_not_draft` (409) arrive as top-level codes. The codes of the status-transition triggers
  // (entry_needs_two_lines, base_currency_mismatch, cost_center_required, cost_center_not_eligible) arrive only on submit, approve or post, outside this procedure, so they have NO entry here.
  "entryDate.required": E("لا يمكن حفظ قيد بلا تاريخ.", "An entry cannot be saved without a date.", "اختر تاريخ العملية في حقل «التاريخ».", "Choose the transaction date in Date."),
  "entryDate.out_of_range": E("تاريخ القيد خارج المدى المقبول (من سنة 2000 إلى 2100).", "The entry date is outside the accepted range (the years 2000 to 2100).", "صحّح السنة في حقل «التاريخ».", "Correct the year in Date."),
  "branchId.required": E("يُسجَّل كل قيد على فرع.", "Every entry is recorded on a branch.", "اختر الفرع من حقل «الفرع».", "Choose the branch in Branch."),
  "lines.required": E("يسجّل القيد طرفي العملية، فلا يُحفظ بلا سطور.", "An entry records both sides of a transaction, so it cannot be saved without lines.", "أضف سطرين في «سطور القيد».", "Add two lines in the entry lines."),
  "lines.too_many": E("عدد السطور في القيد تجاوز الحد المسموح.", "The entry has more lines than are allowed.", "قسّم العملية على أكثر من قيد.", "Split the transaction over more than one entry."),
  "lines.accountId.required": E("لكل سطر في سطور القيد حساب يُسجَّل عليه المبلغ.", "Every entry line records its amount on an account.", "اختر حساباً لكل سطر.", "Choose an account on every line."),
  "lines.debit.too_many_decimals": E("المبلغ فيه منازل عشرية أكثر مما تسمح به العملة، ولا يُقرَّب تلقائياً.", "The amount has more decimal places than the currency allows, and is never rounded for you.", "احذف المنازل الزائدة بنفسك.", "Remove the extra decimal places yourself."),
  "lines.credit.too_many_decimals": E("المبلغ فيه منازل عشرية أكثر مما تسمح به العملة، ولا يُقرَّب تلقائياً.", "The amount has more decimal places than the currency allows, and is never rounded for you.", "احذف المنازل الزائدة بنفسك.", "Remove the extra decimal places yourself."),
  "lines.debit.out_of_range": E("المبلغ أكبر من الحد الأقصى المقبول.", "The amount is larger than the maximum accepted.", "تحقق من المبلغ وعدد أرقامه.", "Check the amount and its number of digits."),
  "lines.credit.out_of_range": E("المبلغ أكبر من الحد الأقصى المقبول.", "The amount is larger than the maximum accepted.", "تحقق من المبلغ وعدد أرقامه.", "Check the amount and its number of digits."),
  account_not_found: E("الحساب المختار غير موجود في دليل حسابات الشركة.", "The chosen account is not in the company's chart of accounts.", "اختر الحساب من قائمة الحسابات.", "Choose the account from the account list."),
  account_not_postable: E("لا تُسجَّل المبالغ إلا على حسابات نشطة وقابلة للترحيل؛ أما الحساب الرئيسي فيجمع أرصدة الحسابات التابعة له.", "Amounts are recorded only on active, postable accounts; a group account only summarizes its child accounts.", "استبدل الحساب بحساب نشط يقبل الترحيل من قائمة الحسابات.", "Replace the account with an active postable account from the account list."),
  currency_not_enabled: E("يستخدم أحد السطور عملة غير مفعّلة للشركة.", "A line uses a currency that is not enabled for the company.", "اختر عملة مفعّلة لذلك السطر.", "Choose an enabled currency for that line."),
  currency_policy_violation: E("عملة أحد السطور لا توافق سياسة العملة في حسابه.", "The currency of a line does not match the currency policy of its account.", "استخدم العملة التي تسمح بها سياسة الحساب أو اختر حساباً آخر.", "Use the currency the account's policy allows, or choose another account."),
  branch_not_found: E("الفرع المختار غير موجود.", "The chosen branch does not exist.", "اختر فرعاً من القائمة.", "Choose a branch from the list."),
  branch_inactive: E("أحد الفروع المستخدمة في القيد موقوف.", "A branch used by the entry is inactive.", "اختر فرعاً نشطاً.", "Choose an active branch."),
  must_not_be_negative: E("لا تُكتب إشارة سالبة؛ اتجاه المبلغ تحدده خانة المدين أو الدائن.", "A negative sign is not entered; the direction comes from the debit or credit column.", "احذف الإشارة وضع المبلغ في الخانة الصحيحة.", "Remove the sign and put the amount in the right column."),
  debit_and_credit: E("يحمل السطر مبلغاً في طرف واحد فقط: مدين أو دائن.", "A line carries an amount on one side only: debit or credit.", "اترك أحد الحقلين فارغاً وأبقِ المبلغ في الآخر.", "Leave one of the two fields empty and keep the amount in the other."),
  amount_required: E("لكل سطر مبلغ في المدين أو في الدائن.", "Every line has an amount in Debit or in Credit.", "أدخل المبلغ في «مدين» أو «دائن».", "Enter the amount in Debit or Credit."),
  cost_center_not_allocatable: E("يُوزَّع المبلغ على مراكز التكلفة الفرعية النشطة فقط.", "An amount is distributed only to active, lowest-level cost centers.", "اختر مركز تكلفة فرعياً نشطاً.", "Choose an active lowest-level cost center."),
  cost_center_not_found: E("مركز التكلفة المختار غير موجود.", "The chosen cost center does not exist.", "اختر مركز تكلفة من القائمة.", "Choose a cost center from the list."),
  duplicate_cost_center: E("تكرّر مركز التكلفة نفسه في توزيع سطر واحد.", "The same cost center appears twice in the distribution of one line.", "اجمع التوزيع على المركز نفسه في صف واحد.", "Put the distribution for that cost center on one row."),
  allocation_sum_mismatch: E("مجموع التوزيع على مراكز التكلفة لا يساوي مبلغ السطر.", "The distribution over cost centers does not add up to the line amount.", "عدّل المبالغ حتى يساوي مجموعها مبلغ السطر تماماً.", "Adjust the amounts so they add up to the line amount exactly."),
  rate_override_forbidden: E("تجاوز سعر الصرف يتطلب صلاحية خاصة.", "Overriding an exchange rate requires a special permission.", "امسح سعر الصرف المُدخل أو اطلب ذلك ممن يملك الصلاحية.", "Clear the entered rate, or ask a user who holds the permission."),
  entry_not_draft: E("لا يُعدَّل إلا القيد في حالة مسودة؛ وقد تغيّرت حالة هذا القيد.", "Only a draft can be edited, and the status of this entry has changed.", "أعد تحميل القيد لتطّلع على حالته الحالية.", "Reload the entry to see its current status."),
};

/** Text of a procedure that ended without being finished or dismissed (`State.endReason`). */
export const END_TEXT: Readonly<Record<string, Bi<string>>> = {
  revision_conflict: { ar: "تغيّر هذا القيد في مكان آخر، فانتهى الإرشاد. أعدنا تحميل أحدث نسخة؛ يمكنك إعادة بدء الإرشاد.", en: "This entry was changed elsewhere, so the guide ended. The latest version was loaded; you can restart the guide." },
  status_not_applicable: { ar: "لم تعد حالة القيد مسودة، فانتهى الإرشاد؛ هذا الإجراء يخص المسودات.", en: "The entry is no longer a draft, so the guide ended; this procedure applies to drafts." },
  target_missing: { ar: "العنصر المطلوب غير ظاهر الآن، فانتهى الإرشاد.", en: "The control to point at is not visible, so the guide ended." },
  document_closed: { ar: "أُغلق القيد، فانتهى الإرشاد.", en: "The entry was closed, so the guide ended." },
  assistance_disabled: { ar: "عُطّلت المساعدة التفاعلية، فانتهى الإرشاد.", en: "Interactive assistance was turned off, so the guide ended." },
  scope_changed: { ar: "تغيّرت الشركة أو الجلسة، فانتهى الإرشاد.", en: "The company or session changed, so the guide ended." },
};
