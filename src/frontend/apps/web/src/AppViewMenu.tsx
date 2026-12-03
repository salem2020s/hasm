import { ViewMenu, useDisplayPreferences, useWorkspaceInternal } from "@hasm/ui";
import { useBottomPanels } from "./widgets/BottomPanels";
import { useSecondaryPanels } from "./infoPanel/SecondaryPanels";
import { useStatusBarViewItem } from "./statusBar/StatusBar";

function Inner() {
  const [learning, info] = useSecondaryPanels();
  const status = useStatusBarViewItem();
  const [calculator, widgets, floatingCalculator] = useBottomPanels();
  const display = useDisplayPreferences();
  return <><ViewMenu items={[learning!, info!, status, calculator, ...(widgets ? [widgets] : [])]} display={display} />{floatingCalculator}</>;
}

/** The header View menu (W1-S2): entries exist only for implemented features (Learning Mode, Information panel, Status bar, Calculator, Widgets). Renders nothing without a workspace layout provider. */
export function AppViewMenu() {
  return useWorkspaceInternal() ? <Inner /> : null;
}
