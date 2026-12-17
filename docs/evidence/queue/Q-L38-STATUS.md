# Q-L38 STATUS (web vitest failures on the integration head)

| Field | Value |
|---|---|
| Work item | Q-L38 |
| Responsible agent | Local agent A |
| Working branch | local/q-l38-web-baseline (from integration head 0657114b9) |
| Status | DELIVERED (partial by design: 6 failures remain, all need decisions; see requests Q-L38-1..6 in CLOUD-REQUESTS.md) |

## Before (full web vitest on 0657114b9): 203 files, 8 failed / 3225 passed of 3233
| Failure | Root cause | Introduced by | Outcome |
|---|---|---|---|
| `learningPreferences.test.tsx` opening the Learning panel (1) | load-dependent timeout (1.8 s test under a saturated machine); passes when run with the other three failing files | not a defect | not changed; passed in the after run |
| `mobileFormsCss.test.ts` "adds no rule outside a media query" (1) | two non-media rules were appended after the slice-3 marker of `app.css` (row focus outline, sticky-head scroll padding) | `335199730` (2026-12-15, DataTable row navigation) | FIXED: both rules moved above the marker (no cascade conflict: slice 3 has no `.dt tr` outline or scroll-padding rule) |
| `messages.test.ts` 52 `lwb1.*` keys used by screens, missing from `catalog.en` (1) | the lwb1 files are not merged into the shell catalogue yet | integrated LW screens | NOT changed (agent C, WP-C1-1); request Q-L38-1 |
| `errorCodes.test.ts` (5) | backend batches of 2026-12-16 added services and codes (alerts `470c09280`, reconciliation reopen `f9d598bbe`, FX rate source, installer, updates, data-migration apply, compensation writer, cheque and allocation write wiring `bd1a067f2`, `857022de8`) without the classification the test demands | those commits | 33 codes of already-internal areas classified (Installer 13, Updates 4, DataMigration/Apply 8 plus 17 literals, Costing 8 plus 1 literal) with reasons that were verified: the files are in `INTERNAL_AREAS` and no class of them is referenced by Hasm.Api or Hasm.Admin (grep); 33 + 76 remaining codes and 7 tripwire files NOT classified: they need a client-visible decision or an approved text (requests Q-L38-3..6) |

## After: 203 files, 6 failed / 3227 passed of 3233
Remaining: `messages.test.ts` 1 (Q-L38-1) and `errorCodes.test.ts` 5 (Q-L38-2..6). No test, pin or count was weakened or deleted: the changes ADD entries with reasons to the closed lists and move CSS.

## Commands
- Full web vitest before and after (above), `tsc --noEmit` exit 0, `npm run build` OK, `node tools/verify/check-qa.js` OK.
## NOT RUN
Playwright, hosted CI, native, real backend. The `errorCodes` areas classified here still need the independent review that every list entry gets.
