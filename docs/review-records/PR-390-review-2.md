# PR 390 review 2
- Head reviewed: bbd2b751877d120336fcfab0218787d4a6776094 (main ec5b5a21 is an ancestor). Same independent reviewer session (Opus family); full diff (11 files) + delta.
- Checks: typecheck; vitest web 1820 / ui 227 / api-client 107; build; check-qa; Playwright mobile-slice5+smoke+probe 23/23 on head and on main for comparison; screenshots of the 900px cue (en/ar) and 360px wrapped tabs (ar) inspected.
- M-1 FIXED (mask-image on .tabs, RTL mirrored, off on phones, -webkit- form included). M-2 FIXED (tablist-only scrollLeft; window scroll 0 on head and on main). L-1, L-2, L-3 FIXED. No test weakened; no new strings; no new global selectors.
- N-1 (Low): the 1.75rem fade can partly fade an adjacent fully visible tab/focus ring; optional follow-up (scroll the active tab clear of the fade width). L-4 recorded. Author-reported ~34px window scroll at 1366x120 could not be reproduced by the reviewer on either head or main.
- Verdict: APPROVE. No Critical/High/Medium open. Not verified by reviewer: full e2e on this head, Tauri build, hosted CI exact head (lead gate).
