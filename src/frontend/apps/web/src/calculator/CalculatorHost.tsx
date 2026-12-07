import { useI18n, useWorkspace, useWorkspaceToolBay, type ViewMenuItem } from "@hasm/ui";
import { useCallback, useMemo, useRef } from "react";
import { CalculatorPanel, useCalculatorState } from "./Calculator";
import { CALC_PLACEMENTS, FloatingCalculator, useCalcWindow, useNarrowViewport, type CalcFocusControl, type CalcPlacement } from "./calcWindow";
import { useInsertTarget } from "./insertTarget";

/** One calculator session, with the same exact state and insertion target in every placement. */
export function useCalculatorHost(open: boolean, setOpen: (open: boolean) => void) {
  const { t } = useI18n();
  const ws = useWorkspace();
  const title = t("calc.title");
  const { state, dispatch } = useCalculatorState();
  const target = useInsertTarget();
  const { placement, pos, size, minimized, update } = useCalcWindow();
  const narrow = useNarrowViewport();
  const active = narrow ? "bottom" : placement;
  const focusRef = useRef<CalcFocusControl | null>(null);
  const choose = useCallback((next: CalcPlacement, control?: CalcFocusControl) => {
    if (control) focusRef.current = control;
    update({ placement: next });
    setOpen(true);
  }, [update, setOpen]);
  const close = useCallback(() => setOpen(false), [setOpen]);
  const docked = useMemo(() => (
    <CalculatorPanel state={state} dispatch={dispatch} mode={active} target={target}
      onToggleMode={narrow ? undefined : () => choose("floating", "calc-mode")}
      onOtherDock={narrow ? undefined : () => choose(active === "side" ? "bottom" : "side", "calc-placement")}
      focusRef={focusRef} />
  ), [state, dispatch, active, target, narrow, choose]);

  useWorkspaceToolBay(open && active === "side" ? { title, content: docked, onClose: close } : null);

  const places: ViewMenuItem[] = narrow ? [] : CALC_PLACEMENTS.map((value) => ({
    id: `calculator-${value}`,
    label: `${title} · ${t(`calc.placement.${value}`)}`,
    checked: open && placement === value && !ws.focusMode,
    onSelect: () => { if (ws.focusMode) ws.setFocusMode(false); choose(value); },
  }));

  const floating = open && active === "floating" && !ws.focusMode ? (
    <FloatingCalculator title={title} pos={pos} size={size} minimized={minimized} onChange={update}
      onDock={() => choose("side", "calc-mode")} onBottom={() => choose("bottom", "calc-placement")} onClose={close} focusRef={focusRef}>
      <CalculatorPanel state={state} dispatch={dispatch} mode="floating" target={target} />
    </FloatingCalculator>
  ) : null;

  return { title, active, docked, floating, places };
}
