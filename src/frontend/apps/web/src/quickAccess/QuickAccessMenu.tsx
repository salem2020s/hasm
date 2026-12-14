import { ActionMenu, useI18n, type ActionMenuItem } from "@hasm/ui";
import { useRef, useState, useSyncExternalStore, type KeyboardEvent } from "react";
import { executeCommand, listCommands, screenCapabilities, subscribeScreenActions, type CommandContext, type CommandPorts, type CommandRegistry, type CommandResult } from "../commands";
import { MAX_PINS, TOOLBAR_DEFAULTS, TOOLBAR_GLYPHS } from "./model";

export interface QuickAccessCommands {
  registry: CommandRegistry;
  pins: readonly string[];
  toolbarIds: readonly string[] | null;
  readContext: () => CommandContext;
  ports: CommandPorts;
  onResult: (result: CommandResult) => void;
  onCustomize: (trigger: HTMLElement | null, candidates: ActionMenuItem[]) => void;
}

const screenSnapshot = () => screenCapabilities().join(" ");
const wideQuery = "(min-width: 100rem)";
const isWide = () => window.matchMedia?.(wideQuery).matches ?? false;
const subscribeWidth = (onChange: () => void) => {
  const media = window.matchMedia?.(wideQuery);
  media?.addEventListener("change", onChange);
  return () => media?.removeEventListener("change", onChange);
};

export function QuickAccessMenu({ registry, pins, toolbarIds, readContext, ports, onResult, onCustomize, workspaceItems }: QuickAccessCommands & { workspaceItems: ActionMenuItem[] }) {
  const { t } = useI18n();
  useSyncExternalStore(subscribeScreenActions, screenSnapshot, screenSnapshot);
  const wide = useSyncExternalStore(subscribeWidth, isWide, () => false);
  const [active, setActive] = useState("");
  const root = useRef<HTMLDivElement>(null);
  const read = useRef(readContext);
  read.current = readContext;
  const context = readContext();
  const enabled = context.session.signedIn && !context.session.locked;
  const presentedFor = { companyId: context.company.id, epoch: context.session.epoch, route: context.screen.route };
  const available = new Map(listCommands(registry, context).filter((command) => command.available).map((command) => [command.id, command]));

  const asMenuItem = (id: string): ActionMenuItem[] => {
    const command = available.get(id);
    if (!command) return [];
    return [{ id, label: t(command.labelKey), testId: `quick-access-${id.replaceAll(".", "-")}`, onSelect: () => {
      const result = executeCommand(registry, id, read.current(), ports, { presentedFor, recheck: () => read.current(), onDeferred: onResult });
      if (result.kind !== "refused-guard") onResult(result);
    } }];
  };
  if (!enabled) return null;
  const choices = [...workspaceItems, ...Object.keys(TOOLBAR_GLYPHS).flatMap(asMenuItem)];
  const items = (toolbarIds ?? TOOLBAR_DEFAULTS).flatMap((id) => choices.find((item) => item.id === id) ?? []).slice(0, MAX_PINS);
  const strip = wide ? items.slice(0, 3) : [];
  const fallback = strip.some(({ id }) => id === active) ? active : strip[0]?.id;
  // Find remains the first menu shortcut when it is also on the wide strip.
  const overflow = [...strip.filter((item) => item.id === "find-commands"), ...items.slice(strip.length)];
  const legacyPins = pins.filter((id) => !items.some((item) => item.id === id)).flatMap(asMenuItem);
  const customize: ActionMenuItem = {
    id: "customize-quick-access", label: t("qa.customize_toolbar"), testId: "quick-access-customize",
    onSelect: () => onCustomize(root.current?.querySelector<HTMLButtonElement>("[data-testid=quick-access-button]") ?? null, choices),
  };

  function moveFocus(event: KeyboardEvent<HTMLDivElement>) {
    if (event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return;
    const buttons = Array.from(event.currentTarget.querySelectorAll("button"));
    const index = buttons.findIndex((button) => button === event.target);
    if (index < 0) return;
    const rtl = getComputedStyle(event.currentTarget).direction === "rtl";
    const next = rtl ? "ArrowLeft" : "ArrowRight";
    const previous = rtl ? "ArrowRight" : "ArrowLeft";
    const target = event.key === next ? index + 1 : event.key === previous ? index - 1
      : event.key === "Home" ? 0 : event.key === "End" ? buttons.length - 1 : null;
    if (target === null) return;
    event.preventDefault();
    buttons[(target + buttons.length) % buttons.length]?.focus();
  }

  const label = t("qa.menu");
  return <div className="quick-access" ref={root}>
    {strip.length > 0 && <div role="toolbar" aria-label={t("qa.toolbar")} className="quick-access-strip" onKeyDown={moveFocus}>
      {strip.map((item) => <button key={item.id} type="button" className="ghost" tabIndex={item.id === fallback ? 0 : -1}
        title={item.label} aria-label={item.label} aria-pressed={item.checked} onFocus={() => setActive(item.id)}
        onClick={item.onSelect} data-testid={`quick-strip-${item.id}`}>
        <span aria-hidden="true">{TOOLBAR_GLYPHS[item.id]}</span>
      </button>)}
    </div>}
    <ActionMenu testId="quick-access" ariaLabel={label} items={[...overflow, ...legacyPins, customize]} label={
      <span title={label}>
        <span className="quick-commands-label">{label}</span>
        <span className="quick-commands-icon" aria-hidden="true">⋯</span>
      </span>
    } />
  </div>;
}
