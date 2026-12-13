#!/usr/bin/env node
'use strict';
// CLI `local-sdk-broker`: node scripts/ops/local-sdk/broker/local-sdk-broker.js --config <file> <command> [options]
// Commands (pause/resume = admission; pause-reservation = lifecycle pause of one reservation): status | pause | resume | shutdown [--wait <s>] | register | heartbeat | deregister | admit | release | heavy | recover | reserve | claim | checkpoint | pause | reclaim | complete | sweep
// Output: one JSON line. Exit codes: 0 ok; 2 usage; 3 input/internal (fail closed); 14 stale fence; 17 policy/resource refusal; 18 lock busy; 19 workers disabled;
// lifecycle verdict commands pass the verifier exit codes (10-17) through.
const fs = require('fs');
const { spawn } = require('child_process');
const { loadConfig } = require('./config');
const { createLockProvider } = require('./lock-provider');
const { CommandSampler, WslHostSampler } = require('./sampler');
const { adapterCommand } = require('./adapter');
const { Broker } = require('./broker');
const { BrokerError } = require('./util');
const L = require('../lib.js');

function parseArgs(argv) {
  const a = { _: [] };
  for (let i = 0; i < argv.length; i++) {
    const t = argv[i];
    if (t === '--') { a.rest = argv.slice(i + 1); break; }
    if (t.startsWith('--')) { const k = t.slice(2); const nxt = argv[i + 1]; if (nxt === undefined || nxt.startsWith('--')) a[k] = true; else { a[k] = nxt; i++; } } else a._.push(t);
  }
  return a;
}
const readJson = (f) => { try { return JSON.parse(L.readTextFileTolerant(f)); } catch (e) { throw new BrokerError(3, `cannot read ${f}: ${e.message}`); } };
const readText = (f) => { try { return L.readTextFileTolerant(f); } catch (e) { throw new BrokerError(3, `cannot read ${f}: ${e.message}`); } };
const intArg = (v, name) => { if (v === undefined) return undefined; if (!/^[0-9]{1,9}$/.test(String(v))) throw new BrokerError(2, `${name} must be an integer`); return Number(v); };

function buildBroker(cfg, env) {
  const sm = cfg.sampler;
  if (!['command', 'wsl-host'].includes(sm.provider)) throw new BrokerError(3, 'the CLI supports only the command and wsl-host sampler providers');
  if (env.HASM_SDK_ENV !== 'test' && !sm.adapter) throw new BrokerError(17, 'production requires sampler.adapter (hash-verified release copy)');
  const command = sm.adapter ? () => adapterCommand(sm.adapter, env) : sm.command;
  const sampler = sm.provider === 'wsl-host' ? new WslHostSampler({ command }) : new CommandSampler({ command });
  return new Broker(cfg, { lock: createLockProvider(cfg, env), sampler });
}

async function run(argv, env = process.env) {
  const a = parseArgs(argv);
  const cmd = a._[0];
  if (!a.config || !cmd || a._.length !== 1) throw new BrokerError(2, 'usage: local-sdk-broker --config <file> <command> [options]');
  const cfg = loadConfig(a.config, env);
  const b = buildBroker(cfg, env);
  const need = (k) => { if (a[k] === undefined || a[k] === true) throw new BrokerError(2, `--${k} is required`); return a[k]; };
  const verdict = (v) => ({ out: v.verdict, exit: v.exit });
  switch (cmd) {
    case 'status': return { out: { schema: 'hasm-local-sdk-status/1', ...(await b.status()) }, exit: 0 };
    case 'pause': return { out: { schema: 'hasm-local-sdk-result/1', ...(await b.setAdmissionPaused(true)) }, exit: 0 };
    case 'resume': return { out: { schema: 'hasm-local-sdk-result/1', ...(await b.setAdmissionPaused(false)) }, exit: 0 };
    case 'shutdown': return { out: { schema: 'hasm-local-sdk-result/1', ...(await b.shutdown({ waitMs: (intArg(a.wait, 'wait') || 0) * 1000 })) }, exit: 0 };
    case 'recover': { const r = await b.withLock(async (s) => s.last_recovery); return { out: { recovered: r }, exit: 0 }; }
    case 'register': return { out: await b.register(need('agent'), intArg(need('pid'), 'pid'), a.start), exit: 0 };
    case 'heartbeat': return { out: await b.heartbeat(need('agent')), exit: 0 };
    case 'deregister': return { out: await b.deregister(need('agent')), exit: 0 };
    case 'admit': return { out: await b.admit({ agent_id: need('agent'), job_id: need('job'), reservation_id: need('reservation-id'), pg_workers: intArg(a['pg-workers'], 'pg-workers'), fencing_token: intArg(need('fencing-token'), 'fencing-token') }), exit: 0 };
    case 'release': return { out: await b.release(need('job')), exit: 0 };
    case 'heavy': {
      if (!a.rest || !a.rest.length) throw new BrokerError(2, 'heavy needs -- <command...>');
      const code = await b.runHeavy({ agent_id: need('agent'), reservation_id: need('reservation-id'), fencing_token: intArg(need('fencing-token'), 'fencing-token'), job_id: need('job') }, ({ signal }) => new Promise((res) => { const c = spawn(a.rest[0], a.rest.slice(1), { stdio: 'inherit' }); const stop = () => { try { c.kill('SIGKILL'); } catch (e) { /* gone */ } }; signal.addEventListener('abort', stop); c.on('close', (code) => res(code === null ? 1 : code)); c.on('error', () => res(127)); }));
      return { out: { heavy_exit: code }, exit: code === 0 ? 0 : 1 };
    }
    case 'reserve': return verdict(await b.reserve({ text: readText(need('reservation')), facts: a.facts ? readJson(a.facts) : {}, authoring: a.authoring === true }));
    case 'claim': return verdict(await b.claim({ reservation_id: need('reservation-id'), claim: readJson(need('claim')), facts: a.facts ? readJson(a.facts) : {} }));
    case 'checkpoint': return verdict(await b.checkpoint({ reservation_id: need('reservation-id'), checkpoint: readJson(need('checkpoint')), remote_head: need('remote-head'), facts: a.facts ? readJson(a.facts) : {} }));
    case 'pause-reservation': return verdict(await b.pause({ reservation_id: need('reservation-id') }));
    case 'reclaim': return verdict(await b.reclaim({ reservation_id: need('reservation-id'), reclaim: readJson(need('reclaim-facts')), lock: readJson(need('lock-json')) }));
    case 'complete': return verdict(await b.complete({ reservation_id: need('reservation-id'), head: need('head'), fencing_token: intArg(need('fencing-token'), 'fencing-token') }));
    case 'sweep': return { out: await b.sweep(), exit: 0 };
    default: throw new BrokerError(2, `unknown command ${cmd}`);
  }
}
async function main(argv) {
  let res;
  try { res = await run(argv, require('./util').effectiveEnv(process.env, __dirname)); } catch (e) {
    const code = e instanceof BrokerError ? e.code : 3;
    res = { out: { schema: 'hasm-local-sdk-broker-result/1', error: e.message, code }, exit: [2, 3, 14, 17, 18, 19].includes(code) ? code : 3 };
  }
  process.stdout.write(JSON.stringify(res.out) + '\n');
  return res.exit;
}
module.exports = { run, main, parseArgs, buildBroker };
if (require.main === module) main(process.argv.slice(2)).then((c) => { process.exitCode = c; });
