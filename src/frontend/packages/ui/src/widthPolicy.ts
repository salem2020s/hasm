/**
 * Workspace width policy (design-fidelity remediation RM-3; owner decision D-447; DECISIONS D-449).
 *
 * Every screen declares ONE policy; the shell publishes it as `data-width-policy` on the content region and `app.css` sizes the region from it:
 *  - operational: no cap. Journal entries, commercial documents, inventory, accounting tables and reports use the whole available workspace.
 *  - bounded: `--content-max-bounded` (72rem), centred. Settings, policies and simple forms keep their look. This is also the fail-safe for anything unclassified.
 *  - reading: `--content-max-reading`, centred. Prose.
 * Form inputs never stretch with the region: field widths come from the size roles (`fieldSizing.ts`, `.fields` track maximum).
 */
export type WidthPolicy = "operational" | "bounded" | "reading";

export const WIDTH_POLICIES: readonly WidthPolicy[] = ["operational", "bounded", "reading"];

/** What an unclassified or unknown screen gets: no surprise stretching. */
export const DEFAULT_WIDTH_POLICY: WidthPolicy = "bounded";

/** The one resolver: anything that is not a known policy is `bounded`. */
export function resolveWidthPolicy(declared: string | null | undefined): WidthPolicy {
  return (WIDTH_POLICIES as readonly string[]).includes(declared ?? "") ? (declared as WidthPolicy) : DEFAULT_WIDTH_POLICY;
}

/** Attribute for the content region of the shell. */
export function widthPolicyAttrs(declared: string | null | undefined): { "data-width-policy": WidthPolicy } {
  return { "data-width-policy": resolveWidthPolicy(declared) };
}
