# Independent review record: Q-L14 LW-B1 wording, OpsTransport, cli-reference

* **Pull request:** none (Local-led integration branch review; candidate branch `local/q-l14-frontend-completion`, owner directive: review by a Local agent other than the author)
* **Head SHA reviewed (full 40 characters):** 97b9603e09e38db979b8906ad82119b42285a14b
* **Reviewer context:** separate Local agent, Claude Sonnet, NOT the author (author: the Local lead). Full diff read against `origin/feature/batch-1-2-cloud` @ e356b8e3c6d5 (`git diff origin/feature/batch-1-2-cloud...<head>`), merge check by `git merge-tree --write-tree` (clean, no conflict markers; the expected CLOUD-REQUESTS.md add/add is not a finding). Prompt: coordinator message "independent review of three candidates" (correctness, glossary, UI-MOD-BATCH-1 hot files, public-repo privacy, tests that assert the claims, own mutation probes).
* **Scope read:** the whole diff (14 files: 7 messages.lwb1.*.ts catalogs, api-client lw/index.ts and lw/ops/{clientTransport,index,recurring.test}, docs/admin-guide/cli-reference.md, Q-L14-STATUS.md)
* **Checks run (commands and results):**
* Scratch worktree of the exact head: `npm run test --workspaces --if-present` (flock -o): api-client api-client 177 passed (base head 174, +3 new tests); web vitest 7 failed | 3185 passed (3192); ui 454 passed. The 7 failures are errorCodes.test.ts (5), messages.test.ts (1), mobileFormsCss.test.ts (1): the same pre-existing set as on the integration head (the head run had 8 failures: these 7 plus one load-dependent timeout in imports.test.tsx that passes on the candidate), so no new failure.
* Workspace typecheck on the head: exit 0 (the TS6133 `opsGate` error of the integration head is fixed here).
* Mutation probe 1: removed the `%2e`/`%2e%2e` segment check in clientTransport.ts: 'refuses every other path, traversal and method' fails (killed), restored.
* CLI claims checked against Hasm.Admin/Program.cs at this head: `identity-tag` argument shape (7 args incl. `--operator`) and exits Ok 0/Failed 1/Usage 2; `backup-retention-apply` maps retention_deletion_inactive to BadConfig = 3; the closed backup commands return 3 (Program.cs 1145-1150). All three doc corrections match the code.
* Glossary: «المادة»/«المواد», «المستودع/المستودعات» now used (approved owner terms D-338); grep of messages.lwb1*.ts for the forbidden variants (الصنف, الأصناف, المخزن, المخازن, مخازن) returns nothing.
* Hot files: no change to messages.ts, screenRegistry.tsx, App.tsx, api-client src/index.ts, packages/ui, app.css. api-client `src/lw/index.ts` and `lw/ops/*` (Local-owned lw folder) are touched; they are not the reserved `src/index.ts`.
* Privacy: diff scanned, nothing found.
* Not run: check-qa and the production build (not re-run in this review; the author reports them).
* **Findings:**
* Low L1 (messages.lwb1.printlib.ts): «مستند مخزني» for stock_document is not the approved glossary term «مستندات حركة المخزون» (singular form would be «مستند حركة مخزون»). Not a forbidden variant, the same wording is already shipped in messages.stock.ts and messages.notifications.ts, so the glossary test passes; align in the terminology slice.
* Low L2: createOpsTransport has no consumer until the held `createApiClient(...).ops` source lands (stated in the file and the STATUS), so the guard is exercised only by its own tests; the method allow-list GET/POST/PUT matches the OpsTransport type and no adapter issues another verb.
* Low L3: the second guard clause (whitespace, backslash, `#`) has no dedicated assertion if the listed path samples change; the traversal and foreign-host cases are covered (mutation killed).
* Critical 0, High 0, Medium 0, Low 3.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** Native/Tauri behaviour, the real `ops` source and screens consuming the catalogs are not part of this diff and NOT VERIFIED. check-qa and build not re-run by the reviewer.
* **Verdict:** approve

## Design fidelity
Q-L140
