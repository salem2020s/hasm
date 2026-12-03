/**
 * Adaptive Workspace layout state machine (UI roadmap slice 2). A PURE function: the shell's measured width plus the workspace flags go in,
 * the mode of every region comes out. No DOM, no React, no timers, so every width / panel / tool combination is unit-testable.
 *
 * The decision uses the width the shell ACTUALLY has (not the viewport breakpoint) and follows the approved folding order:
 *   1. navigation folds first: the 15rem sidebar becomes a 56px icon rail when the editor would get less than 620px beside a panel (560px with no panel);
 *   2. the secondary panel (Learning Mode / Information) folds next: if, even with the rail, the editor would get less than MIN_EDITOR px,
 *      the panel leaves the layout and becomes a modal drawer (a wide panel therefore never squeezes the editor);
 *   3. a panel the user folded stays a 44px strip; the bottom region (Calculator / Widgets) never takes width, it is docked under the editor.
 * Below the phone breakpoint (`narrowViewport`) the existing mobile rules apply unchanged (navigation and panels are drawers).
 * `width: null` means "not measured" (no layout engine, first paint): nothing folds, which is the behaviour before this slice.
 */
export const ADAPTIVE_LIMITS = {
  /** Sidebar widths in CSS px (15rem full, icon rail compact). */
  navFull: 240,
  navCompact: 56,
  /** Width of a folded (collapsed) secondary panel strip. */
  foldedStrip: 44,
  /** Below this editor width the navigation folds to the rail. */
  minEditorPreferred: 620,
  /** Below this editor width a docked secondary panel becomes a drawer. */
  minEditor: 560,
  /** Extra room required to UNFOLD (compact -> full navigation, drawer -> docked panel); about one classic scrollbar plus margin. */
  hysteresis: 24,
} as const;

export type NavMode = "full" | "compact" | "drawer" | "hidden";
export type SecondaryMode = "none" | "docked" | "folded" | "drawer";
export type BottomMode = "none" | "docked" | "drawer";

export interface AdaptiveInput {
  /** The shell's measured inline size in CSS px, or null while unmeasured. */
  width: number | null;
  /** True at/below the phone breakpoint (48rem): the pre-existing mobile behaviour. */
  narrowViewport: boolean;
  /** Focus Mode: optional chrome is hidden (state untouched). */
  focus: boolean;
  secondary: { visible: boolean; collapsed: boolean; size: number };
  bottom: { visible: boolean };
  /** Modes decided on the previous measurement: gives the 560/620 boundaries a small hysteresis so a scrollbar appearing or disappearing cannot make the layout flap. */
  previous?: { nav?: NavMode; secondary?: SecondaryMode };
}

export interface AdaptiveLayout {
  nav: NavMode;
  secondary: SecondaryMode;
  bottom: BottomMode;
  /** Width the secondary panel occupies in the flow (0 for none/drawer). */
  secondaryWidth: number;
  /** Width left for the editor, or null while unmeasured. */
  editorWidth: number | null;
}

export function computeAdaptiveLayout(i: AdaptiveInput): AdaptiveLayout {
  const L = ADAPTIVE_LIMITS;
  if (i.narrowViewport) {
    // Phone rules (unchanged): the latest opened of secondary/bottom is the drawer; the frame decides which one, so both report "drawer" when visible and not hidden by focus.
    return {
      nav: "drawer",
      secondary: !i.focus && i.secondary.visible ? "drawer" : "none",
      bottom: !i.focus && i.bottom.visible ? "drawer" : "none",
      secondaryWidth: 0,
      editorWidth: i.width,
    };
  }
  const bottom: BottomMode = !i.focus && i.bottom.visible ? "docked" : "none";
  if (i.focus) return { nav: "hidden", secondary: "none", bottom, secondaryWidth: 0, editorWidth: i.width };
  const wantsSecondary = i.secondary.visible;
  const folded = wantsSecondary && i.secondary.collapsed;
  const asked = !wantsSecondary ? 0 : folded ? L.foldedStrip : i.secondary.size;
  if (i.width === null) {
    return { nav: "full", secondary: !wantsSecondary ? "none" : folded ? "folded" : "docked", bottom, secondaryWidth: asked, editorWidth: null };
  }
  const w = i.width;
  // With a panel the editor should keep the preferred width; with none the rail is only needed below the hard minimum, so tablets (820px) keep the full sidebar (mobile-shell contract).
  const navNeed = (asked > 0 ? L.minEditorPreferred : L.minEditor) + (i.previous?.nav === "compact" ? L.hysteresis : 0);
  const nav: NavMode = w - L.navFull - asked >= navNeed ? "full" : "compact";
  const navW = nav === "full" ? L.navFull : L.navCompact;
  if (!wantsSecondary) return { nav, secondary: "none", bottom, secondaryWidth: 0, editorWidth: w - navW };
  if (folded) return { nav, secondary: "folded", bottom, secondaryWidth: L.foldedStrip, editorWidth: w - navW - L.foldedStrip };
  const panelNeed = L.minEditor + (i.previous?.secondary === "drawer" ? L.hysteresis : 0);
  if (w - navW - asked < panelNeed) return { nav, secondary: "drawer", bottom, secondaryWidth: 0, editorWidth: w - navW };
  return { nav, secondary: "docked", bottom, secondaryWidth: asked, editorWidth: w - navW - asked };
}
