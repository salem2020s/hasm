# UI journal terminology map (slice 1b)

Owner decision 2026-12-02 (Revision 3; `docs/UI-UX-DESIGN-SPECIFICATION-v1.0.md` section 14): in **journal entries only**, «البيان» replaces «الوصف» and «سطور القيد» (singular «سطر») replaces «البنود» («بند»). Context-specific, not a global replacement. English is unchanged. Message keys, tour target ids and test ids are unchanged. Status: awaiting independent bilingual accounting/editorial review.

## Changed (Arabic only)

All keys in `src/frontend/apps/web/src/messages.ledger.ts` (ar) unless noted.

| Key | Old | New | Context |
|---|---|---|---|
| jrn.description | الوصف | البيان | entry description field and list column |
| jrn.filter_text | بحث بالرقم أو الوصف | بحث بالرقم أو البيان | journal list filter |
| jrn.lines | البنود | سطور القيد | editor card title and grid group label |
| jrn.line_description | وصف البند | بيان السطر | grid column and input label |
| jrn.add_line | إضافة بند | إضافة سطر | editor button |
| jrn.remove_line | حذف البند | حذف السطر | editor button |
| jrn.remove_line_n | حذف البند {n} | حذف السطر {n} | accessibility label |
| jrn.problem_account | اختر حساباً لكل بند. | اختر حساباً لكل سطر. | editor validation |
| jrn.problem_side | ... لكل بند. | ... لكل سطر. | editor validation |
| jrn.is_reversal | بنوده تطابق الأصل | سطوره تطابق الأصل | journal banner |
| jrn.error.entry_needs_two_lines | بندين على الأقل | سطرين على الأقل | journal server error |
| jrn.error.currency_policy_violation | عملة بند | عملة سطر | journal server error |
| jrn.error.validation_failed | في البنود | في سطور القيد | journal server error |
| jrn.error.cost_center_not_eligible | أحد البنود | أحد السطور | journal server error |
| field.debit_and_credit | في بند واحد | في سطر واحد | field code emitted only by JournalService |
| field.currency_policy_violation | عملة البند | عملة السطر | JournalService only |
| field.duplicate_cost_center | في البند | في السطر | JournalService only |
| field.allocation_sum_mismatch | مبلغ البند | مبلغ السطر | JournalService only |
| field.percent_and_amount_mixed | في بند واحد | في سطر واحد | JournalService only |
| jrn.detail.lines.* (messages.localization.ts) | zero {count} بند; one بند واحد; two بندان; few {count} بنود; many {count} بنداً; other {count} بند | zero {count} سطر; one سطر واحد; two سطران; few {count} سطور; many {count} سطراً; other {count} سطر | journal detail summary; all six plural forms checked (3-10 سطور, 11-99 سطراً, 0/100+ سطر) |
| learning/tours/journal.ts | titles الوصف / البنود / إضافة بند; bodies وصف القيد, بندين, بند | البيان / سطور القيد / إضافة سطر; بيان القيد, سطرين, سطر | journal tour (targets journal.description, journal.lines, journal.add-line unchanged) |
| learning/pages/journal.ts | بندين, كل بند, البند نفسه, بنوده | سطرين, كل سطر, السطر نفسه, سطوره | journal lesson |
| learning/glossary.ts: journal entry, postable account, cost center | بنود / بنود القيود | سطور / سطور القيد | definitions that describe journal entry lines |

Tests updated: `tours.screens.test.tsx`, `localization.test.tsx` (Arabic plural expectations).

## Deliberately unchanged

| Occurrence | Reason |
|---|---|
| fyc.lines_shown, fyc.lines_total, fyc.closing_lines, fyc.opening_lines (year-end close) | Owner item O-5 pending; listed as untouched |
| cashv.line_*, cashd description fields | Cash vouchers keep own wording (spec section 14) |
| Invoice/pricing/stock «بنود», pricing.entries/add_entry | Different business object |
| st.col.item, sm.h.entries, sm.entries (financial statements) | Statement items, not journal lines |
| glossary: account «بند في دليل الحسابات» | Chart of accounts item |
| glossary: account statement «مدين البنود» | Account-statement screen/report; follow-up for reviewer |
| rep.subtitle («على البنود»), ccp.accounts_hint, lset.hint, field.cost_center screens | Report / cost-center policy / currency settings screens, not the journal editor; follow-up for reviewer |
| learning/pages costCenters, trialBalance, fiscalCalendar, exchangeRates, financialStatements («بنود القيود», «بنود معلّقة», «بند أجنبي») | Lessons of other screens; reviewer to decide whether they should follow the journal wording |
| messages.base fiscal.error.period_close_blocked | Period close, not journal |
| Synthetic mock text «(وصف طويل تجريبي)» in e2e-qa | Test data, not catalog text |
| English catalog | No change required |

## Follow-up after independent review (M-1)
Journal-line wording aligned outside the editor: costCenters lesson (2), trialBalance lesson, exchangeRates lesson and `lset.hint` («لكل سطر أجنبي»), `ccp.accounts_hint`, `ccp.branches_hint` («لسطور فرعها»), `rep.subtitle` («على السطور»), account-statement glossary («مدين السطور»), costCenters step («سطر القيد»). Contexts: journal lines (القيد) only; cash vouchers, invoices, stock and pricing «بند» wording stays.
