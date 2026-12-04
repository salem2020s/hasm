import { act, fireEvent, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useState } from "react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import {
  AppShell, I18nProvider, PREFERENCE_KEYS, clearWorkspacePreferences, ViewMenu, WorkspaceLayoutProvider, createLocalPreferenceStore, createMemoryPreferenceStore,
  useWorkspace, useWorkspaceRegion, type PreferenceStore, type WorkspaceApi,
} from "./index";

const catalog = {
  ar: { "nav.menu": "القائمة", "nav.close_menu": "إغلاق", "workspace.secondary": "اللوحة الجانبية", "workspace.collapse": "طي", "workspace.expand": "توسيع", "workspace.hide": "إغلاق اللوحة", "workspace.resize_secondary": "عرض", "workspace.resize_bottom": "ارتفاع", "workspace.bottom": "السفلية", "workspace.status": "الحالة", "view.menu": "عرض", "view.focus": "وضع التركيز", "view.reset": "إعادة ضبط تخطيط مساحة العمل" },
  en: { "nav.menu": "Menu", "nav.close_menu": "Close", "workspace.secondary": "Side panel", "workspace.collapse": "Collapse", "workspace.expand": "Expand", "workspace.hide": "Close panel", "workspace.resize_secondary": "Resize", "workspace.resize_bottom": "Resize bottom", "workspace.bottom": "Bottom panel", "workspace.status": "Status bar", "view.menu": "View", "view.focus": "Focus Mode", "view.reset": "Reset Workspace Layout" },
};

beforeEach(() => {
  window.matchMedia = ((q: string) => ({ matches: false, media: q, onchange: null, addEventListener: () => undefined, removeEventListener: () => undefined, addListener: () => undefined, removeListener: () => undefined, dispatchEvent: () => false })) as unknown as typeof window.matchMedia;
});
afterEach(() => { localStorage.clear(); vi.restoreAllMocks(); });

let api: WorkspaceApi;
function Probe() { api = useWorkspace(); return null; }
function Info() { useWorkspaceRegion("secondary", { title: "Info", content: <p>info body</p> }); return null; }
function Page() {
  const [v, setV] = useState("");
  return <><label>Memo<input value={v} onChange={(e) => setV(e.target.value)} /></label><p role="alert">Debit and credit must balance</p><button>Save</button></>;
}
function ui(prefs?: PreferenceStore, locale: "en" | "ar" = "en") {
  return (
    <I18nProvider catalog={catalog} defaultLocale={locale}>
      <WorkspaceLayoutProvider preferences={prefs}>
        <Probe /><Info />
        <AppShell brand={<b>brand</b>} nav={<nav>nav</nav>} header={<ViewMenu items={[{ id: "info", label: "Info panel", checked: api?.layout.secondary.visible ?? false, region: "secondary", onSelect: () => api.toggle("secondary") }]} />}>
          <Page />
        </AppShell>
      </WorkspaceLayoutProvider>
    </I18nProvider>
  );
}
const openMenu = async () => { await userEvent.click(screen.getByTestId("view-menu-button")); return screen.getByTestId("view-menu"); };

describe("PreferenceStore", () => {
  it("memory store round-trips and removes", () => {
    const s = createMemoryPreferenceStore({ a: 1 });
    s.set("b", { x: true }); expect(s.get("a")).toBe(1); expect(s.get("b")).toEqual({ x: true });
    s.remove("a"); expect(s.get("a")).toBeUndefined();
  });
  it("local store persists under a prefix and returns undefined for corrupt JSON", () => {
    const s = createLocalPreferenceStore();
    s.set("k", [1, 2]);
    expect(localStorage.getItem("hasm.pref.v1.k")).toBe("[1,2]");
    expect(s.get("k")).toEqual([1, 2]);
    localStorage.setItem("hasm.pref.v1.bad", "{not json");
    expect(s.get("bad")).toBeUndefined();
  });
  it("local store never throws when storage is blocked", () => {
    vi.spyOn(Storage.prototype, "getItem").mockImplementation(() => { throw new Error("blocked"); });
    vi.spyOn(Storage.prototype, "setItem").mockImplementation(() => { throw new Error("blocked"); });
    vi.spyOn(Storage.prototype, "removeItem").mockImplementation(() => { throw new Error("blocked"); });
    const s = createLocalPreferenceStore();
    expect(() => { s.set("k", 1); s.remove("k"); }).not.toThrow();
    expect(s.get("k")).toBeUndefined();
  });
});

describe("View menu", () => {
  it("is a button menu: opens, lists the existing entries with checked state, closes with Escape and returns focus", async () => {
    render(ui());
    const btn = screen.getByTestId("view-menu-button");
    expect(btn).toHaveAttribute("aria-haspopup", "menu");
    expect(btn).toHaveAttribute("aria-expanded", "false");
    const menu = await openMenu();
    expect(btn).toHaveAttribute("aria-expanded", "true");
    const items = Array.from(menu.querySelectorAll("[role^='menuitem']")).map((e) => e.textContent?.replace("✓", ""));
    expect(items).toEqual(["Info panel", "Focus Mode", "Reset Workspace Layout"]); // no placeholder entries
    expect(screen.getByTestId("view-menu-focus")).toHaveAttribute("aria-checked", "false");
    await userEvent.keyboard("{Escape}");
    expect(screen.queryByTestId("view-menu")).toBeNull();
    expect(btn).toHaveFocus();
  });

  it("is keyboard operable: ArrowDown opens on the first item, arrows/Home/End move, Enter chooses", async () => {
    render(ui());
    screen.getByTestId("view-menu-button").focus();
    await userEvent.keyboard("{ArrowDown}");
    await screen.findByTestId("view-menu");
    await act(async () => { await new Promise((r) => requestAnimationFrame(() => r(null))); });
    expect(screen.getByTestId("view-menu-info")).toHaveFocus();
    await userEvent.keyboard("{ArrowDown}");
    expect(screen.getByTestId("view-menu-focus")).toHaveFocus();
    await userEvent.keyboard("{End}");
    expect(screen.getByTestId("view-menu-reset")).toHaveFocus();
    await userEvent.keyboard("{ArrowDown}");
    expect(screen.getByTestId("view-menu-info")).toHaveFocus();
    await userEvent.keyboard("{Enter}");
    expect(screen.queryByTestId("view-menu")).toBeNull();
    expect(api.layout.secondary.visible).toBe(true);
    expect(screen.getByTestId("view-menu-button")).toHaveFocus();
  });

  it("closes on an outside click", async () => {
    render(ui());
    await openMenu();
    fireEvent.mouseDown(document.body);
    expect(screen.queryByTestId("view-menu")).toBeNull();
  });

  it("renders nothing without a workspace provider", () => {
    render(<I18nProvider catalog={catalog} defaultLocale="en"><ViewMenu /></I18nProvider>);
    expect(screen.queryByTestId("view-menu-button")).toBeNull();
  });

  it("is localized in Arabic", async () => {
    render(ui(undefined, "ar"));
    expect(screen.getByTestId("view-menu-button")).toHaveTextContent("عرض");
    await openMenu();
    expect(screen.getByTestId("view-menu-focus")).toHaveTextContent("وضع التركيز");
    expect(screen.getByTestId("view-menu-reset")).toHaveTextContent("إعادة ضبط تخطيط مساحة العمل");
  });
});

describe("Focus Mode", () => {
  it("hides the sidebar and optional regions, keeps content/validation/Save/top bar, and restores the exact previous layout", async () => {
    render(ui());
    act(() => { api.show("secondary"); api.setSize("secondary", 400); api.collapse("secondary"); });
    const before = JSON.stringify(api.layout);
    expect(screen.getByTestId("workspace-secondary")).toBeInTheDocument();
    await userEvent.type(screen.getByLabelText("Memo"), "draft text");
    await openMenu();
    await userEvent.click(screen.getByTestId("view-menu-focus"));
    expect(api.focusMode).toBe(true);
    expect(screen.queryByTestId("workspace-secondary")).toBeNull();
    expect(screen.getByTestId("sidebar")).toHaveAttribute("inert");
    expect(screen.getByTestId("sidebar").closest(".app-shell")).toHaveClass("is-focus");
    // mandatory content stays, typed input is untouched, and the menu to leave Focus Mode is still reachable
    expect(screen.getByRole("alert")).toHaveTextContent("Debit and credit must balance");
    expect(screen.getByRole("button", { name: "Save" })).toBeVisible();
    expect(screen.getByLabelText("Memo")).toHaveValue("draft text");
    expect(JSON.stringify(api.layout)).toBe(before);
    await openMenu();
    expect(screen.getByTestId("view-menu-focus")).toHaveAttribute("aria-checked", "true");
    await userEvent.click(screen.getByTestId("view-menu-focus"));
    expect(api.focusMode).toBe(false);
    expect(screen.getByTestId("workspace-secondary")).toHaveClass("is-collapsed");
    expect(JSON.stringify(api.layout)).toBe(before);
    expect(screen.getByLabelText("Memo")).toHaveValue("draft text");
    expect(screen.getByTestId("sidebar")).not.toHaveAttribute("inert");
  });

  it("choosing a region entry while Focus Mode is on leaves Focus Mode and shows the region (state matches the screen)", async () => {
    render(ui());
    act(() => { api.show("secondary"); api.setFocusMode(true); });
    expect(screen.queryByTestId("workspace-secondary")).toBeNull();
    await openMenu();
    expect(screen.getByTestId("view-menu-info")).toHaveAttribute("aria-checked", "false"); // hidden by Focus Mode reads as off
    await userEvent.click(screen.getByTestId("view-menu-info"));
    expect(api.focusMode).toBe(false);
    expect(api.layout.secondary.visible).toBe(true);
    expect(screen.getByTestId("workspace-secondary")).toBeInTheDocument();
    act(() => { api.hide("secondary"); api.setFocusMode(true); });
    await openMenu();
    await userEvent.click(screen.getByTestId("view-menu-info"));
    expect(api.focusMode).toBe(false);
    expect(screen.getByTestId("workspace-secondary")).toBeInTheDocument();
  });

  it("entries without a checked state are plain menuitems", async () => {
    render(<I18nProvider catalog={catalog} defaultLocale="en"><WorkspaceLayoutProvider><ViewMenu items={[{ id: "act", label: "Act", onSelect: () => undefined }]} /></WorkspaceLayoutProvider></I18nProvider>);
    await openMenu();
    expect(screen.getByTestId("view-menu-act")).toHaveAttribute("role", "menuitem");
    expect(screen.getByTestId("view-menu-act")).not.toHaveAttribute("aria-checked");
  });

  it("clearWorkspacePreferences removes only the workspace keys", () => {
    const s = createLocalPreferenceStore();
    localStorage.setItem("hasm.locale", "en");
    s.set(PREFERENCE_KEYS.workspaceFocus, true); s.set(PREFERENCE_KEYS.workspaceLayout, {});
    clearWorkspacePreferences(s);
    expect(localStorage.getItem("hasm.pref.v1.workspace.focus")).toBeNull();
    expect(localStorage.getItem("hasm.pref.v1.workspace.layout")).toBeNull();
    expect(localStorage.getItem("hasm.locale")).toBe("en");
  });

  it("hides the status bar and bottom panel while on, without changing them", () => {
    render(<I18nProvider catalog={catalog} defaultLocale="en"><WorkspaceLayoutProvider><Probe /><Info /><AppShell brand="b" nav="n" header="h"><Page /></AppShell></WorkspaceLayoutProvider></I18nProvider>);
    act(() => { api.show("status"); api.show("secondary"); });
    expect(screen.getByTestId("workspace-status")).toBeInTheDocument();
    act(() => api.setFocusMode(true));
    expect(screen.queryByTestId("workspace-status")).toBeNull();
    act(() => api.setFocusMode(false));
    expect(screen.getByTestId("workspace-status")).toBeInTheDocument();
    expect(api.layout.status.visible).toBe(true);
  });

  it("Reset Workspace Layout restores defaults and turns Focus Mode off", async () => {
    render(ui());
    act(() => { api.show("secondary"); api.setSize("secondary", 500); api.setFocusMode(true); });
    await openMenu();
    await userEvent.click(screen.getByTestId("view-menu-reset"));
    expect(api.focusMode).toBe(false);
    expect(api.layout.secondary).toEqual({ visible: false, collapsed: false, size: 320 });
  });

  it("persists layout flags and Focus Mode through the preference store and restores them on the next start", () => {
    const prefs = createMemoryPreferenceStore();
    const first = render(ui(prefs));
    act(() => { api.show("secondary"); api.setSize("secondary", 420); api.setFocusMode(true); });
    expect(prefs.get(PREFERENCE_KEYS.workspaceFocus)).toBe(true);
    first.unmount();
    render(ui(prefs));
    expect(api.focusMode).toBe(true);
    expect(api.layout.secondary).toMatchObject({ visible: true, size: 420 });
    act(() => api.setFocusMode(false));
    expect(prefs.get(PREFERENCE_KEYS.workspaceFocus)).toBeUndefined();
  });

  it("ignores corrupt stored values (schema validation) and survives a throwing store", () => {
    const bad = createMemoryPreferenceStore({ [PREFERENCE_KEYS.workspaceFocus]: "yes", [PREFERENCE_KEYS.workspaceLayout]: { secondary: { visible: "true", size: 99999, collapsed: 1 }, status: 7 } });
    render(ui(bad));
    expect(api.focusMode).toBe(false);
    expect(api.layout.secondary).toEqual({ visible: false, collapsed: false, size: 640 });
    const boom: PreferenceStore = { get: () => { throw new Error("x"); }, set: () => { throw new Error("x"); }, remove: () => { throw new Error("x"); } };
    render(ui(boom));
    act(() => api.setFocusMode(true));
    expect(api.focusMode).toBe(true);
  });
});

describe("View menu list is keyboard-reachable when it scrolls (axe scrollable-region-focusable, D-413)", () => {
  it("the menu element itself is focusable (tabindex 0) so a scrollable list can be scrolled by keyboard; Tab from inside it closes it", async () => {
    render(ui());
    const menu = await openMenu();
    expect(menu).toHaveAttribute("tabindex", "0");
    menu.focus();
    expect(menu).toHaveFocus();
    await userEvent.tab();
    expect(screen.queryByTestId("view-menu")).toBeNull();
  });
});
