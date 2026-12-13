'use strict';
// Adapter execution (review H3). The lock and sampler helpers are PowerShell scripts shipped in the root-owned, hash-pinned release. They are NEVER executed from a
// user-writable folder: before EVERY spawn the broker reads the script bytes from the release copy (root-owned path, no symlink, not group/other writable), compares
// their sha256 with the value pinned in the root-owned config (which the installer took from the release manifest) and hands exactly those bytes to PowerShell with
// -EncodedCommand, so no file on the Windows side (/mnt/c is untrusted input) is ever interpreted. A mismatch refuses the use (exit 17).
const fs = require('fs');
const { BrokerError, sha256, assertRootOwnedPath } = require('./util');

const POWERSHELL = '/mnt/c/Windows/System32/WindowsPowerShell/v1.0/powershell.exe';
const MAX = 64 * 1024;
function readVerified(adapter, env = process.env) {
  if (env.HASM_SDK_ENV !== 'test') assertRootOwnedPath(adapter.file);
  let fd;
  try { fd = fs.openSync(adapter.file, fs.constants.O_RDONLY | fs.constants.O_NOFOLLOW); } catch (e) { throw new BrokerError(17, `ADAPTER_UNREADABLE: ${adapter.file} (${e.code})`); }
  try {
    const st = fs.fstatSync(fd);
    if (!st.isFile() || st.size > MAX) throw new BrokerError(17, 'ADAPTER_REFUSED: not a regular file of at most 64 KiB');
    if (env.HASM_SDK_ENV !== 'test' && (st.uid !== 0 || (st.mode & 0o022))) throw new BrokerError(17, 'ADAPTER_REFUSED: not root-owned or group/other writable');
    const buf = fs.readFileSync(fd);
    if (sha256(buf) !== adapter.sha256) throw new BrokerError(17, `ADAPTER_HASH_MISMATCH: ${adapter.file} does not match the pinned sha256 (refused, nothing executed)`);
    return buf.toString('utf8');
  } finally { fs.closeSync(fd); }
}
// Returns the argv to spawn. `interpreter` (tests only, needs HASM_SDK_ENV=test) replaces PowerShell: argv = [...interpreter, <script text>].
function adapterCommand(adapter, env = process.env) {
  const text = readVerified(adapter, env);
  if (adapter.interpreter) {
    if (env.HASM_SDK_ENV !== 'test') throw new BrokerError(17, 'adapter.interpreter is refused outside HASM_SDK_ENV=test');
    return [...adapter.interpreter, text];
  }
  // AllSigned (not Bypass): the script text itself is passed as -EncodedCommand (not subject to the policy) and is hash-pinned; every module it loads (the signed Microsoft.PowerShell.*
  // ones, from the system module path set by the script itself) must be signed, so an unsigned user module is refused by the policy as well as not being on the path (review NEW-M3).
  return [POWERSHELL, '-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'AllSigned', '-EncodedCommand', Buffer.from(text, 'utf16le').toString('base64')];
}
module.exports = { adapterCommand, readVerified, POWERSHELL };
