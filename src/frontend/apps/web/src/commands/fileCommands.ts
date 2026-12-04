import type { CommandDefinition } from "./types";

/**
 * File menu commands (Revision 5 slice R5-B2, D-401). Only one exists: opening the ONE shared Data Import Center (`/company/imports`, route permission `company.imports.view`, the same gate as the route
 * table and the sidebar). It is plain navigation: no adapter, file or company travels with the command. Which of the five registered adapters the user may actually use, the upload, the dry run,
 * approval and apply all stay in the existing screen and the existing server services, which authorize every request again.
 * There is deliberately NO export command: exports belong to individual report screens with their own filters and permissions, and a File > Export entry needs those screens to advertise a
 * capability and a handler (R5-3b); it is not registered here so no entry can exist that exports nothing or the wrong data.
 */
export const FILE_COMMANDS: readonly CommandDefinition[] = [
  { id: "file.import", menu: "file", order: 10, labelKey: "cmd.file.import", aliasKeys: ["cmd.alias.import.upload"], access: { permission: "company.imports.view" }, effect: { type: "navigate", path: "/company/imports" } },
];
