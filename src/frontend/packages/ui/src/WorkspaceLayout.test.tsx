import { act, fireEvent, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useState } from "react";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import {
  AppShell, I18nProvider, useI18n, REGION_LIMITS, WorkspaceLayoutProvider, createMemoryLayoutStorage, defaultWorkspaceLayout,
  useWorkspace, useWorkspaceRegion, type WorkspaceApi, type WorkspaceLayoutStorage,
} from "./index";

const catalog = {
  ar: { "nav.menu": "القائمة", "nav.close_menu": "إغلاق القائمة", "workspace.secondary": "اللوحة الجانبية", "workspace.collapse": "طي", "workspace.expand": "توسيع", "workspace.hide": "إغلاق اللوحة", "workspace.resize_secondary": "تغيير العرض", "workspace.resize_bottom": "تغيير الارتفاع", "workspace.bottom": "السفلية", "workspace.status": "الحالة" },
  en: { "nav.menu": "Menu", "nav.close_menu": "Close menu", "workspace.secondary": "Side panel", "workspace.collapse": "Collapse panel", "workspace.expand": "Expand panel", "workspace.hide": "Close panel", "workspace.resize_secondary": "Resize side panel", "workspace.resize_bottom": "Resize bottom panel", "workspace.bottom": "Bottom panel", "workspace.status": "Status bar" },
};

let narrow = false;
const listeners = new Set<() => void>();
function mockMatchMedia() {
  window.matchMedia = ((query: string) => ({
    matches: narrow, media: query, onchange: null,
    addEventListener: (_: string, cb: () => void) => listeners.add(cb),
    removeEventListener: (_: string, cb: () => void) => listeners.delete(cb),
    addListener: () => undefined, removeListener: () => undefined, dispatchEvent: () => false,
  })) as unknown as typeof window.matchMedia;
}
const resize = (to: boolean) => act(() => { narrow = to; listeners.forEach((cb) => cb()); });

// jsdom has no PointerEvent: a MouseEvent subclass carries clientX / clientY / button.
class TestPointerEvent extends MouseEvent {
  pointerId: number;
  constructor(type: string, init: PointerEventInit = {}) { super(type, init); this.pointerId = init.pointerId ?? 1; }
}
beforeEach(() => {
  narrow = false; listeners.clear(); mockMatchMedia();
  (window as unknown as { PointerEvent: unknown }).PointerEvent = TestPointerEvent;
});
afterEach(() => { localStorage.clear(); document.body.style.overflow = ""; });

let api: WorkspaceApi;
function Probe() { api = useWorkspace(); return null; }
function Feature({ name = "secondary" as const, title = "Info" }: { name?: "secondary" | "bottom" | "status"; title?: string }) {
  useWorkspaceRegion(name, { title, content: <button>{`${name}-action`}</button> });
  return null;
}
function Page() {
  const [text, setText] = useState("");
  const { setLocale } = useI18n();
  return <main id="content" tabIndex={-1}><button onClick={() => setLocale("ar")}>to-ar</button><input aria-label="draft" value={text} onChange={(e) => setText(e.target.value)} /><p role="alert">Debit and credit must balance</p></main>;
}
function setup(locale: "ar" | "en" = "en", storage?: WorkspaceLayoutStorage, features: React.ReactNode = <><Feature /><Feature name="bottom" title="Details" /><Feature name="status" title="Status" /></>) {
  localStorage.setItem("hasm.locale", locale);
  const ui2 = (
    <I18nProvider catalog={catalog}>
      <WorkspaceLayoutProvider storage={storage}>
        <Probe />{features}
        <AppShell brand={<span>Brand</span>} nav={<nav aria-label="Main navigation"><button role="menuitem">Accounts</button></nav>} header={<div><button>Logout</button></div>}><Page /></AppShell>
      </WorkspaceLayoutProvider>
    </I18nProvider>
  );
  return render(ui2);
}
const act2 = (fn: () => void) => act(fn);

describe("workspace regions: defaults", () => {
  it("shows no optional region by default and keeps the shell structure (main content is rendered, nothing else)", () => {
    const { container } = setup();
    expect(screen.queryByTestId("workspace-secondary")).toBeNull();
    expect(screen.queryByTestId("workspace-bottom")).toBeNull();
    expect(screen.queryByTestId("workspace-status")).toBeNull();
    expect(screen.queryByTestId("workspace-backdrop")).toBeNull();
    expect(screen.getByTestId("workspace")).not.toHaveClass("has-regions");
    expect(container.querySelector(".app-main")).toContainElement(screen.getByRole("alert"));
    expect(api.layout).toEqual(defaultWorkspaceLayout());
    expect(screen.getByRole("banner")).not.toHaveAttribute("inert");
  });

  it("AppShell works without a provider", () => {
    render(<I18nProvider catalog={catalog}><AppShell brand="B" nav={<nav />} header={<span />}><Page /></AppShell></I18nProvider>);
    expect(screen.getByLabelText("draft")).toBeInTheDocument();
    expect(screen.getByTestId("workspace")).toBeInTheDocument();
  });
});

describe("workspace regions: placement (logical, inline-end)", () => {
  it.each([["en", "ltr"], ["ar", "rtl"]] as const)("%s: the secondary region follows the main content in the %s inline direction, after the primary sidebar side", (loc, dir) => {
    setup(loc);
    act2(() => api.show("secondary"));
    expect(document.documentElement.dir).toBe(dir);
    const row = screen.getByTestId("workspace-secondary").parentElement!;
    // DOM order main -> splitter -> region: in a row flex box the region is at the inline-END edge (right in LTR, left in RTL); the sidebar is the grid's first (inline-START) column.
    const kids = Array.from(row.children);
    expect(kids.map((k) => k.className.split(" ")[0])).toEqual(["workspace-main", "workspace-splitter", "workspace-region"]);
    const shell = row.closest(".app-shell")!;
    expect(shell.firstElementChild).toBe(screen.getByTestId("sidebar"));
    expect(screen.getByRole("complementary", { name: "Info" }) ?? screen.getByTestId("workspace-secondary")).toBeTruthy();
  });

  it("the stylesheet places regions with logical properties only (no left/right) and sits before the mobile slice-3 block", async () => {
    const { readFileSync } = await import("node:fs");
    const { join } = await import("node:path");
    const css = readFileSync(join(__dirname, "../../../apps/web/src/app.css"), "utf8");
    const start = css.indexOf("/* ---- Workspace regions");
    const end = css.indexOf("/* ---- Mobile web slice 3");
    expect(start).toBeGreaterThan(0);
    expect(end).toBeGreaterThan(start);
    const block = css.slice(start, end).replace(/\/\*[\s\S]*?\*\//g, "");
    expect(block).not.toMatch(/(^|[\s;{])(left|right|margin-left|margin-right|padding-left|padding-right|border-left|border-right)\s*:/);
  });
});

describe("workspace regions: show, hide, collapse", () => {
  it("shows and hides each region; main content stays mounted (typed input survives) and its DOM node is the same", async () => {
    const user = userEvent.setup();
    setup();
    await user.type(screen.getByLabelText("draft"), "abc");
    const input = screen.getByLabelText("draft");
    act2(() => { api.show("secondary"); api.show("bottom"); api.show("status"); });
    expect(screen.getByTestId("workspace")).toHaveClass("has-regions");
    expect(screen.getByRole("button", { name: "secondary-action" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "bottom-action" })).toBeInTheDocument();
    expect(screen.getByTestId("workspace-status")).toBeInTheDocument();
    expect(screen.getByLabelText("draft")).toBe(input);
    expect(input).toHaveValue("abc");
    act2(() => { api.hide("secondary"); api.hide("bottom"); api.hide("status"); });
    expect(screen.queryByTestId("workspace-secondary")).toBeNull();
    expect(screen.getByLabelText("draft")).toBe(input);
    expect(input).toHaveValue("abc");
    expect(screen.getByTestId("workspace")).not.toHaveClass("has-regions");
  });

  it("toggle works; the mandatory validation message stays in the document, visible and not inert, with every region open", () => {
    setup();
    act2(() => { api.toggle("secondary"); api.toggle("bottom"); api.toggle("status"); });
    const alert = screen.getByRole("alert");
    expect(alert).toBeVisible();
    expect(alert.closest("[inert]")).toBeNull();
    expect(alert.closest(".workspace-region")).toBeNull();
    act2(() => api.toggle("secondary"));
    expect(screen.queryByTestId("workspace-secondary")).toBeNull();
  });

  it("collapse hides the body (kept mounted), keeps the header and expand button, hides the splitter; expand restores", async () => {
    const user = userEvent.setup();
    setup();
    act2(() => api.show("secondary"));
    await user.click(screen.getByRole("button", { name: "Collapse panel" }));
    expect(api.layout.secondary.collapsed).toBe(true);
    expect(screen.getByTestId("workspace-secondary")).toHaveClass("is-collapsed");
    expect(screen.queryByTestId("workspace-splitter-secondary")).toBeNull();
    expect(screen.getByRole("button", { name: "secondary-action", hidden: true })).not.toBeVisible();
    const expand = screen.getByRole("button", { name: "Expand panel" });
    expect(expand).toHaveAttribute("aria-expanded", "false");
    await user.click(expand);
    expect(screen.getByRole("button", { name: "secondary-action" })).toBeVisible();
    expect(screen.getByTestId("workspace-splitter-secondary")).toBeInTheDocument();
  });

  it("the region's own close button hides it; reset returns every region to the default", async () => {
    const user = userEvent.setup();
    setup();
    act2(() => { api.show("secondary"); api.setSize("secondary", 500); api.collapse("secondary"); });
    act2(() => api.expand("secondary"));
    await user.click(screen.getByTestId("workspace-close-secondary"));
    expect(api.layout.secondary.visible).toBe(false);
    act2(() => { api.show("bottom"); api.setSize("bottom", 300); });
    act2(() => api.reset());
    expect(api.layout).toEqual(defaultWorkspaceLayout());
    expect(screen.queryByTestId("workspace-bottom")).toBeNull();
  });
});

describe("workspace regions: resize", () => {
  const sep = () => screen.getByTestId("workspace-splitter-secondary");

  it("splitter exposes role=separator with value, min, max and orientation", () => {
    setup();
    act2(() => { api.show("secondary"); api.show("bottom"); });
    expect(sep()).toHaveAttribute("role", "separator");
    expect(sep()).toHaveAttribute("aria-orientation", "vertical");
    expect(sep()).toHaveAttribute("aria-valuenow", String(REGION_LIMITS.secondary.initial));
    expect(sep()).toHaveAttribute("aria-valuemin", String(REGION_LIMITS.secondary.min));
    expect(sep()).toHaveAttribute("aria-valuemax", String(REGION_LIMITS.secondary.max));
    expect(sep()).toHaveAttribute("tabindex", "0");
    expect(sep()).toHaveAccessibleName("Resize side panel");
    expect(sep()).toHaveAttribute("aria-controls", "workspace-secondary");
    const h = screen.getByTestId("workspace-splitter-bottom");
    expect(h).toHaveAttribute("aria-orientation", "horizontal");
    expect(h).toHaveAttribute("aria-valuenow", String(REGION_LIMITS.bottom.initial));
  });

  it("LTR: ArrowLeft grows and ArrowRight shrinks the secondary region; Shift is a larger step; Home/End clamp to min/max", async () => {
    const user = userEvent.setup();
    setup("en");
    act2(() => api.show("secondary"));
    sep().focus();
    const start = REGION_LIMITS.secondary.initial, step = REGION_LIMITS.secondary.step;
    await user.keyboard("{ArrowLeft}");
    expect(sep()).toHaveAttribute("aria-valuenow", String(start + step));
    await user.keyboard("{ArrowRight}{ArrowRight}");
    expect(sep()).toHaveAttribute("aria-valuenow", String(start - step));
    await user.keyboard("{Shift>}{ArrowLeft}{/Shift}");
    expect(sep()).toHaveAttribute("aria-valuenow", String(start - step + step * 4));
    await user.keyboard("{End}");
    expect(sep()).toHaveAttribute("aria-valuenow", String(REGION_LIMITS.secondary.max));
    await user.keyboard("{ArrowLeft}");
    expect(sep()).toHaveAttribute("aria-valuenow", String(REGION_LIMITS.secondary.max));
    await user.keyboard("{Home}");
    expect(sep()).toHaveAttribute("aria-valuenow", String(REGION_LIMITS.secondary.min));
    await user.keyboard("{ArrowRight}");
    expect(sep()).toHaveAttribute("aria-valuenow", String(REGION_LIMITS.secondary.min));
    expect(screen.getByTestId("workspace-secondary").style.getPropertyValue("--region-size")).toBe(`${REGION_LIMITS.secondary.min}px`);
  });

  it("QA-019: double-click and Escape reset the size to the default; the redundant width slider is gone", async () => {
    const user = userEvent.setup();
    setup("en");
    act2(() => api.show("secondary"));
    sep().focus();
    await user.keyboard("{End}");
    expect(sep()).toHaveAttribute("aria-valuenow", String(REGION_LIMITS.secondary.max));
    await user.keyboard("{Escape}");
    expect(sep()).toHaveAttribute("aria-valuenow", String(REGION_LIMITS.secondary.initial));
    await user.keyboard("{Home}");
    expect(sep()).toHaveAttribute("aria-valuenow", String(REGION_LIMITS.secondary.min));
    await user.dblClick(sep());
    expect(sep()).toHaveAttribute("aria-valuenow", String(REGION_LIMITS.secondary.initial));
    expect(screen.queryByRole("slider")).toBeNull();
  });

  it("RTL: the keys are mirrored (ArrowRight grows, ArrowLeft shrinks)", async () => {
    const user = userEvent.setup();
    setup("ar");
    act2(() => api.show("secondary"));
    sep().focus();
    const start = REGION_LIMITS.secondary.initial, step = REGION_LIMITS.secondary.step;
    await user.keyboard("{ArrowRight}");
    expect(sep()).toHaveAttribute("aria-valuenow", String(start + step));
    await user.keyboard("{ArrowLeft}{ArrowLeft}");
    expect(sep()).toHaveAttribute("aria-valuenow", String(start - step));
  });

  it("the bottom panel grows with ArrowUp and shrinks with ArrowDown, within its limits", async () => {
    const user = userEvent.setup();
    setup();
    act2(() => api.show("bottom"));
    const h = screen.getByTestId("workspace-splitter-bottom");
    h.focus();
    await user.keyboard("{ArrowUp}");
    expect(h).toHaveAttribute("aria-valuenow", String(REGION_LIMITS.bottom.initial + REGION_LIMITS.bottom.step));
    await user.keyboard("{Home}{ArrowDown}");
    expect(h).toHaveAttribute("aria-valuenow", String(REGION_LIMITS.bottom.min));
    await user.keyboard("{End}{ArrowUp}");
    expect(h).toHaveAttribute("aria-valuenow", String(REGION_LIMITS.bottom.max));
  });

  it("QA-019: Escape during a pointer drag puts the size back as it was when the drag began", () => {
    setup("en");
    act2(() => api.show("secondary"));
    fireEvent.pointerDown(sep(), { button: 0, clientX: 800, pointerId: 1 });
    fireEvent.pointerMove(sep(), { clientX: 700, pointerId: 1 });
    expect(sep()).toHaveAttribute("aria-valuenow", "420");
    fireEvent.keyDown(sep(), { key: "Escape" });
    expect(sep()).toHaveAttribute("aria-valuenow", String(REGION_LIMITS.secondary.initial));
    fireEvent.pointerMove(sep(), { clientX: 600, pointerId: 1 });
    expect(sep()).toHaveAttribute("aria-valuenow", String(REGION_LIMITS.secondary.initial));   // the drag is over
  });

  it("pointer drag (LTR): dragging toward inline-start grows, clamps at max and min", () => {
    setup("en");
    act2(() => api.show("secondary"));
    fireEvent.pointerDown(sep(), { button: 0, clientX: 800, pointerId: 1 });
    fireEvent.pointerMove(sep(), { clientX: 750, pointerId: 1 });
    expect(sep()).toHaveAttribute("aria-valuenow", "370");
    fireEvent.pointerMove(sep(), { clientX: 0, pointerId: 1 });
    expect(sep()).toHaveAttribute("aria-valuenow", String(REGION_LIMITS.secondary.max));
    fireEvent.pointerMove(sep(), { clientX: 5000, pointerId: 1 });
    expect(sep()).toHaveAttribute("aria-valuenow", String(REGION_LIMITS.secondary.min));
    fireEvent.pointerUp(sep(), { pointerId: 1 });
    fireEvent.pointerMove(sep(), { clientX: 700, pointerId: 1 });
    expect(sep()).toHaveAttribute("aria-valuenow", String(REGION_LIMITS.secondary.min)); // no drag after release
  });

  it("pointer drag (RTL): dragging rightwards (toward inline-start) grows the left-hand region", () => {
    setup("ar");
    act2(() => api.show("secondary"));
    fireEvent.pointerDown(sep(), { button: 0, clientX: 300, pointerId: 1 });
    fireEvent.pointerMove(sep(), { clientX: 350, pointerId: 1 });
    expect(sep()).toHaveAttribute("aria-valuenow", "370");
    fireEvent.pointerUp(sep(), { pointerId: 1 });
  });

  it("pointer drag on the bottom panel: dragging up grows it", () => {
    setup();
    act2(() => api.show("bottom"));
    const h = screen.getByTestId("workspace-splitter-bottom");
    fireEvent.pointerDown(h, { button: 0, clientY: 500, pointerId: 1 });
    fireEvent.pointerMove(h, { clientY: 450, pointerId: 1 });
    expect(h).toHaveAttribute("aria-valuenow", "250");
    fireEvent.pointerUp(h, { pointerId: 1 });
  });

  it("setSize clamps and ignores non-finite values", () => {
    setup();
    act2(() => { api.show("secondary"); api.setSize("secondary", 99999); });
    expect(api.layout.secondary.size).toBe(REGION_LIMITS.secondary.max);
    act2(() => api.setSize("secondary", -5));
    expect(api.layout.secondary.size).toBe(REGION_LIMITS.secondary.min);
    act2(() => api.setSize("secondary", Number.NaN));
    expect(api.layout.secondary.size).toBe(REGION_LIMITS.secondary.initial);
  });
});

describe("workspace regions: narrow viewports (drawers)", () => {
  beforeEach(() => { narrow = true; });

  it("the secondary region becomes a modal dialog: focus moves in, background inert, no splitter or collapse, Escape closes and returns focus", async () => {
    const user = userEvent.setup();
    setup();
    const input = screen.getByLabelText("draft");
    await user.click(input);
    input.focus();
    act2(() => api.show("secondary"));
    const dlg = screen.getByRole("dialog", { name: "Info" });
    expect(dlg).toHaveAttribute("aria-modal", "true");
    expect(screen.queryByTestId("workspace-splitter-secondary")).toBeNull();
    expect(screen.queryByTestId("workspace-collapse-secondary")).toBeNull();
    expect(screen.getByTestId("workspace-close-secondary")).toHaveFocus();
    expect(document.querySelector(".workspace-main")).toHaveAttribute("inert");
    expect(screen.getByRole("banner")).toHaveAttribute("inert");
    expect(screen.getByTestId("workspace-backdrop")).toBeInTheDocument();
    expect(document.body.style.overflow).toBe("hidden");
    await user.keyboard("{Escape}");
    expect(api.layout.secondary.visible).toBe(false);
    expect(screen.queryByRole("dialog", { name: "Info" })).toBeNull();
    expect(document.querySelector(".workspace-main")).not.toHaveAttribute("inert");
    expect(document.body.style.overflow).toBe("");
    await act(async () => { await new Promise((r) => requestAnimationFrame(() => r(null))); });
    expect(screen.getByLabelText("draft")).toHaveFocus();
    expect(input).toHaveValue(""); // main content untouched
  });

  it("traps Tab inside the drawer and the backdrop closes it", async () => {
    const user = userEvent.setup();
    setup();
    act2(() => api.show("secondary"));
    const close = screen.getByTestId("workspace-close-secondary");
    const action = screen.getByRole("button", { name: "secondary-action" });
    action.focus();
    await user.tab();
    expect(close).toHaveFocus();
    await user.tab({ shift: true });
    expect(action).toHaveFocus();
    await user.click(screen.getByTestId("workspace-backdrop"));
    expect(api.layout.secondary.visible).toBe(false);
  });

  it("only the most recently shown of secondary/bottom is the open drawer; the other waits hidden and returns when the first closes", () => {
    setup();
    act2(() => { api.show("secondary"); });
    act2(() => { api.show("bottom"); });
    expect(screen.getByRole("dialog", { name: "Details" })).toBeInTheDocument();
    expect(screen.queryByTestId("workspace-secondary")).toBeNull();
    act2(() => api.hide("bottom"));
    expect(screen.getByRole("dialog", { name: "Info" })).toBeInTheDocument();
  });

  it("the status bar stays in the flow (not a drawer); main content is not compressed by an overlay and no inert is applied for it", () => {
    setup();
    act2(() => api.show("status"));
    expect(screen.getByTestId("workspace-status")).not.toHaveAttribute("inert");
    expect(screen.queryByTestId("workspace-backdrop")).toBeNull();
    expect(document.querySelector(".workspace-main")).not.toHaveAttribute("inert");
  });

  it("crossing the breakpoint switches between inline region and drawer without remounting the main content", () => {
    narrow = false;
    setup();
    const input = screen.getByLabelText("draft");
    fireEvent.change(input, { target: { value: "keep" } });
    act2(() => api.show("secondary"));
    expect(screen.queryByRole("dialog", { name: "Info" })).toBeNull();
    expect(screen.getByTestId("workspace-splitter-secondary")).toBeInTheDocument();
    resize(true);
    expect(screen.getByRole("dialog", { name: "Info" })).toBeInTheDocument();
    resize(false);
    expect(screen.queryByRole("dialog", { name: "Info" })).toBeNull();
    expect(screen.getByTestId("workspace-secondary")).toBeInTheDocument();
    expect(screen.getByLabelText("draft")).toBe(input);
    expect(input).toHaveValue("keep");
  });
});

describe("workspace regions: language switch and storage seam", () => {
  it("switching Arabic <-> English mirrors the region (same DOM, same size) and keeps the typed input", async () => {
    const user = userEvent.setup();
    setup("en");
    await user.type(screen.getByLabelText("draft"), "x1");
    const input = screen.getByLabelText("draft");
    act2(() => { api.show("secondary"); api.setSize("secondary", 400); });
    const region = screen.getByTestId("workspace-secondary");
    expect(document.documentElement.dir).toBe("ltr");
    await user.click(screen.getByRole("button", { name: "to-ar" }));
    expect(document.documentElement.dir).toBe("rtl");
    expect(screen.getByTestId("workspace-secondary")).toBe(region);
    expect(api.layout.secondary.size).toBe(400);
    expect(screen.getByLabelText("draft")).toBe(input);
    expect(input).toHaveValue("x1");
    expect(screen.getByTestId("workspace-splitter-secondary")).toHaveAccessibleName("تغيير العرض");
  });

  it("layout changes are saved to the storage interface and restored (sanitized) from it", () => {
    const storage = createMemoryLayoutStorage();
    const { unmount } = setup("en", storage);
    act2(() => { api.show("secondary"); api.setSize("secondary", 420); api.show("status"); });
    expect(storage.snapshot()?.secondary).toEqual({ visible: true, collapsed: false, size: 420 });
    expect(storage.snapshot()?.status.visible).toBe(true);
    unmount();
    setup("en", storage);
    expect(api.layout.secondary).toEqual({ visible: true, collapsed: false, size: 420 });
    expect(screen.getByTestId("workspace-secondary")).toBeInTheDocument();
  });

  it("a throwing or corrupt storage never breaks the layout", () => {
    const bad: WorkspaceLayoutStorage = { load: () => { throw new Error("denied"); }, save: () => { throw new Error("denied"); } };
    setup("en", bad);
    act2(() => api.show("secondary"));
    expect(screen.getByTestId("workspace-secondary")).toBeInTheDocument();
    const corrupt: WorkspaceLayoutStorage = { load: () => ({ secondary: { visible: true, size: 99999, collapsed: "yes" as unknown as boolean }, bottom: "x" as never }), save: () => undefined };
    document.body.innerHTML = "";
    setup("en", corrupt);
    expect(api.layout.secondary).toEqual({ visible: true, collapsed: false, size: REGION_LIMITS.secondary.max });
    expect(api.layout.bottom).toEqual(defaultWorkspaceLayout().bottom);
  });
});

describe("workspace regions: footer on long pages (bottom panel + status bar)", () => {
  it("the bottom panel and status bar share one sticky container that keeps its space in the flow and sits below drawers and dialogs", async () => {
    const { readFileSync } = await import("node:fs");
    const { join } = await import("node:path");
    const css = readFileSync(join(__dirname, "../../../apps/web/src/app.css"), "utf8");
    const rule = /\.workspace-footer \{([^}]*)\}/.exec(css)![1]!;
    expect(rule).toMatch(/position: sticky/);
    expect(rule).toMatch(/inset-block-end: 0/);
    const z = Number(/z-index: (\d+)/.exec(rule)![1]);
    expect(z).toBeLessThan(Number(/\.workspace-backdrop \{[^}]*z-index: (\d+)/.exec(css)![1]));
    expect(z).toBeLessThan(Number(/\.workspace-region\.is-drawer \{[^}]*z-index: (\d+)/.exec(css)![1]));
    expect(rule).not.toMatch(/position: (fixed|absolute)/);
  });

  it("wide: both live in the footer container after the main row; narrow: the bottom drawer is outside it (so it is not capped by its stacking context)", () => {
    setup();
    act2(() => { api.show("bottom"); api.show("status"); });
    const footer = screen.getByTestId("workspace-footer");
    expect(footer).toContainElement(screen.getByTestId("workspace-bottom"));
    expect(footer).toContainElement(screen.getByTestId("workspace-status"));
    expect(footer.previousElementSibling).toBe(document.querySelector(".workspace-row"));
    resize(true);
    expect(screen.getByTestId("workspace-footer")).not.toContainElement(screen.getByTestId("workspace-bottom"));
    expect(screen.getByTestId("workspace-footer")).toContainElement(screen.getByTestId("workspace-status"));
  });

  it("no footer container without a bottom panel or status bar", () => {
    setup();
    act2(() => api.show("secondary"));
    expect(screen.queryByTestId("workspace-footer")).toBeNull();
  });
});

describe("workspace regions: registrant stack, persistence timing, drawer keys", () => {
  it("the last registrant is shown and the previous one is restored when it unmounts; a content update keeps its position", () => {
    function Reg({ label }: { label: string }) { useWorkspaceRegion("secondary", { title: "B", content: <p>{label}</p> }); return null; }
    function Host() { const [on, setOn] = useState(true); const [label, setLabel] = useState("B1"); return (<><button onClick={() => setOn(false)}>drop-b</button><button onClick={() => setLabel("B2")}>edit-b</button>{on && <Reg label={label} />}</>); }
    function A() { const [v, setV] = useState("content-a"); useWorkspaceRegion("secondary", { title: "A", content: <p>{v}</p> }); return <button onClick={() => setV("content-a2")}>edit-a</button>; }
    setup("en", undefined, <><A /><Host /></>);
    act2(() => api.show("secondary"));
    expect(screen.getByText("B1")).toBeInTheDocument();
    expect(screen.queryByText("content-a")).toBeNull();
    fireEvent.click(screen.getByText("edit-b"));
    expect(screen.getByText("B2")).toBeInTheDocument();
    fireEvent.click(screen.getByText("edit-a")); // updating the registrant UNDER the top one must not bring it to the top
    expect(screen.getByText("B2")).toBeInTheDocument();
    expect(screen.queryByText("content-a2")).toBeNull();
    fireEvent.click(screen.getByText("drop-b"));
    expect(screen.getByText("content-a2")).toBeInTheDocument();
    expect(screen.getByRole("complementary", { name: "A" })).toBeInTheDocument();
  });

  it("a drag saves once on release, not on every pointer move; keyboard steps save each time", async () => {
    const saves: number[] = [];
    const base = createMemoryLayoutStorage();
    const storage: WorkspaceLayoutStorage = { load: () => base.load(), save: (s) => { saves.push(s.secondary.size); base.save(s); } };
    setup("en", storage);
    act2(() => api.show("secondary"));
    const sep = screen.getByTestId("workspace-splitter-secondary");
    const before = saves.length;
    fireEvent.pointerDown(sep, { button: 0, clientX: 800, pointerId: 1 });
    fireEvent.pointerMove(sep, { clientX: 780, pointerId: 1 });
    fireEvent.pointerMove(sep, { clientX: 760, pointerId: 1 });
    fireEvent.pointerMove(sep, { clientX: 740, pointerId: 1 });
    expect(saves.length).toBe(before);
    fireEvent.pointerUp(sep, { pointerId: 1 });
    expect(saves.length).toBe(before + 1);
    expect(saves[saves.length - 1]).toBe(REGION_LIMITS.secondary.initial + 60);
    fireEvent.pointerUp(sep, { pointerId: 1 });
    expect(saves.length).toBe(before + 1);
    sep.focus();
    await userEvent.setup().keyboard("{ArrowLeft}{ArrowLeft}");
    expect(saves.length).toBe(before + 3);
  });

  it("Tab trapping skips hidden, inert and disabled controls and includes summary elements", async () => {
    const user = userEvent.setup();
    narrow = true;
    function Rich() { useWorkspaceRegion("secondary", { title: "Info", content: (<><details><summary>more</summary><p>x</p></details><button disabled>off</button><div hidden><button>gone</button></div><textarea aria-label="note" /></>) }); return null; }
    setup("en", undefined, <Rich />);
    act2(() => api.show("secondary"));
    const close = screen.getByTestId("workspace-close-secondary");
    expect(close).toHaveFocus();
    screen.getByLabelText("note").focus();
    await user.tab();
    expect(close).toHaveFocus(); // textarea was the last usable control
    await user.tab({ shift: true });
    expect(screen.getByLabelText("note")).toHaveFocus();
  });

  it("a splitter unmounted mid-drag (region hidden) releases the drag so persistence resumes", () => {
    const base = createMemoryLayoutStorage();
    setup("en", base);
    act2(() => api.show("secondary"));
    fireEvent.pointerDown(screen.getByTestId("workspace-splitter-secondary"), { button: 0, clientX: 800, pointerId: 1 });
    act2(() => api.hide("secondary"));
    expect(base.snapshot()?.secondary.visible).toBe(false);
    act2(() => api.show("status"));
    expect(base.snapshot()?.status.visible).toBe(true);
  });

  it("the measured footer height is published as --workspace-footer-height while the footer is shown and removed when it is hidden", () => {
    setup();
    expect(document.documentElement.style.getPropertyValue("--workspace-footer-height")).toBe("");
    act2(() => api.show("status"));
    expect(document.documentElement.style.getPropertyValue("--workspace-footer-height")).toMatch(/^\d+px$/);
    act2(() => api.hide("status"));
    expect(document.documentElement.style.getPropertyValue("--workspace-footer-height")).toBe("");
  });

  it("Escape handled by an inner widget (defaultPrevented) does not close the drawer; a bare Escape does", async () => {
    const user = userEvent.setup();
    narrow = true;
    function Widget() { useWorkspaceRegion("secondary", { title: "Info", content: <input aria-label="combo" onKeyDown={(e) => { if (e.key === "Escape") e.preventDefault(); }} /> }); return null; }
    setup("en", undefined, <Widget />);
    act2(() => api.show("secondary"));
    screen.getByLabelText("combo").focus();
    await user.keyboard("{Escape}");
    expect(api.layout.secondary.visible).toBe(true);
    screen.getByTestId("workspace-close-secondary").focus();
    await user.keyboard("{Escape}");
    expect(api.layout.secondary.visible).toBe(false);
  });
});

describe("F-113 collapse arrow points to the pane edge in both directions", () => {
  const glyph = () => screen.getByTestId("workspace-collapse-secondary").textContent;
  beforeEach(() => { narrow = false; });
  it("English LTR: pane on the right: collapse points right, expand points left", async () => {
    const user = userEvent.setup();
    setup("en");
    act2(() => api.show("secondary"));
    expect(glyph()).toBe("\u25B8");
    await user.click(screen.getByTestId("workspace-collapse-secondary"));
    expect(glyph()).toBe("\u25C2");
  });
  it("Arabic RTL: pane on the left: collapse points left, expand points right", async () => {
    const user = userEvent.setup();
    setup("ar");
    act2(() => api.show("secondary"));
    expect(glyph()).toBe("\u25C2");
    await user.click(screen.getByTestId("workspace-collapse-secondary"));
    expect(glyph()).toBe("\u25B8");
  });
});
