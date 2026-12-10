// Purchase accounting mapping (Phase 3.15 S4a, D-313 Q-P1 A). Merged into the catalog by messages.ts. The refusals of the service as scoped keys `pm.error.<code>`: there is no route and no screen yet (a later slice); the texts exist now so
// that no refusal falls back to a generic text and the error-code parity test (D-310) holds. Codes shared with the commercial accounting mapping (draft, revision, approver and account refusals) keep their `ca.error.*` texts.
// Keys are unique across every module (messagesUnique.test.ts).
export const purchaseMappingAr: Record<string, string> = {
  "pm.error.purchase_mapping_not_configured": "لا يوجد ربط محاسبي معتمد للمشتريات للشركة بعد؛ لا يُفترض أي حساب.",
  "pm.error.account_is_inventory": "الحساب هو حساب مخزون؛ لا يصلح لهذا الدور.",
  "pm.error.account_is_cash_bank": "الحساب مرتبط بصندوق أو حساب بنكي؛ لا يصلح لهذا الدور.",
  "pm.error.account_is_party_control": "الحساب هو حساب مراقبة لعميل أو مورّد؛ لا يصلح لهذا الدور.",
  "pm.error.tax_not_active": "الضريبة غير نشطة.",
  "pm.error.input_tax_account_required": "الضريبة القابلة للاسترداد بالكامل تتطلب حساب ضريبة المدخلات.",
  "pm.error.input_tax_account_not_allowed": "الضريبة الصفرية أو المعفاة لا تستخدم حساب ضريبة المدخلات.",
  "pm.error.invalid_recoverability": "قيمة قابلية الاسترداد غير صالحة.",
  "pm.error.tax_recoverability_not_supported": "الضريبة غير القابلة للاسترداد أو القابلة للاسترداد جزئياً غير مدعومة بعد؛ تُرفض حتى يُعتمد نموذج الاسترداد.",
  "pm.error.purchase_mapping_account_invalid": "حساب الربط المحاسبي للمشتريات لم يعد صالحاً (غير موجود، أو مجموعة غير قابلة للترحيل، أو غير نشط، أو بعملة غير العملة الأساسية، أو أصبح حساب مخزون أو صندوق أو مراقبة)؛ يُرفض الترحيل.",
  "pm.error.purchase_return_clearing_not_configured": "لا يحدد الربط المحاسبي المعتمد للمشتريات حساب تسوية المرتجعات؛ يُرفض مرتجع المشتريات.",
  "pm.error.purchase_mapping_version_changed": "تغيّر إصدار الربط المحاسبي للمشتريات عن الإصدار المعتمد للمستند؛ يُرفض الترحيل.",
  "pm.error.purchase_posting_variant_unsupported": "هذا النوع من ترحيل المشتريات غير مدعوم؛ يُرفض دون أي أثر.",
};

export const purchaseMappingEn: Record<string, string> = {
  "pm.error.purchase_mapping_not_configured": "The company has no approved purchase accounting mapping yet; no account is assumed.",
  "pm.error.account_is_inventory": "The account is an inventory account; it cannot be used for this role.",
  "pm.error.account_is_cash_bank": "The account is bound to a cash or bank account; it cannot be used for this role.",
  "pm.error.account_is_party_control": "The account is the control account of a customer or supplier; it cannot be used for this role.",
  "pm.error.tax_not_active": "The tax is not active.",
  "pm.error.input_tax_account_required": "A fully recoverable tax needs an input tax account.",
  "pm.error.input_tax_account_not_allowed": "A zero-rated or exempt tax does not use an input tax account.",
  "pm.error.invalid_recoverability": "The recoverability value is not valid.",
  "pm.error.tax_recoverability_not_supported": "Non-recoverable and partly recoverable tax is not supported yet; it is refused until a recoverability model is approved.",
  "pm.error.purchase_mapping_account_invalid": "The account of the purchase accounting mapping is no longer valid (missing, a non-postable group, inactive, limited to a foreign currency, or now an inventory, cash or control account); posting is refused.",
  "pm.error.purchase_return_clearing_not_configured": "The approved purchase accounting mapping names no return clearing account; the purchase return is refused.",
  "pm.error.purchase_mapping_version_changed": "The purchase accounting mapping version differs from the one the document was approved against; posting is refused.",
  "pm.error.purchase_posting_variant_unsupported": "This kind of purchase posting is not supported; it is refused with no effect.",
};
