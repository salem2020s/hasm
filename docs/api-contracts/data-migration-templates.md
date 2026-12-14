# Data migration canonical templates download (Phase 3.27 slice M3, LW-M13 M-B)

Status: endpoint authored by LW-M13, NOT wired in `Program.cs` until Cloud calls `MapMigrationTemplateEndpoints()` (no DI helper is needed: the templates are static). READ-ONLY and STATIC: no data of the company is read; nothing is written; it is not a posting.

## Permission (D-048 default, for Cloud's confirmation)
The EXISTING `company.imports.upload` at company scope. The proposed `company.migration.*` codes are not in the catalog before slice M4; when they are, Cloud should switch the gate. A holder of no import-upload permission (a branch grant is not enough), or a member of another company, gets `403 forbidden`. The permission is judged BEFORE the template code and the query are looked at: a caller without it cannot probe the catalog.

## Routes
### `GET /api/v1/company/data-migration/templates`
`200`: `{ "templates": [ { "code", "version", "kind", "formats": ["csv","xlsx"], "columns": [ { "name", "type", "required", "help": { "en", "ar" } } ] } ] }`. Four v1 templates in catalog order: `opening_trial_balance`, `opening_receivables`, `opening_payables`, `opening_stock`. `type` is the lower-case column type (`text`, `code`, `reference`, `currency`, `side`, `amount`, `quantity`, `date`). Column order is the file order. Any query parameter = `400 validation_failed` field `query`.

### `GET /api/v1/company/data-migration/templates/{code}?format=csv|xlsx`
A header-only template file.
- `code`: matched EXACTLY (ordinal, case-sensitive) against the four codes; anything else (case variants, traversal, control characters, very long values) = `404 template_not_found`; the value is never echoed.
- `format`: absent = `csv`; exactly `csv` or `xlsx`; anything else, empty, repeated, or in another case = `400 validation_failed` with field `format` (never coerced). Any other query key = `400 validation_failed` field `query`.
- Headers: `Content-Type: text/csv; charset=utf-8` or `application/vnd.openxmlformats-officedocument.spreadsheetml.sheet`; `Content-Disposition: attachment; filename="<code>-v<version>.<ext>"` (ASCII, built only from the catalog code and version); `Cache-Control: no-store`; `X-Content-Type-Options: nosniff`.
- CSV: UTF-8 without BOM, comma delimited, LF, header line only. XLSX: one worksheet named by the template code, header in row 1, every column formatted as Text. Both are read back by the canonical reader as a correct but empty file (`empty_file`), never as data.

## Errors
| Status | error | When |
|---|---|---|
| 401 | `unauthenticated` | no or invalid session |
| 409 | `company_not_selected` | no company selected |
| 403 | `forbidden` | no company-wide `company.imports.upload` |
| 404 | `template_not_found` | unknown code |
| 400 | `validation_failed` | bad/repeated `format`, unknown query key |
| 405 | | any method other than GET |

## Not in scope
Upload, analysis (M2b) and staging (M4) of opening data; accounting. Isolation between companies is not applicable (static global templates); the only company-bound decision is the permission on the session company.
