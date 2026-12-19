import type { StockTrackingInput } from "@hasm/api-client";
import { Field, useI18n, DateInput } from "@hasm/ui";
import { useId, useRef, useState } from "react";
import { parseDecimalInput } from "../numberInput";

export type TrackingEditorKind = "lot" | "serial" | "expiry";
export interface TrackingEditorRow {
  key: number;
  lotCode: string;
  serial: string;
  quantity: string;
  expiryDate: string;
  manufacturingDate: string;
}

export interface TrackingEditorProps {
  kind: TrackingEditorKind;
  receipt: boolean;
  hasExpiry: boolean;
  rows: readonly TrackingEditorRow[];
  onChange: (rows: TrackingEditorRow[]) => void;
  readOnly?: boolean;
}

/** Preserve user-entered text until serialization. No allocation, quantity
 * reconciliation, uniqueness, expiry evaluation or posting rule lives here.
 * The server remains authoritative for all tracking details. */
export function trackingEditorRow(key: number, input?: StockTrackingInput): TrackingEditorRow {
  return {
    key, lotCode: input?.lotCode ?? "", serial: input?.serial ?? "",
    quantity: input?.baseQuantity == null ? "" : String(input.baseQuantity),
    expiryDate: input?.expiryDate ?? "", manufacturingDate: input?.manufacturingDate ?? "",
  };
}

/** Mirror the request DTO without guessing or rounding invalid numeric text.
 * Null indicates a locally unrepresentable input, not a server validation result. */
export function trackingEditorInputs(rows: readonly TrackingEditorRow[], kind: TrackingEditorKind, receipt: boolean, hasExpiry: boolean): StockTrackingInput[] | null {
  const result: StockTrackingInput[] = [];
  for (const row of rows) {
    const dates = receipt ? {
      ...(hasExpiry && row.expiryDate ? { expiryDate: row.expiryDate } : {}),
      ...(kind === "lot" && row.manufacturingDate ? { manufacturingDate: row.manufacturingDate } : {}),
    } : {};
    if (kind === "serial") {
      if (!row.serial.trim()) return null;
      result.push({ serial: row.serial, ...dates });
      continue;
    }
    const quantity = parseDecimalInput(row.quantity);
    if (!Number.isFinite(quantity)) return null;
    if (kind === "expiry") {
      if (!row.expiryDate) return null;
      result.push({ expiryDate: row.expiryDate, baseQuantity: quantity });
    } else {
      if (!row.lotCode.trim()) return null;
      result.push({ lotCode: row.lotCode, baseQuantity: quantity, ...dates });
    }
  }
  return result;
}

/** Controlled editor; the containing stock document owns the draft and dialog
 * lifecycle. Identifiers remain plain text, including pasted barcode values. */
export function StockTrackingEditor({ kind, receipt, hasExpiry, rows, onChange, readOnly = false }: TrackingEditorProps) {
  const { t } = useI18n();
  const id = useId();
  const [paste, setPaste] = useState("");
  const next = useRef(0);
  const newKey = () => {
    next.current = Math.max(next.current, ...rows.map((r) => r.key), 0) + 1;
    return next.current;
  };
  const change = (key: number, field: Exclude<keyof TrackingEditorRow, "key">, value: string) =>
    onChange(rows.map((r) => r.key === key ? { ...r, [field]: value } : r));
  const addPasted = () => {
    const serials = paste.split(/\r?\n/).filter((line) => line.trim().length > 0);
    if (!serials.length) return;
    onChange([...rows, ...serials.map((serial) => ({ ...trackingEditorRow(newKey()), serial }))]);
    setPaste("");
  };
  return <section aria-labelledby={id} data-testid="stock-tracking-editor">
    <h3 id={id}>{t("stock.tracking_editor.title")}</h3>
    <p className="hint">{t("stock.tracking_editor.hint")}</p>
    {!rows.length && <p>{t("stock.tracking_editor.empty")}</p>}
    <fieldset disabled={readOnly} className="fields">
      {rows.map((row, i) => <fieldset className="fields" key={row.key} data-testid="stock-tracking-row">
        <legend>{t("stock.tracking_editor.title")} <bdi>{i + 1}</bdi></legend>
        <div className="field-row">
          {kind === "lot" && <Field id={`${id}-1-${row.key}`} size="M" label={t("stock.tracking_editor.lot")}>{(aria) => <input {...aria} type="text" dir="auto" value={row.lotCode} onChange={(e) => change(row.key, "lotCode", e.target.value)} />}</Field>}
          {kind === "serial" && <Field id={`${id}-2-${row.key}`} size="M" label={t("stock.tracking_editor.serial")}>{(aria) => <input {...aria} type="text" dir="auto" value={row.serial} onChange={(e) => change(row.key, "serial", e.target.value)} />}</Field>}
          {kind !== "serial" && <Field id={`${id}-3-${row.key}`} size="S" label={t("stock.tracking_editor.quantity")}>{(aria) => <input {...aria} type="text" inputMode="decimal" dir="ltr" value={row.quantity} onChange={(e) => change(row.key, "quantity", e.target.value)} />}</Field>}
          {(kind === "expiry" || (receipt && hasExpiry)) && <Field id={`${id}-4-${row.key}`} size="S" label={t("stock.tracking_editor.expiry")}>{(aria) => <DateInput pickerLabel={readOnly ? undefined : t("u19adopt.pickDate")} {...aria} value={row.expiryDate} onChange={(v) => change(row.key, "expiryDate", v)} />}</Field>}
          {receipt && kind === "lot" && <Field id={`${id}-5-${row.key}`} size="S" label={t("stock.tracking_editor.manufacture")}>{(aria) => <DateInput pickerLabel={readOnly ? undefined : t("u19adopt.pickDate")} {...aria} value={row.manufacturingDate} onChange={(v) => change(row.key, "manufacturingDate", v)} />}</Field>}
        </div>
        {!readOnly && <div className="actions"><button type="button" onClick={() => onChange(rows.filter((r) => r.key !== row.key))} aria-label={t("stock.tracking_editor.remove") + " " + (i + 1)}>{t("stock.tracking_editor.remove")}</button></div>}
      </fieldset>)}
      {!readOnly && <div className="actions"><button type="button" onClick={() => onChange([...rows, trackingEditorRow(newKey())])}>{t("stock.tracking_editor.add")}</button></div>}
      {!readOnly && kind === "serial" && <div className="fields">
        <Field id={`${id}-paste-input`} size="L" label={t("stock.tracking_editor.paste")}>{(aria) => <textarea {...aria} dir="auto" rows={3} value={paste} onChange={(e) => setPaste(e.target.value)} aria-describedby={id + "-paste"} />}</Field>
        <p id={id + "-paste"} className="hint">{t("stock.tracking_editor.paste_hint")}</p>
        <div className="actions"><button type="button" disabled={!paste.trim()} onClick={addPasted}>{t("stock.tracking_editor.paste_add")}</button></div>
      </div>}
    </fieldset>
  </section>;
}
