import { act, fireEvent, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useState } from "react";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { AppShell, I18nProvider, WorkspaceLayoutProvider, createMemoryLayoutStorage, useWorkspace, useWorkspaceRegion, useWorkspaceToolBay, type WorkspaceApi } from "./index";

/** RM-4: inline-end tool column with a tool bay, and the height-aware bottom region, in the real AppShell + WorkspaceFrame (jsdom has no layout engine: width and height are simulated). */
const catalog = {
  ar: { "nav.menu": "القائمة", "nav.close_menu": "إغلاق القائمة", "workspace.secondary": "اللوحة الجانبية", "workspace.collapse": "طي", "workspace.expand": "توسيع", "workspace.hide": "إغلاق اللوحة", "workspace.resize_secondary": "تغيير العرض", "workspace.resize_bottom": "تغيير الارتفاع", "workspace.bottom": "السفلية", "workspace.status": "الحالة", "workspace.x": "x" },
  en: { "nav.menu": "Menu", "nav.close_menu": "Close menu", "workspace.secondary": "Side panel", "workspace.collapse": "Collapse panel", "workspace.expand": "Expand panel", "workspace.hide": "Close panel", "workspace.resize_secondary": "Resize side panel", "workspace.resize_bottom": "Resize bottom panel", "workspace.bottom": "Bottom panel", "workspace.status": "Status bar", "workspace.x": "x" },
};

let shellWidth = 1366;
const observers = new Set<() => void>();
class FakeResizeObserver { cb: () => void; constructor(cb: () => void) { this.cb = cb; } observe() { observers.add(this.cb); } disconnect() { observers.delete(this.cb); } unobserve() { observers.delete(this.cb); } }
const resizeTo = (w: number, h?: number) => act(() => { shellWidth = w; if (h !== undefined) { Object.defineProperty(window, "innerHeight", { configurable: true, value: h }); window.dispatchEvent(new Event("resize")); } observers.forEach((cb) => cb()); });
const originalRect = HTMLElement.prototype.getBoundingClientRect;
const originalHeight = Object.getOwnPropertyDescriptor(window, "innerHeight");
const matchMedia = (phone: boolean) => ((q: string) => ({ matches: phone, media: q, onchange: null, addEventListener: () => undefined, removeEventListener: () => undefined, addListener: () => undefined, removeListener: () => undefined, dispatchEvent: () => false })) as unknown as typeof window.matchMedia;
beforeEach(() => {
  shellWidth = 1366; observers.clear();
  Object.defineProperty(window, "innerHeight", { configurable: true, value: 1080 });
  (window as unknown as { ResizeObserver: unknown }).ResizeObserver = FakeResizeObserver;
  HTMLElement.prototype.getBoundingClientRect = function (this: HTMLElement) {
    return this.classList.contains("app-shell") ? ({ width: shellWidth, height: 800, top: 0, left: 0, right: shellWidth, bottom: 800, x: 0, y: 0, toJSON: () => ({}) } as DOMRect) : originalRect.call(this);
  };
  window.matchMedia = matchMedia(false);
});
afterEach(() => { HTMLElement.prototype.getBoundingClientRect = originalRect; if (originalHeight) Object.defineProperty(window, "innerHeight", originalHeight); localStorage.clear(); document.body.style.overflow = ""; delete (window as unknown as { ResizeObserver?: unknown }).ResizeObserver; });

let api: WorkspaceApi;
function Probe() { api = useWorkspace(); return null; }
/** A test tool: its state lives in the OWNER (like the calculator's hook), the bay only shows what it registers. */
function Tool() {
  const [n, setN] = useState(0);
  const [text, setText] = useState("");
  const [open, setOpen] = useState(true);
  useWorkspaceToolBay(open ? { title: "Test tool", onClose: () => setOpen(false), content: <div><button onClick={() => setN(n + 1)}>tool-action</button><span data-testid="tool-count">{n}</span><input aria-label="tool-input" value={text} onChange={(e) => setText(e.target.value)} /><details><summary>History and precision</summary><select aria-label="precision"><option>2</option></select></details></div> } : null);
  return null;
}
function Side() { useWorkspaceRegion("secondary", { title: "Info", content: <div><button>side-action</button></div> }); return null; }
function Bottom() {
  const [text, setText] = useState("");
  useWorkspaceRegion("bottom", { title: "Calc", content: <div><button>key-7</button><button>key-8</button><input aria-label="calc-display" value={text} onChange={(e) => setText(e.target.value)} /><details><summary>History and precision</summary><select aria-label="precision-b"><option>2</option></select></details></div> });
  return null;
}
function Page() {
  const [text, setText] = useState("");
  return <main id="content" tabIndex={-1} data-testid="doc"><input aria-label="draft" value={text} onChange={(e) => setText(e.target.value)} /><button>doc-action</button></main>;
}
function setup(locale: "ar" | "en", parts: { tool?: boolean; side?: boolean; bottom?: boolean } = {}) {
  localStorage.setItem("hasm.locale", locale);
  return render(
    <I18nProvider catalog={catalog}>
      <WorkspaceLayoutProvider storage={createMemoryLayoutStorage()}>
        <Probe />{parts.tool !== false && <Tool />}{parts.side !== false && <Side />}{parts.bottom !== false && <Bottom />}
        <AppShell brand={<span>Brand</span>} nav={<nav aria-label="Main navigation"><button role="menuitem">Accounts</button></nav>} header={<div><button>Logout</button></div>}><Page /></AppShell>
      </WorkspaceLayoutProvider>
    </I18nProvider>,
  );
}
const shell = () => document.querySelector(".app-shell") as HTMLElement;
const sec = () => screen.getByTestId("workspace-secondary");

describe.each([["en", "ltr"], ["ar", "rtl"]] as const)("RM-4 tool column (%s, %s)", (loc, dir) => {
  it("S1: a tool alone opens the inline-end column at the R3 width (320) and sits in the tool bay; the document is not remounted", () => {
    setup(loc);
    expect(document.documentElement.dir).toBe(dir);
    const doc = screen.getByTestId("doc");
    expect(sec()).toHaveClass("has-bay");
    expect(sec()).toHaveStyle("--region-size: 320px");
    expect(within(screen.getByTestId("workspace-toolbay")).getByText("tool-action")).toBeInTheDocument();
    expect(screen.queryByTestId("workspace-tabsection")).toBeNull();                 // Learning/Information are off: no empty tab area, no placeholder
    expect(screen.queryByTestId("workspace-close-secondary")).toBeNull();            // the tool's owner closes the tool, the column has nothing of its own to hide
    expect(sec()).toHaveAttribute("role", "complementary");
    expect(screen.getByTestId("doc")).toBe(doc);
    // The column is the LAST child of the workspace row: the inline end (right in LTR, left in RTL, by the shell's flex direction)
    expect(sec().parentElement!.lastElementChild).toBe(sec());
    expect(shell().dataset.navMode).toBe("full");
  });

  it("S2: Learning/Information and the tool share ONE column: tabs above, the bay below; closing the panel keeps the tool", async () => {
    const user = userEvent.setup();
    setup(loc);
    act(() => api.show("secondary"));
    const sections = Array.from(document.querySelector("#workspace-secondary-body")!.children);
    expect(sections.map((c) => (c as HTMLElement).dataset.testid)).toEqual(["workspace-tabsection", "workspace-toolbay"]);
    await user.type(screen.getByLabelText("tool-input"), "12.50");
    await user.click(screen.getByText("tool-action"));
    act(() => api.hide("secondary"));
    expect(screen.queryByTestId("workspace-tabsection")).toBeNull();
    expect(screen.getByLabelText("tool-input")).toHaveValue("12.50");
    expect(screen.getByTestId("tool-count")).toHaveTextContent("1");
    expect(sec()).toBeInTheDocument();
  });

  it("the document input, the tool input and focus survive every width change that moves navigation and column", async () => {
    const user = userEvent.setup();
    setup(loc);
    const doc = screen.getByTestId("doc");
    await user.type(screen.getByLabelText("draft"), "invoice 7");
    await user.type(screen.getByLabelText("tool-input"), "99");
    screen.getByLabelText("draft").focus();
    for (const w of [1920, 1100, 960, 1366]) {
      resizeTo(w);
      expect(screen.getByTestId("doc")).toBe(doc);
      expect(screen.getByLabelText("draft")).toHaveValue("invoice 7");
      expect(screen.getByLabelText("tool-input")).toHaveValue("99");
      expect(screen.getByLabelText("draft")).toHaveFocus();
    }
    resizeTo(960);
    expect(shell().dataset.navMode).toBe("compact");                 // the folding order: navigation first, the 320 column stays docked beside >= 578
    expect(sec()).not.toHaveClass("is-drawer");
  });

  it("tool-only column width clamp (R3): max(240, min(320, w - nav - 560)); below that it is a strip that opens as a modal drawer (Escape closes, tool state kept)", async () => {
    const user = userEvent.setup();
    setup(loc, { side: false, bottom: false });
    resizeTo(56 + 6 + 300 + 560);
    expect(sec()).toHaveStyle("--region-size: 300px");
    resizeTo(800);                                                   // 800 - 56 - 240 = 504 < 560: does not fit
    expect(sec()).toHaveClass("is-collapsed");                       // a strip, not a modal that covers the editor
    expect(screen.queryByTestId("workspace-backdrop")).toBeNull();
    expect(screen.getByTestId("sidebar")).not.toHaveAttribute("inert");
    await user.type(screen.getByLabelText("draft"), "keep");
    await user.click(screen.getByTestId("workspace-collapse-secondary"));
    expect(sec()).toHaveAttribute("role", "dialog");
    expect(sec()).toHaveClass("is-drawer");
    await user.type(screen.getByLabelText("tool-input"), "7");
    await user.keyboard("{Escape}");
    expect(screen.queryByTestId("workspace-backdrop")).toBeNull();
    expect(sec()).toHaveClass("is-collapsed");
    expect(screen.getByLabelText("draft")).toHaveValue("keep");
    await user.click(screen.getByTestId("workspace-collapse-secondary"));
    expect(screen.getByLabelText("tool-input")).toHaveValue("7");
  });

  it("a folded Learning/Information column hides the tool with it and keeps its state", async () => {
    const user = userEvent.setup();
    setup(loc);
    act(() => api.show("secondary"));
    await user.type(screen.getByLabelText("tool-input"), "5");
    await user.click(screen.getByTestId("workspace-collapse-secondary"));
    expect(screen.queryByTestId("workspace-toolbay")).toBeNull();
    await user.click(screen.getByTestId("workspace-collapse-secondary"));
    expect(screen.getByLabelText("tool-input")).toHaveValue("5");
  });

  it("Focus Mode hides the column and the bay without touching the tool", () => {
    setup(loc);
    act(() => api.setFocusMode(true));
    expect(screen.queryByTestId("workspace-secondary")).toBeNull();
    act(() => api.setFocusMode(false));
    expect(screen.getByTestId("workspace-toolbay")).toBeInTheDocument();
  });

  it("the splitter of the tool column is a keyboard-operable separator (the grow key mirrors in RTL)", async () => {
    const user = userEvent.setup();
    setup(loc, { side: false, bottom: false });
    const sep = screen.getByTestId("workspace-splitter-secondary");
    sep.focus();
    await user.keyboard(dir === "ltr" ? "{ArrowLeft}" : "{ArrowRight}");
    expect(sep).toHaveAttribute("aria-valuenow", "336");
  });
});

describe.each([["en", "ltr"], ["ar", "rtl"]] as const)("RM-4 height-aware bottom region (%s, %s)", (loc, _dir) => {
  it("1366x768: docked under the editor; 960x600: the content moves into the tool bay and back, keeping the typed value", async () => {
    const user = userEvent.setup();
    setup(loc, { tool: false, side: false });
    act(() => api.show("bottom"));
    resizeTo(1366, 768);
    expect(screen.getByTestId("workspace-bottom")).toBeInTheDocument();
    await user.type(screen.getByLabelText("calc-display"), "42");
    resizeTo(960, 600);
    expect(screen.queryByTestId("workspace-bottom")).toBeNull();
    expect(within(screen.getByTestId("workspace-toolbay")).getByLabelText("calc-display")).toHaveValue("42");
    expect(sec()).toHaveStyle("--region-size: 320px");
    expect(shell().dataset.navMode).toBe("compact");
    resizeTo(1366, 768);
    expect(screen.getByTestId("workspace-bottom")).toBeInTheDocument();
    expect(screen.queryByTestId("workspace-toolbay")).toBeNull();
    expect(screen.getByLabelText("calc-display")).toHaveValue("42");
  });

  it("hysteresis: at the boundary a wobble of the height does not flip the region back and forth", () => {
    setup(loc, { tool: false, side: false });
    act(() => api.show("bottom"));
    resizeTo(1366, 640);
    expect(screen.getByTestId("workspace-bottom")).toBeInTheDocument();           // 640 - 200 = 440: docked
    resizeTo(1366, 639);
    expect(screen.queryByTestId("workspace-bottom")).toBeNull();
    resizeTo(1366, 650);
    expect(screen.queryByTestId("workspace-bottom")).toBeNull();                  // still in the bay: +24 needed
    resizeTo(1366, 664);
    expect(screen.getByTestId("workspace-bottom")).toBeInTheDocument();
  });

  it("focus inside the bottom region follows it into the bay (not lost to <body>)", async () => {
    const user = userEvent.setup();
    setup(loc, { tool: false, side: false });
    act(() => api.show("bottom"));
    resizeTo(1366, 768);
    await user.click(screen.getByLabelText("calc-display"));
    expect(screen.getByLabelText("calc-display")).toHaveFocus();
    resizeTo(960, 600);
    expect(within(screen.getByTestId("workspace-toolbay")).getByLabelText("calc-display")).toHaveFocus();
  });

  it("M1: at 820x600 (the column does not fit) the calculator is reachable: strip with an expand control, opens as a modal drawer with its content and close, sidebar inert meanwhile (L4)", async () => {
    const user = userEvent.setup();
    setup(loc, { tool: false, side: false });
    act(() => api.show("bottom"));
    for (const w of [820, 800]) {
      resizeTo(w, 600);
      expect(screen.queryByTestId("workspace-bottom")).toBeNull();
      expect(sec()).toHaveClass("is-collapsed");                                     // the strip
      expect(screen.getByTestId("sidebar")).not.toHaveAttribute("inert");
      await user.click(screen.getByTestId("workspace-collapse-secondary"));
      expect(sec()).toHaveAttribute("role", "dialog");
      expect(within(sec()).getByLabelText("calc-display")).toBeVisible();
      expect(screen.getByTestId("sidebar")).toHaveAttribute("inert");                // L4: the modal owns the page
      await user.type(screen.getByLabelText("calc-display"), "5");
      await user.keyboard("{Escape}");
      expect(sec()).toHaveClass("is-collapsed");
      expect(screen.getByTestId("sidebar")).not.toHaveAttribute("inert");
      await user.click(screen.getByTestId("workspace-collapse-secondary"));
      expect(screen.getByLabelText("calc-display")).toHaveValue(w === 820 ? "5" : "55");
      await user.keyboard("{Escape}");
    }
    resizeTo(900, 600);
    expect(sec()).not.toHaveClass("is-collapsed");                                   // 856+: the column docks beside the editor
    expect(within(screen.getByTestId("workspace-toolbay")).getByLabelText("calc-display")).toBeInTheDocument();
  });

  it("M2: a column holding only a moved tool has no collapse control, never writes secondary.collapsed, and each tool in the bay has its own close", async () => {
    const user = userEvent.setup();
    setup(loc);
    act(() => api.show("bottom"));
    resizeTo(960, 600);
    expect(screen.queryByTestId("workspace-collapse-secondary")).toBeNull();
    expect(screen.queryByTestId("workspace-close-secondary")).toBeNull();
    expect(api.layout.secondary.collapsed).toBe(false);
    // closing the moved bottom content hides the region (its own flag) and leaves the tool
    await user.click(screen.getByTestId("workspace-toolbay-close-bottom"));
    expect(api.layout.bottom.visible).toBe(false);
    expect(screen.queryByLabelText("calc-display")).toBeNull();
    expect(screen.getByLabelText("tool-input")).toBeInTheDocument();
    // closing the test tool closes the column (nothing else in it); turning Learning on afterwards opens an UNFOLDED column
    await user.click(screen.getByTestId("workspace-toolbay-close-tool"));
    expect(screen.queryByTestId("workspace-secondary")).toBeNull();
    act(() => api.show("secondary"));
    expect(sec()).not.toHaveClass("is-collapsed");
    expect(api.layout.secondary.collapsed).toBe(false);
    act(() => api.show("bottom"));
    expect(within(screen.getByTestId("workspace-toolbay")).getByLabelText("calc-display")).toBeInTheDocument();   // not a folded strip
  });

  it("a folded Learning column with the bottom region short on height keeps its strip; unfolding shows the moved content", async () => {
    const user = userEvent.setup();
    setup(loc, { tool: false });
    act(() => api.show("bottom"));
    act(() => api.show("secondary"));
    resizeTo(1366, 600);
    await user.click(screen.getByTestId("workspace-collapse-secondary"));
    expect(sec()).toHaveClass("is-collapsed");
    expect(screen.queryByTestId("workspace-bottom")).toBeNull();
    await user.click(screen.getByTestId("workspace-collapse-secondary"));
    expect(within(screen.getByTestId("workspace-toolbay")).getByLabelText("calc-display")).toBeVisible();
  });

  it("L2: focus returns to the SAME control (not the first) when the region moves into the bay and back", async () => {
    const user = userEvent.setup();
    setup(loc, { tool: false, side: false });
    act(() => api.show("bottom"));
    resizeTo(1366, 768);
    await user.click(screen.getByText("key-8"));
    expect(screen.getByText("key-8")).toHaveFocus();
    resizeTo(960, 600);
    expect(within(screen.getByTestId("workspace-toolbay")).getByText("key-8")).toHaveFocus();
    resizeTo(1366, 768);
    expect(screen.getByText("key-8")).toHaveFocus();
  });

  it("L3: enabling the bottom region at a short height mounts it in the bay at once (no mount in the footer first)", () => {
    Object.defineProperty(window, "innerHeight", { configurable: true, value: 600 });
    setup(loc, { tool: false, side: false });
    resizeTo(960);
    act(() => api.show("bottom"));
    expect(screen.queryByTestId("workspace-bottom")).toBeNull();
    expect(within(screen.getByTestId("workspace-toolbay")).getByLabelText("calc-display")).toBeInTheDocument();
  });

  it("a tool and a fallback bottom region stack in the bay (tool first)", () => {
    setup(loc, { side: false });
    act(() => api.show("bottom"));
    resizeTo(960, 600);
    const bay = screen.getByTestId("workspace-toolbay");
    expect(Array.from(bay.querySelectorAll("[data-region-source]")).map((c) => c.getAttribute("data-region-source"))).toEqual(["tool", "bottom"]);
  });

  it("the phone layout is unchanged: the bottom region stays a drawer whatever the height", () => {
    window.matchMedia = matchMedia(true);
    setup(loc, { tool: false, side: false });
    act(() => api.show("bottom"));
    resizeTo(400, 500);
    expect(screen.getByTestId("workspace-bottom")).toHaveClass("is-drawer");
    expect(screen.queryByTestId("workspace-toolbay")).toBeNull();
  });
});

describe.each([["en", "ltr"], ["ar", "rtl"]] as const)("RM-4 review N1..N4 (%s, %s)", (loc, _dir) => {
  it("N1: the tool-only drawer's focus trap ignores controls inside a closed <details> (last stop is the summary) and wraps inside the dialog", async () => {
    const user = userEvent.setup();
    setup(loc, { side: false, bottom: false });
    resizeTo(800, 600);
    await user.click(screen.getByTestId("workspace-collapse-secondary"));
    expect(sec()).toHaveAttribute("role", "dialog");
    const summary = within(sec()).getByText("History and precision");
    summary.focus();
    expect(fireEvent.keyDown(summary, { key: "Tab" })).toBe(false);         // the trap handled it (preventDefault): the summary IS the last stop
    expect(sec().contains(document.activeElement)).toBe(true);              // wrapped to the first control, not <body> / skip link
    expect(document.activeElement).not.toBe(summary);
    expect(fireEvent.keyDown(document.activeElement!, { key: "Tab", shiftKey: true })).toBe(false);
    expect(document.activeElement).toBe(summary);                           // and back to the last visible stop
    // an OPEN details contributes its controls again
    await user.click(summary);
    within(sec()).getByLabelText("precision").focus();
    await user.tab();
    expect(sec().contains(document.activeElement)).toBe(true);
    expect(document.activeElement).not.toBe(document.body);
  });

  it("N1: the phone bottom drawer (same code path as main) has the same trap behaviour with a closed <details> last", async () => {
    window.matchMedia = matchMedia(true);
    setup(loc, { tool: false, side: false });
    act(() => api.show("bottom"));
    resizeTo(400, 700);
    const drawer = screen.getByTestId("workspace-bottom");
    expect(drawer).toHaveAttribute("role", "dialog");
    const summary = within(drawer).getByText("History and precision");
    summary.focus();
    expect(fireEvent.keyDown(summary, { key: "Tab" })).toBe(false);
    expect(drawer.contains(document.activeElement)).toBe(true);
    expect(document.activeElement).not.toBe(summary);
  });

  it("N2/N3/N4: closing a bay tool leaves focus on the page content; the column title is generic and the strip's expand names the tool", async () => {
    const user = userEvent.setup();
    setup(loc, { side: false, bottom: false });
    expect(sec()).toHaveAccessibleName(catalog[loc]["workspace.secondary"]);                  // not the tool's name: the bay's title bar names the tool
    expect(within(screen.getByTestId("workspace-toolbay")).getByLabelText("Test tool")).toBeInTheDocument();
    resizeTo(800, 600);
    expect(screen.getByTestId("workspace-collapse-secondary")).toHaveAccessibleName(`${catalog[loc]["workspace.expand"]}: Test tool`);
    resizeTo(1366, 768);
    await user.click(screen.getByTestId("workspace-toolbay-close-tool"));
    await act(async () => { await new Promise((r) => requestAnimationFrame(() => r(null))); });
    expect(document.activeElement).toBe(screen.getByTestId("doc"));
  });
});
