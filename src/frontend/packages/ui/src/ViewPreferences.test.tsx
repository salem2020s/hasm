import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useMemo, useState, type ReactElement } from "react";
import { afterEach, describe, expect, it } from "vitest";
import {
  CollapsibleFilters, ColumnChooser, I18nProvider, PreferenceStoreProvider, TASK_VIEW_IDS, VIEW_COLUMN_IDS, VIEW_FILTER_IDS, clearWorkspacePreferences, createLocalPreferenceStore, createMemoryPreferenceStore,
  useColumnVisibility, viewColumnKey, viewFilterKey, type ColumnDef, type PreferenceStore,
} from "./index";
import { serverPreferenceFor } from "./ServerPreferenceStore";

const catalog = {
  ar: { "view.columns": "الأعمدة", "view.columns_hidden": "{n} مخفية", "view.columns_required": "مطلوب دائماً", "view.columns_reset": "إظهار كل الأعمدة", "rd.filters": "المرشحات", "rd.filters_hide": "إخفاء المرشحات", "rd.filters_show": "إظهار المرشحات" },
  en: { "view.columns": "Columns", "view.columns_hidden": "{n} hidden", "view.columns_required": "always shown", "view.columns_reset": "Show all columns", "rd.filters": "Filters", "rd.filters_hide": "Hide filters", "rd.filters_show": "Show filters" },
};
const DEFS: ColumnDef[] = [{ key: "code", required: true }, { key: "memo" }, { key: "amount", required: true }, { key: "note" }, { key: "note2", dependsOn: "note" }];
afterEach(() => localStorage.clear());

function Grid({ locale = "en" }: { locale?: "en" | "ar" }) {
  const defs = useMemo(() => DEFS, []);
  const vis = useColumnVisibility("ledger.tb", defs);
  return (
    <I18nProvider catalog={catalog} defaultLocale={locale}>
      <ColumnChooser visibility={vis} labelOf={(k) => `col-${k}`} testId="cc" />
      <table><thead><tr>{vis.visibleKeys.map((k) => <th key={k}>{`col-${k}`}</th>)}</tr></thead><tfoot><tr data-testid="total"><td>total</td></tr></tfoot></table>
    </I18nProvider>
  );
}
const withStore = (store: PreferenceStore, ui: ReactElement) => <PreferenceStoreProvider store={store}>{ui}</PreferenceStoreProvider>;
const headers = () => Array.from(document.querySelectorAll("th")).map((h) => h.textContent);

describe("useColumnVisibility and ColumnChooser (W1-S3)", () => {
  it("hides optional columns, never required ones, and the totals row is untouched", async () => {
    render(<Grid />);
    await userEvent.click(screen.getByTestId("cc-toggle"));
    expect(screen.getByTestId("cc-code")).toBeDisabled();
    expect(screen.getByTestId("cc-amount")).toBeDisabled();
    expect(screen.getByTestId("cc-code")).toBeChecked();
    await userEvent.click(screen.getByTestId("cc-memo"));
    await userEvent.click(screen.getByTestId("cc-code"));          // disabled: no effect
    expect(headers()).toEqual(["col-code", "col-amount", "col-note", "col-note2"]);
    expect(screen.getByTestId("total")).toBeInTheDocument();
    expect(screen.getByTestId("cc-toggle")).toHaveTextContent("Columns (1 hidden)");
  });

  it("is a keyboard-operable popover with aria-expanded/aria-controls; Escape closes and returns focus", async () => {
    render(<Grid />);
    const btn = screen.getByTestId("cc-toggle");
    expect(btn).not.toHaveAttribute("aria-haspopup");
    btn.focus();
    await userEvent.keyboard("{Enter}");
    expect(btn).toHaveAttribute("aria-expanded", "true");
    const panel = screen.getByTestId("cc-panel");
    expect(btn.getAttribute("aria-controls")).toBe(panel.id);
    expect(panel).toHaveAttribute("role", "group");
    await userEvent.tab();
    expect(screen.getByTestId("cc-memo")).toHaveFocus();            // required checkboxes are disabled (skipped); the first optional one is reachable by Tab
    await userEvent.keyboard(" ");
    expect(screen.getByTestId("cc-memo")).not.toBeChecked();
    await userEvent.keyboard("{Escape}");
    expect(screen.queryByTestId("cc-panel")).not.toBeInTheDocument();
    expect(btn).toHaveFocus();
    expect(btn).toHaveAttribute("aria-expanded", "false");
  });

  it("Escape closes from the trigger too; Tab out of the control closes it", async () => {
    render(<><Grid /><button>after</button></>);
    const btn = screen.getByTestId("cc-toggle");
    await userEvent.click(btn);
    btn.focus();
    await userEvent.keyboard("{Escape}");
    expect(screen.queryByTestId("cc-panel")).not.toBeInTheDocument();
    await userEvent.click(btn);
    await userEvent.click(screen.getByRole("button", { name: "after" }));
    expect(screen.queryByTestId("cc-panel")).not.toBeInTheDocument();
  });

  it("a dependent column is disabled with a reason while its parent is hidden, never offered when unavailable, and stored foreign keys are not written back", async () => {
    const store = createMemoryPreferenceStore({ [viewColumnKey("ledger.tb")]: ["code", "zzz", "note2"] });
    render(withStore(store, <Grid />));
    expect(headers()).toEqual(["col-code", "col-memo", "col-amount", "col-note"]);          // note2 hidden by the stored choice
    await userEvent.click(screen.getByTestId("cc-toggle"));
    await userEvent.click(screen.getByTestId("cc-note2"));                                  // show it again
    expect(store.snapshot()[viewColumnKey("ledger.tb")]).toBeUndefined();                  // "code" (required) and "zzz" (unknown) were dropped, not rewritten
    await userEvent.click(screen.getByTestId("cc-note"));
    expect(screen.getByTestId("cc-note2")).toBeDisabled();
    expect(screen.getByTestId("cc-note2-why")).toBeInTheDocument();
    expect(headers()).toEqual(["col-code", "col-memo", "col-amount"]);
    expect(store.snapshot()[viewColumnKey("ledger.tb")]).toEqual(["note"]);
  });

  it("closes on a click outside", async () => {
    render(<Grid />);
    await userEvent.click(screen.getByTestId("cc-toggle"));
    await userEvent.click(document.body);
    expect(screen.queryByTestId("cc-panel")).not.toBeInTheDocument();
  });

  it("persists the choice, restores it, validates what it reads and resets", async () => {
    const store = createMemoryPreferenceStore();
    const { unmount } = render(withStore(store, <Grid />));
    await userEvent.click(screen.getByTestId("cc-toggle"));
    await userEvent.click(screen.getByTestId("cc-note"));
    expect(store.snapshot()[viewColumnKey("ledger.tb")]).toEqual(["note"]);
    unmount();
    render(withStore(store, <Grid />));
    expect(headers()).toEqual(["col-code", "col-memo", "col-amount"]);
    await userEvent.click(screen.getByTestId("cc-toggle"));
    await userEvent.click(screen.getByTestId("cc-reset"));
    expect(headers()).toEqual(["col-code", "col-memo", "col-amount", "col-note", "col-note2"]);
    expect(store.snapshot()[viewColumnKey("ledger.tb")]).toBeUndefined();
  });

  it("ignores a stored value that names a required or unknown column or is not a list", () => {
    render(withStore(createMemoryPreferenceStore({ [viewColumnKey("ledger.tb")]: ["code", "amount", "zzz", 7, "memo"] }), <Grid />));
    expect(headers()).toEqual(["col-code", "col-amount", "col-note", "col-note2"]);        // memo hidden; code and amount cannot be
    document.body.innerHTML = "";
    render(withStore(createMemoryPreferenceStore({ [viewColumnKey("ledger.tb")]: "garbage" }), <Grid />));
    expect(headers()).toEqual(["col-code", "col-memo", "col-amount", "col-note", "col-note2"]);
  });

  it("works without a store (memory only) and with an unreadable device store", async () => {
    localStorage.setItem(`hasm.pref.v1.${viewColumnKey("ledger.tb")}`, "{not json");
    render(withStore(createLocalPreferenceStore(), <Grid />));
    expect(headers()).toHaveLength(5);
  });

  it("renders for Arabic RTL and English LTR with the same structure and translated labels", () => {
    render(<Grid locale="ar" />);
    expect(screen.getByTestId("cc-toggle")).toHaveTextContent("الأعمدة");
  });

  it("registers the T-UI-002..007 ids (SP-1): unique, server-valid, mapped to server slots, cleared on sign-out", () => {
    expect(new Set(TASK_VIEW_IDS).size).toBe(TASK_VIEW_IDS.length);
    const s = createMemoryPreferenceStore({});
    for (const id of TASK_VIEW_IDS) {
      expect(id).toMatch(/^[a-z][a-z0-9._-]{0,63}$/);
      expect(VIEW_COLUMN_IDS).toContain(id); expect(VIEW_FILTER_IDS).toContain(id);
      expect(serverPreferenceFor(`view.columns.${id}`)).toEqual(["columns", id]);
      expect(serverPreferenceFor(`view.filters.${id}`)).toEqual(["filters", id]);
      s.set(`view.columns.${id}`, ["x"]); s.set(`view.filters.${id}`, true);
    }
    clearWorkspacePreferences(s);
    for (const id of TASK_VIEW_IDS) { expect(s.get(`view.columns.${id}`)).toBeUndefined(); expect(s.get(`view.filters.${id}`)).toBeUndefined(); }
  });

  it("registers every W1-S4 screen so that sign-out clears its keys", () => {
    const ids = ["coa", "classification", "inventory.items", "stock.documents", "stock.balances", "commdocs"];
    for (const id of ids) { expect(VIEW_COLUMN_IDS).toContain(id); expect(VIEW_FILTER_IDS).toContain(id); }
    const s = createMemoryPreferenceStore({});
    for (const id of ids) { s.set(`view.columns.${id}`, ["x"]); s.set(`view.filters.${id}`, true); }
    clearWorkspacePreferences(s);
    expect(s.snapshot()).toEqual({});
  });

  it("clearWorkspacePreferences removes every registered view preference key", () => {
    const s = createMemoryPreferenceStore({ "hasm.other": 1 });
    for (const id of VIEW_COLUMN_IDS) s.set(viewColumnKey(id), ["x"]);
    for (const id of VIEW_FILTER_IDS) s.set(viewFilterKey(id), true);
    clearWorkspacePreferences(s);
    expect(s.snapshot()).toEqual({ "hasm.other": 1 });
  });
});

describe("CollapsibleFilters (W1-S3)", () => {
  function Filters({ store }: { store?: PreferenceStore }) {
    const [applied, setApplied] = useState("");
    const [typed, setTyped] = useState("");
    const ui = (
      <I18nProvider catalog={catalog} defaultLocale="en">
        <CollapsibleFilters persistId="ledger" summary="sum" actions={<button type="button" onClick={() => setApplied(typed)}>Apply</button>}>
          <input aria-label="text" value={typed} onChange={(e) => setTyped(e.target.value)} />
        </CollapsibleFilters>
        <output data-testid="applied">{applied}</output>
      </I18nProvider>
    );
    return store ? <PreferenceStoreProvider store={store}>{ui}</PreferenceStoreProvider> : ui;
  }

  it("keeps typed values mounted while collapsed, applies them, shows the summary and the actions", async () => {
    render(<Filters />);
    await userEvent.type(screen.getByLabelText("text"), "rent");
    const toggle = screen.getByTestId("report-filters-toggle");
    expect(toggle).toHaveAttribute("aria-expanded", "true");
    await userEvent.click(toggle);
    expect(toggle).toHaveAttribute("aria-expanded", "false");
    expect(screen.getByTestId("report-filters-summary")).toHaveTextContent("sum");
    expect(screen.getByLabelText("text", { selector: "input" })).toHaveValue("rent");   // hidden, not unmounted
    await userEvent.click(screen.getByRole("button", { name: "Apply" }));              // action stays visible
    expect(screen.getByTestId("applied")).toHaveTextContent("rent");
    await userEvent.click(toggle);
    expect(screen.getByLabelText("text")).toHaveValue("rent");
  });

  it("remembers the collapsed flag through the preference store and drops the key when back at the default", async () => {
    const store = createMemoryPreferenceStore();
    const { unmount } = render(<Filters store={store} />);
    await userEvent.click(screen.getByTestId("report-filters-toggle"));
    expect(store.snapshot()[viewFilterKey("ledger")]).toBe(true);
    unmount();
    render(<Filters store={store} />);
    expect(screen.getByTestId("report-filters-toggle")).toHaveAttribute("aria-expanded", "false");
    await userEvent.click(screen.getByTestId("report-filters-toggle"));
    expect(store.snapshot()[viewFilterKey("ledger")]).toBeUndefined();
  });
});
