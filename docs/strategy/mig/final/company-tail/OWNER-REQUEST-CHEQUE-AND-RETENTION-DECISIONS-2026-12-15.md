# Consolidated owner request: cheque, retention and stage-profile decisions (2026-12-15)

Status: REQUEST (nothing here is decided or authorized). Written by the lead after the independent reviews of the 0083/0084/0085/0086 designs. Every engineering choice already delegated to the lead (D-048) is NOT asked here; it is recorded in the design DESIGNs. Silence is NOT an answer: until answered, each item stays fail-closed as stated. No migration, SQL or activation is authorized by answering; exact-hash authorization stays separate (D-254).

Design status (all node/static only, NOT compiled, NOT run on PostgreSQL): 0085 stage persistence approved (3 review rounds); 0086 evidence retention approved (delta review, 4 Lows); 0084 cheque B approved (delta3); 0083 cheque identity = options memo only (no SQL).

## 1. Cheque identity (Q-CASH-004 / DP-22) — 0083
Source: `cheque-identity-design/OPTIONS.md`. Question: keep identity = direction + bank name + cheque number, or strengthen it?
| Option | Effect | Needs |
|---|---|---|
| **B (lead recommendation)** | Keep as is, no migration, release number 0083 (0084..0087 close up) | nothing |
| A1 drawer/own account in identity | closes the real gap, but the old unique index must be dropped | NEW protected MigrationGuard DROP-INDEX allow path (permanent, security review), field definition, legacy-row rule, joint authorization with 0084 |
| A2 normalized bank key | stricter spelling-variant identity, no DROP | owner/DP-22 normalization rule, collision pre-check per company database, 0084 regenerated if a guarded column is added |
| A1+A2 | both | both |
Why B: variants that close the real gap need a permanent, not yet authorized safeguard change; no cheque-practice evidence exists in the repository; B costs nothing and keeps A open as a later forward fix. If not B: field type, required or optional, legacy-row rule.

## 2. Re-presentation (RP-04) — 0084
Built default-OFF (empty settings = disabled). Questions: (O2) who validates and records the legal basis, and what the `LegalValidationReference` must be (recommendation: the DP-22 specialist; nothing can be enabled until it exists); (O1) Stopped = outgoing Cancelled plus a mandatory stop mark (recommended) versus Cancelled without mark versus a new numeric state (needs a protected constraint-removal path); (O3) incoming re-presentation only (recommended) versus outgoing re-issue; (O4) the specialist fixes the cap (1..100 is mandatory when enabled; above 100 needs a new migration); (O6) reason categories or free text. Posting/accounting effect stays out (D-214).

## 3. Evidence retention (M8) — 0086
Built: preservation only (no purge path, legal hold flag, nothing seeded). Questions (DESIGN section 8): OQ-1 retention period per jurisdiction and its start date (recommendation: indefinite until answered, D-082); OQ-2 legal-hold permissions and whether release needs a second person (built: another user with a reason); OQ-3 may a purge EVER exist (recommendation: no, revisit after OQ-1; a legal erasure obligation is the owner's question); OQ-4 key custody policy and consequence of a lost key (default: existing master key and backup).

## 4. Stage profile defaults (Q-MIG-009) — 0085
Q1 profile defaults: (A, recommended) no row = FourPerson, a Trial company gets a TwoPerson row at provisioning, but only if you accept a system-attributed first version; (B) request through the independent-approval path (unusable with one user); (C) stored default per company. Q2 the first profile version has no independent approver by construction: today origin 2 (bootstrap) is REFUSED entirely (`profile_bootstrap_not_enabled`), so TwoPerson is reachable only through an approved request decided by another user. Recommendation: allow exactly one bootstrap version with an explicit origin value visible in the evidence, enabled by a later reviewed replacement migration.

## 5. Protected changes the designs need (list only; owner authorization separate)
0086: three `tools/schema` patches (`retention-design/protected-patches/`). 0084: three MigrationGuard allowlist entries for replaced 0071 functions, registry counts, generator check. 0083 A1: DROP-INDEX allow path. All hashes are provisional: any renumbering voids them.
