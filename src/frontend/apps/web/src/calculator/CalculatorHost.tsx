import { useI18n, useWorkspace, useWorkspaceToolBay, type ViewMenuItem } from "@hasm/ui";
import { useCallback, useLayoutEffect, useMemo, useRef, useState } from "react";
import { CalculatorPanel, useCalculatorState } from "./Calculator";
import { CALC_PLACEMENTS, automaticDefaultClears, FloatingCalculator, useCalcWindow, useFloatingFits, useNarrowViewport, type CalcFocusControl, type CalcMode, type CalcPlacement } from "./calcWindow";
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
  /** An explicit choice in this session (menu or Float button) is the user's responsibility and may overlap fields; only the AUTOMATIC floating default (restored preference, no saved position or size) must clear the essential entry fields, otherwise the side dock opens instead (D-498). */
  const explicit = useRef(false);
  const [declined, setDeclined] = useState(false);
  const automatic = open && !narrow && placement === "floating" && fits && !pos && !size && !minimized && !explicit.current;
  useLayoutEffect(() => {
    if (!automatic) { setDeclined(false); return; }
    setDeclined((was) => was || !automaticDefaultClears());
    const onResize = () => setDeclined((was) => was || !automaticDefaultClears());
    window.addEventListener("resize", onResize);
    let frame = 0;   // the entry form may open or close after the window: measure again once per frame of changes inside the content area
    const observer = typeof MutationObserver !== "undefined" ? new MutationObserver(() => { cancelAnimationFrame(frame); frame = requestAnimationFrame(onResize); }) : null;
    const content = document.getElementById("content");
    if (content) observer?.observe(content, { childList: true, subtree: true });
    return () => { window.removeEventListener("resize", onResize); observer?.disconnect(); cancelAnimationFrame(frame); };
  }, [automatic]);
  /** Phones use the bottom drawer (mobile path); on desktop the placement is the side dock or the floating window (the dock when the workspace is too small to float or the automatic default cannot clear the entry fields). */
  const active: CalcMode = narrow ? "mobile" : placement === "floating" && (!fits || (automatic && declined)) ? "side" : placement;
  const focusRef = useRef<CalcFocusControl | null>(null);
  const choose = useCallback((next: CalcPlacement, control?: CalcFocusControl) => {
    if (control) focusRef.current = control;
    explicit.current = next === "floating";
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
    <FloatingCalculator strict={!explicit.current} title={title} pos={pos} size={size} minimized={minimized} onChange={update}
      onDock={() => choose("side", "calc-mode")} onClose={close} focusRef={focusRef}>
      <CalculatorPanel state={state} dispatch={dispatch} mode="floating" target={target} />
    </FloatingCalculator>
  ) : null;

  return { title, active, docked, floating, places };
}
