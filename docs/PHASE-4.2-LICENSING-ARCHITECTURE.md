# Phase 4.2: Licensing and central activation architecture (authoritative design, docs only)

Status: design, 2026-12-11, decision D-566. Source: **owner directive of 2026-12-11** (licensing and central activation for Phase 4.2 / Release 1; the owner's full text in the lead conversation is authoritative, this document only implements it). It SUPERSEDES the offline-only parts of `docs/PHASE-4.2.md` (4.2-Q2 recommendation "offline-file issuing by a separate tool", S6 "remote endpoint owner-reserved") and amends the team decision D-560 (sections 3.4 and 12). Owner decisions D-036, D-215, D-233, D-273 and SRS 15 stay in force; where this design reads them more precisely it says so and section 12 lists amendment PROPOSALS, never silent overrides. Not authorized and not done here: Azure provisioning, deployment, production keys, protected migrations (exact SQL), protected CI, final prices. Azure hosting options and IaC: `docs/LICENSING-AZURE-OPTIONS.md` (separate document, not duplicated here). UI/UX: Codex (`docs/UI-UX-MODERNIZATION-BATCH.md`, issue 741); this document defines contracts only.

Decision classes used below: **[M]** MANDATORY (owner directive or earlier owner decision), **[E]** ENGINEERING default under D-048 (reversible, recorded in D-566), **[O]** OWNER-RESERVED (section 13), **[P]** PROTECTED (needs an exact owner authorization: migrations, protected CI files).

## 1. Requirements (source: owner directive 2026-12-11 unless stated)
| ID | Requirement | Satisfied by |
|---|---|---|
| R-1 | Three models: Trial, Perpetual (primary), Annual Subscription | 3; signed `model` field 4.2 |
| R-2 | Trial: unlimited duration, 1 company, 2 users, 1 warehouse, 1 branch, 100 counted posted transactions, no code, no mandatory internet (also D-036, SRS 15) | 3.1, 7.1, 7.6 |
| R-3 | Trial counter excludes approved master-data imports and genuine opening-data migration; ordinary transactions imported through ANY path count when posted | 7.6 (counter at the domain posting chokepoint, import boundary) |
| R-4 | Counter not circumventable by retries, reversals, imports, DB restore, installation reset, alternative posting paths; approved correction/recovery workflows preserved | 7.6, 8 (T-14..T-18), residuals 8.1 |
| R-5 | Perpetual: permanent rights to entitled versions; rights, updates, maintenance, support, subscription expiry are separate fields | 4.2, 4.4 |
| R-6 | Perpetual: maintenance/update/support expiry NEVER disables a legitimate installation; no hidden time-based shutdown | 3.2 invariants P-1..P-4; tests 10 |
| R-7 | Perpetual: initial central activation; NO periodic verification afterwards; runs offline indefinitely, also if the service is gone | 3.2, 6.3 (no call after activation) |
| R-8 | Subscription: secure renewal, periodic online verification, configurable offline grace, reviewable expiry state machine, read-only + backup + export, never data loss or hostage | 3.3 |
| R-9 | Everything commercial configurable (prices, durations, eligibility, grace, features, upgrade pricing) | central `plan` catalogue 5.2; signed values, no constants in the product except fail-safe floors |
| R-10 | Separate central License Management and Activation Service + Admin Portal; licensing data only; minimum metadata | 5, 9 |
| R-11 | Cryptographically strong unique activation codes; atomic max-activation enforcement under concurrency | 6.1, 6.2 |
| R-12 | Signed entitlement bound to a cryptographic installation identity (key pair, proof of possession, OS-protected storage, TPM where available; not fingerprints, not plaintext ids) and the licence id | 4, 6 |
| R-13 | Local backend verifies with trusted public keys, rejects forged/altered/mis-bound; enforces companies, users/sessions, installations, features in AUTHORITATIVE backend controls | 4.3, 7 |
| R-14 | Protection against copied licence files, code reuse, replay, activation races, tampering, cloning, clock manipulation; honest residual limitations | 8, 8.1 |
| R-15 | Standalone: bound to local installation. Server: server activated, companies and concurrent sessions enforced locally; clients need no activation unless entitled otherwise | 4.2 `deployment`, 7.3 |
| R-16 | Ownership (licence) distinct from activation records | 4.1 |
| R-17 | Admin portal functions (customers, licences, codes hashed, limits, features, versions, maintenance, renewal, upgrades, history, replacement, controlled transfer, compromised-code replacement keeping perpetual entitlements, audited) | 5.3 |
| R-18 | Transfer and disaster recovery (hardware, OS reinstall, server migration, restore, lost devices; owner-assisted; identity verification); retries/reinstall/restore of the same installation consume no slot | 6.4, 6.5 |
| R-19 | Central upgrades (companies, users, modules, versions) without customer-specific binaries | 6.3 refresh; one binary, entitlement-driven |
| R-20 | Multiple key ids, rotation preserving old perpetual entitlements; private keys owner-controlled, never in apps/installers/config/source/dev artifacts; prefer managed signing (Azure Key Vault) | 4.5 |
| R-21 | No Azure provisioning, deployment or production keys; dev/test with non-production keys and synthetic identities | 11 (slices), test keys generated in tests only |
| R-22 | SRS 15: named/concurrent, one count per session (tabs not duplicated, Web + Desktop = 2), heartbeat/lease configurable; transfer only via HASM support (not self-service); 36-month support per major | 7.2, 6.4 (support-initiated only) |
| R-23 | D-233: owned version never disabled by maintenance expiry; new feature versions follow maintenance or subscription | 4.4 |
| R-24 | D-215: counted unit (unique, user-originated, first successful posting; cancellation no refund; atomic) | 7.6 |

## 2. Components and trust boundaries
* **Central Licensing Service (CLS)** [M]: separate deployable (`Hasm.Licensing.Service`, own solution folder, own database, own keys; it never references `Hasm.Infrastructure` company/system DB code) [E]. Talks only to HASM installations (activation API) and to the portal (admin API). Signing through an `IEntitlementSigner` abstraction: Azure Key Vault (managed HSM or Premium, non-exportable EC P-256 key) in production [E, hosting per `docs/LICENSING-AZURE-OPTIONS.md`], an in-process test signer with generated keys in tests only.
* **Admin Portal** [M]: web front end over the CLS admin API (UI: Codex, task UI-LIC-2); staff sign-in through the identity provider with phishing-resistant MFA [E].
* **HASM installation**: the existing backend (Standalone desktop backend or Server) holds the installation key, the entitlement and the licence state in `Hasm_System`; all enforcement is here [M]. Browser and Tauri clients only display state (both clients, one shared UI) [M, CLAUDE.md].
* The CLS never receives company, accounting, inventory, invoice, journal, user or usage data (section 9) [M].

## 3. Models and state machines
Effective time `t_eff = max(system clock, persisted high-water, latest signed server time)` [E]: a clock moved backwards gains nothing and never by itself downgrades a licence (replaces D-560's "regression falls to Trial", section 12). Every state keeps ALL data readable, exportable and backupable; no state deletes, encrypts, hides or corrupts data [M].

### 3.1 Trial (no activation)
States: `TRIAL_ACTIVE` (counter < 100) -> `TRIAL_LIMIT_REACHED` (counter = 100: new counted postings refused `trial_limit_reached`; reads, reports, exports, backup, drafts, master data within Trial limits, and corrections of already counted transactions allowed (7.6)) -> `LICENSED` (perpetual/subscription activation; data kept, SRS 15 "upgrade keeps data"). No time component. An installation whose usage exceeds Trial limits (e.g. a licence later lost or invalid) is `UNLICENSED_OVER_LIMIT` = read-only, never "hide the extra companies" [E].

### 3.2 Perpetual (primary model)
States: `NOT_ACTIVATED` (Trial rules) -> activation -> `PERPETUAL_ACTIVE`. Sub-flags (not states, no capability loss): `updates_active` (t_eff < updatesUntil), `support_active` (t_eff < supportUntil). Version check (4.4): running build entitled -> `PERPETUAL_ACTIVE`; running build NOT entitled (installed a newer major outside the update window) -> `PERPETUAL_VERSION_NOT_ENTITLED` = read-only + export + backup, with the remedy "reinstall an entitled version or renew" (the 4.4 updater refuses such an update beforehand) [E; D-560 fell to Trial, amended].
Invariants: **P-1** no field of a perpetual entitlement causes any capability loss as time passes (it has no expiry: `validUntil` is absent and the verifier refuses a perpetual payload that carries one). **P-2** no network call is required after activation, ever; CLS unavailability or shutdown changes nothing. **P-3** clock changes cannot change a perpetual state (version entitlement compares signed DATES of the build with signed dates of the entitlement, not the clock). **P-4** revocation in the CLS affects only future refreshes; an issued perpetual entitlement stays valid offline (residual 8.1).

### 3.3 Annual subscription (independently reviewable state machine)
Inputs: entitlement fields `paidThrough`, `expiryGraceDays` (0..3650), `verifyIntervalDays` (1..3650; 0 refused), `offlineGraceDays` (0..3650), `renewalNoticeDays` (0..3650) (all signed, configurable per plan [M R-9]; defaults [O] Q-3) and the latest VERIFIED signed **status token** (6.3) with `paidThrough`, `checkAfter`, `offlineUntil`, `status` (`good` | `suspended` | `cancelled`). As implemented (L5, `SubscriptionStateMachine` in `EntitlementVerifier.cs`, D-569): `paid = max(entitlement.paidThrough, token.paidThrough)` (a renewal wins); `expiryEnd = paid + expiryGraceDays`; without a token the last verification is the entitlement's `issuedAt`, so `checkAfter = issuedAt + verifyIntervalDays`, `offlineUntil = checkAfter + offlineGraceDays`; a token supplies its own `checkAfter`/`offlineUntil`; a token with `checkAfter > offlineUntil` or an unknown status counts as `invalid` (fails closed to `SUB_SUSPENDED`). Output: a state and a `Capability` (`Full` | `ReadOnly` | `TrialRules`); no consumer may grant rights from anything but `Capability`.

| State (`SubscriptionState`) | Condition (evaluated in this order, first match) | Capability |
|---|---|---|
| `SUB_NOT_ACTIVATED` | no valid entitlement (evaluated before the machine) | `TrialRules` (3.1) |
| `SUB_READ_ONLY_EXPIRED` (`ReadOnlyExpired`) | t_eff >= expiryEnd, or status `cancelled` and t_eff >= paid (a cancelled subscription keeps FULL until `paid`, no expiry grace) | `ReadOnly` |
| `SUB_READ_ONLY_UNVERIFIED` (`ReadOnlyUnverified`) | t_eff >= offlineUntil | `ReadOnly` |
| `SUB_SUSPENDED` (`Suspended`) | status not `good` and not `cancelled` (i.e. `suspended`, unknown, or `invalid` token) | `ReadOnly`; lifted by the next good token |
| `SUB_EXPIRY_GRACE` (`ExpiryGrace`) | t_eff >= paid | `Full`; banner every session |
| `SUB_VERIFY_DUE` (`VerifyDue`) | t_eff >= checkAfter | `Full`; background verification, banner |
| `SUB_RENEWAL_NOTICE` (`RenewalNotice`) | t_eff >= paid - renewalNoticeDays | `Full`; notice |
| `SUB_ACTIVE` (`Active`) | otherwise | `Full` |

A suspended or cancelled subscription receives a signed `HSTS2` token carrying that status from `/status` (L3a review M3); activation and entitlement refresh are refused `licence_suspended`; a perpetual `/status` stays an error. HSTS2 verification itself is still open (L1 notes, "not yet implemented").

Transitions: any state -> re-evaluated on every request-time check (cached at most 60 s [E]) and on each status token/entitlement import; a new token with later `paidThrough` (renewal, online or offline import) moves READ_ONLY_* / EXPIRY_GRACE / VERIFY_DUE back to ACTIVE immediately; nothing moves to a deleting or locking state (none exists).
**READ-ONLY set** [M, owner decision D-577 / Q-4 of 2026-12-11, supersedes the earlier "save the in-progress draft" wording]: sign in, read every company/screen/report, export (all formats), backup, licence screens and licence recovery (renew, import token, activation refresh) [owner text D-577]; verified restore of the installation's OWN backup, which keeps every floor [E: DESIGN READING carried over from the earlier 3.3 text, NOT part of the owner's D-577 text; L4a delta review L10; the owner may remove it]. An EXISTING in-progress draft is PRESERVED when the state changes (SRS 19 rule 6: never lost, deleted or hidden), but no new draft is created and no draft is edited further. Refused with `license_read_only`: new or edited drafts, posting, reversals/corrections, approval/execution of documents, imports, master-data and business-data writes, new companies, users, branches, warehouses. This licence read-only mode is DISTINCT from Trial limit reached (3.1, 7.6): there (strict reading, L4a review M1, D-048) allowed ONLY reading/reporting/export/backup/licence, linked corrections, draft create/edit, master-data management and master/opening-data imports within the Trial limits; refused `trial_limit_reached`: counted postings, document approvals, other business-data writes, business-affecting settings and ordinary-transaction imports. Implemented as `LicenceEnforcementPolicy` (L4a; acceptance tests AT-L4A-Q4-01..03).
Invariants: **S-1** monotone: t_eff never decreases (high-water persisted in `Hasm_System` and in the protected local state file 6.6). **S-2** totality: exactly one state for any input (table order). **S-3** no transition deletes or rewrites data. **S-4** capabilities depend only on the state, never on the client. **S-5** a renewal always restores FULL without reinstall. **S-6** grace values come only from signed fields; missing/invalid -> the CLS refuses to issue (no product-side default above a hard floor of 0) [E]. Tests: exhaustive table-driven model test over boundary instants (section 10).

## 4. Entitlement data model
### 4.1 Licence vs activation [M R-16]
* **Licence** (CLS, ownership): licenceId (random 128-bit), customerId, plan reference and SNAPSHOT of configurable terms, model, deployment, maxActivations, maxCompanies, seatMode/seats, features, permanentMajor, updatesUntil, supportUntil, paidThrough (subscription), status, history (renewals, upgrades). Owned by a customer; may have 0..n activations.
* **Activation** (CLS, binding): activationId, licenceId, installation public key + thumbprint, installationId, deployment, keyProtection class, state (`active`, `released`, `lost`, `revoked`, `superseded`), firstSeen/lastSeen (coarse), entitlementSerial (monotonic per activation), slot accounting flag.
* **Entitlement** (signed document issued per activation; held locally) and **status token** (subscription only, short-lived, signed).

### 4.2 Signed entitlement format v2 (`HLIC2`) [E, builds on D-560 and the S7 review lessons]
Line format `HLIC2.` + b64url(payload) + `.` + keyId + `:` + b64url(sig), one signature, max 8192 chars. Canonical JSON exactly as v1 (fixed order, all values strings, no whitespace, UTC seconds, re-encode byte equality). Signature ECDSA P-256 / SHA-256 over `"HASM-ENTITLEMENT-v2" 0x00 payload`, P1363 64 bytes, LOW-S (CLS normalises the Key Vault signature: s > n/2 -> n-s). Status token: same envelope, prefix `HSTS2.`, domain `HASM-STATUS-v2`; activation proofs use `HASM-ACT-PROOF-v1` (6.1); domains are distinct from `HASM-LICENSE-v1` and `HASM-DR-TOKEN-v1`.
Fields (all signed): `format`="2", `product`, `licenceId`, `activationId`, `serial`, `model` (`perpetual`|`subscription`), `deployment` (`standalone`|`server`), `installationId`, `installationKey` (SHA-256 thumbprint of the installation SPKI), `edition`, `features` (sorted, comma-joined feature codes), `maxCompanies`, `seatMode` (`named`|`concurrent`), `seats`, `clientActivation` (`none`|`required`), `permanentMajor`, `updatesUntil`, `supportUntil`, `paidThrough`, `expiryGraceDays`, `verifyIntervalDays`, `offlineGraceDays`, `renewalNoticeDays`, `issuedAt`, `notBefore`. Perpetual: subscription fields empty and must be empty; subscription: `permanentMajor`="0". No customer name, e-mail or personal data [M].
Grammar as implemented (L1, `EntitlementCodec`; the service mirrors it, golden vectors under `tests/licensing/vectors`; detail `docs/PHASE-4.2-L1-NOTES.md`) [E, D-569]: base64url strict (alphabet `A-Za-z0-9-_`, no padding, length mod 4 != 1, decode must re-encode to the identical string); keyId `[A-Za-z0-9_-]{1,64}`; numbers decimal digits only, no sign or leading zero; `serial` a 64-bit value >= 1 on BOTH sides (no int32 cap); licenceId/activationId `[A-Za-z0-9_-]{8,64}`; seats 1..100000, maxCompanies 1..10000; features sorted, unique `[a-z0-9_]{1,32}`; installationKey 64 lower-case hex; `installationId` = `HI-` + 32 hex (6.1); perpetual: permanentMajor 1..99 and `updatesUntil` AND `supportUntil` REQUIRED, `paidThrough` and the four day counts empty; subscription: permanentMajor "0", updatesUntil/supportUntil empty, paidThrough required, day ranges as 3.3; `issuedAt <= notBefore`, subscription `notBefore < paidThrough`.
S7/D-560 lessons applied: bind EVERY expectation part (product, installation id AND key thumbprint, activationId, minimum serial per activation, app build dates) and refuse when an expected field is empty; validate enum membership and field/model consistency (S7 finding 9: a signed `kind` that is never checked); no skew on `issuedAt`, 60 s on `notBefore`; audit only codes, sanitised serial and key id; refusals never consume state; whole-word wiring scan and reflection pins keep inert slices inert; Windows CNG curve-OID export is a pre-release check (S7 finding 8, NOT VERIFIED).
### 4.3 Local verification [M R-13]
At startup, on import and every 60 s cache expiry: (1) verify envelope and signature against the embedded key set (4.5); (2) bound fields == local expectation; (3) **proof of local key**: sign a fresh random nonce with the installation key and verify it against `installationKey` (a copied file without the key fails `license_wrong_installation`); (4) serial >= stored highest serial for this activation (anti-downgrade); (5) evaluate the model state machine. Any failure -> Trial rules, or `UNLICENSED_OVER_LIMIT` read-only when data already exceeds Trial limits (3.1).
### 4.4 Version entitlement (D-233 semantics) [M R-5, R-23; rule E]
Each build carries signed release metadata from the 4.4 release manifest: `major`, `majorGaDate` (first general-availability date of that major). The running build is entitled iff `major >= 1` AND (`major <= permanentMajor` OR `majorGaDate <= updatesUntil`) (a build major < 1 is never entitled; subscription: OR model = subscription in FULL state). Consequences: every patch (security/bug fix) of an owned major is entitled forever (D-233, SRS 15 36-month support is the vendor's support promise, not a runtime gate); a major released while updates were active stays entitled permanently after maintenance lapses; no clock is involved. On renewal the CLS raises `permanentMajor` in the refreshed entitlement [E].
### 4.5 Keys, ids, rotation [M R-20; E]
* Entitlement signing keys `lic-YYYY-n` (P-256) live only in Key Vault (or an owner-held offline HSM), owner-controlled, non-exportable; never in source, installers, config or dev artifacts. Tests generate throwaway keys at run time; a scan test refuses committed private keys (existing secret scan + a test).
* The product embeds the PUBLIC key set; keys are never removed from the set while a perpetual entitlement signed by them can exist (= never, except compromise). Rotation: new key added in a release, CLS switches signing; old entitlements keep verifying.
* Compromise of key K (**MANDATORY design correction, D-569**, replacing the earlier (activationId, serial) allow-list, which anyone holding K could forge for an allow-listed pair; HIGH finding of the L1 review): the new release marks K `compromised`. Entitlements signed with K are accepted ONLY if the lower-case hex SHA-256 of their EXACT canonical payload bytes (which cover licenceId, activationId, serial, installationId, the installation key thumbprint and every right) is in a signed allow-list that the CLS derives from its issue records (`entitlement_issue.payload_sha256`) and ships with the release or serves online; a K-signed file is NEVER accepted on a first import (activation id not yet known locally): such an installation obtains a re-issue under a good key (the CLS re-issues on next contact). Retired keys stay trusted for verification forever; only compromise changes that.
* **Status tokens and compromised keys (D-580):** a key marked `compromised` NEVER verifies an `HSTS2` status token (the allow-list above covers entitlements only; K-signed tokens would let a holder of K extend `paidThrough` or revive a suspended subscription). Such tokens stop counting and the installation falls back to its entitlement timers until a token under a good key arrives. Verified tokens must also satisfy `issuedAt <= serverTime <= checkAfter <= offlineUntil` and `serverTime <= t_eff + 1 h`; an authentic bound token with an unknown status is accepted and maps to `SUB_SUSPENDED` (3.3).
* **Release 1 licensing ACTIVATION BLOCKER (D-569):** no production activation, key generation for production or customer issuance until every High and Medium finding of the L1, L2 and L3a reviews is resolved AND an independent security re-review of the EXACT head of the integrated licensing code exists and is recorded. Status at 2026-12-11: allow-list correction implemented on `feature/4.2-l3a-local` (eac61f07) and in L1 notes; re-review NOT yet recorded. Residual: an installation that never updates keeps trusting K (8.1). A separate offline **root key** signs key-set manifests for out-of-band updates [E; ceremony in the 4.6 key runbook].

## 5. Central service and portal
### 5.1 Data (CLS database; own migration track, every schema change is [P] exact-SQL authorized)
`customer` (id, display name, contact e-mail, country; billing system of record is external), `plan` (configurable commercial template, versioned), `licence`, `activation_code` (licenceId, HMAC-SHA256(pepper, code), state, createdAt, invalidatedAt; the code is shown once), `activation`, `challenge` (single use), `request_log` (idempotency key -> response hash), `entitlement_issue` (serial, keyId, issuedAt, `payload_sha256`; the allow-list source, 4.5), `transfer_case`, `admin_audit` (append-only, hash-chained like the 4.6 audit export), `abuse_signal`. Pepper in Key Vault [E].
### 5.2 Configurable commercial catalogue [M R-9]
`plan`: model, deployment, default maxActivations, maxCompanies, seatMode/seats, features, maintenance/update months, support months, subscription term, grace and interval days, renewal notice, upgrade paths; prices only as opaque references (no price logic in HASM) [O Q-1]. A licence stores a snapshot so a later plan edit never changes issued rights [E].
### 5.3 Admin API and roles (base `/admin/v1`, portal only, MFA, every write audited with actor, reason and before/after)
| Role | May |
|---|---|
| `Owner` | everything incl. key ids, role grants, plan catalogue |
| `LicenceAdmin` | customers, licences, codes (issue, invalidate, replace), renewals, upgrades, approve transfers |
| `Support` | read; open transfer/recovery cases; verify customer identity checklist; cannot approve own case |
| `Auditor` | read-only incl. audit |

| Endpoint | Purpose |
|---|---|
| `POST/GET/PATCH /customers[/{id}]` | customer registration (minimum fields) |
| `POST /licences`, `GET /licences/{id}`, `PATCH /licences/{id}` | create from plan; limits, features, companies, seats, versions, maintenance (upgrade = PATCH + reason; refreshed entitlement served on next contact) |
| `POST /licences/{id}/renewals` | extend `paidThrough` / `updatesUntil` |
| `POST /licences/{id}/codes` / `POST /codes/{id}/invalidate` / `POST /codes/{id}/replace` | code once-display; invalidation never touches issued entitlements |
| `GET /licences/{id}/activations`, `POST /activations/{id}/revoke|mark-lost` | history; revoke stops refresh/status (subscription read-only after grace), never an offline perpetual |
| `POST /transfers`, `POST /transfers/{id}/approve|complete|reject` | 6.4; two-person (opener != approver) |
| `GET /audit?...` | filtered audit read |
| `GET/POST /keys` (Owner) | list key ids, start rotation, mark compromised, publish allow-list |

## 6. Activation protocol
### 6.1 Codes and installation identity
* **Activation code** [M R-11; format E]: 128 random bits (CSPRNG) + 2 check chars, Crockford base32, 5x5 groups `HASM-XXXXX-...`; stored only as HMAC; lookup by HMAC; attempts rate-limited per source and globally, uniform `activation_code_invalid` (no enumeration).
* **Installation identity** [M R-12; E]: on first start the backend creates an ECDSA P-256 key pair in protected storage; `installationId` = `HI-` + the first 32 lower-case hex of SHA-256(`"HASM-INSTALLATION-ID-v1" 0x00 SPKI`), derived from and recomputable from the public key (D-569, L2 decision; alternative random UUID rejected: needs a stored binding and can drift from the key; consequence: key loss = new identity = transfer case 6.4). Windows: CNG `Microsoft Platform Crypto Provider` (TPM 2.0, non-exportable) when present, else `Microsoft Software Key Storage Provider` machine key, non-exportable, ACL to the HASM service account (DPAPI-protected by Windows). Linux server: baseline (L2) is an AES-256-GCM key file 0600 in a 0700 directory owned by the service account, wrapped by a systemd credential (`LoadCredentialEncrypted=`, host/TPM-bound) or a mounted secret (containers); `/etc/machine-id` only with explicit opt-in (no secrecy); TPM 2.0 via tpm2-pkcs11 is a future adapter (NOT implemented). Windows adapters are NOT VERIFIED on Windows (tracker L2-WIN-VERIFY); detail `docs/PHASE-4.2-L2-NOTES.md`. `keyProtection` (`tpm`|`os`|`file`) is reported and may be required by a plan [E]. A persistent non-secret **local state file** (high-water time, highest serial, Trial high-water 7.6) is MACed with a key derived inside the same protected store [E].
* **Proof of possession** (challenge-response): `POST /v1/challenges` -> `{challengeId, nonce(32 B), expiresAt(+5 min)}`; every request is signed by the installation key: ECDSA P-256/SHA-256, P1363, low-S, over `"HASM-ACT-PROOF-v1" 0x00` + one canonical JSON object (all values strings, fixed order; byte-identical between client `ProofMessage` and service `ProofMessages`, pinned by tests). Field lists (D-569): **activate**: op, requestId, challengeId, nonce, activationCode, publicKeySpki (base64url), installationId, keyProtection, deployment, product, buildVersion, buildMajor, buildMajorGaDate; **refresh** and **status**: op, activationId, requestId, challengeId, nonce, entitlementSerial, buildVersion, buildMajor, buildMajorGaDate; **release**: op, activationId, requestId, challengeId, nonce, caseId. `op` (`activate`|`refresh`|`status`|`release`) prevents cross-operation replay; text 1..512 chars, strict UTF-8, no controls; nonce = base64url of exactly 32 bytes. The CLS recomputes `installationId` from the SPKI (`proof_invalid` on mismatch), verifies the signature, and consumes the challenge LAST and atomically: only for the installation id it was issued to, with that exact nonce (fixed-time compare), unexpired (5 min) and unused; a mismatch never consumes it. The offline `HACTREQ1` proof (`op` `offline-activate`, binding every DTO field plus client nonce, timestamp, requestId) is NOT defined yet (tracker L6-OFFLINE-PROOF).
### 6.2 Online activation (atomic, idempotent)
One DB transaction: lock the licence row (`SELECT ... FOR UPDATE`), check code state, licence status, product/version, deployment; if an activation with the SAME installation key thumbprint exists and is `active` -> return it (re-issue entitlement, no new slot: retries, reinstall of the same installation, restore on the same machine); else require `active_count < maxActivations` (conditional update), insert activation, issue serial, sign, store `entitlement_issue`, record `request_log(requestId)`. A repeated `requestId` with an identical body returns the stored response; with a different body `request_conflict`. Concurrency test: N parallel distinct installations at max-1 -> exactly one success.
### 6.3 Refresh, status and offline
* `POST /v1/activations/{id}/refresh` (proof-signed): returns the current entitlement (upgrades, renewals, raised `permanentMajor`). Perpetual never needs it [M R-7].
* `POST /v1/activations/{id}/status` (subscription only, proof-signed): returns a status token; called after `checkAfter`, retried with backoff; failure never blocks before `offlineUntil`.
* **Offline**: the HASM backend writes an activation request file `HACTREQ1` (same signed request, challenge replaced by a client nonce + timestamp + requestId; the CLS accepts each requestId once and only within 30 days [E]); the customer uploads it through the portal's customer page or support; the response file is the `HLIC2` entitlement (plus `HSTS2` token for subscriptions), imported locally. Offline renewal = import a new token/entitlement.
### 6.4 Transfer and disaster recovery [M R-18; SRS 15: support-only, not self-service]
* Same installation (retry, repair, reinstall keeping the key store, restore of HASM data on the same machine): no slot, automatic (6.2).
* New installation (new hardware, OS reinstall that lost the key, server migration, lost/failed device, restore to another machine): customer contacts support; `Support` opens a `transfer_case` (identity verification checklist: licence owner contact confirmation, purchase reference; [O] Q-5 for the exact checklist); if the old installation is reachable it produces a signed **release receipt** (`POST /v1/activations/{id}/release`, proof-signed) and its local entitlement is deleted; if unreachable, `LicenceAdmin` (not the opener) approves marking it `lost` (slot freed, anomaly watch for that activationId). Then the new installation activates with a one-time code bound to the case.
* Anti-abuse [E]: per-licence transfer rate (configurable, e.g. N per 12 months) triggers manual review, never blocks an existing perpetual installation; a `lost` activation that later contacts the CLS is flagged (`abuse_signal`), refresh refused; its offline perpetual use cannot be stopped (8.1).
### 6.5 Compromised code
`LicenceAdmin` invalidates the code and issues a replacement; activations created before the compromise time stay; those after it are listed for review; revoking them affects only refresh/status (subscription), never an already issued offline perpetual entitlement [M].
### 6.6 Central API contract (`/v1`, JSON, TLS, proof-signed bodies; rate-limited)
| Endpoint | Request DTO | Response | Errors |
|---|---|---|---|
| `POST /challenges` | `{installationId}` (challenge issued per installation id; the later proof must come from the key whose derived id matches) | `{challengeId, nonce, expiresAt}` | `rate_limited` |
| `POST /activations` | `{requestId, activationCode, challengeId, installation{publicKeySpki, installationId, keyProtection, deployment}, product, build{version, major, majorGaDate}, proof}` | 201/200 `{activationId, licenceId, entitlement, statusToken?, serverTime}` | `activation_code_invalid`, `activation_code_revoked`, `activation_limit_reached`, `licence_suspended`, `product_mismatch`, `version_not_entitled`, `deployment_mismatch`, `challenge_invalid`, `proof_invalid` (incl. installationId not derived from publicKeySpki), `request_conflict`, `rate_limited` |
| `POST /activations/{id}/refresh` | `{requestId, challengeId, entitlementSerial, build, proof}` | `{entitlement, statusToken?}` | `activation_revoked`, `activation_lost`, `proof_invalid`, `challenge_invalid` |
| `POST /activations/{id}/status` | same as refresh (op `status`) | `{statusToken}` (also for suspended/cancelled subscriptions, status in the token) | as refresh; perpetual: error |
| `POST /activations/{id}/release` | `{requestId, challengeId, caseId, proof}` | `{releaseReceipt}` | `transfer_case_required` |
| `POST /offline/requests` (portal upload) | `HACTREQ1` file | `HLIC2` (+`HSTS2`) file | as activations + `offline_request_expired` |
| `GET /keys` | none | public key ids, states, allow-list version | none |

## 7. Enforcement in the HASM backend (authoritative, server-side, both clients identical) [M R-13]
One `ILicenceState` service (system scope) computes the state (3) and exposes limits; every refusal uses stable codes and the 4.1 audit.
### 7.1 Companies and users
Company creation (`CompanyRegistry.RegisterPendingAsync`, `Hasm.Admin register-company/provision-company`) refuses `company_limit_reached` at `maxCompanies` (Trial 1). User creation and membership (`IdentityStore.CreateUserAsync`, `CreateInitialAdministratorAsync`, `POST /api/v1/admin/users`) refuse `user_limit_reached` (Trial 2 enabled users [E reading of D-036, existing policy row `users`]; named-seat licences: enabled users <= seats). This closes the two `NotEnforced` rows of `TrialEntitlementPolicy`; branches/warehouses keep their existing enforcement (ever-created count).
### 7.2 Sessions
Concurrent licences: one seat per authenticated session (`IdentityStore.CreateSessionAsync`), tabs share the session, Web + Desktop = 2 (SRS 15); lease with heartbeat, timeout configurable (old S2) -> `seat_limit_reached`; admin release endpoint.
### 7.3 Installation, Server vs Standalone
`deployment` must match the installed mode; Server enforces companies and concurrent sessions for all connected clients; clients need no activation unless `clientActivation=required` (then each client registers its own key under the server's activation, contract reserved for a later slice) [M R-15].
### 7.4 Features and version
`features` gate modules server-side (Trial deny list per SRS 15: designers, multi-currency, cheques, company aggregation; existing `multi_currency` check reused) -> `module_not_licensed`; version per 4.4.
### 7.5 Read-only
A single guard in the write pipeline (company-scoped write services and the commercial/stock/journal posting services) checks `PostingAllowed`/`WritesAllowed`; exports, backup and draft save are explicitly allowed paths (tested by an allow-list test).
### 7.6 Trial counter (posting paths and import boundary)
**Posting paths in `src/backend` (read 2026-12-11 at base 6e8c9228) and their classification** [counting rule M D-215; mapping E, O-4 per D-273]:
| Path (file:line) | Counted kind | Note |
|---|---|---|
| `Ledger/JournalService.cs:405 PostAsync` | `journal_manual` | user journal |
| `Ledger/JournalService.cs:457/519 Reverse*` | no | correction of a counted entry; allowed at limit |
| `Inventory/StockPosting.cs:156 PostAsync` (public entry) | `stock_document` | NOT in `PostInWorkAsync:210`, which commercial effects reuse (no double count) |
| `Inventory/StockPosting.Reversal.cs:53` | no | correction |
| `Inventory/StockAdjustment.cs:261 PostAsync` / `StocktakeService.cs:650 ApproveAsync` | `stock_adjustment` (stocktake: one per stocktake via its adjustment source id) | independent business transaction |
| `StockAdjustment.cs:417 ReverseAsync`, `ExpiryCorrection.cs:50`, `TrackingReassignment.cs:343`, `NegativeStock.cs:505` | no | corrections/controls |
| `Cash/CashVoucherPostingService.cs:109 ApproveAsync` | `cash_voucher` | reverse :201 no |
| `Cash/CashTransferPostingService.cs:106 ApproveAsync` | `cash_transfer` | reverse :190 no |
| `Commercial/CommercialDocumentService.cs:571 ApproveAsync` -> `CommercialDirectOutboundEffect.cs:178` (existing call site), `CommercialInboundEffect.cs:108`, `CommercialSeparateOutboundEffect`, `CommercialRevenueAccountingEffect.cs:43`, `CommercialCogsReclassEffect.cs:92` | one per commercial chain (`commercial_*` keyed by the chain root id; delivery + later invoice = 1, invoice without delivery = 1) | O-4; no loophole via missing invoices (D-273) |
| `CogsReclassRecreateService.cs:56`, `Costing/InventoryCostingService.cs:62/64`, `CompensationPlanApproval.cs:46`, `FiscalYearClosingService.cs:286/312/464/479`, short close `DocumentLinkService.ShortClose.cs` | no | system-generated, replay, compensation, closing (D-215) |
| `Imports/ImportService.Approval.cs:142 ApplyAsync` with COA, units, groups, items, parties adapters | no | approved master-data imports [M R-3] |
| Restore/recovery: `Hasm.Admin` restore commands, `ApprovalService.RecordRestoreEpochAsync`, `MfaStore.ApplyRestoreAsync`, replay epochs | no | must never lower the high-water |
| Future: 3.19, 3.20, 3.21, 3.22, 3.27 posting phases | per their own call-site PR | old S7 list |

**Event keys** [E, L4a review M2]: one key per BUSINESS EVENT, derived SERVER-SIDE from the persisted document id and its posting occurrence (`kind`:`document-id:occurrence`, closed kind catalogue); never from a request, an import file or a client; the effects of one posting share its key; a re-post after cancellation is the next occurrence = a NEW event. The commercial-chain reading (delivery + its later invoice = one count, the "one per commercial chain" rows of the table above and D-273/O-4) is OPEN for the owner (section 13); until answered every document posting is its own event (no shared chain root).
**Corrections** [M, owner decision D-577 / Q-7 of 2026-12-11]: a genuine reversal or correction EXPLICITLY LINKED to an already counted transaction never consumes another Trial transaction and never refunds the original count; a new posting or a repost consumes a NEW transaction; there is no bypass through imports, APIs, retries, restores or alternative posting paths. Mechanically (L4a): the correction names its target and is excluded only when the target exists in the company's counted-event ledger (checked under the counter row lock); a correction whose target is unknown, not counted or lost by a restore counts like a new posting. Acceptance tests AT-L4A-Q7-01..06.
**Rule for any path** [M R-3, R-4]: the counter call sits in the domain posting method of each document type (the chokepoint every endpoint, import adapter, recurring run or API client must pass), inside the posting transaction; an architecture test fails when a class outside the posting services writes posting tables, so a future transactional import adapter MUST post through them and is counted. **Opening-data migration** is excluded only when ALL hold [E, mechanical reading of "genuine"]: posted through the opening-data adapter (3.27), document type opening balance, dated on the company opening date, before the first counted transaction of that company, one batch per entity type; anything else counts.
**Counter design** [E]: company DB table `trial_counted_event(kind, source_id, counted_at, seq)` UNIQUE(kind, source_id) + single row `trial_counter(n, lineage_id)`; in the posting tx: `INSERT ... ON CONFLICT DO NOTHING`; when inserted, `UPDATE trial_counter SET n = n+1 WHERE n < limit RETURNING n`; no row -> throw `trial_limit_reached` (tx rolls back, nothing posted). Idempotent per key (retries, replays); cancellation never deletes the row (no refund). **Restore/reset resistance**: effective count = max(company n, system high-water `trial_high_water(lineage_id, n)` in `Hasm_System`, protected local state file 6.1, recount of counted events); the high-water is raised after each commit and reconciled at startup (SRS 17: no cross-DB atomicity, so the company DB is the atomic authority and the others only ever raise the floor); `lineage_id` is created with the company and survives backup/restore. Migrations: company `trial_counted_event`/`trial_counter` (Class B, number at start), system `licence_state`, `trial_high_water`, `seat_lease` (Class B) [P, Q3 of PHASE-4.2].

### 7.7 Local HASM API contract for Codex (UI-LIC-1) [E]
| Endpoint | Permission | Response / body | Refusal codes |
|---|---|---|---|
| `GET /api/v1/license/status` | any signed-in user (admin sees full ids) | `{model, state, stateReason, deployment, readOnly, limits{companies, users, seats, seatMode, branches, warehouses, trialTransactions}, usage{companies, users, activeSessions, trialTransactions}, features[], version{running, major, permanentMajor, updatesUntil, entitled}, subscription{paidThrough, checkAfter, offlineUntil, lastVerifiedAt}?, supportUntil, notices[{code, params}], licenceIdMasked, activationIdMasked, installationKeyShort}` | none |
| `POST /api/v1/admin/license/activate` | `system.license.manage` + 4.1 step-up | `{activationCode}` -> status | central codes (6.6) + `licensing_service_unreachable` |
| `POST /api/v1/admin/license/offline-request` | same | `{activationCode}` -> `HACTREQ1` file | `activation_code_format` |
| `POST /api/v1/admin/license/import` | same | multipart `HLIC2`/`HSTS2` file -> status | verifier codes (D-560 list + `license_wrong_key_binding`) |
| `POST /api/v1/admin/license/refresh` | same | none -> status (renewal/upgrade pickup) | `licensing_service_unreachable` (state unchanged) |
| `POST /api/v1/admin/license/release` | same + step-up + transfer case id | `{caseId}` -> release receipt file | `transfer_case_required` |
| `GET /api/v1/admin/license/seats`, `POST .../seats/{sessionId}/release` | `system.license.manage` | seat list (user display name, client kind, since) | `seat_not_found` |
Global refusal codes on business endpoints: `trial_limit_reached`, `license_read_only`, `module_not_licensed`, `seat_limit_reached`, `company_limit_reached`, `user_limit_reached`, `version_not_entitled` (bilingual message keys; HTTP 403 with `{code}`). Screens (Codex): activation (online/offline), licence status with Trial usage, renewal/upgrade refresh, offline import, transfer/release, read-only and grace banners, seat list.

## 8. Threat model (abuse cases -> mitigation -> test)
| # | Threat | Mitigation |
|---|---|---|
| T-1 | Forged/altered entitlement | ECDSA, canonical bytes, enum/consistency checks (4.2) |
| T-2 | Copied entitlement file to another machine | `installationKey` + local proof of possession (4.3) |
| T-3 | Activation code reuse/sharing | atomic slot accounting, per-licence max, abuse signals (6.2) |
| T-4 | Replay of an activation request/response | single-use challenge; requestId once; response bound to the requester key |
| T-5 | Concurrent activation race | row lock + conditional update; N-parallel test |
| T-6 | Code brute force / enumeration | 128-bit codes, HMAC storage, rate limits, uniform errors |
| T-7 | Downgrade to an older entitlement | per-activation serial high-water |
| T-8 | Clock rollback (subscription) | t_eff high-water (3); clock never extends anything |
| T-9 | Installation cloning (disk/VM image) | TPM non-exportable key where present; subscription status sees duplicate activation use (two token chains) -> suspension review; residual 8.1 |
| T-10 | Patch the binary to skip checks | out of scope cryptographically; signed builds (4.4); residual |
| T-11 | Signing-key theft | Key Vault non-exportable, owner-only, rotation + allow-list (4.5) |
| T-12 | CLS database theft | codes stored as HMAC with vaulted pepper; no customer business data stored |
| T-13 | Admin abuse | roles, MFA, two-person transfer, hash-chained audit |
| T-14 | Trial: retry/double-click/parallel posting at 99 | UNIQUE key + conditional update, test N parallel -> exactly 100 |
| T-15 | Trial: reverse-and-repost | reversal not counted, repost is a new event -> counted |
| T-16 | Trial: import ordinary transactions | counter at the posting chokepoint + architecture test |
| T-17 | Trial: restore an old DB / reinstall | high-water in system DB, local state file and lineage id; recount |
| T-18 | Trial: second company DB to reset | 1-company limit; lineage id per company |
| T-19 | Frontend-only bypass, second tab, other client | server-side checks only; tests from both clients and the raw API |
| T-20 | Hostile input to verifiers (DoS) | size caps, no I/O in verification, stable codes |
### 8.1 Residual limitations (stated honestly) [M]
Customer-controlled machines and VMs can be cloned, snapshotted, debugged or patched; no client-side scheme prevents piracy perfectly. A software (non-TPM) key on a cloned disk or VM clone works on the clone; with a perpetual offline installation this is undetectable. A permanently offline perpetual installation cannot be remotely revoked, and a central transfer cannot guarantee deactivation of an unreachable old installation. A full wipe of the machine plus restore of an old company backup on new hardware with a fresh Trial resets the Trial floors (only the data present is kept, i.e. later postings are lost); a DB superuser can edit tables. A compromised signing key keeps working on installations that never update. Mitigations raise the effort and make abuse visible to the vendor; they never compromise permanent offline rights.

## 9. Privacy and retention [M R-10]
CLS stores only: customer display name and contact e-mail/country, licence terms, code HMACs, installation public keys/thumbprints/installationIds, build version, deployment, keyProtection, coarse timestamps, truncated source IP (abuse, 90 days [E]), admin audit. Never: company names, user names, accounting, inventory, invoices, journals, counts of transactions/users/companies, hostnames (optional label typed by the customer only). A contract test pins the request DTO schemas (no other field accepted). Retention of licence/activation/audit records [O] Q-6.

## 10. Test plan (directive list; PostgreSQL tests on 5433 only)
Crypto: tamper each field, wrong key/curve/domain, high-S, enum/consistency, copied file without key, wrong installation, downgrade, oversize. Activation: N-parallel at max-1, idempotent retry and reinstall (no slot), challenge replay, requestId conflict, code brute-force rate limit, compromised code keeps prior activations, offline request reuse/expiry. State machines: table-driven boundaries for every subscription row, renewal from each read-only state, clock rollback, perpetual + 20 years offline with CLS unreachable stays FULL, maintenance lapse keeps owned major and GA-in-window majors, newer major -> version-not-entitled read-only (not Trial). Enforcement: company/user/seat limits from Web, Tauri and raw API; tabs one seat, Web + Desktop two; read-only allows export/backup/draft save, refuses posting. Trial: 100 exactly under concurrency, retries, reversal at limit allowed and not counted, master-data import not counted, opening import within bounds not counted and outside counted, transactional import counted, DB restore and reinstall keep the floor, wiring/architecture scans. Keys: rotation keeps old perpetual valid, compromised-key allow-list. Privacy: DTO schema pins. Admin: roles, two-person transfer, audit chain verification.

## 11. Implementation slices (old S-slices mapped in `docs/PHASE-4.2.md`)
| Slice | Content | Depends | Migration | Review | Start now? |
|---|---|---|---|---|---|
| L1 | `HLIC2`/`HSTS2` format, key set + allow-list, version rule (4.4), t_eff, client verifier update (replaces never-shipped HLIC1 v1) | none | none | Opus security | YES |
| L2 | Installation identity: key store adapters (Windows CNG TPM/software, Linux TPM/systemd-creds/file, test), proof signing, protected local state file | none | none | Opus security; native Windows evidence separate | YES |
| L3a | CLS core: codes, challenge, atomic activation, idempotency, signer abstraction, central API contract tests (in-memory + PG 5433 test schema) | L1 format | CLS schema drafted, applied only in tests | Opus security | YES |
| L3b | CLS persistent schema | L3a | CLS track [P] exact SQL | Opus | after authorization |
| L4a | `ILicenceState`, status endpoint, company/user/feature/read-only guards (policy over existing data) | L1 | none | Opus security/accounting | YES (inert until L4b) |
| L4b | System tables: licence state, high-waters, seat leases | L4a | system Class B [P] | Opus | after Q3 authorization |
| L4c | Trial counter tables + real counter + call sites in 7.6 | L4b | company Class B [P] | Opus accounting | after Q3; design now |
| L5 | Subscription and perpetual state machines (pure, table-driven) | L1 | none | Opus (independent state-machine review) | YES |
| L6 | HASM activation client flows (online, offline file, refresh, status, release) + local admin API 7.7 | L1, L2, L3a contract | none | Opus security | after L1/L2 |
| L7 | Admin API, roles, audit, transfer cases, compromised code, key admin | L3a | CLS [P] | Opus security | after L3a |
| L8 | Azure hosting/IaC plan | none | none | Sonnet | separate agent: `docs/LICENSING-AZURE-OPTIONS.md` |
| L9 | Codex UI: UI-LIC-1 (HASM licence screens), UI-LIC-2 (admin portal) | contracts 6.6, 7.7 | none | Claude design-fidelity review | contracts ready; build after L6/L7 |
| L10 | Full concurrency/security suite, evidence, release check (CNG OID, native) | all | none | Opus | last |
Parallel now (no conflicts, disjoint files): L1, L2, L3a, L5 (+ L4a after L1 types exist).

## 12. Amendments (detail in D-566)
Team decisions amended (engineering, recorded): D-560 (HLIC1 -> HLIC2; clock regression -> t_eff instead of Trial; unentitled version -> read-only instead of Trial); PHASE-4.2 D-048 defaults ("fail closed to Trial" kept only where data fits Trial limits). Owner decisions affected (PROPOSALS for owner confirmation, not applied silently): D-036 (no change of limits; adds "master-data and genuine opening-data imports do not count" from the 2026-12-11 directive, closing 4.2-Q1/A-5); D-233 (implementation rule 4.4 `majorGaDate <= updatesUntil`); SRS 15 transfer sentence (support-only kept; the directive's "owner-assisted recovery" read as the same).

D-569 (2026-12-11, implementation reconciliation): 4.5 payload-hash allow-list and the activation blocker (mandatory correction), 4.2 strict grammar from L1, 4.4 `major >= 1`, 3.3 table as implemented by L5, 6.1/6.6 derived installation id and the converged proof field lists from L2/L3a.

## 13. Owner-reserved questions (short, consolidated)
* Q-1 Prices and upgrade pricing (catalogue fields exist; no values in code).
* Q-2 Default plan values: maxActivations (Standalone/Server), maintenance and support months, renewal terms.
* Q-3 Subscription defaults: verify interval, offline grace, expiry grace, renewal notice (recommend 30 / 60 / 30 / 30 days, all configurable).
* Q-4 Read-only scope: DECIDED by the owner 2026-12-11 (D-577): two modes, see 3.3; master data blocked in licence read-only, allowed within Trial limits at the Trial limit.
* Q-5 Transfer policy: identity-verification checklist and free transfers per 12 months before manual review.
* Q-6 Retention periods of CLS records (legal).
* Q-7 Reversals: DECIDED by the owner 2026-12-11 (D-577), see 7.6 "Corrections". Still open: the opening-data criteria and one count per commercial chain (O-4 readings; implemented meanwhile as one count per document posting, 7.6 "Event keys").
* Q-8 Licensed installation whose usage exceeds its signed limits (L4a review M4): register row OWNER-2026-12-11-L4A-LICENSED-OVER-LIMIT (one question with a recommendation).
* Plus PHASE-4.2 Q3 (exact-SQL authorization of L3b, L4b, L4c migrations) [P].
