import { Tabs, PREFERENCE_KEYS, useI18n, usePreferenceStore, usePreferenceVersion, useWorkspace, useWorkspaceRegion, type TabItem, type ViewMenuItem } from "@hasm/ui";
import { useCallback, useEffect, useMemo, useState } from "react";
import { AssistanceContent } from "../learning/AssistancePanel";
import InfoPanel from "./InfoPanel";

/**
 * The secondary region is shared by Learning Mode and the Information panel (Workspace plan W2-S2). Each has its own View menu checkbox. With ONE panel on, it fills the
 * region with no tabs and no placeholder; when both are on, the shared `Tabs` component shows them as two tabs (panels stay mounted, so switching loses nothing).
 * A region switched on without any recorded panel choice shows Learning Mode (the behaviour before the Information panel existed).
 */
type PanelId = "learning" | "info";
interface Panels { learning: boolean; info: boolean }

const readPanels = (raw: unknown): Panels => {
  const o = raw && typeof raw === "object" ? (raw as Record<string, unknown>) : {};
  return { learning: o.learning === true, info: o.info === true }; // a store is untrusted input: only literal booleans count
};

export function useSecondaryPanels(): ViewMenuItem[] {
  const { t } = useI18n();
  const ws = useWorkspace();
  const store = usePreferenceStore();
  const [panels, setPanels] = useState<Panels>(() => { try { return readPanels(store?.get(PREFERENCE_KEYS.workspacePanels)); } catch { return readPanels(undefined); } });
  const version = usePreferenceVersion();
  useEffect(() => { if (version > 0) { try { setPanels(readPanels(store?.get(PREFERENCE_KEYS.workspacePanels))); } catch { /* best effort */ } } }, [version, store]);   // another user's cache was wiped
  const [tab, setTab] = useState<PanelId>("learning");
  useEffect(() => { try { if (panels.learning || panels.info) store?.set(PREFERENCE_KEYS.workspacePanels, panels); else store?.remove(PREFERENCE_KEYS.workspacePanels); } catch { /* best effort */ } }, [panels, store]);

  const visible = ws.layout.secondary.visible;
  // Effective flags: a visible region with no recorded choice is Learning Mode (legacy default).
  const learningOn = visible && (panels.learning || !panels.info);
  const infoOn = visible && panels.info;
  const titles = { learning: t("learning.title"), info: t("info.title") };

  const tabs = useMemo<TabItem[]>(() => [
    ...(learningOn ? [{ id: "learning", label: titles.learning, content: <AssistanceContent active={!infoOn || tab === "learning"} /> }] : []),
    ...(infoOn ? [{ id: "info", label: titles.info, content: <InfoPanel /> }] : []),
  // eslint-disable-next-line react-hooks/exhaustive-deps -- titles derive from t
  ], [learningOn, infoOn, tab, t]);
  const active: PanelId = tabs.some((x) => x.id === tab) ? tab : (tabs[0]?.id as PanelId | undefined) ?? "learning";
  const single = tabs.length === 1 ? tabs[0] : undefined;
  const content = useMemo(
    () => (single ? single.content : <Tabs tabs={tabs} label={t("info.tabs")} value={active} onChange={(id) => setTab(id as PanelId)} testId="secondary-tabs" />),
    [single, tabs, active, t],
  );
  useWorkspaceRegion("secondary", { title: single ? single.label : t("workspace.secondary"), content });

  const toggle = useCallback((id: PanelId) => {
    const on = id === "learning" ? learningOn : infoOn;
    if (ws.focusMode) ws.setFocusMode(false); // Focus Mode hides the region; choosing an entry leaves it so the screen matches the menu
    if (ws.focusMode && on) return; // already part of the (hidden) layout: simply revealed
    if (!visible) { setPanels({ learning: id === "learning", info: id === "info" }); setTab(id); ws.show("secondary"); return; }
    if (on) {
      const next = { learning: id === "learning" ? false : learningOn, info: id === "info" ? false : infoOn };
      setPanels(next);
      if (!next.learning && !next.info) ws.hide("secondary");
      return;
    }
    setPanels({ learning: id === "learning" || learningOn, info: id === "info" || infoOn });
    setTab(id);
  }, [ws, visible, learningOn, infoOn]);

  const shown = (on: boolean) => on && !ws.focusMode;
  return [
    { id: "learning", label: titles.learning, checked: shown(learningOn), onSelect: () => toggle("learning") },
    { id: "info", label: titles.info, checked: shown(infoOn), onSelect: () => toggle("info") },
  ];
}
