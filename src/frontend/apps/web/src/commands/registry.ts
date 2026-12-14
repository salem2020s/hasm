import type { CommandAccess, CommandContext, CommandDefinition, CommandListing, CommandMenu, CommandResult, ExecuteOptions, CommandPorts, ViewAction } from "./types";

/** Arabic and English message catalogs (the shape of `catalog` in messages.ts); injected so this module stays pure and testable. */
export interface CommandCatalogs { readonly ar: Readonly<Record<string, string>>; readonly en: Readonly<Record<string, string>> }

export interface CommandRegistry {
  readonly commands: readonly CommandDefinition[];
  get(id: string): CommandDefinition | undefined;
}

/** A registration mistake (a programming error, never an expected refusal): thrown while the registry is built so a bad command can never ship silently. */
export class CommandRegistryError extends Error {
  constructor(message: string) { super(message); this.name = "CommandRegistryError"; }
}

export const COMMAND_MENUS: readonly CommandMenu[] = ["file", "go", "view"];
/** Message key of each menu's name. `view.menu` already exists; `cmd.menu.go` is neutral data PR 466's Go menu can adopt later. */
export const MENU_LABEL_KEYS: Readonly<Record<CommandMenu, string>> = { file: "cmd.menu.file", go: "cmd.menu.go", view: "view.menu" };
export const VIEW_ACTIONS: readonly ViewAction[] = ["calculator", "info", "learning", "status", "preferences", "refresh", "create"];

/** Localized explanation shown for each refusal or disabled reason. None names the command or any record. */
export const REASON_MESSAGE_KEYS = {
  "unknown-command": "cmd.reason.unknown",
  "unavailable": "cmd.reason.unavailable",
  "no-handler": "cmd.reason.unavailable",
  "context-changed": "cmd.reason.context_changed",
  "session-locked": "cmd.reason.locked",
  "not-authorized": "cmd.reason.not_authorized",
  "unsaved-pending": "cmd.reason.guard_pending",
} as const;

const ID_PATTERN = /^[a-z][a-z0-9]*(\.[a-z][a-z0-9-]*)+$/;
const norm = (s: string) => s.normalize("NFC").trim().toLocaleLowerCase();

function validateAccess(id: string, a: CommandAccess): void {
  const bad = (m: string) => new CommandRegistryError(`${id}: ${m}`);
  if (a.permission !== undefined && !a.permission.trim()) throw bad("empty permission");
  if (a.anyScope !== undefined && !a.anyScope.trim()) throw bad("empty anyScope");
  if (a.anyOf !== undefined && (a.anyOf.length === 0 || a.anyOf.some((p) => !p.trim()))) throw bad("anyOf must list at least one permission");
}

/** Builds the registry and validates everything that can be checked statically: ids, menus, order, effects, access rules, catalog keys in both languages and label uniqueness per menu and language. */
export function createCommandRegistry(defs: readonly CommandDefinition[], catalogs: CommandCatalogs): CommandRegistry {
  const byId = new Map<string, CommandDefinition>();
  const orders = new Set<string>();
  const labels = new Set<string>();
  const need = (id: string, key: string, what: string) => {
    for (const lang of ["ar", "en"] as const) if (!catalogs[lang][key]?.trim()) throw new CommandRegistryError(`${id}: ${what} key "${key}" is missing or empty in ${lang}`);
  };
  for (const menu of COMMAND_MENUS) need(`menu.${menu}`, MENU_LABEL_KEYS[menu], "menu label");
  for (const key of new Set(Object.values(REASON_MESSAGE_KEYS))) need("reason", key, "reason message");

  for (const def of defs) {
    const bad = (m: string) => new CommandRegistryError(`${def.id}: ${m}`);
    if (typeof def.id !== "string" || !ID_PATTERN.test(def.id)) throw new CommandRegistryError(`invalid command id "${String(def.id)}"`);
    if (byId.has(def.id)) throw bad("duplicate command id");
    if (!COMMAND_MENUS.includes(def.menu)) throw bad(`unknown menu "${String(def.menu)}"`);
    if (!Number.isInteger(def.order) || def.order < 0) throw bad("order must be a non-negative integer");
    if (orders.has(`${def.menu}:${def.order}`)) throw bad(`order ${def.order} is already used in menu ${def.menu}`);
    validateAccess(def.id, def.access);
    const e = def.effect as { type?: string; path?: string; action?: string } | undefined;
    if (e?.type === "navigate") {
      // Navigation never carries state: no query, fragment or other scheme, so a command cannot smuggle a company, date, period or revision into a screen.
      if (typeof e.path !== "string" || !/^\/[A-Za-z0-9/_-]*$/.test(e.path) || e.path.includes("//")) throw bad(`navigation path "${String(e.path)}" must be a plain route path`);
    } else if (e?.type === "view") {
      if (!VIEW_ACTIONS.includes(e.action as ViewAction)) throw bad(`unknown view action "${String(e.action)}"`);
    } else throw bad(`unsupported effect "${String(e?.type)}" (only navigation and View commands exist in this slice)`);
    if (def.requiresCapability !== undefined && !def.requiresCapability.trim()) throw bad("empty requiresCapability");

    need(def.id, def.labelKey, "label");
    for (const lang of ["ar", "en"] as const) {
      const k = `${def.menu}|${lang}|${norm(catalogs[lang][def.labelKey]!)}`;
      if (labels.has(k)) throw bad(`label "${catalogs[lang][def.labelKey]}" is already used in menu ${def.menu} (${lang})`);
      labels.add(k);
    }
    const seen = new Set<string>();
    for (const a of def.aliasKeys ?? []) {
      if (seen.has(a) || a === def.labelKey) throw bad(`alias key "${a}" repeats`);
      seen.add(a);
      need(def.id, a, "alias");
    }
    // Frozen deep copies: mutating the caller's objects afterwards cannot change what was validated.
    const access = Object.freeze({ ...def.access, ...(def.access.anyOf ? { anyOf: Object.freeze([...def.access.anyOf]) } : {}) });
    byId.set(def.id, Object.freeze({
      ...def, access, effect: Object.freeze({ ...def.effect }) as CommandDefinition["effect"],
      ...(def.aliasKeys ? { aliasKeys: Object.freeze([...def.aliasKeys]) } : {}),
    }));
    orders.add(`${def.menu}:${def.order}`);
  }
  const commands = Object.freeze([...byId.values()]);
  return { commands, get: (id) => byId.get(id) };
}

/** The route-table gate (App.tsx) as data: every present condition must hold. Display gate only; the server decides every request. */
export function isAccessGranted(access: CommandAccess, ctx: CommandContext): boolean {
  const { permissions, session } = ctx;
  if (access.permission !== undefined && !permissions.can(access.permission)) return false;
  if (access.anyOf !== undefined && !access.anyOf.some((p) => permissions.can(p))) return false;
  if (access.anyScope !== undefined && !permissions.canAny(access.anyScope)) return false;
  if (access.centralAdmin && !session.isIdentityAdministrator) return false;
  return true;
}

export type Evaluation =
  | { readonly state: "hidden"; readonly reason: "not-authorized" | "session-locked" }
  | { readonly state: "unavailable" }
  | { readonly state: "available" };

/** One decision used by every surface: hidden (not authorized or shell locked), listed but unavailable, or available. Pure. */
export function evaluateCommand(def: CommandDefinition, ctx: CommandContext): Evaluation {
  if (ctx.session.locked) return { state: "hidden", reason: "session-locked" };
  if (!ctx.session.signedIn || !isAccessGranted(def.access, ctx)) return { state: "hidden", reason: "not-authorized" };
  if (def.requiresCapability !== undefined && !ctx.screen.capabilities.has(def.requiresCapability)) return { state: "unavailable" };
  if (def.isAvailable && !def.isAvailable(ctx)) return { state: "unavailable" };
  return { state: "available" };
}

/** The commands this user may see, in menu order. Unauthorized commands are absent; a locked shell lists nothing. Optionally one menu only. */
export function listCommands(registry: CommandRegistry, ctx: CommandContext, menu?: CommandMenu): CommandListing[] {
  const out: CommandListing[] = [];
  for (const def of registry.commands) {
    if (menu !== undefined && def.menu !== menu) continue;
    const ev = evaluateCommand(def, ctx);
    if (ev.state === "hidden") continue;
    out.push({
      id: def.id, menu: def.menu, order: def.order, labelKey: def.labelKey, aliasKeys: def.aliasKeys ?? [],
      available: ev.state === "available", unavailableMessageKey: ev.state === "available" ? null : REASON_MESSAGE_KEYS.unavailable,
    });
  }
  const rank = (m: CommandMenu) => COMMAND_MENUS.indexOf(m);
  return out.sort((a, b) => rank(a.menu) - rank(b.menu) || a.order - b.order);
}

type Refusal = Exclude<CommandResult, { kind: "executed" }>;
const stale = (id: string, reason: Extract<Refusal, { kind: "refused-stale" }>["reason"]): Refusal => ({ kind: "refused-stale", id, reason, messageKey: REASON_MESSAGE_KEYS[reason] });
const denied = (id: string): Refusal => ({ kind: "refused-permission", id, reason: "not-authorized", messageKey: REASON_MESSAGE_KEYS["not-authorized"] });

/** The refusal for the current context, or null when the command may run. Order: locked, not signed in, other company or shell instance, permission, availability. */
function refusalFor(def: CommandDefinition, ctx: CommandContext, presentedFor: ExecuteOptions["presentedFor"]): Refusal | null {
  if (ctx.session.locked) return stale(def.id, "session-locked");
  if (!ctx.session.signedIn) return denied(def.id);
  if (presentedFor && (presentedFor.companyId !== ctx.company.id || presentedFor.epoch !== ctx.session.epoch)) return stale(def.id, "context-changed");
  if (def.effect.type === "view" && (def.effect.action === "refresh" || def.effect.action === "create") && presentedFor?.route !== undefined && presentedFor.route !== ctx.screen.route) return stale(def.id, "context-changed");
  const ev = evaluateCommand(def, ctx);
  if (ev.state === "hidden") return ev.reason === "session-locked" ? stale(def.id, "session-locked") : denied(def.id);
  return ev.state === "unavailable" ? stale(def.id, "unavailable") : null;
}

/**
 * Runs a command through the EXISTING handlers only. Expected refusals are returned as values (never thrown):
 * refused-stale (unknown, no longer available, other company or shell instance, locked, no handler), refused-permission (not authorized now), refused-guard
 * (the unsaved-changes guard asked the user first; nothing has run yet). Navigation always goes through `ports.guard`; if the guard defers the action the
 * decision is re-made against `options.recheck()` when it finally runs and reported through `options.onDeferred` (both required for the late run; otherwise it refuses as context-changed and never navigates). The command never receives, changes or
 * discards a document's company, date, period, revision or posting scope: its effect is a plain path or a View toggle.
 */
export function executeCommand(registry: CommandRegistry, id: string, ctx: CommandContext, ports: CommandPorts, options: ExecuteOptions = {}): CommandResult {
  const def = registry.get(id);
  if (!def) return stale(id, "unknown-command");
  // The context the command was offered in defaults to the one it is invoked in, so a deferred (Stay/Discard) decision always compares with the company and shell instance of the invocation (R5-2b).
  const presentedFor = options.presentedFor ?? { companyId: ctx.company.id, epoch: ctx.session.epoch };
  const first = refusalFor(def, ctx, presentedFor);
  if (first) return first;

  if (def.effect.type === "view") {
    const run = ports.view?.[def.effect.action];
    if (!run) return stale(def.id, "no-handler");
    run();
    return { kind: "executed", id: def.id };
  }

  const path = def.effect.path;
  let immediate = true;
  const box: { result: CommandResult | null } = { result: null };
  let used = false;
  ports.guard(() => {
    if (used) return;
    used = true;
    if (immediate) { ports.navigate(path); box.result = { kind: "executed", id: def.id }; return; }
    // The user decided later: decide again on what is true NOW (fail closed). Without a way to read the current context, or without a way to report the
    // outcome, nothing may run (a snapshot taken before the question cannot prove permission, company or session are unchanged).
    let now: CommandContext | undefined;
    try { now = options.recheck?.(); } catch { now = undefined; }   // a throwing re-read is a refusal, never an unhandled rejection (PR 467 F7)
    if (!now || !options.onDeferred) { options.onDeferred?.(stale(def.id, "context-changed")); return; }
    const late = refusalFor(def, now, presentedFor);
    if (late) { options.onDeferred(late); return; }
    ports.navigate(path);
    options.onDeferred({ kind: "executed", id: def.id });
  });
  immediate = false;
  return box.result ?? { kind: "refused-guard", id: def.id, reason: "unsaved-pending", messageKey: REASON_MESSAGE_KEYS["unsaved-pending"] };
}
