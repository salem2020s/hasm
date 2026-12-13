'use strict';
// Child process for the multi-process admission atomicity test: argv = stateDir lockPath agentId job reservation token
process.env.HASM_SDK_ENV = 'test';
const path = require('path');
const [dir, lockPath, agent, job, rid, token] = process.argv.slice(2);
const F = require('../fixtures.js');
const cfg = F.normalizeConfig({ test_mode: true, state_dir: path.join(dir, 'state'), lock: { provider: 'test-flock', flock_path: lockPath, timeout_ms: 20000 }, sampler: { provider: 'static', samples: 2, interval_s: 30 }, policy: { local_workers_enabled: true } });
const NOW = Number(process.env.LSB_NOW); const sampler = new F.StaticSampler([() => F.mkSample({ ts: new Date(NOW).toISOString() })]);
const b = new F.Broker(cfg, { lock: new F.TestFlockProvider({ path: lockPath }), sampler, sleep: async () => {}, now: () => NOW });
b.admit({ agent_id: agent, job_id: job, reservation_id: rid, pg_workers: 1, fencing_token: Number(token) })
  .then((r) => { console.log(JSON.stringify({ ok: true, r })); }, (e) => { console.log(JSON.stringify({ ok: false, code: e.code, msg: e.message })); });
