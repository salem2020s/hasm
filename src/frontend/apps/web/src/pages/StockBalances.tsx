import { type ReportFormat, type StockBalanceItem, type StockBalancePage, type StockLedgerPage, type StockMovementAmounts, type StockMovementPage, type StockReconciliation, type StockWarehouseRef } from "@hasm/api-client";
import { TableViewport, CollapsibleFilters, ColumnChooser, Tabs, useColumnVisibility, useI18n, type ColumnDef, type TabItem, contentLanguageOf, DateInput } from "@hasm/ui";
import { FilterDateInput } from "../FilterDateInput";
import { Fragment, useCallback, useEffect, useRef, useState } from "react";
import { useAuth } from "../auth";
import { Banner, Card, ErrorState, errorText, Field, Loading, PageHeader, RowAction, saveBlob, useLoadRetry } from "../components";
import { useDisplayFormat } from "../useDisplayFormat";
import { monthStartOf, useDateDefault } from "../useCompanyToday";
import { invName, stockCost, stockQty } from "./inventoryCommon";
import { StockTrackingBalances } from "./StockTrackingBalances";

/**
 * Stock balances, item ledger and the reconciliation with the General Ledger (Phase 3.8A): ONE read-only screen for Web and Desktop. It never writes. Every number comes from the costing ledger (the exact,
 * append-only entries); the server applies the warehouse-scoped permission INSIDE the queries, so a warehouse the user may not see contributes to no row, count or total. An as-of date shows the history to that date,
 * never today's stock. Tabs: balances, item ledger, reconciliation; the filters of a tab survive switching tabs.
 */
const PAGE = 25;
// A7-M1 (D-278): range and as-of defaults come from the company business date (useCompanyToday), never the browser's or UTC's day.
/** The user's LOCAL calendar date (the UTC date is another day for part of the day). */

const wh = (w: { warehouseCode: string; warehouseNameAr: string | null; warehouseNameEn: string | null }, locale: string) => `${w.warehouseCode} — ${(contentLanguageOf(locale) === "en" ? w.warehouseNameEn ?? w.warehouseNameAr : w.warehouseNameAr ?? w.warehouseNameEn) ?? ""}`;

/** Presentation-only column model of the balances table (W1-S4, D-295): item, warehouse, quantity, value (the total row sums it) and the ledger action are required; average cost and valuation method are optional. The ledger and reconciliation tables carry opening/closing/reconciling figures and are not configurable. */
const BAL_COLUMNS: ColumnDef[] = [{ key: "item", required: true }, { key: "warehouse", required: true }, { key: "quantity", required: true }, { key: "value", required: true }, { key: "avg_cost" }, { key: "method" }];
const BAL_COLUMN_LABEL: Record<string, string> = { item: "stock.item", warehouse: "stock.warehouse", quantity: "stockbal.quantity", value: "stockbal.value", avg_cost: "stockbal.avg_cost", method: "stockbal.method" };

/** The eight figure cells of one movement row: opening, incoming, outgoing and closing as quantity then value (opening + incoming - outgoing = closing). */
function MvCells({ a, unit, mixed }: { a: StockMovementAmounts; unit?: string; mixed?: boolean }) {
  const { format } = useDisplayFormat();
  // unit-aware (D-328): the quantity of a subtotal over different base units is not shown (a dash); its values always are
  const q = (n: number) => <td className="num"><bdi dir="ltr">{mixed ? "—" : `${stockQty(n, format)}${unit ? ` ${unit}` : ""}`}</bdi></td>;
  const v = (n: number) => <td className="num"><bdi dir="ltr">{stockCost(n, format)}</bdi></td>;
  return <>{q(a.openingQuantity)}{v(a.openingValue)}{q(a.inQuantity)}{v(a.inValue)}{q(a.outQuantity)}{v(a.outValue)}{q(a.closingQuantity)}{v(a.closingValue)}</>;
}

function MovementMeasures({ group = false }: { group?: boolean }) {
  const { t } = useI18n();
  return group
    ? <>{["opening", "in", "out", "closing"].map((key) => <th key={key} scope="colgroup" colSpan={2}>{t(`stockbal.${key}`)}</th>)}</>
    : <>{[0, 1, 2, 3].map((i) => <Fragment key={i}><th scope="col">{t("stockbal.quantity")}</th><th scope="col">{t("stockbal.value")}</th></Fragment>)}</>;
}

function MovementSubtotals({ kind, rows }: { kind: "groups" | "warehouses" | "items"; rows?: Array<{
  groupId?: string; warehouseId?: string; itemId?: string; code: string; nameAr: string | null; nameEn: string | null; totals: StockMovementAmounts; unitCode?: string | null;
}> }) {
  const { t, locale } = useI18n();
  const label = t(`stockbal.mv.scope.${kind}`);
  if (rows === undefined) return <p role="status">{t("stockbal.mv.subtotals_unavailable")}</p>;
  return <>
    {rows.some((row) => row.unitCode === undefined) && <p className="hint" data-testid="mv-unit-unavailable">{t("stockbal.mv.unit_unavailable")}</p>}
    {rows.some((row) => row.unitCode === null) && <p className="hint" data-testid="mv-mixed-hint">{t("stockbal.mv.mixed_hint")}</p>}
    {kind === "items" && <p className="hint">{t("stockbal.mv.item_scope")}</p>}
    <TableViewport label={label} role="region">
      <table className="data-table" data-testid={`movement-${kind}`}>
        <caption className="visually-hidden">{label}</caption>
        <thead>
          <tr><th scope="col" rowSpan={2}>{t(kind === "groups" ? "stockbal.mv.group" : kind === "warehouses" ? "stock.warehouse" : "stock.item")}</th><MovementMeasures group /></tr>
          <tr><MovementMeasures /></tr>
        </thead>
        <tbody>
          {rows.length === 0 && <tr><td colSpan={9}>{t("stockbal.mv.none")}</td></tr>}
          {rows.map((row) => <tr key={row.groupId ?? row.warehouseId ?? row.itemId} data-testid={`mv-${kind === "groups" ? "group" : kind === "warehouses" ? "warehouse" : "item"}-${row.code}`}>
            <th scope="row"><bdi dir="ltr">{row.code}</bdi> — <bdi>{invName(row, locale)}</bdi></th>
            <MvCells a={row.totals} unit={row.unitCode ?? undefined} mixed={row.unitCode == null} />
          </tr>)}
        </tbody>
      </table>
    </TableViewport>
  </>;
}

export function StockBalancesPage() {
  const { t, locale } = useI18n();
  const { format } = useDisplayFormat();
  const tRef = useRef(t);
  tRef.current = t;
  const auth = useAuth();
  const [warehouses, setWarehouses] = useState<StockWarehouseRef[] | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [tab, setTab] = useState("balances");
  // balances tab
  const [search, setSearch] = useState("");
  const cols = useColumnVisibility("stock.balances", BAL_COLUMNS);
  const [warehouse, setWarehouse] = useState("");
  const [asOf, setAsOf] = useState("");
  const [zero, setZero] = useState(false);
  const [offset, setOffset] = useState(0);
  const [page, setPage] = useState<StockBalancePage | null>(null);
  const [balError, setBalError] = useState<string | null>(null);
  // movement tab (RR-1): the report is run explicitly, so a half-typed range never queries the server
  const mvFromDef = useDateDefault((d) => setMvFrom(monthStartOf(d)));
  const mvToDef = useDateDefault((d) => setMvTo(d));
  const [mvFrom, setMvFrom] = useState(monthStartOf(mvToDef.today));
  const [mvTo, setMvTo] = useState(mvToDef.today);
  const [mvWh, setMvWh] = useState("");
  const [mvSearch, setMvSearch] = useState("");
  const [mvZero, setMvZero] = useState(false);
  const [mvScope, setMvScope] = useState("detail");
  const [mvOffset, setMvOffset] = useState(0);
  const [mv, setMv] = useState<StockMovementPage | null>(null);
  const [mvError, setMvError] = useState<string | null>(null);
  // ledger tab
  const [itemTerm, setItemTerm] = useState("");
  const [itemResults, setItemResults] = useState<StockBalanceItem[]>([]);
  const [item, setItem] = useState<StockBalanceItem | null>(null);
  const [ledgerWh, setLedgerWh] = useState("");
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");
  const [ledger, setLedger] = useState<StockLedgerPage | null>(null);
  const [ledgerError, setLedgerError] = useState<string | null>(null);
  // reconciliation tab
  const recDef = useDateDefault((d) => setRecDate(d));
  const [recDate, setRecDate] = useState(recDef.today);
  const [rec, setRec] = useState<StockReconciliation | null>(null);
  const [recError, setRecError] = useState<string | null>(null);

  const loadRefs = useCallback(async () => {
    try { setWarehouses((await auth.api.listStockBalanceWarehouses()).warehouses); setLoadError(null); }
    catch (e) { if (!auth.handleError(e)) setLoadError(errorText(tRef.current, e, "stockbal.error.")); }
  }, [auth.api, auth.handleError]);
  useEffect(() => { void loadRefs(); }, [loadRefs]);

  const loadBalances = useCallback(async () => {
    try {
      setPage(await auth.api.listStockBalances({ search: search.trim() || undefined, warehouseId: warehouse || undefined, asOf: asOf || undefined, includeZero: zero, offset, limit: PAGE }));
      setBalError(null);
    } catch (e) { if (!auth.handleError(e)) setBalError(errorText(tRef.current, e, "stockbal.error.")); }
  }, [auth.api, auth.handleError, search, warehouse, asOf, zero, offset]);
  useEffect(() => { const h = setTimeout(() => void loadBalances(), 250); return () => clearTimeout(h); }, [loadBalances]);

  useEffect(() => {
    if (!itemTerm.trim()) { setItemResults([]); return; }
    const h = setTimeout(() => { void auth.api.searchStockBalanceItems(itemTerm.trim()).then((r) => setItemResults(r.items)).catch(() => setItemResults([])); }, 250);
    return () => clearTimeout(h);
  }, [itemTerm, auth.api]);

  const mvRangeOk = Boolean(mvFrom) && Boolean(mvTo) && mvFrom <= mvTo;
  /** The filters of the report ON SCREEN: Previous and Next page through exactly these, never through filters edited since; a response that is no longer the latest request is dropped. */
  const mvApplied = useRef<{ from: string; to: string; warehouseId?: string; search?: string; includeZero: boolean } | null>(null);
  const mvTicket = useRef(0);
  const mvShown = useRef<typeof mvApplied.current>(null);      // the filters of the report that is ON SCREEN (what an export must contain)
  const [mvLoading, setMvLoading] = useState(false);
  async function runMovement(offsetOverride: number, fresh: boolean) {
    if (fresh) {
      if (!mvRangeOk) { mvTicket.current++; mvShown.current = null; setMvLoading(false); setMv(null); setMvError(tRef.current("stockbal.mv.range_invalid")); return; }
      mvApplied.current = { from: mvFrom, to: mvTo, warehouseId: mvWh || undefined, search: mvSearch.trim() || undefined, includeZero: mvZero };
    }
    const f = mvApplied.current;
    if (!f) return;
    const ticket = ++mvTicket.current;
    setMvLoading(true);
    try {
      const r = await auth.api.getStockMovement({ ...f, offset: offsetOverride, limit: PAGE });
      if (ticket !== mvTicket.current) return;
      mvShown.current = f; setMv(r); setMvOffset(offsetOverride); setMvError(null); setMvLoading(false);
    } catch (e) { if (ticket !== mvTicket.current) return; mvShown.current = null; setMvLoading(false); setMv(null); if (!auth.handleError(e)) setMvError(errorText(tRef.current, e, "stockbal.error.")); }
  }
  // export (Phase 3.8E): the applied filters of the report on screen, never the half-typed ones; the button exists only for a holder of the separate export permission and the server checks it again
  const canExport = auth.canAny("company.stockbalance.export");
  const [exporting, setExporting] = useState(false);
  async function exportMovement(format: ReportFormat) {
    const f = mvShown.current;
    if (!f || exporting || mvLoading) return;
    setExporting(true);
    try {
      const blob = await auth.api.exportStockMovement({ ...f, lang: contentLanguageOf(locale) === "ar" ? "ar" : "en" }, format);
      saveBlob(blob, `stock-movement-${f.from}-${f.to}.${format}`);
      setMvError(null);
    } catch (e) { if (!auth.handleError(e)) setMvError(errorText(tRef.current, e, "stockbal.error.")); }
    finally { setExporting(false); }
  }
  async function openLedger(itemId: string, warehouseId: string, code: string, nameAr: string | null, nameEn: string | null, range?: { from: string; to: string }) {
    setItem({ id: itemId, code, nameAr, nameEn }); setLedgerWh(warehouseId); setTab("ledger");
    if (range) { setFrom(range.from); setTo(range.to); }
    await runLedger(itemId, warehouseId, range);
  }
  async function runLedger(itemId: string, warehouseId: string, range?: { from: string; to: string }) {
    try { setLedger(await auth.api.getStockLedger({ itemId, warehouseId, from: (range?.from ?? from) || undefined, to: (range?.to ?? to) || undefined, limit: 200 })); setLedgerError(null); }
    catch (e) { setLedger(null); if (!auth.handleError(e)) setLedgerError(errorText(tRef.current, e, "stockbal.error.")); }
  }
  async function runRec() {
    try { setRec(await auth.api.getStockReconciliation(recDate)); setRecError(null); }
    catch (e) { setRec(null); if (!auth.handleError(e)) setRecError(errorText(tRef.current, e, "stockbal.error.")); }
  }

  const retry = useLoadRetry(loadRefs, !!warehouses && !loadError);
  if (loadError) return <ErrorState title={t("stockbal.title")} message={loadError} {...retry} />;
  if (!warehouses) return <Loading />;

  const mvPager = mv && (
    <div className="toolbar" data-testid="mv-paging">
      <button type="button" disabled={mvLoading || mvOffset === 0} onClick={() => void runMovement(Math.max(0, mvOffset - PAGE), false)}>{t("inv.items.previous")}</button>
      <span aria-live="polite">{t("inv.items.paging", { from: String(mv.total === 0 ? 0 : mvOffset + 1), to: String(mvOffset + mv.rows.length), total: String(mv.total) })}</span>
      <button type="button" disabled={mvLoading || mvOffset + PAGE >= mv.total} onClick={() => void runMovement(mvOffset + PAGE, false)}>{t("inv.items.next")}</button>
    </div>
  );
  const filterSummary = [search.trim(), warehouse ? (() => { const w = warehouses.find((x) => x.id === warehouse); return w ? `${w.code} — ${invName(w, locale)}` : ""; })() : "", asOf ? `${t("stockbal.as_of")} ${asOf}` : "", zero ? t("stockbal.include_zero") : ""].filter(Boolean).join(" · ") || t("inv.filter_all");
  const tabs: TabItem[] = [
    {
      id: "balances", label: t("stockbal.tab.balances"),
      content: (
        <div>
          <CollapsibleFilters persistId="stock.balances" summary={filterSummary}
            defaultCollapsed={!!window.matchMedia?.("(max-height: 42rem)").matches}>
            <div className="field-row">
              <Field id="sb-search" size="L" label={t("stockbal.search")} hint={t("stockbal.search_hint")}>{(aria) => <input {...aria} type="search" value={search} onChange={(e) => { setOffset(0); setSearch(e.target.value); }} autoComplete="off" />}</Field>
              <Field id="sb-wh" size="L" label={t("stock.warehouse")}>
                {(aria) => <select {...aria} value={warehouse} onChange={(e) => { setOffset(0); setWarehouse(e.target.value); }}><option value="">{t("inv.filter_all")}</option>{warehouses.map((w) => <option key={w.id} value={w.id}>{`${w.code} — ${invName(w, locale)}`}</option>)}</select>}
              </Field>
              <Field id="sb-asof" size="S" label={t("stockbal.as_of")} hint={t("stockbal.as_of_hint")}>{(aria) => <FilterDateInput pickerLabel={t("u19adopt.pickDate")} {...aria} value={asOf} onCommit={(v) => { setOffset(0); setAsOf(v); }} />}</Field>
            </div>
            <label className="check"><input type="checkbox" checked={zero} onChange={(e) => { setOffset(0); setZero(e.target.checked); }} /> {t("stockbal.include_zero")}</label>
          </CollapsibleFilters>
          <div className="table-toolbar"><ColumnChooser visibility={cols} labelOf={(k) => t(BAL_COLUMN_LABEL[k] ?? k)} testId="balances-columns" /></div>
          {balError && <Banner kind="error">{balError}</Banner>}
          {!page ? <Loading /> : (
            <>
              <TableViewport label={t("stockbal.tab.balances")}>
                <table className="data-table">
                  <caption className="visually-hidden">{t("stockbal.tab.balances")}</caption>
                  <thead><tr><th scope="col">{t("stock.item")}</th><th scope="col">{t("stock.warehouse")}</th><th scope="col">{t("stockbal.quantity")}</th><th scope="col">{t("stockbal.value")}</th>{cols.isVisible("avg_cost") && <th scope="col">{t("stockbal.avg_cost")}</th>}{cols.isVisible("method") && <th scope="col">{t("stockbal.method")}</th>}<th scope="col">{t("inv.actions")}</th></tr></thead>
                  <tbody>
                    {page.balances.length === 0 && <tr><td colSpan={cols.visibleKeys.length + 1}>{t("stockbal.none")}</td></tr>}
                    {page.balances.map((r) => (
                      <tr key={`${r.itemId}-${r.warehouseId}`} data-testid={`bal-${r.itemCode}-${r.warehouseCode}`}>
                        <td><bdi dir="ltr">{r.itemCode}</bdi> — <bdi>{invName({ code: r.itemCode, nameAr: r.itemNameAr, nameEn: r.itemNameEn }, locale)}</bdi></td>
                        <td><bdi>{wh(r, locale)}</bdi></td>
                        <td className="num"><bdi dir="ltr">{stockQty(r.quantity, format)} {r.baseUnitCode}</bdi></td>
                        <td className="num"><bdi dir="ltr">{stockCost(r.value, format)}</bdi></td>
                        {cols.isVisible("avg_cost") && <td className="num"><bdi dir="ltr">{stockCost(r.averageUnitCost, format)}</bdi></td>}
                        {cols.isVisible("method") && <td>{t(`stockbal.method.${r.method}`)}</td>}
                        <td><RowAction onClick={() => void openLedger(r.itemId, r.warehouseId, r.itemCode, r.itemNameAr, r.itemNameEn)}>{t("stockbal.open_ledger")}</RowAction></td>
                      </tr>
                    ))}
                  </tbody>
                  <tfoot><tr><th scope="row" colSpan={3}>{t("stockbal.total_value")}</th><td className="num" data-testid="total-value"><bdi dir="ltr">{stockCost(page.totalValue, format)}</bdi></td><td colSpan={cols.visibleKeys.length - 3} /></tr></tfoot>
                </table>
              </TableViewport>
              <div className="toolbar" data-testid="paging">
                <button type="button" disabled={offset === 0} onClick={() => setOffset(Math.max(0, offset - PAGE))}>{t("inv.items.previous")}</button>
                <span aria-live="polite">{t("inv.items.paging", { from: String(page.total === 0 ? 0 : offset + 1), to: String(offset + page.balances.length), total: String(page.total) })}</span>
                <button type="button" disabled={offset + PAGE >= page.total} onClick={() => setOffset(offset + PAGE)}>{t("inv.items.next")}</button>
              </div>
            </>
          )}
        </div>
      ),
    },
    {
      id: "movement", label: t("stockbal.tab.movement"),
      content: (
        <div>
          <p className="hint">{t("stockbal.mv.hint")}</p>
          <div className="field-row">
            <Field id="mv-from" size="S" label={t("stock.from")}>{(aria) => <DateInput pickerLabel={t("u19adopt.pickDate")} {...aria} value={mvFrom} onChange={(v) => { mvFromDef.touch(); setMvFrom(v); }} />}</Field>
            <Field id="mv-to" size="S" label={t("stock.to")}>{(aria) => <DateInput pickerLabel={t("u19adopt.pickDate")} {...aria} value={mvTo} onChange={(v) => { mvToDef.touch(); setMvTo(v); }} />}</Field>
            <Field id="mv-wh" size="L" label={t("stock.warehouse")}>
              {(aria) => <select {...aria} value={mvWh} onChange={(e) => setMvWh(e.target.value)}><option value="">{t("inv.filter_all")}</option>{warehouses.map((w) => <option key={w.id} value={w.id}>{`${w.code} — ${invName(w, locale)}`}</option>)}</select>}
            </Field>
            <Field id="mv-search" size="L" label={t("stockbal.search")} hint={t("stockbal.search_hint")}>{(aria) => <input {...aria} type="search" value={mvSearch} onChange={(e) => setMvSearch(e.target.value)} autoComplete="off" />}</Field>
          </div>
          <div className="toolbar">
            <label className="check"><input type="checkbox" checked={mvZero} onChange={(e) => setMvZero(e.target.checked)} /> {t("stockbal.mv.include_zero")}</label>
            <button type="button" className="primary" onClick={() => void runMovement(0, true)}>{t("stockbal.mv.run")}</button>
          </div>
          {mvError && <Banner kind="error" testId="mv-error">{mvError}</Banner>}
          {mv && (
            <>
              {canExport && (
                <div className="toolbar" data-testid="mv-export">
                  {(["csv", "xlsx", "pdf"] as const).map((ext) => <button key={ext} type="button" disabled={exporting || mvLoading} data-testid={`mv-export-${ext}`} onClick={() => void exportMovement(ext)}>{t(`stockbal.mv.export_${ext}`)}</button>)}
                </div>
              )}
              <Tabs value={mvScope} onChange={setMvScope} label={t("stockbal.mv.result_scope")} tabs={[
                { id: "detail", label: t("stockbal.mv.scope.detail"), content: mvScope === "detail" && <>
              <TableViewport label={t("stockbal.tab.movement")}>
                <table className="data-table" data-testid="movement-table">
                  <caption className="visually-hidden">{t("stockbal.tab.movement")}</caption>
                  <thead>
                    <tr>
                      <th scope="col" rowSpan={2}>{t("stock.item")}</th><th scope="col" rowSpan={2}>{t("stock.warehouse")}</th>
                      <MovementMeasures group /><th scope="col" rowSpan={2}><span className="visually-hidden">{t("stockbal.open_ledger")}</span></th>
                    </tr>
                    <tr><MovementMeasures /></tr>
                  </thead>
                  <tbody>
                    {mv.rows.length === 0 && <tr><td colSpan={10}>{t("stockbal.mv.none")}</td></tr>}
                    {mv.rows.map((r) => (
                      <tr key={`${r.itemId}-${r.warehouseId}`} data-testid={`mv-${r.itemCode}-${r.warehouseCode}`}>
                        <td><bdi dir="ltr">{r.itemCode}</bdi> — <bdi>{invName({ code: r.itemCode, nameAr: r.itemNameAr, nameEn: r.itemNameEn }, locale)}</bdi></td>
                        <td><bdi>{wh(r, locale)}</bdi></td>
                        <MvCells a={r.amounts} unit={r.baseUnitCode} />
                        <td><RowAction onClick={() => void openLedger(r.itemId, r.warehouseId, r.itemCode, r.itemNameAr, r.itemNameEn, { from: mv.from, to: mv.to })}>{t("stockbal.open_ledger")}</RowAction></td>
                      </tr>
                    ))}
                  </tbody>
                  <tfoot><tr data-testid="mv-total"><th scope="row" colSpan={2}>{t("stockbal.mv.grand_total")}</th><MvCells a={mv.totals} unit={mv.totalsUnitCode ?? undefined} mixed={mv.totalsUnitCode == null && mv.total > 0} /><td /></tr></tfoot>
                </table>
              </TableViewport>
                  {mv.total > 0 && mv.totalsUnitCode === undefined && <p className="hint" data-testid="mv-unit-unavailable">{t("stockbal.mv.unit_unavailable")}</p>}
                  {mv.total > 0 && mv.totalsUnitCode === null && <p className="hint" data-testid="mv-mixed-hint">{t("stockbal.mv.mixed_hint")}</p>}
                </> },
                { id: "groups", label: t("stockbal.mv.scope.groups"), content: mvScope === "groups" && <MovementSubtotals kind="groups" rows={mv.groups} /> },
                { id: "warehouses", label: t("stockbal.mv.scope.warehouses"), content: mvScope === "warehouses" && <MovementSubtotals kind="warehouses" rows={mv.warehouses} /> },
                { id: "items", label: t("stockbal.mv.scope.items"), content: mvScope === "items" && <MovementSubtotals kind="items" rows={mv.items} /> },
              ]} />
              {(mvScope === "detail" || mvScope === "items") && mvPager}
            </>
          )}
        </div>
      ),
    },
    {
      id: "ledger", label: t("stockbal.tab.ledger"),
      content: (
        <div>
          <p className="hint">{t("stockbal.ledger_hint")}</p>
          <div className="toolbar">
            <div className="field-row">
              <Field id="sl-item" size="L" label={t("stock.find_item")}>{(aria) => <input {...aria} type="search" value={itemTerm} dir="auto" autoComplete="off" onChange={(e) => setItemTerm(e.target.value)} />}</Field>
              {itemResults.length > 0 && (
                <Field id="sl-pick" size="L" label={t("stock.pick_item")}>
                  {(aria) => (<select {...aria} value="" onChange={(e) => { const it = itemResults.find((r) => r.id === e.target.value); if (it) { setItem(it); setItemTerm(""); setItemResults([]); } }}>
                  <option value="">{t("form.select")}</option>{itemResults.map((r) => <option key={r.id} value={r.id}>{r.code} — {invName(r, locale)}</option>)}
                </select>)}
                </Field>
              )}
              <Field id="sl-wh" size="L" label={t("stock.warehouse")}>
                {(aria) => <select {...aria} value={ledgerWh} onChange={(e) => setLedgerWh(e.target.value)}><option value="">{t("form.select")}</option>{warehouses.map((w) => <option key={w.id} value={w.id}>{`${w.code} — ${invName(w, locale)}`}</option>)}</select>}
              </Field>
              <Field id="sl-from" size="S" label={t("stock.from")}>{(aria) => <DateInput pickerLabel={t("u19adopt.pickDate")} {...aria} value={from} onChange={(v) => setFrom(v)} />}</Field>
              <Field id="sl-to" size="S" label={t("stock.to")}>{(aria) => <DateInput pickerLabel={t("u19adopt.pickDate")} {...aria} value={to} onChange={(v) => setTo(v)} />}</Field>
            </div>
            <button type="button" className="primary" disabled={!item || !ledgerWh} onClick={() => item && void runLedger(item.id, ledgerWh)}>{t("stockbal.show_ledger")}</button>
          </div>
          {item && <p data-testid="ledger-item"><bdi dir="ltr">{item.code}</bdi> — <bdi>{invName(item, locale)}</bdi></p>}
          {ledgerError && <Banner kind="error">{ledgerError}</Banner>}
          {ledger && ledger.total > ledger.rows.length && <Banner kind="error" testId="ledger-truncated">{t("stockbal.ledger_truncated", { shown: String(ledger.rows.length), total: String(ledger.total) })}</Banner>}
          {ledger && (
            <TableViewport label={t("stockbal.tab.ledger")}>
              <table className="data-table" data-testid="ledger-table">
                <caption className="visually-hidden">{t("stockbal.tab.ledger")}</caption>
                <thead><tr><th scope="col">{t("stock.date")}</th><th scope="col">{t("stockbal.kind")}</th><th scope="col">{t("stock.number")}</th><th scope="col">{t("stockbal.in")}</th><th scope="col">{t("stockbal.out")}</th><th scope="col">{t("stockbal.amount")}</th><th scope="col">{t("stockbal.quantity_after")}</th><th scope="col">{t("stockbal.value_after")}</th></tr></thead>
                <tbody>
                  <tr data-testid="ledger-opening"><th scope="row" colSpan={6}>{t("stockbal.opening")}</th><td className="num"><bdi dir="ltr">{stockQty(ledger.openingQuantity, format)}</bdi></td><td className="num"><bdi dir="ltr">{stockCost(ledger.openingValue, format)}</bdi></td></tr>
                  {ledger.rows.map((r) => (
                    <tr key={r.seq} data-testid={`ledger-row-${r.seq}`}>
                      <td><bdi dir="ltr">{r.effectiveDate}</bdi></td><td>{t(`stockbal.kind.${r.kind}`)}</td><td><bdi dir="ltr">{r.sourceNumber ?? ""}</bdi></td>
                      <td className="num"><bdi dir="ltr">{r.direction > 0 ? stockQty(r.quantity, format) : ""}</bdi></td><td className="num"><bdi dir="ltr">{r.direction < 0 ? stockQty(r.quantity, format) : ""}</bdi></td>
                      <td className="num"><bdi dir="ltr">{stockCost(r.direction * r.amount, format)}</bdi></td><td className="num"><bdi dir="ltr">{stockQty(r.quantityAfter, format)}</bdi></td><td className="num"><bdi dir="ltr">{stockCost(r.valueAfter, format)}</bdi></td>
                    </tr>
                  ))}
                  <tr data-testid="ledger-closing"><th scope="row" colSpan={6}>{t("stockbal.closing")}</th><td className="num"><bdi dir="ltr">{stockQty(ledger.closingQuantity, format)}</bdi></td><td className="num"><bdi dir="ltr">{stockCost(ledger.closingValue, format)}</bdi></td></tr>
                </tbody>
              </table>
            </TableViewport>
          )}
        </div>
      ),
    },
    {
      id: "reconciliation", label: t("stockbal.tab.reconciliation"),
      content: (
        <div>
          <p className="hint">{t("stockbal.rec_hint")}</p>
          <div className="toolbar">
            <Field id="sr-date" size="S" label={t("stockbal.as_of")}>{(aria) => <DateInput pickerLabel={t("u19adopt.pickDate")} {...aria} value={recDate} onChange={(v) => { recDef.touch(); setRecDate(v); }} />}</Field>
            <button type="button" className="primary" disabled={!recDate} onClick={() => void runRec()}>{t("stockbal.run_reconciliation")}</button>
          </div>
          {recError && <Banner kind="error" testId="rec-error">{recError}</Banner>}
          {rec && (
            <div data-testid="reconciliation">
              <dl className="details">
                <dt>{t("stockbal.costing_value")}</dt><dd><bdi dir="ltr" className="money" data-testid="rec-costing">{stockCost(rec.costingValue, format)}</bdi></dd>
                <dt>{t("stockbal.ledger_value")}</dt><dd><bdi dir="ltr" className="money" data-testid="rec-ledger">{stockCost(rec.ledgerValue, format)}</bdi></dd>
                <dt>{t("stockbal.difference")}</dt><dd><bdi dir="ltr" className="money" data-testid="rec-difference">{stockCost(rec.difference, format)}</bdi></dd>
              </dl>
              <Banner kind={rec.difference === 0 ? "success" : "error"} testId="rec-verdict">{rec.difference === 0 ? t("stockbal.rec_ok") : t("stockbal.rec_difference")}</Banner>
              <TableViewport label={t("stockbal.tab.reconciliation")}>
                <table className="data-table">
                  <caption className="visually-hidden">{t("stockbal.tab.reconciliation")}</caption>
                  <thead><tr><th scope="col">{t("stockbal.account")}</th><th scope="col">{t("stockbal.ledger_value")}</th></tr></thead>
                  <tbody>{rec.accounts.map((a) => <tr key={a.accountId}><td><bdi dir="ltr">{a.code}</bdi> — <bdi>{invName({ code: a.code, nameAr: a.nameAr, nameEn: a.nameEn }, locale)}</bdi></td><td className="num"><bdi dir="ltr">{stockCost(a.ledgerBalance, format)}</bdi></td></tr>)}</tbody>
                </table>
              </TableViewport>
            </div>
          )}
        </div>
      ),
    },
    ...(auth.can("company.stocktracking.view") ? [{
      id: "tracking", label: t("stock.tracking_read.balances"),
      content: <StockTrackingBalances warehouses={warehouses} active={tab === "tracking"} />,
    }] : []),
  ];

  return (
    <section aria-labelledby="page-title" data-testid="stock-balances">
      <PageHeader title={t("stockbal.title")} description={t("stockbal.subtitle")} />
      <Card title={t("stockbal.title")}>
        <Tabs label={t("stockbal.tabs_label")} tabs={tabs} value={tabs.some((item) => item.id === tab) ? tab : "balances"} onChange={setTab} testId="stockbal-tabs" />
      </Card>
    </section>
  );
}
