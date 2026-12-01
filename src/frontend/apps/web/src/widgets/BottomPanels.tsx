import { Tabs, PREFERENCE_KEYS, useI18n, usePreferenceStore, usePreferenceVersion, useWorkspace, useWorkspaceRegion, type TabItem, type ViewMenuItem } from "@hasm/ui";
import { useCallback, useEffect, useMemo, useState } from "react";
import { useCalculatorContent } from "../calculator/Calculator";
import { WidgetsPanel, useAvailableWidgets } from "./WidgetsPanel";

/**
 * The bottom region is shared by the Calculator and the Widgets (W2-S6, D-307), exactly like the secondary region (W2-S2): one panel on fills the region with no tabs and no placeholder; both on show the shared `Tabs`
 * (panels stay mounted, so the calculator state and widget data survive switching). A visible region with no recorded choice is the calculator (the behaviour before widgets existed). The Widgets entry exists only when
 * the user may use at least one widget.
 */
type PanelId = "calculator" | "widgets";
interface Panels { calculator: boolean; widgets: boolean }
const readPanels = (raw: unknown): Panels => {
  const o = raw && typeof raw === "object" ? (raw as Record<string, unknown>) : {};
  return { calculator: o.calculator === true, widgets: o.widgets === true };   // a store is untrusted input: only literal booleans count
};

export function useBottomPanels(): [ViewMenuItem, ViewMenuItem | null] {
  const { t } = useI18n();
  const ws = useWorkspace();
  const store = usePreferenceStore();
  const version = usePreferenceVersion();
  const calc = useCalculatorContent();
  const hasWidgets = useAvailableWidgets().length > 0;
  const read = useCallback((): Panels => { try { return readPanels(store?.get(PREFERENCE_KEYS.workspaceBottom)); } catch { return readPanels(undefined); } }, [store]);
  const [panels, setPanels] = useState<Panels>(read);
  useEffect(() => { if (version > 0) setPanels(read()); }, [version, read]);   // another user's cache was wiped (never written back here)
  const [tab, setTab] = useState<PanelId>("calculator");
  const save = useCallback((next: Panels) => {
    setPanels(next);
    try { if (next.calculator || next.widgets) store?.set(PREFERENCE_KEYS.workspaceBottom, next); else store?.remove(PREFERENCE_KEYS.workspaceBottom); } catch { /* best effort */ }
  }, [store]);

  const visible = ws.layout.bottom.visible;
  const widgetsOn = visible && hasWidgets && panels.widgets;
  const calcOn = visible && (panels.calculator || !widgetsOn);
  const titles = { calculator: calc.title, widgets: t("widgets.title") };

  const tabs = useMemo<TabItem[]>(() => [
    ...(calcOn ? [{ id: "calculator", label: titles.calculator, content: calc.content }] : []),
    ...(widgetsOn ? [{ id: "widgets", label: titles.widgets, content: <WidgetsPanel /> }] : []),
  // eslint-disable-next-line react-hooks/exhaustive-deps -- titles derive from t and calc
  ], [calcOn, widgetsOn, calc.content, t]);
  const active: PanelId = tabs.some((x) => x.id === tab) ? tab : (tabs[0]?.id as PanelId | undefined) ?? "calculator";
  const single = tabs.length === 1 ? tabs[0] : undefined;
  const content = useMemo(
    () => (single ? single.content : <Tabs tabs={tabs} label={t("widgets.tabs")} value={active} onChange={(id) => setTab(id as PanelId)} testId="bottom-tabs" />),
    [single, tabs, active, t],
  );
  useWorkspaceRegion("bottom", { title: single ? single.label : t("workspace.bottom"), content });

  const toggle = useCallback((id: PanelId) => {
    const on = id === "calculator" ? calcOn : widgetsOn;
    if (ws.focusMode) ws.setFocusMode(false);   // Focus Mode hides the region; choosing an entry leaves it so the screen matches the menu
    if (ws.focusMode && on) return;             // already part of the (hidden) layout: simply revealed
    if (!visible) { save({ calculator: id === "calculator", widgets: id === "widgets" }); setTab(id); ws.show("bottom"); return; }
    if (on) {
      const next = { calculator: id === "calculator" ? false : calcOn, widgets: id === "widgets" ? false : widgetsOn };
      save(next);
      if (!next.calculator && !next.widgets) ws.hide("bottom");
      return;
    }
    save({ calculator: id === "calculator" || calcOn, widgets: id === "widgets" || widgetsOn });
    setTab(id);
  }, [ws, visible, calcOn, widgetsOn, save]);

  const shown = (on: boolean) => on && !ws.focusMode;
  return [
    { id: "calculator", label: titles.calculator, checked: shown(calcOn), region: "bottom", onSelect: () => toggle("calculator") },
    hasWidgets ? { id: "widgets", label: titles.widgets, checked: shown(widgetsOn), region: "bottom", onSelect: () => toggle("widgets") } : null,
  ];
}
