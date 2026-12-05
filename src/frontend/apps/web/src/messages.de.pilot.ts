// German pilot (Revision 6, slice 2). NOT merged into the runtime catalog and `de` stays `bundled: false` in the language registry
// until a professional accounting/editorial review passes. Terms come from docs/QA/design-enhancement/revision-6/terminology.psv
// (HASM-R6 terminology workbook; "wb" = workbook term, "common" = plain UI word awaiting reviewer confirmation). Missing keys fall back to English.
export const pilotDe: Record<string, string> = {
  appName: "HASM",                 // common (brand)
  loading: "Wird geladen…",        // common
  retry: "Erneut versuchen",       // common
  cancel: "Abbrechen",             // wb: dialog cancel uses Abbrechen
  "nav.menu": "Menü",              // common
  "nav.warehouses": "Lager",       // wb: Warehouse -> Lager
  "nav.currencies": "Währungen",   // wb: Currency -> Währung
  "nav.logout": "Abmelden",        // common
};
