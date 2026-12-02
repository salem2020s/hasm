# PR 387 review 2
- Head reviewed: fd58c77436a127bad3b747792d71f4e8011f6232 (review 1 was 0b2185a6). Same independent reviewer session; re-ran own probes; 24 author tests + 11 probes.
- H-1, H-2, M-1, M-2, L-1..L-4 verified FIXED. Reverse Dr C line balances.
- Verdict: REQUEST CHANGES. M-3 (per-return expectedC rounding allowed repeated recognised returns to over-credit C: cost 0.02, executed 4, four returns of 1 with T=0.01 accepted), M-4 (line state not checked for consistency; kDrift trusted it), L-5 (test fixture/comment inconsistent with cumulative rule).
