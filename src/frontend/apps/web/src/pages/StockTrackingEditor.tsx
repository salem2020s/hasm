import type { StockTrackingInput } from "@hasm/api-client";
import { useI18n } from "@hasm/ui";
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
          {kind === "lot" && <label>{t("stock.tracking_editor.lot")}<input type="text" dir="auto" value={row.lotCode} onChange={(e) => change(row.key, "lotCode", e.target.value)} /></label>}
          {kind === "serial" && <label>{t("stock.tracking_editor.serial")}<input type="text" dir="auto" value={row.serial} onChange={(e) => change(row.key, "serial", e.target.value)} /></label>}
          {kind !== "serial" && <label>{t("stock.tracking_editor.quantity")}<input type="text" inputMode="decimal" dir="ltr" value={row.quantity} onChange={(e) => change(row.key, "quantity", e.target.value)} /></label>}
          {(kind === "expiry" || (receipt && hasExpiry)) && <label>{t("stock.tracking_editor.expiry")}<input type="date" dir="ltr" value={row.expiryDate} onChange={(e) => change(row.key, "expiryDate", e.target.value)} /></label>}
          {receipt && kind === "lot" && <label>{t("stock.tracking_editor.manufacture")}<input type="date" dir="ltr" value={row.manufacturingDate} onChange={(e) => change(row.key, "manufacturingDate", e.target.value)} /></label>}
        </div>
        {!readOnly && <button type="button" onClick={() => onChange(rows.filter((r) => r.key !== row.key))} aria-label={t("stock.tracking_editor.remove") + " " + (i + 1)}>{t("stock.tracking_editor.remove")}</button>}
      </fieldset>)}
      {!readOnly && <button type="button" onClick={() => onChange([...rows, trackingEditorRow(newKey())])}>{t("stock.tracking_editor.add")}</button>}
      {!readOnly && kind === "serial" && <div className="fields">
        <label>{t("stock.tracking_editor.paste")}<textarea dir="auto" rows={3} value={paste} onChange={(e) => setPaste(e.target.value)} aria-describedby={id + "-paste"} /></label>
        <p id={id + "-paste"} className="hint">{t("stock.tracking_editor.paste_hint")}</p>
        <button type="button" disabled={!paste.trim()} onClick={addPasted}>{t("stock.tracking_editor.paste_add")}</button>
      </div>}
    </fieldset>
  </section>;
}
