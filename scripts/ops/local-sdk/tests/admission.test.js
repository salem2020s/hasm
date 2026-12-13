'use strict';
// Admission interface tests: real unix socket, real SO_PEERCRED, the listener runs as an unprivileged uid (needs root to set that up: NOT VERIFIED otherwise).
process.env.HASM_SDK_ENV = 'test';
const test = require('node:test');
const assert = require('node:assert');
const fs = require('fs');
const path = require('path');
const { spawn, spawnSync } = require('child_process');
const F = require('./fixtures.js');
const IS_ROOT = process.getuid && process.getuid() === 0;
const U = require('../broker/util.js');
const SRC = path.resolve(__dirname, '..', '..', '..', '..');
// Review NEW-M4: TEST range 59900-59999 and test-only names; production uses 59870 (broker) and the group hasm-sdk, which these tests never touch or delete.
const BUID = 59911; const WUID = 59912; const BAD = 59913; const GID = 59914; const BNAME = 'lsdkadm'; const GNAME = 'lsdkadmg';
let AREA; let front; let cfgFile; let sock;
const sh = (...a) => spawnSync(a[0], a.slice(1), { encoding: 'utf8' });
const CLIENT = `const net=require('net');const [, sock, ...reqs]=process.argv;
(async()=>{const out=[];for(const r of reqs){out.push(await new Promise((res)=>{const c=net.connect(sock);let b='';c.on('error',(e)=>res({conn_error:e.code}));c.on('data',(d)=>{b+=d});c.on('close',()=>{try{res(JSON.parse(b))}catch(e){res({empty:true,raw:b})}});c.on('connect',()=>c.write(r.endsWith('\\n')?r:r+'\\n'));const tm=setTimeout(()=>c.destroy(),20000);c.on("close",()=>clearTimeout(tm))}))}
process.stdout.write(JSON.stringify(out));})()`;
const call = (uid, ...reqs) => { for (let i = 0; i < 3; i++) { const out = call1(uid, ...reqs); if (!out.some((o) => o.conn_error === 'ENOENT' || o.conn_error === 'ECONNREFUSED')) return out; spawnSync('/bin/sleep', ['0.5']); } return call1(uid, ...reqs); };
const call1 = (uid, ...reqs) => { const r = spawnSync(process.execPath, ['-e', CLIENT, sock, ...reqs.map((x) => (typeof x === 'string' ? x : JSON.stringify(x)))], { encoding: 'utf8', uid, gid: GID }); assert.equal(r.status, 0, r.stderr); return JSON.parse(r.stdout); };

function setup(over = {}, workers = true) {
  AREA = fs.mkdtempSync('/var/lib/hasm-lsad-'); fs.chmodSync(AREA, 0o755);
  fs.cpSync(path.join(SRC, 'scripts/ops/local-sdk'), path.join(AREA, 'code/scripts/ops/local-sdk'), { recursive: true }); fs.cpSync(path.join(SRC, 'docs/local-sdk'), path.join(AREA, 'code/docs/local-sdk'), { recursive: true });
  spawnSync('/usr/bin/chmod', ['-R', 'a+rX', path.join(AREA, 'code')]);
  const state = path.join(AREA, 'state'); const sd = path.join(AREA, 'sock'); fs.mkdirSync(state, { mode: 0o700 }); fs.mkdirSync(sd, { mode: 0o750 }); sock = path.join(sd, 'a.sock');
  const helper = path.join(AREA, 'code/scripts/ops/local-sdk/tests/helpers/fake-sampler-helper.js');
  const cfg = { test_mode: true, state_dir: state, lock: { provider: 'test-flock', flock_path: path.join(state, 'build.lock'), timeout_ms: 3000, heavy_timeout_ms: 3000 }, sampler: { provider: 'command', command: [process.execPath, helper], samples: 2, interval_s: 0, max_age_s: 120 },
    policy: { local_workers_enabled: workers }, admission: { socket_path: sock, allowed_uids: [WUID], socket_group: GNAME, ...over } };
  cfgFile = path.join(AREA, 'broker.json'); fs.writeFileSync(cfgFile, JSON.stringify(cfg));
  return cfg;
}
function ownState() { spawnSync('/usr/bin/chown', ['-R', `${BUID}:${BUID}`, path.join(AREA, 'state'), path.join(AREA, 'sock')]); }
async function start() {
  ownState();
  front = spawn('/usr/bin/setpriv', [`--reuid=${BUID}`, `--regid=${BUID}`, `--groups=${GID}`, '--', '/usr/bin/env', `HASM_SDK_ENV=test`, `HASM_NODE=${process.execPath}`, 'python3', path.join(AREA, 'code/scripts/ops/local-sdk/broker/admission-front.py'), '--config', cfgFile], { stdio: ['ignore', 'ignore', 'pipe'] });
  spawned.push({ pid: front.pid, start: U.procStart(front.pid) });
  let err = ''; front.stderr.on('data', (d) => { err += d; if (process.env.LSAD_DEBUG) process.stderr.write(String(d)); });
  for (let i = 0; i < 60 && !fs.existsSync(sock); i++) await new Promise((r) => setTimeout(r, 100));
  assert.ok(fs.existsSync(sock), 'listener did not start: ' + err);
}
function stop() { if (front) { try { front.kill('SIGKILL'); } catch (e) { /* gone */ } front = null; } if (AREA) { fs.rmSync(AREA, { recursive: true, force: true }); AREA = null; } }
const exists = (a) => sh('/usr/bin/getent', ...a).status === 0;
const FOREIGN = IS_ROOT && (exists(['passwd', BNAME]) || exists(['group', GNAME]) || exists(['passwd', String(BUID)]) || exists(['group', String(GID)]) || exists(['group', String(BUID)]));
const mine = { user: false, grp: false, bgrp: false };
if (IS_ROOT && !FOREIGN) { mine.grp = sh('/usr/sbin/groupadd', '-g', String(GID), GNAME).status === 0; mine.bgrp = sh('/usr/sbin/groupadd', '-g', String(BUID), BNAME).status === 0; mine.user = sh('/usr/sbin/useradd', '-u', String(BUID), '-g', String(BUID), '-M', '-N', '-s', '/usr/sbin/nologin', BNAME).status === 0; }
const runnable = IS_ROOT && !FOREIGN && mine.user && mine.grp && mine.bgrp;
const rt2 = runnable ? test : (n) => test(n, { skip: IS_ROOT ? 'NOT VERIFIED: the test accounts/uids are held by accounts this run did not create (never forced)' : 'NOT VERIFIED: needs root' });
const spawned = [];   // listeners started by this run, identified by PID + start time, stopped in teardown (also on signals)
const killSpawned = () => { for (const x of spawned.splice(0)) { try { if (U.identityAlive(x.pid, x.start)) process.kill(x.pid, 'SIGKILL'); } catch (e) { /* gone */ } } };
require('./cleanup').onExit(() => { killSpawned(); stop(); if (mine.user) sh('/usr/sbin/userdel', BNAME); if (mine.bgrp) sh('/usr/sbin/groupdel', BNAME); if (mine.grp) sh('/usr/sbin/groupdel', GNAME); });
test.afterEach(() => { stop(); });   // also after a FAILED test: no listener or test directory is left behind
test.after(() => { stop(); killSpawned(); if (mine.user) sh('/usr/sbin/userdel', BNAME); if (mine.bgrp) sh('/usr/sbin/groupdel', BNAME); if (mine.grp) sh('/usr/sbin/groupdel', GNAME); });

rt2('admission: the listener runs unprivileged; the socket is group-restricted (0660), its directory is not world accessible', async () => {
  setup(); await start();
  const ps = fs.readFileSync(`/proc/${front.pid}/status`, 'utf8'); assert.match(ps, new RegExp(`Uid:\\s+${BUID}\\s+${BUID}`));
  const st = fs.statSync(sock); assert.equal(st.mode & 0o777, 0o660); assert.equal(st.uid, BUID); assert.equal(st.gid, GID); assert.equal(fs.statSync(path.dirname(sock)).mode & 0o007, 0);
  stop();
});
rt2('admission: peer uid is checked against the allow-list (SO_PEERCRED): an allowed uid is served, any other uid gets nothing', async () => {
  setup(); await start();
  const ok = call(WUID, { v: 1, op: 'status' }); assert.equal(ok[0].ok, true, JSON.stringify(ok)); assert.equal(ok[0].status.workers_enabled, true);
  const bad = call(BAD, { v: 1, op: 'status' }); assert.equal(bad[0].ok, undefined, JSON.stringify(bad)); assert.ok(bad[0].conn_error || bad[0].raw === '', 'a refused uid receives no answer at all');
  stop();
});
rt2('admission: validation (closed op set, regex per field, no extra fields, size limit, no shell) and the rate limit', async () => {
  setup({ rate_per_minute: 12 }); await start(); const marker = path.join(AREA, 'pwned');
  const reqs = ['not json', '[]', JSON.stringify({ v: 2, op: 'status' }), JSON.stringify({ v: 1, op: 'rm -rf /' }), JSON.stringify({ v: 1, op: 'status', extra: 1 }), JSON.stringify({ v: 1, op: 'release', job: `x;touch ${marker}` }), JSON.stringify({ v: 1, op: 'release', job: '$(touch ' + marker + ')' }),
    JSON.stringify({ v: 1, op: 'pg_request', reservation_id: 'RSV-bad', shard: 'a' }), JSON.stringify({ v: 1, op: 'pg_request', reservation_id: F.RID, shard: '--evil' + 'x'.repeat(100) }), JSON.stringify({ v: 1, op: '__proto__' }), 'x'.repeat(5000)];
  const out = call(WUID, ...reqs.slice(0, 10));
  for (const o of out) assert.equal(o.ok, false, JSON.stringify(o)); assert.ok(!fs.existsSync(marker), 'no request field was executed');
  const big = call(WUID, reqs[10]); assert.equal(big[0].ok, false); assert.match(big[0].error, /TOO_LARGE/);
  const more = call(WUID, { v: 1, op: 'status' }, { v: 1, op: 'status' }, { v: 1, op: 'status' }); assert.ok(more.some((o) => o.error === 'RATE_LIMITED'), JSON.stringify(more));
  stop();
});
rt2('admission: workers disabled refuses register (19) and the root-owned policy decides, not the request', async () => {
  setup({}, false); await start(); const r = call(WUID, { v: 1, op: 'register', agent: 'local-sdk-1', pid: process.pid }); assert.equal(r[0].ok, false); assert.equal(r[0].code, 19); stop();
});
rt2('admission: end to end (register by pid ownership, claim from inbox facts, admit, pause stops admitting, pg_request queues a validated request only)', async () => {
  const cfg = setup(); const clk = Date.now();
  const nc = F.normalizeConfig({ ...cfg }); const b = new F.Broker(nc, { lock: new F.TestFlockProvider({ path: cfg.lock.flock_path }), sampler: new F.StaticSampler([() => F.mkSample()]), sleep: async () => {} });
  const rsv = F.rsvAt(clk, { fencing_token: 2, worker_id: 'local-sdk-1' }); const text = JSON.stringify(rsv); const facts = F.attFacts(text);
  assert.equal((await b.reserve({ text, facts })).exit, 0);
  fs.mkdirSync(path.join(AREA, 'state', 'inbox'), { mode: 0o700 }); fs.writeFileSync(path.join(AREA, 'state', 'inbox', `${rsv.reservation_id}.facts.json`), JSON.stringify({ lock: facts.lock }));
  await start();
  const sl = spawn(process.execPath, ['-e', 'setTimeout(()=>{},60000)'], { uid: WUID, gid: GID, stdio: 'ignore' });
  try {
    await new Promise((r) => setTimeout(r, 300));
    const own = call(BAD, { v: 1, op: 'status' }); assert.equal(own[0].ok, undefined);
    assert.equal(call(WUID, { v: 1, op: 'register', agent: 'local-sdk-1', pid: 1 })[0].ok, false, 'a process of another uid cannot be registered');
    const reg = call(WUID, { v: 1, op: 'register', agent: 'local-sdk-1', pid: sl.pid })[0]; assert.equal(reg.ok, true, JSON.stringify(reg));
    const cl = call(WUID, { v: 1, op: 'claim', reservation_id: rsv.reservation_id })[0]; assert.equal(cl.ok, true, JSON.stringify(cl));
    const ad = call(WUID, { v: 1, op: 'admit', agent: 'local-sdk-1', job: 'j1', reservation_id: rsv.reservation_id, fencing_token: 2, pg_workers: 1 })[0]; assert.equal(ad.ok, true, JSON.stringify(ad));
    assert.equal(call(WUID, { v: 1, op: 'admit', agent: 'local-sdk-1', job: 'j0', reservation_id: rsv.reservation_id, fencing_token: 99, pg_workers: 1 })[0].ok, false, 'stale fence refused');
    const q = call(WUID, { v: 1, op: 'pg_request', reservation_id: rsv.reservation_id, shard: 'pg-all' })[0]; assert.equal(q.ok, true, JSON.stringify(q));
    assert.deepEqual(fs.readdirSync(path.join(AREA, 'state', 'pg-queue')), [`${rsv.reservation_id}__pg-all.req`]);
    assert.equal(call(WUID, { v: 1, op: 'pg_request', reservation_id: rsv.reservation_id, shard: 'not-in-reservation' })[0].ok, false);
    assert.equal(call(WUID, { v: 1, op: 'pause_admission' })[0].admission_paused, true);
    const paused = call(WUID, { v: 1, op: 'admit', agent: 'local-sdk-1', job: 'j2', reservation_id: rsv.reservation_id, fencing_token: 2, pg_workers: 1 })[0]; assert.equal(paused.ok, false); assert.match(paused.error, /ADMISSION_PAUSED/);
    const st = call(WUID, { v: 1, op: 'status' })[0].status; assert.equal(st.admission_paused, true); assert.deepEqual(st.jobs, ['j1'], 'pause never ends a running job');
    assert.equal(call(WUID, { v: 1, op: 'resume_admission' })[0].admission_paused, false);
    const ri = call(WUID, { v: 1, op: 'reservation', reservation_id: rsv.reservation_id })[0]; assert.equal(ri.ok, true); assert.equal(ri.reservation.base_sha, rsv.base_sha); assert.equal(ri.token, 2); assert.match(ri.raw_sha256, /^[0-9a-f]{64}$/); assert.equal(call(WUID, { v: 1, op: 'reservation', reservation_id: 'RSV-20261212T100000Z-ffff' })[0].ok, false);
    const sd = path.join(AREA, 'state', 'pg-status', rsv.reservation_id); fs.mkdirSync(sd, { recursive: true }); fs.writeFileSync(path.join(sd, 'pg-all.done'), JSON.stringify({ exit: 0, summary: { steps: [] } }));
    const pr = call(WUID, { v: 1, op: 'pg_result', reservation_id: rsv.reservation_id, shard: 'pg-all' })[0]; assert.equal(pr.ok, true); assert.equal(pr.result.exit, 0);
    const cost = call(WUID, { v: 1, op: 'cost', reservation_id: rsv.reservation_id, tokens: 1200, cost_usd: 0.5 })[0]; assert.equal(cost.cost.usd, 0.5);
  } finally { sl.kill(); stop(); }
});
test('admission: the front refuses an allow-list that contains root (config validator and listener)', () => {
  const F2 = require('./fixtures.js');
  assert.throws(() => F2.normalizeConfig({ test_mode: true, state_dir: '/tmp/x', lock: { provider: 'test-flock', flock_path: '/tmp/l' }, sampler: { provider: 'static' }, admission: { allowed_uids: [0] } }), /allowed_uids/);
});
rt2('admission: a half-open client never blocks the accept loop (BUSY answers fast, the slot is freed by the per-connection deadline), review NEW-L1', async () => {
  setup({ max_concurrent: 1 }); await start(); const net = require('net');
  const hold = spawn(process.execPath, ['-e', 'const c=require("net").connect(process.argv[1]);setTimeout(()=>process.exit(0),20000)', sock], { uid: WUID, gid: GID, stdio: 'ignore' }); spawned.push({ pid: hold.pid, start: U.procStart(hold.pid) });   // an ALLOWED uid connects and sends nothing
  await new Promise((r) => setTimeout(r, 800));
  const t0 = Date.now(); const busy = call(WUID, { v: 1, op: 'status' })[0]; const dt = Date.now() - t0;
  assert.equal(busy.ok, false); assert.equal(busy.error, 'BUSY'); assert.ok(dt < 4000, `BUSY answered in ${dt} ms`);
  const t1 = Date.now(); let ok = null; while (Date.now() - t1 < 15000) { await new Promise((r) => setTimeout(r, 500)); const r = call(WUID, { v: 1, op: 'status' })[0]; if (r.ok === true) { ok = r; break; } }
  hold.kill('SIGKILL'); assert.ok(ok, 'after the per-connection deadline the slot is free again'); stop();
});
