import { act, fireEvent, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useState } from "react";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { AppShell, I18nProvider, WorkspaceLayoutProvider, createMemoryLayoutStorage, defaultWorkspaceLayout, useWorkspace, useWorkspaceRegion, type WorkspaceApi } from "./index";

const catalog = {
  ar: { "nav.menu": "القائمة", "nav.close_menu": "إغلاق القائمة", "workspace.secondary": "اللوحة الجانبية", "workspace.collapse": "طي", "workspace.expand": "توسيع", "workspace.hide": "إغلاق اللوحة", "workspace.resize_secondary": "تغيير العرض", "workspace.resize_bottom": "تغيير الارتفاع", "workspace.bottom": "السفلية", "workspace.status": "الحالة" },
  en: { "nav.menu": "Menu", "nav.close_menu": "Close menu", "workspace.secondary": "Side panel", "workspace.collapse": "Collapse panel", "workspace.expand": "Expand panel", "workspace.hide": "Close panel", "workspace.resize_secondary": "Resize side panel", "workspace.resize_bottom": "Resize bottom panel", "workspace.bottom": "Bottom panel", "workspace.status": "Status bar" },
};

// jsdom has no layout engine: the shell's width is simulated (getBoundingClientRect of .app-shell) and ResizeObserver callbacks are fired by hand.
let shellWidth = 1366;
const observers = new Set<() => void>();
class FakeResizeObserver { cb: () => void; constructor(cb: () => void) { this.cb = cb; } observe() { observers.add(this.cb); } disconnect() { observers.delete(this.cb); } unobserve() { observers.delete(this.cb); } }
const resizeTo = (w: number) => act(() => { shellWidth = w; observers.forEach((cb) => cb()); });
const originalRect = HTMLElement.prototype.getBoundingClientRect;
let phone = false;
const mqListeners = new Set<() => void>();
beforeEach(() => {
  shellWidth = 1366; observers.clear(); mqListeners.clear(); phone = false;
  (window as unknown as { ResizeObserver: unknown }).ResizeObserver = FakeResizeObserver;
  HTMLElement.prototype.getBoundingClientRect = function (this: HTMLElement) {
    return this.classList.contains("app-shell") ? ({ width: shellWidth, height: 800, top: 0, left: 0, right: shellWidth, bottom: 800, x: 0, y: 0, toJSON: () => ({}) } as DOMRect) : originalRect.call(this);
  };
  window.matchMedia = ((q: string) => ({ matches: phone, media: q, onchange: null, addEventListener: (_: string, cb: () => void) => mqListeners.add(cb), removeEventListener: (_: string, cb: () => void) => mqListeners.delete(cb), addListener: () => undefined, removeListener: () => undefined, dispatchEvent: () => false })) as unknown as typeof window.matchMedia;
});
afterEach(() => { HTMLElement.prototype.getBoundingClientRect = originalRect; localStorage.clear(); document.body.style.overflow = ""; delete (window as unknown as { ResizeObserver?: unknown }).ResizeObserver; });

let api: WorkspaceApi;
function Probe() { api = useWorkspace(); return null; }
function Side() {
  const [n, setN] = useState(0);
  useWorkspaceRegion("secondary", { title: "Info", content: <div><button onClick={() => setN(n + 1)}>side-action</button><span data-testid="side-count">{n}</span><input aria-label="side-note" /></div> });
  return null;
}
function Bottom() { useWorkspaceRegion("bottom", { title: "Calc", content: <input aria-label="calc-display" /> }); return null; }
let mounts = 0;
function Page() {
  const [text, setText] = useState("");
  const [filter, setFilter] = useState("all");
  const [rows, setRows] = useState<string[]>([]);
  mounts += 0;
  return (
    <main id="content" tabIndex={-1} data-testid="doc">
      <input aria-label="draft" value={text} onChange={(e) => setText(e.target.value)} />
      <select aria-label="filter" value={filter} onChange={(e) => setFilter(e.target.value)}><option value="all">all</option><option value="open">open</option></select>
      <input type="checkbox" aria-label="row-selected" onChange={() => setRows((r) => [...r, "x"])} /><span data-testid="row-changes">{rows.length}</span>
      <button>doc-action</button>
    </main>
  );
}
function setup(locale: "ar" | "en" = "en", initial?: ReturnType<typeof defaultWorkspaceLayout>) {
  localStorage.setItem("hasm.locale", locale);
  return render(
    <I18nProvider catalog={catalog}>
      <WorkspaceLayoutProvider storage={createMemoryLayoutStorage(initial)}>
        <Probe /><Side /><Bottom />
        <AppShell brand={<span>Brand</span>} nav={<nav aria-label="Main navigation"><button role="menuitem">Accounts</button></nav>} header={<div><button>Logout</button></div>}><Page /></AppShell>
      </WorkspaceLayoutProvider>
    </I18nProvider>,
  );
}
const shell = () => document.querySelector(".app-shell") as HTMLElement;
const navMode = () => shell().dataset.navMode;
const drawerOpen = () => screen.queryByTestId("workspace-backdrop") !== null;

describe.each([["en", "ltr"], ["ar", "rtl"]] as const)("adaptive workspace (%s, %s)", (loc, dir) => {
  it("follows the shell width: navigation folds first, then the panel becomes a drawer; widening restores both", () => {
    setup(loc);
    expect(document.documentElement.dir).toBe(dir);
    act(() => api.show("secondary"));
    expect(navMode()).toBe("full");                                  // 1366: 1366-240-320 = 806
    expect(drawerOpen()).toBe(false);
    resizeTo(1100);
    expect(navMode()).toBe("compact");
    expect(shell()).toHaveClass("is-compact-nav");
    expect(drawerOpen()).toBe(false);                                // panel still docked beside the editor
    expect(screen.getByTestId("workspace-secondary")).not.toHaveClass("is-drawer");
    resizeTo(900);                                                   // 900-56-320 = 524 < 560
    expect(drawerOpen()).toBe(true);
    expect(screen.getByTestId("workspace-secondary")).toHaveClass("is-drawer");
    expect(screen.getByTestId("workspace-secondary")).toHaveAttribute("role", "dialog");
    expect(screen.getByTestId("sidebar")).toHaveAttribute("inert");
    resizeTo(1920);
    expect(navMode()).toBe("full");
    expect(drawerOpen()).toBe(false);
    expect(screen.getByTestId("workspace-secondary")).toHaveAttribute("role", "complementary");
    expect(screen.getByTestId("sidebar")).not.toHaveAttribute("inert");
  });

  it("the active document is never remounted and its input, selection, filter and focus survive every width change", () => {
    setup(loc);
    const doc = screen.getByTestId("doc");
    const draft = screen.getByLabelText("draft") as HTMLInputElement;
    const filter = screen.getByLabelText("filter") as HTMLSelectElement;
    const check = screen.getByLabelText("row-selected") as HTMLInputElement;
    fireEvent.change(draft, { target: { value: "Rent for حسم 12.500" } });
    fireEvent.change(filter, { target: { value: "open" } });
    fireEvent.click(check);
    draft.focus(); draft.setSelectionRange(2, 6);
    for (const w of [1100, 960, 1920, 1366, 700, 1920]) {
      resizeTo(w);
      expect(screen.getByTestId("doc")).toBe(doc);                   // same DOM node: no remount
      expect(screen.getByLabelText("draft")).toBe(draft);
      expect(draft.value).toBe("Rent for حسم 12.500");
      expect(filter.value).toBe("open");
      expect(check.checked).toBe(true);
      expect(draft.selectionStart).toBe(2); expect(draft.selectionEnd).toBe(6);
      expect(document.activeElement).toBe(draft);                    // no panel is open: focus is never moved by a width change
    }
  });

  it("opening and closing each tool (panel, bottom region, both) keeps the document node, input, selection and focus", async () => {
    const user = userEvent.setup();
    setup(loc);
    const doc = screen.getByTestId("doc");
    const draft = screen.getByLabelText("draft") as HTMLInputElement;
    await user.type(draft, "abc");
    draft.setSelectionRange(1, 2);
    const same = () => {
      expect(screen.getByTestId("doc")).toBe(doc);
      expect(draft.value).toBe("abc");
      expect(draft.selectionStart).toBe(1); expect(draft.selectionEnd).toBe(2);
    };
    act(() => api.show("bottom")); same(); expect(document.activeElement).toBe(draft);
    act(() => api.show("secondary")); same(); expect(document.activeElement).toBe(draft);
    act(() => api.hide("secondary")); same(); expect(document.activeElement).toBe(draft);
    act(() => api.hide("bottom")); same(); expect(document.activeElement).toBe(draft);
    act(() => api.show("secondary")); act(() => api.show("bottom"));
    act(() => api.collapse("secondary")); same();
    act(() => api.expand("secondary")); same();
    act(() => api.setSize("secondary", 640)); same();
    act(() => api.toggleFocusMode()); same();
    act(() => api.toggleFocusMode()); same();
    expect(document.activeElement).toBe(draft);
  });

  it("combined state: bottom region + panel + resizing; the bottom region keeps its input and the panel its state while the width changes", async () => {
    const user = userEvent.setup();
    setup(loc);
    act(() => { api.show("secondary"); api.show("bottom"); });
    const calc = screen.getByLabelText("calc-display") as HTMLInputElement;
    await user.type(calc, "12+3");
    await user.click(screen.getByText("side-action"));
    expect(screen.getByTestId("side-count")).toHaveTextContent("1");
    for (const w of [1100, 900, 700, 1366]) {
      resizeTo(w);
      expect(screen.getByLabelText("calc-display")).toBe(calc);      // the docked bottom region is never remounted by a width change
      expect(calc.value).toBe("12+3");
      expect(screen.getByTestId("side-count")).toHaveTextContent("1"); // panel state survives docked <-> drawer
      expect(screen.getByTestId("workspace-bottom")).not.toHaveClass("is-drawer");
    }
  });

  it("the width-driven drawer folds on Escape (state kept), focus returns to the field the user was typing in, and the strip reopens it", async () => {
    const user = userEvent.setup();
    setup(loc);
    act(() => api.show("secondary"));
    const draft = screen.getByLabelText("draft") as HTMLInputElement;
    const doc = screen.getByTestId("doc");
    await user.type(draft, "keep");
    await user.click(screen.getByText("side-action")).catch(() => undefined);
    draft.focus();
    resizeTo(900);                                                   // panel no longer fits: drawer
    expect(drawerOpen()).toBe(true);
    expect(screen.getByTestId("workspace-secondary").contains(document.activeElement)).toBe(true);   // focus moved into the dialog
    expect(screen.getByTestId("doc")).toBe(doc);
    await user.keyboard("{Escape}");
    expect(drawerOpen()).toBe(false);
    expect(api.layout.secondary).toMatchObject({ visible: true, collapsed: true });   // folded, not closed
    await act(async () => { await new Promise((r) => requestAnimationFrame(() => r(null))); });
    expect(document.activeElement).toBe(draft);
    expect(draft.value).toBe("keep");
    expect(screen.getByTestId("doc")).toBe(doc);
    await user.click(screen.getByTestId("workspace-collapse-secondary"));      // the strip's expand button
    expect(drawerOpen()).toBe(true);                                 // still too narrow: opens as a drawer again
    expect(screen.getByTestId("side-count")).toHaveTextContent("1");   // panel state survives fold, drawer and re-expand
    resizeTo(1920);
    expect(drawerOpen()).toBe(false);
    expect(screen.getByTestId("workspace-secondary")).toHaveAttribute("role", "complementary");
  });

  it("the drawer's close button closes the panel (state hidden), the backdrop folds it, and neither touches the document", async () => {
    const user = userEvent.setup();
    setup(loc);
    resizeTo(900);
    act(() => api.show("secondary"));
    const draft = screen.getByLabelText("draft") as HTMLInputElement;
    expect(drawerOpen()).toBe(true);
    await user.click(screen.getByTestId("workspace-backdrop"));
    expect(api.layout.secondary.collapsed).toBe(true);
    act(() => api.expand("secondary"));
    expect(drawerOpen()).toBe(true);
    await user.click(screen.getByTestId("workspace-close-secondary"));
    expect(api.layout.secondary.visible).toBe(false);
    expect(drawerOpen()).toBe(false);
    expect(screen.getByLabelText("draft")).toBe(draft);
  });

  it("the folded navigation rail opens the full menu as a modal drawer without touching the document, and Escape returns focus to the menu button", async () => {
    const user = userEvent.setup();
    setup(loc);
    resizeTo(780);
    expect(navMode()).toBe("compact");
    const draft = screen.getByLabelText("draft") as HTMLInputElement;
    await user.type(draft, "x1");
    const toggle = screen.getByTestId("drawer-toggle");
    await user.click(toggle);
    expect(screen.getByTestId("sidebar")).toHaveAttribute("role", "dialog");
    expect(screen.getByTestId("drawer-backdrop")).toBeInTheDocument();
    await user.keyboard("{Escape}");
    expect(screen.queryByTestId("drawer-backdrop")).toBeNull();
    expect(toggle).toHaveFocus();
    expect(screen.getByLabelText("draft")).toBe(draft);
    expect(draft.value).toBe("x1");
    await user.click(screen.getByRole("menuitem", { name: "Accounts" }));   // a click on the rail opens the menu instead of navigating blind
    expect(screen.getByTestId("sidebar")).toHaveAttribute("role", "dialog");
    resizeTo(1920);                                                  // widening closes the drawer and shows the full sidebar
    expect(screen.queryByTestId("drawer-backdrop")).toBeNull();
    expect(screen.queryByTestId("drawer-toggle")).toBeNull();
  });

  it("a persisted wide panel (640) is honoured on a roomy window and becomes a drawer, at its chosen width, on a small one", () => {
    const layout = defaultWorkspaceLayout();
    layout.secondary = { visible: true, collapsed: false, size: 640 };
    setup(loc, layout);
    resizeTo(1920);
    expect(drawerOpen()).toBe(false);
    expect(screen.getByTestId("workspace-secondary").style.getPropertyValue("--region-size")).toBe("640px");
    resizeTo(1000);
    expect(drawerOpen()).toBe(true);
    expect(screen.getByTestId("workspace-secondary").style.getPropertyValue("--region-size")).toBe("640px");
    expect(screen.getByTestId("workspace-secondary")).toHaveClass("is-drawer-wide");
  });
});

/** jsdom does not blur a focused element when an ancestor becomes inert; browsers do. This emulates it at the moment React sets the attribute (before effects run). */
function emulateInertBlur() {
  const orig = Element.prototype.setAttribute;
  const state = { blurs: 0 };
  Element.prototype.setAttribute = function (this: Element, name: string, value: string) {
    orig.call(this, name, value);
    if (name === "inert" && document.activeElement && document.activeElement !== document.body && this.contains(document.activeElement)) { state.blurs++; (document.activeElement as HTMLElement).blur(); }
  };
  return Object.assign(state, { restore: () => { Element.prototype.setAttribute = orig; } });
}

describe.each([["en", "ltr"], ["ar", "rtl"]] as const)("adaptive workspace: coordinated drawers and focus (%s, %s)", (loc, _dir) => {
  it("menu drawer open, then the window shrinks so the panel becomes a drawer: one modal owns the page, focus is inside it, Tab traps, Escape folds the panel, scroll unlocks", async () => {
    const user = userEvent.setup();
    setup(loc);
    resizeTo(1100);                                              // nav rail
    act(() => api.show("secondary"));                            // 1100-56-320 = 724: docked
    expect(navMode()).toBe("compact");
    await user.click(screen.getByTestId("drawer-toggle"));
    expect(screen.getByTestId("sidebar")).toHaveAttribute("role", "dialog");
    expect(document.body.style.overflow).toBe("hidden");
    resizeTo(900);                                               // panel now a drawer while the menu was open
    expect(drawerOpen()).toBe(true);
    expect(screen.getByTestId("sidebar")).not.toHaveAttribute("role", "dialog");   // the menu yielded
    expect(screen.queryByTestId("drawer-backdrop")).toBeNull();
    const panel = screen.getByTestId("workspace-secondary");
    expect(panel).not.toHaveAttribute("inert");
    expect(document.querySelector(".app-main")).not.toHaveAttribute("inert");
    expect(panel.contains(document.activeElement)).toBe(true);   // focus did not drop to <body>
    const items = Array.from(panel.querySelectorAll<HTMLElement>("button, input"));
    items[items.length - 1]!.focus();
    await user.tab();
    expect(panel.contains(document.activeElement)).toBe(true);   // Tab is trapped in the panel
    await user.keyboard("{Escape}");
    expect(drawerOpen()).toBe(false);
    expect(api.layout.secondary.collapsed).toBe(true);
    expect(document.body.style.overflow).toBe("");               // every lock released
    expect(screen.getByTestId("sidebar")).not.toHaveAttribute("inert");
  });

  it("closing the two drawers in either order never leaves the page scroll locked", async () => {
    const user = userEvent.setup();
    setup(loc);
    resizeTo(780);
    await user.click(screen.getByTestId("drawer-toggle"));
    expect(document.body.style.overflow).toBe("hidden");
    await user.keyboard("{Escape}");
    expect(document.body.style.overflow).toBe("");
    act(() => api.show("secondary"));                            // 780: drawer
    expect(document.body.style.overflow).toBe("hidden");
    act(() => api.hide("secondary"));
    expect(document.body.style.overflow).toBe("");
  });

  it("focus returns to the field the user was typing in even when the browser blurred it (inert) before the drawer opened", async () => {
    const inertBlur = emulateInertBlur();
    try {
      const user = userEvent.setup();
      setup(loc);
      act(() => api.show("secondary"));
      const draft = screen.getByLabelText("draft") as HTMLInputElement;
      await user.type(draft, "kept");
      expect(document.activeElement).toBe(draft);
      resizeTo(900);                                             // main becomes inert: the emulated browser blurs the field first
      expect(drawerOpen()).toBe(true);
      expect(inertBlur.blurs).toBeGreaterThan(0);                // the emulation really blurred the field
      await user.keyboard("{Escape}");
      await act(async () => { await new Promise((r) => requestAnimationFrame(() => r(null))); });
      expect(document.activeElement).toBe(draft);                // fails without the lastFocus fallback
      expect(draft.value).toBe("kept");
    } finally { inertBlur.restore(); }
  });

  it("folding a docked panel while focus is inside it keeps focus on the fold button, not <body>", () => {
    setup(loc);
    act(() => api.show("secondary"));
    screen.getByLabelText("side-note").focus();
    act(() => api.collapse("secondary"));
    expect(document.activeElement).toBe(screen.getByTestId("workspace-collapse-secondary"));
  });
});

describe("adaptive workspace: unchanged where nothing is measured or on phones", () => {
  it("without a measurable width (no layout engine) nothing folds", () => {
    shellWidth = 0;
    setup("en");
    act(() => api.show("secondary"));
    expect(navMode()).toBe("full");
    expect(drawerOpen()).toBe(false);
    expect(shell()).not.toHaveClass("is-compact-nav");
  });
  it("tablet contract: leaving the phone breakpoint at 820px keeps the full sidebar even though the width state is stale for one render (no hysteresis from that render)", () => {
    phone = true; shellWidth = 768;
    setup("en");
    expect(screen.getByTestId("drawer-toggle")).toBeInTheDocument();
    phone = false; shellWidth = 820;
    act(() => { mqListeners.forEach((cb) => cb()); });          // breakpoint flips first: the stored width is still 768
    act(() => { observers.forEach((cb) => cb()); });            // then the ResizeObserver reports 820
    expect(navMode()).toBe("full");
    expect(screen.queryByTestId("drawer-toggle")).toBeNull();
    expect(shell()).not.toHaveClass("is-compact-nav");
  });
  it("phone viewport keeps the existing drawers whatever the width", () => {
    phone = true;
    setup("en");
    act(() => api.show("secondary"));
    expect(drawerOpen()).toBe(true);
    expect(shell()).toHaveClass("app-shell-narrow");
    expect(shell()).not.toHaveClass("is-compact-nav");
    expect(screen.getByTestId("workspace-secondary")).not.toHaveClass("is-drawer-wide");
  });
});
