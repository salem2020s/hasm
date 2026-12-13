'use strict';
// Every test process works in ONE private temporary directory (TMPDIR) that is removed on exit and on SIGTERM/SIGINT (review NEW2-L4): no more hundreds of leftover /tmp directories per run.
// Child processes (node --test subprocesses, python tests) inherit TMPDIR. Set LSDK_KEEP_TMP=1 to keep it for debugging.
const fs = require('fs');
const os = require('os');
const path = require('path');
if (!process.env.LSDK_TMPGUARD) {
  const base = fs.mkdtempSync(path.join(os.tmpdir(), 'lsrun-')); fs.chmodSync(base, 0o755);
  process.env.TMPDIR = base; process.env.LSDK_TMPGUARD = base;
  require('./cleanup').writeOwner(base);   // owner file: lets a later run recognise this run as DEAD (cancellation/SIGKILL) and scrub only its own ledger entries
  require('./cleanup').onExit(() => { if (!process.env.LSDK_KEEP_TMP) fs.rmSync(base, { recursive: true, force: true }); });
  if (process.getuid && process.getuid() === 0) { const tp = require('./cleanup').startTracker(); if (tp) require('./cleanup').onExit(() => { try { process.kill(tp, 'SIGTERM'); } catch (e) { /* gone */ } }); }   // M2: ledger of this run's processes of the reserved uid range
}
// F-08: every directory a test creates under /var/lib with a Local SDK test prefix is recorded in the run's ledger, so the residue scrub removes only what THIS run created.
if (!fs.mkdtempSync.__lsdkLedger) {
  const orig = fs.mkdtempSync;
  const patched = function (prefix, ...rest) { const d = orig.call(fs, prefix, ...rest); try { if (typeof d === 'string' && /^\/var\/lib\/hasm-ls/.test(d)) require('./cleanup').recordDir(d); } catch (e) { /* best effort */ } return d; };
  patched.__lsdkLedger = true; fs.mkdtempSync = patched;
}
