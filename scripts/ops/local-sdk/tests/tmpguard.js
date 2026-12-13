'use strict';
// Every test process works in ONE private temporary directory (TMPDIR) that is removed on exit and on SIGTERM/SIGINT (review NEW2-L4): no more hundreds of leftover /tmp directories per run.
// Child processes (node --test subprocesses, python tests) inherit TMPDIR. Set LSDK_KEEP_TMP=1 to keep it for debugging.
const fs = require('fs');
const os = require('os');
const path = require('path');
if (!process.env.LSDK_TMPGUARD) {
  const base = fs.mkdtempSync(path.join(os.tmpdir(), 'lsrun-')); fs.chmodSync(base, 0o755);
  process.env.TMPDIR = base; process.env.LSDK_TMPGUARD = base;
  require('./cleanup').onExit(() => { if (!process.env.LSDK_KEEP_TMP) fs.rmSync(base, { recursive: true, force: true }); });
}
