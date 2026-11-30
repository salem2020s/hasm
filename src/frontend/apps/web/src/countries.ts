/** ISO 3166-1 alpha-2 codes (the server validates against the same list). Names come from the browser's localized region names. */
export const COUNTRY_CODES: readonly string[] = (
  "AD AE AF AG AI AL AM AO AQ AR AS AT AU AW AX AZ BA BB BD BE BF BG BH BI BJ BL BM BN BO BQ BR BS BT BV BW BY BZ " +
  "CA CC CD CF CG CH CI CK CL CM CN CO CR CU CV CW CX CY CZ DE DJ DK DM DO DZ EC EE EG EH ER ES ET FI FJ FK FM FO FR GA GB GD GE GF GG GH GI GL GM GN GP GQ GR GS GT GU GW GY " +
  "HK HM HN HR HT HU ID IE IL IM IN IO IQ IR IS IT JE JM JO JP KE KG KH KI KM KN KP KR KW KY KZ LA LB LC LI LK LR LS LT LU LV LY MA MC MD ME MF MG MH MK ML MM MN MO MP MQ MR MS MT MU MV MW MX MY MZ " +
  "NA NC NE NF NG NI NL NO NP NR NU NZ OM PA PE PF PG PH PK PL PM PN PR PS PT PW PY QA RE RO RS RU RW SA SB SC SD SE SG SH SI SJ SK SL SM SN SO SR SS ST SV SX SY SZ " +
  "TC TD TF TG TH TJ TK TL TM TN TO TR TT TV TW TZ UA UG UM US UY UZ VA VC VE VG VI VN VU WF WS YE YT ZA ZM ZW"
).split(" ");

export function countryName(code: string, locale: string): string {
  try {
    return new Intl.DisplayNames([locale], { type: "region" }).of(code) ?? code;
  } catch {
    return code;
  }
}

export function currencyName(code: string, nameEn: string, locale: string): string {
  try {
    const localized = new Intl.DisplayNames([locale], { type: "currency" }).of(code);
    return localized && localized !== code ? localized : nameEn;
  } catch {
    return nameEn;
  }
}

export function timeZones(): string[] {
  try {
    const all = (Intl as unknown as { supportedValuesOf?: (k: string) => string[] }).supportedValuesOf?.("timeZone");
    if (all?.length) return all;
  } catch {
    /* not supported */
  }
  return ["UTC"];
}

/** Combobox options (QA-08): the ISO code is the code, the localized name the label; both languages are searchable. */
export function countryOptions(locale: string): { value: string; code: string; label: string; labelAr: string; labelEn: string }[] {
  return COUNTRY_CODES.map((c) => ({ value: c, code: c, label: countryName(c, locale), labelAr: countryName(c, "ar"), labelEn: countryName(c, "en") }));
}

/** Combobox options for IANA time zones; searchable by region or city with spaces or underscores ("new york"). */
export function timeZoneOptions(): { value: string; label: string; searchText: string }[] {
  return timeZones().map((z) => ({ value: z, label: z, searchText: z.replace(/[_/]/g, " ") }));
}
