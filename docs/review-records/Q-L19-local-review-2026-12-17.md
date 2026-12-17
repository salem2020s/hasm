# Independent review record: Q-L19 C2 bank reconciliation request/snapshot/catalog work packages

* **Pull request:** none (Local-led integration branch review; candidate branch `local/q-l19-c2-recon`, owner directive: review by a Local agent other than the author)
* **Head SHA reviewed (full 40 characters):** 76441c3c802e384b44e11342c3e19247339ca84e
* **Reviewer context:** separate Local agent, Claude Sonnet, NOT the author (author: Local agent B). Full diff read against `origin/feature/batch-1-2-cloud` @ e356b8e3c6d5 (`git diff origin/feature/batch-1-2-cloud...<head>`), merge check by `git merge-tree --write-tree` (clean, no conflict markers; the expected CLOUD-REQUESTS.md add/add is not a finding). Prompt: coordinator message "independent review of three candidates" (correctness, glossary, UI-MOD-BATCH-1 hot files, public-repo privacy, tests that assert the claims, own mutation probes).
* **Scope read:** the whole diff (11 files: api-client lw/{matchBody,snapshot}.ts + tests, apps/web messages.lwb1.recon.ts + test, matchAmountText.test.ts, Lw26/bank-workbench StatementFormatGuide.tsx (+test) and 2 lines in StatementImportPage.tsx, Q-L19-STATUS.md)
* **Checks run (commands and results):**
* Scratch worktree of the exact head: workspace tests: api-client 12 files 207 passed; web 7 failed | 3219 passed (3226), the 7 failures are the same pre-existing errorCodes (5), messages (1), mobileFormsCss (1) as on the integration head; ui 454 passed.
* Workspace typecheck: web and ui clean; api-client reports only the pre-existing `recurring.test.ts(4,19) TS6133 opsGate` (fixed on the Q-L14 branch); the new matchBody.test.ts typechecks.
* Mutation probe: made the trailing-zero strip in magnitudeKey unconditional (strips integer zeros too): matchBody.test.ts fails 2 of 23 (killed), restored.
* Reading of the code: amount body is built as a raw string, unquoted number, no parseFloat or JSON.stringify of the amount; grammar `^(0|[1-9][0-9]{0,14})(\.[0-9]{1,4})?$` plus an all-zero refusal; GUIDs validated before interpolation (no injection into the raw body). Snapshot reader: string-only figures, one re-read, route allow-list built on the shared route table, `refresh` keeps the previous unit on any error.
* Glossary: grep of messages.lwb1.recon.ts for forbidden variants (الصنف, المخزن, الاستاذ, ايرادات, Hasm, هسم) returns nothing; 168 keys, uniqueness test passes. Bank 'كشف' wording is the bank statement, distinct from the ledger «كشف حساب».
* Hot files: no change to messages.ts, screenRegistry.tsx, App.tsx, api-client src/index.ts, packages/ui, app.css. Lw26/bank-workbench is Local-owned (COORDINATION register). The catalog is intentionally NOT imported into messages.ts (held).
* Privacy: diff scanned, nothing found.
* Not run: build and check-qa (not re-run by the reviewer; the author reports both OK).
* **Findings:**
* Low L1: defaultMatchAmount has no test for integer magnitudes that differ only by trailing zeros (for example -100 against -1 must give an empty default); the mutation above shows the existing cases catch the unconditional strip only through the decimal fixtures. Add one fixture.
* Low L2: refuse of `.5` is documented by the author as a deviation (the shared parseAmount canonicalises it to 0.5); acceptable, needs the owner/lead decision recorded in the clearance doc.
* Low L3: `refresh` swallows an AbortError into `stale: true`; callers that abort deliberately must check the error. Document in the screen wiring slice.
* Critical 0, High 0, Medium 0, Low 3.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** The builder cannot send anything yet (raw-body option on the shared client is HELD) and the reader has no consumer, so no end-to-end behaviour exists; real-backend contract (Dec scale of served strings, R-1, R-2, R-4, R-9 gaps) NOT VERIFIED. Format guide not screenshotted (author lists screenshots NOT RUN); production build and check-qa not re-run by the reviewer.
* **Verdict:** approve

## Design fidelity
Q-L190
