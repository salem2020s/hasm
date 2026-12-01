# Arabic-English glossary (seed)

Seed of the current SHIPPED wording used by Language QA (pending owner confirmation: shipped catalog wording was written by agents and is NOT owner-approved terminology; auditors may and should report terminology problems against it, they are not excluded by being listed here) (docs/VISUAL-LOCALIZATION-QA.md section 3). Machine-readable twin: `src/frontend/apps/web/src/qa/glossary.ts`, checked by `glossary.test.ts` (no duplicates; every catalog key quoted here has exactly this Arabic and English wording; no forbidden variant occurs in any catalog string).

Rules of this seed:
* Only terms that already exist in the shipped message catalogs (`messages*.ts`), the approved SRS (`docs/SRS.md`) or the learning glossary (`learning/glossary.ts`) are listed. Nothing is invented.
* Official name: **حسم** in Arabic, **HASM** in English, everywhere (UI, window titles, installer, errors, docs).
* "Forbidden variants" are enforced against every catalog string. Only product-name variants (owner directive) and plain Arabic orthography (hamza) are listed; candidate synonym bans are accounting-terminology decisions and wait for the owner (see Open terms).
* Add a term only with its source. A concept without a clearly defined wording goes to "Open terms for the owner".

| Id | Arabic (shipped wording, awaiting owner confirmation) | English (shipped wording, awaiting owner confirmation) | Forbidden variants (AR) | Forbidden variants (EN) | Source |
|---|---|---|---|---|---|
| product-name | حسم | HASM | `هسم`, `هاسم` | `Hasm`, `hasm`, `H.A.S.M` | owner directive 2026-12-01 (docs/VISUAL-LOCALIZATION-QA.md); messages.base.ts (appName) |
| debit | مدين | Debit | none approved | none approved | messages.ledger.ts jrn.debit; learning glossary 'debit' |
| credit | دائن | Credit | none approved | none approved | messages.ledger.ts jrn.credit; learning glossary 'credit' |
| journal-entries | قيود اليومية | Journal entries | none approved | none approved | messages.ledger.ts nav.journal; SRS section on manual and automatic journal entries |
| chart-of-accounts | دليل الحسابات | Chart of accounts | none approved | none approved | messages.base.ts accounts.title; learning glossary 'chart-of-accounts' |
| account-asset | أصول | Asset | none approved | none approved | messages.base.ts accounts.type.asset |
| account-liability | خصوم | Liability | none approved | none approved | messages.base.ts accounts.type.liability |
| account-equity | حقوق ملكية | Equity | none approved | none approved | messages.base.ts accounts.type.equity |
| account-revenue | إيرادات | Revenue | `ايرادات` | none approved | messages.base.ts accounts.type.revenue |
| account-expense | مصروفات | Expense | none approved | none approved | messages.base.ts accounts.type.expense |
| trial-balance | ميزان المراجعة | Trial balance | none approved | none approved | messages.ledger.ts rep.trial_balance; learning glossary 'trial-balance' |
| general-ledger | كشف حساب الأستاذ | General ledger | `كشف حساب الاستاذ` | none approved | messages.ledger.ts rep.general_ledger; learning glossary 'general-ledger' |
| posted | مرحّل | Posted | none approved | none approved | messages.ledger.ts jrn.status.posted |
| draft | مسودة | Draft | none approved | none approved | messages.ledger.ts jrn.status.draft |
| reverse-entry | عكس القيد | Reverse entry | none approved | none approved | messages.ledger.ts jrn.reverse; SRS: correction by reversal or adjusting entry |
| fiscal-years-and-periods | السنوات والفترات المالية | Fiscal Years and Periods | none approved | none approved | messages.base.ts fiscal.title; learning glossary 'fiscal-year', 'fiscal-period' |
| exchange-rates | أسعار الصرف | Exchange rates | none approved | none approved | messages.ledger.ts nav.exchange_rates; SRS (multi-currency, exchange rates) |
| currencies | العملات | Currencies | none approved | none approved | messages.base.ts nav.currencies |
| branches | الفروع | Branches | none approved | none approved | messages.base.ts nav.branches; SRS (company, branch, warehouse) |
| cost-centers | مراكز التكلفة | Cost centers | none approved | none approved | messages.ledger.ts nav.cost_centers; SRS (distribution by branch and cost center) |
| cash-and-bank-accounts | الصناديق والحسابات البنكية | Cash and bank accounts | none approved | none approved | messages.cash.ts nav.cash_accounts |
| warehouses | المستودعات | Warehouses | none approved | none approved | messages.base.ts nav.warehouses; SRS (company, branch, warehouse) |
| inventory | المخزون | Inventory | none approved | none approved | SRS (inventory); messages.inventory.ts nav.inventory |
| items | المواد | Items | none approved | none approved | messages.inventory.ts nav.inventory_items; SRS (moving items between warehouses) |
| item-groups | مجموعات المواد | Item groups | none approved | none approved | messages.inventory.ts nav.inventory_groups; SRS (item group) |
| units-of-measure | وحدات القياس | Units of measure | none approved | none approved | messages.inventory.ts nav.inventory_units; SRS (unit of measure in price lists) |
| stock-balances | أرصدة المخزون | Stock balances | none approved | none approved | messages.stockbal.ts nav.stock_balances |
| stock-documents | مستندات حركة المخزون | Stock documents | none approved | none approved | messages.stock.ts nav.stock_documents |
| stocktake | الجرد | Stocktake | none approved | none approved | messages.stocktake.ts nav.stocktakes |
| document-numbering | ترقيم المستندات | Document numbering | none approved | none approved | messages.ledger.ts nav.numbering; SRS (numbering by company/branch/document type/fiscal year) |
| taxes | الضرائب | Taxes | none approved | none approved | messages.tax.ts nav.taxes |
| parties | الأطراف | Parties | none approved | none approved | messages.party.ts nav.parties; learning glossary 'party' |

## Open terms for the owner
Not enforced and not decided here. Each needs an owner answer (recorded once in the owner-decision register) before it can enter the table above.

* **group-vs-parent-account**: Arabic for 'group account' / 'parent account': the catalog says «حساب رئيسي (مجموعة)»; confirm the single approved label for lists, filters and reports.
* **postable-account**: Arabic for 'postable (leaf) account': the catalog says «حساب فرعي (قابل للترحيل)»; confirm.
* **company-settings-label**: Catalog key nav.settings («إعدادات الشركة»/Company settings) is not used by any screen. The sidebar «الإعدادات»/Settings is nav.system_settings, a placeholder (coming-soon) entry, and company settings appear as «بيانات وإعدادات الشركة»/Company Details & Settings. Is nav.settings obsolete, and what is the approved label for the sidebar settings entry and the company settings screen?
* **warehouse-wording**: The SRS uses both «مخازن» and «المستودعات» for warehouses (the catalog says «المستودعات»): confirm the single approved Arabic wording.
* **average-cost**: Arabic for 'moving average cost' (SRS says «المتوسط المتحرك»): confirm the exact valuation-method label.
* **landed-cost**: Arabic and English for landed cost (Phase 3.15): no approved wording found in the SRS.
* **stock-movement**: 'Stock movement' / «حركة المخزون» versus 'Stock documents' / «مستندات حركة المخزون»: confirm whether both are distinct approved terms.
* **retention-and-attachments**: Wording for attachment retention and legal hold: no approved wording found.
* **tax-terms**: Tax vocabulary (tax code, tax group, input/output tax): no single approved glossary found in the SRS.

Also for the owner: the learning glossary (`learning/glossary.ts`) holds longer definitions of many accounting terms (double entry, posting, reversal, opening/closing balance, ...). They are not copied here until the owner confirms them as the glossary of record, because their definitions are explanatory text, not approved labels.
