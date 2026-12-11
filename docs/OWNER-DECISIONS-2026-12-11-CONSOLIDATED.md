# Owner decisions, consolidated directive of 2026-12-11 (recorded once; D-472 hierarchy applies)

Source: the owner's direct session message of 2026-12-11 "CONSOLIDATED OWNER DECISIONS". This file records each decision with its next action. It authorizes NO SQL, protected workflow/CI/guard diff, D-214 activation, Azure deployment, destructive data operation or final Release 1 acceptance; every material accounting item stays PENDING-EVIDENCE/fail-closed where stated. Protected diffs and exact SQL need their own authorization (migrations 0046-0048, 0067-0071, 0073, 0075 are already individually authorized, see `docs/MIGRATION-AUTHORIZATION-INDEX-2026-12-11.md`; 0072/0074 revised, new hashes pending).

| Id | Decision | Next action (owner of work) |
|---|---|---|
| P1 | Cash approval tiers additive: ALL applicable policies required; SoD enforcement independently reviewed | PR 736 tier semantics resolved; review SoD (reviewer) |
| P2 | D-214 stays closed until accounting, PA-3, PA-7, authorization, independent-review prerequisites done; do not re-ask | complete prerequisites; no activation |
| P3 | Keep D-348 creator attribution; separately audit the actual recovery actor | recovery slice |
| P4 | Option A: refuse recovery when required mapping versions conflict | recovery slice |
| P5 | Option A: separate recover/resolve permissions, no preset grants, independent actors; prepare protected diffs | permissions slice + protected diff request |
| P6/ESC-1 | Recognition at evidenced transfer-of-control date; unconditional receivable vs conditional contract asset per IFRS 15.105-108; COGS matching IAS 2.34; no forced invoice re-dating; no duplicate revenue; later invoicing = reclassification. Supersedes conflicting earlier design only for this scenario. Legal-evidence, period-integrity, pending-recovery controls retained | design (docs/esc-design) accounting/permission/recovery/migration designs, independent review; AP-1..AP-9 amendments resolved accordingly |
| P7 | Tax reports show invoices and returns separately, labelled non-statutory until jurisdiction evidence | reports slice |
| ESC-2 | IFRS 15 B20-B27 right-of-return model in Release 1 scope (refund liability, recovery asset, subsequent measurement), separate from actual returns and statutory tax | design + review |
| P8 | Cost-centre hierarchy rollups and flat detail views without duplicate totals | 3.x reports |
| P9 | ECDSA P-256 DR-token design preserved | no change |
| P10 | No equal-rate requirement; never hide FX differences by tolerance; unsupported settlements fail closed until 3.18 | 3.18 |
| P11 | Explicit company-level inter-branch clearing mappings, maker-checker, no preset grants | design |
| P12 | Independent attestor and approver; no single-user self-approval bypass | enforce |
| P13 | Routine later-phase questions autonomous (D-048); overdraft only via authorized bank-account facilities with validated limits, never a generic negative-cash exception | rule |
| P14/ODP-24 | Syrian professional accounting/legal validation mandatory before applicable commercial release claims; prepare evidence package; NEVER claim validation happened | evidence package |
| ODP-23 | V-10/V-11 release-security acceptance retained; pursue reduced permissions/independent identities; assume no external GitHub/Anthropic setting changed | tracker |
| Purchasing S6 | Option A: supplier role's explicitly configured, validated liability control account; refuse missing/invalid | S6 code change (3.15-s6) |
| S7-1 | Option B: reuse stock engine's authoritative inventory account mapping after consistency verification; escalate only an actual unresolved conflict | S7 code change |
| S6 rounding | Exact-match valuation retained; rounding tolerance activation disabled pending evidence | no change |
| PA-3 | Prepare reviewed DB-level reversal-dimension guard before cash posting activation (all reversal families; preserve dimensions and amounts, not descriptive labels); document privileged-DBA residual risks; no SQL authorized | design + draft, authorization later |
| Q-R11/Q-R1 | Due-date sealing at approval; party statements derived from authorized documents and allocations with exact GL reconciliation | in 0069 / statements |
| Q-R3-1..8 | preserved | |
| Q-R3-9 | Only the verified portion of a voucher posted to the correct party control account is allocable; refuse unrelated/unclassified lines | 0070 gates stay closed until reviewed |
| Q-R3-10 | Reviewed document-type and source-role allowlists; DB-level invariants where feasible; unsupported types inactive | |
| Q-R3-11 | Minor-unit precision enforced at service and persistence; no silent rounding | |
| Q-R3-12 | Stable localized refusal codes for allocation-protected void/cancel/reopen | |
| Q-R3-13 | Classify by contractual rights; refuse unsupported advances/offsets; Syrian set-off evidence pending | |
| Q-FX-1 | Design dedicated mapped rounding-residual correction (maker-checker, reason, audit; never FX gain/loss); activation and replacement of year-end guards pending evidence + exact authorization | 3.18 design |
| Q-FX-2 | Configurable auditable rate sources/types; record applicable rate; never invent the Syrian legal source or auto-pick a rate | 3.18 |
| Q-FX-3 | Hyperinflation, functional currency, foreign operations, OCI, hedge: classified supported/unsupported with documented gaps; fail-closed; IAS 29 not permanently excluded without applicability evaluation | 3.18 docs |
| 3.27 topic 1 | B: canonical XLSX/CSV first; versioned reviewed export profiles later; no arbitrary format detection | design+local impl |
| topic 2 | One cutover at first day of an open fiscal period, company timezone | |
| topic 3 | Opening-only first, optional non-posting reference history; full effective-history later, independently reviewed | |
| topic 4 | Option A intent: one authoritative GL control balance; design/local impl of traceable opening AR/AP open items and dedicated migration inventory movements/clearing creating correct quantities/cost layers without duplicating GL; independent accounting review, exact reconciliation, existing approvals; separate SQL authorization | |
| topic 5 | A: preserve source FC amounts and base carrying values; zero unexplained residual; no automatic revaluation | |
| topic 6 | A: informational historical tax details and approved opening tax balances; never auto redeclare/recompute; jurisdiction evidence before tax activation | |
| topic 7 | A: preserve searchable source references and stable source identities | |
| topic 8 | B: genuine opening-only imports and approved opening entries do not consume Trial transaction limit (other Trial entitlements and anti-circumvention apply); ordinary effective-history transactions counted or need paid entitlement | licensing counter design |
| topic 9 | A: separate prepare/approve/apply/accept duties; submitter never approves own migration; only approved small-company fallback that keeps independence. FOLLOW-UP DECIDED 2026-12-11 (OWNER-2026-12-11-3.27-DUTIES-VS-TRIAL, D-578): configurable two-person maker-checker profile for Trial and small companies, four-person profile kept for organizations requiring it; approval bound to the evidence digest and company context; permissions enforced; post-approval change needs renewed approval; profile change only with independent approval and never mid-migration; profile recorded in the evidence | matrix in docs/PHASE-3.27-DATA-MIGRATION-DESIGN.md section 4.1; setting store = slice M4 (separate SQL authorization); no activation |
| topic 10 | Retain encrypted originals and immutable reconciliation evidence under reviewed retention/legal-hold; no automatic purge | |
| topic 11 | A: verified recoverable backup and rehearsed recovery before applying financial migration stages | |
| topic 12 | A: post-cutover corrections via authorized accounting documents; no free edit/delete/overwrite of opening data | |
| 3.27 scope | Authorizes design and LOCAL implementation of reviewed adapters/workflows only, not production cutover, automatic posting, unreviewed history replay or protected migrations | |
| B-Q1/B-Q2 | Stable bank transaction ids and statement sequence/balance evidence; never discard on identical visible content; ambiguous -> manual resolution with audit; one open reconciliation per bank account; later-reversed matched entries -> explicit reconciliation exception, closed reconciliation never rewritten | 0074 redesign (running) |
| Q-6 (attachments) | Quarantine: keep metadata/audit; no normal access/download; quarantined bytes count to quota; infected never released in Release 1; unavailable/unscanned released only after clean re-scan + independent approval; isolated retention/backup; authorized quota increases | 0072 redesign (running) |
| Cheques | Inert register/state machine continue; explicit authorized transitions, traceable sources, reversal audit, exact reconciliation; no invented statutory rules | 0071 stays inactive |
| Licensing Q-1..Q-7 | Q-1 prices/upgrades configurable; Q-2 one installation per entitlement, configurable catalogue defaults, 12 months initial maintenance/support as catalogue default; Q-3 subscription defaults 30/60/30/30 (verification/offline grace/expiry grace/renewal notice), none for perpetual; Q-4 read-only = no business/master-data writes, reading/report/export/backup allowed; Q-5 hardware replacement allowed, 2 free transfers/12 months configurable then manual review, never auto-cancel permanent rights; Q-6 retention per reviewed legal evidence, minimal metadata, no invented period; Q-7 opening/master data excluded from Trial limit, corrections/reversals of counted events possible without extra count and without resetting consumed capacity, D-215 counting semantics, verify separate business events not excluded. Edition/expected edition from central explicit catalogue and trusted build config, never client assertion | licensing slices L4a..L10 |
| Licensing blockers | Compromised-key exact-payload + installation binding, subscription expiry enforcement, strict shared codecs resolved BEFORE affected functionality reachable | integrated re-review |
| 4.6 | Q1 audit deletion/auto purge disabled pending retention policy and legal evidence; Q2 external audit-copy destinations configured by authorized installation admins, recipient-controlled encryption, no automatic external transmission | |
| 4.7 | Q1 offline encrypted drafts for compatible sales/purchase/quotation/order/journal draft types; never offline approval, final numbering, posting, authoritative stock change, permission bypass; Q2 retain encrypted unsynchronized drafts until sync/discard, isolate by user+company, revoke lost-device server access, no remote-wipe claims, safe conflict handling | |
| SA-01..SA-03, SA-07 | Option A each: independent approval via all four access endpoints with sensitive-permission classification and atomic approval consumption; fresh MFA (15 min) for privilege-widening; independent approval for MFA downgrades; distributed login limits + monitoring, no unreviewed device-token bypass | implement locally, reviews |
| SA-04/SA-05 | Direction approved: pin third-party Actions to full commit SHAs, weekly dependency updates, pinned Rust advisory scan; prepare exact protected workflow diffs and staged required-check registration; separate authorization needed | protected request |
| Security | Fix every Critical/High and security-relevant Medium before affected activation | |

## Later answers of 2026-12-11 (owner direct session messages)
| Id | Decision | Next action |
|---|---|---|
| Q7 (0072) | A never-scanned pending upload is accepted automatically after its FIRST successful clean scan, no extra human approval, subject to permissions, quota and audit. Previously quarantined content still needs the independent release process; confirmed infected never released | 0072 rev6 matches; close question |
| Q8 (0072) | The independent approver must give their OWN mandatory reason, recorded separately from the requester's | 0072 rev5/6 (ApprovalReason) matches |
| Licensing edition | `standard` is the only Release 1 edition identifier, product edition "HASM Standard". Edition, licence model and deployment model are kept SEPARATE; catalogue stays extensible | licensing catalogue (feature/4.2-integrated) to verify the separation |
| Protected patches | A (0046 ApprovedTriggerSwitches) and B (0048 MigrationGuardTests pin) AUTHORIZED at docs/protected-diffs-batch3 @961b8a21. C: scope approved, final authorization after exact patch + owner-applied label. 0048 integration only after emergency-flag MAC resolution (D-572) | |
| 0074/3.20(c) | CSV/XLSX first; MT940/CAMT.053 versioned adapters later; per-format capability matrices; zero tolerance; no write-off; independent reviewer before closure; D-048 reconciliation decisions approved | 0074 rev4 |
| Authorized SQL | 0046,0047,0048,0067,0068,0069,0070,0071,0073,0075 individually authorized (exact hashes/commits in the owner message and MIGRATION-AUTHORIZATION-INDEX); 0072/0074 revised, new hashes only after independent review | |

## Owner decisions, later 2026-12-11 (0072, 0074, protected patches)
| Id | Decision | Next action |
|---|---|---|
| 0072 Q1 | Only an administrator with a DEDICATED permission may increase storage quotas, with independent approval | rev7 (code/SQL), reviewed |
| 0072 Q3 | Legacy unscanned attachments must be successfully scanned before download | rev7 verify + test |
| 0072 Q4 | Isolated quarantine retention configurable under the retention policy; no automatic purge, no invented legal period | rev7 |
| 0072 Q5 | Scan history preserved in the audit trail | rev7 verify |
| 0072 Q7/Q8 | first clean scan of a new upload needs no human approval; independent release approver gives a mandatory reason; infected never released | built |
| 0072 hash | NOT authorized. The rev6 hash 9db805f3… is WITHDRAWN (new decisions change the design); final hash only after independent review of rev7 | |
| 0074 | Bank reconciliation policies remain approved; complete independent review of rev4, then present the final SHA-256. NOT authorized for merge | review running |
| Protected patches | A (0046 ApprovedTriggerSwitches, CONDITIONAL: both triggers t_359332ac/r_d3408f58 and t_3e3d4119/r_2601e368 verified RESTORED after the migration incl. failure path), B (0048 pin), C (10 additive backend.yml generator --check steps; Batch 3 applies its 8, the other 2 with the 0073/0075 batch) authorized at docs/protected-diffs-batch3 @961b8a21; the owner-only ci-change-approved label is still required | applied in Batch 3 |
| SA-04/SA-05 | Approved in principle; final protected diffs need SEPARATE authorization | prepare exact diffs |
| Capacity | Maintain six active subagents when independent authorized work exists; at most two concurrent heavy PostgreSQL suites | |
| L4a Q-4/Q-7 (D-577) | Q-7: genuine reversals/corrections explicitly LINKED to an already counted transaction never consume another Trial transaction and never refund the original; a new posting or repost consumes a NEW transaction; no bypass through imports, APIs, retries, restores or alternative posting paths. Q-4: two modes: (1) Trial LIMIT REACHED: linked corrections, drafts and master data within Trial limits allowed, new counted postings blocked; (2) licence READ-ONLY (expired/unverified/unentitled): sign-in, reading, reporting, export, backup, licence recovery allowed (restore of the installation's own verified backup is a DESIGN READING of architecture 3.3, not part of this owner text); an existing in-progress draft PRESERVED on state change but no new drafts and no further edits; posting, reversals, approvals, imports, master-data writes blocked. NOT a migration authorization; D-569 activation blocker unchanged | implemented on `feature/4.2-l4a-local` (pure policy, seam, Trial counter, acceptance tests AT-L4A-Q4-01..03, AT-L4A-Q7-01..06); delta review |

## Superseded / VOID SQL hashes (never authorize these)
- 0072: a4049dd0…058d (draft), b88769f3…27a4 (rev4), 762f1797…0baa (rev5), 9db805f3…0a8c (rev6, withdrawn 2026-12-11).
- 0074: 322d4844…e167 (draft), 883c1b42…0f1c (rev2), c736044e…b8da (rev3). Rev4 755eaf11…5af9 is under review, NOT authorized.
- Licensing service schema (draft, unauthorized, branch-only): d17798ac…246b and 0def1ada…bbee are superseded by 6db66a89…9ed2.
