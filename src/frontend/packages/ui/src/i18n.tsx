import { findLanguage, isRegisteredLanguage, resolveEffectiveLanguage, type Direction } from "./languageRegistry";
import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from "react";

export type Locale = "ar" | "en";
export const directionOf = (locale: Locale): Direction => findLanguage(locale)?.direction ?? "ltr";

export type Messages = Record<string, string>;
export type Catalog = Record<Locale, Messages>;

interface I18nValue {
  /** Effective language actually rendered. */
  locale: Locale;
  /** Language asked for (stored/rule); differs from `locale` when it falls back to bundled English. */
  requestedLocale: string;
  direction: Direction;
  /** `remember: false` applies a language chosen by a RULE (the user's saved or the company's default language, W1-S6) without writing the device key `hasm.locale`, which only records the user's own choices. */
  setLocale: (locale: string, options?: { remember?: boolean }) => void;
  t: (key: string, params?: Record<string, string | number>) => string;
  /** Plural-aware message: picks `<key>.<category>` (zero, one, two, few, many, other by the CLDR rules of the current language), falling back to `<key>.other`; `{count}` is always available. */
  tp: (key: string, count: number, params?: Record<string, string | number>) => string;
}

const I18nContext = createContext<I18nValue | null>(null);
const STORAGE_KEY = "hasm.locale";

function loadInitialLocale(fallback: Locale): string {
  try {
    const saved = localStorage.getItem(STORAGE_KEY);
    if (isRegisteredLanguage(saved)) return saved;
  } catch {
    /* storage unavailable */
  }
  return fallback;
}

export function I18nProvider({ catalog, defaultLocale = "ar", children }: {
  catalog: Catalog;
  defaultLocale?: Locale;
  children: ReactNode;
}) {
  const [requestedLocale, setLocaleState] = useState<string>(() => loadInitialLocale(defaultLocale));
  const available = useMemo(() => Object.keys(catalog), [catalog]);
  // Only ar and en have bundled catalogs in the typed core; anything else resolves to the English fallback (no cast).
  const locale: Locale = resolveEffectiveLanguage(requestedLocale, available).effective === "ar" ? "ar" : "en";
  const direction = directionOf(locale);

  // Keep document language and direction in sync so CSS logical properties and native controls follow.
  useEffect(() => {
    document.documentElement.lang = locale;
    document.documentElement.dir = direction;
  }, [locale, direction]);

  const setLocale = useCallback((next: string, options?: { remember?: boolean }) => {
    if (!isRegisteredLanguage(next)) return;
    setLocaleState(next);
    if (options?.remember === false) return;
    try {
      localStorage.setItem(STORAGE_KEY, next);
    } catch {
      /* storage unavailable */
    }
  }, []);

  const value = useMemo<I18nValue>(
    () => {
      const t: I18nValue["t"] = (key, params) => interpolate(catalog[locale][key] ?? catalog.en[key] ?? key, params);
      const rules = new Intl.PluralRules(locale);
      const tp: I18nValue["tp"] = (key, count, params) => {
        const specific = `${key}.${rules.select(count)}`;
        const found = catalog[locale][specific] !== undefined || catalog.en[specific] !== undefined;
        return t(found ? specific : `${key}.other`, { count, ...params });
      };
      return { locale, requestedLocale, direction, setLocale, t, tp };
    },
    [locale, requestedLocale, direction, setLocale, catalog],
  );

  return <I18nContext.Provider value={value}>{children}</I18nContext.Provider>;
}

export function useI18n(): I18nValue {
  const ctx = useContext(I18nContext);
  if (!ctx) throw new Error("useI18n must be used inside <I18nProvider>");
  return ctx;
}

function interpolate(text: string, params?: Record<string, string | number>): string {
  return params ? text.replace(/\{(\w+)\}/g, (m, k: string) => (k in params ? String(params[k]) : m)) : text;
}
