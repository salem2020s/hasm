# Owner decision resolution: reconciliation of the 49-item package (2026-12-17)

Source: the Product Owner's "Consolidated Owner Decision Resolution and Implementation Directive" (2026-12-17, typed by the owner in the Local lead session), recorded as **D-677** in `docs/DECISIONS.md`. It supersedes conflicting recommendations of the DRAFT `docs/evidence/design/OWNER-DECISION-PACKAGE-2026-12-17.md`; that draft itself is not an approved decision. Written by the Local lead; documentation only.

**What D-677 does NOT authorize:** unknown migration hashes, protected-file changes, production activation, destructive operations, security-control bypasses, or professional accounting and legal sign-off. D-214 (posting activation), D-569 (licensing activation), D-254 (exact-hash preset grants), migrations (exact-hash authorization), protected files and D-634 D9 (professional validation) stay closed whatever the status below says.

Status vocabulary: ANSWERED (the owner gave the direction now), ALREADY DECIDED (an existing register row decides it; not reopened), DELEGATED DESIGN (a routine design decision under D-048; Cloud reconciles its clearance), DELEGATED TECHNICAL (a routine Local decision under D-048), AWAITING EXACT ARTIFACT AUTHORIZATION (the direction is decided, but the protected artifact needs its own exact-hash owner authorization), AWAITING EXTERNAL OR PROFESSIONAL EVIDENCE (needs a review or validation that does not yet exist).

## 1. Every question ID

| ID | Status | Canonical reference | Resolution in one line | Remaining gate |
|---|---|---|---|---|
| OQ-C5-1 | ANSWERED | D-677 s2; D-254 | Cheque roles via the complete role matrix (least privilege, scoping, no automatic grants) | Exact preset-grant artifacts (D-254): AWAITING EXACT ARTIFACT AUTHORIZATION |
| OQ-C6-1 | ANSWERED | D-677 s2; D-254 | Report designer and print roles via the role matrix | Same as OQ-C5-1 |
| OQ-C7-2 | ANSWERED | D-677 s2; D-254 | Commercial and posting operator roles via the role matrix | Same as OQ-C5-1 |
| Q-C8-1 | ANSWERED | D-677 s2, s4 | FX: request and approval separated; a dedicated read-only classification permission where needed; existing catalogue conventions | Catalogue and grants: AWAITING EXACT ARTIFACT AUTHORIZATION |
| OQ-C9a-1 | ANSWERED | D-677 s2 | Presets handled through the reviewed role matrix (no UI change either way) | Same as OQ-C5-1 |
| OQ-C11-1 | ANSWERED | D-677 s2 | Tracking roles via the role matrix; no broad tracking grant for a picker | Same as OQ-C5-1 |
| OQ-C4-1 | ANSWERED | D-677 s3; D-637; Phase 3.17 | An explicit allowlist of recognized, implemented, independently reviewed receivable and payable document types and allocation sources, with their accounting basis; unsupported advances and offsets stay unavailable | Registration needs the independent review; write activation stays D-214 |
| OQ-C5-3 | ANSWERED | D-677 s3 | A complete practical lifecycle (received and issued; collection, return, cancellation, controlled stop payment via cancellation plus an explicit stop-payment marker); interim database identity kept, improved account-level identity designed; re-presentation configurable and disabled by default; reasons required; no duplicate recognition | Migrations: AWAITING EXACT ARTIFACT AUTHORIZATION; enabling re-presentation: AWAITING EXTERNAL OR PROFESSIONAL EVIDENCE (legal and accounting validation); MigrationGuard and financial activation gates unchanged |
| OQ-C5-4 | ANSWERED | D-677 s3 | No separate approval for registration and administrative actions; financial transitions use the existing configurable approval framework; no parallel engine | Unsupported financial transitions stay inactive until their accounting and security reviews |
| OQ-C7-1 | ANSWERED | D-677 s3; D-214 | D-214 preserved; inert implementation, registration preparation and test-only composition continue | Production posting activation stays owner-reserved (D-214) |
| OQ-C7-4 | ALREADY DECIDED | D-256 CQ-13; D-634 D3 | Lineage kept; expired goods never re-enter saleable stock; expired-return receipt refused until a reviewed quarantine workflow exists | None new |
| Q-C8-2 | ANSWERED | D-677 s4 | Distinct permissions for classification approval and spot-rate confirmation; an estimated rate needs verified methodology, evidence and independent confirmation, and an unapproved one never drives revaluation | Catalogue: AWAITING EXACT ARTIFACT AUTHORIZATION |
| Q-C8-3 | ANSWERED | D-677 s4 | Company-configured, documented rate sources; maintenance is privileged and audited; rate type, effective date, evidence and confirmation recorded; no universal Syrian source; no automatic choice between ambiguous rates | Any schema: AWAITING EXACT ARTIFACT AUTHORIZATION |
| Q-C8-5 | ANSWERED | D-677 s4 | Prepare the maker-checker proposal-store design and candidate migration | Candidate migration: independent review plus AWAITING EXACT ARTIFACT AUTHORIZATION |
| Q-C8-6 | ALREADY DECIDED | D-646 FX-2; D-649 | Explicit approved classification; account types only suggest; unclassified or ambiguous accounts refused. The C8 citation of D-637 is wrong (Cloud reconciliation item R-1) | None new |
| Q-C8-7 | ANSWERED | D-677 s4 | Versioned, company-specific FX gain and loss account mappings on existing configuration patterns; validated; no seeded accounts; no hidden balancing; settlement, revaluation and rounding kept distinct | Activation: AWAITING EXTERNAL OR PROFESSIONAL EVIDENCE (IAS 21/29, D-634 D9) plus the existing activation gates |
| OQ-C17-2 | ANSWERED | D-677 s5 | Genuine read-only migration analysis allowed in Trial and licence read-only mode (edition entitlements and permissions apply); persists nothing, applies nothing, consumes no allowance, opens no import path | None beyond review |
| Q-20-2 | ALREADY DECIDED | D-577 | Trial limit and read-only mode distinguished; in read-only mode existing drafts are kept, new drafts and edits are prevented, read, report, export and backup rights stay | Reconciliation of the desktop sync engine and the stale Phase 4.7 text (Local work L-4, Cloud item R-5) |
| Q-20-3 | ALREADY DECIDED | D-595 | Above the company limit the customer explicitly selects the writable companies; no automatic selection; other companies stay readable, reportable, exportable and backed up | The missing selection endpoints are prioritized (Local work L-5); licensing activation stays D-569 |
| OQ-27-1 | ANSWERED | D-677 s5; Q-DSK-001; owner directive 2026-12-11 | The draft's "drafts started online only" recommendation is REJECTED. Design a minimal encrypted local reference-data cache (authorized data only, isolated by server, company and user, OS-protected keys, bounded freshness and retention, stale and offline indication, no full database copy, no credentials stored, last trusted licence kept, server revalidation after reconnect, never offline approval, numbering, posting or authoritative stock adjustment, drafts kept until synchronized or explicitly discarded) | Threat model and independent security review first; protected artifacts need their own authorization |
| OQ-C9b-1 | ANSWERED | D-677 s6; D-597 | Per-notification mark-as-read with unread count, badge, filter and status; receipts belong to the user, notifications immutable, no unauthorized detail or count, idempotent and audited; bulk mark-as-read a separate later convenience | Grants and migration: AWAITING EXACT ARTIFACT AUTHORIZATION |
| OQ-C19-2 | ANSWERED (merged into OQ-C9b-1) | D-677 s6 | Same as OQ-C9b-1 | Same |
| OQ-C19-1 | ANSWERED | D-677 s6 | A read-only list of pending privileged-access approval requests for eligible identity administrators (least privilege, minimization, scope, audit); no new UI approval mechanism | Any new permission: AWAITING EXACT ARTIFACT AUTHORIZATION |
| OQ-C9c-1 | ANSWERED | D-677 s6 | Authorized users discover and download the static opening-data templates; clearly separated from applying a migration; the existing template-download permission stays | None; no import or migration activation follows |
| OQ-C17-1 | ANSWERED | D-677 s6 | Release 1 includes a preliminary read-only analysis of supported master-data imports (invalid rows, duplicates, missing references, incompatible formats), no automatic format guessing, no legacy-product support | A separately reviewed read-only backend contract |
| OQ-C6-2 | ANSWERED | D-677 s6 | The protected test-harness allowlist is not weakened; an isolated, independently reviewed fixture design if more coverage is needed | Any protected-file change: owner authorization |
| Q-24-1 | ANSWERED | D-677 s6; D-003; D-634 D6 | Production uses HTTPS including standalone (public, enterprise CA and the approved local CA); HTTP loopback only in isolated development or test; certificate validation never disabled | Reconcile the desktop first-run validators (Local work L-9) and DS-15 (Cloud item R-6) |
| Q-34-2 | ANSWERED | D-677 s6 | The existing permission-aware export architecture; a separate open-items export authorization; an export respects view scope and export authorization; roles get them together via the matrix; sensitive audit exports keep the stronger policy | Catalogue: AWAITING EXACT ARTIFACT AUTHORIZATION |
| OQ-C16-1 | ANSWERED | D-677 s7 | A recurring template may start from an eligible model document; an explicit versioned snapshot; full revalidation at each run; never copies numbers, approval or posting state; idempotent runs | None beyond review |
| OQ-C16-5 | ALREADY DECIDED | D-634 D4; D-663 | Submit-into-approval is the default; automatic posting only where policy, permissions, separation of duties and open period allow | Cloud item R-3 corrects the stale DraftOnly wording; D-212 unchanged |
| OQ-C31-2 | ANSWERED | D-677 s7 | Learning content development continues; human accounting and Arabic editorial reviewers recorded per content version when available; no professional approval claimed until then; default-disabled policies kept | AWAITING EXTERNAL OR PROFESSIONAL EVIDENCE for any review claim |
| OQ-C5-2 | DELEGATED DESIGN | D-677 s8 | Direction-appropriate cheque terminology, no misleading labels | Cloud item R-2 |
| OQ-C7-3 | DELEGATED DESIGN | D-677 s8 | Authorized entity or lot selection; no broad tracking permission for a picker; server validates every selection | None |
| OQ-C7-6 | DELEGATED DESIGN | D-677 s8 | Independent terminology review, no claim of human sign-off | None |
| Q-C8-4 | DELEGATED DESIGN | D-677 s8 | Reuse existing approval permissions where their scope matches | None |
| OQ-C10-1 | DELEGATED DESIGN | D-677 s8 | The owner-approved design baseline is kept; deviations go through the existing fidelity-deviation process | Cloud fidelity process |
| OQ-C16-2 | DELEGATED DESIGN | D-677 s8 | Existing scheduling rules | None |
| OQ-C16-3 | DELEGATED DESIGN | D-677 s8 | Existing pause and resume rules | None |
| OQ-C16-4 | DELEGATED DESIGN | D-677 s8 | Existing catch-up and retry rules | None |
| Q-20-1 | DELEGATED DESIGN | D-677 s8 | Existing usage counts and clear limit warnings; no new notification service | None |
| Q-24-2 | DELEGATED DESIGN | D-677 s8 | Reuse the existing language selection | None |
| Q-24-3 | DELEGATED DESIGN | D-677 s8 | The approved deployment architecture, including Linux server support, is kept | None |
| OQ-C31-1 | DELEGATED DESIGN | D-677 s8 | A routine Learning Mode presentation decision | None |
| OQ-C31-3 | DELEGATED DESIGN | D-677 s8 | A routine Learning Mode presentation decision | None |
| Q-34-1 | DELEGATED DESIGN | D-677 s8 | Permission-aware report discovery with no unauthorized existence hints | None |
| OQ-C35-1 | DELEGATED DESIGN | D-677 s8 | Clear, neutral gate wording | None |
| OQ-C35-2 | DELEGATED DESIGN | D-677 s8 | Link only to authorized, implemented settings destinations | None |
| OQ-C6-4 | DELEGATED TECHNICAL | D-677 s8 | Audit event ids allocated per the existing convention | Escalate only if allocation touches a protected file or generator |
| OQ-C11-3 | ALREADY DECIDED | D-256 | Not reopened | None |

Count: 29 class A (OQ-C19-2 counted with OQ-C9b-1) of which 23 ANSWERED and 6 ALREADY DECIDED by the directive's reading (OQ-C7-4, Q-C8-6, Q-20-2, Q-20-3 added to the draft's two); 16 DELEGATED DESIGN; 1 DELEGATED TECHNICAL; OQ-C11-3 and OQ-C16-5 ALREADY DECIDED; 1 merged duplicate: 49 IDs. The A7-M1 business-date defect is corrected under D-278 (Q-L40 integrated; Q-L41 in progress).

## 2. Changes Cloud must reconcile in its clearances (no Local edit of those documents)

R-1 C8: the Q-C8-6 citation of D-637 must read D-646 FX-2 and D-649. R-2 C5: direction-appropriate cheque labels (OQ-C5-2) and the lifecycle target of OQ-C5-3 (stop payment as cancellation plus a marker; re-presentation configurable, off by default); remove any "seven states permanently" reading. R-3 C16: replace the stale DraftOnly default with submit-into-approval (D-634 D4, D-663). R-4 C27: OQ-27-1's recommendation is rejected; the encrypted reference cache is the design direction. R-5 Phase 4.7 and C20 texts: reconcile with D-577 (read-only mode keeps drafts, prevents new drafts). R-6 DS-15 and C24: HTTPS only in production; HTTP loopback only for isolated development and test (Q-24-1). R-7 C9b and C19: merged mark-as-read scope and the read-only pending-approval list. R-8 C4: allocatable types come only from the D-677 allowlist. R-9 C17: Release 1 includes the read-only master-data analysis (OQ-C17-1) and read-only migration analysis in Trial and read-only mode (OQ-C17-2). R-10 the OWNER-DECISION-PACKAGE: mark it superseded by D-677 and this reconciliation.

## 3. Newly unblocked Local work (queued in `docs/COORDINATION.md`)

| Ref | Work package | Kind | Ends at |
|---|---|---|---|
| L-1 | The complete operational role and permission matrix, extending `docs/strategy/c0/PRESET-MATRIX.md` (all listed roles, least privilege, scoping, approval duties, no automatic grants, existing assignment and delegation mechanisms), with an independent (Opus) review | Docs | The exact preset-grant artifacts for one consolidated owner authorization (D-254) |
| L-2 | The OQ-C4-1 allocatable-document allowlist with its accounting basis (D-637, Phase 3.17), Opus-reviewed | Docs | Registration of reviewed types (inert); activation D-214 |
| L-3 | The C5 lifecycle and identity design (stop-payment marker, re-presentation flag default off, reasons, duplicate-recognition guard, improved identity) and the transition approval mapping onto the existing framework | Docs, then inert code | Migration requests; legal validation for re-presentation |
| L-4 | The desktop sync engine in licence read-only mode per D-577 | Code | Review |
| L-5 | The D-595 company-selection backend contract and endpoints | Code | Review; licensing activation D-569 |
| L-6 | The OQ-27-1 threat model and encrypted reference-cache design | Docs, then code | An independent security review before implementation |
| L-7 | Notification mark-as-read (per item, count, badge, filter) and the pending-approval read list (D-597) | Code | Grants and migration exact-hash authorization |
| L-8 | The opening-data template discovery and download entry (OQ-C9c-1) | Code | Review |
| L-9 | The desktop first-run HTTPS validators (Q-24-1) | Code | Review; native evidence |
| L-10 | The read-only master-data analysis contract (OQ-C17-1) and read-only migration analysis in Trial and read-only mode (OQ-C17-2) | Code | Review |
| L-11 | The open-items export authorization preparation (Q-34-2) | Docs, then code | Catalogue exact-hash authorization |
| L-12 | Recurring templates from a model document with a versioned snapshot (OQ-C16-1) | Code | Review |
| L-13 | FX: the rate-source design (Q-C8-3), the proposal-store design and a migration REQUEST (Q-C8-5), versioned gain and loss mappings (Q-C8-7) | Docs, then inert code | Exact-hash migration authorization; professional validation |

Migration files are never authored by Local: Local writes migration requests, and the exact-hash owner authorization follows the existing procedure.

## 4. Genuine remaining authorization and evidence requirements

Exact artifact authorizations (owner): the preset grants (D-254), the FX classification proposal store, the notification receipt store, any cheque identity or state migration, catalogue additions (FX, export, approval read), protected test-harness changes. Activations (owner-reserved): D-214 posting and allocation writes, D-569 licensing, production activation of any financial flow. External or professional evidence: IAS 21 and IAS 29 validation of FX accounting (D-634 D9), legal and accounting validation before enabling cheque re-presentation, human accounting and Arabic editorial review of Learning content and terminology, Cloud design-fidelity acceptance (G1) of every visual package. Nothing in this list is returned to the owner as a new question; each item is presented only when its exact artifact or evidence exists.
