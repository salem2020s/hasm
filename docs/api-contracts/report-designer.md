# Contract: visual report designer backend (Phase 3.25 a, b, c, e; LW-M6/P5)

Base `/api/v1/company/report-designer`. All routes need a session with a selected company (401 / 409 `company_not_selected`), answer `Cache-Control: no-store`, take the company ONLY from the session, refuse unknown query parameters (400 `invalid_request`) and unknown or duplicated body properties (400 `design_invalid_json`). A design body (save, new version) is limited to 70,000 bytes by the handler and about 74 KB by the server; every other body (`share`, `disable`, `run`, `export`) to 16 KiB (413 `payload_too_large` or the server's 413); a design is at most 64 KiB (`design_too_large`). Bodies of `run` and `export` are optional (`{}` or empty). Mutations need the anti-CSRF header like every POST.

**Availability.** While no real design store is registered every route answers `501 report_designer_not_enabled` (after authentication). The store needs the company migration requested in `docs/evidence/lw-m6/P5/MIGRATION-REQUEST-1.md`. The UI must treat 501 as "feature not available".

**Permissions** (requested, `docs/evidence/lw-m6/P5/CATALOG-REQUEST.md`; in no preset): `company.reportdesigner.design` (save, new version, unshare, disable), `.run` (run, export), `.share` (share with the company). Listing and reading need design or run. A run ALSO needs the base report's own permission: the designer calls the same audited producer as the fixed report with the RUNNING user, and every producer here authorizes with the base report's EXPORT permission (branch / cost-centre scope included). So a user who may only VIEW the base report cannot run a design (403 `forbidden`). A design never widens rights; sharing shares the design, never data.

## Concepts
A design is data: `{schemaVersion:1, baseDefinitionId, nameAr, nameEn, filters?, columns[], formulas?, groupBy?, sort?, chart?}`.
- `baseDefinitionId`: one of the nine reports from `GET /definitions`: `trial-balance`, `general-ledger`, `cash-movement`, `profit-and-loss`, `balance-sheet`, `trading-account`, `branch-summary`, `cost-center-summary`, `tax-report`. Cannot change between versions (`design_base_report_immutable`).
- `filters`: defaults for the base report's parameters (exactly the names and kinds `GET /definitions` lists: `date` yyyy-MM-dd, `bool`, guids, `comparison` none|previous_period|previous_year, `mapping_version`, `doc_type`). A run may override them (`filters` in the run body); required ones must be present after merging (`design_filter_required`).
- `columns[]`: `{key, titleAr?, titleEn?, subtotal?}`; `key` is a base column key from the definition or a formula name; `subtotal` only for Money, Integer or Exact columns. At most 40.
- `formulas[]` (at most 10): `{name, titleAr, titleEn, expression}`; `name` matches `^[a-z][A-Za-z0-9_]{0,39}$` and is not a base column key. Evaluated in order; a formula may use base numeric columns (Money, Integer, Percent, Rate, Exact) and EARLIER formulas. A formula that is not an output column must be used by another formula (`design_unused_formula`).
- `groupBy[]` (at most 3): base columns of type Text, Code, Date, Boolean or Integer. Rows are ordered by the group keys, then the base report's own order; `sort[]` (at most 4, `{key, descending?}`) orders inside each innermost group (the whole result when not grouped); ties keep the base order. Nulls sort last ascending.
- `chart`: `{type: bar|line|pie, category, series[1..4] (pie: exactly 1), titleAr?, titleEn?}`. Series are numeric output columns. Grouped: `category` must equal `groupBy[0]` and every series column needs `subtotal:true` (data = level-1 group subtotals). Ungrouped: one point per detail row (at most 500 points, `chart_too_many_points`); a pie refuses negative values (`chart_negative_value`).

Only the base report's DETAIL rows are used; the base report's own total, subtotal and notice rows are not carried (the designer computes its own). A default design (all columns, no formula, grouping or sort) equals the base report's detail rows for the same filters, in the same order, with the same exact values (tested).

## Formula grammar (closed; hand-written parser; exact `decimal`, no floating point)
```
arith := term (('+'|'-') term)*      term := unary (('*'|'/') unary)*      unary := '-' unary | primary
primary := number | name | fn '(' args ')' | '(' arith ')'
fn: round(x, n) (n integer literal 0..10, rounds half AWAY from zero), abs(x), min(a, b, ...), max(a, b, ...),
    sum(col), avg(col), count(col), min(col), max(col)  (aggregates over the row's innermost group; whole result if ungrouped; nulls skipped),
    if(a <op> b, then, else)  with <op> one of  <  <=  >  >=  =  !=
```
Numbers: ASCII digits and one decimal point, at most 28 digits. Names: ASCII letters, digits, underscore. Anything else (Unicode digits, bidi controls, quotes, `;`, `.` member access) is refused. Limits: 500 characters, depth 16, 120 nodes.
Types: money combines only with money of the SAME currency domain (`+ - min max comparison`), or with a non-money factor (`* /`); money times money is refused (`formula_type`); money / money of one domain is a plain number (Exact); integer / integer is Exact. Currency domains: `base` (company base currency) or `row:currency` (the amount is in the row's own currency: General ledger / cash movement `debit` and `credit`, tax report `base` and `amount`). Mixing domains is `formula_mixed_currency` at save. An aggregate or subtotal over a row-currency column needs ONE currency in the group, else the run is refused `formula_mixed_currency` / `design_mixed_currency` (group by `currency` to get per-currency subtotals); the grand total of such a column is omitted when the result has several currencies. A missing (null) operand makes the formula result null (never 0).
Result column types: Money, Integer (always integral), Percent, Rate, Exact.

## Routes
| Route | Notes |
|---|---|
| `GET /definitions` | The designable reports with `parameters`, `columns` (key, titles, type, default) and `limits`. Needs design or run. |
| `GET /designs` | `{designs:[header]}` the caller's own plus those shared with the company. |
| `GET /designs/{id}?version=n` | Header + the version body, sha256, ETag = revision. Another user's private design and any other company's id: 404 `design_not_found`. |
| `POST /designs` | Body = the design. 201, ETag. Needs design. |
| `POST /designs/{id}/versions` | Body = the design, `If-Match: "<revision>"` (428 missing, 412 `revision_conflict` + `currentRevision`). Owner only (403 otherwise). |
| `POST /designs/{id}/share` | `{shared:bool}`, If-Match. Sharing needs share; unsharing needs design; owner only. |
| `POST /designs/{id}/disable` | `{disabled:bool}`, If-Match. Owner only. History is never deleted. |
| `POST /designs/{id}/run` | Body `{version?, filters?}` (optional). 200 `{design, versionNumber, baseReport, sourceRows, columns[{key,titleAr,titleEn,type}], rows[{kind: detail\|subtotal\|total, level, cells[]}], notices[], chart?}`. Cells are strings formatted like the exports (Money 4 decimals, Exact canonical, dates ISO); booleans are JSON booleans, labels `{ar,en}`, absent values null. |
| `POST /designs/{id}/export?format=csv\|xlsx\|pdf&lang=ar\|en&columns=` | Same body. Through the shared export gate (429 `export_busy`/`export_rate_limited`, 409 `export_too_large`, one audit record per file with `report=design:<base id>`). `format` required (400 `format_required`). The file holds the result rows; the chart series table is in the run response only (the renderers have no chart support). |

## Error codes
`report_designer_not_enabled` (501), `design_not_found` (404), `design_version_not_found` (404), `forbidden` (403), `revision_conflict` (412), `design_invalid_json`, `design_too_large`, `design_unsupported_schema`, `design_unknown_base_report`, `design_unknown_filter`, `design_invalid_filter`, `design_unknown_column`, `design_duplicate_column`, `design_invalid_name`, `design_invalid_formula_name`, `design_too_many_formulas|columns|groups|sorts`, `design_invalid_group_column`, `design_duplicate_group`, `design_duplicate_sort`, `design_no_columns`, `design_subtotal_not_additive`, `design_unused_formula`, `design_invalid_chart`, `design_chart_series_needs_subtotal`, `design_chart_category_must_be_first_group`, `formula_empty|too_long|too_deep|too_complex|invalid_character|number_invalid|name_too_long|syntax|unknown_function|arity|unknown_reference|type|mixed_currency|round_digits` (400 with the field `formulas[i].expression`) (400); run-time refusals, all 409: `design_disabled`, `design_corrupt` (hash mismatch), `design_stale_definition` (the stored design no longer fits the base report: unknown column, type change, missing column), `design_base_report_unavailable`, `design_base_report_immutable`, `report_too_large` (above 50,000 base rows: refused, never truncated), `design_mixed_currency`, `formula_division_by_zero`, `formula_overflow`, `chart_too_many_points`, `chart_negative_value`; `design_filter_required` (400).
