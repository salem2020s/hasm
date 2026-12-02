# Arabic-English glossary

Wording used by Language QA (docs/VISUAL-LOCALIZATION-QA.md section 3). Terms with status **approved** are the OWNER-APPROVED Arabic terminology (`docs/OWNER-DECISIONS-2026-12-02.md` section 6, D-338); terms with status **shipped** are the current catalog wording written by agents and still awaiting owner confirmation (auditors may and should report terminology problems against them, they are not excluded by being listed here). Machine-readable twin: `src/frontend/apps/web/src/qa/glossary.ts`, checked by `glossary.test.ts` (no duplicates; every catalog key quoted here has exactly this Arabic and English wording; the owner list is pinned verbatim; no forbidden variant occurs in any catalog string).

Rules:
* Only terms that exist in the shipped message catalogs (`messages*.ts`), the approved SRS (`docs/SRS.md`), the learning glossary (`learning/glossary.ts`) or the owner list are listed. Nothing is invented.
* Official name: **حسم** in Arabic, **HASM** in English, everywhere (UI, window titles, installer, errors, docs).
* "Forbidden variants" are enforced against every catalog string: product-name variants (owner directive), plain Arabic orthography (hamza), and the OLD wordings replaced by an approved term. Composite approved terms also forbid their abbreviated forms (pattern entries: a bare «الأستاذ العام» without «دفتر», «المتوسط المرجح» without «المتحرك»). Candidate bans the owner has not decided are not enforced.
* **General ledger vs account statement:** «دفتر الأستاذ العام» is the ledger across all accounts (the page «تقارير دفتر الأستاذ العام», reconciliation texts); «كشف حساب» is one account's activity with opening, running and closing balance (the account tab of that page; its key id remains `rep.general_ledger`).
* English wording is changed only to the approved English term names; letter case of English labels is a separate convention (backlog F-030) and is not changed here. Where the English label of a key differs from the approved English name only by case or a qualifier, the term checks the Arabic value (`arCatalogKeys`).
* Add a term only with its source. A concept without a clearly defined wording goes to "Open terms for the owner".

| Id | Status | Arabic | English | Forbidden variants (AR) | Forbidden variants (EN) | Source |
|---|---|---|---|---|---|---|
| product-name | approved (owner 2026-12-02) | حسم | HASM | `هسم`, `هاسم` | `Hasm`, `hasm`, `H.A.S.M` | owner directive 2026-12-01 (docs/VISUAL-LOCALIZATION-QA.md); OWNER-DECISIONS-2026-12-02.md section 6; messages.base.ts (appName) |
| debit | shipped | مدين | Debit | none approved | none approved | messages.ledger.ts jrn.debit; learning glossary 'debit' |
| credit | shipped | دائن | Credit | none approved | none approved | messages.ledger.ts jrn.credit; learning glossary 'credit' |
| journal-entries | shipped | قيود اليومية | Journal entries | none approved | none approved | messages.ledger.ts nav.journal; SRS section on manual and automatic journal entries |
| chart-of-accounts | shipped | دليل الحسابات | Chart of accounts | none approved | none approved | messages.base.ts accounts.title; learning glossary 'chart-of-accounts' |
| account-asset | shipped | أصول | Asset | none approved | none approved | messages.base.ts accounts.type.asset |
| account-liability | shipped | خصوم | Liability | none approved | none approved | messages.base.ts accounts.type.liability |
| account-equity | shipped | حقوق ملكية | Equity | none approved | none approved | messages.base.ts accounts.type.equity |
| account-revenue | shipped | إيرادات | Revenue | `ايرادات` | none approved | messages.base.ts accounts.type.revenue |
| account-expense | shipped | مصروفات | Expense | none approved | none approved | messages.base.ts accounts.type.expense |
| trial-balance | approved (owner 2026-12-02) | ميزان المراجعة | Trial balance | none approved | none approved | OWNER-DECISIONS-2026-12-02.md section 6; messages.ledger.ts rep.trial_balance; learning glossary 'trial-balance' |
| general-ledger | approved (owner 2026-12-02) | دفتر الأستاذ العام | General ledger | `تقارير الأستاذ العام`, pattern `(?<!دفتر )الأستاذ العام`, pattern `دفتر الأستاذ(?! العام)` | none approved | OWNER-DECISIONS-2026-12-02.md section 6: the ledger across all accounts (page «تقارير دفتر الأستاذ العام» nav.gl_reports / rep.title, reconciliation texts), NOT one account's statement |
| account-statement | approved (owner 2026-12-02) | كشف حساب | Account statement | `كشف حساب الأستاذ`, `كشف حساب الاستاذ` | none approved | OWNER-DECISIONS-2026-12-02.md section 6: one account's activity with opening, running and closing balance (the account tab of the ledger reports page; key id rep.general_ledger is kept) |
| posted | shipped | مرحّل | Posted | none approved | none approved | messages.ledger.ts jrn.status.posted |
| draft | shipped | مسودة | Draft | none approved | none approved | messages.ledger.ts jrn.status.draft |
| reverse-entry | shipped | عكس القيد | Reverse entry | none approved | none approved | messages.ledger.ts jrn.reverse; SRS: correction by reversal or adjusting entry |
| fiscal-years-and-periods | shipped | السنوات والفترات المالية | Fiscal Years and Periods | none approved | none approved | messages.base.ts fiscal.title; learning glossary 'fiscal-year', 'fiscal-period' |
| exchange-rates | shipped | أسعار الصرف | Exchange rates | none approved | none approved | messages.ledger.ts nav.exchange_rates; SRS (multi-currency, exchange rates) |
| currencies | shipped | العملات | Currencies | none approved | none approved | messages.base.ts nav.currencies |
| branches | shipped | الفروع | Branches | none approved | none approved | messages.base.ts nav.branches; SRS (company, branch, warehouse) |
| cost-centers | shipped | مراكز التكلفة | Cost centers | none approved | none approved | messages.ledger.ts nav.cost_centers; SRS (distribution by branch and cost center) |
| cash-and-bank-accounts | shipped | الصناديق والحسابات البنكية | Cash and bank accounts | none approved | none approved | messages.cash.ts nav.cash_accounts |
| warehouses | approved (owner 2026-12-02) | المستودعات | Warehouses | `مخازن`, `المخازن` | none approved | OWNER-DECISIONS-2026-12-02.md section 6; messages.base.ts nav.warehouses; SRS (company, branch, warehouse) |
| inventory | approved (owner 2026-12-02) | المخزون | Inventory | none approved | none approved | OWNER-DECISIONS-2026-12-02.md section 6; SRS (inventory); messages.inventory.ts nav.inventory |
| items | approved (owner 2026-12-02) | المواد | Items | `الأصناف`, `صنفين` | none approved | OWNER-DECISIONS-2026-12-02.md section 6; messages.inventory.ts nav.inventory_items; SRS (moving items between warehouses) |
| item-groups | shipped | مجموعات المواد | Item groups | none approved | none approved | messages.inventory.ts nav.inventory_groups; SRS (item group) |
| units-of-measure | shipped | وحدات القياس | Units of measure | none approved | none approved | messages.inventory.ts nav.inventory_units; SRS (unit of measure in price lists) |
| stock-balances | shipped | أرصدة المخزون | Stock balances | none approved | none approved | messages.stockbal.ts nav.stock_balances |
| stock-documents | approved (owner 2026-12-02) | مستندات حركة المخزون | Stock documents | none approved | none approved | OWNER-DECISIONS-2026-12-02.md section 6; messages.stock.ts nav.stock_documents |
| stocktake | shipped | الجرد | Stocktake | none approved | none approved | messages.stocktake.ts nav.stocktakes |
| document-numbering | shipped | ترقيم المستندات | Document numbering | none approved | none approved | messages.ledger.ts nav.numbering; SRS (numbering by company/branch/document type/fiscal year) |
| taxes | shipped | الضرائب | Taxes | none approved | none approved | messages.tax.ts nav.taxes |
| parties | shipped | الأطراف | Parties | none approved | none approved | messages.party.ts nav.parties; learning glossary 'party' |
| settings | approved (owner 2026-12-02) | الإعدادات | Settings | none approved | none approved | OWNER-DECISIONS-2026-12-02.md section 6; the sidebar entry (placeholder, coming soon) |
| company-settings | approved (owner 2026-12-02) | إعدادات الشركة | Company settings | none approved | none approved | OWNER-DECISIONS-2026-12-02.md section 6; messages.base.ts settings.title (the removed unused key nav.settings carried the same wording) |
| company-details-and-settings | approved (owner 2026-12-02) | بيانات وإعدادات الشركة | Company Details & Settings | none approved | none approved | OWNER-DECISIONS-2026-12-02.md section 6; messages.base.ts nav.details (the unified company page) |
| group-account | approved (owner 2026-12-02) | حساب رئيسي | Group account | `حساب رئيسي (مجموعة)`, `حساباً رئيسياً (مجموعة)`, `الحساب الرئيسي (مجموعة)`, `تجميعي` | none approved | OWNER-DECISIONS-2026-12-02.md section 6; messages.base.ts accounts.kind_group, accounts.is_group |
| postable-account | approved (owner 2026-12-02) | حساب فرعي قابل للترحيل | Postable account | `حساب فرعي (قابل للترحيل)`, `فرعي (قابل للترحيل)`, `حساب (قابل للترحيل)` | none approved | OWNER-DECISIONS-2026-12-02.md section 6; messages.base.ts accounts.kind_postable |
| flow-mode-policy | approved (owner 2026-12-02) | سياسة سير المستندات | Flow mode policy | `سياسة طريقة المسار` | none approved | OWNER-DECISIONS-2026-12-02.md section 6; messages.flowmode.ts nav.flow_mode, fm.title |
| moving-weighted-average | approved (owner 2026-12-02) | المتوسط المرجح المتحرك | Moving weighted average | `المتوسط المتحرك`, pattern `المتوسط المرجح(?! المتحرك)` | `Moving average`, `moving average`, `moving-average` | OWNER-DECISIONS-2026-12-02.md section 6; messages.inventory.ts inv.valuation.average (valuation method code 2); SRS says «المتوسط المتحرك» |
| landed-cost | approved (owner 2026-12-02) | التكلفة الإجمالية للوصول | Landed cost | `تكلفة الوصول` | none approved | OWNER-DECISIONS-2026-12-02.md section 6 (Phase 3.15; no catalog string yet) |
| stock-movement | approved (owner 2026-12-02) | حركة المخزون | Stock movement | none approved | none approved | OWNER-DECISIONS-2026-12-02.md section 6; messages.stockbal.ts stockbal.tab.movement (a distinct term from stock-documents) |
| input-tax | approved (owner 2026-12-02) | ضريبة المدخلات | Input tax | none approved | none approved | OWNER-DECISIONS-2026-12-02.md section 6 (no catalog string yet) |
| output-tax | approved (owner 2026-12-02) | ضريبة المخرجات | Output tax | none approved | none approved | OWNER-DECISIONS-2026-12-02.md section 6; used inside messages.commercialaccounting.ts ca.error.tax_account_required |

## Open terms for the owner
Not enforced and not decided here. Each needs an owner answer (recorded once in the owner-decision register) before it can enter the table above. Closed by the owner list of 2026-12-02 and moved to the table: group account, postable account, company settings label, warehouse wording, average cost, landed cost, stock movement, flow mode policy, general ledger versus account statement, input and output tax. The unused catalog key `nav.settings` was verified obsolete (not used by any screen, test or dynamic key; the company settings wording lives on in `settings.title`) and removed.

* **retention-and-attachments**: Wording for attachment retention and legal hold: no approved wording found.
* **tax-code-and-group**: Tax vocabulary still open after the owner approved «ضريبة المدخلات» / «ضريبة المخرجات»: the Arabic and English for 'tax code' and 'tax group'.
* **ledger-account-label**: «حساب الأستاذ» / 'Ledger account' (cash and bank account binding, cash.gl*): it names the chart account a cashbox is bound to, not the general ledger report; confirm whether it keeps this wording or becomes «الحساب في دليل الحسابات».
* **parent-account-wording**: 'Parent account' is «الحساب الرئيسي» in accounts.parent but «الحساب الأب» in import and statement texts: the approved list names only the group account («حساب رئيسي»); confirm one wording for the parent account.
* **tax-account-role**: ca.error.tax_account_not_allowed says «حساب ضريبة» in Arabic but 'output tax account' in English; confirm the commercial-accounting tax account is the output tax account before «ضريبة المخرجات» is applied.
* **backend-report-titles**: The server names the per-account report «دفتر الأستاذ» / 'General ledger' (ReportDefinitions.GeneralLedger, export titles; report-center list), which the approved list calls «كشف حساب» / Account statement: a backend change with its own tests, not part of the frontend terminology slice.

Also for the owner: the learning glossary (`learning/glossary.ts`) holds longer definitions of many accounting terms (double entry, posting, reversal, opening/closing balance, ...). They are not copied here until the owner confirms them as the glossary of record, because their definitions are explanatory text, not approved labels. Its entry `general-ledger` (the id mirrors the report id) now carries the account statement wording because its definition describes one account's movements.
