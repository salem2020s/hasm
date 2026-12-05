import { NAVIGATION_COMMANDS } from "./navigationCommands";
import type { CommandDefinition } from "./types";

/**
 * Read-only pilot set (R5-2a): five Go navigation commands and five View commands, all built from routes and surfaces that exist today.
 * The access rules are copied from the route table in App.tsx (a parity test reads that table, so they cannot drift). Labels reuse existing catalog keys
 * (`nav.*`, `calc.title`, `info.title`, `learning.title`, `workspace.status`, `pref.user.open`); only the Go menu name and the refusal texts are new (`messages.commands.ts`).
 * This is plain data, not a menu: a presenter (the Go menu of PR 466, later the palette and Quick Access) reads it; nothing here imports a component.
 */
export const PILOT_COMMANDS: readonly CommandDefinition[] = [
  { id: "go.dashboard", menu: "go", order: 10, labelKey: "nav.home", access: {}, effect: { type: "navigate", path: "/" } },
  { id: "go.journal", menu: "go", order: 20, labelKey: "nav.journal", aliasKeys: ["cmd.alias.journal.entries"], access: { anyScope: "company.journal.view" }, effect: { type: "navigate", path: "/accounting/journal" } },
  { id: "go.accounts", menu: "go", order: 30, labelKey: "nav.accounts", access: { permission: "company.accounts.view" }, effect: { type: "navigate", path: "/company/accounts" } },
  { id: "go.items", menu: "go", order: 40, labelKey: "nav.inventory_items", access: { permission: "company.items.view" }, effect: { type: "navigate", path: "/inventory/items" } },
  { id: "go.reports", menu: "go", order: 50, labelKey: "nav.gl_reports", access: { anyScope: "company.ledgerreports.view" }, effect: { type: "navigate", path: "/accounting/reports" } },

  { id: "view.calculator", menu: "view", order: 10, labelKey: "calc.title", access: {}, requiresCapability: "view.calculator", effect: { type: "view", action: "calculator" } },
  { id: "view.info", menu: "view", order: 20, labelKey: "info.title", access: {}, requiresCapability: "view.info", effect: { type: "view", action: "info" } },
  { id: "view.learning", menu: "view", order: 30, labelKey: "learning.title", access: {}, requiresCapability: "view.learning", effect: { type: "view", action: "learning" } },
  { id: "view.status", menu: "view", order: 40, labelKey: "workspace.status", access: {}, requiresCapability: "view.status", effect: { type: "view", action: "status" } },
  { id: "view.preferences", menu: "view", order: 50, labelKey: "pref.user.open", access: {}, requiresCapability: "view.preferences", effect: { type: "view", action: "preferences" } },

  ...NAVIGATION_COMMANDS,   // R5-3c: palette search entries for the other sidebar screens (navigation only)
];
