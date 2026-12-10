# Phase 3.15 slice S4a: purchase accounting mapping (versioned, independently approved) - design and plan

Status: **DESIGN FOR REVIEW, implementation in the same PR, INERT, company migration 0066 (ODP-01 B Class B: individual owner authorization before merge).** Author: implementation agent under the lead session; the independent (Opus) accounting and database-safety reviews are still to come. Nothing here enables purchasing, posting, a route or a role.

## 1. Sources and what is settled

* `docs/PHASE-3.15.md` section 4 ("Purchase accounting mapping, versioned"), section 5 row S4a, section 6 (Tax, Permissions, Audit, Activation conditions), section 8 and the owner-review package; D-313 (owner answers of 2026-12-01: **Q-P1 A**, Q-P3 A, Q-P7 A, PW-A), D-202 (versioned, company-specific, independently approved mappings; nothing seeded), D-205 (GRNI needs approved company mappings), D-258 LQ-9 (versioned clearing accounts, refuse missing mappings) and LQ-12 (no silent tax recoverability), D-254 (no preset without its own reviewed paired migration), D-206 (approver independent of creator, last editor, submitter), D-528 (ODP-01 B).
* `docs/ACCOUNTING-REFERENCE-PLAYBOOK.md` AR-19 (receipt: Dr inventory / Cr GRNI), AR-20 (invoice: Dr GRNI, Dr input tax / Cr AP; direct: Dr inventory / Cr AP), AR-22 (return clearing only under an approved contract), basis IAS 2.10-11 (cost of purchase). These define WHICH accounts a purchase posting names; they are the reason the mapping holds a GRNI account, a return clearing account, a charge clearing account and an input tax account per declared tax. No journal is built here.
* `docs/PHASE-3.15-LANDED-COST-CONTRACT.md` section 9: the charge clearing account is an explicit versioned account; "each must be active and postable, not an inventory account of the inventory configuration, not bound to a cash or bank account, not a party control account, not limited to a foreign currency; the account TYPE is the company's choice [OPEN: LQ-9]". The plan row S4a repeats these rules; they are applied to every account of this mapping.
* Pattern copied (and not changed): the sales mapping of company migration 0049 (`tools/schema/company-0049-commercial-accounting.cjs`, `Hasm.Infrastructure/CommercialAccounting/*`): draft table, versioned append-only table, deferred commit trigger that recomputes the content hash, audit event named by the version, draft-row-xmin fence for the child rows, catalog-only permissions.

**Verified not built:** on `origin/main` `594d984a` no file, table, class or open PR contains `PurchaseAccountingMapping` / `purchase_accounting_mapping` / `PurchaseMapping` (only the planning documents mention them); the open PRs (707, 706, 704, 698, 696, 692, 689) are CI-guard, owner-decision records, the 4.1 independent-approval framework (system migration 0045), audit grants, the S3 link check, RM-7c and the 3.8d storno writers; none touches purchasing accounting. Company migrations 0001 to 0065 are on `main` (0065 present), system 0001 to 0044; **0066 is the next free company number** (`docs/INTEGRATION-STATUS.md`, allocation row added by this PR).

**Stale register reading corrected by this PR:** `docs/INTEGRATION-STATUS.md` rows OWNER-2026-12-01-PACKAGE and OWNER-REVIEW-3.15 still say "Block B (S4a, S4 to S8) STAYS BLOCKED until 3.13 S3 and S4 are on `main`". Evidence that the prerequisite is met for S4a: the 3.13 physical track is on `main` (company migrations 0044/0045, PR 258 review record) and the accounting track (company migration 0049 mapping, 0051 to 0053 records, S4d3 reclassification, S4d-5b delivery revenue, PR 675) is on `main`. S4a itself is only an inert mapping and needs neither (the plan row lists "S1, answer to Q-P1" as its prerequisites, and Q-P1 is answered). The text is amended in place with a dated correction; the ACTIVATION conditions of PHASE-3.15 section 6 (independent posting reviews, GRNI reconciliation gates, section 8 answers) are NOT relaxed and S4 to S8 stay unbuilt.

## 2. Scope (and what is explicitly not in it)

In: one company-wide versioned mapping with a content hash; account rules; tax declaration rows; independent approval; runtime grants; audit events; catalog-only permissions; the service layer (authorized management service); PostgreSQL guards; tests.

Out (stay unbuilt, fail closed): any consumer (the purchase-aware journal builder S4, receipt posting S5, invoice S6/S7, return S8), the HTTP routes and any UI (a route is a second, separate sub-slice S4a-2; shipping none keeps this slice unreachable), seeding, a purchasing preset role (D-254: its own paired-trigger migration and review), the recoverability model (LQ-12), a price-variance account (Q-P3 A: refuse), supplier control account (comes from the supplier party role, never the mapping), inventory accounts (come from the inventory accounting configuration).

## 3. Data model (company migration 0066, forward-only, additive)

Generator `tools/schema/company-0066-purchase-accounting-mapping.cjs` (`--write` / `--check`), seed `hasm.company.purchase-accounting-mapping.v1:` (physical names opaque, D-029), dictionary `CompanySchema.PurchaseAccounting.cs`, SQL `0066_company_purchase_accounting_mapping.sql`.

| Object | Purpose |
|---|---|
| `PurchaseAccountingDraft` | revision-fenced draft: status 1 draft, 2 submitted, 3 approved, 4 rejected, 5 cancelled; creator, last editor, submitter, decider; note; the three header accounts: `GrniAccountId` (NOT NULL), `ReturnClearingAccountId`, `ChargeClearingAccountId` (both nullable: absent = the dependent feature stays refused) |
| `PurchaseAccountingDraftTax` | tax declaration rows of a draft: `TaxId` (FK tax definition), `Recoverability` in (1 fully recoverable, 2 zero-rated or exempt), `InputTaxAccountId` (required iff 1, absent iff 2); PK (draft, tax) |
| `PurchaseAccountingVersion` | immutable approved version: contiguous number, same header accounts, `TaxCount`, `ContentHash` char(64), `AuditEventId`, `TxId`; append-only (UPDATE/DELETE/TRUNCATE refused); unique version, unique draft |
| `PurchaseAccountingVersionTax` | immutable copy of the tax rows; append-only |
| `PurchaseAccountingRule.FnAccount(uuid)` | ONE STABLE function returning the refusal code of an account or NULL; called by the guards AND by the service (single definition of the account rules) |

Effective version = highest number. No seed, no default, no per-document override. No version = no purchase mapping = any later purchase posting refuses (`purchase_mapping_not_configured`, TEAM name) or stays accounting-pending per D-202.

**Account rules (plan row S4a, landed-cost contract section 9), judged by `FnAccount`:** `account_not_found`; `account_not_postable` (group); `account_inactive`; `account_currency_not_base` (policy Specific with a currency other than the base currency; the sales mapping rule); `account_is_inventory` (the default or any group account of ANY inventory accounting version, so a retired inventory account is also refused: conservative); `account_is_cash_bank` (any cash account's ledger account); `account_is_party_control` (any party role's control account). Also in CHECK/guards: the three header accounts are pairwise different (when present), an input tax account differs from all three (`accounts_must_differ`), a tax definition must be active (`tax_not_active`).

**Not judged (owner question Q1):** the account TYPE (class). The landed-cost contract leaves it the company's choice (LQ-9 OPEN) and no approved source fixes GRNI as liability or input tax as asset. The sales mapping enforces classes because D-322 names them; for purchasing no equivalent text exists, so none is invented.

**Tax declarations (D-258 LQ-12, plan section 6, Q-P5):** closed set 1 and 2 only. 3 (non-recoverable) and 4 (partly recoverable) are NOT in the stored set: the service refuses them with `tax_recoverability_not_supported`, the database CHECK refuses everything but 1 and 2. A tax with no declaration row is "undeclared": the later approval path must refuse documents carrying it (that is the consumer's job; the mapping only stores the declarations). Tax is never capitalized.

**Content hash:** SHA-256 hex over `version | note (utf8-byte-length:note or "-") | grni,returnClearing|-,chargeClearing|- | taxes`, taxes = `taxId,recoverability,account|-` ordered by the tax id text (`COLLATE "C"` in PostgreSQL, ordinal in C#) joined by `;` (empty when none). Computed by the service; recomputed by PostgreSQL in a DEFERRED constraint trigger at COMMIT; a mismatch aborts the transaction. The version row is also checked at INSERT against its approved draft (every field), and its tax rows against the draft's rows (set equality at commit).

**Independent approval:** the approver differs from creator, last editor and submitter, enforced three times: the service (`approver_not_independent`), the draft guard trigger (status 3 only if `DecidedBy` is none of the three), and a CHECK on the version row. It is bound to the revision (the expected revision is mandatory, `revision_conflict` otherwise) and to the content (the version is the content of the approved draft, row by row, verified in the BEFORE INSERT guard and again at commit; an edit changes `LastEditedBy`, which excludes the editor). Tax rows change only in the transaction that wrote the draft row (xmin fence of migration 0049); through the SERVICE nobody can alter content without becoming the recorded last editor (at database level the guard can only require that the draft row was written in the same transaction: the actor ids are what the writer supplies, as in 0049; the database has no actor identity). The approval audit event (2323) is created first and named by the version (the guard looks it up by subject id).

**Audit events** (identifiers and counts only): 2320 drafted, 2321 edited, 2322 submitted, 2323 approved (subject = version id), 2324 rejected, 2325 cancelled (block 2320-2329, previously unused; a unit test pins uniqueness and range).

**Runtime grants (least privilege):** draft SELECT/INSERT/UPDATE; draft tax SELECT/INSERT/UPDATE/DELETE (guarded); version and version tax SELECT/INSERT only. No TRUNCATE/REFERENCES/TRIGGER. The rule function is called under the invoker's rights (no SECURITY DEFINER, no search_path change; safe because the runtime role has no CREATE/TEMP, the 0044 to 0049 precedent).

**Permissions (catalog only, no migration):** `company.purchasemappings.{view,configure,approve}`, company scope, the whole resource privileged (`PrivilegedAccess`), excluded from the Company Administrator preset and held by no preset (unit test over every preset). Granting needs the audited admin grant path; a dedicated Purchase Mapping Approver preset is a separate reviewed system migration (D-254) and is NOT built (owner question Q4). System migration: none (next free system number stays 0045, reserved by PR 704).

## 4. Migration objects, ODP-01 B classification (D-528)

| Object | Class | Reason |
|---|---|---|
| tables Draft, DraftTax, Version, VersionTax (+ PK/FK/CHECK/index) | A in isolation (additive, non-accounting storage) | but every table carries guard triggers, so the migration as a whole is treated as B |
| guard functions and triggers (draft, draft tax, version, version tax, append-only, deferred commit hash) | **B** | accounting, audit-linked, security (independence, immutability) |
| `FnAccount` rule function | **B** | accounting rule |
| runtime grants, permission catalog entries | **B** | security / permission |
| generated C# dictionary, service, tests | not a database object | normal review |

Conclusion: the migration is **Class B, not merge-ready without the owner's individual authorization**; the PR stays Draft; a package for the owner can be derived from sections 3, 5 and 7 (the 0064/0065 owner-package format). No existing function, table, trigger or row is replaced, read for a journal or modified; no DROP, no allowlist entry; nothing seeded.

## 5. Tests (names are the file names; counts are reported exactly)

* Unit (`PurchaseAccountingMappingUnitTests`, no database): name derivation and uniqueness; migration shape (four tables, one function, no drop/grant/seed/amount/journal reference, REVOKE FROM PUBLIC); closed sets pinned in SQL; hash determinism, order independence and field sensitivity; audit ids; structure validation matrix (required GRNI, pairwise different accounts, duplicate tax, input-account coupling, recoverability set, non-recoverable and partly refused, note and size limits); permission catalog (scope, privileged, no preset incl. administrator); refusal map. Existing pins updated: migration lists, runtime privilege catalogs, privileged-resource list, preset exclusions.
* PostgreSQL (`PurchaseAccountingMappingTests`, isolated 5433 cluster only): nothing seeded; full lifecycle (draft, edit, submit, approve) creating a hashed version with no journal entry, no stock row and a footprint of exactly the audit events; PostgreSQL recomputes the hash; approver independence matrix (creator, editor, submitter, third person; service and direct SQL); revision fence and optimistic concurrency; reject/cancel keep history; every account rule (group, inactive, foreign currency, inventory account (default and group), cash account, party control account, unknown account) refused through the service AND directly in SQL (guards backstop a bypass); distinctness; non-recoverable and partly refused; unknown/inactive tax; version contiguity and a concurrent approval race (one wins, the other `version_conflict`); append-only (UPDATE/DELETE/TRUNCATE refused on versions and version tax rows, by the owner role and the runtime role); a version written with a wrong hash, a tax row that differs from the draft, a missing audit event or in a foreign transaction is refused at commit; tax rows of a submitted draft are immutable; authorization (view/configure/approve separate, Company Administrator denied, forbidden for everyone else); runtime role grants (no DELETE/TRUNCATE on versions) through the real restricted role.
* Existing suites touched only for their pinned migration counts (65 to 66, extra test migration 0067); every previously expected count is raised, none lowered.

## 6. Interaction with the rest of the plan

* S4 (purchase-aware stock journal builder) will READ the effective version in the caller's transaction and re-judge the account rules at effect time (the mapping can become stale: for instance, a later inventory accounting version could name the GRNI account as an inventory account; that case is a posting-time refusal of the consumer, `FnAccount` is the reusable judge). Not built here.
* S5 to S8 need Q-P4 and the other answered items; unchanged.
* S10 landed cost uses the charge clearing account of this mapping (contract section 9 proposes its own version table; reconciling the two is an S10 design item, recorded as open question Q6).

## 7. Owner questions (ONE consolidated list; each with a recommendation and a fail-closed behavior until answered)

| # | Question | Recommendation | Behavior until answered |
|---|---|---|---|
| Q1 | Account TYPE rules for the purchase mapping (the plan and LQ-9 leave the type to the company): should the mapping refuse GRNI that is not a liability, input tax that is not an asset (or liability-contra), clearing accounts of other classes? | Do not constrain in S4a; add class refusals only if the owner or the independent accounting review names them (it is a reviewed one-line change in `FnAccount`, additive via a new migration). | No class check (permissive on class, strict on all rules the plan names). The independent accounting review should decide. |
| Q2 | May the same account serve as GRNI and return clearing and charge clearing? | No (recommended; one account per role keeps the GRNI reconciliation identity and the clearing reconciliation provable separately, AR-22/contract M3). | Refused (`accounts_must_differ`); relaxing is a new migration. |
| Q3 | Is a company without any purchase tax allowed an approved mapping with ZERO tax rows? | Yes (a company that never buys taxed goods). | Allowed; a later taxed document refuses because its tax is undeclared. |
| Q4 | A dedicated "Purchase Mapping Approver" preset (D-254)? | Yes, in its own later paired-trigger system migration; not part of S4a. | No preset; holders are granted explicitly through the audited path. |
| Q5 | An account that was EVER an inventory account (any inventory accounting version) is refused, not only the current version's. | Keep (conservative; consistent with "not an inventory account of the inventory configuration"). | As recommended. |
| Q6 | Landed-cost contract section 9 proposes its own versioned clearing-account table; should S10 reuse the charge clearing account of this mapping instead (one source of truth)? | Reuse this mapping's account (avoids two approved sources that can disagree). | S10 is unbuilt; this mapping's charge clearing account is stored but unused. |
| Q7 | Currency rule: refuse only accounts limited to a foreign currency ("Specific" non-base), as the sales mapping and the contract do; accounts of policy "Any" are accepted. | Keep (same as D-322 sales). | As recommended. |

| Q8 | Disjointness from the SALES mapping (0049): may a GRNI, clearing or input tax account equal a sales mapping receivable, unbilled receivable, revenue, discount, output tax or COGS account? (review PR 712 L-3) | No (recommended: one role per account keeps both reconciliations provable); no approved text lists it, so it is NOT enforced and no rule is invented. | Not enforced. |

No other accounting rule is invented: where the sources are silent (Q1) the mapping is permissive on class only and the gap is listed above for the independent review.

## 8. Risks

* A runtime-rule drift between service and guard: avoided by calling the same SQL function from both.
* A stale mapping after an inventory accounting change: handled by the consumer re-judging at effect time (section 6); the mapping itself is immutable history.
* Migration serialization: one migration-bearing PR at a time; 0066 follows 0065 (merged); a later allocation shift renumbers by generator constant and file name only (the name seed contains no number).
* CI: the generator `--check` step and the registry of PostgreSQL test counts live in protected files (`.github/workflows/backend.yml`); they are NOT edited here (the registry-only edit is authorized only once the standing rule merges). The exact numbers are in the PR description.

## 9. Review follow-ups (independent review of PR 712, record `docs/review-records/PR-712-review.md`)

* **H-1 (High, FIXED in 0066 before any authorization):** the version insert guard now pins `TxId = txid_current()`; the tax-row guard refuses a row that is not a row of the version's approved draft (same tax, recoverability, account) and refuses once the version holds its `TaxCount` rows, so an approved version can never gain rows, after `SET CONSTRAINTS ALL IMMEDIATE` or through a forged transaction id. Test `H1_...` covers both ways. The same vector in the sales mapping 0049 is pre-existing and outside this PR (recommended separate check).
* **L-1 (rejection independence):** a rejection creates no version and no accounting effect; D-206 names only the approver. Recorded, not changed (follow-up if the owner wants an independent rejecter).
* **L-3:** owner question Q8 above.
* **L-4 (BINDING acceptance item of S4, tracker row):** the account rules are judged only when a version is written. The S4 consumer MUST re-judge every account of the effective version with `PurchaseAccountingRule.FnAccount` (or its successor) at posting time and refuse (`purchase_mapping_account_invalid`, TEAM name) when it no longer passes (a later inventory accounting version, cash account or party role may name the account; the account may be deactivated). S4 is not mergeable without that test.
* **L-5:** a draft can reach status 3 by direct SQL without its version in the same transaction; no accounting effect while every version insert is fully guarded (a later insert is also bound to the draft's content). Recorded; optional hardening (xmin fence on the status-3 update) for a later reviewed migration.
