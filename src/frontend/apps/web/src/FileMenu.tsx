import { ActionMenu, useI18n } from "@hasm/ui";
import { useRef } from "react";
import { MENU_LABEL_KEYS, executeCommand, listCommands, type CommandContext, type CommandPorts, type CommandRegistry, type CommandResult } from "./commands";

interface Props {
  registry: CommandRegistry;
  /** Reads the CURRENT session, permissions and company (not a render-time copy): used to list and again at the moment of choosing. */
  readContext: () => CommandContext;
  /** The existing guarded navigation (the unsaved-changes guard decides whether leaving is allowed). */
  ports: CommandPorts;
  /** A refusal (stale, no longer permitted, locked, other company) or the late outcome of a guarded choice. Never called for the Stay/Discard question itself: that dialog is the feedback. */
  onResult: (result: CommandResult) => void;
}

/**
 * The File menu of the application menu bar (Revision 5 slice R5-B2): a presenter over the shared command registry. It lists only the commands the signed-in user may see (unauthorized ones are absent,
 * so no name leaks) and runs the chosen one through `executeCommand`, which re-checks permission, session lock and company/shell instance at the moment of choosing and refuses stale choices with a
 * localized reason, nothing opened. It holds no permission, import or lifecycle logic of its own.
 */
export function FileMenu({ registry, readContext, ports, onResult }: Props) {
  const { t } = useI18n();
  const read = useRef(readContext);
  read.current = readContext;
  const ctx = readContext();
  const entries = listCommands(registry, ctx, "file").filter((c) => c.available);
  if (entries.length === 0) return null;
  const presentedFor = { companyId: ctx.company.id, epoch: ctx.session.epoch };
  return (
    <ActionMenu testId="file-menu" label={t(MENU_LABEL_KEYS.file)} ariaLabel={t(MENU_LABEL_KEYS.file)} items={entries.map((c) => ({
      id: c.id,
      label: t(c.labelKey),
      testId: `file-${c.id.slice(5)}`,
      current: ctx.screen.route === "/company/imports" && c.id === "file.import",
      onSelect: () => {
        const result = executeCommand(registry, c.id, read.current(), ports, { presentedFor, recheck: () => read.current(), onDeferred: onResult });
        if (result.kind !== "executed" && result.kind !== "refused-guard") onResult(result);
      },
    }))} />
  );
}
