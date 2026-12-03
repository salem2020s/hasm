import { Tabs, PREFERENCE_KEYS, useI18n, usePreferenceStore, usePreferenceVersion, useWorkspace, useWorkspaceRegion, type TabItem, type ViewMenuItem } from "@hasm/ui";
import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { CalculatorPanel, useCalculatorState } from "../calculator/Calculator";
import { FloatingCalculator, useCalcWindow, useFloatRoom, useNarrowViewport } from "../calculator/calcWindow";
import { useInsertTarget } from "../calculator/insertTarget";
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

/**
 * Besides the two View menu entries it returns the floating calculator window (UI slice 5), or null: the calculator is docked in the region (default) or floats; the state (typed number, history,
 * precision) lives here, so docking, floating, switching panels and hiding never lose it. The window is a portal, so it never moves or remounts the page.
 */
export function useBottomPanels(): [ViewMenuItem, ViewMenuItem | null, ReactNode] {
  const { t } = useI18n();
  const ws = useWorkspace();
  const store = usePreferenceStore();
  const version = usePreferenceVersion();
  const { state: calcState, dispatch: calcDispatch } = useCalculatorState();
  const calcTitle = t("calc.title");
  const target = useInsertTarget();
  const win = useCalcWindow();
  const narrow = useNarrowViewport();
  const room = useFloatRoom();
  const prefFloating = win.mode === "floating" && !narrow;   // the phone keeps the docked drawer
  // Safe placement: a floating window needs a free strip beside the editor (wherever it is moved within it). Without room the calculator is shown docked instead of over the form.
  const floatBlocked = !room;   // the strip beside the editor must exist whatever the window's position
  const floatingMode = prefFloating && !floatBlocked;
  const focusModeBtn = useRef(false);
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
  const calcOn = !floatingMode && visible && (panels.calculator || !widgetsOn);   // docked in the region
  const calcFloating = floatingMode && panels.calculator;                          // a floating window (hidden, state kept, in Focus Mode)
  const calcSelected = floatingMode ? panels.calculator : calcOn;
  const titles = { calculator: calcTitle, widgets: t("widgets.title") };

  const switchMode = useCallback(() => {
    focusModeBtn.current = true;
    setNotice(null);
    const next = floatingMode ? "docked" : "floating";
    win.setMode(next);
    if (next === "floating") { if (!widgetsOn && visible) ws.hide("bottom"); }
    else if (!visible) ws.show("bottom");
    save({ calculator: true, widgets: widgetsOn });
    setTab("calculator");
  // eslint-disable-next-line react-hooks/exhaustive-deps -- win methods are stable
  }, [floatingMode, widgetsOn, visible, ws, save, win.setMode]);
  // Keep the bottom region consistent with where the calculator is: a floating one leaves an empty region hidden; a floating preference that falls back to docked (no room) shows the region again.
  // Entering the fallback (no room) shows the region ONCE; afterwards the region's own close button closes the docked calculator for good (it is then switched off, so it never reopens by itself).
  const wasFallback = useRef(false);
  const showPending = useRef(false);
  useEffect(() => {
    if (!panels.calculator) { wasFallback.current = false; showPending.current = false; return; }
    if (ws.focusMode) return;
    const fallback = prefFloating && !floatingMode;
    if (floatingMode && visible && !widgetsOn) ws.hide("bottom");
    else if (fallback) {
      if (visible) showPending.current = false;
      else if (!wasFallback.current) { showPending.current = true; ws.show("bottom"); }
      else if (!showPending.current) save({ calculator: false, widgets: widgetsOn });
    }
    wasFallback.current = fallback;
  }, [panels.calculator, ws, floatingMode, prefFloating, visible, widgetsOn, save]);
  const [notice, setNotice] = useState<string | null>(null);
  const dockUnsafe = useCallback(() => {
    focusModeBtn.current = true;
    setNotice("calc.docked_unsafe");
    win.dock();
    if (!visible) ws.show("bottom");
    save({ calculator: true, widgets: widgetsOn });
    setTab("calculator");
  // eslint-disable-next-line react-hooks/exhaustive-deps -- win.dock is stable
  }, [visible, ws, save, widgetsOn, win.dock]);
  const closeFloating = useCallback(() => save({ calculator: false, widgets: widgetsOn }), [save, widgetsOn]);

  const calcContent = useMemo(
    () => <CalculatorPanel state={calcState} dispatch={calcDispatch} mode="docked" onToggleMode={narrow ? undefined : switchMode} floatBlocked={floatBlocked} notice={notice} focusRef={focusModeBtn} target={target} />,
    [calcState, calcDispatch, narrow, switchMode, floatBlocked, notice, target],
  );

  const tabs = useMemo<TabItem[]>(() => [
    ...(calcOn ? [{ id: "calculator", label: titles.calculator, content: calcContent }] : []),
    ...(widgetsOn ? [{ id: "widgets", label: titles.widgets, content: <WidgetsPanel /> }] : []),
  // eslint-disable-next-line react-hooks/exhaustive-deps -- titles derive from t and calc
  ], [calcOn, widgetsOn, calcContent, t]);
  const active: PanelId = tabs.some((x) => x.id === tab) ? tab : (tabs[0]?.id as PanelId | undefined) ?? "calculator";
  const single = tabs.length === 1 ? tabs[0] : undefined;
  const content = useMemo(
    () => (single ? single.content : <Tabs tabs={tabs} label={t("widgets.tabs")} value={active} onChange={(id) => setTab(id as PanelId)} testId="bottom-tabs" />),
    [single, tabs, active, t],
  );
  useWorkspaceRegion("bottom", { title: single ? single.label : t("workspace.bottom"), content });

  const toggle = useCallback((id: PanelId) => {
    const on = id === "calculator" ? calcSelected : widgetsOn;
    if (ws.focusMode) ws.setFocusMode(false);   // Focus Mode hides the region; choosing an entry leaves it so the screen matches the menu
    if (ws.focusMode && on) return;             // already part of the (hidden) layout: simply revealed
    // A floating calculator is not part of the region: it only needs its own on/off flag (the region is left alone).
    if (id === "calculator" && floatingMode) { save({ calculator: !on, widgets: widgetsOn }); return; }
    // Does anything dock in the region afterwards? (the calculator only when it is not floating)
    const keepsRegion = (n: Panels) => (!floatingMode && n.calculator) || n.widgets;
    if (!visible) { save({ calculator: id === "calculator" || (floatingMode && panels.calculator), widgets: id === "widgets" }); setTab(id); ws.show("bottom"); return; }
    if (on) {
      const next = { calculator: id === "calculator" ? false : calcSelected, widgets: id === "widgets" ? false : widgetsOn };
      save(next);
      if (!keepsRegion(next)) ws.hide("bottom");
      return;
    }
    save({ calculator: id === "calculator" || calcSelected, widgets: id === "widgets" || widgetsOn });
    setTab(id);
  }, [ws, visible, calcSelected, floatingMode, panels.calculator, widgetsOn, save]);

  const shown = (on: boolean) => on && !ws.focusMode;
  const floating = calcFloating && !ws.focusMode ? (
    <FloatingCalculator title={titles.calculator} pos={win.pos} onMove={win.setPos} onUnsafe={dockUnsafe} onDock={switchMode} onClose={closeFloating} focusRef={focusModeBtn}>
      <CalculatorPanel state={calcState} dispatch={calcDispatch} mode="floating" target={target} />
    </FloatingCalculator>
  ) : null;
  return [
    { id: "calculator", label: titles.calculator, checked: shown(calcSelected), region: "bottom", onSelect: () => toggle("calculator") },
    hasWidgets ? { id: "widgets", label: titles.widgets, checked: shown(widgetsOn), region: "bottom", onSelect: () => toggle("widgets") } : null,
    floating,
  ];
}
