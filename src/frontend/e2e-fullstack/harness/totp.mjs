// RFC 6238 TOTP (HMAC-SHA-1, 30 s step, 6 digits) and RFC 4648 Base32, the parameters of Hasm.Infrastructure.Identity.Totp.
// The server refuses a code whose step is not newer than the last accepted one (replay protection), so every code a test presents must come from a NEW step:
// nextCode() waits for the next step when the previous one was already used. The last used step is persisted in a file because the orchestrator and every
// Playwright worker are separate processes that share one authenticator secret.
import { createHmac } from "node:crypto";
import { existsSync, readFileSync, writeFileSync } from "node:fs";

const STEP = 30;
const ALPHABET = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

export function base32Decode(text) {
  const clean = text.replace(/[\s=-]/g, "").toUpperCase();
  let bits = 0, value = 0;
  const out = [];
  for (const ch of clean) {
    const idx = ALPHABET.indexOf(ch);
    if (idx < 0) throw new Error("invalid base32 character");
    value = (value << 5) | idx;
    bits += 5;
    if (bits >= 8) { out.push((value >>> (bits - 8)) & 0xff); bits -= 8; }
  }
  return Buffer.from(out);
}

export function codeFor(secretBase32, step) {
  const counter = Buffer.alloc(8);
  counter.writeBigUInt64BE(BigInt(step));
  const mac = createHmac("sha1", base32Decode(secretBase32)).update(counter).digest();
  const offset = mac[mac.length - 1] & 0x0f;
  const binary = ((mac[offset] & 0x7f) << 24) | (mac[offset + 1] << 16) | (mac[offset + 2] << 8) | mac[offset + 3];
  return String(binary % 1_000_000).padStart(6, "0");
}

const currentStep = () => Math.floor(Date.now() / 1000 / STEP);

/** A code for a step strictly newer than every step this file has recorded; waits (at most one step) when the current step was already used. */
export async function nextCode(secretBase32, stateFile) {
  const last = existsSync(stateFile) ? Number(readFileSync(stateFile, "utf8")) || 0 : 0;
  let step = currentStep();
  while (step <= last) {
    await new Promise((r) => setTimeout(r, 500));
    step = currentStep();
  }
  writeFileSync(stateFile, String(step), { mode: 0o600 });
  return codeFor(secretBase32, step);
}
