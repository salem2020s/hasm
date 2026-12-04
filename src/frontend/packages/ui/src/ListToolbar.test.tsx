import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useCallback, useEffect, useState } from "react";
import { afterEach, describe, expect, it, vi } from "vitest";
import {
  ColumnChooser, I18nProvider, LIST_SEARCH_DEBOUNCE_MS, LIST_SEARCH_MAX_LENGTH, ListToolbar, Pagination, PreferenceStoreProvider, createMemoryPreferenceStore, useColumnVisibility, useLatestRequest, usePagination,
  type ColumnDef, type PreferenceStore,
} from "./index";

const catalog = {
  ar: {
    "pg.label": "ترقيم الصفحات", "pg.pages": "الصفحات", "pg.range": "{from}–{to} من {total}", "pg.none": "لا توجد سجلات", "pg.page_of": "صفحة {page} من {pages}", "pg.page_n": "صفحة {n}",
    "pg.first": "الصفحة الأولى", "pg.previous": "الصفحة السابقة", "pg.next": "الصفحة التالية", "pg.last": "الصفحة الأخيرة", "pg.rows": "عدد الصفوف",
    "lt.clear": "مسح البحث والمرشحات", "lt.clear_filters": "مسح المرشحات", "lt.clear_search": "مسح البحث", "rd.filters": "المرشحات", "rd.filters_hide": "إخفاء المرشحات", "rd.filters_show": "إظهار المرشحات",
  },
  en: {
    "pg.label": "Pagination", "pg.pages": "Pages", "pg.range": "{from}–{to} of {total}", "pg.none": "No records", "pg.page_of": "Page {page} of {pages}", "pg.page_n": "Page {n}",
    "pg.first": "First page", "pg.previous": "Previous page", "pg.next": "Next page", "pg.last": "Last page", "pg.rows": "Rows per page",
    "lt.clear": "Clear search and filters", "lt.clear_filters": "Clear filters", "lt.clear_search": "Clear search", "rd.filters": "Filters", "rd.filters_hide": "Hide filters", "rd.filters_show": "Show filters",
  },
};
const COLUMNS: ColumnDef[] = [{ key: "name", required: true }, { key: "optcol" }];

afterEach(() => { document.documentElement.dir = ""; vi.useRealTimers(); });

interface Req { search: string; status: string; offset: number; limit: number; resolve(total: number): void }
/** A list screen on the shared toolbar: its query (search, status), the stale-response guard and an unrelated unsaved note. Every request is recorded and answered by the test. */
function Screen({ requests, withCreate = false }: { requests: Req[]; withCreate?: boolean }) {
  const [search, setSearch] = useState("");
  const [status, setStatus] = useState("");
  const [note, setNote] = useState("");
  const [total, setTotal] = useState(0);
  const pager = usePagination([search, status]);
  const begin = useLatestRequest();
  const cols = useColumnVisibility("commdocs", COLUMNS);
  const load = useCallback(() => {
    const live = begin();
    requests.push({ search, status, offset: pager.offset, limit: pager.limit, resolve: (n) => { if (live()) setTotal(n); } });
  }, [begin, requests, search, status, pager.offset, pager.limit]);
  useEffect(() => { load(); }, [load]);
  return (
    <>
      <ListToolbar pager={pager} testId="tb" search={{ testId: "q", label: "Search", hint: "Name or code", value: search, onChange: setSearch }}
        dirty={!!(search || status)} onClear={() => { setSearch(""); setStatus(""); }}
        tools={<ColumnChooser visibility={cols} labelOf={(k) => k} testId="cols" />}
        create={withCreate ? <button type="button">New</button> : undefined}
        filters={{ summary: status || "all", children: <select aria-label="Status" value={status} onChange={(e) => setStatus(e.target.value)}><option value="">all</option><option value="draft">draft</option></select> }} />
      <input aria-label="note" value={note} onChange={(e) => setNote(e.target.value)} />
      <Pagination pager={pager} total={total} />
    </>
  );
}
const mount = (ui: React.ReactElement, locale: "en" | "ar" = "en", store?: PreferenceStore) => render(
  <I18nProvider catalog={catalog} defaultLocale={locale}>{store ? <PreferenceStoreProvider store={store}>{ui}</PreferenceStoreProvider> : ui}</I18nProvider>,
);
const last = (r: Req[]) => r[r.length - 1]!;

describe("ListToolbar", () => {
  it("debounces the search: one request per pause, the draft shows at once, and the text is bounded", async () => {
    vi.useFakeTimers();
    const requests: Req[] = [];
    mount(<Screen requests={requests} />);
    const before = requests.length;
    const input = screen.getByRole("searchbox", { name: "Search" }) as HTMLInputElement;
    expect(input.maxLength).toBe(LIST_SEARCH_MAX_LENGTH);
    fireEvent.change(input, { target: { value: "a" } });
    fireEvent.change(input, { target: { value: "ab" } });
    expect(input.value).toBe("ab");
    act(() => { vi.advanceTimersByTime(LIST_SEARCH_DEBOUNCE_MS - 1); });
    expect(requests.length).toBe(before);
    act(() => { vi.advanceTimersByTime(1); });
    expect(requests.length).toBe(before + 1);
    expect(last(requests).search).toBe("ab");
    // text longer than the bound is cut before it reaches the query, even if a value is set programmatically
    fireEvent.change(input, { target: { value: "x".repeat(LIST_SEARCH_MAX_LENGTH + 40) } });
    fireEvent.keyDown(input, { key: "Enter" });
    expect(last(requests).search).toBe("x".repeat(LIST_SEARCH_MAX_LENGTH));
  });

  it("Enter and blur apply the search at once without waiting for the debounce", () => {
    vi.useFakeTimers();
    const requests: Req[] = [];
    mount(<Screen requests={requests} />);
    const input = screen.getByRole("searchbox");
    fireEvent.change(input, { target: { value: "abc" } });
    fireEvent.keyDown(input, { key: "Enter" });
    expect(last(requests).search).toBe("abc");
    fireEvent.change(input, { target: { value: "abcd" } });
    fireEvent.blur(input);
    expect(last(requests).search).toBe("abcd");
    const n = requests.length;
    act(() => { vi.advanceTimersByTime(LIST_SEARCH_DEBOUNCE_MS * 2); });
    expect(requests.length).toBe(n); // the pending timer was cancelled: no duplicate request
  });

  it("ignores a stale response of a superseded query", async () => {
    vi.useFakeTimers();
    const requests: Req[] = [];
    mount(<Screen requests={requests} />);
    act(() => { last(requests).resolve(10); });
    const input = screen.getByRole("searchbox");
    fireEvent.change(input, { target: { value: "one" } });
    fireEvent.keyDown(input, { key: "Enter" });
    const first = last(requests);
    fireEvent.change(input, { target: { value: "two" } });
    fireEvent.keyDown(input, { key: "Enter" });
    const second = last(requests);
    act(() => { second.resolve(3); });
    act(() => { first.resolve(999); }); // arrives late
    expect(screen.getByTestId("paging-range")).toHaveTextContent("1–3 of 3");
  });

  it("Clear resets only the list's own search and filters, returns to page 1 and keeps the column choice and the unsaved note", async () => {
    const user = userEvent.setup();
    const store = createMemoryPreferenceStore();
    const requests: Req[] = [];
    mount(<Screen requests={requests} />, "en", store);
    act(() => { last(requests).resolve(500); });
    expect(screen.queryByTestId("tb-clear")).toBeNull(); // nothing to reset: no Clear
    await user.click(within(screen.getByTestId("cols")).getByRole("button"));
    await user.click(screen.getByRole("checkbox", { name: "optcol" }));
    await user.type(screen.getByLabelText("note"), "draft text");
    await user.type(screen.getByRole("searchbox"), "zz");
    await user.selectOptions(screen.getByRole("combobox", { name: "Status" }), "draft");
    await waitFor(() => expect(last(requests).search).toBe("zz"));
    act(() => { last(requests).resolve(500); });
    await user.click(screen.getByTestId("paging-next"));
    act(() => { last(requests).resolve(500); });
    await user.click(screen.getByTestId("paging-next"));
    expect(last(requests).offset).toBe(100);
    await user.click(screen.getByTestId("tb-clear"));
    await waitFor(() => expect(last(requests)).toMatchObject({ search: "", status: "", offset: 0 }));
    expect((screen.getByRole("searchbox") as HTMLInputElement).value).toBe("");
    await waitFor(() => expect(screen.getByRole("searchbox")).toHaveFocus());
    expect(screen.getByLabelText("note")).toHaveValue("draft text");
    await user.click(within(screen.getByTestId("cols")).getByRole("button")); // reopen the chooser: the hidden column stays hidden
    expect(screen.getByRole("checkbox", { name: "optcol" })).not.toBeChecked();
    await user.keyboard("{Escape}");
    expect(screen.queryByTestId("tb-clear")).toBeNull();
  });

  it("keeps Clear visible while the filters are folded", async () => {
    const user = userEvent.setup();
    const requests: Req[] = [];
    mount(<Screen requests={requests} />);
    await user.selectOptions(screen.getByRole("combobox", { name: "Status" }), "draft");
    await user.click(screen.getByTestId("report-filters-toggle"));
    expect(screen.getByTestId("report-filters-summary")).toHaveTextContent("draft");
    expect(screen.getByTestId("tb-clear")).toBeVisible();
  });

  it("announces the range exactly once (Pagination only) and offers no count, sort or export of its own", () => {
    const requests: Req[] = [];
    mount(<Screen requests={requests} />);
    act(() => { last(requests).resolve(120); });
    expect(screen.getAllByRole("status")).toHaveLength(1);
    expect(screen.getByRole("status")).toHaveTextContent("1–50 of 120");
    const bar = screen.getByTestId("tb");
    expect(bar.querySelector("[aria-live]")).toBeNull();
    expect(within(bar).queryByRole("button", { name: /export|sort/i })).toBeNull();
  });

  it("renders the single Create slot only when given, at the action end", () => {
    const requests: Req[] = [];
    const { unmount } = mount(<Screen requests={requests} />);
    expect(screen.queryByTestId("tb-create")).toBeNull();
    unmount();
    mount(<Screen requests={requests} withCreate />);
    expect(within(screen.getByTestId("tb-create")).getAllByRole("button")).toHaveLength(1);
  });

  it.each([["en", "ltr", "Clear search and filters"], ["ar", "rtl", "مسح البحث والمرشحات"]] as const)("is keyboard operable and localized in %s (%s)", async (locale, dir, clearName) => {
    const user = userEvent.setup();
    const requests: Req[] = [];
    mount(<Screen requests={requests} />, locale);
    expect(document.documentElement.dir).toBe(dir);
    const input = screen.getByRole("searchbox");
    await user.click(input);
    await user.keyboard("q{Enter}");
    expect(last(requests).search).toBe("q");
    // Tab order: search, then Clear (while something is applied), then the tools, then the filters toggle
    await user.tab();
    const clear = screen.getByRole("button", { name: clearName });
    expect(clear).toHaveFocus();
    await user.keyboard("{Enter}");
    await waitFor(() => expect(last(requests).search).toBe(""));
    expect(screen.queryByRole("button", { name: clearName })).toBeNull();
  });

  it("clamps to the last page after rows are deleted elsewhere (shared Pagination contract is kept)", async () => {
    const requests: Req[] = [];
    mount(<Screen requests={requests} />);
    act(() => { last(requests).resolve(120); });
    await userEvent.setup().click(screen.getByTestId("paging-page-3"));
    expect(last(requests).offset).toBe(100);
    act(() => { last(requests).resolve(60); }); // only 60 rows remain: page 3 no longer exists
    await waitFor(() => expect(last(requests).offset).toBe(50));
    act(() => { last(requests).resolve(60); });
    expect(screen.getByTestId("paging-range")).toHaveTextContent("51–60 of 60");
  });

  it("Clear itself returns to page 1 even when the screen's own page-reset keys did not change (a typed-but-unapplied filter)", async () => {
    const user = userEvent.setup();
    function Draft() {
      const pager = usePagination([]); // no reset keys: only the toolbar can return to page 1
      return <><ListToolbar pager={pager} dirty onClear={() => undefined} testId="d" /><Pagination pager={pager} total={500} /><output data-testid="off">{pager.offset}</output></>;
    }
    mount(<Draft />);
    await user.click(screen.getByTestId("paging-next"));
    expect(screen.getByTestId("off")).toHaveTextContent("50");
    await user.click(screen.getByTestId("d-clear"));
    expect(screen.getByTestId("off")).toHaveTextContent(/^0$/);
  });

  it("filter-only list: Clear sits in the filters' title bar, adds no row, and is labelled for filters", async () => {
    const user = userEvent.setup();
    function FilterOnly() {
      const [status, setStatus] = useState("");
      const pager = usePagination([status]);
      return <ListToolbar pager={pager} testId="f" dirty={!!status} onClear={() => setStatus("")}
        filters={{ summary: status || "all", children: <select aria-label="Status" value={status} onChange={(e) => setStatus(e.target.value)}><option value="">all</option><option value="draft">draft</option></select> }} />;
    }
    mount(<FilterOnly />);
    const before = screen.getByTestId("f").children.length;
    expect(screen.getByTestId("f").querySelector(".lt-row")).toBeNull();
    await user.selectOptions(screen.getByRole("combobox", { name: "Status" }), "draft");
    const clear = screen.getByRole("button", { name: "Clear filters" });
    expect(clear.closest(".report-filters-bar")).not.toBeNull();
    expect(screen.getByTestId("f").children.length).toBe(before); // no layout shift: no row added
    expect(screen.getByTestId("f").querySelector(".lt-row")).toBeNull();
    await user.click(clear);
    expect(screen.queryByRole("button", { name: "Clear filters" })).toBeNull();
  });

  it("search-only list: Clear is labelled for the search and sits on the input's own line", async () => {
    function SearchOnly() {
      const [q, setQ] = useState("");
      const pager = usePagination([q]);
      return <ListToolbar pager={pager} testId="s" search={{ testId: "q2", label: "Find", value: q, onChange: setQ }} dirty={!!q} onClear={() => setQ("")} />;
    }
    mount(<SearchOnly />);
    fireEvent.change(screen.getByRole("searchbox"), { target: { value: "a" } });
    fireEvent.keyDown(screen.getByRole("searchbox"), { key: "Enter" });
    const clear = await screen.findByRole("button", { name: "Clear search" });
    expect(clear.closest(".lt-input-line")).toBe(screen.getByRole("searchbox").closest(".lt-input-line"));
  });

  it("follows an applied search that changed from outside (restored query)", async () => {
    function Outside() {
      const [q, setQ] = useState("");
      const pager = usePagination([q]);
      return <><ListToolbar pager={pager} testId="o" search={{ testId: "q3", label: "Find", value: q, onChange: setQ }} /><button type="button" onClick={() => setQ("restored")}>restore</button></>;
    }
    mount(<Outside />);
    await userEvent.setup().click(screen.getByRole("button", { name: "restore" }));
    expect((screen.getByRole("searchbox") as HTMLInputElement).value).toBe("restored");
  });
});
