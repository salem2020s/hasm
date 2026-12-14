# M-C P4 PLAN: contention scenarios C1, C2, C4

`lib/stage3/contention.js` + command `contention` (--sessions 2..100 default 10, --rounds 1..1000 default 5, --only c1,c2,c4, --max-seconds 10..600 default 120: no new operation starts after the deadline; disposable load-test company only).
- C1 same-document race: one journal entry submitted, N sessions post it concurrently with the same revision: exactly one 2xx, no 5xx, read back: posted once, one number, one entry with that description.
- C2 numbering burst: N sessions post M entries concurrently; the numbers read back are unique and contiguous (checkNumbering) with no failed chain.
- C4 hot account: every entry debits ONE account; post timings (client side) give the lock-wait distribution; no 5xx and no deadlock error code.
Each ends with the P1 invariants (trial balance, numbering). C3 (recurring claim race) reported implemented:false (3.21 unwired).
Tests (stub): each scenario passes on a correct server and FAILS when the server misbehaves (mutations: double post accepted, duplicate number, deadlock 500), deadline bounds the run, bad options refused.
