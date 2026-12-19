import { ApiError } from "@hasm/api-client";
import { I18nProvider, type Catalog } from "@hasm/ui";
import { render } from "@testing-library/react";
import type { ReactElement } from "react";
import { vi } from "vitest";
import { catalog as baseCatalog } from "../../../messages";
import { lwb1Ar, lwb1En } from "./catalog";
import type { ReportTransport } from "./reportSpec";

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

/** Every key of the Arabic catalog of the slice exists in English and the other way round. */
export function sameKeys(a: Record<string, string>, b: Record<string, string>): { onlyAr: string[]; onlyEn: string[] } {
  return { onlyAr: Object.keys(a).filter((k) => !(k in b)), onlyEn: Object.keys(b).filter((k) => !(k in a)) };
}
