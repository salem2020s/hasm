import { ViewMenu, useWorkspaceInternal } from "@hasm/ui";
import { useCalculatorViewItem } from "./calculator/Calculator";
import { useSecondaryPanels } from "./infoPanel/SecondaryPanels";
import { useStatusBarViewItem } from "./statusBar/StatusBar";

function Inner() {
  const [learning, info] = useSecondaryPanels();
  const status = useStatusBarViewItem();
  const calculator = useCalculatorViewItem();
  return <ViewMenu items={[learning!, info!, status, calculator]} />;
}

/** The header View menu (W1-S2): entries exist only for implemented features (Learning Mode, Information panel, Status bar, Calculator). Renders nothing without a workspace layout provider. */
export function AppViewMenu() {
  return useWorkspaceInternal() ? <Inner /> : null;
}
