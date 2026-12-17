import { applyNumerals, type DisplayFormat } from "../../../format";
import type { AllocationRecord, AllocationReadState } from "../../../../../../packages/api-client/src/lw/allocationRead";

/**
 * C4 WP-C4-2 (docs/evidence/design/CLEARANCE-C4-*.md section 6, DS-17 sections 2, 4, 8): pure helpers of the allocation panel. No JSX, no request, no money arithmetic. The tab is
 * not mounted anywhere (ship gate D-1): these helpers only fix the rules so the later component is a thin shell.
 */

/** `counterpartOf`: the OTHER side of a record seen from the open document (DS-17 section 2). When the open document is the TARGET the counterpart is the voucher or source document; otherwise it is the target document. */
export type Counterpart =
  | { readonly kind: "voucher"; readonly id: string }
  | { readonly kind: "document"; readonly id: string }
  | { readonly kind: "none" };
export function counterpartOf(record: Pick<AllocationRecord, "voucherId" | "sourceDocumentId" | "targetDocumentId">, documentId: string): Counterpart {
  const same = (a: string, b: string): boolean => a.toLowerCase() === b.toLowerCase();
  if (same(record.targetDocumentId, documentId)) {
    if (record.voucherId) return { kind: "voucher", id: record.voucherId };
    if (record.sourceDocumentId) return { kind: "document", id: record.sourceDocumentId };
    return { kind: "none" };
  }
  return { kind: "document", id: record.targetDocumentId };
}

/** DS-17 decision 3 and clearance D-1/D-4: the tab exists only for a SAVED document the SERVER says is allocatable and the caller may view; every other combination (including unknown) hides it. */
export function canShowAllocationsTab(i: { saved: boolean | null | undefined; allocatable: boolean | null | undefined; canView: boolean | null | undefined }): boolean {
  return i.saved === true && i.allocatable === true && i.canView === true;
}

/** Lazy loading (H1): no request before the tab is first activated, then one; a later activation never reloads by itself (refresh is explicit). */
export interface PanelLoad { readonly activated: boolean; readonly requested: boolean }
export const initialLoad: PanelLoad = { activated: false, requested: false };
export function onActive(s: PanelLoad, active: boolean): { state: PanelLoad; fetch: boolean } {
  if (!active) return { state: s, fetch: false };
  if (s.requested) return { state: { ...s, activated: true }, fetch: false };
  return { state: { activated: true, requested: true }, fetch: true };
}
/** Explicit refresh: allowed only after the first activation. */
export const onRefresh = (s: PanelLoad): { state: PanelLoad; fetch: boolean } => (s.activated ? { state: { ...s, requested: true }, fetch: true } : { state: s, fetch: false });
/** A different document starts over (no data of the previous document is kept). */
export const onDocumentChange = (): PanelLoad => initialLoad;

/** The text the panel shows for a read result (H5, H7). `rows` states carry no count of hidden items. */
export type PanelView =
  | { readonly kind: "loading" }
  | { readonly kind: "empty"; readonly partialScope: boolean }
  | { readonly kind: "rows"; readonly partialScope: boolean; readonly rows: readonly AllocationRecord[] }
  | { readonly kind: "failed"; readonly state: AllocationReadState };
export function viewOf(result: { partialScope: boolean; allocations: readonly AllocationRecord[] } | AllocationReadState | null): PanelView {
  if (result === null) return { kind: "loading" };
  if ("kind" in result) return { kind: "failed", state: result };
  return result.allocations.length === 0 ? { kind: "empty", partialScope: result.partialScope } : { kind: "rows", partialScope: result.partialScope, rows: result.allocations };
}
/** The one partial-scope notice key (existing `lwb1.alloc.partial`); null when the scope is complete. No hidden count exists to show. */
export const partialNoticeKey = (v: PanelView): string | null => ((v.kind === "empty" || v.kind === "rows") && v.partialScope ? "lwb1.alloc.partial" : null);

/** Catalogue key per failed state (the keys are DRAFTED in the clearance section 5 and not yet in the shell catalogue: held merge). */
export function failureKey(s: AllocationReadState): string {
  switch (s.kind) {
    case "session": return "error.session_expired";
    case "denied": return "lwb1.alloc.error.forbidden";
    case "not_available": return "lwb1.alloc.error.not_found";
    case "voucher_party_missing": return "lwb1.alloc.error.allocation_voucher_party_missing";
    case "validation": return "lwb1.alloc.error.validation_failed";
    case "gated": return "lwb1.alloc.gated";
    case "error": return "error.generic";
  }
}

/** H6: amounts are shown from the SERVER string with only the digits localised; nothing is parsed, rounded or summed. The digit set follows the company display format (`numeralSystem`, via `applyNumerals`), never the UI language; `.` is kept. */
export function displayDigits(amount: string, format: Pick<DisplayFormat, "numeralSystem">): string {
  return applyNumerals(amount, format);
}

/** H8: the only actions the read-only panel may offer. */
export const PANEL_ACTIONS = ["refresh", "details", "close"] as const;
