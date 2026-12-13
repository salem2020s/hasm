'use strict';
// Teardown that survives SIGTERM/SIGINT/SIGHUP of the test runner (review NEW2-L4): functions registered here run once on normal exit AND when the runner is signalled (the validate driver's
// timeout sends SIGTERM). Every function must be idempotent and delete ONLY what this run created.
const fns = []; let ran = false;
function runAll() { if (ran) return; ran = true; for (const f of fns.splice(0).reverse()) { try { f(); } catch (e) { /* best effort */ } } }
process.on('exit', runAll);
for (const sg of ['SIGTERM', 'SIGINT', 'SIGHUP']) process.on(sg, () => { runAll(); process.exit(143); });
module.exports = { onExit: (f) => { ran = false; fns.push(f); }, runAll };
