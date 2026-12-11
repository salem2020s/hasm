import type { ReactNode } from "react";
import { ViewMenu, useDisplayPreferences, useI18n, useWorkspaceInternal } from "@hasm/ui";
import { useLearningSettings } from "./learning/settings";
import { useBottomPanels } from "./widgets/BottomPanels";
import { useSecondaryPanels } from "./infoPanel/SecondaryPanels";
import { useStatusBarViewItem } from "./statusBar/StatusBar";
import { QuickAccessMenu, type QuickAccessCommands } from "./quickAccess/QuickAccessMenu";

interface AppViewMenuProps {
  onFindCommands?: () => void;
  quickAccess?: QuickAccessCommands;
  children?: ReactNode;
}

function Inner({ onFindCommands, quickAccess, children }: AppViewMenuProps) {
  const [learning, info] = useSecondaryPanels();
  const status = useStatusBarViewItem();
  const { items: bottomItems, bottom, floating } = useBottomPanels();
  const display = useDisplayPreferences();
  const { t } = useI18n();
  const { openPreferences } = useLearningSettings();
  // Two quick entries to the same dialog (UI slice 6a): they only OPEN it; the four choices live there. Neither changes any choice or the page behind it.
  const prefs = [
    { id: "learning-prefs", label: t("pref.learning.open"), onSelect: openPreferences },
    { id: "user-prefs", label: t("pref.user.open"), onSelect: openPreferences },
  ];
  // R5-5a: the visible entry point of the Command Palette; it only OPENS the palette (nothing behind it changes).
  const find = onFindCommands ? [{ id: "find-commands", label: t("cmd.palette.open"), onSelect: onFindCommands }] : [];
  const quickItems = [...find, ...bottomItems.filter((item) => item.id === "calculator"), ...(info ? [info] : [])];
  return <>
    <ViewMenu items={[learning!, info!, status, ...bottomItems, ...prefs, ...find]} display={display} />
    {children}
    {quickAccess && <QuickAccessMenu {...quickAccess} workspaceItems={quickItems} />}
    {bottom}{floating}
  </>;
}

/** The header View menu (W1-S2): entries exist only for implemented features (Learning Mode, Information panel, Status bar, Calculator, Widgets). Renders nothing without a workspace layout provider. */
export function AppViewMenu(props: AppViewMenuProps = {}) {
  return useWorkspaceInternal() ? <Inner {...props} /> : props.children ?? null;
}
