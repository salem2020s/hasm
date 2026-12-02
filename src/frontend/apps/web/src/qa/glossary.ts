/**
 * Machine-readable seed of docs/QA/GLOSSARY.md (Language QA, docs/VISUAL-LOCALIZATION-QA.md section 3).
 *
 * RULES: a term is listed ONLY when its Arabic and English wording already exists in the approved message catalogs (messages*.ts: `catalogKey` names the key whose value must equal `ar`/`en`, checked by
 * glossary.test.ts), the approved SRS (docs/SRS.md) or the shipped learning glossary (learning/glossary.ts). Nothing here is invented; a concept without a clearly defined wording belongs in OPEN_TERMS
 * (an owner question), never in GLOSSARY. `forbidden*` lists are enforced against every catalog string: only the product-name variants (owner directive 2026-12-01, see brandRules.ts) and plain
 * Arabic orthography (hamza and similar standard spelling) are listed, PLUS the old wordings replaced by the OWNER-APPROVED terminology of docs/OWNER-DECISIONS-2026-12-02.md section 6 (terms with `status: "approved"`).
 * Proposed synonym bans that the owner has not decided are NOT enforced: they wait in `proposedForbidden*`.
 */
export interface GlossaryTerm {
  id: string;
  /** "approved": owner-approved terminology (docs/OWNER-DECISIONS-2026-12-02.md section 6). Default "shipped": the current catalog wording written by agents, awaiting owner confirmation. */
  status?: "approved" | "shipped";
  ar: string;
  en: string;
  /** A catalog key whose Arabic and English values are exactly `ar` and `en` (verified by the test); the wording is the CURRENT SHIPPED wording (written by agents), awaiting owner confirmation; it is not owner-approved terminology, and auditors may report terminology problems against it. */
  catalogKey?: string;
  /** Catalog keys whose ARABIC value must equal `ar` exactly (used when the English label of the key differs from the approved English term, so `catalogKey` cannot be used). */
  arCatalogKeys?: readonly string[];
  /** Where the wording comes from: catalog file/key, SRS section, learning glossary id. */
  source: string;
  forbiddenAr?: readonly string[];
  forbiddenEn?: readonly string[];
  /** Regular-expression sources (Arabic, tashkeel stripped) that must match NO catalog string: abbreviated forms of a composite approved term, which a plain substring ban cannot express. */
  forbiddenArRegex?: readonly string[];
  /** Not enforced: candidate bans awaiting an owner decision. */
  proposedForbiddenAr?: readonly string[];
  proposedForbiddenEn?: readonly string[];
}

export const GLOSSARY: readonly GlossaryTerm[] = [
  { id: "product-name", status: "approved", ar: "حسم", en: "HASM", catalogKey: "appName", source: "owner directive 2026-12-01 (docs/VISUAL-LOCALIZATION-QA.md); OWNER-DECISIONS-2026-12-02.md section 6; messages.base.ts (appName)",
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
  { id: "trial-balance", status: "approved", ar: "ميزان المراجعة", en: "Trial balance", catalogKey: "rep.trial_balance", source: "OWNER-DECISIONS-2026-12-02.md section 6; messages.ledger.ts rep.trial_balance; learning glossary 'trial-balance'" },
  { id: "general-ledger", status: "approved", ar: "دفتر الأستاذ العام", en: "General ledger", source: "OWNER-DECISIONS-2026-12-02.md section 6: the ledger across all accounts (page «تقارير دفتر الأستاذ العام» nav.gl_reports / rep.title, reconciliation texts), NOT one account's statement",
    forbiddenAr: ["تقارير الأستاذ العام"], forbiddenArRegex: ["(?<!دفتر )الأستاذ العام", "دفتر الأستاذ(?! (العام|المساعد))"] },
  { id: "account-statement", status: "approved", ar: "كشف حساب", en: "Account statement", catalogKey: "rep.general_ledger", source: "OWNER-DECISIONS-2026-12-02.md section 6: one account's activity with opening, running and closing balance (the account tab of the ledger reports page; key id rep.general_ledger is kept; the server report title ReportDefinitions.GeneralLedger and its exports use the same wording)",
    forbiddenAr: ["كشف حساب الأستاذ", "كشف حساب الاستاذ"] },
  { id: "posted", ar: "مرحّل", en: "Posted", catalogKey: "jrn.status.posted", source: "messages.ledger.ts jrn.status.posted" },
  { id: "draft", ar: "مسودة", en: "Draft", catalogKey: "jrn.status.draft", source: "messages.ledger.ts jrn.status.draft" },
  { id: "reverse-entry", ar: "عكس القيد", en: "Reverse entry", catalogKey: "jrn.reverse", source: "messages.ledger.ts jrn.reverse; SRS: correction by reversal or adjusting entry" },
  { id: "fiscal-years-and-periods", ar: "السنوات والفترات المالية", en: "Fiscal Years and Periods", catalogKey: "fiscal.title", source: "messages.base.ts fiscal.title; learning glossary 'fiscal-year', 'fiscal-period'" },
  { id: "exchange-rates", ar: "أسعار الصرف", en: "Exchange rates", catalogKey: "nav.exchange_rates", source: "messages.ledger.ts nav.exchange_rates; SRS (multi-currency, exchange rates)" },
  { id: "currencies", ar: "العملات", en: "Currencies", catalogKey: "nav.currencies", source: "messages.base.ts nav.currencies" },
  { id: "branches", ar: "الفروع", en: "Branches", catalogKey: "nav.branches", source: "messages.base.ts nav.branches; SRS (company, branch, warehouse)" },
  { id: "cost-centers", ar: "مراكز التكلفة", en: "Cost centers", catalogKey: "nav.cost_centers", source: "messages.ledger.ts nav.cost_centers; SRS (distribution by branch and cost center)" },
  { id: "cash-and-bank-accounts", ar: "الصناديق والحسابات البنكية", en: "Cash and bank accounts", catalogKey: "nav.cash_accounts", source: "messages.cash.ts nav.cash_accounts" },
  { id: "warehouses", status: "approved", ar: "المستودعات", en: "Warehouses", catalogKey: "nav.warehouses", source: "OWNER-DECISIONS-2026-12-02.md section 6; messages.base.ts nav.warehouses; SRS (company, branch, warehouse)",
    forbiddenAr: ["مخازن", "المخازن"] },
  { id: "inventory", status: "approved", ar: "المخزون", en: "Inventory", catalogKey: "nav.inventory", source: "OWNER-DECISIONS-2026-12-02.md section 6; SRS (inventory); messages.inventory.ts nav.inventory" },
  { id: "items", status: "approved", ar: "المواد", en: "Items", catalogKey: "nav.inventory_items", source: "OWNER-DECISIONS-2026-12-02.md section 6; messages.inventory.ts nav.inventory_items; SRS (moving items between warehouses)",
    forbiddenAr: ["الأصناف", "صنفين"] },
  { id: "item-groups", ar: "مجموعات المواد", en: "Item groups", catalogKey: "nav.inventory_groups", source: "messages.inventory.ts nav.inventory_groups; SRS (item group)" },
  { id: "units-of-measure", ar: "وحدات القياس", en: "Units of measure", catalogKey: "nav.inventory_units", source: "messages.inventory.ts nav.inventory_units; SRS (unit of measure in price lists)" },
  { id: "stock-balances", ar: "أرصدة المخزون", en: "Stock balances", catalogKey: "nav.stock_balances", source: "messages.stockbal.ts nav.stock_balances" },
  { id: "stock-documents", status: "approved", ar: "مستندات حركة المخزون", en: "Stock documents", catalogKey: "nav.stock_documents", source: "OWNER-DECISIONS-2026-12-02.md section 6; messages.stock.ts nav.stock_documents" },
  { id: "stocktake", ar: "الجرد", en: "Stocktake", catalogKey: "nav.stocktakes", source: "messages.stocktake.ts nav.stocktakes" },
  { id: "document-numbering", ar: "ترقيم المستندات", en: "Document numbering", catalogKey: "nav.numbering", source: "messages.ledger.ts nav.numbering; SRS (numbering by company/branch/document type/fiscal year)" },
  { id: "taxes", ar: "الضرائب", en: "Taxes", catalogKey: "nav.taxes", source: "messages.tax.ts nav.taxes" },
  { id: "parties", ar: "الأطراف", en: "Parties", catalogKey: "nav.parties", source: "messages.party.ts nav.parties; learning glossary 'party'" },
  { id: "settings", status: "approved", ar: "الإعدادات", en: "Settings", catalogKey: "nav.system_settings", source: "OWNER-DECISIONS-2026-12-02.md section 6; the sidebar entry (placeholder, coming soon)" },
  { id: "company-settings", status: "approved", ar: "إعدادات الشركة", en: "Company settings", catalogKey: "settings.title", source: "OWNER-DECISIONS-2026-12-02.md section 6; messages.base.ts settings.title (the removed unused key nav.settings carried the same wording)" },
  { id: "company-details-and-settings", status: "approved", ar: "بيانات وإعدادات الشركة", en: "Company Details & Settings", catalogKey: "nav.details", source: "OWNER-DECISIONS-2026-12-02.md section 6; messages.base.ts nav.details (the unified company page)" },
  { id: "group-account", status: "approved", ar: "حساب رئيسي", en: "Group account", arCatalogKeys: ["accounts.kind_group"], source: "OWNER-DECISIONS-2026-12-02.md section 6; messages.base.ts accounts.kind_group, accounts.is_group",
    forbiddenAr: ["حساب رئيسي (مجموعة)", "حساباً رئيسياً (مجموعة)", "الحساب الرئيسي (مجموعة)"], forbiddenArRegex: ["(?<![ء-ي])تجميعي(?![ء-ي])"] },
  { id: "postable-account", status: "approved", ar: "حساب فرعي قابل للترحيل", en: "Postable account", arCatalogKeys: ["accounts.kind_postable"], source: "OWNER-DECISIONS-2026-12-02.md section 6; messages.base.ts accounts.kind_postable",
    forbiddenAr: ["حساب فرعي (قابل للترحيل)", "فرعي (قابل للترحيل)", "حساب (قابل للترحيل)"] },
  { id: "flow-mode-policy", status: "approved", ar: "سياسة سير المستندات", en: "Flow mode policy", catalogKey: "nav.flow_mode", source: "OWNER-DECISIONS-2026-12-02.md section 6; messages.flowmode.ts nav.flow_mode, fm.title",
    forbiddenAr: ["سياسة طريقة المسار"] },
  { id: "moving-weighted-average", status: "approved", ar: "المتوسط المرجح المتحرك", en: "Moving weighted average", catalogKey: "inv.valuation.average", source: "OWNER-DECISIONS-2026-12-02.md section 6; messages.inventory.ts inv.valuation.average (valuation method code 2); SRS says «المتوسط المتحرك»",
    forbiddenAr: ["المتوسط المتحرك"], forbiddenArRegex: ["المتوسط المرجح(?! المتحرك)"], forbiddenEn: ["Moving average", "moving average", "moving-average"] },
  { id: "landed-cost", status: "approved", ar: "التكلفة الإجمالية للوصول", en: "Landed cost", source: "OWNER-DECISIONS-2026-12-02.md section 6 (Phase 3.15; no catalog string yet)",
    forbiddenAr: ["تكلفة الوصول"] },
  { id: "stock-movement", status: "approved", ar: "حركة المخزون", en: "Stock movement", arCatalogKeys: ["stockbal.tab.movement"], source: "OWNER-DECISIONS-2026-12-02.md section 6; messages.stockbal.ts stockbal.tab.movement (a distinct term from stock-documents)" },
  { id: "input-tax", status: "approved", ar: "ضريبة المدخلات", en: "Input tax", source: "OWNER-DECISIONS-2026-12-02.md section 6 (no catalog string yet)" },
  { id: "output-tax", status: "approved", ar: "ضريبة المخرجات", en: "Output tax", source: "OWNER-DECISIONS-2026-12-02.md section 6; used inside messages.commercialaccounting.ts ca.error.tax_account_required" },
  { id: "attachments", status: "approved", ar: "المرفقات", en: "Attachments", arCatalogKeys: ["att.tab", "att.title"], source: "OWNER-DECISIONS-2026-12-02.md Addendum 2 B6 (D-359); messages.attachments.ts att.tab, att.title" },
  { id: "retention-policy", status: "approved", ar: "سياسة الاحتفاظ", en: "Retention policy", source: "OWNER-DECISIONS-2026-12-02.md Addendum 2 B6 (D-359) (no exact catalog string yet)" },
  { id: "retention-period", status: "approved", ar: "مدة الاحتفاظ", en: "Retention period", source: "OWNER-DECISIONS-2026-12-02.md Addendum 2 B6 (D-359) (no catalog string yet)" },
  { id: "legal-hold", status: "approved", ar: "تعليق الإتلاف لأسباب قانونية", en: "Legal hold", source: "OWNER-DECISIONS-2026-12-02.md Addendum 2 B6 (D-359) (the shipped retention screen says «الحجز القانوني»: follow-up)" },
  { id: "tax-code", status: "approved", ar: "رمز الضريبة", en: "Tax code", source: "OWNER-DECISIONS-2026-12-02.md Addendum 2 B6 (D-359) (the shipped taxes screen labels the field «الرمز»: follow-up)" },
  { id: "tax-group", status: "approved", ar: "مجموعة الضرائب", en: "Tax group", source: "OWNER-DECISIONS-2026-12-02.md Addendum 2 B6 (D-359) (no catalog string yet)" },
  { id: "contra-account", status: "approved", ar: "حساب مقابل", en: "Contra account", source: "OWNER-DECISIONS-2026-12-02.md Addendum 2 B6 (D-359): an account whose NORMAL balance is opposite to that of the related account (example: accumulated depreciation against an asset); not an adjustment account (adjustment (adjusting-entry) accounts record period-end corrections, accruals or reclassifications and are not defined by an opposite normal balance; a contra account is a permanent valuation account paired with one related account); the shipped cash voucher wording «حساب مقابل» (counter-account of a line) has a different meaning: follow-up" },
];

/** Concepts used in the product whose Arabic/English wording is not clearly defined in the SRS or catalogs (or differs between them). They are owner questions and are never enforced or invented. */
export const OPEN_TERMS: readonly { id: string; question: string }[] = [];
