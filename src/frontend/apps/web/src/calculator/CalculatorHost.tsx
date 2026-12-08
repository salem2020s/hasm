import { useI18n, useWorkspace, useWorkspaceToolBay, type ViewMenuItem } from "@hasm/ui";
import { useCallback, useMemo, useRef } from "react";
import { CalculatorPanel, useCalculatorState } from "./Calculator";
import { CALC_PLACEMENTS, FloatingCalculator, useCalcWindow, useFloatingFits, useNarrowViewport, type CalcFocusControl, type CalcMode, type CalcPlacement } from "./calcWindow";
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
  const fits = useFloatingFits();
  /** Phones use the bottom drawer (mobile path); on desktop the placement is the side dock or the floating window (the dock when the workspace is too small to float). */
  const active: CalcMode = narrow ? "mobile" : placement === "floating" && !fits ? "side" : placement;
  const focusRef = useRef<CalcFocusControl | null>(null);
  const choose = useCallback((next: CalcPlacement, control?: CalcFocusControl) => {
    if (control) focusRef.current = control;
    update({ placement: next });
    setOpen(true);
  }, [update, setOpen]);
  const close = useCallback(() => setOpen(false), [setOpen]);
  const docked = useMemo(() => (
    <CalculatorPanel state={state} dispatch={dispatch} mode={active} target={target}
      onToggleMode={narrow || !fits ? undefined : () => choose("floating", "calc-mode")}
      focusRef={focusRef} />
  ), [state, dispatch, active, target, narrow, fits, choose]);

  useWorkspaceToolBay(open && active === "side" ? { title, content: docked, onClose: close } : null);

  const places: ViewMenuItem[] = narrow ? [] : CALC_PLACEMENTS.filter((value) => fits || value !== "floating").map((value) => ({
    id: `calculator-${value}`,
    label: `${title} · ${t(`calc.placement.${value}`)}`,
    checked: open && placement === value && !ws.focusMode,
    onSelect: () => { if (ws.focusMode) ws.setFocusMode(false); choose(value); },
  }));

  const floating = open && active === "floating" && !ws.focusMode ? (
    <FloatingCalculator title={title} pos={pos} size={size} minimized={minimized} onChange={update}
      onDock={() => choose("side", "calc-mode")} onClose={close} focusRef={focusRef}>
      <CalculatorPanel state={state} dispatch={dispatch} mode="floating" target={target} />
    </FloatingCalculator>
  ) : null;

  return { title, active, docked, floating, places };
}
