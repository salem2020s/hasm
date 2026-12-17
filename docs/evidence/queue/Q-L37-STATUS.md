# Q-L37 STATUS: C2 WP-C2-6 (workbench page shell) and the two Q-L35 Lows
- Branch `local/q-l37-c2-wp6` from integration head 56a809fd7. Status: DELIVERED (WIRED: no; the shell is unmounted and unregistered, WP-C2-8 is held by agent C's registry files).
## Delivered
- `apps/web/src/pages/Lw26/bank-workbench/ReconWorkbenchShell.tsx` (new, host-less, props only): header (account Combobox, Open session behind the display probe), identity strip (`RecordHead`, state as text and icon, opened-by You/Another, revision, open-flag count, reviewer), shared `Tabs` Matching (SLOT for WP-C2-7, dirty while pairs are staged) / Difference (one row per currency, never summed, as-of text, Reload) / Flags (count in the label, open/reviewed select, Acknowledge dialog with note 1..500 and counter, note kept on error), sticky action bar (`useStickyActionBar`, class `jrn-actions`: selection summary, Clear, Reload, Export ActionMenu CSV/XLSX/PDF, DISABLED Close with the only permitted hint, Review session primary with confirm dialog: 409 reviewer_not_independent and 412 explained, success moves to the Flags tab), states loading / denied / gated / not found / error with retry / stale banner / notice, read-only banner for reviewed or closed.
- `reconWorkbenchShell.test.tsx` 12 tests (EN and AR rendering, tabs, difference, flags, ack, review, read-only, export, states, close hint).
- Only existing catalogue keys are used (`lwb1.recon.*`, `lwb1.rwb.*`, `error.*`, `loading`); NO new text invented and `messages*.ts` untouched.
- Q-L35 L1: `entityLookup.ts` scope is now `^c:[0-9a-f]{32}$` (a `/b:` branch part is refused); negative test. Q-L35 L2: `invalidPairs` also flags a non-GUID statement or journal id, so `runMatches` returns `blocked` and sends nothing (the old test that pinned a throw was updated to the new contract); tests.
## Not done / requests (see CLOUD-REQUESTS Q-L37-*)
- Clearance finding M-5 is superseded by Q-L23: `statementLines[].amount` is the remainder; the key `col.statementAmountFull` ("Statement amount (full)") is therefore misleading. The shell does not use it; the Matching tab (WP-C2-7) needs the decision.
- Type import of the snapshot types is by relative path because `lw/index.ts` (agent C) does not export them.
- Texts the clearance does not give (not invented; the shell reuses existing keys): a Close button label (the hint text is the label), a "not found" page text (reuses `error.session_not_found`), a generic load-error text (the code is shown).
## Executed
- see RESULT below.
## NOT RUN
- Screenshots (both locales, 1920x1080, 1366x768, 960x600): the shell is unmounted, no harness mounts it, so no screenshot exists; G1 and the geometry gates (two tables side by side, accordion at 960x600, strip collapse) stay OPEN. Hosted CI. Real-backend run. Native.
## RESULT
- web vitest: 7 failed / 3238 passed, the same 7 as the baseline (errorCodes 5, messages 1, mobileFormsCss 1), no new failure; new shell test 12/12.
- api-client vitest (whole package): 15 files, 261 passed. typecheck 0 errors; build OK; check-qa OK.
- Mutation checks: shell (Close enabled, Review enabled when read-only, note cleared on error, 409 mapping removed, note-length check removed) 4 tests failed, all killed; Lows: removing the `/b:` refusal and the GUID check failed 3 tests, killed.
## Update (lead note): integration head 0b5307b37 merged (no rebase)
- The earlier runs used a borrowed `node_modules` symlink (it resolved `@hasm/api-client` to another checkout). Removed; `npm ci --offline` in this worktree; `readlink -f node_modules/@hasm/api-client` is now this worktree's `packages/api-client`.
- Re-run on the merged tree with the own install: typecheck 0 errors, build OK, check-qa OK, api-client vitest 23 files / 420 passed, web vitest 5 failed / 3356 passed (the 5 are the known `errorCodes.test.ts` failures, no new failure; the shell test passes).
- The addendum texts: the shell uses only existing keys; no key edited (`messages.lwb1.recon.ts` belongs to agent C, Q-L39); the visual parts of WP-C2-5/7 are not in this item.
