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
    expect(r1366).toMatchObject({ nav: "full", secondary: "docked", secondaryWidth: 320, editorWidth: 1366 - 240 - 320 - L.splitter });
    const r1100 = run({ width: 1100, sec: { visible: true } });
    expect(r1100).toMatchObject({ nav: "compact", secondary: "docked", editorWidth: 1100 - 56 - 320 - L.splitter });   // navigation folded first, panel still docked
    const r960 = run({ width: 960, sec: { visible: true } });
    expect(r960).toMatchObject({ nav: "compact", secondary: "docked", editorWidth: 960 - 56 - 320 - L.splitter });   // the 6 px splitter is part of the column's cost: 578
  });

  it("the panel becomes a drawer only when even the rail leaves the editor under the minimum", () => {
    expect(run({ width: L.navCompact + L.splitter + 320 + L.minEditor, sec: { visible: true } }).secondary).toBe("docked");       // exactly the minimum
    const r = run({ width: L.navCompact + L.splitter + 320 + L.minEditor - 1, sec: { visible: true } });
    expect(r).toMatchObject({ secondary: "drawer", secondaryWidth: 0, nav: "compact", editorWidth: L.splitter + 320 + L.minEditor - 1 });
  });

  it("wide panel (640): docked on a big window, folded navigation at 1366, drawer at 960 and below", () => {
    expect(run({ width: 1920, sec: { visible: true, size: 640 } })).toMatchObject({ nav: "full", secondary: "docked" });
    expect(run({ width: 1366, sec: { visible: true, size: 640 } })).toMatchObject({ nav: "compact", secondary: "docked", editorWidth: 1366 - 56 - 640 - L.splitter });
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
    expect({ ...withBottom, bottom: "x", bottomHeight: 0 }).toEqual({ ...without, bottom: "x" });   // only the docked height differs
    expect(withBottom.bottomHeight).toBe(200);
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
    expect(run({ width: null, sec: { visible: true, size: 640 }, bottom: { visible: true } })).toEqual({ nav: "full", secondary: "docked", bottom: "docked", secondaryWidth: 640, editorWidth: null, toolBay: false, bottomHeight: 200 });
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
    const edge = L.navCompact + L.splitter + 320 + L.minEditor;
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

  // ---- RM-4: inline-end tool column with a tool bay, state matrix S0..S4, height-aware bottom region ----
  const tool = { present: true };
  const VP = { "1920x1080": [1920, 1080], "1366x768": [1366, 768], "960x600": [960, 600] } as const;

  it("S0 no tools: no column, the editor has everything beside the navigation (1680 / 1126 / 720 at 1920 / 1366 / 960)", () => {
    expect(run({ width: 1920 })).toMatchObject({ secondary: "none", toolBay: false, bottom: "none", nav: "full", editorWidth: 1680 });
    expect(run({ width: 1366 })).toMatchObject({ secondary: "none", nav: "full", editorWidth: 1126 });
    expect(run({ width: 960 })).toMatchObject({ secondary: "none", nav: "full", editorWidth: 720 });
  });

  it("S1 a tool alone opens the column at 320 (R3 default) and occupies the bay; editor 1354 / 800 / 578 with the splitter (nav full, full, compact)", () => {
    const exp = { "1920x1080": { nav: "full", editor: 1354 }, "1366x768": { nav: "full", editor: 800 }, "960x600": { nav: "compact", editor: 578 } } as const;
    for (const [name, [w]] of Object.entries(VP)) {
      const r = run({ width: w, tool });
      const e = exp[name as keyof typeof exp];
      expect(r, name).toMatchObject({ secondary: "docked", secondaryWidth: 320, toolBay: true, nav: e.nav });
      expect(r.editorWidth, name).toBe(e.editor);   // the engine already subtracts the 6 px splitter: the measured editor
    }
  });

  it("S2 Learning + Information + a tool share ONE column (the tool bay is under the tabs): the same widths as the column alone", () => {
    for (const w of [1920, 1366, 960]) expect(run({ width: w, sec: { visible: true }, tool })).toMatchObject({ secondary: "docked", secondaryWidth: 320, toolBay: true });
    expect(run({ width: 1366, sec: { visible: true }, tool }).editorWidth).toBe(run({ width: 1366, sec: { visible: true } }).editorWidth);
  });

  it("S3 the bottom option at 1920 and 1366 stays docked (200 px, never more than 34% of the height); the column is not needed", () => {
    expect(run({ width: 1920, height: 1080, bottom: { visible: true } })).toMatchObject({ bottom: "docked", bottomHeight: 200, secondary: "none", toolBay: false });
    expect(run({ width: 1366, height: 768, bottom: { visible: true } })).toMatchObject({ bottom: "docked", bottomHeight: 200 });
    expect(run({ width: 1366, height: 768, sec: { visible: true }, bottom: { visible: true } })).toMatchObject({ bottom: "docked", bottomHeight: 200, secondary: "docked" });
  });

  it("S4 floating is not a region: nothing visible, nothing reserved (the floating window is a portal)", () => {
    expect(run({ width: 1366, height: 768 })).toMatchObject({ secondary: "none", bottom: "none", toolBay: false, bottomHeight: 0 });
  });

  it("tool-only column width: max(240, min(320, w - nav - 560)); the column becomes a drawer when even 240 leaves the editor under 560", () => {
    const at = (w: number, previous?: AdaptiveInput["previous"]) => run({ width: w, tool, previous });
    expect(at(L.navCompact + L.splitter + 320 + L.minEditor)).toMatchObject({ secondary: "docked", secondaryWidth: 320 });
    expect(at(L.navCompact + L.splitter + 300 + L.minEditor)).toMatchObject({ secondary: "docked", secondaryWidth: 300, editorWidth: L.minEditor });
    expect(at(L.navCompact + L.splitter + 240 + L.minEditor)).toMatchObject({ secondary: "docked", secondaryWidth: 240, editorWidth: L.minEditor });
    expect(at(L.navCompact + L.splitter + 240 + L.minEditor - 1)).toMatchObject({ secondary: "drawer", secondaryWidth: 0 });
    // hysteresis applies to the clamped column too: once a drawer it needs 24 px more, and is released well before it is full width
    expect(at(880, { secondary: "drawer" })).toMatchObject({ secondary: "drawer" });
    expect(at(885, { secondary: "drawer" })).toMatchObject({ secondary: "drawer" });
    expect(at(886, { secondary: "drawer" })).toMatchObject({ secondary: "docked", secondaryWidth: 264, editorWidth: 560 });
    // N5: the width does not depend on the previous mode (no jump on an unrelated re-render)
    for (const w of [886, 900, 940, 1000]) { const fromDrawer = at(w, { secondary: "drawer" }), fromDocked = at(w, { secondary: "docked" }); expect(fromDrawer.secondary).toBe("docked"); expect(fromDrawer.secondaryWidth, String(w)).toBe(fromDocked.secondaryWidth); }
    // without a tool the Learning/Information column keeps its own width (no clamp): unchanged behaviour
    expect(run({ width: L.navCompact + 300 + L.minEditor, sec: { visible: true } }).secondary).toBe("drawer");
  });

  it("a folded Learning/Information column stays a 44 px strip even with a tool (the tool is hidden with it, its state is kept)", () => {
    expect(run({ width: 1366, sec: { visible: true, collapsed: true }, tool })).toMatchObject({ secondary: "folded", secondaryWidth: L.foldedStrip, toolBay: false });
  });

  it("phone and Focus Mode ignore the tool bay (existing rules unchanged)", () => {
    expect(run({ width: 700, narrowViewport: true, tool })).toMatchObject({ secondary: "none", toolBay: false });
    expect(run({ width: 1920, focus: true, tool })).toMatchObject({ nav: "hidden", secondary: "none", toolBay: false });
  });

  describe("height-aware bottom region (RG-9)", () => {
    const b = (width: number, height: number, extra: Partial<AdaptiveInput> & { sec?: Partial<AdaptiveInput["secondary"]> } = {}) => run({ width, height, bottom: { visible: true }, ...extra });
    it("960x600: not enough height for the editor row + action bar, so the content moves to the tool bay (the column fits)", () => {
      expect(b(960, 600)).toMatchObject({ bottom: "fallback-side", bottomHeight: 0, secondary: "docked", toolBay: true, secondaryWidth: 320, nav: "compact", editorWidth: 960 - 56 - 320 - L.splitter });
      expect(b(960, 600, { sec: { visible: true } })).toMatchObject({ bottom: "fallback-side", secondary: "docked", toolBay: true });
    });
    it("the exact boundary: docked needs height - bottom - status >= 440; one pixel less falls back", () => {
      expect(b(1366, 640).bottom).toBe("docked");           // 640 - 200 = 440
      expect(b(1366, 639).bottom).toBe("fallback-side");
      expect(b(1366, 668, { status: { visible: true } }).bottom).toBe("docked");   // 668 - 200 - 28 = 440
      expect(b(1366, 667, { status: { visible: true } }).bottom).toBe("fallback-side");
    });
    it("the region height is capped at 34% of the height", () => {
      expect(b(1920, 1000, { bottom: { visible: true, size: 480 } }).bottomHeight).toBe(340);
    });
    it("hysteresis: once folded/fallback the region needs 24 px more height to dock again", () => {
      expect(b(1366, 640, { previous: { bottom: "fallback-side" } }).bottom).toBe("fallback-side");
      expect(b(1366, 663, { previous: { bottom: "fallback-side" } }).bottom).toBe("fallback-side");
      expect(b(1366, 664, { previous: { bottom: "fallback-side" } }).bottom).toBe("docked");
      expect(b(1366, 639, { previous: { bottom: "docked" } }).bottom).toBe("fallback-side");   // folding is not delayed
    });
    it("M1: when the column cannot sit beside the editor (820x600) the content still goes to the bay, behind the column's strip + drawer: never unreachable", () => {
      for (const width of [769, 800, 820, 855, 880]) {
        const r = b(width, 600);
        expect(r.bottom, String(width)).toBe("fallback-side");
        expect(r.toolBay, String(width)).toBe(true);
        expect(r.bottomHeight).toBe(0);
        expect(["docked", "drawer"], String(width)).toContain(r.secondary);   // 856+ (nav compact) docks the 240..320 column; below it is the strip/drawer path
      }
      expect(b(820, 600).secondary).toBe("drawer");
      expect(b(880, 600).secondary).toBe("docked");   // no previous state: 856+ docks
    });
    it("a folded Learning column keeps its strip and the bottom content goes to its bay (state kept; unfolding shows it)", () => {
      expect(b(1366, 600, { sec: { visible: true, collapsed: true } })).toMatchObject({ bottom: "fallback-side", secondary: "folded", toolBay: false });
    });
    it("unmeasured height never changes the previous behaviour; narrow viewport and Focus Mode are unchanged", () => {
      expect(b(960, null as unknown as number).bottom).toBe("docked");
      expect(run({ width: 960, bottom: { visible: true } }).bottom).toBe("docked");
      expect(b(700, 300, { narrowViewport: true }).bottom).toBe("drawer");
      expect(b(960, 300, { focus: true }).bottom).toBe("none");   // Focus Mode hides the region (state kept)
    });
    it("grid: for every width x height x column x tool combination the bottom region never leaves the editor without a row, and the editor keeps >= 560 beside a docked column", () => {
      for (const width of [960, 1100, 1366, 1920]) for (const height of [500, 600, 640, 768, 1080]) for (const sec of [false, true]) for (const withTool of [false, true]) {
        const r = b(width, height, { sec: { visible: sec }, tool: { present: withTool } });
        if (r.bottom === "docked") expect(height - r.bottomHeight, `${width}x${height} sec=${sec} tool=${withTool}`).toBeGreaterThanOrEqual(L.minEditorHeight);
        else expect(r.bottomHeight).toBe(0);
        if (r.secondary === "docked") expect(r.editorWidth!).toBeGreaterThanOrEqual(L.minEditor);
        if (r.bottom === "fallback-side") expect(r.toolBay).toBe(true);
      }
    });
  });
});
