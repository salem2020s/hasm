import { act, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useMemo } from "react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { WorkspaceLayoutProvider, useWorkspace, CollapsibleFilters, ColumnChooser, I18nProvider, PreferenceStoreProvider, createMemoryPreferenceStore, createServerPreferenceStore, useColumnVisibility, type ColumnDef, type PreferenceTransport } from "./index";

const catalog = { ar: { "view.columns": "الأعمدة", "view.columns_hidden": "{n}", "view.columns_required": "x", "view.columns_reset": "r", "rd.filters": "المرشحات", "rd.filters_hide": "إخفاء", "rd.filters_show": "إظهار" },
  en: { "view.columns": "Columns", "view.columns_hidden": "{n} hidden", "view.columns_required": "x", "view.columns_reset": "r", "rd.filters": "Filters", "rd.filters_hide": "Hide", "rd.filters_show": "Show" } };
const DEFS: ColumnDef[] = [{ key: "code", required: true }, { key: "memo" }, { key: "note" }];
function Screen() {
  const defs = useMemo(() => DEFS, []);
  const vis = useColumnVisibility("coa", defs);
  return <><ColumnChooser visibility={vis} labelOf={(k) => `col-${k}`} testId="cc" /><span data-testid="cols">{vis.visibleKeys.join(",")}</span>
    <CollapsibleFilters persistId="coa" testId="f" summary="sum"><span data-testid="field">field</span></CollapsibleFilters></>;
}
afterEach(() => vi.useRealTimers());

describe("screens follow values that arrive from the server after they mounted (W1-S6)", () => {
  it("hydrates hidden columns and the collapsed filter bar, and saves a later change in the schema the server expects", async () => {
    const rows = [
      { key: "columns", screen: "coa", value: { order: ["memo", "note"], visible: ["note"] }, revision: 2, companyId: null },
      { key: "filters", screen: "coa", value: { values: { collapsed: true } }, revision: 5, companyId: null },
    ];
    let resolve!: (r: typeof rows) => void;
    const put = vi.fn(async (key: string, screen: string | undefined, value: unknown, revision: number) => ({ key, screen: screen ?? null, value, revision: revision + 1 }));
    const t: PreferenceTransport = { list: () => new Promise((r) => { resolve = r; }), get: async () => null, put, remove: async () => undefined };
    const store = createServerPreferenceStore(createMemoryPreferenceStore(), { debounceMs: 1 });
    render(<I18nProvider catalog={catalog}><PreferenceStoreProvider store={store}><Screen /></PreferenceStoreProvider></I18nProvider>);
    expect(screen.getByTestId("cols")).toHaveTextContent("code,memo,note");   // nothing loaded yet: as before
    const loading = store.attach(t, "u1");
    await act(async () => { resolve(rows); await loading; });
    expect(screen.getByTestId("cols")).toHaveTextContent("code,note");
    expect(screen.getByTestId("report-filters-toggle")).toHaveAttribute("aria-expanded", "false");
    expect(screen.getByTestId("field")).toBeInTheDocument();                    // fields stay mounted
    await userEvent.click(screen.getByTestId("cc-toggle"));
    await userEvent.click(screen.getByTestId("cc-note"));                       // hide note too
    await act(async () => { await new Promise((r) => setTimeout(r, 30)); });
    expect(put).toHaveBeenCalledWith("columns", "coa", { order: ["memo", "note"], visible: [] }, 2);
  });
});

describe("sign-out then another user (PR 328 M-1)", () => {
  it("the mounted workspace layout provider drops user A's status bar and Focus Mode when the session ends", async () => {
    const rows = [
      { key: "focusMode", screen: null, value: true, revision: 1, companyId: null },
      { key: "statusBar", screen: null, value: { visible: true }, revision: 1, companyId: null },
    ];
    const t: PreferenceTransport = { list: async () => rows, get: async () => null, put: vi.fn(async (key: string, screen: string | undefined, value: unknown, revision: number) => ({ key, screen: screen ?? null, value, revision: revision + 1 })), remove: async () => undefined };
    const store = createServerPreferenceStore(createMemoryPreferenceStore(), { debounceMs: 1 });
    function Probe() { const w = useWorkspace(); return <span data-testid="probe">{`${w.focusMode}|${w.layout.status.visible}`}</span>; }
    render(<WorkspaceLayoutProvider preferences={store}><Probe /></WorkspaceLayoutProvider>);
    await act(async () => { await store.attach(t, "A"); });
    expect(screen.getByTestId("probe")).toHaveTextContent("true|true");
    await act(async () => { store.detach(); });
    expect(screen.getByTestId("probe")).toHaveTextContent("false|false");
    await act(async () => { await new Promise((r) => setTimeout(r, 20)); await store.attach(t, "B"); });
    expect(t.put).not.toHaveBeenCalled();                          // nothing of A is written under B
  });
});
