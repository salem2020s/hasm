// German pilot catalog (Revision 6). NOT merged into the runtime catalog; `de` stays `bundled: false` in the language registry until a professional
// accounting/editorial review passes. Source of terms: docs/QA/design-enhancement/revision-6/terminology.psv (terminology workbook, used as read-only data).
// - WORKBOOK entries: the English text of the key equals a workbook term EXACTLY (ignoring case; a plural or longer phrase is not exact and goes to the review list); the German is the workbook term. A test reads the workbook as data and enforces this.
// - NEEDS_LINGUISTIC_REVIEW entries: plain UI words that are not in the workbook. No human sign-off is claimed for any entry. Missing keys fall back to English.
export const WORKBOOK: Record<string, string> = {
  "status.period": "Buchungsperiode",
  "rep.period_period": "Buchungsperiode",
  "rep.fiscal_period": "Buchungsperiode",
  "cmd.file.import": "Daten importieren",
  "imp.recon_title": "Abstimmung",
  "stock.tab.posting": "Buchung",
  "stock.posting.journal": "Buchungssatz",
  "numbering.doc.journal_entry": "Buchungssatz",
  "stock.posting.journal_status.1": "Entwurf",
  "jrn.status.draft": "Entwurf",
  "stock.posting.journal_status.4": "Gebucht",
  "jrn.status.posted": "Gebucht",
  "jrn.event.Posted": "Gebucht",
  "stock.reversal": "Stornobuchung",
  "jrn.type_reversal": "Stornobuchung",
  "pol.type_reversal": "Stornobuchung",
  "nav.journal": "Buchungssätze",
  "jrn.title": "Buchungssätze",
  "fx.currency": "Währung",
  "jrn.currency": "Währung",
  "rep.col.currency": "Währung",
  "jrn.debit": "Soll",
  "fyc.debit": "Soll",
  "rep.col.debit": "Soll",
  "jrn.credit": "Haben",
  "fyc.credit": "Haben",
  "rep.col.credit": "Haben",
  "rep.trial_balance": "Summen- und Saldenliste",
  "fyc.year_title": "Geschäftsjahr",
  "rep.period_year": "Geschäftsjahr",
  "rep.fiscal_year": "Geschäftsjahr",
  "warehouses.form_section": "Lager",
  "nav.accounts": "Kontenplan",
  "accounts.title": "Kontenplan",
  "accounts.statement.balance_sheet": "Bilanz",
};

export const NEEDS_LINGUISTIC_REVIEW: Record<string, string> = {
  "cancel": "Abbrechen",         // not an exact term ("Cancel document" is): the workbook note says the dialog cancel uses Abbrechen
  "nav.warehouses": "Lager",     // plural of the workbook term "Warehouse", not an exact match
  "loading": "Wird geladen…",
  "retry": "Erneut versuchen",
  "nav.menu": "Menü",
  "nav.close_menu": "Menü schließen",
  "nav.home": "Startseite",
  "nav.accounting": "Buchhaltung",
  "nav.sales": "Verkauf",
  "nav.purchases": "Einkauf",
  "nav.reports": "Berichte",
  "nav.system_settings": "Einstellungen",
  "nav.logout": "Abmelden",
  "nav.change_company": "Unternehmen wechseln",
  "nav.profile": "Unternehmensprofil",
  "nav.currencies": "Währungen",
};

export const pilotDe: Record<string, string> = { appName: "HASM", ...WORKBOOK, ...NEEDS_LINGUISTIC_REVIEW };
