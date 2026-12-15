# LW-M17 M-C (T-ADM-005, 4.6 S2 and S8): analysis

Read: `docs/evidence/lw-47/S2-AUDIT.md`, `S8-EVIDENCE.md`, `NEEDS.md`, `docs/PHASE-4.6.md` rows TR-4.6-*.

| Row | State | Migration-free and wiring-free work left for Local? |
|---|---|---|
| TR-4.6-BUNDLE-AUDIT-APPROVAL | OPEN | no: needs 4.5 service/DB wiring, CLI audit writer and 4.1 approval routing (Cloud) |
| TR-4.6-BUNDLE-CONTENTS | pure renderer exists (`SupportBundleSections`), wiring OPEN | no: reading health and migration level is the 4.5 wiring |
| TR-4.6-REDACTOR-LIMITS | S1 revision done, residual limits pinned by tests | no: owner S1 file (`LogRedactor`) is outside the allowed paths |
| TR-4.6-AUDIT-EXPORT-GOVERNANCE | owner-reserved | no (owner decision) |
| TR-4.6-LOWS-46-47 | Lows (2)-(4) open | no: change `Program.cs` / provider design, Cloud |
| live /health coverage | not tested (S2-AUDIT task 6) | possible test only against the live endpoint, belongs to Api tests; not started: no new finding to prove |

Constraint found: `LogRedactorTests.Only_the_adopting_sinks_use_the_redactor_S2_S5` pins the files that mention `LogRedactor` (LW-47 NEEDS N-1); a new file under `Diagnostics/Operations` that mentions the redactor would break it, so none was written.

Outcome: no code written for M-C; every remaining row depends on Cloud wiring, an owner decision, or a file outside the allowed paths (recorded as NEEDS N-4).
