import { Tabs, PREFERENCE_KEYS, useI18n, usePreferenceStore, usePreferenceVersion, useWorkspace, useWorkspaceRegion, type RegionSpec, type TabItem, type ViewMenuItem } from "@hasm/ui";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useCalculatorHost } from "../calculator/CalculatorHost";
import { WidgetsPanel, useAvailableWidgets } from "./WidgetsPanel";

interface Panels { calculator: boolean; widgets: boolean }
type PanelId = keyof Panels;

function readPanels(raw: unknown, legacyOpen: boolean): Panels {
  const values = raw && typeof raw === "object" ? raw as Record<string, unknown> : null;
  return { calculator: values ? values.calculator === true : legacyOpen, widgets: values?.widgets === true };
}

function BottomRegion({ spec }: { spec: RegionSpec }) {
  useWorkspaceRegion("bottom", spec);
  return null;
}

/** Widgets always live in the bottom region. The calculator only joins them on phones (the mobile drawer); desktop placements are the side dock and the floating window. */
export function useBottomPanels() {
  const { t } = useI18n();
  const ws = useWorkspace();
  const store = usePreferenceStore();
  const version = usePreferenceVersion();
  const hasWidgets = useAvailableWidgets().length > 0;
  const visible = ws.layout.bottom.visible;
  const read = useCallback((legacyOpen: boolean) => {
    try { return readPanels(store?.get(PREFERENCE_KEYS.workspaceBottom), legacyOpen); }
    catch { return readPanels(undefined, legacyOpen); }
  }, [store]);
  const [panels, setPanels] = useState<Panels>(() => read(visible));
  const [tab, setTab] = useState<PanelId>("calculator");
  const replace = useCallback((next: Panels) => {
    setPanels(next);
    try {
      if (next.calculator || next.widgets) store?.set(PREFERENCE_KEYS.workspaceBottom, next);
      else store?.remove(PREFERENCE_KEYS.workspaceBottom);
    } catch { /* preferences are best effort */ }
  }, [store]);
  const setCalculatorOpen = useCallback((open: boolean) => {
    replace({ ...panels, calculator: open });
    if (open) setTab("calculator");
  }, [panels, replace]);

  const calculator = useCalculatorHost(panels.calculator, setCalculatorOpen);
  const calcInBottom = panels.calculator && calculator.active === "mobile";
  const widgetsOn = hasWidgets && panels.widgets;
  const wantsBottom = calcInBottom || widgetsOn;

  const lastVersion = useRef(version);
  useEffect(() => {
    if (lastVersion.current === version) return;
    lastVersion.current = version;
    setPanels(read(visible));
  }, [version, read, visible]);

  const last = useRef({ wantsBottom: !wantsBottom, visible });
  useEffect(() => {
    const before = last.current;
    last.current = { wantsBottom, visible };
    if (before.wantsBottom !== wantsBottom) {
      if (wantsBottom && !visible) ws.show("bottom");
      if (!wantsBottom && visible) ws.hide("bottom");
    } else if (before.visible && !visible) {
      replace({ calculator: panels.calculator && !calcInBottom, widgets: false });
    }
  }, [wantsBottom, visible, ws, replace, calcInBottom, panels.calculator]);

  const widgetsTitle = t("widgets.title");
  const tabs = useMemo<TabItem[]>(() => [
    ...(calcInBottom ? [{ id: "calculator", label: calculator.title, content: calculator.docked }] : []),
    ...(widgetsOn ? [{ id: "widgets", label: widgetsTitle, content: <WidgetsPanel /> }] : []),
  ], [calcInBottom, calculator.title, calculator.docked, widgetsOn, widgetsTitle]);
  const active = tabs.some((item) => item.id === tab) ? tab : tabs[0]?.id ?? "calculator";
  const tabsLabel = t("widgets.tabs");
  const content = useMemo(() => tabs.length > 1
    ? <Tabs tabs={tabs} label={tabsLabel} value={active} onChange={(id) => setTab(id as PanelId)} testId="bottom-tabs" />
    : tabs[0]?.content, [tabs, active, tabsLabel]);
  const bottom = tabs.length > 0 ? <BottomRegion spec={{ title: tabs.length === 1 ? tabs[0]!.label : t("workspace.bottom"), content }} /> : null;

  const toggle = (id: PanelId) => {
    const on = id === "calculator" ? panels.calculator : widgetsOn;
    if (ws.focusMode) {
      ws.setFocusMode(false);
      if (on) return;
    }
    replace({ ...panels, [id]: !on });
    if (!on) setTab(id);
  };
  const items: ViewMenuItem[] = [
    { id: "calculator", label: calculator.title, checked: panels.calculator && !ws.focusMode, onSelect: () => toggle("calculator") },
    ...calculator.places,
    ...(hasWidgets ? [{ id: "widgets", label: widgetsTitle, checked: widgetsOn && !ws.focusMode, onSelect: () => toggle("widgets") }] : []),
  ];
  return { items, bottom, floating: calculator.floating };
}
