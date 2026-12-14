import { render, renderHook, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useState } from "react";
import { afterEach, describe, expect, it, vi } from "vitest";
import {
  DEFAULT_PAGE_SIZE, I18nProvider, MAX_SERVER_PAGE_SIZE, PAGE_SIZES, Pagination, PreferenceStoreProvider, createMemoryPreferenceStore, normalizePageSize, pageCount, pageWindow, useLatestRequest, usePagination,
  PREFERENCE_KEYS, type PreferenceStore,
} from "./index";

const catalog = {
  ar: {
    "pg.label": "ترقيم الصفحات", "pg.pages": "الصفحات", "pg.range": "{from}–{to} من {total}", "pg.none": "لا توجد سجلات", "pg.page_of": "صفحة {page} من {pages}", "pg.page_n": "صفحة {n}",
    "pg.first": "الصفحة الأولى", "pg.previous": "الصفحة السابقة", "pg.next": "الصفحة التالية", "pg.last": "الصفحة الأخيرة", "pg.rows": "عدد الصفوف",
  },
  en: {
    "pg.label": "Pagination", "pg.pages": "Pages", "pg.range": "{from}–{to} of {total}", "pg.none": "No records", "pg.page_of": "Page {page} of {pages}", "pg.page_n": "Page {n}",
    "pg.first": "First page", "pg.previous": "Previous page", "pg.next": "Next page", "pg.last": "Last page", "pg.rows": "Rows per page",
  },
};

afterEach(() => { document.documentElement.dir = ""; });

/** A list screen: a search filter (resets paging), a selection and an unsaved note that paging must never touch. */
function Screen({ total, onRequest, loading = false, maxOffset }: { total: number; onRequest?: (offset: number, limit: number) => void; loading?: boolean; maxOffset?: number }) {
  const [search, setSearch] = useState("");
  const [note, setNote] = useState("");
  const [sel, setSel] = useState(false);
  const pager = usePagination([search]);
  onRequest?.(pager.offset, pager.limit);
  return (
    <>
      <input aria-label="search" value={search} onChange={(e) => setSearch(e.target.value)} />
      <input aria-label="note" value={note} onChange={(e) => setNote(e.target.value)} />
      <input type="checkbox" aria-label="sel" checked={sel} onChange={(e) => setSel(e.target.checked)} />
      <Pagination pager={pager} total={total} loading={loading} maxOffset={maxOffset} />
    </>
  );
}
const mount = (ui: React.ReactElement, locale: "en" | "ar" = "en", store?: PreferenceStore) => {
  const tree = <I18nProvider catalog={catalog} defaultLocale={locale}>{ui}</I18nProvider>;
  return render(store ? <PreferenceStoreProvider store={store}>{tree}</PreferenceStoreProvider> : tree);
};
const btn = (name: string) => screen.getByRole("button", { name });
const range = () => screen.getByRole("status").textContent;

describe("useLatestRequest (latest request wins)", () => {
  it("only the newest request is live; an older one is superseded as soon as a newer one begins", () => {
    const { result } = renderHook(() => useLatestRequest());
    const first = result.current();
    expect(first()).toBe(true);
    const second = result.current();
    expect(first()).toBe(false);
    expect(second()).toBe(true);
  });
  it("no request is live after the screen unmounted", () => {
    const { result, unmount } = renderHook(() => useLatestRequest());
    const live = result.current();
    expect(live()).toBe(true);
    unmount();
    expect(live()).toBe(false);
  });
});

describe("pure helpers", () => {
  it("allow-lists sizes (25/50/100/200, default 50) and never exceeds the server maximum", () => {
    expect([...PAGE_SIZES]).toEqual([25, 50, 100, 200]);
    expect(DEFAULT_PAGE_SIZE).toBe(50);
    expect(Math.max(...PAGE_SIZES)).toBeLessThanOrEqual(MAX_SERVER_PAGE_SIZE);
    for (const bad of [10, 500, "50", null, undefined, NaN, 0, -25]) expect(normalizePageSize(bad)).toBe(50);
    for (const ok of PAGE_SIZES) expect(normalizePageSize(ok)).toBe(ok);
  });
  it("counts pages and builds the page window with gaps", () => {
    expect(pageCount(0, 50)).toBe(0);
    expect(pageCount(1, 50)).toBe(1);
    expect(pageCount(100, 50)).toBe(2);
    expect(pageCount(101, 50)).toBe(3);
    expect(pageWindow(1, 7)).toEqual([1, 2, null, 7]);
    expect(pageWindow(4, 7)).toEqual([1, null, 3, 4, 5, null, 7]);
    expect(pageWindow(7, 7)).toEqual([1, null, 6, 7]);
    expect(pageWindow(2, 3)).toEqual([1, 2, 3]);
    expect(pageWindow(1, 1)).toEqual([1]);
  });
});

describe("Pagination (English, LTR)", () => {
  it("shows the range, 'Page x of y', the current page and the size selector (default 50)", () => {
    mount(<Screen total={67} />);
    expect(range()).toBe("1–50 of 67");
    expect(screen.getByTestId("paging-progress")).toHaveTextContent("Page 1 of 2");
    expect(screen.getByRole("button", { name: "Page 1" })).toHaveAttribute("aria-current", "page");
    expect(screen.getByRole("combobox", { name: "Rows per page" })).toHaveValue("50");
    expect(within(screen.getByRole("combobox")).getAllByRole("option").map((o) => o.textContent)).toEqual(["25", "50", "100", "200"]);
  });
  it("disables first/previous on the first page and next/last on the last page", async () => {
    mount(<Screen total={120} />);
    expect(btn("First page")).toBeDisabled();
    expect(btn("Previous page")).toBeDisabled();
    expect(btn("Next page")).toBeEnabled();
    await userEvent.click(btn("Last page"));
    expect(range()).toBe("101–120 of 120");
    expect(btn("Next page")).toBeDisabled();
    expect(btn("Last page")).toBeDisabled();
    expect(btn("First page")).toBeEnabled();
    await userEvent.click(btn("Previous page"));
    expect(range()).toBe("51–100 of 120");
    await userEvent.click(btn("First page"));
    expect(range()).toBe("1–50 of 120");
  });
  it("caps available pages at the last supported offset and keeps the server total", async () => {
    const seen = vi.fn();
    mount(<Screen total={145432} maxOffset={100025} onRequest={seen} />);
    await userEvent.click(btn("Last page"));
    expect(seen).toHaveBeenLastCalledWith(100000, 50);
    expect(range()).toBe("100001–100050 of 145432");
    expect(screen.getByTestId("paging-progress")).toHaveTextContent("Page 2001 of 2001");
    expect(btn("Next page")).toBeDisabled();
    expect(btn("Last page")).toBeDisabled();
  });
  it("requests the right offset and limit for every page move", async () => {
    const seen = vi.fn();
    mount(<Screen total={120} onRequest={seen} />);
    await userEvent.click(btn("Next page"));
    expect(seen).toHaveBeenLastCalledWith(50, 50);
    await userEvent.click(btn("Page 3"));
    expect(seen).toHaveBeenLastCalledWith(100, 50);
  });
  it("changing the page size returns to the first page, requests the new limit and keeps the size", async () => {
    const seen = vi.fn();
    mount(<Screen total={300} onRequest={seen} />);
    await userEvent.click(btn("Next page"));
    await userEvent.selectOptions(screen.getByRole("combobox"), "100");
    expect(seen).toHaveBeenLastCalledWith(0, 100);
    expect(range()).toBe("1–100 of 300");
    expect(screen.getByTestId("paging-progress")).toHaveTextContent("Page 1 of 3");
  });
  it("is keyboard operable: Tab reaches the buttons, Enter and Space activate them, and focus lands on the current page", async () => {
    mount(<Screen total={300} />);
    btn("Next page").focus();
    await userEvent.keyboard("{Enter}");
    expect(range()).toBe("51–100 of 300");
    expect(btn("Page 2")).toHaveFocus();
    btn("Last page").focus();
    await userEvent.keyboard(" ");
    expect(range()).toBe("251–300 of 300");
    expect(btn("Page 6")).toHaveFocus();      // the activated Last button became disabled: focus did not drop to <body>
    await userEvent.tab({ shift: true });
    expect(btn("Page 5")).toHaveFocus();
  });
  it("a filter change resets to the first page; typed input and selection elsewhere survive paging", async () => {
    const seen = vi.fn();
    mount(<Screen total={300} onRequest={seen} />);
    await userEvent.type(screen.getByLabelText("note"), "unsaved text");
    await userEvent.click(screen.getByLabelText("sel"));
    await userEvent.click(btn("Next page"));
    await userEvent.click(btn("Next page"));
    expect(seen).toHaveBeenLastCalledWith(100, 50);
    expect(screen.getByLabelText("note")).toHaveValue("unsaved text");
    expect(screen.getByLabelText("sel")).toBeChecked();
    seen.mockClear();
    await userEvent.type(screen.getByLabelText("search"), "x");
    expect(seen).toHaveBeenLastCalledWith(0, 50);
    expect(seen.mock.calls.every(([o]) => o === 0)).toBe(true);     // no request was made for the stale offset
    expect(screen.getByLabelText("note")).toHaveValue("unsaved text");
    expect(screen.getByLabelText("sel")).toBeChecked();
    expect(screen.getByLabelText("search")).toHaveValue("x");
  });
  it("empty state: a clear message, no page buttons and every control disabled", () => {
    mount(<Screen total={0} />);
    expect(range()).toBe("No records");
    expect(screen.getByTestId("paging-progress")).toHaveTextContent("Page 0 of 0");
    for (const n of ["First page", "Previous page", "Next page", "Last page"]) expect(btn(n)).toBeDisabled();
    expect(screen.queryByRole("button", { name: /^Page \d/ })).toBeNull();
  });
  it("when the total shrinks while on the last page the control moves to the last page that exists", async () => {
    const seen = vi.fn();
    const { rerender } = mount(<Screen total={120} onRequest={seen} />);
    await userEvent.click(btn("Last page"));
    expect(seen).toHaveBeenLastCalledWith(100, 50);
    rerender(<I18nProvider catalog={catalog} defaultLocale="en"><Screen total={60} onRequest={seen} /></I18nProvider>);
    expect(seen).toHaveBeenLastCalledWith(50, 50);
    expect(range()).toBe("51–60 of 60");
    rerender(<I18nProvider catalog={catalog} defaultLocale="en"><Screen total={0} onRequest={seen} /></I18nProvider>);
    expect(seen).toHaveBeenLastCalledWith(0, 50);
    expect(range()).toBe("No records");
  });
  it("does not move the page while a load is in flight", async () => {
    const seen = vi.fn();
    const { rerender } = mount(<Screen total={120} onRequest={seen} />);
    await userEvent.click(btn("Last page"));
    rerender(<I18nProvider catalog={catalog} defaultLocale="en"><Screen total={60} loading onRequest={seen} /></I18nProvider>);
    expect(seen).toHaveBeenLastCalledWith(100, 50);
    expect(screen.getByRole("navigation", { name: "Pagination" })).toHaveAttribute("aria-busy", "true");
  });
  it("renders four direction-neutral arrow icons (mirroring in RTL is a stylesheet rule, checked in the visual QA screenshots)", () => {
    mount(<Screen total={120} />);
    expect(document.querySelectorAll("nav.pagebar svg.pg-arrow")).toHaveLength(4);
    expect(document.documentElement.dir).toBe("ltr");
  });
});

describe("Pagination (Arabic, RTL)", () => {
  it("uses the localized labels and the Arabic page progress, and the document direction is rtl", async () => {
    mount(<Screen total={120} />, "ar");
    expect(document.documentElement.dir).toBe("rtl");
    expect(range()).toBe("1–50 من 120");
    expect(screen.getByTestId("paging-progress")).toHaveTextContent("صفحة 1 من 3");
    expect(btn("الصفحة السابقة")).toBeDisabled();
    expect(btn("الصفحة الأولى")).toBeDisabled();
    expect(screen.getByRole("combobox", { name: "عدد الصفوف" })).toHaveValue("50");
    await userEvent.click(btn("الصفحة التالية"));
    expect(range()).toBe("51–100 من 120");
    expect(btn("صفحة 2")).toHaveAttribute("aria-current", "page");
    await userEvent.click(btn("الصفحة الأخيرة"));
    expect(btn("الصفحة التالية")).toBeDisabled();
    expect(screen.getByTestId("paging-progress")).toHaveTextContent("صفحة 3 من 3");
  });
  it("shows the Arabic empty state", () => {
    mount(<Screen total={0} />, "ar");
    expect(range()).toBe("لا توجد سجلات");
  });
});

describe("page-size preference", () => {
  it("is read from the store (validated), written on change, and the default is removed rather than stored", async () => {
    const store = createMemoryPreferenceStore({ [PREFERENCE_KEYS.pageSize]: 100 });
    mount(<Screen total={500} />, "en", store);
    expect(screen.getByRole("combobox")).toHaveValue("100");
    expect(range()).toBe("1–100 of 500");
    await userEvent.selectOptions(screen.getByRole("combobox"), "25");
    expect(store.snapshot()[PREFERENCE_KEYS.pageSize]).toBe(25);
    await userEvent.selectOptions(screen.getByRole("combobox"), "50");
    expect(PREFERENCE_KEYS.pageSize in store.snapshot()).toBe(false);
  });
  it("ignores an invalid stored value (not on the allow-list) and uses the default", () => {
    for (const bad of [10, 500, "100", { n: 1 }, -1]) {
      const { unmount } = mount(<Screen total={500} />, "en", createMemoryPreferenceStore({ [PREFERENCE_KEYS.pageSize]: bad }));
      expect(screen.getByRole("combobox")).toHaveValue("50");
      unmount();
    }
  });
  it("re-reads the value when the store reports a change from outside (server answer after sign-in)", async () => {
    const m = createMemoryPreferenceStore();
    let notify = () => {};
    const store: PreferenceStore = { ...m, subscribe: (l) => { notify = l; return () => { notify = () => {}; }; } };
    mount(<Screen total={500} />, "en", store);
    expect(screen.getByRole("combobox")).toHaveValue("50");
    m.set(PREFERENCE_KEYS.pageSize, 200);
    const { act } = await import("@testing-library/react");
    act(() => notify());
    expect(screen.getByRole("combobox")).toHaveValue("200");
  });
});
