// Cheque register and receivables read surface (Phase 3.19 and 3.17 read slices, docs/api-contracts/cheques-receivables-read.md). Merged into the catalog by messages.ts.
// Only the refusals that the new read routes can return and that had no client text. Keys are unique across every module.
export const chequesReceivablesAr: Record<string, string> = {
  "cr.error.cheque_not_found": "الشيك غير موجود.",
  "cr.error.ageing_buckets_invalid": "حدود شرائح أعمار الديون غير صالحة؛ يجب أن تكون أعداد أيام موجبة ومتزايدة (12 حداً كحد أقصى).",
};

export const chequesReceivablesEn: Record<string, string> = {
  "cr.error.cheque_not_found": "The cheque was not found.",
  "cr.error.ageing_buckets_invalid": "The ageing bucket bounds are not valid; they must be strictly ascending positive day counts (at most 12).",
};
