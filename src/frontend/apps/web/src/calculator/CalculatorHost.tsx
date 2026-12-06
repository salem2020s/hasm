import { useI18n, useWorkspace, useWorkspaceToolBay, type ViewMenuItem } from "@hasm/ui";
import { useCallback, useMemo, useRef, useState } from "react";
import { CalculatorPanel, useCalculatorState } from "./Calculator";
import { CALC_PLACEMENTS, FloatingCalculator, useCalcWindow, useFloatRoom, useNarrowViewport, type CalcFocusControl, type CalcPlacement } from "./calcWindow";
import { useInsertTarget } from "./insertTarget";

/** One calculator session, with the same exact state and insertion target in every placement. */
export function useCalculatorHost(open: boolean, setOpen: (open: boolean) => void) {
  const { t } = useI18n();
  const ws = useWorkspace();
  const title = t("calc.title");
  const { state, dispatch } = useCalculatorState();
  const target = useInsertTarget();
  const { placement, pos, setPlacement, setPos, dock } = useCalcWindow();
  const narrow = useNarrowViewport();
  const room = useFloatRoom(!ws.layout.secondary.visible);
  const floatBlocked = narrow || !room;
  const active = narrow ? "bottom" : placement === "floating" && !room ? "side" : placement;
  const focusRef = useRef<CalcFocusControl | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const choose = useCallback((next: CalcPlacement, control?: CalcFocusControl) => {
    if (control) focusRef.current = control;
    setNotice(null);
    setPlacement(next);
    setOpen(true);
  }, [setPlacement, setOpen]);
  const close = useCallback(() => setOpen(false), [setOpen]);
  const dockUnsafe = useCallback(() => {
    focusRef.current = "calc-mode";
    setNotice("calc.docked_unsafe");
    dock();
  }, [dock]);

  const docked = useMemo(() => (
    <CalculatorPanel state={state} dispatch={dispatch} mode={active} target={target}
      onToggleMode={narrow ? undefined : () => choose("floating", "calc-mode")}
      onOtherDock={narrow ? undefined : () => choose(active === "side" ? "bottom" : "side", "calc-placement")}
      floatBlocked={floatBlocked} focusRef={focusRef}
      notice={notice ?? (placement === "floating" && floatBlocked ? "calc.float_no_room" : null)} />
  ), [state, dispatch, active, target, narrow, choose, floatBlocked, notice, placement]);

  useWorkspaceToolBay(open && active === "side" ? { title, content: docked, onClose: close } : null);

  const places: ViewMenuItem[] = narrow ? [] : CALC_PLACEMENTS.map((value) => ({
    id: `calculator-${value}`,
    label: `${title} · ${t(`calc.placement.${value}`)}`,
    checked: open && placement === value && !ws.focusMode,
    onSelect: () => { if (ws.focusMode) ws.setFocusMode(false); choose(value); },
  }));

  const floating = open && active === "floating" && !ws.focusMode ? (
    <FloatingCalculator title={title} pos={pos} onMove={setPos} onUnsafe={dockUnsafe}
      onDock={() => choose("side", "calc-mode")} onBottom={() => choose("bottom", "calc-placement")} onClose={close} focusRef={focusRef}>
      <CalculatorPanel state={state} dispatch={dispatch} mode="floating" target={target} />
    </FloatingCalculator>
  ) : null;

  return { title, active, docked, floating, places };
}
