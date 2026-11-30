import { Suspense, lazy, useMemo } from "react";
import { useI18n, useWorkspace, useWorkspaceRegion, type ViewMenuItem } from "@hasm/ui";

// The panel and ALL learning content are one lazy chunk: nothing is loaded until the panel is first shown (A28).
const LearningPanel = lazy(() => import("./LearningPanel"));

/**
 * Registers the Learning panel as the secondary region content and returns its View menu entry (D-286 follow-up: the interim header toggle is gone).
 * The entry shows/hides the secondary region. Visibility follows the workspace layout preferences (device-local adapter until owner decision P1).
 */
export function useLearningViewItem(): ViewMenuItem {
  const { t } = useI18n();
  const ws = useWorkspace();
  const title = t("learning.title");
  const content = useMemo(() => <Suspense fallback={<p role="status">{t("learning.loading")}</p>}><LearningPanel /></Suspense>, [t]);
  useWorkspaceRegion("secondary", { title, content });
  return { id: "learning", label: title, checked: ws.layout.secondary.visible, region: "secondary", onSelect: () => ws.toggle("secondary") };
}
