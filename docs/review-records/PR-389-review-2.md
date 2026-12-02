# PR 389 review 2
- Head reviewed: 00b79750be637e6b4d7c2e1d02ed370b0aac57ee (review 1 was 84a543d1). Same independent reviewer session (Opus family), full diff + delta.
- Checks: typecheck clean; full web vitest 1814 passed; build passed; qa:screens cash vouchers 4/4, ar and en 1920 screenshots inspected; probes 0.1+0.2 JOD=0.300, 10.1+20.2 USD=30.30, no lines 0.00, 1e300 file size "".
- H1 FIXED (exact sumDecimalText). L2 (lineNet via formatCountText, Q-2a comment), L3 (bare % consistent en/ar), L4 (ceiling 6), L5, L7 (D-344) FIXED. L1 recorded in D-344/policy doc (accepted, no data/posting effect). L6 partly addressed.
- New Low L8: bare percent values use Count class (same output); semantic only.
- Open Lows (follow-ups): L1 input vs display decimals; L6 Pricing quote % / lineNet test; L8 percent-without-sign option; pre-existing Journal.tsx:405 number+code in one isolate.
- Verdict: APPROVE. No Critical/High/Medium open. Not verified by reviewer: Tauri build, hosted CI exact head (lead gate).
