import { ApiError, type ApprovalItem, type InboxAlert, type InboxCategory, type InboxCompleteness, type InboxPage, type InboxSummary, type NotificationPreferences } from "@hasm/api-client";
import { DataTable, Pagination, Tabs, contentLanguageOf, useI18n, usePagination } from "@hasm/ui";
import { useEffect, useRef, useState } from "react";
import { useAuth } from "../auth";
import { Banner, errorText, requireTotal } from "../components";
import { currencyDecimals, formatAmountText, formatDateOnly, formatDateTime } from "../format";
import { useDisplayFormat } from "../useDisplayFormat";
import { navigate } from "../router";
import { useUnsaved } from "../unsaved";
import { APPROVAL_ROUTES, inboxDestination } from "./routes";
import "./notifications.css";

const categories = ["approvals", "myRequests", "alerts"] as const;
const sources = Object.keys(APPROVAL_ROUTES) as ApprovalItem["source"][];

function useSummary(companyId: string) {
  const { api, handleError } = useAuth();
  const [summary, setSummary] = useState<InboxSummary | null>(null);
  const [failed, setFailed] = useState(false);
  const [scopeChanged, setScopeChanged] = useState(false);
  const refresh = useRef<(force?: boolean) => void>(() => {});
  useEffect(() => {
    const controller = new AbortController();
    let running = false;
    let pending = false;
    let cached: InboxSummary | null = null;
    let etag: string | undefined;
    let retryAt = 0;
    async function poll(force = false) {
      if (controller.signal.aborted || Date.now() < retryAt || (!force && document.visibilityState === "hidden")) return;
      if (running) { pending ||= force; return; }
      running = true;
      try {
        const response = await api.inboxSummary(etag, controller.signal);
        if (controller.signal.aborted) return;
        if (response.status === 200) {
          if (response.summary.companyId !== companyId) {
            cached = null;
            etag = undefined;
            setSummary(null);
            setScopeChanged(true);
            return;
          }
          cached = response.summary;
          etag = response.etag ?? undefined;
        }
        setSummary(cached);
        setFailed(!cached);
        setScopeChanged(false);
      } catch (error) {
        if (controller.signal.aborted) return;
        if (error instanceof ApiError && error.status === 429) retryAt = Date.now() + (error.details.retryAfterSeconds ?? 60) * 1000;
        if (error instanceof ApiError && ["company_selection_changed", "company_not_selected", "session_locked"].includes(error.code)) {
          cached = null;
          etag = undefined;
          setSummary(null);
          setScopeChanged(true);
        } else {
          setSummary(null);
          setFailed(true);
        }
        handleError(error);
      } finally {
        running = false;
        if (pending) { pending = false; void poll(true); }
      }
    }
    const visiblePoll = () => { void poll(); };
    refresh.current = (force) => { void poll(force); };
    const stop = api.subscribeInboxDecisions?.(() => { void poll(true); });
    const timer = window.setInterval(visiblePoll, 60_000);
    window.addEventListener("focus", visiblePoll);
    document.addEventListener("visibilitychange", visiblePoll);
    visiblePoll();
    return () => {
      controller.abort();
      if (typeof stop === "function") stop();
      refresh.current = () => {};
      window.clearInterval(timer);
      window.removeEventListener("focus", visiblePoll);
      document.removeEventListener("visibilitychange", visiblePoll);
    };
  }, [api, companyId, handleError]);
  return { summary, failed, refresh, scopeChanged };
}

function Completeness({ result }: { result: InboxCompleteness }) {
  const { t } = useI18n();
  const unavailable = result.unavailable.map((source) => t(`nc.source.${source}`)).join(t("list.separator"));
  return <>{unavailable && <Banner kind="warning">{t("nc.partial")} · {unavailable}</Banner>}
    {result.truncated.length > 0 && <Banner kind="warning">{t("nc.truncated")}</Banner>}</>;
}

export function InboxTime({ utc }: { utc: string }) {
  const { format } = useDisplayFormat();
  return <time dateTime={utc}><bdi dir="ltr">{formatDateTime(utc, format)}</bdi></time>;
}

const NO_NAMES: ReadonlyMap<string, string> = new Map();

export function useInboxNames(needed: boolean) {
  const { api, can, companyId, locked, handleError } = useAuth();
  const allowed = needed && !locked && can("access.members.view");
  const [lookup, setLookup] = useState<{ companyId: string | null; names: ReadonlyMap<string, string> }>();
  useEffect(() => {
    if (!allowed) return;
    const controller = new AbortController();
    void api.listAccessMemberNames(controller.signal).then((members) => {
      if (!controller.signal.aborted) setLookup({ companyId, names: new Map(members.map((member) => [member.userId, member.displayName])) });
    }).catch((error: unknown) => { if (!controller.signal.aborted) handleError(error); });
    return () => controller.abort();
  }, [allowed, api, companyId, handleError]);
  return allowed && lookup?.companyId === companyId ? lookup.names : NO_NAMES;
}

export function InboxActor({ id, name }: { id: string; name?: string }) {
  const { t } = useI18n();
  const { user } = useAuth();
  return <bdi>{user?.id === id ? user.displayName : name ?? t("nc.actor")}</bdi>;
}

function AlertRow({ alert, onOpen }: { alert: InboxAlert; onOpen: (path: string) => void }) {
  const { t, locale } = useI18n();
  const { format } = useDisplayFormat();
  const path = inboxDestination(alert.source, alert.link, alert.source === "cheque_due" ? alert.fields.chequeId : undefined);
  const action = path && <button type="button" onClick={() => onOpen(path)}>{t("nc.open")}</button>;

  switch (alert.source) {
    case "low_stock": {
      const f = alert.fields;
      const name = (ar: string | null, en: string | null) => contentLanguageOf(locale) === "ar" ? ar ?? en : en ?? ar;
      return <tr>
        <th scope="row">{t("nc.source.low_stock")}<br /><bdi>{f.itemCode} {name(f.itemNameAr, f.itemNameEn)}</bdi>
          <br /><bdi>{f.warehouseCode} {name(f.warehouseNameAr, f.warehouseNameEn)}</bdi></th>
        <td>
          <dl className="nc-alert-facts">
            <div><dt>{t("nc.onHand")}</dt><dd><bdi dir="ltr">{f.onHandQuantity} {f.baseUnitCode}</bdi></dd></div>
            <div><dt>{t("nc.minimum")}</dt><dd><bdi dir="ltr">{f.minQuantity} {f.baseUnitCode}</bdi></dd></div>
            <div><dt>{t("nc.shortfall")}</dt><dd><bdi dir="ltr">{f.shortfall} {f.baseUnitCode}</bdi></dd></div>
          </dl>
        </td>
        <td>{action}</td>
      </tr>;
    }
    case "cheque_due": {
      const f = alert.fields;
      const days = formatAmountText(f.daysToDue.replace(/^-/, ""), format, 0);
      const due = f.status === "overdue" ? t("cr.overdue", { days })
        : f.daysToDue === "0" ? t("cr.due_today") : t("cr.in_days", { days });
      return <tr>
        <th scope="row">{t("nc.source.cheque_due")}<br /><bdi dir="ltr">{f.chequeNumber}</bdi><br /><bdi>{f.bankName}</bdi></th>
        <td>
          <dl className="nc-alert-facts">
            <div><dt>{t("cr.due_date")}</dt><dd>{due}{f.dueDate && <> · <bdi dir="ltr">{formatDateOnly(f.dueDate, format)}</bdi></>}</dd></div>
            <div><dt>{t("cr.amount")}</dt><dd><bdi dir="ltr" className="money">{formatAmountText(f.amount, format, currencyDecimals(f.currency))} {f.currency}</bdi></dd></div>
          </dl>
        </td>
        <td>{action}</td>
      </tr>;
    }
    default: return null;
  }
}

function InboxRows({ tab, onOpen }: { tab: InboxCategory; onOpen: (path: string) => void }) {
  const { t } = useI18n();
  const { format } = useDisplayFormat();
  const { api, handleError } = useAuth();
  const [source, setSource] = useState<ApprovalItem["source"] | "">("");
  const [attempt, retry] = useState(0);
  const pager = usePagination([tab, source], 50);
  const { offset, limit } = pager;
  const [loaded, setLoaded] = useState<{ key: string; page?: InboxPage<ApprovalItem | InboxAlert>; error?: unknown }>();
  const filterKey = `${tab}|${source}|`;
  const key = `${filterKey}${offset}|${limit}|${attempt}`;
  useEffect(() => {
    const controller = new AbortController();
    const query = { source: source || undefined, offset, limit };
    const request = tab === "alerts" ? api.inboxAlerts({ offset, limit }, controller.signal) : api.inboxApprovals(tab, query, controller.signal);
    void request.then((page) => {
      requireTotal(page.total);
      if (!controller.signal.aborted) setLoaded({ key, page });
    }).catch((error: unknown) => {
      if (!controller.signal.aborted && !handleError(error)) setLoaded({ key, error });
    });
    return () => controller.abort();
  }, [api, attempt, handleError, key, limit, offset, source, tab]);
  const current = loaded?.key === key ? loaded : undefined;
  const page = current?.page;
  const names = useInboxNames(page?.items.some((item) => "requestedBy" in item && !!item.requestedBy) ?? false);
  const label = t(`nc.${tab}`);
  const headings = tab === "alerts" ? ["alert", "details", "open"] : ["document", "state", "when", "open"];

  return <>
    {tab === "myRequests" && <p className="hint">{t("nc.recent")}</p>}
    {tab !== "alerts" && <label className="nc-source">{t("nc.source")}
      <select value={source} onChange={(e) => setSource(e.target.value as typeof source)}>
        <option value="">{t("common.all")}</option>
        {sources.map((key) => <option key={key} value={key}>{t(`nc.source.${key}`)}</option>)}
      </select>
    </label>}
    {current?.error ? <Banner kind="error">{errorText(t, current.error)} <button type="button" onClick={() => retry((n) => n + 1)}>{t("retry")}</button></Banner> : <>
      {page && <Completeness result={page} />}
      <DataTable label={label} testId="nc-list" columns={headings.map((key) => ({ key, header: t(`nc.${key}`), wrapHeader: true }))} density="compact"
        stickyHeader={false} loading={!page} loadingText={t("loading")} isEmpty={page?.items.length === 0} empty={t("nc.empty")}>
        {page?.items.map((item) => {
          if ("fields" in item) return <AlertRow key={`${item.source}:${item.key}`} alert={item} onOpen={onOpen} />;
          const path = inboxDestination(item.source, item.link, item.id);
          const action = path && <button type="button" onClick={() => onOpen(path)}>{t("nc.open")}</button>;
          return <tr key={`${item.source}:${item.id}`} data-testid={`nc-approval-${item.source}-${item.id}`}>
            <th scope="row">{t(`nc.source.${item.source}`)}<br /><bdi>{item.number ?? t("nc.documentUnnumbered")}</bdi>
              {item.documentDate && <><br /><bdi dir="ltr">{formatDateOnly(item.documentDate, format)}</bdi></>}
              {item.amount !== null && <><br /><bdi dir="ltr" className="money">{item.amount} {item.currency}</bdi></>}</th>
            <td>{t(`nc.${item.state}`)}{item.stage !== null && <><br />{t("nc.stage", { n: item.stage })}</>}
              {item.note && <p><bdi>{item.note}</bdi></p>}</td>
            <td><InboxTime utc={item.atUtc} />{item.requestedBy && <><br /><InboxActor id={item.requestedBy} name={names.get(item.requestedBy)} /></>}</td>
            <td>{action}</td>
          </tr>;
        })}
      </DataTable>
      {loaded?.key.startsWith(filterKey) && loaded.page && <Pagination pager={pager} total={loaded.page.total} loading={!page} testId="nc-paging" />}
    </>}
  </>;
}

/** "Mark all seen" never uses the browser clock (a skewed clock could hide newer items or be refused): the moment is the newest server timestamp among the approval and request items
 *  (both lists are newest first), never earlier than the stored one, rounded UP to the next whole second so an item with a fraction of a second stays covered. */
async function serverSeenAt(api: ReturnType<typeof useAuth>["api"], stored: string | null | undefined, signal: AbortSignal): Promise<string> {
  const lists = await Promise.all((["approvals", "myRequests"] as const).map((category) => api.inboxApprovals(category, { offset: 0, limit: 1 }, signal)));
  const times = [stored, ...lists.map((list) => list.items[0]?.atUtc)].map((value) => (value ? Date.parse(value) : NaN)).filter((value) => Number.isFinite(value));
  const newest = times.length ? Math.max(...times) : 0;
  return new Date(Math.ceil(newest / 1000) * 1000).toISOString().replace(/\.\d+Z$/, "Z");
}

export function NotificationCenter({ companyId }: { companyId: string }) {
  const { t } = useI18n();
  const { api, handleError } = useAuth();
  const { guard } = useUnsaved();
  const { summary, failed, refresh, scopeChanged } = useSummary(companyId);
  const [open, setOpen] = useState(false);
  const [tab, setTab] = useState<InboxCategory>("approvals");
  const [notice, setNotice] = useState<{ message: string; error?: boolean } | null>(null);
  const controller = useRef<AbortController | null>(null);
  const [busy, setBusy] = useState(false);
  const dialog = useRef<HTMLDialogElement>(null);
  const opener = useRef<HTMLButtonElement>(null);
  const heading = useRef<HTMLHeadingElement>(null);

  useEffect(() => {
    if (!open || scopeChanged) return;
    const element = dialog.current;
    element?.showModal?.();
    heading.current?.focus();
    return () => { if (element?.open) element.close?.(); };
  }, [open, scopeChanged]);
  useEffect(() => () => controller.current?.abort(), []);
  useEffect(() => {
    if (!scopeChanged) return;
    controller.current?.abort();
    setBusy(false);
    setOpen(false);
  }, [scopeChanged]);

  function close() {
    dialog.current?.close?.();
    setOpen(false);
    opener.current?.focus();
  }

  async function save<K extends keyof NotificationPreferences>(
    key: K, update: (previous: unknown, signal: AbortSignal) => NotificationPreferences[K] | Promise<NotificationPreferences[K]>,
  ) {
    if (controller.current) return;
    const request = new AbortController();
    controller.current = request;
    setBusy(true);
    setNotice(null);
    try {
      const current = await api.getNotificationPreference(key, companyId, request.signal).catch((error: unknown) => {
        if (error instanceof ApiError && error.status === 404) return null;
        throw error;
      });
      if (request.signal.aborted) return;
      const next = await update(current?.value, request.signal);
      if (request.signal.aborted) return;
      await api.putNotificationPreference(key, companyId, next, current?.revision ?? 0, request.signal);
      if (request.signal.aborted) return;
      setNotice({ message: t(key === "notificationsSeen" ? "nc.seen" : "nc.saved") });
      refresh.current(true);
    } catch (error) {
      if (!request.signal.aborted && !handleError(error)) {
        setNotice({ message: errorText(t, error), error: true });
        refresh.current(true);
      }
    } finally {
      if (!request.signal.aborted) setBusy(false);
      controller.current = null;
    }
  }

  const count = summary ? t("nc.unread", { n: `${summary.unread}${summary.truncated.length || summary.unavailable.length ? "+" : ""}` }) : "";
  const visibleMuted = summary?.muted ?? [];
  const loading = !summary && !failed && !scopeChanged;
  const label = [t("nc.title"), count, failed ? t("nc.unavailable") : "", loading ? t("u19shell.notificationsLoading") : ""].filter(Boolean).join(" · ");

  return <>
    <button ref={opener} type="button" className="ghost nc-trigger" aria-haspopup="dialog" aria-expanded={open && !scopeChanged} disabled={scopeChanged} aria-label={label} aria-busy={loading || undefined} title={label} data-testid="nc-trigger"
      onClick={() => { setOpen(true); if (failed) refresh.current(true); }}>
      <svg aria-hidden="true" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.7"><path d="M5 17h14l-2-3V9a5 5 0 0 0-10 0v5zM10 20h4" /></svg>
      {summary && (summary.unread > 0 || count.includes("+")) && <span aria-hidden="true">{summary.unread}{count.includes("+") ? "+" : ""}</span>}
      {failed && <span aria-hidden="true">!</span>}
    </button>
    {open && !scopeChanged && <dialog ref={dialog} className="nc-dialog" aria-labelledby="nc-title" data-testid="nc-dialog" onCancel={(event) => { event.preventDefault(); close(); }}>
      <header className="nc-header"><h2 ref={heading} tabIndex={-1} id="nc-title">{t("nc.title")}</h2><button type="button" onClick={close}>{t("common.close")}</button></header>
      <div className="nc-body">
        {failed && <Banner kind="warning">{t("nc.unavailable")} <button type="button" onClick={() => refresh.current(true)}>{t("retry")}</button></Banner>}
        {summary && <Completeness result={summary} />}
        <Tabs value={tab} label={t("nc.title")} onChange={(next) => setTab(next as InboxCategory)} tabs={categories.map((id) => ({
          id, label: `${t(`nc.${id}`)}${summary && summary[id].unread > 0 ? ` (${summary[id].unread})` : ""}`,
          content: tab === id ? <InboxRows key={id} tab={id} onOpen={(path) => {
            close();
            guard(() => navigate(path));
          }} /> : null,
        }))} />
        <details className="nc-preferences"><summary>{t("nc.preferences")}</summary>
          {categories.map((id) => <label key={id} className="check"><input type="checkbox" checked={visibleMuted.includes(id)} disabled={!summary || busy}
            onChange={(event) => {
              const checked = event.currentTarget.checked;
              void save("notificationsMute", (previous) => {
                const state = previous as NotificationPreferences["notificationsMute"] | null;
                const current = state?.categories ?? [];
                return { categories: categories.filter((key) => key === id ? checked : current.includes(key)) };
              });
            }} />{t("nc.mute", { category: t(`nc.${id}`) })}</label>)}
        </details>
      </div>
      <footer className="nc-footer">
        {notice && <span role={notice.error ? "alert" : "status"}>{notice.message}</span>}
        <button type="button" disabled={!summary || busy} onClick={() => summary && void save("notificationsSeen", async (previous, signal) => ({
          seenAtUtc: await serverSeenAt(api, (previous as NotificationPreferences["notificationsSeen"] | undefined)?.seenAtUtc ?? summary.seenAtUtc, signal), alertsDigest: summary.alertsDigest,
        }))}>{t(busy ? "nc.saving" : "nc.markSeen")}</button>
      </footer>
    </dialog>}
  </>;
}
