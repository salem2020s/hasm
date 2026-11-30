type T = (key: string, params?: Record<string, string | number>) => string;
type TP = (key: string, count: number, params?: Record<string, string | number>) => string;

/**
 * Presentation of the stored, English journal event detail (the audit evidence stays exactly as written on the server; QA-12).
 * The server's generated details have a fixed grammar; each is mapped to message keys here, so the text follows the current language and its plural rules.
 * User-entered text (a rejection comment) and document numbers are shown as stored and never translated. An unrecognised detail is shown as stored.
 */
export function journalEventDetail(kind: string, detail: string | null | undefined, t: T, tp: TP): string {
  if (!detail) return "";
  let m: RegExpMatchArray | null;
  switch (kind) {
    case "Created": case "Updated": case "AdjustingDrafted":
      if ((m = detail.match(/^(\d+) lines$/))) return tp("jrn.detail.lines", Number(m[1]));
      break;
    case "Submitted":
      if (detail === "approved: no approval required") return t("jrn.detail.approved_none");
      if ((m = detail.match(/^approvals required: (\d+)(?: in (\d+) ordered stages)?$/)))
        return [tp("jrn.detail.approvals_required", Number(m[1])), m[2] ? tp("jrn.detail.stages", Number(m[2])) : ""].filter(Boolean).join(t("list.separator"));
      break;
    case "ReturnedToDraft": if (detail === "withdrawn") return t("jrn.detail.withdrawn"); break;
    case "ReversalDrafted": if ((m = detail.match(/^reverses (.+)$/))) return t("jrn.detail.reverses", { number: m[1] }); break;
    case "DecisionRecorded": if (detail === "approve" || detail === "reject") return t(`jrn.detail.${detail}`); break;
    case "Approved": if (detail === "required approvals complete") return t("jrn.detail.approvals_complete"); break;
    default: break;
  }
  return detail;
}
