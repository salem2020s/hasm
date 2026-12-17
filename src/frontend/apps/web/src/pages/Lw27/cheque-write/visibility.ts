import { availableTargets } from "./targets";

/**
 * C5 WP-C5-2 (CLEARANCE-C5 sections 4.1 and 4.3): presentation-only visibility of the two actions. Fail closed: no information, no action. The server re-checks every call.
 */
export interface RegisterVisibilityInput {
  /** Branch ids where the caller holds `company.cheques.register` (from the permission context), or null when unknown. */
  readonly registerBranchIds: readonly string[] | null | undefined;
}
/** Register is offered only when at least one branch is selectable. An absent or empty list hides it (the panel's own `noBranch` text is for the case where the panel is already open). */
export function canShowRegister(i: RegisterVisibilityInput): boolean {
  return Array.isArray(i.registerBranchIds) && i.registerBranchIds.length > 0;
}

export interface ChangeStatusVisibilityInput {
  /** The caller may transition on the cheque's branch (permission context), or null when unknown. */
  readonly canTransition: boolean | null | undefined;
  /** The allowed target states served for THIS cheque (R-C5-1), or null/undefined when the server serves none. */
  readonly serverAllowed: readonly string[] | null | undefined;
}
/** Change status is offered only with the permission AND at least one server-allowed target after filtering; an absent or empty server list gives no action (never a default list). */
export function canShowChangeStatus(i: ChangeStatusVisibilityInput): boolean {
  return i.canTransition === true && availableTargets(i.serverAllowed).length > 0;
}
