import { Suspense, lazy, useMemo } from "react";
import { useI18n, useWorkspace, useWorkspaceInternal, useWorkspaceRegion } from "@hasm/ui";

// The panel and ALL learning content are one lazy chunk: nothing is loaded until the panel is first shown (A28).
const LearningPanel = lazy(() => import("./LearningPanel"));

function CapIcon() {
  return (
    <svg className="icon" viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true" focusable="false">
      <path d="M22 9 12 4 2 9l10 5 10-5Z" /><path d="M6 11v5c0 1.5 3 3 6 3s6-1.5 6-3v-5" /><path d="M22 9v6" />
    </svg>
  );
}

function Inner() {
  const { t } = useI18n();
  const ws = useWorkspace();
  const title = t("learning.title");
  const content = useMemo(() => <Suspense fallback={<p role="status">{t("learning.loading")}</p>}><LearningPanel /></Suspense>, [t]);
  useWorkspaceRegion("secondary", { title, content });
  const on = ws.layout.secondary.visible;
  return (
    <button type="button" className="ghost learning-toggle" data-testid="learning-toggle" aria-pressed={on} aria-controls={on ? "workspace-secondary" : undefined} title={title} onClick={() => ws.toggle("secondary")}>
      <CapIcon /><span>{title}</span>
    </button>
  );
}

/** Header toggle + secondary-region content for Learning Mode. Renders nothing without a workspace layout provider. Visibility is in-memory (preference store pending, P1). */
export function LearningMode() {
  return useWorkspaceInternal() ? <Inner /> : null;
}
