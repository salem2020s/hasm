import { Combobox, SearchPicker, useI18n, type ComboboxOption } from "@hasm/ui";
import { createContext, useContext, useEffect, useState } from "react";
import type { EntityKind } from "./reportSpec";

/**
 * QA-L34-M5 (QA-027): record pickers for report filters that used to be raw id text fields. The host (authenticated session) supplies lookups built on the EXISTING api client loaders;
 * a screen rendered without a provider (tests, previews) keeps the plain id field. Short lists (branches, warehouses, cost centres) use the shared searchable `Combobox`; server-paged
 * lists (parties, items) use the shared `SearchPicker` (QA-08 exceptions). Only returned records are selectable; the value sent is always the record id.
 */
export interface PickerRecord { id: string; label: string }
export interface EntityLookups {
  /** Short lists, loaded once. */
  list?: Partial<Record<"branch" | "warehouse" | "costCenter", () => Promise<PickerRecord[]>>>;
  /** Server-paged lists, searched by text; `total` is the full match count. */
  search?: Partial<Record<"party" | "item", (text: string) => Promise<{ items: PickerRecord[]; total: number }>>>;
}
const Ctx = createContext<EntityLookups | null>(null);
export const EntityLookupProvider = Ctx.Provider;
export const useEntityLookups = () => useContext(Ctx);

export function hasLookup(l: EntityLookups | null, kind: EntityKind): boolean {
  return !!l && (kind === "party" || kind === "item" ? !!l.search?.[kind] : !!l.list?.[kind]);
}

export function EntityPicker({ kind, id, label, value, onChange, describedBy, invalid }: { kind: EntityKind; id: string; label: string; value: string; onChange: (v: string) => void; describedBy?: string; invalid?: boolean }) {
  const lookups = useEntityLookups();
  const { t } = useI18n();
  const [options, setOptions] = useState<ComboboxOption[] | null>(null);
  const [failed, setFailed] = useState(false);
  const listLoader = kind === "party" || kind === "item" ? undefined : lookups?.list?.[kind];
  useEffect(() => {
    if (!listLoader) return;
    let live = true;
    listLoader().then((rows) => { if (live) setOptions(rows.map((r) => ({ value: r.id, label: r.label }))); }, () => { if (live) setFailed(true); });
    return () => { live = false; };
  }, [listLoader]);
  const plain = <input id={id} aria-describedby={describedBy} aria-invalid={invalid} aria-label={label} type="text" dir="ltr" maxLength={36} value={value} onChange={(e) => onChange(e.target.value)} />;
  if (kind === "party" || kind === "item") {
    const search = lookups?.search?.[kind];
    if (!search) return null;
    // A refused or failed lookup (a viewer who may run the report but not list parties/items) falls back to the plain id field with a short hint, so a required id can still be entered.
    if (failed) return <>{plain}<small className="hint" data-testid={`${id}-fallback-hint`}>{t("u19rep.picker.id_fallback")}</small></>;
    const guarded = async (text: string) => { try { return await search(text); } catch (err) { setFailed(true); throw err; } };
    return <SearchPicker id={id} label={label} value={value} describedBy={describedBy} invalid={invalid} selectedLabel={value || undefined} onChange={(v) => onChange(v)} getId={(r: PickerRecord) => r.id} getLabel={(r: PickerRecord) => r.label} load={guarded} />;
  }
  // The viewer may run the report but not list this kind (a refused loader): the plain id field stays usable instead of an empty, unusable list.
  if (failed) return <>{plain}<small className="hint" data-testid={`${id}-fallback-hint`}>{t("u19rep.picker.id_fallback")}</small></>;
  return <Combobox id={id} label={label} describedBy={describedBy} invalid={invalid} clearable value={value} options={options ?? []} placeholder={options === null ? t("loading") : t("common.all")} onChange={(v) => onChange(v)} />;
}
