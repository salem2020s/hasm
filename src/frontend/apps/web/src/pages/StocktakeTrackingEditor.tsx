import type { StockItemRef, StocktakeTrackingInput, StocktakeTrackingDetail } from "@hasm/api-client";
import { Field, useI18n, DateInput } from "@hasm/ui";
import { useId, useRef } from "react";
import { parseDecimalInput, parsePositiveDecimal } from "../numberInput";

export type CountKind = "lot" | "serial" | "expiry";
export const countKind = (item: StockItemRef): CountKind | null => item.isSerial ? "serial" : item.isLot ? "lot" : item.hasExpiry ? "expiry" : null;
export interface CountRow {
  key: number; lotId: string | null; serialId: string | null; code: string;
  expiry: string; manufacture: string; quantity: string;
  book: number | null; variance: number | null;
}
export function countRow(key: number, detail?: StocktakeTrackingDetail): CountRow {
  return { key, lotId: detail?.lotId ?? null, serialId: detail?.serialId ?? null,
    code: detail?.lotCode ?? detail?.serial ?? "", expiry: detail?.expiryDate ?? "", manufacture: detail?.manufacturingDate ?? "",
    quantity: detail ? String(detail.countedQuantity) : "", book: detail?.bookQuantity ?? null, variance: detail?.variance ?? null };
}
/** Registered rows retain their server identity and never restate dates. New
 * expiry-only rows use the date as lot code per CQ-8. Server derives totals. */
export function countInputs(rows: readonly CountRow[], kind: CountKind, hasExpiry: boolean): StocktakeTrackingInput[] | null {
  const result: StocktakeTrackingInput[] = [];
  for (const r of rows) {
    const q = parseDecimalInput(r.quantity) === 0 ? 0 : parsePositiveDecimal(r.quantity);
    if (!r.quantity.trim() || !Number.isFinite(q) || q < 0 || (kind === "serial" && q !== 0 && q !== 1)) return null;
    if (r.lotId) { result.push({ lotId: r.lotId, countedQuantity: q }); continue; }
    if (r.serialId) { result.push({ serialId: r.serialId, countedQuantity: q }); continue; }
    if (!(kind === "expiry" ? r.expiry : r.code).trim()) return null;
    result.push({ ...(kind === "serial" ? { serial: r.code } : { lotCode: kind === "expiry" ? r.expiry : r.code }),
      ...(hasExpiry && r.expiry ? { expiryDate: r.expiry } : {}), ...(kind === "lot" && r.manufacture ? { manufacturingDate: r.manufacture } : {}), countedQuantity: q });
  }
  return result;
}
export function StocktakeTrackingEditor({ kind, hasExpiry, rows, onChange, readOnly }: { kind: CountKind; hasExpiry: boolean; rows: CountRow[]; onChange: (rows: CountRow[]) => void; readOnly: boolean }) {
  const { t } = useI18n();
  const id = useId();
  const next = useRef(0);
  const set = (key: number, patch: Partial<CountRow>) => onChange(rows.map(r => r.key === key ? { ...r, ...patch, book: null, variance: null } : r));
  const add = () => { next.current = Math.max(next.current, ...rows.map(r => r.key), 0) + 1; onChange([...rows, countRow(next.current)]); };
  return <section aria-labelledby={id} data-testid="stocktake-tracking-editor">
    <h3 id={id}>{t("stock.tracking_editor.title")}</h3>
    {!rows.length && <p>{t("stock.tracking_editor.empty")}</p>}
    {rows.map((r, i) => <fieldset key={r.key} className="fields" disabled={readOnly}>
      <legend>{t("stock.tracking_editor.title")} <bdi>{i + 1}</bdi></legend>
      <div className="field-row">
        {kind !== "expiry" && <Field id={`${id}-1-${r.key}`} size="M" label={(kind === "serial" ? t("stock.tracking_editor.serial") : t("stock.tracking_editor.lot"))}>{(aria) => <input {...aria} dir="auto" value={r.code} readOnly={!!(r.lotId || r.serialId)} onChange={e => set(r.key, { code: e.target.value })} />}</Field>}
        {(kind === "expiry" || hasExpiry) && <Field id={`${id}-2-${r.key}`} size="S" label={t("stock.tracking_editor.expiry")}>{(aria) => <DateInput pickerLabel={readOnly ? undefined : t("u19adopt.pickDate")} {...aria} value={r.expiry} readOnly={!!(r.lotId || r.serialId)} onChange={(v) => set(r.key, { expiry: v })} />}</Field>}
        {kind === "lot" && <Field id={`${id}-3-${r.key}`} size="S" label={t("stock.tracking_editor.manufacture")}>{(aria) => <DateInput pickerLabel={readOnly ? undefined : t("u19adopt.pickDate")} {...aria} value={r.manufacture} readOnly={!!r.lotId} onChange={(v) => set(r.key, { manufacture: v })} />}</Field>}
        <Field id={`${id}-4-${r.key}`} size="S" label={t("stk.counted_base")}>{(aria) => <input {...aria} dir="ltr" inputMode="decimal" value={r.quantity} onChange={e => set(r.key, { quantity: e.target.value })} />}</Field>
        <span>{t("stk.book")}: <bdi>{r.book ?? "—"}</bdi></span><span>{t("stk.variance")}: <bdi>{r.variance ?? "—"}</bdi></span>
      </div>
      {!readOnly && <div className="actions"><button type="button" onClick={() => onChange(rows.filter(x => x.key !== r.key))}>{t("stock.tracking_editor.remove")} {i + 1}</button></div>}
    </fieldset>)}
    {!readOnly && <div className="actions"><button type="button" onClick={add}>{t("stock.tracking_editor.add")}</button></div>}
  </section>;
}
