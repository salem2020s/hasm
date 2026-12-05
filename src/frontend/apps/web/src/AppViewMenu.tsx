import { ViewMenu, useDisplayPreferences, useI18n, useWorkspaceInternal } from "@hasm/ui";
import { useLearningSettings } from "./learning/settings";
import { useBottomPanels } from "./widgets/BottomPanels";
import { useSecondaryPanels } from "./infoPanel/SecondaryPanels";
import { useStatusBarViewItem } from "./statusBar/StatusBar";
import { usePublishViewActions } from "./quickAccess/viewActionsBridge";

function Inner({ onFindCommands }: { onFindCommands?: () => void }) {
  const [learning, info] = useSecondaryPanels();
  const status = useStatusBarViewItem();
  const [calculator, widgets, floatingCalculator] = useBottomPanels();
  const display = useDisplayPreferences();
  const { t } = useI18n();
  const { openPreferences } = useLearningSettings();
  // Two quick entries to the same dialog (UI slice 6a): they only OPEN it; the four choices live there. Neither changes any choice or the page behind it.
  const prefs = [
    { id: "learning-prefs", label: t("pref.learning.open"), onSelect: openPreferences },
    { id: "user-prefs", label: t("pref.user.open"), onSelect: openPreferences },
  ];
  usePublishViewActions({ calculator: calculator.onSelect, info: info!.onSelect });   // R5-4a: the pinned-commands menu calls these very handlers
  // R5-5a: the visible entry point of the Command Palette; it only OPENS the palette (nothing behind it changes).
  const find = onFindCommands ? [{ id: "find-commands", label: t("cmd.palette.open"), onSelect: onFindCommands }] : [];
  return <><ViewMenu items={[learning!, info!, status, calculator, ...(widgets ? [widgets] : []), ...prefs, ...find]} display={display} />{floatingCalculator}</>;
}

/** The header View menu (W1-S2): entries exist only for implemented features (Learning Mode, Information panel, Status bar, Calculator, Widgets). Renders nothing without a workspace layout provider. */
export function AppViewMenu({ onFindCommands }: { onFindCommands?: () => void } = {}) {
  return useWorkspaceInternal() ? <Inner onFindCommands={onFindCommands} /> : null;
}
