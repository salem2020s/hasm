import { ActionMenu, useI18n, type ActionMenuItem } from "@hasm/ui";
import { useRef, useSyncExternalStore } from "react";
import { executeCommand, listCommands, screenCapabilities, subscribeScreenActions, type CommandContext, type CommandPorts, type CommandRegistry, type CommandResult } from "../commands";

export interface QuickAccessCommands {
  registry: CommandRegistry;
  pins: readonly string[];
  readContext: () => CommandContext;
  ports: CommandPorts;
  onResult: (result: CommandResult) => void;
}

const screenSnapshot = () => screenCapabilities().join(" ");

export function QuickAccessMenu({ registry, pins, readContext, ports, onResult, workspaceItems }: QuickAccessCommands & { workspaceItems: ActionMenuItem[] }) {
  const { t } = useI18n();
  useSyncExternalStore(subscribeScreenActions, screenSnapshot, screenSnapshot);
  const read = useRef(readContext);
  read.current = readContext;
  const context = readContext();
  const presentedFor = { companyId: context.company.id, epoch: context.session.epoch, route: context.screen.route };
  const available = new Map(listCommands(registry, context).filter((command) => command.available).map((command) => [command.id, command]));
  const pinnedItems = pins.flatMap((id): ActionMenuItem[] => {
    const command = available.get(id);
    if (!command) return [];
    return [{ id, label: t(command.labelKey), testId: `quick-access-${id.replaceAll(".", "-")}`, onSelect: () => {
      const result = executeCommand(registry, id, read.current(), ports, { presentedFor, recheck: () => read.current(), onDeferred: onResult });
      if (result.kind !== "refused-guard") onResult(result);
    } }];
  });
  const label = t("qa.menu");
  return <ActionMenu testId="quick-access" ariaLabel={label} items={[...workspaceItems, ...pinnedItems]} label={
    <span title={label}>
      <span className="quick-commands-label">{label}</span>
      <span className="quick-commands-icon" aria-hidden="true">⋯</span>
    </span>
  } />;
}
