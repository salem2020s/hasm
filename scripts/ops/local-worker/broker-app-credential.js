#!/usr/bin/env node
'use strict';
// git credential helper of the Windows-side broker ONLY (never installed in the worker distro): mints a short-lived GitHub App installation token
// (1 hour, repository salem2020s/hasm, permission contents:write only) from the App private key and hands it to git over the credential protocol.
// Nothing is stored: no token file, no cache, nothing printed except the protocol answer on stdout (read by git); errors go to stderr without secrets.
//   git config credential.helper '!node "C:\HASM\repo\scripts\ops\local-worker\broker-app-credential.js" --config C:\HASM\broker\app.json'
//   app.json: {"appId": 123456, "installationId": 7890123, "privateKeyPath": "C:\\HASM\\broker\\secrets\\app.pem", "repository": "hasm"}
// NOT VERIFIED against the real GitHub API (no credential exists on the authoring machine); unit-tested with a fake transport.
const fs = require('fs'), crypto = require('crypto'), https = require('https');
const b64u = b => Buffer.from(b).toString('base64').replace(/=/g, '').replace(/\+/g, '-').replace(/\//g, '_');

function makeJwt(appId, pem, now) {
  const iat = Math.floor((now === undefined ? Date.now() : now) / 1000) - 60;     // clock skew allowance (GitHub recommendation)
  const head = b64u(JSON.stringify({ alg: 'RS256', typ: 'JWT' })), body = b64u(JSON.stringify({ iat, exp: iat + 9 * 60, iss: String(appId) }));
  const sig = crypto.createSign('RSA-SHA256').update(head + '.' + body).sign(pem);
  return head + '.' + body + '.' + b64u(sig);
}
function post(url, headers, bodyObj) {
  return new Promise((resolve, reject) => {
    const u = new URL(url); const data = JSON.stringify(bodyObj);
    const rq = https.request({ method: 'POST', hostname: u.hostname, path: u.pathname, headers: Object.assign({ 'content-type': 'application/json', 'content-length': Buffer.byteLength(data), 'user-agent': 'hasm-broker' }, headers), timeout: 20000 }, res => {
      let t = ''; res.on('data', d => { t += d; if (t.length > 65536) rq.destroy(new Error('response too large')); }); res.on('end', () => resolve({ status: res.statusCode, text: t }));
    });
    rq.on('error', reject); rq.on('timeout', () => rq.destroy(new Error('timeout'))); rq.end(data);
  });
}
async function mintToken(cfg, transport, now) {
  for (const k of ['appId', 'installationId', 'privateKeyPath']) if (!cfg[k]) throw new Error('config.' + k + ' missing');
  if (!/^\d+$/.test(String(cfg.installationId)) || !/^\d+$/.test(String(cfg.appId))) throw new Error('appId/installationId must be numeric');
  const pem = fs.readFileSync(cfg.privateKeyPath, 'utf8');
  const jwt = makeJwt(cfg.appId, pem, now);
  const r = await (transport || post)('https://api.github.com/app/installations/' + cfg.installationId + '/access_tokens',
    { authorization: 'Bearer ' + jwt, accept: 'application/vnd.github+json', 'x-github-api-version': '2022-11-28' },
    { repositories: [cfg.repository || 'hasm'], permissions: { contents: 'write' } });
  if (r.status !== 201) throw new Error('token request failed: HTTP ' + r.status);
  const t = JSON.parse(r.text).token;
  if (typeof t !== 'string' || t.length < 20) throw new Error('token missing in the response');
  return t;
}
// git credential protocol: only action `get`, only https://github.com; any other request gets no answer (git falls through to nothing and fails closed)
async function helper(action, input, cfg, transport, now) {
  if (action !== 'get') return '';
  const kv = {}; for (const l of input.split(/\r?\n/)) { const i = l.indexOf('='); if (i > 0) kv[l.slice(0, i)] = l.slice(i + 1); }
  if (kv.protocol !== 'https' || kv.host !== 'github.com') return '';
  return 'username=x-access-token\npassword=' + await mintToken(cfg, transport, now) + '\n';
}
module.exports = { makeJwt, mintToken, helper };
if (require.main === module) {
  const a = process.argv.slice(2), ci = a.indexOf('--config'); const action = a.find(x => !x.startsWith('--') && x !== a[ci + 1]);
  let input = ''; process.stdin.setEncoding('utf8'); process.stdin.on('data', d => input += d);
  process.stdin.on('end', async () => {
    try { process.stdout.write(await helper(action, input, JSON.parse(fs.readFileSync(a[ci + 1], 'utf8').replace(/^\uFEFF/, '')))); }
    catch (e) { process.stderr.write('broker-app-credential: ' + String(e.message).replace(/(gh[pousr]_|ghs_)[A-Za-z0-9]+/g, '[REDACTED]') + '\n'); process.exit(1); }
  });
}
