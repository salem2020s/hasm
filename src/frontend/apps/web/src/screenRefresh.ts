import { useEffect, useLayoutEffect, useRef } from "react";
import { registerScreenAction } from "./commands/screenBinding";

/**
 * A list screen calls this with its own reload (R5-3b, D-432). While the screen is mounted and `enabled`, the command "Refresh this list" is available and runs that reload; on unmount it is removed.
 * Call it unconditionally above the screen's early returns; `reload` must handle its own errors (the page loaders set their load-error state) and is read at the moment of choosing.
 */
export function useScreenRefresh(reload: () => unknown, enabled = true): void {
  const latest = useRef(reload);
  latest.current = reload;
  useEffect(() => {
    if (!enabled) return;
    return registerScreenAction("refresh", () => { void Promise.resolve(latest.current()).catch(() => undefined); });
  }, [enabled]);
}

/** Exposes the same editor-opening action and availability as the active list's New button. */
export function useScreenCreate(openEditor: () => void, enabled: boolean): void {
  const latest = useRef(openEditor);
  latest.current = openEditor;
  useLayoutEffect(() => {
    if (!enabled) return;
    return registerScreenAction("create", () => latest.current());
  }, [enabled]);
}
