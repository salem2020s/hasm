import { describe, expect, it } from "vitest";
import { ADAPTIVE_LIMITS as L, computeAdaptiveLayout, type AdaptiveInput } from "./adaptiveLayout";

const base: AdaptiveInput = {
  width: 1920, narrowViewport: false, focus: false,
  secondary: { visible: false, collapsed: false, size: 320 },
  bottom: { visible: false },
};
const run = (p: Partial<AdaptiveInput> & { sec?: Partial<AdaptiveInput["secondary"]> }) => {
  const { sec, ...rest } = p;
  return computeAdaptiveLayout({ ...base, ...rest, secondary: { ...base.secondary, ...(sec ?? {}) } });
};

describe("adaptive layout state machine", () => {
  it("nothing visible: the navigation is full while the editor keeps at least the preferred width, then folds to the rail", () => {
    expect(run({ width: 1920 }).nav).toBe("full");
    expect(run({ width: L.navFull + L.minEditor }).nav).toBe("full");                     // exactly enough (no panel: the hard minimum)
    expect(run({ width: L.navFull + L.minEditor - 1 }).nav).toBe("compact");              // one pixel less: navigation folds first
    expect(run({ width: 820 }).nav).toBe("full");                                         // tablet contract (e2e mobile-shell): no panel, 820px keeps the sidebar
    expect(run({ width: 1024 }).nav).toBe("full");                                        // landscape tablet
    expect(run({ width: 780 }).nav).toBe("compact");
    expect(run({ width: 780 }).editorWidth).toBe(780 - L.navCompact);
    expect(run({ width: L.navFull + L.minEditorPreferred - 1, sec: { visible: true, size: 0 + 1 } }).nav).toBe("compact");   // with a panel the preferred 620 applies
  });

  it("a docked panel takes width from the editor and folds the navigation before it folds itself", () => {
    const r1366 = run({ width: 1366, sec: { visible: true } });
    expect(r1366).toMatchObject({ nav: "full", secondary: "docked", secondaryWidth: 320, editorWidth: 1366 - 240 - 320 });
    const r1100 = run({ width: 1100, sec: { visible: true } });
    expect(r1100).toMatchObject({ nav: "compact", secondary: "docked", editorWidth: 1100 - 56 - 320 });   // navigation folded first, panel still docked
    const r960 = run({ width: 960, sec: { visible: true } });
    expect(r960).toMatchObject({ nav: "compact", secondary: "docked", editorWidth: 960 - 56 - 320 });
  });

  it("the panel becomes a drawer only when even the rail leaves the editor under the minimum", () => {
    expect(run({ width: L.navCompact + 320 + L.minEditor, sec: { visible: true } }).secondary).toBe("docked");       // exactly the minimum
    const r = run({ width: L.navCompact + 320 + L.minEditor - 1, sec: { visible: true } });
    expect(r).toMatchObject({ secondary: "drawer", secondaryWidth: 0, nav: "compact", editorWidth: L.navCompact + 320 + L.minEditor - 1 - L.navCompact });
  });

  it("wide panel (640): docked on a big window, folded navigation at 1366, drawer at 960 and below", () => {
    expect(run({ width: 1920, sec: { visible: true, size: 640 } })).toMatchObject({ nav: "full", secondary: "docked" });
    expect(run({ width: 1366, sec: { visible: true, size: 640 } })).toMatchObject({ nav: "compact", secondary: "docked", editorWidth: 1366 - 56 - 640 });
    expect(run({ width: 960, sec: { visible: true, size: 640 } }).secondary).toBe("drawer");
    expect(run({ width: 700, sec: { visible: true, size: 240 } }).secondary).toBe("drawer");
  });

  it("a folded panel is a 44px strip, never a drawer, whatever the width", () => {
    for (const width of [2000, 1366, 960, 700]) {
      const r = run({ width, sec: { visible: true, collapsed: true } });
      expect(r.secondary).toBe("folded");
      expect(r.secondaryWidth).toBe(L.foldedStrip);
    }
    expect(run({ width: 1366, sec: { visible: true, collapsed: true } }).nav).toBe("full");
  });

  it("the bottom region is docked under the editor and never takes width or changes the navigation or the panel", () => {
    const without = run({ width: 1100, sec: { visible: true } });
    const withBottom = run({ width: 1100, sec: { visible: true }, bottom: { visible: true } });
    expect(withBottom.bottom).toBe("docked");
    expect({ ...withBottom, bottom: "x" }).toEqual({ ...without, bottom: "x" });
    expect(run({ width: 960, bottom: { visible: true } }).bottom).toBe("docked");
  });

  it("Focus Mode hides navigation and the panel but keeps the bottom state untouched in the input (the frame hides it)", () => {
    const r = run({ width: 1366, focus: true, sec: { visible: true }, bottom: { visible: true } });
    expect(r).toMatchObject({ nav: "hidden", secondary: "none", bottom: "none", secondaryWidth: 0 });
    expect(run({ width: 1366, focus: false, sec: { visible: true }, bottom: { visible: true } }).bottom).toBe("docked");
  });

  it("narrow viewport (phone): the previous behaviour, navigation and visible panels are drawers whatever the measured width", () => {
    const r = run({ width: 700, narrowViewport: true, sec: { visible: true }, bottom: { visible: true } });
    expect(r).toMatchObject({ nav: "drawer", secondary: "drawer", bottom: "drawer" });
    expect(run({ width: 700, narrowViewport: true }).secondary).toBe("none");
  });

  it("unmeasured width (no layout engine, first paint): nothing folds and the editor width is unknown", () => {
    expect(run({ width: null, sec: { visible: true, size: 640 }, bottom: { visible: true } })).toEqual({ nav: "full", secondary: "docked", bottom: "docked", secondaryWidth: 640, editorWidth: null });
    expect(run({ width: null, sec: { visible: true, collapsed: true } }).secondary).toBe("folded");
  });

  it("is monotonic: shrinking the window never un-folds anything (nav: full > compact; panel: docked > drawer)", () => {
    const rank = { nav: { full: 0, compact: 1 }, panel: { docked: 0, drawer: 1 } } as const;
    for (const size of [240, 320, 480, 640]) {
      let prevNav = 0, prevPanel = 0;
      for (let width = 2200; width >= 600; width -= 8) {
        const r = run({ width, sec: { visible: true, size } });
        const n = rank.nav[r.nav as "full" | "compact"], p = rank.panel[r.secondary as "docked" | "drawer"];
        expect(n).toBeGreaterThanOrEqual(prevNav);
        expect(p).toBeGreaterThanOrEqual(prevPanel);
        // the editor is never narrower than the minimum while the panel is docked, and navigation never folds without need
        if (r.secondary === "docked") expect(r.editorWidth!).toBeGreaterThanOrEqual(L.minEditor);
        prevNav = n; prevPanel = p;
      }
    }
  });

  it("is deterministic and independent of the previous state (same input, same output)", () => {
    const input = { width: 1234, sec: { visible: true, size: 400 }, bottom: { visible: true } };
    expect(run(input)).toEqual(run(input));
  });

  it("hysteresis: once folded, the panel and the navigation need 24px more room to unfold, so a scrollbar flap cannot make them flip", () => {
    const edge = L.navCompact + 320 + L.minEditor;
    const docked = (width: number, previous?: AdaptiveInput["previous"]) => run({ width, sec: { visible: true }, previous }).secondary;
    expect(docked(edge)).toBe("docked");
    expect(docked(edge - 1)).toBe("drawer");
    expect(docked(edge, { secondary: "drawer" })).toBe("drawer");                   // was a drawer: stays one at the boundary
    expect(docked(edge + L.hysteresis - 1, { secondary: "drawer" })).toBe("drawer");
    expect(docked(edge + L.hysteresis, { secondary: "drawer" })).toBe("docked");
    expect(docked(edge - 1, { secondary: "docked" })).toBe("drawer");               // folding is not delayed
    const navEdge = L.navFull + L.minEditor;
    expect(run({ width: navEdge, previous: { nav: "compact" } }).nav).toBe("compact");
    expect(run({ width: navEdge + L.hysteresis, previous: { nav: "compact" } }).nav).toBe("full");
  });
});
