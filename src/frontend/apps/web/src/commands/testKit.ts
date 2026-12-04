import type { CommandContext, CommandPorts } from "./types";

export interface CtxOptions {
  perms?: readonly string[]; anyScope?: readonly string[]; admin?: boolean; signedIn?: boolean; locked?: boolean; epoch?: number;
  companyId?: string | null; period?: string | null; route?: string; caps?: readonly string[]; dirty?: boolean;
}

/** Test helper: an explicit context from plain lists (no React, no auth provider). */
export function makeCtx(o: CtxOptions = {}): CommandContext {
  const perms = new Set(o.perms ?? []);
  const scope = new Set([...(o.perms ?? []), ...(o.anyScope ?? [])]);
  return {
    session: { signedIn: o.signedIn ?? true, locked: o.locked ?? false, isIdentityAdministrator: o.admin ?? false, epoch: o.epoch ?? 1 },
    permissions: { can: (p) => perms.has(p), canAny: (p) => scope.has(p) },
    company: { id: o.companyId === undefined ? "c1" : o.companyId, fiscalPeriodId: o.period ?? null },
    screen: { route: o.route ?? "/", capabilities: new Set(o.caps ?? []), dirty: o.dirty ?? false },
  };
}

export type GuardMode = "now" | "defer" | "never";

/** Test helper: recording ports. `defer` keeps the guarded action until `release()` (the user chose Discard later). */
export function makePorts(mode: GuardMode = "now", view: Partial<Record<"calculator" | "info" | "learning" | "status" | "preferences", () => void>> | undefined = undefined) {
  const navigated: unknown[][] = [];
  const pending: Array<() => void> = [];
  let guardCalls = 0;
  const ports: CommandPorts = {
    navigate: (...args: unknown[]) => { navigated.push(args); },
    guard: (action) => { guardCalls++; if (mode === "now") action(); else if (mode === "defer") pending.push(action); },
    ...(view ? { view } : {}),
  };
  return { ports, navigated, release: () => pending.splice(0).forEach((a) => a()), guardCalls: () => guardCalls };
}
