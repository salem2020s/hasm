'use strict';
// TEST reference helper for the lock protocol v1 (Linux, flock based). The real Windows helper is the owner's kit; conformance.js is the contract test for both.
const { spawn } = require('child_process');
const crypto = require('crypto');
const path = require('path');
const dir = process.env.FAKE_MUTEX_DIR || '/tmp';
const file = (name) => path.join(dir, 'mutex-' + crypto.createHash('sha1').update(name).digest('hex'));
const out = (o) => process.stdout.write(JSON.stringify({ v: 1, ...o }) + '\n');
let held = null;
function tryLock(name, ms, cb) {
  const args = ms === 0 ? ['-n'] : ['-w', String(ms / 1000)];
  const c = spawn('/usr/bin/flock', ['-x', ...args, file(name), '/bin/sh', '-c', 'echo L; read x'], { stdio: ['pipe', 'pipe', 'ignore'] });
  let ok = false;
  c.stdout.on('data', () => { if (!ok) { ok = true; cb(c); } });
  c.on('close', () => { if (!ok) cb(null); });
}
let buf = '';
process.stdin.setEncoding('utf8');
process.stdin.on('data', (d) => { buf += d; let i; while ((i = buf.indexOf('\n')) >= 0) { const l = buf.slice(0, i); buf = buf.slice(i + 1); handle(JSON.parse(l)); } });
process.stdin.on('end', () => { if (held) held.stdin.end('\n'); setTimeout(() => process.exit(0), 100); });
function handle(r) {
  if (/probe/i.test(String(r.name || ''))) { out({ status: 'error', error: 'only the production mutex name is accepted' }); process.exit(0); }   // like the production adapter
  if (r.op === 'acquire') tryLock(r.name, r.timeout_ms, (c) => { if (c) { held = c; out(Object.assign({ status: 'acquired', owner_pid: process.pid }, process.env.FAKE_MUTEX_STALE_HINT ? { abandoned: false, stale_holder_info: true } : {})); } else { out({ status: 'busy' }); process.exit(0); } });
  else if (r.op === 'release') { if (held) { const h = held; held = null; h.on('close', () => { out({ status: 'released' }); process.exit(0); }); h.stdin.end('\n'); } else { out({ status: 'released' }); process.exit(0); } }
  else if (r.op === 'probe') tryLock(r.name, 0, (c) => { if (c) { c.on('close', () => { out({ status: 'free' }); process.exit(0); }); c.stdin.end('\n'); } else { out({ status: 'busy' }); process.exit(0); } });
  else if (r.op === 'info') { out({ status: 'unsupported' }); process.exit(0); }
  else { out({ status: 'error', error: 'unknown op' }); process.exit(0); }
}
