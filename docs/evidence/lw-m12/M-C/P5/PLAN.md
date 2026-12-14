# M-C / P5 plan: step load (E1), endurance (E2), data growth helper (E3)

Goal: three commands built on the P3 mixed runner (`mixedOnce`), pure helpers in `lib/stage3/capacity.js`.
- `step`: one mixed run per step (default 10, 25, 50, 75, 100, 150 sessions, 600 s each, configurable, total bounded by the 4 hour soak hard maximum); knee = first step whose class corrected P95 exceeds its PROPOSED target (search 1000, screen 2000, save 3000, report 5000 ms; `--target-<class>`). Reported, never a verdict.
- `endurance`: one long run (default 3600 s, hard maximum 4 h from the soak limits), corrected P95 per class in equal windows (drift).
- `growth`: screens and reports only (R2/R3), no writes, report labelled with the MEASURED volumes and an optional `--level`.
Files: `lib/stage3/capacity.js`, `commands.js` (append), `mixed.js` (an `opts.classes` filter, 1 line), tests `stage3-step.test.js`.
Done when: tests pass, mutation check of the knee rule, canary test, bad options refused before any request.
Risks: client-side drift is not server-side growth (stated NOT VERIFIED).
