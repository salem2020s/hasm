import type { StockWarehouseRef, TrackingBalancePage, TrackingBalanceRow, TrackingExpiryState, TrackingKind, TrackingSetting, TrackingTracePage } from "@hasm/api-client";
import { DataTable, Pagination, useI18n, usePagination } from "@hasm/ui";
import { FilterDateInput } from "../FilterDateInput";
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
    <TrackingExpirySettings key={auth.companyId} onSaved={() => setRetry((n) => n + 1)} />
    <div className="field-row">
      <Field id="tracking-kind" size="S" label={label("kind")}>{(a) => <select {...a} value={kind} onChange={(e) => setKind(e.target.value as TrackingKind | "")}><option value="">{t("inv.filter_all")}</option>{kinds.map((k) => <option key={k} value={k}>{label(k)}</option>)}</select>}</Field>
      <Field id="tracking-state" size="M" label={label("state")}>{(a) => <select {...a} value={state} onChange={(e) => setState(e.target.value as TrackingExpiryState | "")}><option value="">{t("inv.filter_all")}</option>{states.map((s) => <option key={s} value={s}>{label(s)}</option>)}</select>}</Field>
      <Field id="tracking-warehouse" size="M" label={t("stock.warehouse")}>{(a) => <select {...a} value={warehouseId} onChange={(e) => setWarehouseId(e.target.value)}><option value="">{t("inv.filter_all")}</option>{warehouses.map((w) => <option key={w.id} value={w.id}>{w.code} — {invName(w, locale)}</option>)}</select>}</Field>
      <Field id="tracking-date" size="S" label={label("operative_date")}>{(a) => <FilterDateInput pickerLabel={t("u19adopt.pickDate")} {...a} value={asOf} onCommit={(v) => setAsOf(v)} />}</Field>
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
        <td className="nowrap"><bdi dir="auto">{row.itemCode}</bdi></td><td className="nowrap"><bdi dir="auto">{row.warehouseCode}</bdi></td>
        <td>{label(row.kind)}</td><td className="nowrap"><bdi dir="auto">{row.lotCode ?? row.serial ?? "—"}</bdi></td>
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


/** Settings are revision-checked by the server. Never retry a write with a
 * newly fetched revision automatically: the operator must review it first. */
function TrackingExpirySettings({ onSaved }: { onSaved: () => void }) {
  const { t } = useI18n();
  const { api, can, handleError } = useAuth();
  const editable = can("company.stocktracking.configure");
  const [setting, setSetting] = useState<TrackingSetting | null>(null);
  const [draft, setDraft] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [reload, setReload] = useState(0);
  const [saved, setSaved] = useState(false);
  const live = useRef(false);
  const tRef = useRef(t);
  tRef.current = t;
  useEffect(() => {
    live.current = true;
    return () => { live.current = false; };
  }, []);
  useEffect(() => {
    let current = true;
    setSetting(null); setError(null); setSaved(false);
    void api.getStockTrackingSettings().then((value) => {
      if (current) { setSetting(value); setDraft(String(value.expiringSoonDays)); }
    }).catch((e) => {
      if (current && !handleError(e)) setError(errorText(tRef.current, e, "stock.error."));
    });
    return () => { current = false; };
  }, [api, handleError, reload]);
  const valid = /^\d+$/.test(draft) && Number(draft) <= 365;
  async function save() {
    if (!editable || !setting || !valid || busy || error || Number(draft) === setting.expiringSoonDays) return;
    setBusy(true); setSaved(false);
    try {
      const value = await api.updateStockTrackingSettings(Number(draft), setting.revision);
      if (!live.current) return;
      setSetting(value); setDraft(String(value.expiringSoonDays)); onSaved(); setSaved(true);
    } catch (e) {
      if (live.current && !handleError(e)) setError(errorText(tRef.current, e, "stock.error."));
    } finally { if (live.current) setBusy(false); }
  }
  return <section data-testid="tracking-expiry-settings">
    <h3>{t(prefix + "settings")}</h3>
    {error && <Banner kind="error">{error} <button type="button" disabled={busy} onClick={() => setReload((n) => n + 1)}>{t(prefix + "reload_settings")}</button></Banner>}
    {!setting && !error && <Loading />}
    {setting && <>
      <div className="field-row">
        <Field id="tracking-expiry-window" size="S" label={t(prefix + "window")}>{(a) => <input {...a} type="number" min={0} max={365} step={1} dir="ltr" value={draft} readOnly={!editable} disabled={busy} onChange={(e) => { setDraft(e.target.value); setSaved(false); }} />}</Field>
        {editable && <button type="button" disabled={busy || !!error || !valid || Number(draft) === setting.expiringSoonDays} onClick={() => void save()}>{t(prefix + "save_settings")}</button>}
      </div>
      <p className="hint">{t(prefix + "window_hint")}</p>
      {saved && <Banner kind="success">{t(prefix + "settings_saved")}</Banner>}
    </>}
  </section>;
}
