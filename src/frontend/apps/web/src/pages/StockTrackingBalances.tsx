import type { StockWarehouseRef, TrackingBalancePage, TrackingBalanceRow, TrackingExpiryState, TrackingKind, TrackingTracePage } from "@hasm/api-client";
import { DataTable, Pagination, useI18n, usePagination } from "@hasm/ui";
import { useEffect, useRef, useState } from "react";
import { useAuth } from "../auth";
import { Banner, Field, Loading, errorText, requireTotal } from "../components";
import { useDisplayFormat } from "../useDisplayFormat";
import { invName, stockQty } from "./inventoryCommon";

const prefix = "stock.tracking_read.";
const kinds: TrackingKind[] = ["lot", "serial"];
const states: TrackingExpiryState[] = ["valid", "expiring_soon", "expired"];

type ReadState<T> = { page: T | null; error: string | null; loading: boolean };
const initial = <T,>(): ReadState<T> => ({ page: null, error: null, loading: true });

/** The read-side uses only the privileged company tracking contract. In
 * particular, expiry state and total are returned by the server, not derived
 * from local dates or from a partially loaded page. */
export function StockTrackingBalances({ warehouses, active }: { warehouses: StockWarehouseRef[]; active: boolean }) {
  const { t, locale } = useI18n();
  const auth = useAuth();
  const { format } = useDisplayFormat();
  const [kind, setKind] = useState<TrackingKind | "">("");
  const [state, setState] = useState<TrackingExpiryState | "">("");
  const [warehouseId, setWarehouseId] = useState("");
  const [asOf, setAsOf] = useState("");
  const [retry, setRetry] = useState(0);
  const [trace, setTrace] = useState<TrackingBalanceRow | null>(null);
  const pager = usePagination([kind, state, warehouseId, asOf]);
  const [result, setResult] = useState<ReadState<TrackingBalancePage>>(initial);
  const tRef = useRef(t);
  tRef.current = t;
  const label = (name: string) => t(prefix + name);
  const canView = auth.can("company.stocktracking.view");

  useEffect(() => {
    let live = true;
    setResult(initial());
    if (!canView || !active) return () => { live = false; };
    void auth.api.listStockTrackingBalances({
      kind: kind || undefined, state: state || undefined,
      warehouseId: warehouseId || undefined, asOf: asOf || undefined,
      skip: pager.offset, take: pager.limit,
    }).then((page) => {
      if (!live) return;
      requireTotal(page.total);
      setResult({ page, error: null, loading: false });
    }).catch((e) => {
      if (!live) return;
      if (!auth.handleError(e)) setResult({ page: null, error: errorText(tRef.current, e, "stock.error."), loading: false });
    });
    return () => { live = false; };
  }, [auth.api, auth.handleError, auth.companyId, canView, active, kind, state, warehouseId, asOf, pager.offset, pager.limit, retry]);

  if (!canView || !active) return null;
  if (trace) return <StockTrackingTrace key={JSON.stringify([trace.kind, trace.itemId, trace.lotCode, trace.serial])} row={trace} onBack={() => setTrace(null)} />;
  const page = result.page;
  return <section data-testid="stock-tracking-balances">
    <div className="field-row">
      <Field id="tracking-kind" size="S" label={label("kind")}>{(a) => <select {...a} value={kind} onChange={(e) => setKind(e.target.value as TrackingKind | "")}><option value="">{t("inv.filter_all")}</option>{kinds.map((k) => <option key={k} value={k}>{label(k)}</option>)}</select>}</Field>
      <Field id="tracking-state" size="M" label={label("state")}>{(a) => <select {...a} value={state} onChange={(e) => setState(e.target.value as TrackingExpiryState | "")}><option value="">{t("inv.filter_all")}</option>{states.map((s) => <option key={s} value={s}>{label(s)}</option>)}</select>}</Field>
      <Field id="tracking-warehouse" size="M" label={t("stock.warehouse")}>{(a) => <select {...a} value={warehouseId} onChange={(e) => setWarehouseId(e.target.value)}><option value="">{t("inv.filter_all")}</option>{warehouses.map((w) => <option key={w.id} value={w.id}>{w.code} — {invName(w, locale)}</option>)}</select>}</Field>
      <Field id="tracking-date" size="S" label={label("operative_date")}>{(a) => <input {...a} type="date" dir="ltr" value={asOf} onChange={(e) => setAsOf(e.target.value)} />}</Field>
    </div>
    {result.loading && <Loading />}
    {result.error && <Banner kind="error">{result.error} <button type="button" onClick={() => setRetry((n) => n + 1)}>{label("retry")}</button></Banner>}
    {page && <>
      <p className="hint">{label("operative_date")}: <bdi dir="ltr">{page.operativeDate}</bdi> · {label("window")}: <bdi>{page.expiringSoonDays}</bdi></p>
      {!page.items.length ? <p>{label("empty")}</p> : <DataTable label={label("balances")} density="compact" columns={[
        { key: "item", header: t("stock.item") }, { key: "warehouse", header: t("stock.warehouse") },
        { key: "kind", header: label("kind") }, { key: "identifier", header: label("identifier") },
        { key: "quantity", header: t("stock.base_quantity") }, { key: "expiry", header: label("expiry") },
        { key: "state", header: label("state") }, { key: "actions", header: t("inv.actions") },
      ]}>{page.items.map((row) => <tr key={JSON.stringify([row.kind, row.itemId, row.warehouseId, row.lotCode, row.serial])}>
        <td><bdi>{row.itemCode}</bdi></td><td><bdi>{row.warehouseCode}</bdi></td>
        <td>{label(row.kind)}</td><td><bdi>{row.lotCode ?? row.serial ?? "—"}</bdi></td>
        <td className="num"><bdi dir="ltr">{stockQty(row.quantity, format)}</bdi></td>
        <td><bdi dir="ltr">{row.expiresOn ?? "—"}</bdi>{row.expiryCorrected && <div className="hint">{label("corrected")} · {label("registered_expiry")}: <bdi dir="ltr">{row.registeredExpiresOn ?? "—"}</bdi></div>}</td>
        <td>{label(row.state)}</td>
        <td><button type="button" disabled={row.kind === "lot" ? !row.lotCode : !row.serial} onClick={() => setTrace(row)}>{label("trace")}</button></td>
      </tr>)}</DataTable>}
      <Pagination pager={pager} total={page.total} testId="tracking-balances-paging" />
    </>}
  </section>;
}

function StockTrackingTrace({ row, onBack }: { row: TrackingBalanceRow; onBack: () => void }) {
  const { t } = useI18n();
  const auth = useAuth();
  const { format } = useDisplayFormat();
  const pager = usePagination([]);
  const [retry, setRetry] = useState(0);
  const [result, setResult] = useState<ReadState<TrackingTracePage>>(initial);
  const tRef = useRef(t);
  tRef.current = t;
  const label = (name: string) => t(prefix + name);

  useEffect(() => {
    let live = true;
    setResult(initial());
    const q = { itemId: row.itemId, skip: pager.offset, take: pager.limit };
    const request = row.kind === "lot"
      ? auth.api.getStockTrackingLotTrace({ ...q, lotCode: row.lotCode! })
      : auth.api.getStockTrackingSerialTrace({ ...q, serial: row.serial! });
    void request.then((page) => {
      if (!live) return;
      requireTotal(page.total);
      setResult({ page, error: null, loading: false });
    }).catch((e) => {
      if (live && !auth.handleError(e)) setResult({ page: null, error: errorText(tRef.current, e, "stock.error."), loading: false });
    });
    return () => { live = false; };
  }, [auth.api, auth.handleError, auth.companyId, row, pager.offset, pager.limit, retry]);

  const page = result.page;
  return <section data-testid="stock-tracking-trace">
    <button type="button" onClick={onBack}>{label("back")}</button>
    <h3>{label("trace")} — <bdi>{row.itemCode} / {row.lotCode ?? row.serial}</bdi></h3>
    {result.loading && <Loading />}
    {result.error && <Banner kind="error">{result.error} <button type="button" onClick={() => setRetry((n) => n + 1)}>{label("retry")}</button></Banner>}
    {page && <>
      <dl className="details">
        <dt>{label("manufactured")}</dt><dd><bdi dir="ltr">{page.subject.manufacturedOn ?? "—"}</bdi></dd>
        <dt>{label("expiry")}</dt><dd><bdi dir="ltr">{page.subject.expiresOn ?? "—"}</bdi></dd>
        {page.subject.expiryCorrected && <><dt>{label("registered_expiry")}</dt><dd><bdi dir="ltr">{page.subject.registeredExpiresOn ?? "—"}</bdi></dd></>}
      </dl>
      <DataTable label={label("trace")} density="compact" columns={[
        { key: "date", header: label("effective") }, { key: "source", header: t("stock.number") },
        { key: "warehouse", header: t("stock.warehouse") }, { key: "direction", header: label("direction") },
        { key: "quantity", header: t("stock.base_quantity") }, { key: "status", header: t("stock.status") },
      ]}>{page.items.map((movement) => <tr key={movement.entryId}>
        <td><bdi dir="ltr">{movement.effectiveDate}</bdi></td>
        <td>{label(movement.sourceKind)} <bdi>{movement.sourceNumber ?? movement.sourceId}</bdi>{movement.lineNo != null && <> / <bdi>{movement.lineNo}</bdi></>}</td>
        <td><bdi>{movement.warehouseCode}</bdi></td><td>{label(movement.direction)}</td>
        <td className="num"><bdi dir="ltr">{stockQty(movement.quantity, format)}</bdi></td>
        <td>{[movement.isReversal && label("reversal"), movement.sourceReversed && label("source_reversed")].filter(Boolean).join(" · ") || "—"}</td>
      </tr>)}</DataTable>
      <Pagination pager={pager} total={page.total} testId="tracking-trace-paging" />
    </>}
  </section>;
}
