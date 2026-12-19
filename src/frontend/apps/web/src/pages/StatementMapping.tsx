import { ApiError } from "@hasm/api-client";
import { UserName, useUserNames } from "../components/UserName";
import type { StatementMappingAccount, StatementMappingResponse, StatementMappingVersionInfo } from "@hasm/api-client";
import { TableViewport, CollapsibleFilters, ColumnChooser, useColumnVisibility, useI18n, type ColumnDef } from "@hasm/ui";
import { useCallback, useEffect, useMemo, useRef, useState, type ReactElement } from "react";
import { useAuth } from "../auth";
import { Banner, Card, ErrorState, errorText, Field, Loading, PageHeader, RowAction, useLoadRetry } from "../components";
import { formatDate, formatDateTime } from "../format";
import { localName } from "../ledgerCommon";
import { useDisplayFormat } from "../useDisplayFormat";

/**
 * Statement classification (Phase 3.3 S3): which section of the financial statements each account is presented in. It is separate from the Chart of Accounts, versioned (every save creates a new immutable
 * version), audited, and needs its own permission. A group's section applies to everything below it unless a descendant has its own; an account with none is UNCLASSIFIED and is shown clearly (never dropped).
 * The server validates every entry (and PostgreSQL enforces which sections fit an account type); this screen only offers the allowed choices.
 */

const INHERIT = "";
type Origin = "direct" | "inherited" | "unclassified" | "group_none";

/** True only when the entries to save are exactly the loaded template proposal (same accounts, same sections). */
export function isExactSuggestion(entries: Record<string, string>, suggestion: Record<string, string> | null): boolean {
  if (!suggestion) return false;
  const a = Object.entries(entries).filter(([, v]) => v);
  const b = Object.entries(suggestion);
  return a.length === b.length && a.every(([k, v]) => suggestion[k] === v);
}

function mappingError(t: (k: string) => string, e: unknown): string {
  if (e instanceof ApiError) {
    if (e.status === 412) return t("sm.error.version_conflict");
    const f = e.details.fields?.[0]?.code;
    if (f) { const k = `sm.error.${f}`; if (t(k) !== k) return t(k); }
  }
  return errorText(t, e, "sm.error.");
}

/** Presentation-only column model (W1-S4, D-295): code, name, the editable section select (the mapping input) and the effective section (the section the account really lands in, which the select alone does not show for inherited accounts) are required; account type and origin are optional. */
const SM_COLUMNS: ColumnDef[] = [{ key: "code", required: true }, { key: "name", required: true }, { key: "type" }, { key: "section", required: true }, { key: "effective", required: true }, { key: "origin" }];
const SM_COLUMN_LABEL: Record<string, string> = { code: "cc.code", name: "cc.name", type: "sm.type", section: "sm.section", effective: "sm.effective", origin: "sm.origin" };

export function StatementMappingPage() {
  const { t, locale } = useI18n();
  const tRef = useRef(t);
  tRef.current = t;
  const auth = useAuth();
  const { format } = useDisplayFormat();
  const canConfigure = auth.can("company.statementmapping.configure");
  const [data, setData] = useState<StatementMappingResponse | null>(null);
  const [versions, setVersions] = useState<StatementMappingVersionInfo[]>([]);
  const [own, setOwn] = useState<Record<string, string>>({});
  const [original, setOriginal] = useState<Record<string, string>>({});
  const [viewing, setViewing] = useState<number | null>(null);
  const [note, setNote] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [search, setSearch] = useState("");
  const cols = useColumnVisibility("classification", SM_COLUMNS);
  const [onlyUnclassified, setOnlyUnclassified] = useState(false);
  const [expanded, setExpanded] = useState<Set<string> | null>(null);
  /** QA-23: the loaded template proposal. A save is "template" only when the saved entries EXACTLY equal it (same accounts, same sections); anything else is "manual". */
  const [suggestion, setSuggestion] = useState<Record<string, string> | null>(null);

  const load = useCallback(async (version?: number) => {
    try {
      const [m, v] = await Promise.all([auth.api.getStatementMapping(version), auth.api.listStatementMappingVersions()]);
      const map: Record<string, string> = {};
      for (const e of m.entries) map[e.accountId] = e.section;
      setData(m); setVersions(v.versions); setOwn(map); setOriginal(map); setViewing(version ?? null); setSuggestion(null); setLoadError(null);
    } catch (e) { if (!auth.handleError(e)) setLoadError(mappingError(tRef.current, e)); }
  }, [auth.api, auth.handleError]); // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { void load(); }, [load]);

  const accounts = useMemo(() => data?.accounts ?? [], [data]);
  const byId = useMemo(() => new Map(accounts.map((a) => [a.id, a])), [accounts]);
  const allowed = useMemo(() => {
    const out: Record<string, string[]> = {};
    for (const s of data?.sections ?? []) for (const ty of s.types) (out[ty] ??= []).push(s.key);
    return out;
  }, [data]);
  /** The section an account ends up in with the CURRENT (possibly unsaved) choices: its own entry or the nearest ancestor's that fits its type. */
  const effective = useCallback((a: StatementMappingAccount): string | null => {
    let cur: StatementMappingAccount | undefined = a; let guard = 0;
    while (cur && guard++ < 50) { const s = own[cur.id]; if (s && (allowed[a.type] ?? []).includes(s)) return s; cur = cur.parentId ? byId.get(cur.parentId) : undefined; }
    return null;
  }, [own, allowed, byId]);
  /** DIRECT = the account has its own entry; INHERITED = it takes a group's section; UNCLASSIFIED = nothing applies (an error only for a postable account; a group with no section is legitimate). */
  const originOf = useCallback((a: StatementMappingAccount): Origin => {
    const eff = effective(a);
    if (own[a.id] && eff !== null && eff === own[a.id]) return "direct";
    if (eff !== null) return "inherited";
    return a.isGroup ? "group_none" : "unclassified";
  }, [effective, own]);
  const children = useMemo(() => {
    const m = new Map<string | null, StatementMappingAccount[]>();
    for (const a of accounts) { const k = a.parentId && byId.has(a.parentId) ? a.parentId : null; if (!m.has(k)) m.set(k, []); m.get(k)!.push(a); }
    for (const list of m.values()) list.sort((x, y) => x.code.localeCompare(y.code, "en", { numeric: true }));
    return m;
  }, [accounts, byId]);
  const origins = useMemo(() => new Map(accounts.map((a) => [a.id, originOf(a)])), [accounts, originOf]);
  const counts = useMemo(() => {
    let direct = 0, inherited = 0, unclassified = 0;
    for (const a of accounts) { const o = origins.get(a.id); if (o === "direct") direct++; else if (o === "inherited") inherited++; else if (o === "unclassified") unclassified++; }
    return { direct, inherited, unclassified };
  }, [accounts, origins]);
  const dirty = JSON.stringify(Object.entries(own).sort()) !== JSON.stringify(Object.entries(original).sort());
  const unclassified = counts.unclassified;
  const current = viewing === null || viewing === versions[0]?.versionNo;
  const expected = versions[0]?.versionNo ?? 0;
  const userNames = useUserNames(versions.length > 0);
  const filtering = search.trim() !== "" || onlyUnclassified;
  const visibleIds = useMemo(() => {
    const q = search.trim().toLowerCase();
    const keep = new Set<string>();
    for (const a of accounts) {
      if (onlyUnclassified && origins.get(a.id) !== "unclassified") continue;
      if (q && !(a.code.toLowerCase().includes(q) || (a.nameAr ?? "").toLowerCase().includes(q) || (a.nameEn ?? "").toLowerCase().includes(q))) continue;
      for (let cur: StatementMappingAccount | undefined = a, g = 0; cur && !keep.has(cur.id) && g < 50; cur = cur.parentId ? byId.get(cur.parentId) : undefined, g++) keep.add(cur.id);
    }
    return keep;
  }, [accounts, byId, origins, search, onlyUnclassified]);
  const allGroups = useMemo(() => new Set(accounts.filter((a) => children.has(a.id)).map((a) => a.id)), [accounts, children]);
  const open = expanded ?? allGroups;
  const toggle = (id: string) => setExpanded((prev) => { const n = new Set(prev ?? allGroups); if (n.has(id)) n.delete(id); else n.add(id); return n; });

  const run = async (action: () => Promise<void>) => {
    setBusy(true); setError(null); setNotice(null);
    try { await action(); } catch (e) { if (!auth.handleError(e)) { setError(mappingError(tRef.current, e)); if (e instanceof ApiError && e.status === 412) await load().catch(() => undefined); } } finally { setBusy(false); }
  };
  const loadTemplate = () => run(async () => {
    const s = await auth.api.getStatementMappingSuggestion();
    const next = { ...own };
    for (const e of s.entries) next[e.accountId] = e.section;
    setOwn(next); setSuggestion(Object.fromEntries(s.entries.map((e) => [e.accountId, e.section])));
    setNotice(t("sm.template_loaded", { n: String(s.entries.length) }));
  });
  const save = () => run(async () => {
    const entries = Object.entries(own).filter(([, s]) => s).map(([accountId, section]) => ({ accountId, section }));
    const saved = await auth.api.saveStatementMapping(entries, expected, note.trim() || null, isExactSuggestion(own, suggestion) ? "template" : "manual");
    setNote("");
    await load();
    setNotice(t("sm.saved", { n: String(saved.version?.versionNo ?? 0) }));
  });

  const retry = useLoadRetry(() => load(), !!data && !loadError);
  if (loadError) return <ErrorState title={t("sm.title")} message={loadError} testId="sm-load-error" {...retry} />;
  if (!data) return <Loading />;

  const editable = canConfigure && current && !busy;
  function rows(parentId: string | null, depth: number): ReactElement[] {
    return (children.get(parentId) ?? []).filter((a) => !filtering || visibleIds.has(a.id)).flatMap((a) => {
      const eff = effective(a);
      const origin = origins.get(a.id) ?? "unclassified";
      const hasKids = children.has(a.id);
      const isOpen = filtering || open.has(a.id);
      const row = (
        <tr key={a.id} data-testid={`sm-row-${a.code}`} data-origin={origin} className={origin === "unclassified" ? "row-warning" : a.isGroup ? "row-group" : undefined}>
          <td>
            <span className="tree-cell" style={{ paddingInlineStart: `${depth * 1.25}rem` }}>
              {hasKids
                ? <button type="button" className="icon-button" aria-expanded={isOpen} aria-label={`${isOpen ? t("sm.collapse") : t("sm.expand")} ${a.code}`} onClick={() => toggle(a.id)}>{isOpen ? "▾" : "▸"}</button>
                : <span aria-hidden="true" className="tree-spacer" />}
              <bdi dir="ltr">{a.code}</bdi>
            </span>
          </td>
          <td><bdi>{localName(a, locale)}</bdi></td>
          {cols.isVisible("type") && <td>{t(`sm.type.${a.type}`)}</td>}
          <td>
            <select aria-label={`${a.code} — ${t("sm.section")}`} disabled={!editable} value={own[a.id] ?? INHERIT}
              onChange={(e) => { const v = e.target.value; setOwn((prev) => { const next = { ...prev }; if (v === INHERIT) delete next[a.id]; else next[a.id] = v; return next; }); }}>
              <option value={INHERIT}>{a.parentId ? t("sm.inherit") : t("sm.unclassified")}</option>
              {(allowed[a.type] ?? []).map((s) => <option key={s} value={s}>{t(`sm.section.${s}`)}</option>)}
            </select>
          </td>
          {cols.isVisible("effective") && <td>{eff ? t(`sm.section.${eff}`) : origin === "group_none" ? <span aria-label={t("sm.origin.group_none")}>—</span> : <strong>{t("sm.unclassified")}</strong>}</td>}
          {cols.isVisible("origin") && <td><span className={`chip ${origin === "direct" ? "chip-ok" : origin === "unclassified" ? "chip-warn" : "chip-off"}`} data-testid={`sm-origin-${a.code}`}>{t(`sm.origin.${origin}`)}</span></td>}
        </tr>
      );
      return [row, ...(hasKids && isOpen ? rows(a.id, depth + 1) : [])];
    });
  }
  const tableRows = rows(null, 0);
  const filterSummary = [search.trim(), onlyUnclassified ? t("sm.filter_unclassified") : ""].filter(Boolean).join(" · ") || t("common.all");

  return (
    <>
      <PageHeader title={t("sm.title")} description={t("sm.subtitle")} />
      {error && <Banner kind="error" testId="sm-error">{error}</Banner>}
      {notice && <Banner kind="success" testId="sm-notice">{notice}</Banner>}
      {!data.version && <Banner kind="info" testId="sm-none">{t("sm.none")}</Banner>}
      {unclassified > 0 && <Banner kind="warning" testId="sm-unclassified">{t("sm.unclassified_note", { n: String(unclassified) })}</Banner>}
      {!current && <Banner kind="info" testId="sm-old-version">{t("sm.old_version", { n: String(viewing) })}</Banner>}
      <Card title={t("sm.accounts_title")}>
        <div className="sticky-bar" data-testid="sm-sticky-bar">
          <p className="hint" data-testid="sm-version">{data.version ? t("sm.current_version", { n: String(data.version.versionNo), date: formatDate(data.version.createdAtUtc, format) }) : t("sm.no_version")}</p>
          <ul className="count-chips" data-testid="sm-counts" aria-label={t("sm.counts")}>
            <li><span className="chip chip-ok">{t("sm.count_direct")}: <strong data-testid="sm-count-direct">{counts.direct}</strong></span></li>
            <li><span className="chip chip-off">{t("sm.count_inherited")}: <strong data-testid="sm-count-inherited">{counts.inherited}</strong></span></li>
            <li><span className={`chip ${counts.unclassified > 0 ? "chip-warn" : "chip-off"}`}>{t("sm.count_unclassified")}: <strong data-testid="sm-count-unclassified">{counts.unclassified}</strong></span></li>
          </ul>
          <div className="actions">
            {canConfigure && current && <button type="button" disabled={busy} data-testid="sm-template" onClick={() => void loadTemplate()}>{t("sm.load_template")}</button>}
            {canConfigure && current && (
              <>
                <input aria-label={t("sm.note")} placeholder={t("sm.note")} maxLength={500} value={note} onChange={(e) => setNote(e.target.value)} />
                <button type="button" className="primary" disabled={busy || !dirty} data-testid="sm-save" onClick={() => void save()}>{t("sm.save")}</button>
              </>
            )}
          </div>
        </div>
        <CollapsibleFilters persistId="classification" summary={filterSummary} actions={<>
          <button type="button" onClick={() => setExpanded(new Set(allGroups))}>{t("sm.expand_all")}</button>
          <button type="button" onClick={() => setExpanded(new Set())}>{t("sm.collapse_all")}</button>
        </>}>
          <Field id="sm-search" size="M" label={t("sm.search")}>
            {(aria) => <input {...aria} type="search" value={search} onChange={(e) => setSearch(e.target.value)} autoComplete="off" />}
          </Field>
          <label className="check"><input type="checkbox" data-testid="sm-only-unclassified" checked={onlyUnclassified} onChange={(e) => setOnlyUnclassified(e.target.checked)} /> {t("sm.filter_unclassified")}</label>
        </CollapsibleFilters>
        <div className="table-toolbar"><ColumnChooser visibility={cols} labelOf={(k) => t(SM_COLUMN_LABEL[k] ?? k)} testId="sm-columns" /></div>
        <TableViewport label={t("sm.accounts_title")} className="sticky-head" role="region">
          <table className="data-table" data-testid="sm-table">
            <thead><tr><th scope="col">{t("cc.code")}</th><th scope="col">{t("cc.name")}</th>{cols.isVisible("type") && <th scope="col">{t("sm.type")}</th>}<th scope="col">{t("sm.section")}</th>{cols.isVisible("effective") && <th scope="col">{t("sm.effective")}</th>}{cols.isVisible("origin") && <th scope="col">{t("sm.origin")}</th>}</tr></thead>
            <tbody>
              {tableRows.length === 0 && <tr><td colSpan={cols.visibleKeys.length}>{t("sm.none_filtered")}</td></tr>}
              {tableRows}
            </tbody>
          </table>
        </TableViewport>
      </Card>
      <Card title={t("sm.versions_title")}>
        {versions.length === 0 ? <p>{t("sm.no_version")}</p> : (
          <TableViewport label={t("sm.versions_title")}>
            <table className="data-table" data-testid="sm-versions">
              <caption className="visually-hidden">{t("sm.versions_title")}</caption>
              <thead><tr>
                <th scope="col">{t("sm.h.version")}</th><th scope="col">{t("sm.h.created")}</th><th scope="col">{t("sm.h.user")}</th><th scope="col">{t("sm.h.source")}</th>
                <th scope="col" className="num">{t("sm.h.entries")}</th><th scope="col">{t("sm.h.note")}</th><th scope="col">{t("sm.h.actions")}</th>
              </tr></thead>
              <tbody>
                {versions.map((v, i) => (
                  <tr key={v.id} data-testid={`sm-version-${v.versionNo}`} aria-current={i === 0 ? "true" : undefined}>
                    <td>
                      <strong>{t("st.mapping_version_n", { n: String(v.versionNo) })}</strong>
                      {i === 0 && <>{" "}<span className="chip chip-ok" data-testid="sm-current-badge">{t("sm.h.current")}</span></>}
                      {viewing === v.versionNo && i !== 0 && <>{" "}<span className="chip chip-off">{t("sm.h.viewing")}</span></>}
                    </td>
                    <td><bdi dir="ltr">{formatDateTime(v.createdAtUtc, format)}</bdi></td>
                    <td><UserName id={v.createdBy} names={userNames} /></td>
                    <td>{t(`sm.source.${v.source}`)}</td>
                    <td className="num">{v.entryCount}</td>
                    <td>{v.note ? <bdi dir="auto">{v.note}</bdi> : "—"}</td>
                    <td><RowAction onClick={() => void load(i === 0 ? undefined : v.versionNo)}>{t("sm.view")}</RowAction></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </TableViewport>
        )}
      </Card>
    </>
  );
}
