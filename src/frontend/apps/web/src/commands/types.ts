/**
 * Shared command registry, pure types (Revision 5 slice R5-2a, D-399). No React, no DOM, no network: the same module serves the Web and the Windows (Tauri) client.
 * A command is DATA: a stable id, message-catalog keys, menu placement, a declarative access rule, an optional capability and one closed effect. Presenters
 * (menus, later pins and the palette) and the guarded handlers live elsewhere; this module only decides whether a command may run and what happened.
 * Security stays on the server: the access rule here is the same display gate the route table uses and never replaces a server check.
 */

/** Menus that exist so far: Go and View (R5-2a) and File (R5-B2, the import entry only). Tools, Window and Help arrive with their own slices (R5-3a and later). */
export type CommandMenu = "file" | "go" | "view";

/**
 * View actions: the surfaces of the View menu (each only toggles or opens an existing surface) and `refresh` (R5-3b, D-432), which re-runs the ACTIVE list screen's own reload.
 * `refresh` exists only while a mounted screen registered a handler for it (capability `view.refresh`); it never saves, posts or changes a document.
 */
export type ViewAction = "calculator" | "info" | "learning" | "status" | "preferences" | "refresh";

/**
 * The closed set of effects. Both are read-only: navigation to a route path (never with a query, company, date, period or revision) and opening or toggling an
 * existing View surface. There is deliberately no effect that saves, posts, deletes, imports or changes a document's company, date, fiscal period, revision or
 * posting scope (R5-2c owns the first mutation, with its own parity proof), so such a command cannot be registered.
 */
export type CommandEffect =
  | { readonly type: "navigate"; readonly path: string }
  | { readonly type: "view"; readonly action: ViewAction };

/**
 * Declarative permission rule; every rule that is present must hold (the same meaning as a route of the route table in App.tsx):
 * `permission` held company-wide, `anyOf` at least one held, `anyScope` held in any scope (the server still decides per branch), `centralAdmin` identity administrators only.
 * An empty rule means any signed-in, unlocked session.
 */
export interface CommandAccess {
  readonly permission?: string;
  readonly anyOf?: readonly string[];
  readonly anyScope?: string;
  readonly centralAdmin?: boolean;
}

export interface CommandDefinition {
  /** Stable, lower-case, dotted id (`go.journal`). Never reused and never shown to the user. */
  readonly id: string;
  readonly menu: CommandMenu;
  /** Position inside the menu (ascending, unique per menu). */
  readonly order: number;
  /** Message-catalog key of the label; must exist in Arabic and English. */
  readonly labelKey: string;
  /** Optional message-catalog keys of search aliases (for the later palette); each must exist in both languages. */
  readonly aliasKeys?: readonly string[];
  readonly access: CommandAccess;
  /** The active screen or workspace must advertise this capability (for example `view.calculator`), otherwise the command is unavailable. */
  readonly requiresCapability?: string;
  /** Extra availability rule over the explicit context. Must be pure. */
  readonly isAvailable?: (ctx: CommandContext) => boolean;
  readonly effect: CommandEffect;
}

/** Everything a decision may depend on. Built from the existing session and permission state by the caller; never read from globals. */
export interface CommandContext {
  readonly session: {
    readonly signedIn: boolean;
    /** D-236: the shell is inert; no command may run. */
    readonly locked: boolean;
    readonly isIdentityAdministrator: boolean;
    /** The shell instance counter (`shellEpoch`): changes when a new user or company session starts. */
    readonly epoch: number;
  };
  readonly permissions: { can(permission: string): boolean; canAny(permission: string): boolean };
  readonly company: { readonly id: string | null; readonly fiscalPeriodId: string | null };
  readonly screen: {
    readonly route: string;
    /** What the active screen controller or workspace supports right now. */
    readonly capabilities: ReadonlySet<string>;
    /** Unsaved input exists (informational; the unsaved guard owns the decision). */
    readonly dirty: boolean;
  };
}

/** A command the user is authorized to see. Commands the user is not authorized for are never listed (no name, count or position leaks). */
export interface CommandListing {
  readonly id: string;
  readonly menu: CommandMenu;
  readonly order: number;
  readonly labelKey: string;
  readonly aliasKeys: readonly string[];
  readonly available: boolean;
  /** Localized reason key when listed but not runnable now (for a disabled presentation); `null` when available. */
  readonly unavailableMessageKey: string | null;
}

export type RefusalReason =
  | "unknown-command" | "unavailable" | "no-handler" | "context-changed" | "session-locked"
  | "not-authorized" | "unsaved-pending";

/** Typed outcome of {@link executeCommand}. Expected refusals are values, never exceptions; every refusal carries a localized explanation key. */
export type CommandResult =
  | { readonly kind: "executed"; readonly id: string }
  | { readonly kind: "refused-stale"; readonly id: string; readonly reason: "unknown-command" | "unavailable" | "no-handler" | "context-changed" | "session-locked"; readonly messageKey: string }
  | { readonly kind: "refused-permission"; readonly id: string; readonly reason: "not-authorized"; readonly messageKey: string }
  | { readonly kind: "refused-guard"; readonly id: string; readonly reason: "unsaved-pending"; readonly messageKey: string };

/** The existing handlers a command runs through. `navigate` must be the route navigation that already honours the unsaved guard's blocker; `view` the existing View toggles. */
export interface CommandPorts {
  navigate(path: string): void;
  /** Absent when this shell has no such surface (then the command is refused as unavailable, never dispatched). */
  view?: Partial<Record<ViewAction, () => void>>;
  /**
   * The unsaved-changes guard (`useUnsaved().guard`): runs the action now when nothing is unsaved, otherwise after the user chose to discard (or never).
   * Leaving the screen always goes through it; View actions do not leave the screen and skip it.
   */
  guard(action: () => void): void;
}

interface ExecuteOptionsBase {
  /** The company and shell instance the command was presented under; a different current company or epoch refuses as stale. Defaults to the company and epoch of the invoking context. */
  readonly presentedFor?: { readonly companyId: string | null; readonly epoch: number };
}
/**
 * Without `recheck` a deferred guard decision (Stay/Discard question) cannot be validated, so the late action fails closed: it refuses as `context-changed`
 * and never navigates. With `recheck` (reads the CURRENT context) the late decision is made on fresh state and MUST be reported, so `onDeferred` is required.
 */
export type ExecuteOptions =
  | (ExecuteOptionsBase & { readonly recheck?: undefined; readonly onDeferred?: (result: CommandResult) => void })
  | (ExecuteOptionsBase & { readonly recheck: () => CommandContext; readonly onDeferred: (result: CommandResult) => void });
