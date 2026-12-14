# CI-REQUEST (M-C): register the stage 3 node tests

`.github/**` is protected; Local did not edit it. In `.github/workflows/backend.yml`, in the existing step that runs the loadtest node tests (`node --test ...` around the `smoke.test.js` line), add these files (the directory form of `node --test` is not used by this repository's step):

```
tools/loadtest/tests/stage3-foundation.test.js tools/loadtest/tests/stage3-writes.test.js tools/loadtest/tests/stage3-mixed.test.js tools/loadtest/tests/stage3-contention.test.js tools/loadtest/tests/stage3-step.test.js tools/loadtest/tests/stage3-bulkseed.test.js
```

Verified locally: all six files together with perf, smoke and soak tests: 96 tests, 96 passed, 0 failed, 0 skipped. Runtime about 15 s (the contention deadline test alone waits about 10 s).
