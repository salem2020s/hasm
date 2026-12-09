import { WorkspaceLayoutProvider, I18nProvider, createMemoryPreferenceStore, PreferenceStoreProvider } from "@hasm/ui";
import { act, fireEvent, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { App } from "./App";
import { catalog } from "./messages";
import { signedIn } from "./test-utils";

/**
 * UI roadmap slice 2 on the REAL application: the notes editor (an unsaved form) stays mounted and keeps its input, selection and focus while Learning Mode, the Information
 * panel and the Calculator are opened, closed and combined and while the shell's real width changes (simulated: jsdom has no layout engine). Arabic RTL and English LTR.
 */
let width = 1366;
const observers = new Set<() => void>();
class FakeResizeObserver { cb: () => void; constructor(cb: () => void) { this.cb = cb; } observe() { observers.add(this.cb); } disconnect() { observers.delete(this.cb); } unobserve() { observers.delete(this.cb); } }
const resizeTo = (w: number) => act(() => { width = w; observers.forEach((cb) => cb()); });
const originalRect = HTMLElement.prototype.getBoundingClientRect;
let prefs = createMemoryPreferenceStore();

beforeEach(() => {
  width = 1366; observers.clear(); prefs = createMemoryPreferenceStore(); localStorage.clear();
  (window as unknown as { ResizeObserver: unknown }).ResizeObserver = FakeResizeObserver;
  HTMLElement.prototype.getBoundingClientRect = function (this: HTMLElement) {
    return this.classList.contains("app-shell") ? ({ width, height: 800, top: 0, left: 0, right: width, bottom: 800, x: 0, y: 0, toJSON: () => ({}) } as DOMRect) : originalRect.call(this);
  };
});
afterEach(() => { HTMLElement.prototype.getBoundingClientRect = originalRect; delete (window as unknown as { ResizeObserver?: unknown }).ResizeObserver; document.body.style.overflow = ""; });

async function enter(locale: "en" | "ar") {
  const c = signedIn({ selectCompany: vi.fn().mockResolvedValue({ companyId: "c1" }), listNotes: vi.fn().mockResolvedValue([]) }, []);
  localStorage.setItem("hasm.locale", locale);
  window.location.hash = "#/account/notes";
  render(<I18nProvider catalog={catalog}><PreferenceStoreProvider store={prefs}><WorkspaceLayoutProvider preferences={prefs}><App client={c} /></WorkspaceLayoutProvider></PreferenceStoreProvider></I18nProvider>);
  await screen.findByTestId("view-menu-button");
  await userEvent.click(await screen.findByTestId("notes-new"));
  return await screen.findByTestId("note-body");
}
const choose = async (id: string) => { await userEvent.click(screen.getByTestId("view-menu-button")); await userEvent.click(await screen.findByTestId(`view-menu-${id}`)); };
/** Lets the drawer's deferred focus restoration (a requestAnimationFrame scheduled when an earlier drawer closed) run before the next keyboard step, so the key goes to a settled focus owner instead of racing it. */
const settleFrames = () => act(async () => { for (let i = 0; i < 2; i++) await new Promise<void>((r) => requestAnimationFrame(() => r())); });
const shell = () => document.querySelector(".app-shell") as HTMLElement;

describe.each([["en", "ltr"], ["ar", "rtl"]] as const)("adaptive workspace on the real app (%s, %s)", (loc, dir) => {
  it("Learning + Information + Calculator together, opened/closed and resized: the unsaved editor and the calculator keep their state", async () => {
    const body = (await enter(loc)) as HTMLTextAreaElement;
    expect(document.documentElement.dir).toBe(dir);
    const title = screen.getByTestId("note-title") as HTMLInputElement;
    fireEvent.change(title, { target: { value: "T-1 مسودة" } });
    fireEvent.change(body, { target: { value: "unsaved body 123" } });
    body.focus(); body.setSelectionRange(3, 9);

    const same = () => {
      expect(screen.getByTestId("note-body")).toBe(body);
      expect(screen.getByTestId("note-title")).toBe(title);
      expect(title.value).toBe("T-1 مسودة");
      expect(body.value).toBe("unsaved body 123");
      expect(body.selectionStart).toBe(3); expect(body.selectionEnd).toBe(9);
    };
    // Each tool opened through the real View menu moves focus into the menu and back; the document node and its input are what must never change.
    await choose("learning"); same();
    await choose("info"); same();
    expect(screen.getByTestId("secondary-tabs")).toBeInTheDocument();    // both panels share the region through the shared Tabs
    await choose("calculator-side"); same();
    await userEvent.click(screen.getByTestId("calc-key-digit-7"));
    await userEvent.click(screen.getByTestId("calc-key-op-add"));
    await userEvent.click(screen.getByTestId("calc-key-digit-5"));
    expect((screen.getByTestId("calc-display") as HTMLInputElement).value).toBe("5");

    body.focus(); body.setSelectionRange(3, 9);
    for (const w of [1100, 900, 1366, 700, 1920]) {
      resizeTo(w);
      same();
      expect((screen.getByTestId("calc-display") as HTMLInputElement).value).toBe("5");   // the docked calculator is never remounted by a width change
    }
    expect(shell().dataset.navMode).toBe("full");
    resizeTo(700);                                                        // panel (320) does not fit: drawer; the calculator stays in the side tool bay (no bottom dock exists)
    expect(screen.getByTestId("workspace-backdrop")).toBeInTheDocument();
    expect(screen.queryByTestId("workspace-bottom")).toBeNull();
    same();
    await settleFrames();   // the earlier drawer closing restores focus in a frame; wait for it to have run instead of racing it
    screen.getByTestId("workspace-secondary").querySelector<HTMLElement>(".workspace-close")!.focus();   // the drawer's own control owns focus (what the drawer moves it to when it opens)
    await userEvent.keyboard("{Escape}");                                 // Escape folds the modal drawer; the unsaved editor is untouched by it
    same();
    expect(screen.queryByTestId("workspace-backdrop")).toBeNull();
    await userEvent.click(screen.getByTestId("workspace-collapse-secondary"));   // unfold it again: the side-docked calculator kept its exact state
    expect((screen.getByTestId("calc-display") as HTMLInputElement).value).toBe("5");
    same();
    await choose("learning"); await choose("info");                       // switch both off (they were folded, not closed)
    same();
  }, 15000);   // the longest sequence of the file: explicit budget for heavily loaded CI hosts

  it("tool state is identical whether the width changes before or after a tool opens (order independence)", async () => {
    const body = (await enter(loc)) as HTMLTextAreaElement;
    fireEvent.change(body, { target: { value: "draft" } });
    resizeTo(800);
    await choose("info");
    expect(shell().dataset.navMode).toBe("compact");
    expect(screen.getByTestId("workspace-backdrop")).toBeInTheDocument();
    resizeTo(1920);
    expect(screen.queryByTestId("workspace-backdrop")).toBeNull();
    expect(screen.getByTestId("note-body")).toBe(body);
    expect(body.value).toBe("draft");
  });
});
