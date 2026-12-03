import { useAuth } from "./auth";

/**
 * The ONLY view of the session that assistance code (`src/learning/**`) may use (slice 7a-1, review 427-2 M5). The full `useAuth()` value carries the API client (`api`), `attachUnsaved`
 * (the unsaved-changes safeguard), `discardLocked`, login/company/session functions and more: none of that may be reachable from guidance. This adapter exposes permission checks and the
 * signed-in identity only, as a fresh frozen object of plain values and closures; it holds no reference to the auth value itself. Lives OUTSIDE `src/learning` and is allowlisted by exact name
 * in `test-support/assistantPurity.ts`.
 */
export interface ReadOnlyAuth {
  can(permission: string): boolean;
  canAny(permission: string): boolean;
  readonly user: { readonly id: string; readonly displayName: string } | null;
  readonly companyId: string | null;
}

export function useReadOnlyAuth(): ReadOnlyAuth {
  const a = useAuth();
  const can = a.can, canAny = a.canAny;
  return Object.freeze({
    can: (p: string) => can(p),
    canAny: (p: string) => canAny(p),
    user: a.user ? Object.freeze({ id: a.user.id, displayName: a.user.displayName }) : null,
    companyId: a.companyId,
  });
}
