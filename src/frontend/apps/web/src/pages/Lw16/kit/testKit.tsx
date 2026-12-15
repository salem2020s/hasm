import { ApiError } from "@hasm/api-client";
import { I18nProvider, type Catalog } from "@hasm/ui";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { ReactElement } from "react";
import { vi } from "vitest";
import { catalog as baseCatalog } from "../../../messages";
import { lwb1Ar, lwb1En } from "./catalog";
import type { EntityLookup, EntityOption, ReportTransport } from "./reportSpec";

/** The application catalog plus the LW-M16 catalogs (Cloud merges them into messages.ts; tests merge them here without touching the shared object). */
export const lwb1Catalog: Catalog = { ar: { ...baseCatalog.ar, ...lwb1Ar }, en: { ...baseCatalog.en, ...lwb1En } };

export function renderLw16(ui: ReactElement, locale: "ar" | "en" = "en") {
  localStorage.setItem("hasm.locale", locale);
  return render(<I18nProvider catalog={lwb1Catalog} defaultLocale={locale}>{ui}</I18nProvider>);
}

export const apiError = (status: number, code: string, fields?: { field: string; code: string }[]) => new ApiError(status, code, fields ? { fields } : {});

export type FakeTransport = ReportTransport & { getJson: ReturnType<typeof vi.fn>; download: ReturnType<typeof vi.fn> };

/** A fake transport: `getJson` answers by the route path (first matching prefix) or rejects with the given error. */
export function fakeTransport(answer: (path: string) => unknown): FakeTransport {
  return {
    getJson: vi.fn(async (path: string) => { const a = answer(path); if (a instanceof Error) throw a; return a; }),
    download: vi.fn(async () => new Blob(["x"], { type: "text/csv" })),
  } as unknown as FakeTransport;
}

export type FakeLookup = EntityLookup & { search: ReturnType<typeof vi.fn> };

/** A fake scoped lookup: options by entity kind, filtered by the search text (case-insensitive, on the label). A kind without an entry answers an empty page. */
export function fakeLookup(options: Record<string, EntityOption[]>): FakeLookup {
  return { search: vi.fn(async (entity: string, text: string) => ({ items: (options[entity] ?? []).filter((o) => o.label.toLowerCase().includes(text.toLowerCase())) })) } as unknown as FakeLookup;
}

/** A fake transport that also carries the injected lookup (and optionally a scope). */
export function fakeTransportWithLookup(answer: (path: string) => unknown, lookup: EntityLookup | undefined, lookupScope?: string): FakeTransport {
  return { ...fakeTransport(answer), lookup, lookupScope } as FakeTransport;
}

/** Chooses an option of an entity picker by the field label and the option label (what the user sees). */
export async function pickEntity(fieldLabel: string, optionLabel: string) {
  const select = await screen.findByRole("combobox", { name: fieldLabel });
  await screen.findByRole("option", { name: optionLabel });
  await userEvent.selectOptions(select, optionLabel);
}

/** Every key of the Arabic catalog of the slice exists in English and the other way round. */
export function sameKeys(a: Record<string, string>, b: Record<string, string>): { onlyAr: string[]; onlyEn: string[] } {
  return { onlyAr: Object.keys(a).filter((k) => !(k in b)), onlyEn: Object.keys(b).filter((k) => !(k in a)) };
}
