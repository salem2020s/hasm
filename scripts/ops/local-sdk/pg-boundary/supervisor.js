'use strict';
// ONE root-side supervisor inside ONE private network + PID namespace (review H1). Like scripts/test-pg/run-isolated.sh:
//   unshare --net --pid --fork --kill-child --mount-proc -- node local-sdk-pg-boundary.js --_inner <plan>
// Inside, in this order and in THE SAME namespace: bring the private loopback up, refuse if anything already listens, create the cluster from the pinned root-owned script
// (it listens on 127.0.0.1:5433 of THIS namespace; the creation step is NOT started with --kill-child, so the cluster outlives the script), run the unprivileged build and
// test steps, then destroy the cluster. Connection secrets reach ONLY the test step: parsed from the cluster's secrets/test-env.sh into the spawn environment of that one
// process (never argv, never a file readable by anyone else). When the supervisor exits the kernel kills every process of the namespace.
const fs = require('fs');
const crypto = require('crypto');
const path = require('path');
const { spawnSync } = require('child_process');
const { BrokerError, assertRootOwnedPath } = require('../broker/util');

const WRAPPER = path.join(__dirname, 'local-sdk-pg-boundary.js');
const own = () => fs.readlinkSync('/proc/self/ns/net');
const LO_UP = 'import socket, fcntl, struct\ns = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)\nf = struct.unpack("16sH", fcntl.ioctl(s, 0x8913, struct.pack("16sH", b"lo", 0)))[1]\nfcntl.ioctl(s, 0x8914, struct.pack("16sH", b"lo", f | 1))';
const PY = ['/usr/bin/python3', '/usr/local/bin/python3'].find((x) => fs.existsSync(x)) || '/usr/bin/python3';

function listening() {
  const out = [];
  for (const f of ['/proc/self/net/tcp', '/proc/self/net/tcp6']) {
    let t; try { t = fs.readFileSync(f, 'utf8'); } catch (e) { continue; }
    for (const l of t.split('\n').slice(1)) { const c = l.trim().split(/\s+/); if (c[3] === '0A') out.push(parseInt(c[1].split(':').pop(), 16)); }
  }
  return [...new Set(out)].sort((a, b) => a - b);
}
function parseSecrets(text) {
  const env = {};
  for (const l of text.split('\n')) { const m = /^export (HASM_TEST_[A-Z0-9_]+)='([^'\n]*)'$/.exec(l); if (m) env[m[1]] = m[2]; }
  return env;
}
// Executed INSIDE the namespace (as the pid-1 child of unshare).
function runInner(planFile, outerNs, runStep) {
  if (process.getuid() !== 0) throw new BrokerError(17, 'the supervisor must run as root');
  assertRootOwnedPath(planFile);
  const st = fs.lstatSync(planFile);
  if (!st.isFile() || (st.mode & 0o077)) throw new BrokerError(17, 'plan file must be a regular 0600 file');
  const plan = JSON.parse(fs.readFileSync(planFile, 'utf8'));
  const ns = own();
  if (ns === outerNs) throw new BrokerError(17, 'the supervisor is not in a private network namespace; refusing');
  const lo = spawnSync(PY, ['-I', '-c', LO_UP], { encoding: 'utf8', env: { PATH: '/usr/bin:/bin' } });
  if (lo.status !== 0) throw new BrokerError(3, `cannot bring the private loopback up: ${lo.stderr}`);
  const pre = listening();
  if (pre.length) throw new BrokerError(17, `the private namespace already has listening sockets (${pre.join(',')}); refusing`);
  const steps = []; let failed = null; let secrets = {};
  const run = (s) => {
    const sstep = { ...s };
    if (s.secrets) sstep.env = { ...(s.env || {}), ...secrets };
    const r = runStep(sstep, {});
    const rec = { id: s.id, status: r.status, ns: own() };
    if (r.status !== 0) rec.stderr_tail = String(r.stderr || '').slice(-300);
    steps.push(rec);
    if (s.id === 'create-cluster' && r.status === 0) {
      rec.listening_after_create = listening();
      try { secrets = parseSecrets(fs.readFileSync(path.join(s.env.HASM_TEST_ROOT, 'secrets', 'test-env.sh'), 'utf8')); } catch (e) { rec.status = 3; rec.stderr_tail = 'secrets file unreadable'; }
    }
    return rec.status === 0;
  };
  for (const s of plan.steps) { if (s.always) continue; if (failed) continue; if (!run(s)) failed = s.id; }
  for (const s of plan.steps) if (s.always) { if (!run(s) && !failed) failed = s.id; }
  return { ok: !failed, failed, steps, ns };
}
// Host side: write the plan (root-owned, 0600, inside the root-created run directory) and run the supervisor in the namespace.
function runNamespaced({ runDir, steps, extraEnv, runTimeoutS }) {
  const planFile = path.join(runDir, `plan-${process.pid}-${crypto.randomBytes(4).toString('hex')}.json`);
  fs.writeFileSync(planFile, JSON.stringify({ steps }), { mode: 0o600, flag: 'wx' });
  const r = spawnSync('/usr/bin/unshare', ['--net', '--pid', '--fork', '--kill-child', '--mount-proc', '--', process.execPath, WRAPPER, '--_inner', planFile, own()],
    { encoding: 'utf8', env: { PATH: '/usr/bin:/bin', ...(extraEnv || {}) }, maxBuffer: 256 * 1024 * 1024, timeout: ((runTimeoutS || 14400) * 1000), killSignal: 'SIGKILL' });   // wall-clock limit of the whole namespace (review NEW2-L1)
  let o = null; try { o = JSON.parse(r.stdout.trim().split('\n').pop()); } catch (e) { o = null; }
  if (!o) return { ok: false, failed: 'supervisor', steps: [{ id: 'supervisor', status: r.status === null ? 1 : r.status, stderr_tail: String(r.stderr || '').slice(-300) }] };
  return o;
}
module.exports = { runInner, runNamespaced, listening, parseSecrets, WRAPPER };
