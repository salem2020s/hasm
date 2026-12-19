const KNOWN = new Set(["draft", "pending_approval", "approved", "posted", "reversed", "cancelled"]);

/** Localized journal status; a status this client does not know shows a neutral localized label instead of the raw key (QA-024 follow-up). */
export function journalStatusLabel(t: (key: string) => string, status: string): string {
  return KNOWN.has(status) ? t(`jrn.status.${status}`) : t("u19acct.status_unknown");
}
