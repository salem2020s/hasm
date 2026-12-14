# M-C / P5 results

Command: `node --test tools/loadtest/tests/stage3-step.test.js` -> 10 tests, 10 passed, 0 failed, 0 skipped (first run 9/10: my test asserted "no non-GET request" but session login is a POST; the assertion now allows only login/session/company paths and names offenders).

Delivered: `step`, `endurance`, `growth` commands; `capacity.js` (`parseSteps`, `parseTargets`, `checkStepBudget`, `findKnee`, `enduranceDrift`, `parseLevel`); `opts.classes` filter in `mixed.js`.
Checks: knee is the earliest exceeding step (mutation test), equal-to-target does not exceed, tiny targets make the knee appear at step 1, budget over 4 h and bad steps refused before any request, 4 h endurance maximum enforced, growth issues no write, canary secrets absent.
NOT VERIFIED: any real step/endurance run on reference hardware; server-side memory/connection/bloat growth; targets are proposals (OD-PERF).
