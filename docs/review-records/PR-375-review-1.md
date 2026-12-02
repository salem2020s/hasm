# Independent review record

* **Pull request:** #375
* **Head SHA reviewed (full 40 characters):** 86936dda13606f40dc414c9d962ebd9e192fdb15
* **Reviewer context:** separate agent session (Claude Sonnet family, claude-sonnet-5-5), not the author's context. Prompt: review full diff vs origin/main, verify Installer is reachable only from Hasm.Admin, codes are operator-CLI identifiers, other guard tests unchanged/still cover, run errorCodes.test.ts.
* **Scope read:** full `git diff origin/main...origin/fix/main-errorcodes-installer` (1 file, 2 lines: SKIP_DIRS regex + doc comment in src/frontend/apps/web/src/errorCodes.test.ts); Installer/PostgresPreflight.cs usage; Hasm.Api grep; errorCodes.test.ts guards; D-329.
* **Checks run:** grep Hasm.Api for Installer/PostgresPreflight: no hits; only `src/backend/Hasm.Admin/Program.cs` references `Hasm.Infrastructure.Installer` (and Hasm.Api csproj has no Admin/Installer reference). Directory holds one file (PostgresPreflight.cs incl. PreflightMessages with AR/EN text; codes such as tls_unverified are only there). `npx vitest run src/errorCodes.test.ts` in a scratch worktree at the head: 21/21 pass. Same at origin/main: 1 fails (superset test, new tls_* literals), confirming the fix addresses the red.
* **Findings:**
  * Low: The Installer directory is not in INTERNAL_AREAS / INTERNAL_API_TRIPWIRE, so the "unreferenced by Hasm.Api" tripwire does not name PreflightMessages/PostgresPreflight. Today no Api or other Infrastructure file references Installer types (verified by grep), and the tripwire at line ~291 skips SKIP_DIRS, so Installer is also excluded as a scanned referencer. Gap is minor: a future Api wiring of PostgresPreflight would not fail the test. Follow-up suggestion: add `Installer/` to INTERNAL_AREAS and `PostgresPreflight|PreflightMessages|PreflightFacts` to the tripwire regex (test-only, would stay green now).
  * Low: the comment cites D-329 for the operator-CLI claim; D-329 confirms results are stable codes with AR/EN text.
* **Class check:** other SKIP_DIRS (Backup, Identity, Security, Audit, Encryption, ...) are the same class (operator-side/internal failures); Installer matches. No test removed or weakened: only the regex gains `|Installer` plus comment text; all 21 tests remain.
* **Blocker or High findings open:** none (no Critical/High/Medium)
* **NOT VERIFIED:** hosted CI on this head; full backend build.
* **Verdict:** approve

## Author response (lead)
Approved (no Critical/High/Medium). The Low (Installer is not covered by the INTERNAL tripwires: add `Installer/` to `INTERNAL_AREAS` and the preflight type names to the tripwire regex) is recorded as a follow-up test-only change; the fix is kept minimal because main is red.
