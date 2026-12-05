/**
 * Language registry (Revision 6 foundation). One declarative list drives direction, plural rules, the
 * stored-preference check and fallback. Interface language is independent of regional formats, base
 * currency and accounting jurisdiction. English is the bundled, non-removable fallback.
 * `bundled: false` means no production catalog ships yet (German is registered, not enabled).
 */
export type Direction = "rtl" | "ltr";

export interface LanguageInfo {
  readonly code: string;
  readonly nativeName: string;
  readonly direction: Direction;
  /** True when a reviewed catalog is bundled with this build. */
  readonly bundled: boolean;
}

export const FALLBACK_LANGUAGE = "en";

export const LANGUAGE_REGISTRY: readonly LanguageInfo[] = [
  { code: "ar", nativeName: "العربية", direction: "rtl", bundled: true },
  { code: "en", nativeName: "English", direction: "ltr", bundled: true },
  { code: "de", nativeName: "Deutsch", direction: "ltr", bundled: false },
];

export const findLanguage = (code: string | null | undefined): LanguageInfo | undefined =>
  LANGUAGE_REGISTRY.find((l) => l.code === code);

export const isRegisteredLanguage = (code: string | null | undefined): code is string => findLanguage(code) !== undefined;

export interface LanguageResolution {
  /** What the user (or rule) asked for; kept as stored, even when it cannot be shown yet. */
  readonly requested: string;
  /** What is actually rendered. */
  readonly effective: string;
  readonly fellBack: boolean;
}

/** Requested is honoured only when registered, bundled and present in `available`; otherwise the bundled English fallback applies. */
export function resolveEffectiveLanguage(requested: string | null | undefined, available: readonly string[]): LanguageResolution {
  const req = requested ?? FALLBACK_LANGUAGE;
  const info = findLanguage(req);
  const usable = info !== undefined && info.bundled && available.includes(req);
  return usable ? { requested: req, effective: req, fellBack: false } : { requested: req, effective: FALLBACK_LANGUAGE, fellBack: true };
}

/**
 * Language of DATA and OUTPUT that exist only in Arabic and English (record names nameAr/nameEn, export `lang`, bundled learning content).
 * Not the interface language: German (or any later language) shows the English data names and exports until those carry their own languages (D-424).
 */
export type ContentLanguage = "ar" | "en";
export const contentLanguageOf = (locale: string | null | undefined): ContentLanguage => (locale === "ar" ? "ar" : "en");

/**
 * Intl locale tag for dates, month names and numbers shown on screen (D-426). Regional formats are independent of the interface language in the
 * target design; until a separate regional-format preference exists this keeps the previous behaviour exactly: Arabic interface gives "ar", every
 * other interface language gives "en". Callers never hard-code "ar"/"en" for Intl.
 */
export const formatLocaleOf = (locale: string | null | undefined): "ar" | "en" => contentLanguageOf(locale);
