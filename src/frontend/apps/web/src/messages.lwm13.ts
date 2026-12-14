// Server refusal texts of the LW-M13 purchase and sales document endpoints (header and price routes). Merged into the catalog by messages.ts.
export const lwm13Ar: Record<string, string> = {
  "error.purchase_document_not_found": "مستند الشراء غير موجود.",
  "error.purchase_header_required": "يجب حفظ رأس مستند الشراء قبل تحديد الأسعار.",
  "error.purchase_type_not_registered": "نوع مستند الشراء هذا غير مفعّل.",
  "error.lines_mismatch": "بنود الأسعار لا تطابق بنود المستند. حدّث الصفحة وأعد المحاولة.",
  "error.sales_document_not_found": "مستند البيع غير موجود.",
  "error.sales_type_not_registered": "نوع مستند البيع هذا غير مفعّل.",
  "error.representative_inactive_or_unknown": "المندوب المحدد غير معروف أو غير نشط.",
};

export const lwm13En: Record<string, string> = {
  "error.purchase_document_not_found": "The purchase document was not found.",
  "error.purchase_header_required": "Save the purchase document header before setting prices.",
  "error.purchase_type_not_registered": "This purchase document type is not enabled.",
  "error.lines_mismatch": "The price lines do not match the document lines. Refresh the page and try again.",
  "error.sales_document_not_found": "The sales document was not found.",
  "error.sales_type_not_registered": "This sales document type is not enabled.",
  "error.representative_inactive_or_unknown": "The selected sales representative is unknown or inactive.",
};
