import type { CommandDefinition } from "./types";

/**
 * Commands that act on the ACTIVE screen (Revision 5 slice R5-3b, D-432). `view.refresh` re-runs the mounted list screen's own reload; it is available only while such a screen registered it
 * (`requiresCapability`), needs no company permission of its own (the screen is already open and its reload goes through the same authorized API calls), and has no effect other than reading again.
 */
export const SCREEN_COMMANDS: readonly CommandDefinition[] = [
  { id: "view.refresh", menu: "view", order: 60, labelKey: "cmd.view.refresh", aliasKeys: ["cmd.alias.reload"], access: {}, requiresCapability: "view.refresh", effect: { type: "view", action: "refresh" } },
  { id: "view.create", menu: "view", order: 61, labelKey: "cmd.view.create", access: {}, requiresCapability: "view.create", effect: { type: "view", action: "create" } },
];
