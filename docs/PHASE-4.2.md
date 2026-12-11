# Phase 4.2: Licensing and Trial - EXECUTION PLAN (docs only)

Status: plan, 2026-12-11. Invents no requirement; every item cites its source. Class: **Critical**. Roadmap row: `docs/ROADMAP.md` Phase 4.2 (system DB, prerequisite 3.17). Routine choices below are D-048 defaults; only section "Owner questions" is owner-reserved.

## 2026-12-11 owner directive: central activation architecture (D-566; read FIRST)
The owner directive of 2026-12-11 (Trial / Perpetual (primary) / Annual Subscription, central License Management and Activation Service with an Admin Portal, installation-bound signed entitlements) SUPERSEDES the offline-only licensing proposals of this plan. The authoritative design is **`docs/PHASE-4.2-LICENSING-ARCHITECTURE.md`**; Azure hosting/IaC options: `docs/LICENSING-AZURE-OPTIONS.md`; UI contracts: architecture section 7.7 (Codex task UI-LIC-1, `docs/COORDINATION.md`). Superseded here (kept below only as history): the 4.2-Q2 recommendation "offline-file issuing by a separate tool outside this repo" (answered by the directive: a central service, keys under owner control in managed signing), slice S6 "remote endpoint owner-reserved", the S1 rules "clock regression falls to Trial" and "unentitled newer major falls to Trial" (now effective-time high-water and version-not-entitled read-only), and 4.2-Q1 (the directive excludes approved master-data imports and genuine opening-data migration from the Trial counter; ordinary transactions imported through any path count). Q3 (exact-SQL authorization of migrations) stays open.

| New slice | Replaces | Content (architecture section 11) | Start now? |
|---|---|---|---|
| L1 | S1 (HLIC1 inert, never shipped) | `HLIC2`/`HSTS2` entitlement and status token, key set and allow-list, version rule, effective time | YES |
| L2 | new | installation identity, OS key storage adapters, proof of possession, protected local state | YES |
| L3a / L3b | S6 (remote part) | central service core and API / its schema (CLS migration track, exact SQL authorized) | L3a YES; L3b after authorization |
| L4a / L4b / L4c | S4 / S2 / S3 + S7 | licence state and guards / system tables (Class B) / Trial counter tables and call sites (Class B) | L4a YES (inert); L4b, L4c after Q3 |
| L5 | S5 | subscription and perpetual state machines (pure) | YES |
| L6 | S6 (client part) | activation client flows and local licence API | after L1, L2 |
| L7 | S6 (transfer) | admin API, roles, audit, transfer, compromised code, key admin | after L3a |
| L8 | new | Azure options and IaC plan (document only; no provisioning) | separate agent |
| L9 | API contract section | Codex UI-LIC-1 (HASM screens) and UI-LIC-2 (admin portal) | contracts ready |
| L10 | S9 (S8 attachment quota unchanged) | full concurrency and security suite, evidence | last |

**History below (2026-12-11 morning plan and the S0/S1 note, unchanged; read with the supersessions above).**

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
* **4.2-Q1 (ANSWERED 2026-12-11 by the owner directive, D-566: master-data imports and genuine opening-data migration NOT counted) Opening-data imports and Trial count** (INTEGRATION-STATUS A-5): recommend NOT counted (not user-originated per-transaction; D-215 silent). Needs confirmation or a different rule.
* **4.2-Q2 (SUPERSEDED 2026-12-11 by the owner directive, D-566) Licence authority and keys:** who generates/holds the licence signing private key, and is there a HASM-side issuing/activation service in Release 1 (commercial and legal); 4.2 builds only the verifier, the client side and an offline file format until answered. Recommend: offline-file issuing by a separate tool outside this repo.
* **4.2-Q3 Exact-SQL authorization** of the system (S2) and company (S3) migrations when drafted (ODP-01).
Everything else (numbers for heartbeat, lease, quota, kind list mechanics) is a D-048 default.

## S0 design note, threat model and counter kind list (2026-12-11, D-560; D-048 defaults only; Q1-Q3 stay owner-reserved)
**Status of this note:** design for S1-S3; S1 (pure verifier and evaluator, `src/backend/Hasm.Infrastructure/Licensing/`) is implemented INERT: nothing registers or calls it, no endpoint, no migration; the existing Trial/licence behaviour is unchanged.

### Signing format (S1, implemented)
* One line: `HLIC1.` + base64url(payload) + `.` + keyId + `:` + base64url(signature); exactly one signature; max 4096 characters. Payload = canonical UTF-8 JSON, fixed property order, all values strings, no whitespace, UTC second-precision times; the decoder re-encodes and requires byte equality (duplicates, escapes, reordering, leading zeros, odd times refused).
* Signature = ECDSA P-256 over SHA-256 of `"HASM-LICENSE-v1" 0x00 payload` (domain separated from the DR token `HASM-DR-TOKEN-v1`), IEEE P1363 64 bytes, LOW-S only (the signer must normalise s to n-s when s > n/2, n/2 = 7FFFFFFF800000007FFFFFFFFFFFFFFFDE737D56D38BCF4279DCE5617E3192A8); verification key SPKI DER, curve OID 1.2.840.10045.3.1.7, no trailing bytes. Scheme follows the P9/D-557 decision as the 4.2 plan states, subject to the independent security review.
* Signed fields: product, edition, kind (`subscription` | `perpetual`), seatMode (`named` | `concurrent`), seats (1..100000), installationId, serial (anti-downgrade), ownedMajor (perpetual: 1..99; subscription: 0), issuedAt, notBefore, subscriptionEnd (subscription only), maintenanceEnd (perpetual only). Every part of the runtime expectation (product, edition, installation, minimum serial, clock high-water mark, app major) is bound to a signed field or checked against one. No personal data (licensee name) is in the file.
* Verification key custody: the key is distinct from every other purpose key (the verifier refuses a key whose fingerprint is in a caller-supplied reserved set, e.g. the DR custodian keys); the private key never exists in this repository (4.2-Q2 owns who holds it); rotation joins the 4.6 key-rotation runbook.
* Refusal codes (stable): `license_malformed`, `license_signature_invalid`, `license_unknown_key`, `license_key_invalid`, `license_wrong_product`, `license_wrong_edition`, `license_wrong_installation`, `license_window_invalid`, `license_not_yet_valid`, `license_downgraded`, `license_clock_regression`, `license_verification_error`; evaluation codes `license_active`, `license_subscription_expired`, `license_maintenance_expired`, `license_version_not_entitled`. The plan's API codes `trial_limit_reached`, `license_read_only`, `module_not_licensed`, `seat_limit_reached` belong to S2-S5.
* Evaluation (D-048 defaults, `LicenseEvaluator`): any refusal yields Trial limits (D-036: 1 company, 2 users, 1 branch, 1 warehouse, 100 posted transactions), never unlimited. Subscription: licensed until `subscriptionEnd`, then read-only (reads, exports, drafts kept, no posting). Perpetual: never read-only; the running major is entitled when `appMajor <= ownedMajor` or maintenance is active (D-233: expired maintenance never disables an owned version; a newer major without maintenance falls to Trial `license_version_not_entitled`). Support window: 36 months per major (`SupportWindow`, SRS 15); the end-of-support notice period is S5.
* Clock rule: the caller supplies a persisted high-water mark; `now < highWater - 60 s` refuses (`license_clock_regression`) and falls to Trial; the new mark never moves backwards and only advances from server time or a verified issue date. `issuedAt` gets no skew, `notBefore` 60 s. Persisting the mark and the highest accepted serial is S2 (system DB; migration needs ODP-01 authorization, Q3).

### Threat model (S1 scope)
| Threat | Mitigation | Test |
|---|---|---|
| Edit a field (seats, end date, edition) | ECDSA over the exact canonical bytes; strict canonical decode | tamper each of the 12 fields |
| Signature malleability (r, n-s) | low-S required | high-S twin refused although mathematically valid |
| Wrong curve / garbage / RSA / trailing-byte key | curve OID and import-length checks, `license_key_invalid` | wrong-curve tests |
| Cross-protocol reuse (DR token or raw signature) | domain prefix; distinct reserved keys | domain-separation, reserved-key tests |
| Licence for another product, edition or installation | signed fields compared with the expectation | wrong-product/edition/installation tests |
| Replay of an older licence after a newer one | `minSerial` | downgrade tests |
| Clock rollback to extend a subscription | persisted high-water mark | clock-regression tests |
| Oversize / hostile input (DoS) | 4096-char cap, single signature, no I/O | oversize/malformed tests |
| Information leak | stable codes only; audit sink gets code, sanitised serial and key id; exceptions never surfaced | audit/hostile-input tests |
| Accidental production wiring | whole-word scan of `src/backend` outside `Licensing/` (and Api/Admin hosts) | scan test |
Out of scope here (later slices): seat forging and lease release (S2), counter races (S3), bypass through API or a second tab (S4), activation transfer (S6).

### Counter kind list (S3 mechanism; ties O-4; NOT a business decision)
The kind list is a small table-free allow-list in code (one place changes with a decision). Today exactly one kind has a call site: `commercial_direct_outbound` (3.13-S3c, direct-mode invoice approval). Further kinds are added only by their own call-site PRs (S7: 3.19, 3.20, 3.21, 3.22, 3.27) and only for events D-215 counts (a unique, user-originated posted business transaction, counted once at its first posting; never replay epochs, automatic compensation journals or system entries; a separate user-originated posted reversal or adjustment counts only if itself independent). The one-transaction-per-chain mapping for delivery plus invoice (O-4, D-273: no loophole via missing invoices) is decided in S3 from the chain model of `docs/PHASE-3.13-D272-INVARIANT-DESIGN.md`; opening-data imports stay NOT counted pending Q1. Unknown kinds fail closed (the hook already refuses a blank kind).
