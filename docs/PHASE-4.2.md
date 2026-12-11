# Phase 4.2: Licensing and Trial - EXECUTION PLAN (docs only)

Status: plan, 2026-12-11. Invents no requirement; every item cites its source. Class: **Critical**. Roadmap row: `docs/ROADMAP.md` Phase 4.2 (system DB, prerequisite 3.17). Routine choices below are D-048 defaults; only section "Owner questions" is owner-reserved.

## Sources (scope)
* SRS 15 (licences and Trial), SRS 19.6 / rule 6 (drafts are never lost on expiry or disconnect), SRS 17 (cross-database atomicity is NOT assumed between a company DB and `Hasm_System`), ARCHITECTURE 11 (sessions).
* D-036 (Trial: no key, no expiry, 1 company / 2 users / 1 branch / 1 warehouse / 100 posted business transactions, basic modules), D-215 (OD-12/T-2, counted unit), D-233 (4.4-Q4, entitlement vs maintenance), D-273 (final wizard needs keyless Trial, activation, perpetual and subscription, online and offline; no bypass or placeholder), OD-10 (attachment quota is a configurable policy value; 4.2 picks and publishes a default).
* Hook delivered by 3.13-S3a: `IPostedBusinessTransactionCounter.RecordOnceAsync(work, kind, sourceId)` in `src/backend/Hasm.Infrastructure/Commercial/PostedBusinessTransactionCounter.cs` (no-op today; contract: inside the posting transaction, idempotent per (kind, sourceId), fail closed). Open O-4 of `docs/PHASE-3.13-D272-INVARIANT-DESIGN.md` (delivery vs its later invoice: one count).

## Approved scope (ROADMAP 4.2 deliverables, verbatim intent)
Signed licences; named / concurrent seats with heartbeat and lease; annual / perpetual entitlement; read-only (read + export, drafts kept) on subscription expiry; perpetual maintenance expiry does not stop an owned version; 36-month security/defect support per supported major with advance end-of-support notice (SRS 15); online and offline activation; transfer or replacement only through HASM technical support; Trial limits and module restrictions (no designers, multi-currency, cheques, company aggregation); read/export after the limit; upgrade keeps data; one count per session regardless of browser tabs; Trial counter wired to the 3.13 hook.
Not in scope: installer wizard (4.5), signed updates (4.4), UI screens (Codex track), commercial pricing, HASM support portal/server.

## D-048 technical defaults (recorded in `docs/DECISIONS.md` at S1)
* Trial counter state lives in the COMPANY DB, written inside the posting transaction by the hook (SRS 17: no distributed atomicity); licence and seat state live in `Hasm_System`. Counting is atomic under concurrency (row lock or conditional UPDATE on a single counter row; D-215).
* Enforcement is server-side only (CLAUDE.md: security logic never frontend-only); both clients get the same refusal codes.
* Licence file: signed (asymmetric, verification key only in the product; private key never in the repo; scheme reuses the P9 ECDSA P-256 decision as the default, subject to security review). Unknown/expired/tampered file fails closed to Trial limits, never to unlimited.
* Heartbeat and lease timeout configurable with safe defaults; attachment-quota default chosen and published (OD-10).
* Counted unit: D-215 text applied as written. Opening-data imports: NOT counted by default reading of D-215 (not named) but flagged for owner review (INTEGRATION-STATUS A-5); implementation keeps the kind list as a small table-free allow-list so a decision changes one place.

## Slices
| Slice | Content | Class | Migration (class, number) | Starts now? |
|---|---|---|---|---|
| S0 | Detailed design: tables, signing format, refusal codes, kind list for the counter (ties O-4), threat model | Critical (docs) | none | YES (needs no owner answer) |
| S1 | Licence model + verifier: signed-licence parse/verify, entitlement evaluation (named/concurrent, annual/perpetual, maintenance, support window), pure and DB-less, fail closed to Trial | Critical | none | YES |
| S2 | Licence/seat/lease/heartbeat tables in `Hasm_System`, session-seat counting (one per session, tabs not duplicated), release by timeout | Critical | system, likely Class B (new tables/triggers; exact-SQL owner authorization per ODP-01), next free system number from INTEGRATION-STATUS at start | after S1; migration needs authorization |
| S3 | Trial counter table + real `IPostedBusinessTransactionCounter` (atomic, idempotent, replay-safe, 100-limit refusal after which posting is refused but read/export works) | Critical | company, likely Class B, number allocated in INTEGRATION-STATUS | design YES; migration needs authorization; needs 3.17 merged for the final call-site list |
| S4 | Trial restrictions gate: shared policy service (1 company/2 users/1 branch/1 warehouse, module deny list) called by existing create paths | Critical | none (policy over S2/S3 data) | after S2 |
| S5 | Read-only mode on expiry (reads, exports, drafts allowed; post/approve refused), maintenance vs version entitlement (D-233) | High | none | after S1, S4 |
| S6 | Activation: online request/response contract and offline challenge-response file; transfer/replace requires HASM support (admin command only, audited, uses 4.1 independent approval) | Critical | none or system addendum (decided at S0) | after S2; remote endpoint itself owner-reserved (Q2) |
| S7 | Call-site integration of the counter in later posting phases (3.19, 3.20, 3.21, 3.22, 3.27) | High | none | each in its own phase PR |
| S8 | Attachment quota default (OD-10) and enforcement hook with 3.12 quota work | Medium | none | after S3 |
| S9 | Full concurrency + security test suite, independent review, evidence | Critical | none | last |

## Dependencies
3.17 for the final counted call sites (hook exists now, S0/S1 independent); 4.1 approval framework (S6 transfer); 4.5 wizard consumes S6 (not a prerequisite); 4.4 packaging unaffected.

## Security considerations
Private signing key custody (never committed, offline, rotation runbook with 4.6); signature and rollback/replay protection (serial, issue date, anti-downgrade); clock tampering (use server time, monotonic checks); a licence cannot grant another company's data; bypass tests from both clients (direct API, second tab, two sessions); error responses neutral; audit events for activate/replace/expire; no secret in logs (4.6 redaction); lease release cannot be forged by another session.

## Completion criteria
Mandatory tests (ROADMAP): PostgreSQL concurrency tests (N parallel postings at 99/100 count exactly once; replay does not recount; tabs of one session one seat) and security tests (tampered, expired, downgraded, wrong-product licence; Trial limit not bypassable via API, either client, or importing); drafts retained after expiry; Trial-to-paid upgrade keeps data; registry/migration counts reconciled. Independent full-diff review per slice; S1, S2, S3, S4, S6 get an **Opus security/accounting review** (Critical); exact-head CI green; tracker rows updated.

## API contract for Codex (frontend), to agree in `docs/COORDINATION.md` before UI starts
`GET /license/status` (edition, limits, usage counts, expiry/maintenance dates, read-only flag, support-end notice); `POST /license/activate/online|offline` (file upload, challenge download); admin-only seat list and release; stable refusal codes (`trial_limit_reached`, `license_read_only`, `module_not_licensed`, `seat_limit_reached`) with bilingual message keys. UI: status panel, Trial banner/usage, activation dialog, read-only banner; all Codex-owned.

## Owner questions (owner-reserved only)
* **4.2-Q1 Opening-data imports and Trial count** (INTEGRATION-STATUS A-5): recommend NOT counted (not user-originated per-transaction; D-215 silent). Needs confirmation or a different rule.
* **4.2-Q2 Licence authority and keys:** who generates/holds the licence signing private key, and is there a HASM-side issuing/activation service in Release 1 (commercial and legal); 4.2 builds only the verifier, the client side and an offline file format until answered. Recommend: offline-file issuing by a separate tool outside this repo.
* **4.2-Q3 Exact-SQL authorization** of the system (S2) and company (S3) migrations when drafted (ODP-01).
Everything else (numbers for heartbeat, lease, quota, kind list mechanics) is a D-048 default.
