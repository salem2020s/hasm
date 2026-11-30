import { Suspense, lazy } from "react";
import { useI18n } from "@hasm/ui";

// The panel and ALL learning content are one lazy chunk: nothing is loaded until the panel is first shown (A28).
const LearningPanel = lazy(() => import("./LearningPanel"));

/** The Learning panel body. It is registered in the secondary region by `useSecondaryPanels` (shared with the Information panel). */
export function LearningContent() {
  const { t } = useI18n();
  return <Suspense fallback={<p role="status">{t("learning.loading")}</p>}><LearningPanel /></Suspense>;
}
