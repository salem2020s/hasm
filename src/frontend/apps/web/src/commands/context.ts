import { screenCapabilities } from "./screenBinding";
import type { CommandContext } from "./types";

/** The subset of `useAuth()` (auth.tsx) a command context is built from: the existing session and permission state, nothing new. */
export interface AuthLike {
  phase: string;
  user: { isIdentityAdministrator?: boolean } | null;
  companyId: string | null;
  locked: boolean;
  shellEpoch: number;
  can(permission: string): boolean;
  canAny(permission: string): boolean;
}

/** Pure builder; the caller (a later presenter slice) passes the active screen facts. The fiscal period comes from the screen/status state, never from a command. */
export function commandContextFromAuth(
  auth: AuthLike,
  screen: { route: string; capabilities?: Iterable<string>; dirty?: boolean; fiscalPeriodId?: string | null },
): CommandContext {
  return {
    session: { signedIn: auth.phase === "ready" && auth.user !== null, locked: auth.locked, isIdentityAdministrator: auth.user?.isIdentityAdministrator === true, epoch: auth.shellEpoch },
    permissions: { can: (p) => auth.can(p), canAny: (p) => auth.canAny(p) },
    company: { id: auth.companyId, fiscalPeriodId: screen.fiscalPeriodId ?? null },
    screen: { route: screen.route, capabilities: new Set([...(screen.capabilities ?? []), ...screenCapabilities()]), dirty: screen.dirty === true },
  };
}
