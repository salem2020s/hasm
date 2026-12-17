# Q-L12 STATUS

| Field | Value |
|---|---|
| Work item | Q-L12 |
| Implementation owner | Claude Local (CLI) |
| Responsible | Q-L12 implementer agent under the Local lead |
| Working branch | local/q-l12-admin-guides |
| Starting commit | d45d05eee1a8b66104d48b41e4f0be06dae04794 (origin/feature/batch-1-2-cloud) |
| Functional scope | Bilingual (EN + AR) administrator/operations guides for implemented behaviour: backup/restore and recovery drills, audit export/verify/retention, identity and approval administration commands, update verify/preflight (apply stays "not wired"), Linux operations, troubleshooting. Installer and licensing chapters EXCLUDED. |
| Shared-file reservations | docs/admin-guide/README.md and cli-reference.md: link lines only; docs/user-guide/DRAFT-V3-OPERATIONS-{AR,EN}.md only; NEW docs/admin-guide/{backup-restore,audit-and-retention,identity-and-approvals,updates,linux-operations,troubleshooting}{.md,.ar.md} |
| Start UTC | 2026-12-17T01:56Z |
| Status | DELIVERED |
| Last pushed SHA | see git log of this branch |

## Delivered
Six bilingual guide pairs under `docs/admin-guide/` (see Parity table) plus link lines in `docs/admin-guide/README.md` and the two `docs/user-guide/DRAFT-V3-OPERATIONS-{EN,AR}.md` files. No source, test, tool, workflow or protected file was edited. Every guide carries its own step-to-source checklist table (step, command, source file:line) at the end of the guide (`## 10. Step-to-source checklist` in backup-restore and troubleshooting, `## 7` in audit-and-retention and updates, `## 8` in identity-and-approvals and linux-operations); the Arabic file carries the same table. Written only from `Program.cs` usage text and the code it dispatches to, `scripts/linux/*`, `deploy/linux/*`, `docs/runbooks/linux/INSTALL.md` (linked, not copied) and the Q-L3 results (linux-operations section 7, copied from INSTALL.md section 5).

## Parity table (AR/EN, computed by script on the committed files)
| Guide | Files | Sections EN / AR | Checklist and numbered step rows EN / AR | Commands, paths, codes in code spans |
|---|---|---|---|---|
| Backup, restore, recovery drills | backup-restore.md / backup-restore.ar.md | 11 / 11 | 19 / 19 | identical (165 code spans) |
| Audit keys, verify, export, retention | audit-and-retention.md / audit-and-retention.ar.md | 8 / 8 | 12 / 12 | identical (105 code spans) |
| Identity, approvals, role grants | identity-and-approvals.md / identity-and-approvals.ar.md | 9 / 9 | 13 / 13 | identical (166 code spans) |
| Updates (verify, preflight, approval, status) | updates.md / updates.ar.md | 8 / 8 | 6 / 6 | identical (104 code spans) |
| Linux operations | linux-operations.md / linux-operations.ar.md | 9 / 9 | 12 / 12 | identical (93 code spans) |
| Troubleshooting | troubleshooting.md / troubleshooting.ar.md | 11 / 11 | 20 / 20 | identical (169 code spans) |

Section numbers and headings order are identical (script compared the list of `## n.` numbers per pair: equal for all six). Code spans differ only by the placeholder `Program.cs:<line>` versus `Program.cs:<السطر>`, excluded above. Commands and paths are Latin script in code formatting in the Arabic files. Arabic terms follow the shipped wording of `docs/user-guide/DRAFT-V3-OPERATIONS-AR.md` and the approved glossary entries (`docs/QA/GLOSSARY.md`: legal hold = تعليق الإتلاف لأسباب قانونية, retention policy = سياسة الاحتفاظ); the glossary has no entry for most administrative terms (backup, restore, audit), so those are NOT glossary-approved wording.

## Validation executed (2026-12-17, worktree of this branch)
| Check | Command | Result |
|---|---|---|
| Static language rules | `node tools/verify/check-qa.js` | `check-qa OK` |
| Documentation and traceability | `node tools/verify/check-docs.js` | `Documentation and traceability check passed` |
| Markdown links added | script resolving every relative link in the 12 new files, README.md and both DRAFT-V3 files | 0 broken |
| Every command in the guides exists in the usage switch | script comparing each backticked hyphenated command with the commands of `validUsage` (`Program.cs:138-230`) | no unknown command (hits were role keys, request kinds, `user-id` and `systemd-analyze` in a recorded Q-L3 result) |
| Cited line numbers | spot check of 27 cited `Program.cs`, `AuditExportCommands.cs` and `UpdateApply*.cs` lines | all matched the claim |
| Adversarial self-review | every claim of exit code, message and option re-read against source; two defects found in the existing `cli-reference.md` (Q-L12-1, Q-L12-2); three of my own drafts corrected (readiness exit 6 or 7, a recommendation not in source removed, install-layout line cites) | done |

## NOT DONE / NOT VERIFIED
- Independent bilingual editorial review of the Arabic and English text: Cloud's (Q-L12-3). No human sign-off is claimed.
- Nothing was executed against a real server, real PostgreSQL, real backup media or real Linux host: every behaviour statement is source reading. The Linux results are the Q-L3 WSL2 local evidence only.
- No tests were run (documentation only); `AdminCliReferenceConformanceTests` was not run (it reads `cli-reference.md`, which is unchanged).
- Excluded by scope: installer, licensing (D-569), update apply and signing (stated as not wired / owner-gated), Windows, HTTP API reference.
- Not described because the source usage text does not describe them: contents of `Hasm__Backup__Destinations`, retention option names, `AccessApprovalRequestSpec` kind options, package and trust-list formats, preflight check identifiers.
- Defects in existing shared files left for Cloud: CLOUD-REQUESTS Q-L12-1 and Q-L12-2 (`cli-reference.md` exit codes). The `cli-reference.md` file itself was not edited.
