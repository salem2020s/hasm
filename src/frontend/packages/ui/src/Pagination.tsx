import { useCallback, useEffect, useId, useRef, useState } from "react";
import { useI18n } from "./i18n";
import { PREFERENCE_KEYS, type PreferenceStore } from "./PreferenceStore";
import { usePreferenceStore, usePreferenceVersion } from "./ViewPreferences";

/**
 * Universal pagination (UI slice 4c, D-365). ONE implementation for the Web and the Windows Desktop client, replacing the per-screen Previous/Next code.
 * Paging is server-side only: the screen requests `offset` and `limit` from the API and passes the server `total` here; nothing is paged locally. The page size is a per-user
 * PRESENTATION preference (allow-list below, default 50); it never changes a total, an export, a print or an authorization, and the server keeps its own maximum.
 */
export const PAGE_SIZES = [25, 50, 100, 200] as const;
export const DEFAULT_PAGE_SIZE = 50;
/** The server clamp of one request (`ListPaging`): a client never asks for more, whatever a stored preference says. */
export const MAX_SERVER_PAGE_SIZE = 500;

/** A stored value is untrusted input: only an allow-listed size is used, anything else is the default. */
export function normalizePageSize(v: unknown): number {
  return typeof v === "number" && (PAGE_SIZES as readonly number[]).includes(v) ? v : DEFAULT_PAGE_SIZE;
}

export const pageCount = (total: number, size: number) => (total > 0 ? Math.ceil(total / size) : 0);

/** The numbered buttons: first, the neighbours of the current page and last; a `null` is a gap ("..."). Pure, for tests. */
export function pageWindow(page: number, pages: number): (number | null)[] {
  const wanted = [...new Set([1, page - 1, page, page + 1, pages])].filter((p) => p >= 1 && p <= pages).sort((a, b) => a - b);
  const out: (number | null)[] = [];
  wanted.forEach((p, i) => { if (i > 0 && p - wanted[i - 1]! > 1) out.push(null); out.push(p); });
  return out;
}

/** The signed-in user's page size (a local cache of the server preference `pageSize`); changes are persisted through the preference store when one is provided. */
export function usePageSize(): [number, (size: number) => void] {
  const store: PreferenceStore | undefined = usePreferenceStore();
  const [size, setSizeState] = useState<number>(() => normalizePageSize(store?.get(PREFERENCE_KEYS.pageSize)));
  const version = usePreferenceVersion();
  useEffect(() => { if (version > 0) setSizeState(normalizePageSize(store?.get(PREFERENCE_KEYS.pageSize))); }, [version, store]);
  const setSize = useCallback((next: number) => {
    const n = normalizePageSize(next);
    setSizeState(n);
    try { if (n === DEFAULT_PAGE_SIZE) store?.remove(PREFERENCE_KEYS.pageSize); else store?.set(PREFERENCE_KEYS.pageSize, n); } catch { /* best effort */ }
  }, [store]);
  return [size, setSize];
}

/**
 * Latest-wins guard for a list's data loading (slice 8-pag review M1). `const live = begin()` at the start of a request; after every await, `if (!live()) return;` BEFORE touching rows, total,
 * error or notice state: a response of a superseded request (older page, older filter, older reload) and any response arriving after the screen unmounted are ignored. The api-client takes
 * no AbortSignal, so this is a sequence guard only. One implementation for every paged list.
 */
export function useLatestRequest(): () => () => boolean {
  const seq = useRef(0);
  useEffect(() => () => { seq.current += 1; }, []);
  return useCallback(() => { const id = ++seq.current; return () => seq.current === id; }, []);
}

export interface Pager {
  /** Zero-based index of the first row requested. */
  offset: number;
  /** Rows requested per page (an allow-listed size, never above the server maximum). */
  limit: number;
  /** One-based current page. */
  page: number;
  fixedSize?: boolean;
  goToPage(page: number): void;
  setPageSize(size: number): void;
  /** Back to the first page (a filter, search or sort changed). */
  reset(): void;
  /** Internal: set by the control when the next page change was made by the user, so that focus follows to the current page. */
  focusRequest: { current: boolean };
}

/**
 * Page state of a list screen. `resetOn` is every value that defines WHICH rows the list holds (search text, filters, sort): when it changes the offset returns to 0 in the same render,
 * so no request is sent for a stale offset. Selection, sort and filter values live in the screen and are untouched by paging; changing the page size also returns to the first page.
 */
export function usePagination(resetOn: readonly unknown[] = [], fixedPageSize?: (typeof PAGE_SIZES)[number]): Pager {
  const [size, setSize] = usePageSize();
  const [offset, setOffset] = useState(0);
  const key = JSON.stringify(resetOn);
  const [seen, setSeen] = useState(key);
  let current = offset;
  if (seen !== key) { setSeen(key); setOffset(0); current = 0; }
  const focusRequest = useRef(false);
  const limit = Math.min(fixedPageSize ?? size, MAX_SERVER_PAGE_SIZE);
  const goToPage = useCallback((p: number) => setOffset(Math.max(0, Math.floor(p) - 1) * limit), [limit]);
  const reset = useCallback(() => setOffset(0), []);
  const setPageSize = useCallback((n: number) => { if (fixedPageSize === undefined) { setOffset(0); setSize(n); } }, [fixedPageSize, setSize]);
  return { offset: current, limit, page: Math.floor(current / limit) + 1, fixedSize: fixedPageSize !== undefined, goToPage, setPageSize, reset, focusRequest };
}

const ARROWS = {
  first: "M3.5 3v10M12 3 7 8l5 5",
  prev: "M10.5 3 5.5 8l5 5",
  next: "M5.5 3l5 5-5 5",
  last: "M12.5 3v10M4 3l5 5-5 5",
} as const;
function Arrow({ d }: { d: string }) {
  // Drawn for left-to-right; the stylesheet mirrors it in Arabic (`[dir=rtl] .pg-arrow`), so "previous" always points toward the start of the reading direction.
  return <svg className="pg-arrow" viewBox="0 0 16 16" width="14" height="14" aria-hidden="true" focusable="false"><path d={d} fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round" /></svg>;
}

/**
 * The pagination control: range ("a-b of n"), first/previous/numbered/next/last buttons, "Page x of y" and the page-size selector. Every control is a native button or select
 * (keyboard operable); the current page carries `aria-current`; the range is announced politely; focus moves to the current page after a user-driven change so that a button that
 * became disabled never drops it. If the total shrinks below the current page (rows removed elsewhere) the control moves to the last page that exists.
 */
export function Pagination({ pager, total, loading = false, maxOffset, testId = "paging" }: { pager: Pager; total: number; loading?: boolean; maxOffset?: number; testId?: string }) {
  const { t } = useI18n();
  const id = useId();
  const root = useRef<HTMLElement>(null);
  const { offset, limit, page, goToPage, reset, focusRequest } = pager;
  const availablePages = pageCount(total, limit);
  const pages = maxOffset === undefined ? availablePages : Math.min(availablePages, Math.floor(maxOffset / limit) + 1);
  useEffect(() => {
    if (loading) return;
    if (total === 0 && offset > 0) reset();
    else if (total > 0 && offset >= total) goToPage(pages);
  }, [loading, total, offset, pages, goToPage, reset]);
  useEffect(() => {
    if (!focusRequest.current) return;
    focusRequest.current = false;
    root.current?.querySelector<HTMLElement>("[aria-current=page]")?.focus();
  }, [offset, limit, focusRequest]);
  const empty = total === 0;
  const last = Math.max(1, pages);
  const go = (p: number) => { focusRequest.current = true; goToPage(p); };
  const from = empty ? 0 : offset + 1;
  const to = Math.min(offset + limit, total);
  const nav = (p: number, glyph: string, label: string, disabled: boolean, name: string) => (
    <button type="button" className="pg-btn" aria-label={label} disabled={disabled || empty} data-testid={`${testId}-${name}`} onClick={() => go(p)}><Arrow d={glyph} /></button>
  );
  return (
    <nav ref={root} className="pagebar" aria-label={t("pg.label")} aria-busy={loading || undefined} data-testid={testId}>
      <span className="pg-range" role="status" aria-live="polite" data-testid={`${testId}-range`}>
        {empty ? t("pg.none") : t("pg.range", { from, to, total })}
      </span>
      <div className="pagekeys" role="group" aria-label={t("pg.pages")}>
        {nav(1, ARROWS.first, t("pg.first"), page <= 1, "first")}
        {nav(page - 1, ARROWS.prev, t("pg.previous"), page <= 1, "previous")}
        {!empty && pageWindow(page, pages).map((p, i) => p === null
          ? <span key={`gap${i}`} className="pg-gap" aria-hidden="true">...</span>
          : <button key={p} type="button" className="pg-btn pg-num" aria-current={p === page ? "page" : undefined} aria-label={t("pg.page_n", { n: p })} data-testid={`${testId}-page-${p}`} onClick={() => p !== page && go(p)}>{p}</button>)}
        {nav(page + 1, ARROWS.next, t("pg.next"), page >= last, "next")}
        {nav(last, ARROWS.last, t("pg.last"), page >= last, "last")}
      </div>
      <small className="pg-progress" data-testid={`${testId}-progress`}>{t("pg.page_of", { page: empty ? 0 : page, pages })}</small>
      {!pager.fixedSize && <label className="pg-size" htmlFor={`${id}-size`}>
        <span>{t("pg.rows")}</span>
        <select id={`${id}-size`} value={limit} data-testid={`${testId}-size`} onChange={(e) => { focusRequest.current = false; pager.setPageSize(Number(e.target.value)); }}>
          {PAGE_SIZES.map((s) => <option key={s} value={s}>{s}</option>)}
        </select>
      </label>}
    </nav>
  );
}
