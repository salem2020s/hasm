/**
 * Machine-readable seed of docs/QA/GLOSSARY.md (Language QA, docs/VISUAL-LOCALIZATION-QA.md section 3).
 *
 * RULES: a term is listed ONLY when its Arabic and English wording already exists in the approved message catalogs (messages*.ts: `catalogKey` names the key whose value must equal `ar`/`en`, checked by
 * glossary.test.ts), the approved SRS (docs/SRS.md) or the shipped learning glossary (learning/glossary.ts). Nothing here is invented; a concept without a clearly defined wording belongs in OPEN_TERMS
 * (an owner question), never in GLOSSARY. `forbidden*` lists are enforced against every catalog string: only the product-name variants (owner directive 2026-12-01, see brandRules.ts) and plain
 * Arabic orthography (hamza and similar standard spelling) are listed. Proposed synonym bans are NOT enforced: they would be accounting-terminology decisions and wait in `proposedForbidden*` for the owner.
 */
export interface GlossaryTerm {
  id: string;
  ar: string;
  en: string;
  /** A catalog key whose Arabic and English values are exactly `ar` and `en` (verified by the test); the wording is the CURRENT SHIPPED wording (written by agents), awaiting owner confirmation; it is not owner-approved terminology, and auditors may report terminology problems against it. */
  catalogKey?: string;
  /** Where the wording comes from: catalog file/key, SRS section, learning glossary id. */
  source: string;
  forbiddenAr?: readonly string[];
  forbiddenEn?: readonly string[];
  /** Not enforced: candidate bans awaiting an owner decision. */
  proposedForbiddenAr?: readonly string[];
  proposedForbiddenEn?: readonly string[];
}

export const GLOSSARY: readonly GlossaryTerm[] = [
  { id: "product-name", ar: "حسم", en: "HASM", catalogKey: "appName", source: "owner directive 2026-12-01 (docs/VISUAL-LOCALIZATION-QA.md); messages.base.ts (appName)",
    forbiddenAr: ["هسم", "هاسم"], forbiddenEn: ["Hasm", "hasm", "H.A.S.M"] },
  { id: "debit", ar: "مدين", en: "Debit", catalogKey: "jrn.debit", source: "messages.ledger.ts jrn.debit; learning glossary 'debit'" },
  { id: "credit", ar: "دائن", en: "Credit", catalogKey: "jrn.credit", source: "messages.ledger.ts jrn.credit; learning glossary 'credit'" },
  { id: "journal-entries", ar: "قيود اليومية", en: "Journal entries", catalogKey: "nav.journal", source: "messages.ledger.ts nav.journal; SRS section on manual and automatic journal entries" },
  { id: "chart-of-accounts", ar: "دليل الحسابات", en: "Chart of accounts", catalogKey: "accounts.title", source: "messages.base.ts accounts.title; learning glossary 'chart-of-accounts'" },
  { id: "account-asset", ar: "أصول", en: "Asset", catalogKey: "accounts.type.asset", source: "messages.base.ts accounts.type.asset" },
  { id: "account-liability", ar: "خصوم", en: "Liability", catalogKey: "accounts.type.liability", source: "messages.base.ts accounts.type.liability" },
  { id: "account-equity", ar: "حقوق ملكية", en: "Equity", catalogKey: "accounts.type.equity", source: "messages.base.ts accounts.type.equity" },
  { id: "account-revenue", ar: "إيرادات", en: "Revenue", catalogKey: "accounts.type.revenue", source: "messages.base.ts accounts.type.revenue",
    forbiddenAr: ["ايرادات"] },
  { id: "account-expense", ar: "مصروفات", en: "Expense", catalogKey: "accounts.type.expense", source: "messages.base.ts accounts.type.expense" },
  { id: "trial-balance", ar: "ميزان المراجعة", en: "Trial balance", catalogKey: "rep.trial_balance", source: "messages.ledger.ts rep.trial_balance; learning glossary 'trial-balance'" },
  { id: "general-ledger", ar: "كشف حساب الأستاذ", en: "General ledger", catalogKey: "rep.general_ledger", source: "messages.ledger.ts rep.general_ledger; learning glossary 'general-ledger'",
    forbiddenAr: ["كشف حساب الاستاذ"] },
  { id: "posted", ar: "مرحّل", en: "Posted", catalogKey: "jrn.status.posted", source: "messages.ledger.ts jrn.status.posted" },
  { id: "draft", ar: "مسودة", en: "Draft", catalogKey: "jrn.status.draft", source: "messages.ledger.ts jrn.status.draft" },
  { id: "reverse-entry", ar: "عكس القيد", en: "Reverse entry", catalogKey: "jrn.reverse", source: "messages.ledger.ts jrn.reverse; SRS: correction by reversal or adjusting entry" },
  { id: "fiscal-years-and-periods", ar: "السنوات والفترات المالية", en: "Fiscal Years and Periods", catalogKey: "fiscal.title", source: "messages.base.ts fiscal.title; learning glossary 'fiscal-year', 'fiscal-period'" },
  { id: "exchange-rates", ar: "أسعار الصرف", en: "Exchange rates", catalogKey: "nav.exchange_rates", source: "messages.ledger.ts nav.exchange_rates; SRS (multi-currency, exchange rates)" },
  { id: "currencies", ar: "العملات", en: "Currencies", catalogKey: "nav.currencies", source: "messages.base.ts nav.currencies" },
  { id: "branches", ar: "الفروع", en: "Branches", catalogKey: "nav.branches", source: "messages.base.ts nav.branches; SRS (company, branch, warehouse)" },
  { id: "cost-centers", ar: "مراكز التكلفة", en: "Cost centers", catalogKey: "nav.cost_centers", source: "messages.ledger.ts nav.cost_centers; SRS (distribution by branch and cost center)" },
  { id: "cash-and-bank-accounts", ar: "الصناديق والحسابات البنكية", en: "Cash and bank accounts", catalogKey: "nav.cash_accounts", source: "messages.cash.ts nav.cash_accounts" },
  { id: "warehouses", ar: "المستودعات", en: "Warehouses", catalogKey: "nav.warehouses", source: "messages.base.ts nav.warehouses; SRS (company, branch, warehouse)" },
  { id: "inventory", ar: "المخزون", en: "Inventory", catalogKey: "nav.inventory", source: "SRS (inventory); messages.inventory.ts nav.inventory" },
  { id: "items", ar: "المواد", en: "Items", catalogKey: "nav.inventory_items", source: "messages.inventory.ts nav.inventory_items; SRS (moving items between warehouses)" },
  { id: "item-groups", ar: "مجموعات المواد", en: "Item groups", catalogKey: "nav.inventory_groups", source: "messages.inventory.ts nav.inventory_groups; SRS (item group)" },
  { id: "units-of-measure", ar: "وحدات القياس", en: "Units of measure", catalogKey: "nav.inventory_units", source: "messages.inventory.ts nav.inventory_units; SRS (unit of measure in price lists)" },
  { id: "stock-balances", ar: "أرصدة المخزون", en: "Stock balances", catalogKey: "nav.stock_balances", source: "messages.stockbal.ts nav.stock_balances" },
  { id: "stock-documents", ar: "مستندات حركة المخزون", en: "Stock documents", catalogKey: "nav.stock_documents", source: "messages.stock.ts nav.stock_documents" },
  { id: "stocktake", ar: "الجرد", en: "Stocktake", catalogKey: "nav.stocktakes", source: "messages.stocktake.ts nav.stocktakes" },
  { id: "document-numbering", ar: "ترقيم المستندات", en: "Document numbering", catalogKey: "nav.numbering", source: "messages.ledger.ts nav.numbering; SRS (numbering by company/branch/document type/fiscal year)" },
  { id: "taxes", ar: "الضرائب", en: "Taxes", catalogKey: "nav.taxes", source: "messages.tax.ts nav.taxes" },
  { id: "parties", ar: "الأطراف", en: "Parties", catalogKey: "nav.parties", source: "messages.party.ts nav.parties; learning glossary 'party'" },
];

/** Concepts used in the product whose Arabic/English wording is not clearly defined in the SRS or catalogs (or differs between them). They are owner questions and are never enforced or invented. */
export const OPEN_TERMS: readonly { id: string; question: string }[] = [
  { id: "group-vs-parent-account", question: "Arabic for 'group account' / 'parent account': the catalog says «حساب رئيسي (مجموعة)»; confirm the single approved label for lists, filters and reports." },
  { id: "postable-account", question: "Arabic for 'postable (leaf) account': the catalog says «حساب فرعي (قابل للترحيل)»; confirm." },
  { id: "company-settings-label", question: "Catalog key nav.settings («إعدادات الشركة»/Company settings) is not used by any screen (the sidebar «الإعدادات»/Settings is nav.system_settings, a placeholder entry, and company settings appear as «بيانات وإعدادات الشركة»/Company Details & Settings): is nav.settings obsolete, and what is the approved label for the sidebar settings entry and for the company settings screen?" },
  { id: "warehouse-wording", question: "The SRS uses both «مخازن» and «المستودعات» for warehouses (the catalog says «المستودعات»): confirm the single approved Arabic wording." },
  { id: "average-cost", question: "Arabic for 'moving average cost' (SRS says «المتوسط المتحرك»): confirm the exact valuation-method label." },
  { id: "landed-cost", question: "Arabic and English for landed cost (Phase 3.15): no approved wording found in the SRS." },
  { id: "stock-movement", question: "'Stock movement' / «حركة المخزون» versus 'Stock documents' / «مستندات حركة المخزون»: confirm whether both are distinct approved terms." },
  { id: "retention-and-attachments", question: "Wording for attachment retention and legal hold: no approved wording found." },
  { id: "tax-terms", question: "Tax vocabulary (tax code, tax group, input/output tax): no single approved glossary found in the SRS." },
];
