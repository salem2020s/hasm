# HYG9: unrecovered-implementation check of the retained and held branches (Q-H2, Local agent D, 2026-12-17)

Method (executed against `origin/main` e1da17897 and the integration branch fc05fa42d, 718 remote branches not in HYG6 A/B/C or the HYG8 deletion proposals): for each head, (1) ancestor of main or of the integration branch, else (2) every file changed since its merge-base with main is compared with the integration tree: identical, or its exact blob exists in the integration history (superseded later), else classified: product code or tests, protected path, or document; for code, the unique commits touching the file are listed and checked against the integration history. Per-branch results: `HYG9-RETAINED-CLASSIFICATION.tsv`. Nothing was merged, deleted or applied.

## Result (718 branches)
| Class | Branches | Meaning |
|---|---|---|
| COVERED-MAIN / COVERED-INT / COVERED | 27 / 273 / 80 | head in main, head in the integration history, or every changed file identical or superseded by an integrated blob |
| EVIDENCE-PRESERVED | 128 | documents only; every blob is in main, the integration tree or the PR 826 archive branch tree, or is a superseded intermediate version of a living document |
| EVIDENCE-DISTINCT-AT-RISK | 118 | documents whose path and blob exist nowhere else (379 files): NOT deletable; they keep the branch as the only copy until archived |
| SUPERSEDED-ITERATION | 32 | review and validation iterations: the same code exists in a later integrated form (see below) |
| LAUNCHER-CHAIN-RP15 | 24 | Local SDK / launcher / broker / multi-agent code absent from the integration tree: the discontinued launcher chain (owner decision RP-15, OWNER-2026-12-14-BROKER-DISCONTINUED), not product code |
| UNRECOVERED-KNOWN | RP-04b/Q-L9 4, RP-06 1, RP-07 1, RP-15 1 | already tracked, see below |
| PROTECTED-OR-MIGRATION | 23 | mig-guard hardening, tail stack, validation branches carrying registry or workflow edits, ci/diag: Cloud/owner scope |
| ACTIVE-LOCAL-WORK | 3 | Q-L14, Q-L16, Q-L17 branches (Local lead and agents A/B) |
| NO-MERGE-BASE | 2 | `feature/session-coordination`(-test): orphan histories |
| RECOVERY-CANDIDATE-PREPARED | 1 | `claude/session-continuity` (below) |

**There is no unrecovered product code outside the items below.** The apparent unrecovered commits on 32 review/validation branches were checked individually: N-6 rounds 4-6 are integrated as rounds up to 15 (e.g. 4c4fa4773, 84cf23f51); the N-3 recurring contract is integrated (6b22ab370, 95edd4e2e); N-8 Sales adapters exist (`SalesReturnFactsSource.cs`, `SalesReturnSnapshotMapper.cs`, `MasterReadAuthorityAdapters.cs`); `SqlReportDesignStore.cs` was only moved to `Designer/Sql/` (`a11c213fe` and later); the LW-V3 I02 scheduler Deferred outcome is present in `RecurringScheduler.cs`; LW-V3 I01 Linux manifest was recovered by Cloud (`f457ba052`); `cloud-warn-triage` is Q-C11.

## Recovery proposals (real product code or tests, or tooling absent from the integration tree)
| # | Candidate | Exact head | Files and area | Duplicates current work? | Review | Conflicts | State |
|---|---|---|---|---|---|---|---|
| RC-1 | `claude/session-continuity` | 6c866223e9156ec19c44fbb2a9ff143f11e5a428 | 8 files, all added: `scripts/ops/pre-exit-audit.{js,sh}`, `scripts/ops/tests/pre-exit-audit.test.js`, `scripts/ops/wait-ci.sh`, `docs/SESSION-CONTINUITY.md`, `docs/session-exits/README.md`, two owner-request documents (the protected-change patch is a document, NOT applied). Area: session tooling (Cloud lead operations), unprotected paths | No (not in the queue, not in HYG8) | Cloud docs and shell review (Sonnet); the protected patch needs the owner (CLAUDE.md/SESSION-ROTATION.md scope), not requested here | none (new files; scripts/ops/ has no pre-exit-audit) | PREPARED: branch `local/q-h2-recover-session-continuity` @ c3aff6912b58 (base fc05fa42d); `node --test scripts/ops/tests/pre-exit-audit.test.js` 14 passed, 0 failed, 0 skipped, `bash -n` OK (LOCAL EVIDENCE). Not merged. |
| RC-2 | LW-V3 slice E, I04 scoped entity pickers (`b71e91af5`, 27 FE files incl. new `kit/entityPicker.test.tsx`) | on `local/LW-V3` 9ac163e7b, `feature/local-v3-continuous` 078a9dea3, `chatgpt/console-v08`, `claude/lbm-03-runtime-v08-review` | Lw16/Lw26 report kit, `messages.lwb1.common.ts` | YES: queue row Q-L9 and HYG8 RP-04b; also `9fe4a3978` (bound EntityFilter options to 50) belongs to it | design fidelity | lead's frontend messages area | NOT prepared (duplicate; lead's area) |
| RC-3 | LW-V3 slice D cost-of-sales sign guard (`03513ca4e`) | local/LW-V3 | `CostOfSalesDerivation.cs` + tests, accounting | YES: agent C `local/q-h1-recover-rp04a` | Opus accounting | none | prepared by agent C |
| RC-4 | `feature/pg-template-db` | af5826bbf076 | `PgTemplates.cs`, `PgCatalogDigest.cs`, `TemplateCloneEquivalenceTests.cs` + 40 variants (PG test infrastructure) | YES: HYG8 RP-06, owner decision | PG policy (only sanctioned entries) | PG test harness | NOT prepared (owner decision) |
| RC-5 | `feature/mobile-web-slice-4` | 45ac93d82983 | `ResponsiveTables.tsx` (+test), `mobileTables.css` (+test) in `packages/ui` | YES: HYG8 RP-07 | design clearance (Codex-owned `packages/ui`) | Codex area | NOT prepared |
| RC-6 | `claude/ls-000-package` | c5edde3d4570 | `scripts/ops/merge-only-check.js` (+test) | YES: HYG8 RP-15 | owner decision | none | NOT prepared |
| RC-7 | `claude/mig-guard-harden` family (`mgharden-review`, `migguard-review-2`) | dcc05fa2c162 (and reviews) | `MigrationGuardLiteralTests.cs`, `MigrationGuardLiteralMessageTests.cs`, `MigrationGuard.cs`: protected migration guard | YES: Q-C4 owner package (HYG8 RP-13) | Opus + owner | protected | NOT touched |
| RC-8 | Launcher chain (24 branches, class LAUNCHER-CHAIN-RP15) | see classification | `scripts/ops/local-worker/**`, `scripts/ops/local-sdk/**` console, broker and launcher scripts and tests | related to HYG8 RP-15 | owner decision (retain or reject the discontinued chain); if retained, a Windows validation | none | NOT prepared |
| RC-9 | `local/q-l14`, `local/q-l16`, `local/q-l17` | active | `clientTransport.ts`, `dpapi.rs`, `draft_commands.rs`, `RecurringSchedulerApiSetup.cs`, `OfflineDraftsApiSetup.cs` | these ARE the queue items | their owners | areas A/B/lead | ACTIVE, out of scope |

No candidate in the lead's or agents A/B's areas was prepared; RC-2 and RC-9 are named only.

## Not verified
The classification is blob/path based; a branch whose functionality was re-implemented under different paths and content is reported SUPERSEDED only where the commit evidence above shows it. The 32 SUPERSEDED-ITERATION rows were verified by commit family, not file by file.
