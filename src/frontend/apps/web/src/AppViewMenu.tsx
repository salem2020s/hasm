import { ViewMenu, useWorkspaceInternal } from "@hasm/ui";
import { useLearningViewItem } from "./learning/LearningMode";

function Inner() {
  const learning = useLearningViewItem();
  return <ViewMenu items={[learning]} />;
}

/** The header View menu (W1-S2). Renders nothing without a workspace layout provider. */
export function AppViewMenu() {
  return useWorkspaceInternal() ? <Inner /> : null;
}
