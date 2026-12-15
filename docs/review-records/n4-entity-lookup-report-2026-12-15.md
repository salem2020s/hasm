# N-4 entity lookup: Cloud backend half (report, 2026-12-15)

Branch `claude/n4-entity-lookup` (from `origin/feature/batch-1-2-cloud`). Author: Claude Cloud implementation agent (Sonnet). NOT independently reviewed: the independent full-diff review is still to be obtained by the lead (Opus recommended: authorization surface). No SQL, no migration, no protected file, no new permission code, no catalogue edit.

## What exists

| Piece | Path |
|---|---|
| Kinds, request/page records, store interface, label composer | `src/backend/Hasm.Infrastructure/Lookup/EntityLookupModel.cs` |
| Authorized service (`SearchAsync`, `LabelsAsync`, scope, cursor, bounds) | `src/backend/Hasm.Infrastructure/Lookup/EntityLookupService.cs` |
| Read-only PostgreSQL store (existing tables only) | `src/backend/Hasm.Infrastructure/Lookup/PostgresEntityLookupStore.cs` |
| Endpoint class + DI setup, UNMAPPED | `src/backend/Hasm.Api/Company/EntityLookupEndpoints.cs` |
| Typed client methods `lookupEntities`, `lookupEntityLabels` (+ test) | `src/frontend/packages/api-client/src/index.ts`, `index.test.ts` |
| Unit tests (27 cases) | `tests/unit/Hasm.Infrastructure.Tests/EntityLookupTests.cs` |
| PostgreSQL facts (4, built and discovered, NOT executed) | `docs/strategy/mig/final/company/patches/pg-tests-n4-entity-lookup.patch` |

## Wire contract

* `GET /api/v1/company/lookup/{kind}?q=&limit=&cursor=&scope=&lang=` answers `200 { items: [{ id, label }], nextCursor: string | null, scope }`. `{kind}` is the exact camelCase name the kit uses (`bankAccount`, `bankSession`, `party`, `branch`, `warehouse`, `item`, `itemGroup`, `account`, `costCenter`, `fiscalYear`, `document`, `recurringTemplate`).
* `GET /api/v1/company/lookup/{kind}/labels?ids=&ids=&scope=&lang=` (at most 100 ids) answers `200 { labels: [{ id, label }] }` with ONLY the ids the caller may see (a hidden id is absent exactly like an unknown id). This is the interim way to label row DTOs (flow edges, workbench flags, allocations, clearing `byBranch`): the frontend collects the ids per kind, calls this once per kind, and shows the safe "unresolved" text for an absent id. Enriching the existing row DTOs server-side (changing their JSON) is NOT done here: those endpoints and their contracts are other tracks' files; see follow-ups.
* Bounds: `limit` 1..50 (default 25, clamped, never "all"), `q` at most 100 characters without control characters (literal, case-insensitive substring over code and names; wildcards are escaped), unknown or repeated query parameters 400, `lang` `en` (default) or `ar` (label name language, falls back to the other language), cursor at most 512 characters.
* Order is deterministic: `(code, id)` ascending; `fiscalYear`, `bankSession`, `document` newest first (`(date key, id)` descending). The cursor is opaque base64url (last sort key, last id, a binding hash of kind, text, scope, language): a cursor of another request is `400 validation_failed` field `cursor`; a forged cursor can only move inside rows the caller may already see (the restriction is in every page query).
* Label: `CODE - name [detail]` computed on the server (documents: `officialNumber - date`; the internal doc type token is neither in the label nor searched, L-2; bank sessions: `account code - account name - open date`). Bank account NUMBER, bank name and cipher columns are never selected.
* Refusals: every cause (no permission, unknown/unsupported/wrong-case kind, malformed or foreign company scope, branch scope the caller holds no grant on, non-existent branch) is the SAME `403 { error: "forbidden" }` (service code `lookup_unavailable`), decided BEFORE any input (text, limit, cursor, language) is judged, so there is no existence oracle and no input-dependent difference. 400 appears only for transport shape (unknown or repeated parameter, non-numeric `limit`) and, for an authorized caller, an invalid `q`, `lang`, `cursor`, `ids`.
* `lookupScope`: the canonical text is `c:<companyId N-format>` or `c:<companyId N-format>/b:<branchId N-format>` (`EntityLookupService.FormatScope`). The client sends it as `scope`; the answer echoes the canonical value in `scope`. The company must be the session company; for a branch-aware kind a branch must exist and the caller must hold a company-wide grant or a branch-scoped grant on it. A branch scope narrows the branch-aware kinds (`branch`, `warehouse`, `bankAccount`, `bankSession`, `document`); for every other (company-scoped) kind the branch part is only shape-checked and echoed, with NO grant or existence lookup (L-1: no branch-existence oracle). Permissions are re-read on every call (never cached).
* Mapping: UPDATE N-4b (2026-12-15): the routes are now MAPPED and live; `docs/api-contracts/entity-lookup.md` is authoritative for the live status and the "DONE-inert" markers below read as DONE (original text: NOT mapped, see "Inert and follow-ups"). `EntityLookupSetup.AddHasmEntityLookup()` registers the services; `MapEntityLookupEndpoints()` mounts both routes under `RequireAuthorization()`.

## Per kind

| Kind | Reused permission (existing code, no new code) | Scope rule | Status |
|---|---|---|---|
| `branch` | `company.branches.view` | company-wide grant lists all; otherwise only the branches of the caller's branch-scoped grants; none -> refused | DONE-inert |
| `warehouse` | `company.warehouses.view` | company-wide grant lists all; otherwise only the caller's warehouse-scoped grants; none -> refused; a branch scope narrows by warehouse branch | DONE-inert |
| `party` | `company.parties.view` | company-wide grant only (company-scoped resource; a narrower grant never widens it); source: `LocalParty` (code, display name) | DONE-inert |
| `item` | `company.items.view` | company-wide only | DONE-inert |
| `itemGroup` | `company.itemgroups.view` | company-wide only | DONE-inert |
| `account` | `company.accounts.view` | company-wide only; group accounts included (they are valid filter values) | DONE-inert |
| `costCenter` | `company.costcenters.view` | company-wide only (cost-center-scoped grants are not accepted by this company-scoped resource) | DONE-inert |
| `fiscalYear` | `company.fiscalyears.view` | company-wide only; label is the year name | DONE-inert |
| `bankAccount` | `company.cashaccounts.view` per branch (only accounts of kind bank) | company-wide grant lists all bank accounts; otherwise only the branches of the caller's branch-scoped grants; none -> refused; cashboxes never listed; branch scope narrows. NO reconciliation shortcut (M-1, lead decision, fail closed) | DONE-inert |
| `bankSession` | `company.reconciliation.view` (company-wide) AND `company.cashaccounts.view` per branch | listed and labelled only when the session's bank account is on a branch the caller may view cash accounts on; a hidden session is not returned and gets no name (hidden equals unknown); label shows the account code/name and the open date | DONE-inert |
| `document` | `company.commercialdocs.view` per branch AND, per family, `company.purchasing.view` / `company.sales.view` per branch (the rule of the commercial document list) | commercial view company-wide or per branch; purchase documents only on branches with the purchasing view, sales documents only with the sales view (a company-wide family view means all branches; a branch-scoped or absent one means those branches or none); branch scope narrows | DONE-inert for COMMERCIAL documents only; GAP: journal entries, stock documents, cash vouchers/transfers, cheques are not looked up (flow edges that point to them need their own read permission and table; none is invented) |
| `recurringTemplate` | `company.recurring.view` exists, but NO template table exists (schema 0073 has the run ledger only; the engine holds templates as in-memory values) | n/a | GAP: always answers the uniform refusal; needs a template store (migration, owner-reserved) before it can be looked up |

CORRECTION (review M-1, lead decision): the earlier version let the company-wide reconciliation viewer list every bank account, on the premise that the reconciliation report already names the accounts. That premise was FALSE (the report and session bodies carry only `bankAccountId`; names are readable only through the per-branch cash account view). The widening is removed from code and report; bank accounts and sessions follow only the existing per-branch `company.cashaccounts.view` rule (sessions additionally need their own company-wide reconciliation view). Tests prove both directions.

## Tests executed (this session, after the Opus review fixes)

See the "Delta" section at the end for the counts of the second round. First round (before review): 27 unit cases, 19 of 20 mutations red (M14 equivalent), 4 PG facts.

## Inert and follow-ups (need the lead)

1. NOT mapped. `DailyTransactionEndpoints` IS mapped in `Program.cs`, but mapping a new route group also needs `EndpointReadPermissionMatrixTests` / `EndpointAuthorizationInventoryTests` / route-inventory rows (PostgreSQL and API test registries), so mapping is deliberately left to the lead: add `builder.Services.AddHasmEntityLookup();` and `app.MapEntityLookupEndpoints();` in `Program.cs`, the permission-matrix rows and the registry line.
2. Server-side label enrichment of existing row DTOs (flow edges, workbench flags, allocations, clearing byBranch): call `EntityLookupService.LabelsAsync(user, company, kind, ids, lang)` in those endpoints (one call per kind per response) and add a `label` field next to each id; deferred because those DTOs belong to other contracts/tracks. Until then the frontend uses `/labels`.
3. `recurringTemplate` and non-commercial `document` families: gaps above.
4. The Opus review (`n4-entity-lookup-review-2026-12-15.md`, request changes, 0C/0H/2M/6L) is addressed in the Delta section; an Opus delta review follows. Then `scripts/test-pg/cloud-validate.sh` of this branch with the patch applied.

## Exact frontend pieces for Local (reserved LW-V3 paths, not touched here)

1. Production `EntityLookup` adapter for `ReportTransport.lookup`: `search(entity, text)` -> `client.lookupEntities(entity, { text, scope: lookupScope, lang: locale })` (the typed method is in `@hasm/api-client`), returning `{ items }` from the response. Map `403` to the existing `ApiError` refusal path (the kit already shows `lwb1.entity.denied`); do not map 400 to a refusal. The first page only is needed (the kit has no cursor); `nextCursor` may be ignored.
2. `ReportTransport.lookupScope` = the canonical text `c:<companyId N-format>` plus `/b:<branchId N-format>` when a branch is selected (N-format = 32 hex digits without hyphens: `id.replaceAll("-", "")`); compare it with the response `scope` echo if desired. A scope change keeps the existing discard behaviour of `ReportScreen`.
3. Row-DTO labels: one `client.lookupEntityLabels(kind, ids, { scope, lang })` per kind per rendered page (at most 100 ids per call), a map from id to label, and the existing safe "unresolved" text for an absent id (hidden equals unknown, never show the id). Not needed once item 2 of the follow-ups lands.
4. Catalogue/error codes: no new frontend error code is needed (the server answers the generic 403 `forbidden`); no change to `messages.lwb1.*.ts`. The two language-neutral strings the kit already has (`lwb1.entity.unavailable/denied/unresolved/scope_changed`) suffice.
5. Entity names the kit may send: exactly the twelve camelCase names above; `recurringTemplate` will show the denied note until the template store exists.

## Delta after the Opus review (2026-12-15)

* M-1 fixed (see CORRECTION above): `LookupRestriction.BankViaReconciliation` is removed; `bankAccount`/`bankSession` use `Primary` = branches of the cash account view; the SQL for sessions restricts on the joined account's branch. Unit tests both ways (`Bank_accounts_follow_only_...`, `Bank_sessions_need_...`).
* M-2 fixed: the PG patch now has 11 facts (was 4; the 11th, sales documents need sales.view with a positive control, closes delta Low DL-1): warehouse restriction and branch scope, bank account cashbox exclusion + per-branch list + no reconciliation widening, bank session join/branch rule/labels, descending document cursor chain with tied dates (chain equals the unpaged order), purchase-family document rule, sales-family document rule (without sales.view), one smoke query per remaining kind (item, itemGroup, account, costCenter, fiscalYear). Built (0 errors) and discovered (`--list-tests`: 11 facts); NOT executed. New patch sha256 `45f03d241687932a9d47e822011add1778fb1abedad23bd9970bcbe7c075c501`; registry request line: `EntityLookupPostgresTests` 11. R8 (SQL drops the restriction) and R9 (SQL drops `kind = 2`) cannot be caught by a fake-store unit test: they are covered ONLY by the PG facts above (warehouse/branch/document restriction facts, `Bank_accounts_exclude_cashboxes_...`), so they stay unproven until the lead's `cloud-validate.sh` run.
* L-1 fixed: for company-scoped kinds the branch part of the scope is ignored without any lookup (`A_branch_part_of_the_scope_is_ignored_...`). L-2 fixed: document label is `officialNumber - date`; search only the official number. L-3 fixed: the new api-client interfaces now sit above the `ids` comment. L-5: patch, hash and registry line are in `docs/strategy/mig/final/company/INDEX.md`.
* L-4 noted: the cursor is opaque, not tamper-proof (a forged cursor can only move inside rows the caller may see); HMAC it if it ever carries more. L-6 noted: "refusal before any input is judged" means before any caller-dependent input judgement; transport-shape 400s (unknown or repeated parameter, non-numeric limit, malformed ids) come first and are caller-independent; the store opens no explicit read-only transaction (same as the other read stores).
* Delta tests executed: `EntityLookupTests` 28 of 28; whole `Hasm.Infrastructure.Tests` (Release, nice, no PostgreSQL) 6385 passed, 0 failed, 0 skipped; api-client vitest 122 of 122 (4 files), `tsc -p .` clean; `check-docs` passed. New mutations (all red): N1 bank session without the reconciliation view 1 fail; N2 reconciliation widening re-added to bank accounts 2 fail; N3 branch part of a company-scoped kind no longer ignored (existence oracle) 1 fail. Hosted CI NOT VERIFIED (no PR).
