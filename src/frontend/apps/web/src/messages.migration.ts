/**
 * Arabic and English texts of the refusal codes of the opening-balance migration analysis (Phase 3.27 M2a). The analysis is not wired to an endpoint yet; the texts exist so that
 * wiring it never falls back to a generic message. Merged into the main catalog by messages.ts. Technical identifiers (column names, codes) are never translated.
 */
export const migrationAr: Record<string, string> = {
  "error.account_unknown": "رمز الحساب غير موجود في دليل حسابات هذه الشركة.",
  "error.party_unknown": "رمز العميل أو المورد غير موجود في هذه الشركة.",
  "error.branch_unknown": "رمز الفرع غير موجود في هذه الشركة.",
  "error.item_unknown": "رمز المادة غير موجود في هذه الشركة.",
  "error.warehouse_unknown": "رمز المستودع غير موجود في هذه الشركة.",
  "error.unit_unknown": "رمز وحدة القياس غير موجود في هذه الشركة.",
  "error.inventory_account_mismatch": "حساب المخزون في السطر لا يطابق حساب المخزون المحدد للمادة، أو ليس للمادة حساب مخزون.",
  "error.timezone_unknown": "المنطقة الزمنية للشركة غير معروفة أو غير محددة؛ حدّدها قبل الفحص.",
  "error.analysis_empty": "لم يُقدَّم أي ملف للفحص.",
  "error.trial_balance_required": "ملف ميزان المراجعة الافتتاحي مطلوب عند فحص ملفات الذمم المدينة أو الذمم الدائنة أو المخزون.",
  "error.duplicate_file_in_analysis": "قُدّم الملف نفسه أكثر من مرة؛ لكل قالب ملفه الخاص.",
  "error.file_refused": "رُفض الملف دون تحديد السبب؛ راجع الملف وأعد المحاولة.",
};

export const migrationEn: Record<string, string> = {
  "error.account_unknown": "The account code does not exist in this company's chart of accounts.",
  "error.party_unknown": "The customer or supplier code does not exist in this company.",
  "error.branch_unknown": "The branch code does not exist in this company.",
  "error.item_unknown": "The item code does not exist in this company.",
  "error.warehouse_unknown": "The warehouse code does not exist in this company.",
  "error.unit_unknown": "The unit of measure code does not exist in this company.",
  "error.inventory_account_mismatch": "The inventory account on the line does not match the item's inventory account, or the item has none.",
  "error.timezone_unknown": "The company time zone is unknown or not set; set it before the analysis.",
  "error.analysis_empty": "No file was supplied for analysis.",
  "error.trial_balance_required": "The opening trial balance file is required when receivables, payables or stock files are analysed.",
  "error.duplicate_file_in_analysis": "The same file was supplied more than once; each template needs its own file.",
  "error.file_refused": "The file was refused without a specific reason; check the file and try again.",
};
