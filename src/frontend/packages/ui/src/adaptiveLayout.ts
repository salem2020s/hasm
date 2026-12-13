/**
 * Adaptive Workspace layout state machine (UI roadmap slice 2; RM-4 tool column and height awareness). A PURE function: the shell's measured size plus the workspace flags go in,
 * the mode of every region comes out. No DOM, no React, no timers, so every width / height / panel / tool combination is unit-testable.
 *
 * The decision uses the size the shell ACTUALLY has (not the viewport breakpoint) and follows the approved folding order:
 *   1. navigation folds first: the 182px sidebar becomes a 56px icon rail when the editor would get less than 620px beside a panel (560px with no panel);
 *   2. the inline-end TOOL COLUMN (Learning Mode / Information tabs above a docked tool bay, R3 `#rail`) folds next: if, even with the rail, the editor would get less than MIN_EDITOR px,
 *      the column leaves the layout and becomes a modal drawer (a wide column therefore never squeezes the editor);
 *   3. a column the user folded stays a 44px strip.
 * The tool bay is the slot under the tabs that a tool (the calculator from RM-5, a test tool today) occupies; a column with only a tool in it is clamped to max(240, min(320, w - nav - 560)) (R3 adaptive.js).
 * The bottom region (Calculator / Widgets) is height-aware (RG-9): it is docked under the editor only while the editor keeps one business row and its action bar; otherwise its content moves into the
 * tool bay ("fallback-side") when the column fits beside the editor, or the region folds to its header strip ("folded"). It never takes width.
 * Below the phone breakpoint (`narrowViewport`) the existing mobile rules apply unchanged (navigation and panels are drawers).
 * `width: null` means "not measured" (no layout engine, first paint): nothing folds, which is the behaviour before this slice; `height: null`/undefined means the same for the height rule.
 */
export const ADAPTIVE_LIMITS = {
  /** Sidebar widths in CSS px (182px expanded, 56px collapsed). */
  navFull: 182,
  navCompact: 56,
  /** Width of a folded (collapsed) secondary panel strip. */
  foldedStrip: 44,
  /** Below this editor width the navigation folds to the rail. */
  minEditorPreferred: 620,
  /** Below this editor width a docked secondary panel becomes a drawer. */
  minEditor: 560,
  /** Extra room required to UNFOLD (compact -> full navigation, drawer -> docked panel); about one classic scrollbar plus margin. */
  hysteresis: 24,
  /** The vertical splitter between the editor and the column (.workspace-splitter-v, 0.375rem): it is part of the column's cost, so the editor minimum is a real 560. */
  splitter: 6,
  /** Smallest tool column when it holds only a tool (R3 adaptive.js: max(240, min(width, w - nav - 560))). */
  toolColumnMin: 240,
  /**
   * Block size the editor column must keep (top bar, page header, ONE business row and the sticky action bar). Derived from the journal at 960x600 (audit header 201 EN / 208 AR; line card and bar estimated, see RM-4-EVIDENCE.md section 6):
   * top bar 52 + header 208 (AR, worst case) + one line card ~96 + action bar ~56 = ~412, rounded up to 440 for focus rings and borders.
   */
  minEditorHeight: 440,
  /** The CSS cap of the docked bottom region (`max-block-size: 34vh`). */
  bottomMaxRatio: 0.34,
  /** One-line status bar height. */
  statusHeight: 28,
  /** Docked bottom region height when no size is given. */
  bottomDefault: 200,
} as const;

export type NavMode = "full" | "compact" | "drawer" | "hidden";
export type SecondaryMode = "none" | "docked" | "folded" | "drawer";
/** "fallback-side": not enough height for the docked region, its content is shown in the tool bay of the inline-end column (docked beside the editor, or, when the column does not fit, behind the column's strip / drawer, or inside a folded strip the user can open). */
export type BottomMode = "none" | "docked" | "drawer" | "fallback-side";

export interface AdaptiveInput {
  /** The shell's measured inline size in CSS px, or null while unmeasured. */
  width: number | null;
  /** True at/below the phone breakpoint (48rem): the pre-existing mobile behaviour. */
  narrowViewport: boolean;
  /** Focus Mode: optional chrome is hidden (state untouched). */
  focus: boolean;
  secondary: { visible: boolean; collapsed: boolean; size: number };
  bottom: { visible: boolean; /** Region height in px (default 200). */ size?: number };
  /** The shell's block size in CSS px (the visible viewport height), or null/undefined while unmeasured. */
  height?: number | null;
  /** Something occupies the tool bay (a registered tool): the inline-end column exists even when Learning Mode / Information are off. */
  tool?: { present: boolean };
  status?: { visible: boolean };
  /** Modes decided on the previous measurement: gives the 560/620 boundaries a small hysteresis so a scrollbar appearing or disappearing cannot make the layout flap. */
  previous?: { nav?: NavMode; secondary?: SecondaryMode; bottom?: BottomMode };
}

export interface AdaptiveLayout {
  nav: NavMode;
  secondary: SecondaryMode;
  bottom: BottomMode;
  /** Width the secondary panel occupies in the flow (0 for none/drawer). */
  secondaryWidth: number;
  /** Width left for the editor, or null while unmeasured. */
  editorWidth: number | null;
  /** True when the column's tool bay is used (a registered tool, or the bottom region in "fallback-side"). */
  toolBay: boolean;
  /** Block size the docked bottom region takes in the flow (0 for none/folded/fallback-side/drawer). */
  bottomHeight: number;
}

interface ColumnSolution { nav: NavMode; secondary: SecondaryMode; secondaryWidth: number; editorWidth: number | null }

/** Width rules (folding order) for a column that is `wanted`, `folded` (a strip) and asks for `asked` px; `bay` clamps it to the tool-column range. */
function solveColumn(i: AdaptiveInput, wanted: boolean, folded: boolean, asked: number, bay: boolean): ColumnSolution {
  const L = ADAPTIVE_LIMITS;
  if (i.width === null) return { nav: "full", secondary: !wanted ? "none" : folded ? "folded" : "docked", secondaryWidth: asked, editorWidth: null };
  const w = i.width;
  // With a panel the editor should keep the preferred width; with none the rail is only needed below the hard minimum, so tablets (820px) keep the full sidebar (mobile-shell contract).
  const navNeed = (asked > 0 ? L.minEditorPreferred : L.minEditor) + (i.previous?.nav === "compact" ? L.hysteresis : 0);
  const nav: NavMode = w - L.navFull - asked >= navNeed ? "full" : "compact";
  const navW = nav === "full" ? L.navFull : L.navCompact;
  if (!wanted) return { nav, secondary: "none", secondaryWidth: 0, editorWidth: w - navW };
  if (folded) return { nav, secondary: "folded", secondaryWidth: L.foldedStrip, editorWidth: w - navW - L.foldedStrip };
  // Room the column may take while the editor keeps its minimum (the splitter included). The hysteresis applies to the DECISION only, never to the width, so the width does not jump when the previous mode changes.
  const room = w - navW - L.splitter - L.minEditor;
  const hyst = i.previous?.secondary === "drawer" ? L.hysteresis : 0;
  if (room < (bay ? L.toolColumnMin : asked) + hyst) return { nav, secondary: "drawer", secondaryWidth: 0, editorWidth: w - navW };
  const width = bay ? Math.min(asked, room) : asked;
  return { nav, secondary: "docked", secondaryWidth: width, editorWidth: w - navW - L.splitter - width };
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
      toolBay: false,
      bottomHeight: 0,
    };
  }
  const bottomVisible = !i.focus && i.bottom.visible;
  if (i.focus) return { nav: "hidden", secondary: "none", bottom: bottomVisible ? "docked" : "none", secondaryWidth: 0, editorWidth: i.width, toolBay: false, bottomHeight: 0 };
  const hasTool = i.tool?.present === true;
  const sec = i.secondary;
  const folded = sec.visible && sec.collapsed;   // a folded Learning/Information column is a strip: a tool in it is hidden with it (state kept)
  const wants = sec.visible || hasTool;
  const asked = !wants ? 0 : folded ? L.foldedStrip : sec.size;
  const col = solveColumn(i, wants, folded, asked, hasTool);
  const done = (c: ColumnSolution, bottom: BottomMode, toolBay: boolean, bottomHeight: number): AdaptiveLayout => ({ ...c, bottom, toolBay, bottomHeight });
  if (!bottomVisible) return done(col, "none", hasTool && !folded && col.secondary === "docked", 0);

  // Height rule (RG-9): the docked bottom region must leave the editor one business row and the action bar.
  const h = i.height ?? null;
  const bottomH = Math.round(Math.min(i.bottom.size ?? L.bottomDefault, (h ?? Infinity) * L.bottomMaxRatio));
  const status = i.status?.visible ? L.statusHeight : 0;
  const prev = i.previous?.bottom;
  const need = L.minEditorHeight + (prev === "fallback-side" ? L.hysteresis : 0);
  if (h === null || h - bottomH - status >= need) return done(col, "docked", hasTool && !folded && col.secondary === "docked", bottomH);
  // Never leave the user's tool unreachable: the content always goes to the column's bay. A column that fits docks; one that does not is the strip + drawer (it opens on demand); a folded column keeps its strip.
  if (folded) return done(col, "fallback-side", false, 0);
  return done(solveColumn(i, true, false, sec.size, true), "fallback-side", true, 0);
}
