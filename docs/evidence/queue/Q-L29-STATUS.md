# Q-L29 STATUS: Lows of the integrated Local reviews
- Branch `local/q-l29-review-lows` from integration head 08e754cc2. Status: DELIVERED (see results).
- Item 1 (`.5`, lead decision 2026-12-17: the approved CLEARANCE-C2 is binding): `hasLeadingDigit` and `matchAmountFromTyped` in `lw/matchBody.ts` refuse a typed amount without a leading digit (`.5`, `-.5`, `,5`, Arabic decimal mark first) BEFORE the shared normaliser; the shared parser is unchanged. Tests in `matchBody.test.ts` and `apps/web/src/matchAmountText.test.ts`.
- Item 2 (Q-L19 L1): tests that -100/-1, 100/1, 10/1, 1000/10 give an empty default.
- Item 3 (Q-L19 L3): `refresh` doc comment and a test pinning AbortError -> stale:true.
- Item 4 (Q-L14 Low): SKIPPED: `local/q-l14-fix-dotseg` is NOT integrated (lead owns that file until then).
- Item 5 (Q-L4 Low): pointer line appended to `q-l4/launch-smoke.txt`.
## Executed
- api-client vitest `src/lw`: 9 files, 91 tests passed; web `matchAmountText.test.ts` 4 passed.
- Mutation check (removed leading-digit rule, trailing-zero-blind magnitude compare, AbortError rethrow): 6 tests failed, all killed; restored.
- typecheck 0 errors; build OK; check-qa OK.
## NOT RUN
- Full web vitest (only api-client lw and the touched web file; the web change is a test file); hosted CI.
