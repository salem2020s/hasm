import { ViewMenu, useWorkspaceInternal } from "@hasm/ui";
import { useLearningViewItem } from "./learning/LearningMode";
import { useStatusBarViewItem } from "./statusBar/StatusBar";

function Inner() {
  const learning = useLearningViewItem();
  const status = useStatusBarViewItem();
  return <ViewMenu items={[learning, status]} />;
}

/** The header View menu (W1-S2): entries exist only for implemented features (Learning Mode, Status bar). Renders nothing without a workspace layout provider. */
export function AppViewMenu() {
  return useWorkspaceInternal() ? <Inner /> : null;
}
