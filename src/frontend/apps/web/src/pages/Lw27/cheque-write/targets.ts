/**
 * C5 WP-C5-2 (CLEARANCE-C5 section 4.3, ship gate G-C / request R-C5-1): the target states of a status change come FROM THE SERVER per cheque; the client never infers them and embeds NO
 * state table. This helper only removes what the form must never offer (`endorsed`: refused by the server from every state) and keeps the server's order, once each.
 */
export const NEVER_OFFERED: ReadonlySet<string> = new Set(["endorsed"]);
/** The six reachable state names the transition body may carry (`StateName` minus `endorsed`): a shape guard for the payload, not a transition rule. */
export const REACHABLE_STATE_NAMES = ["portfolio", "deposited", "under_collection", "collected", "returned", "cancelled"] as const;

export function availableTargets(serverAllowed: readonly string[] | null | undefined): string[] {
  if (!Array.isArray(serverAllowed)) return [];
  const seen = new Set<string>();
  const out: string[] = [];
  for (const s of serverAllowed) {
    if (typeof s !== "string" || s === "" || NEVER_OFFERED.has(s) || seen.has(s)) continue;
    seen.add(s);
    out.push(s);
  }
  return out;
}
