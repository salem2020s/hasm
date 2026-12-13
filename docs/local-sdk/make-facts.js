#!/usr/bin/env node
'use strict';
// Cloud-lead helper: writes the COORDINATION FACTS file the verifier and the broker read (`--facts`) for ONE reservation. It only reads the reservation file you give it and writes (or prints)
// a LOCAL file: no network, no git, no push, nothing is attested by this tool itself. The values that only the real world can supply (the commit sha of the coordination commit, the lock owner and
// lock_seq, whether a server-side ruleset really exists) are REQUIRED arguments; nothing is guessed or defaulted to a passing value.
//   node docs/local-sdk/make-facts.js --reservation <file> --cloud-login <login> --commit-sha <40 hex> --lock-owner <session id> --lock-seq <n> [--lock-state ACTIVE]
//        [--signature-verified true|false] [--enforcement detection_only|server_enforced --worker-login <login> --ruleset-verified] [--live-status IN_PROGRESS] [--out <file>]
// `--out` refuses to overwrite an existing file. Schema: docs/local-sdk/facts.schema.json. Example: docs/local-sdk/examples/LS-001.facts.example.json.
const fs = require('fs');
const crypto = require('crypto');
const path = require('path');
const VALUE = ['reservation', 'cloud-login', 'commit-sha', 'lock-owner', 'lock-seq', 'lock-state', 'signature-verified', 'enforcement', 'worker-login', 'live-status', 'out'];
const BOOL = ['ruleset-verified', 'help'];
function parse(argv) {
  const a = {};
  for (let i = 0; i < argv.length; i++) {
    const k = argv[i].replace(/^--/, '');
    if (!argv[i].startsWith('--') || (!VALUE.includes(k) && !BOOL.includes(k))) throw new Error(`unknown argument ${JSON.stringify(argv[i].slice(0, 40))}`);
    if (BOOL.includes(k)) a[k] = true; else { if (i + 1 >= argv.length) throw new Error(`--${k} needs a value`); a[k] = argv[++i]; }
  }
  return a;
}
function build(a) {
  for (const k of ['reservation', 'cloud-login', 'commit-sha', 'lock-owner', 'lock-seq']) if (a[k] === undefined) throw new Error(`--${k} is required`);
  if (!/^[0-9a-f]{40}$/.test(a['commit-sha'])) throw new Error('--commit-sha must be the 40 hex sha of the coordination-branch commit that contains the reservation file');
  if (!/^[0-9]{1,9}$/.test(a['lock-seq'])) throw new Error('--lock-seq must be a non-negative integer (the "seq" of LOCK.json, see docs/LOCAL-SDK-INSTALL.md)');
  const bytes = fs.readFileSync(a.reservation); const rsv = JSON.parse(bytes.toString('utf8'));
  if (!rsv || typeof rsv.reservation_id !== 'string') throw new Error('the reservation file has no reservation_id');
  const mode = a.enforcement || 'detection_only';
  let enforcement;
  if (mode === 'detection_only') enforcement = { mode: 'detection_only' };
  else if (mode === 'server_enforced') {
    if (!a['ruleset-verified'] || !a['worker-login']) throw new Error('server_enforced needs --worker-login <separate identity> and --ruleset-verified (you confirm that the ruleset on local/* and the separate identity really exist: this tool cannot check GitHub)');
    enforcement = { mode: 'server_enforced', worker_login: a['worker-login'], ruleset_branch_prefix: 'local/', worker_can_push_protected: false, workflow_scope: false, required_status: true };
  } else throw new Error('--enforcement must be detection_only or server_enforced');
  const facts = {
    expected_cloud_login: a['cloud-login'],
    issuer_attestation: { reservation_id: rsv.reservation_id, author_login: a['cloud-login'], commit_sha: a['commit-sha'], branch: 'local-sdk-coordination', file_sha256: crypto.createHash('sha256').update(bytes).digest('hex'), signature_verified: a['signature-verified'] === 'true' },
    enforcement,
    lock: { state: a['lock-state'] || 'ACTIVE', owner: a['lock-owner'], lock_seq: Number(a['lock-seq']) },
  };
  if (a['live-status'] !== undefined) facts.live_status = a['live-status'];
  return facts;
}
function main(argv) {
  let a; try { a = parse(argv); } catch (e) { process.stderr.write(`ERROR: ${e.message}\n`); return 2; }
  if (a.help) { process.stderr.write(fs.readFileSync(__filename, 'utf8').split('\n').slice(2, 9).join('\n').replace(/^\/\/ ?/gm, '') + '\n'); return 2; }
  let facts; try { facts = build(a); } catch (e) { process.stderr.write(`ERROR: ${e.message}\n`); return 2; }
  const text = JSON.stringify(facts, null, 2) + '\n';
  if (a.out) { try { fs.writeFileSync(a.out, text, { flag: 'wx', mode: 0o600 }); } catch (e) { process.stderr.write(`ERROR: cannot create ${path.basename(a.out)} (it must not exist): ${e.code || e.message}\n`); return 2; } process.stderr.write(`wrote ${a.out}\n`); }
  else process.stdout.write(text);
  return 0;
}
if (require.main === module) process.exitCode = main(process.argv.slice(2));
module.exports = { build, parse, main };
