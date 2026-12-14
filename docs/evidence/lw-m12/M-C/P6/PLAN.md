# M-C / P6 plan: API bulk seeding and overlay markers

Goal: `lib/stage3/bulkseed.js` + commands `bulkseed` and `marker`. Resumable by measured counts (only missing indices created, overlap window re-checked, find-before-recreate after transient failures), bounded pool, failures counted with index, `--dry-run`, same plan/codes as `lib/seed.js`. `marker` records O1/O2/O3 timestamps only.
Tests: `stage3-bulkseed.test.js` (resume, overlap repair, transient create, abort on errors, dry run, counting rules, command refusals, canary, marker).
Docs: `docs/PERF-LOAD-STAGE3.md` (snapshot-restore note, limits), `CI-REQUEST.md`, `NEEDS.md`.
Why not call `seed()`: it has no start offset and does one lookup per record; stage 1 file stays untouched.
