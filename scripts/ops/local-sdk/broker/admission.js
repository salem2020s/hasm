'use strict';
// Narrow, UNPRIVILEGED admission interface (owner decision 3). The listener (admission-front.py) runs as the unprivileged broker user, checks the kernel-provided peer
// uid (SO_PEERCRED) against the root-owned allow-list, enforces size and rate limits and hands ONE request to this handler as a child process (argv array, no shell,
// request on stdin). The handler validates the JSON strictly (closed set of operations, regex per field, no extra fields), then calls the reviewed Broker. Nothing here
// executes any request field. Root-side steps are never started from here: pg_request only drops a validated {reservation id, shard} request file that the root-side
// drain (pg-boundary/drain.js) re-authorises against the broker state before it runs anything.
const fs = require('fs');
const path = require('path');
const { spawnSync } = require('child_process');
const L = require('../lib.js');
const { BrokerError, procUid, iso } = require('./util');

const RE = { agent: /^local-sdk-[0-9]{1,2}$/, job: /^[A-Za-z0-9._-]{1,64}$/, rid: /^RSV-[0-9]{8}T[0-9]{6}Z-[0-9a-f]{4}$/, shard: /^[A-Za-z0-9._-]{1,64}$/, sha: /^[0-9a-f]{40}$/, start: /^[0-9]{1,20}$/ };
const T = {
  agent: (v) => typeof v === 'string' && RE.agent.test(v), job: (v) => typeof v === 'string' && RE.job.test(v), rid: (v) => typeof v === 'string' && RE.rid.test(v),
  shard: (v) => typeof v === 'string' && RE.shard.test(v), sha: (v) => typeof v === 'string' && RE.sha.test(v), start: (v) => typeof v === 'string' && RE.start.test(v),
  int: (v) => Number.isInteger(v) && v >= 0 && v <= 2 ** 31, pg: (v) => Number.isInteger(v) && v >= 1 && v <= 3, bool: (v) => typeof v === 'boolean',
  obj: (v) => v && typeof v === 'object' && !Array.isArray(v), num: (v) => typeof v === 'number' && Number.isFinite(v) && v >= 0 && v < 1e9,
};
// op -> { required fields, optional fields } (a field not listed is refused)
const OPS = {
  status: { req: {}, opt: {} },
  register: { req: { agent: 'agent', pid: 'int' }, opt: { start: 'start' } },
  heartbeat: { req: { agent: 'agent' }, opt: {} },
  deregister: { req: { agent: 'agent' }, opt: {} },
  claim: { req: { reservation_id: 'rid' }, opt: {} },
  admit: { req: { agent: 'agent', job: 'job', reservation_id: 'rid', fencing_token: 'int' }, opt: { pg_workers: 'pg' } },
  release: { req: { job: 'job' }, opt: {} },
  checkpoint: { req: { reservation_id: 'rid', checkpoint: 'obj', remote_head: 'sha' }, opt: { facts: 'obj' } },
  complete: { req: { reservation_id: 'rid', head: 'sha', fencing_token: 'int' }, opt: {} },
  pause_admission: { req: {}, opt: {} },
  resume_admission: { req: {}, opt: {} },
  pg_request: { req: { reservation_id: 'rid', shard: 'shard' }, opt: {} },
  pg_result: { req: { reservation_id: 'rid', shard: 'shard' }, opt: {} },
  reservation: { req: { reservation_id: 'rid' }, opt: {} },
  cost: { req: { reservation_id: 'rid', tokens: 'num', cost_usd: 'num' }, opt: {} },
};
function validate(req, maxBytes) {
  if (!T.obj(req)) throw new BrokerError(17, 'REQUEST_INVALID: not an object');
  if (JSON.stringify(req).length > maxBytes) throw new BrokerError(17, 'REQUEST_TOO_LARGE');
  if (req.v !== 1) throw new BrokerError(17, 'REQUEST_INVALID: v must be 1');
  const spec = OPS[req.op];
  if (!spec || !Object.prototype.hasOwnProperty.call(OPS, req.op)) throw new BrokerError(17, 'REQUEST_INVALID: unknown op');
  const known = new Set(['v', 'op', ...Object.keys(spec.req), ...Object.keys(spec.opt)]);
  for (const k of Object.keys(req)) if (!known.has(k)) throw new BrokerError(17, `REQUEST_INVALID: field ${k} not allowed`);
  for (const [k, t] of Object.entries(spec.req)) if (!(k in req) || !T[t](req[k])) throw new BrokerError(17, `REQUEST_INVALID: field ${k}`);
  for (const [k, t] of Object.entries(spec.opt)) if (k in req && !T[t](req[k])) throw new BrokerError(17, `REQUEST_INVALID: field ${k}`);
  return req;
}
const safeName = (rid, shard) => `${rid}__${shard}`;
const readJsonSafe = (f) => { try { return JSON.parse(fs.readFileSync(f, 'utf8')); } catch (e) { return null; } };

// Handles one validated request. `peer` = { uid } from the kernel; `broker` = reviewed Broker; `cfg` = normalized broker config.
async function handle(req, peer, broker, cfg, now = Date.now) {
  const ad = cfg.admission;
  if (!ad.allowed_uids.includes(peer.uid)) throw new BrokerError(17, 'PEER_REFUSED: uid is not allowed');
  const r = validate(req, ad.max_request_bytes);
  const ok = (o) => ({ ok: true, ...o });
  if (r.op !== 'status') broker._requireEnabled();      // the root-owned policy decides: workers disabled = every state-changing request refuses (exit 19)
  switch (r.op) {
    case 'status': return ok({ status: await broker.status() });
    case 'register': {
      if (procUid(r.pid) !== peer.uid) throw new BrokerError(17, 'REGISTER_REFUSED: the process is not owned by the requesting uid');
      return ok(await broker.register(r.agent, r.pid, r.start));
    }
    case 'heartbeat': return ok(await broker.heartbeat(r.agent));
    case 'deregister': return ok(await broker.deregister(r.agent));
    case 'claim': {
      const s = broker.readState(); const e = s.reservations[r.reservation_id];
      if (!e) throw new BrokerError(17, 'RESERVATION_UNKNOWN');
      const facts = readJsonSafe(path.join(cfg.state_dir, 'inbox', `${r.reservation_id}.facts.json`));   // broker-owned inbox, written by the trusted fetch/reserve step only
      if (!facts || !facts.lock) throw new BrokerError(17, 'CLAIM_REFUSED: no trusted lock facts in the inbox for this reservation');
      const claim = { reservation_id: r.reservation_id, fencing_token: e.token, base_sha: e.rsv.base_sha, worker_id: e.rsv.worker_id, claimed_at: iso(now()) };
      const v = await broker.claim({ reservation_id: r.reservation_id, claim, facts: { lock: facts.lock, claim_server_time: iso(now()) } });
      return { ok: v.exit === 0, exit: v.exit, verdict: v.verdict };
    }
    case 'admit': return ok(await broker.admit({ agent_id: r.agent, job_id: r.job, reservation_id: r.reservation_id, pg_workers: r.pg_workers, fencing_token: r.fencing_token }));
    case 'release': return ok(await broker.release(r.job));
    case 'checkpoint': {
      const v = await broker.checkpoint({ reservation_id: r.reservation_id, checkpoint: r.checkpoint, remote_head: r.remote_head, facts: r.facts || {} });
      if (v.exit === 0 && ad.cost_in_checkpoint !== false) { /* cost recorded separately by op cost */ }
      return { ok: v.exit === 0, exit: v.exit, verdict: v.verdict };
    }
    case 'complete': { const v = await broker.complete({ reservation_id: r.reservation_id, head: r.head, fencing_token: r.fencing_token }); return { ok: v.exit === 0, exit: v.exit, verdict: v.verdict }; }
    case 'pause_admission': return ok(await broker.setAdmissionPaused(true));
    case 'resume_admission': return ok(await broker.setAdmissionPaused(false));
    case 'cost': return ok(await broker.recordCost(r.reservation_id, r.tokens, r.cost_usd));       // display/fact only: there is no cap anywhere
    case 'pg_request': {
      broker._requireEnabled();
      const s = broker.readState(); const e = s.reservations[r.reservation_id];
      if (!e || e.status !== 'IN_PROGRESS') throw new BrokerError(17, 'RESERVATION_NOT_IN_PROGRESS');
      if (!e.rsv.expected_tests.includes(r.shard)) throw new BrokerError(17, 'SHARD_NOT_IN_RESERVATION');
      if (!Object.values(s.jobs).some((j) => j.reservation_id === r.reservation_id && j.kind === 'pg')) throw new BrokerError(17, 'NOT_ADMITTED: admit a pg job first');
      const dir = path.join(cfg.state_dir, 'pg-queue'); fs.mkdirSync(dir, { recursive: true, mode: 0o750 });
      const f = path.join(dir, `${safeName(r.reservation_id, r.shard)}.req`);
      try { fs.writeFileSync(f, JSON.stringify({ reservation_id: r.reservation_id, shard: r.shard, at: iso(now()), uid: peer.uid }), { flag: 'wx', mode: 0o640 }); } catch (er) { if (er.code === 'EEXIST') throw new BrokerError(17, 'PG_REQUEST_PENDING'); throw er; }
      return ok({ queued: safeName(r.reservation_id, r.shard) });
    }
    case 'reservation': {   // the ROOT-HELD copy: worker-side checks must use this, never a reservation file the worker can edit
      const e = broker.readState().reservations[r.reservation_id]; if (!e) throw new BrokerError(17, 'RESERVATION_UNKNOWN');
      return ok({ reservation: e.rsv, status: e.status, token: e.token, raw_sha256: e.raw_sha256 });
    }
    case 'pg_result': {
      const f = path.join(ad.pg_status_dir || path.join(cfg.state_dir, 'pg-status'), r.reservation_id, `${r.shard}.done`);   // written by root into a ROOT-OWNED directory only
      const o = readJsonSafe(f); const pending = fs.existsSync(path.join(cfg.state_dir, 'pg-queue', `${safeName(r.reservation_id, r.shard)}.req`));
      return ok({ pending, result: o });
    }
    default: throw new BrokerError(17, 'REQUEST_INVALID');
  }
}
// CLI used by the front: node admission.js --config <file> --peer-uid <n>   (request JSON on stdin, one JSON line out)
async function main(argv, stdin, env = process.env) {
  const get = (k) => { const i = argv.indexOf(k); return i >= 0 ? argv[i + 1] : undefined; };
  let out; let code = 0;
  try {
    const { loadConfig } = require('./config'); const { buildBroker } = require('./local-sdk-broker');
    const cfg = loadConfig(get('--config'), env);
    const uid = Number(get('--peer-uid')); if (!Number.isInteger(uid)) throw new BrokerError(17, 'peer uid missing');
    if (Buffer.byteLength(stdin) > cfg.admission.max_request_bytes) throw new BrokerError(17, 'REQUEST_TOO_LARGE');
    let req; try { req = JSON.parse(stdin); } catch (e) { throw new BrokerError(17, 'REQUEST_INVALID: not JSON'); }
    out = await handle(req, { uid }, buildBroker(cfg, env), cfg);
  } catch (e) { code = e instanceof BrokerError ? e.code : 3; out = { ok: false, error: String(e.message).slice(0, 300), code }; }
  return { out, code };
}
if (require.main === module) {
  const env0 = require('./util').effectiveEnv(process.env, __dirname);
  let buf = ''; process.stdin.setEncoding('utf8'); process.stdin.on('data', (d) => { buf += d; if (buf.length > 1 << 20) process.exit(17); });
  process.stdin.on('end', async () => { const r = await main(process.argv.slice(2), buf, env0); process.stdout.write(JSON.stringify(r.out) + '\n'); process.exitCode = r.code === 0 ? 0 : 17; });
}
module.exports = { handle, validate, OPS, main };
