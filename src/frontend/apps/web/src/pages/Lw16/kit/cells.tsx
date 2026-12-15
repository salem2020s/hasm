import type { ReactNode } from "react";
import { localName } from "../../../ledgerCommon";

/** Exact values come from the server as strings (decimals, dates, ids): they are shown as given, never re-rounded or re-parsed, always left-to-right inside an RTL page. */
export const ltr = (value: string | number | null | undefined): ReactNode => <bdi dir="ltr">{value === null || value === undefined || value === "" ? "—" : value}</bdi>;

/**
 * A master-data reference (party, item, branch, account...) whose row contract carries NO authorized label: never the raw id, a safe localized "name not available" text. Absent stays "—".
 * Cloud contract gap: the row DTOs need an authorized display label (code/name) per reference; until then the label cannot be shown.
 */
export const entityRef = (t: (key: string) => string, id: string | null | undefined): ReactNode => (id === null || id === undefined || id === "" ? "—" : <bdi>{t("lwb1.entity.unresolved")}</bdi>);

/** User text (names, notes, references) keeps its own direction. */
export const txt = (value: string | null | undefined): ReactNode => <bdi>{value === null || value === undefined || value === "" ? "—" : value}</bdi>;

/** The content-language name of a record with `nameAr` and `nameEn` (the shared rule of ledgerCommon: no language is compared with a literal here). */
export const localized = (nameAr: string | null | undefined, nameEn: string | null | undefined, locale: string): string => localName({ nameAr: nameAr ?? null, nameEn: nameEn ?? null }, locale);

export const yesNo = (t: (key: string) => string, value: boolean | null | undefined): string => (value === null || value === undefined ? "—" : t(value ? "lwb1.yes" : "lwb1.no"));

/** A closed vocabulary value (a state, a kind) as its translated label; an unknown value is shown as the raw code, never hidden. */
export const vocab = (t: (key: string) => string, prefix: string, value: string | null | undefined): string => {
  if (!value) return "—";
  const key = `${prefix}${value}`;
  const text = t(key);
  return text === key ? value : text;
};
