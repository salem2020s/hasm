#!/usr/bin/env node
// Binary-file policy of the supervised Local worker delivery (owner decision OWNER-2026-12-14-BINARY-POLICY): ONE dependency-free source of truth.
// Library:  classify(relPath, bytes, { allowed, protectedRe }) -> { ok, type?, reason? }   (pure; path + actual FORMAT, never the extension alone)
//           checkRange({ repo, base, head, allowed, protectedRe }) -> { ok, reason?, files, bytes }
// CLI (used by finish.sh):  node binary-policy.js check --repo <dir> --base <sha> --head <sha> --allowed <file> --protected <ERE>
//   exit 0 = every binary/asset file of the change is allowed; exit 1 = REFUSED (reason on stderr); exit 2 = usage error. Never writes, never uses the network.
// Allowed (each is parsed structurally, trailing data refused): png jpg jpeg gif(1 frame, or <=30 frames and <=256 KiB) webp ico cur woff woff2 ttf otf pdf svg(sanitised)
//   docx xlsx pptx dotx xltx potx (OOXML containers). Everything else that is binary, or an executable/archive/database/key type, or an unknown format, is REFUSED.
// Limits (PROPOSAL of the implementer, owner may change): images 5 MiB, svg 1 MiB, fonts 5 MiB, pdf 10 MiB, OOXML 10 MiB; per delivery <=200 binary files and <=64 MiB.
"use strict";
const zlib = require("node:zlib");
const { execFileSync } = require("node:child_process");
const fs = require("node:fs");

const MiB = 1048576;
const LIMITS = { image: 5 * MiB, svg: MiB, font: 5 * MiB, pdf: 10 * MiB, ooxml: 10 * MiB, maxFiles: 200, maxTotal: 64 * MiB };
const EXT = { png: "png", jpg: "jpeg", jpeg: "jpeg", gif: "gif", webp: "webp", ico: "ico", cur: "ico", woff: "woff", woff2: "woff2", ttf: "sfnt", otf: "sfnt", pdf: "pdf", svg: "svg",
  docx: "ooxml", xlsx: "ooxml", pptx: "ooxml", dotx: "ooxml", xltx: "ooxml", potx: "ooxml" };
// STAGED, FAIL-CLOSED ROLLOUT (owner decision 2026-12-14 allows these asset types in principle). Only types with a simple, strong structural validator and no active
// content are ENABLED; pdf, ooxml (docx/xlsx/pptx and templates) and svg are refused with STAGED_REASON until their validators are hardened (fuzzed, or replaced by a vetted parser or
// sandbox: docs/VERIFICATION-BACKLOG.md V-61). Switching a type on is an explicit, reviewed edit of this constant (a test pins it).
const ENABLED_TYPES = Object.freeze(["png", "jpeg", "gif", "webp", "ico", "woff", "woff2", "sfnt"]);
const STAGED_REASON = "type allowed in principle by owner decision 2026-12-14 but its validator is not yet hardened: refused (fail closed)";
const KIND_LIMIT = { png: "image", jpeg: "image", gif: "image", webp: "image", ico: "image", woff: "font", woff2: "font", sfnt: "font", pdf: "pdf", svg: "svg", ooxml: "ooxml" };
const MAIN_PART = { docx: "word/document.xml", dotx: "word/document.xml", xlsx: "xl/workbook.xml", xltx: "xl/workbook.xml", pptx: "ppt/presentation.xml", potx: "ppt/presentation.xml" };
const REFUSED_EXT = /\.(exe|dll|so|dylib|sys|msi|jar|class|wasm|node|o|obj|a|lib|com|scr|bat|cmd|ps1|sh|vbs|js|zip|7z|tar|tgz|gz|rar|bz2|xz|cab|iso|dmg|img|vhd|vhdx|vmdk|db|sqlite|sqlite3|mdb|accdb|pgdump|dump|bak|pfx|p12|pem|key|kdbx|jks|keystore|docm|xlsm|pptm|dotm|xltm|potm|xlam|ppam|ppsm|sldm|svgz)$/i;
// credential patterns: the first nine rules of tools/verify/scan-secrets.js (a test compares the sources); applied to raw bytes (latin1) and to decompressed text parts
const ALWAYS_CHECKED = /\.(exe|dll|so|dylib|sys|msi|jar|class|wasm|node|zip|7z|tar|tgz|gz|rar|bz2|xz|cab|iso|dmg|vhd|vhdx|vmdk|db|sqlite|sqlite3|mdb|accdb|pgdump|pfx|p12|pem|key|kdbx|jks|keystore|docm|xlsm|pptm|dotm|xltm|potm|xlam|ppam|ppsm|sldm|svgz)$/i;   // checked even when git calls the file text (script types such as .js/.sh stay ordinary text files)
const SECRET_RULES = [
  ["private-key", /-----BEGIN (?:RSA |EC |DSA |OPENSSH |PGP |ENCRYPTED )?PRIVATE KEY-----/],
  ["github-token", /\b(?:ghp|gho|ghu|ghs|ghr)_[A-Za-z0-9]{30,}\b|\bgithub_pat_[A-Za-z0-9_]{40,}\b/],
  ["aws-access-key", /\bAKIA[0-9A-Z]{16}\b/],
  ["slack-token", /\bxox[abprs]-[A-Za-z0-9-]{10,}\b/],
  ["jwt", /\beyJ[A-Za-z0-9_-]{10,}\.eyJ[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,}\b/],
  ["stripe-key", /\bsk_live_[0-9a-zA-Z]{20,}\b/],
  ["google-api-key", /\bAIza[0-9A-Za-z_-]{35}\b/],
  ["azure-storage-key", /AccountKey\s*=\s*[A-Za-z0-9+/=]{40,}/],
  ["bearer-literal", /Authorization\s*[:=]\s*["']?Bearer\s+[A-Za-z0-9._-]{20,}/i],
];
const SENSITIVE = /^(\.github|tools\/verify|tools\/schema|scripts|docs\/review-records|docs\/owner-requests|\.claude)(\/|$)|^src\/backend\/.*(migrations|schema)|(^|\/)(migrations|\.local-worker|\.git)(\/|$)/i;

class Refuse extends Error {}
const no = (m) => { throw new Refuse(m); };
const crcT = (() => { const t = new Uint32Array(256); for (let n = 0; n < 256; n++) { let c = n; for (let k = 0; k < 8; k++) c = c & 1 ? 0xEDB88320 ^ (c >>> 1) : c >>> 1; t[n] = c >>> 0; } return t; })();
const crc32 = (b, c = 0xFFFFFFFF) => { for (let i = 0; i < b.length; i++) c = crcT[(c ^ b[i]) & 0xFF] ^ (c >>> 8); return c >>> 0; };
const crc = (b) => (crc32(b) ^ 0xFFFFFFFF) >>> 0;
const starts = (b, a, o = 0) => b.length >= o + a.length && a.every((x, i) => b[o + i] === x);
const ascii = (s) => [...s].map((c) => c.charCodeAt(0));

function scanSecrets(buf, label) { const t = buf.toString("latin1"); for (const [id, re] of SECRET_RULES) if (re.test(t)) no(`credential pattern (${id}) in ${label}`); }
function execMagic(b) {
  const m = [[[0x4d, 0x5a], "PE/DOS executable"], [[0x7f, 0x45, 0x4c, 0x46], "ELF executable"], [[0xfe, 0xed, 0xfa, 0xce], "Mach-O"], [[0xfe, 0xed, 0xfa, 0xcf], "Mach-O"], [[0xce, 0xfa, 0xed, 0xfe], "Mach-O"],
    [[0xcf, 0xfa, 0xed, 0xfe], "Mach-O"], [[0xca, 0xfe, 0xba, 0xbe], "Mach-O fat or Java class"], [[0x00, 0x61, 0x73, 0x6d], "WebAssembly"], [[0x23, 0x21], "script with shebang"],
    [[0x1f, 0x8b], "gzip archive"], [[0x42, 0x5a, 0x68], "bzip2 archive"], [[0xfd, 0x37, 0x7a, 0x58, 0x5a, 0x00], "xz archive"], [[0x37, 0x7a, 0xbc, 0xaf, 0x27, 0x1c], "7z archive"],
    [ascii("Rar!"), "rar archive"], [ascii("MSCF"), "cab archive"], [ascii("SQLite format 3"), "SQLite database"], [ascii("-----BEGIN"), "PEM key or certificate"], [[0x03, 0xd9, 0xa2, 0x9a], "KeePass database"],
    [[0xfe, 0xed, 0xfe, 0xed], "Java keystore"], [[0xd0, 0xcf, 0x11, 0xe0], "OLE compound document (macro-capable)"]];
  for (const [sig, name] of m) if (starts(b, sig)) return name;
  if (b.length > 262 && b.toString("latin1", 257, 262) === "ustar") return "tar archive";
  return null;
}
function zipEocdAtEnd(b) {   // a ZIP end-of-central-directory record that reaches the end of the file: polyglot signal for non-ZIP formats
  const lo = Math.max(0, b.length - 65557);
  for (let i = b.length - 22; i >= lo; i--) if (b.readUInt32LE(i) === 0x06054b50 && i + 22 + b.readUInt16LE(i + 20) === b.length) return true;
  return false;
}

// ---- PNG
const PNG_PLAIN = new Set(["IHDR", "PLTE", "IDAT", "IEND", "pHYs", "sRGB", "gAMA", "cHRM", "tRNS", "bKGD", "tIME", "sBIT", "cICP", "mDCV", "cLLI"]);
const PNG_TEXT = new Set(["tEXt", "zTXt", "iTXt"]);
function inflateExact(buf, cap, what) {   // the zlib stream must consume exactly the given bytes (no data hidden after its end) and stay under the cap
  let r; try { r = zlib.inflateSync(buf, { maxOutputLength: cap, info: true }); } catch { no(`${what}: not valid zlib data or larger than ${cap} bytes`); }
  if (r.engine.bytesWritten !== buf.length) no(`${what}: data after the end of the zlib stream`); return r.buffer;
}
function pngAncillary(t, body, st) {
  if (PNG_TEXT.has(t)) {
    if (body.length > 4096 || ++st.text > 16) no(`PNG: ${t} chunk over the cap (4 KiB each, 16 in total)`);
    let text;
    if (t === "tEXt") { const z = body.indexOf(0); if (z < 1 || z > 79) no("PNG: tEXt keyword invalid"); text = body.subarray(z + 1); } else if (t === "zTXt") {
      const z = body.indexOf(0); if (z < 1 || z > 79 || body[z + 1] !== 0) no("PNG: zTXt keyword or method invalid"); text = inflateExact(body.subarray(z + 2), 65536, "PNG zTXt");
    } else {
      const z = body.indexOf(0); if (z < 1 || z > 79 || z + 3 > body.length) no("PNG: iTXt keyword invalid"); const cf = body[z + 1]; if (cf > 1 || body[z + 2] !== 0) no("PNG: iTXt flags invalid");
      const l = body.indexOf(0, z + 3); const tr = l < 0 ? -1 : body.indexOf(0, l + 1); if (l < 0 || tr < 0) no("PNG: iTXt structure invalid"); text = body.subarray(tr + 1); if (cf === 1) text = inflateExact(text, 65536, "PNG iTXt");
    }
    scanSecrets(text, `PNG ${t} chunk`); scanSecrets(body, `PNG ${t} chunk`); return;
  }
  if (t === "eXIf") { if (body.length > 65536 || !(starts(body, [0x49, 0x49, 0x2a, 0]) || starts(body, [0x4d, 0x4d, 0, 0x2a]))) no("PNG: eXIf chunk over 64 KiB or not an EXIF header"); scanSecrets(body, "PNG eXIf chunk"); return; }
  if (t === "iCCP") {
    if (body.length > 65536) no("PNG: iCCP profile over 64 KiB"); const z = body.indexOf(0); if (z < 1 || z > 79 || !/^[\x20-\x7e\xa1-\xff]+$/.test(body.toString("latin1", 0, z)) || body[z + 1] !== 0) no("PNG: iCCP name or method invalid");
    const prof = inflateExact(body.subarray(z + 2), 1048576, "PNG iCCP profile"); if (prof.length < 128 || prof.toString("latin1", 36, 40) !== "acsp" || execMagic(prof)) no("PNG: iCCP profile invalid (no acsp signature)"); scanSecrets(prof, "PNG iCCP profile"); return;
  }
  no(`PNG: chunk type not allowed: ${t}`);
}
function pngParse(d) {
  if (!starts(d, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])) no("not a PNG (magic)");
  let i = 8, k = 0, ihdr = null, end = false; const idat = []; let lastIdat = -2; const st = { text: 0 };
  while (i < d.length) {
    if (end) no("PNG: data after IEND");
    if (i + 12 > d.length) no("PNG: truncated chunk");
    const ln = d.readUInt32BE(i), t = d.toString("latin1", i + 4, i + 8);
    if (ln > 0x7fffffff || i + 12 + ln > d.length) no(`PNG: truncated chunk ${t}`);
    const body = d.subarray(i + 8, i + 8 + ln);
    if (crc(d.subarray(i + 4, i + 8 + ln)) !== d.readUInt32BE(i + 8 + ln)) no(`PNG: bad chunk CRC (chunk ${t} #${k})`);
    if (k === 0 && t !== "IHDR") no("PNG: IHDR is not first");
    if (t === "IHDR") { if (k !== 0 || ln !== 13) no("PNG: bad IHDR"); ihdr = { w: body.readUInt32BE(0), h: body.readUInt32BE(4), bd: body[8], ct: body[9], cm: body[10], fm: body[11], il: body[12] }; }
    else if (t === "IDAT") { if (lastIdat !== -2 && lastIdat !== k - 1) no("PNG: IDAT chunks not contiguous"); lastIdat = k; idat.push(body); }
    else if (t === "IEND") { if (ln !== 0) no("PNG: IEND not empty"); end = true; }
    else if (PNG_PLAIN.has(t)) { if (ln > 4096 && t !== "PLTE" && t !== "tRNS") no(`PNG: chunk ${t} too large`); } else pngAncillary(t, body, st);
    i += 12 + ln; k++;
  }
  if (!end || !ihdr || !idat.length) no("PNG: missing IHDR, IDAT or IEND");
  const { w, h, bd, ct, cm, fm, il } = ihdr;
  if (!(w >= 1 && h >= 1 && w <= 16384 && h <= 16384 && w * h <= 25e6)) no("PNG: dimensions out of range");
  if (cm !== 0 || fm !== 0 || il > 1) no("PNG: unsupported compression, filter or interlace method");
  const ch = { 0: 1, 2: 3, 3: 1, 4: 2, 6: 4 }[ct]; const okBd = { 0: [1, 2, 4, 8, 16], 2: [8, 16], 3: [1, 2, 4, 8], 4: [8, 16], 6: [8, 16] }[ct];
  if (!ch || !okBd.includes(bd)) no("PNG: bad colour type or bit depth");
  const row = (pw) => 1 + Math.ceil((pw * ch * bd) / 8);
  let exp = 0;
  if (il === 0) exp = h * row(w);
  else for (const [xs, ys, dx, dy] of [[0, 0, 8, 8], [4, 0, 8, 8], [0, 4, 4, 8], [2, 0, 4, 4], [0, 2, 2, 4], [1, 0, 2, 2], [0, 1, 1, 2]]) { const pw = Math.ceil((w - xs) / dx), ph = Math.ceil((h - ys) / dy); if (pw > 0 && ph > 0) exp += ph * row(pw); }
  const out = inflateExact(Buffer.concat(idat), exp + 1, "PNG IDAT");
  if (out.length !== exp) no("PNG: IDAT size does not match the header");
}
// ---- JPEG
function jpegParse(d) {
  if (!starts(d, [0xff, 0xd8, 0xff])) no("not a JPEG (magic)");
  let i = 2, sof = false, sos = false, meta = 0;
  while (true) {
    if (i + 2 > d.length) no("JPEG: truncated");
    if (d[i] !== 0xff) no("JPEG: bad marker");
    const m = d[i + 1];
    if (m === 0xff) { i++; continue; }
    if (m === 0xd9) { if (!sos || !sof) no("JPEG: EOI before image data"); if (i + 2 !== d.length) no("JPEG: data after EOI"); return; }
    if (m === 0xd8 || m === 0x01 || (m >= 0xd0 && m <= 0xd7)) { i += 2; continue; }
    if (i + 4 > d.length) no("JPEG: truncated");
    const ln = d.readUInt16BE(i + 2); if (ln < 2 || i + 2 + ln > d.length) no("JPEG: bad segment length");
    if (m === 0xfe && ln > 1024) no("JPEG: COM segment over 1 KiB");
    if ((m >= 0xe0 && m <= 0xef) || m === 0xfe) { meta += ln; if (ln > 65535 || meta > 262144) no("JPEG: APP/COM segments over the cap"); }
    if ((m >= 0xc0 && m <= 0xcf) && m !== 0xc4 && m !== 0xc8 && m !== 0xcc) sof = true;
    i += 2 + ln;
    if (m === 0xda) {   // entropy-coded data up to the next real marker
      sos = true;
      while (i < d.length - 1 && !(d[i] === 0xff && d[i + 1] !== 0x00 && !(d[i + 1] >= 0xd0 && d[i + 1] <= 0xd7))) i++;
    }
  }
}
// ---- GIF
function gifParse(d) {
  const sig = d.toString("latin1", 0, 6); if (sig !== "GIF87a" && sig !== "GIF89a") no("not a GIF (magic)");
  if (d.length < 14) no("GIF: truncated");
  const f = d[10]; let i = 13 + (f & 0x80 ? 3 * (1 << ((f & 7) + 1)) : 0), frames = 0;
  const skip = () => { while (true) { if (i >= d.length) no("GIF: truncated"); const n = d[i++]; if (n === 0) return; i += n; } };
  while (true) {
    if (i >= d.length) no("GIF: truncated");
    const b = d[i++];
    if (b === 0x3b) break;
    if (b === 0x21) { const lab = d[i++], st = i; if (lab === 0x01) no("GIF: plain-text extension"); skip(); if (lab !== 0xf9 && i - st > 1024) no("GIF: comment/application extension over 1 KiB"); } else if (b === 0x2c) {
      if (i + 9 > d.length) no("GIF: truncated"); const lf = d[i + 8]; i += 9 + (lf & 0x80 ? 3 * (1 << ((lf & 7) + 1)) : 0); i++; skip(); frames++;
    } else no("GIF: bad block");
  }
  if (i !== d.length) no("GIF: data after trailer");
  if (frames < 1) no("GIF: no image");
  if (frames > 1 && (frames > 30 || d.length > 262144)) no("GIF: animation not small");
}
// ---- WebP
function webpParse(d) {
  if (d.length < 20 || d.toString("latin1", 0, 4) !== "RIFF" || d.toString("latin1", 8, 12) !== "WEBP") no("not a WebP (magic)");
  if (d.readUInt32LE(4) + 8 !== d.length) no("WebP: RIFF size does not match the file (trailing data)");
  let i = 12, image = false;
  while (i < d.length) {
    if (i + 8 > d.length) no("WebP: truncated chunk"); const t = d.toString("latin1", i, i + 4), ln = d.readUInt32LE(i + 4);
    if (!["VP8 ", "VP8L", "VP8X", "ALPH", "ANIM", "ANMF"].includes(t)) no(`WebP: chunk type not allowed: ${t}`);
    if (t === "VP8 " || t === "VP8L" || t === "ANMF") image = true;
    i += 8 + ln + (ln & 1); if (i > d.length) no("WebP: chunk exceeds the file");
  }
  if (!image) no("WebP: no image data");
}
// ---- ICO / CUR
function icoParse(d) {
  if (d.length < 6 || d.readUInt16LE(0) !== 0 || ![1, 2].includes(d.readUInt16LE(2))) no("not an ICO/CUR (header)");
  const n = d.readUInt16LE(4); if (n < 1 || n > 64 || 6 + 16 * n > d.length) no("ICO: bad image count"); let maxEnd = 6 + 16 * n;
  for (let k = 0; k < n; k++) {
    const sz = d.readUInt32LE(6 + 16 * k + 8), off = d.readUInt32LE(6 + 16 * k + 12);
    if (off < 6 + 16 * n || sz < 8 || off + sz > d.length) no("ICO: image outside the file");
    const img = d.subarray(off, off + sz);
    if (starts(img, [0x89, 0x50, 0x4E, 0x47])) pngParse(img); else if (img.readUInt32LE(0) !== 40) no("ICO: image is neither PNG nor a BMP header");
    maxEnd = Math.max(maxEnd, off + sz);
  }
  if (maxEnd !== d.length) no("ICO: data after the last image");
}
// ---- fonts
function fontParse(d, kind) {
  if (kind === "woff" || kind === "woff2") {
    const m = kind === "woff" ? "wOFF" : "wOF2"; if (d.length < 44 || d.toString("latin1", 0, 4) !== m) no(`not a ${m} font (magic)`);
    if (d.readUInt32BE(8) !== d.length) no("WOFF: length field does not match the file (trailing data)");
    const nt = d.readUInt16BE(12); if (nt < 1 || nt > 64) no("WOFF: bad table count");
    if (kind === "woff") { if (44 + 20 * nt > d.length) no("WOFF: truncated"); for (let k = 0; k < nt; k++) { const o = 44 + 20 * k; if (d.readUInt32BE(o + 4) + d.readUInt32BE(o + 8) > d.length) no("WOFF: table outside the file"); } }
    return;
  }
  const ok = starts(d, [0, 1, 0, 0]) || d.toString("latin1", 0, 4) === "true" || d.toString("latin1", 0, 4) === "OTTO"; if (!ok || d.length < 12) no("not a TTF/OTF font (sfnt header)");
  const nt = d.readUInt16BE(4); if (nt < 1 || nt > 64 || 12 + 16 * nt > d.length) no("sfnt: bad table count"); let maxEnd = 12 + 16 * nt;
  for (let k = 0; k < nt; k++) {
    const o = 12 + 16 * k, tag = d.toString("latin1", o, o + 4), off = d.readUInt32BE(o + 8), ln = d.readUInt32BE(o + 12);
    if (!/^[\x20-\x7e]{4}$/.test(tag) || off + ln > d.length || off < 12 + 16 * nt) no("sfnt: bad table directory");
    if (execMagic(d.subarray(off, off + Math.min(ln, 16)))) no("sfnt: table holds an executable or archive");
    maxEnd = Math.max(maxEnd, off + ln);
  }
  if (d.length - maxEnd > 4) no("sfnt: data after the last table");
}
// ---- PDF
const PDF_BAD = /\/(JavaScript|JS|Launch|OpenAction|AA|EmbeddedFile|EmbeddedFiles|RichMedia|XFA|Encrypt|SubmitForm|ImportData|GoToR|GoToE|Movie|Sound|Rendition|Crypt)(?![A-Za-z0-9])/;
function pdfScanText(t) {
  if (/\/[A-Za-z0-9_.-]*#[0-9A-Fa-f]{2}/.test(t)) no("PDF: obfuscated name (#xx escape)");
  const m = PDF_BAD.exec(t); if (m) no(`PDF: active or embedded content (/${m[1]})`);
}
const PDF_IMAGE_FILTERS = new Set(["DCTDecode", "DCT", "JPXDecode", "CCITTFaxDecode", "CCF", "JBIG2Decode"]);
function pdfParse(d) {
  if (d.toString("latin1", 0, 5) !== "%PDF-") no("not a PDF (magic)");
  const t = d.toString("latin1"); const e = t.lastIndexOf("%%EOF"); if (e < 0 || t.slice(e + 5).trim() !== "" || t.length - e > 1024) no("PDF: no %%EOF at the end (or trailing data)");
  if (zipEocdAtEnd(d)) no("PDF: also a ZIP archive (polyglot)");
  pdfScanText(t); scanSecrets(d, "PDF");
  for (const fm of t.matchAll(/\/Filter\s*(\[[^\]]*\]|\/[A-Za-z0-9]+)/g)) for (const n of fm[1].match(/\/[A-Za-z0-9]+/g)) if (!["FlateDecode", "Fl", ...PDF_IMAGE_FILTERS].includes(n.slice(1))) no(`PDF: filter not allowed or not decodable (${n})`);
  // every stream: `stream` is a keyword only right after a dictionary (`>>`); the dictionary is read back to its matching `<<`
  const re = />>[ \t\r\n\f\0]*stream(?:\r\n|\n|\r)/g; let m, budget = 64 * MiB, n = 0;
  while ((m = re.exec(t))) {
    const s = m.index + m[0].length, en = t.indexOf("endstream", s); if (en < 0) no("PDF: stream without endstream");
    let depth = 0, b = m.index + 2, ds = -1; for (let i = m.index + 1; i >= 1; i--) { const two = t.slice(i - 1, i + 1); if (two === ">>") { depth++; i--; } else if (two === "<<") { depth--; i--; if (depth === 0) { ds = i; break; } } }
    if (ds < 0) no("PDF: stream dictionary not found"); void b; const dict = t.slice(ds, m.index + 2); if (++n > 5000) no("PDF: too many streams");
    if (/\/Predictor\s+(?!1\b)\d+/.test(dict) && !/\/Type\s*\/XRef\b/.test(dict)) no("PDF: stream with a predictor (cannot be fully decoded)");
    const fm = /\/Filter\s*(\[[^\]]*\]|\/[A-Za-z0-9]+)/.exec(dict); const filters = fm ? fm[1].match(/\/[A-Za-z0-9]+/g).map((x) => x.slice(1)) : [];
    if (filters.length > 3) no("PDF: filter chain too deep");
    let data = d.subarray(s, en), last = null;
    for (let fi = 0; fi < filters.length; fi++) {
      const f = filters[fi];
      if (f === "FlateDecode" || f === "Fl") { try { data = zlib.inflateSync(data, { maxOutputLength: 32 * MiB }); } catch { no("PDF: a Flate stream cannot be decoded (fail closed)"); } budget -= data.length; if (budget < 0) no("PDF: decoded content over 64 MiB"); }
      else if (PDF_IMAGE_FILTERS.has(f) && fi === filters.length - 1) { last = f; }
      else no(`PDF: filter not allowed or not decodable (/${f})`);
    }
    if (last) continue;
    if (filters.length === 0 && !/\/ObjStm\b/.test(dict)) continue;   // unfiltered stream bytes are inside the raw scan above
    const text = data.toString("latin1");
    if (/\/ObjStm\b/.test(dict) || !data.includes(0)) { pdfScanText(text); scanSecrets(data.length < 4 * MiB ? data : data.subarray(0, 4 * MiB), "PDF stream"); }
  }
}
// ---- SVG (text, sanitised by tokenised tags and attributes, namespace-prefix agnostic)
const SVG_BAD_EL = new Set(["script", "foreignobject", "iframe", "embed", "object", "handler", "listener", "set", "animate", "animatetransform", "animatemotion", "applet", "frame", "frameset", "meta", "link", "base"]);
function svgParse(d) {
  let t; try { t = new TextDecoder("utf-8", { fatal: true }).decode(d); } catch { no("SVG: not valid UTF-8"); }
  if (t.includes("\u0000")) no("SVG: NUL byte");
  t = t.replace(/^﻿/, "");
  if (/<!DOCTYPE|<!ENTITY|<!\[CDATA\[/i.test(t)) no("SVG: DOCTYPE, entity or CDATA");
  if (/<\?xml-stylesheet|@import/i.test(t)) no("SVG: external stylesheet");
  if (/&(?!(amp|lt|gt|quot|apos);)/.test(t)) no("SVG: entity or character reference");
  const body = t.replace(/<!--[\s\S]*?-->/g, "");
  for (const m of body.matchAll(/<\s*\/?\s*([^\s\/>!?=]+)((?:[^>"']|"[^"]*"|'[^']*')*)>?/g)) {
    const local = m[1].split(":").pop().toLowerCase(); if (SVG_BAD_EL.has(local)) no(`SVG: active element <${m[1]}>`);
    for (const a of m[2].matchAll(/([^\s=<>"'\/]+)\s*=\s*("[^"]*"|'[^']*')/g)) {
      const an = a[1].split(":").pop().toLowerCase(), v = a[2].slice(1, -1);
      if (/^on[a-z]/.test(an)) no(`SVG: event handler attribute (${a[1]})`);
      if (an === "href" || an === "src") { if (!/^#|^data:image\/(png|jpeg|gif|webp);base64,[A-Za-z0-9+/=\s]*$/i.test(v)) no("SVG: external or non-image reference"); }
      if (/javascript:|vbscript:|data:text|data:application/i.test(v)) no("SVG: script URL");
      for (const u of v.matchAll(/url\(\s*["']?([^)"']*)/gi)) if (!u[1].startsWith("#")) no("SVG: external url() reference");
    }
  }
  if (/javascript:|vbscript:|data:text|data:application/i.test(body)) no("SVG: script URL");
  for (const u of body.matchAll(/url\(\s*["']?([^)"']*)/gi)) if (!u[1].startsWith("#")) no("SVG: external url() reference");
  if (!/^\s*(<\?xml[^>]*\?>\s*)?(<!--[\s\S]*?-->\s*)*<svg[\s>]/.test(t)) no("not an SVG document");
  scanSecrets(d, "SVG");
}
// ---- OOXML (ZIP container)
const ZIP_LIMITS = { entries: 2000, total: 64 * MiB, entry: 50 * MiB, ratio: 100 };
function zipEntries(d) {
  if (d.length < 22 || d.readUInt32LE(d.length - 22) !== 0x06054b50 || d.readUInt16LE(d.length - 2) !== 0) no("ZIP: no end record at the end of the file (trailing data or comment)");
  const e = d.length - 22, n = d.readUInt16LE(e + 10), cdSize = d.readUInt32LE(e + 12), cdOff = d.readUInt32LE(e + 16);
  if (d.readUInt16LE(e + 4) !== 0 || d.readUInt16LE(e + 6) !== 0 || d.readUInt16LE(e + 8) !== n || n === 0xffff || cdSize === 0xffffffff) no("ZIP: multi-disk or ZIP64 archive");
  if (n < 1 || n > ZIP_LIMITS.entries) no("ZIP: too many entries"); if (cdOff + cdSize !== e) no("ZIP: central directory not at the end");
  const out = []; let p = cdOff;
  for (let k = 0; k < n; k++) {
    if (p + 46 > e || d.readUInt32LE(p) !== 0x02014b50) no("ZIP: bad central directory");
    const flags = d.readUInt16LE(p + 8), method = d.readUInt16LE(p + 10), crcv = d.readUInt32LE(p + 16), cs = d.readUInt32LE(p + 20), us = d.readUInt32LE(p + 24), nl = d.readUInt16LE(p + 28), xl = d.readUInt16LE(p + 30), cl = d.readUInt16LE(p + 32), lo = d.readUInt32LE(p + 42);
    const name = d.toString("utf8", p + 46, p + 46 + nl); p += 46 + nl + xl + cl;
    if (flags & 1) no("ZIP: encrypted entry"); if (method !== 0 && method !== 8) no("ZIP: unsupported compression method");
    if (!name || name.length > 200 || name.startsWith("/") || name.includes("\\") || name.includes("\0") || name.split("/").includes("..") || /^[A-Za-z]:/.test(name)) no(`ZIP: unsafe entry name: ${JSON.stringify(name.slice(0, 80))}`);
    out.push({ name, flags, method, crcv, cs, us, lo });
  }
  if (p !== e) no("ZIP: central directory size mismatch");
  return out;
}
const xmlDecode = (v) => v.replace(/&#x([0-9a-fA-F]+);/g, (_, h) => String.fromCodePoint(Math.min(parseInt(h, 16), 0x10ffff))).replace(/&#(\d+);/g, (_, n) => String.fromCodePoint(Math.min(+n, 0x10ffff)))
  .replace(/&lt;/g, "<").replace(/&gt;/g, ">").replace(/&quot;/g, '"').replace(/&apos;/g, "'").replace(/&amp;/g, "&");
const REL_BAD_TYPE = /^(attachedtemplate|oleobject|externallink|externallinkpath|package|frame|subdocument|vbaproject|vbaprojectsignature|macrosheet|connections|querytable|ddelink|olelink|control|activex\w*|printersettings)$/;
const FIELD_BAD = /\b(DDE|DDEAUTO|INCLUDETEXT|INCLUDEPICTURE|LINK|IMPORT|AUTOTEXT|DATABASE|MACROBUTTON)\b/i;
function checkRels(x, n) {
  for (const m of x.matchAll(/<(?:[\w-]+:)?Relationship\b(?:[^>"']|"[^"]*"|'[^']*')*>/g)) {
    const at = {}; for (const a of m[0].matchAll(/([\w:.-]+)\s*=\s*("([^"]*)"|'([^']*)')/g)) at[a[1].split(":").pop().toLowerCase()] = xmlDecode(a[3] ?? a[4]);
    const type = (at.type || "").split("/").pop().toLowerCase(); if (REL_BAD_TYPE.test(type)) no(`OOXML: relationship type ${type} in ${n}`);
    if ("targetmode" in at && at.targetmode !== "Internal" && at.targetmode !== "External") no(`OOXML: TargetMode is neither Internal nor External in ${n}`);
    if (at.targetmode === "External" && !(type === "hyperlink" && /^https:\/\/[A-Za-z0-9._~:\/?#\[\]@!$&()*+,;=%-]+$/.test(at.target || ""))) no(`OOXML: external relationship target in ${n}`);
    if (!("targetmode" in at) && /^[A-Za-z][A-Za-z0-9+.-]*:/.test(at.target || "") && type !== "hyperlink") no(`OOXML: absolute relationship target in ${n}`);
  }
}
function checkXmlPart(x, n) {
  if (/<!DOCTYPE|<!ENTITY/i.test(x)) no(`OOXML: DOCTYPE or entity in ${n}`);
  if (/macroEnabled/i.test(x) || /vbaProject/i.test(x)) no("OOXML: macro-enabled content");
  if (/<(?:[\w-]+:)?(ddeLink|oleLink|externalReference|dbPr|webPr|olapPr|textPr|connection)\b/i.test(x)) no(`OOXML: external data link or connection in ${n}`);
  const instr = [...x.matchAll(/<(?:[\w-]+:)?instrText\b[^>]*>([\s\S]*?)<\/(?:[\w-]+:)?instrText>/g)].map((m) => xmlDecode(m[1])).join("") + [...x.matchAll(/\binstr\s*=\s*"([^"]*)"/g)].map((m) => xmlDecode(m[1])).join(" ");
  if (FIELD_BAD.test(instr)) no(`OOXML: dangerous field code (DDE, INCLUDE, LINK, IMPORT ...) in ${n}`);
  for (const m of x.matchAll(/<(?:[\w-]+:)?f\b[^>]*>([^<]*)</g)) if (/\|[^!]*!/.test(xmlDecode(m[1]))) no(`OOXML: DDE-style formula in ${n}`);
}
function ooxmlParse(d, ext) {
  const ents = zipEntries(d); let total = 0, next = 0; const seen = new Set(), files = {};
  const sorted = [...ents].sort((a, b) => a.lo - b.lo);
  for (const en of sorted) {
    if (seen.has(en.name.toLowerCase())) no("ZIP: duplicate entry name (case-insensitive)"); seen.add(en.name.toLowerCase());
    const gap = en.lo - next; if (gap !== 0) no("ZIP: gap or overlap between entries (polyglot or hidden data)");
    if (en.lo + 30 > d.length || d.readUInt32LE(en.lo) !== 0x04034b50) no("ZIP: bad local header");
    const nl = d.readUInt16LE(en.lo + 26), xl = d.readUInt16LE(en.lo + 28), ds = en.lo + 30 + nl + xl;
    if (d.toString("utf8", en.lo + 30, en.lo + 30 + nl) !== en.name) no("ZIP: local and central names differ");
    if (ds + en.cs > d.length) no("ZIP: entry outside the file");
    if (en.us > ZIP_LIMITS.entry) no("ZIP: entry too large"); total += en.us; if (total > ZIP_LIMITS.total) no("ZIP: total uncompressed size over the cap");
    if (en.us > MiB && en.us / Math.max(en.cs, 1) > ZIP_LIMITS.ratio) no("ZIP: compression ratio over the cap (zip bomb)");
    let data; if (en.method === 0) { if (en.cs !== en.us) no("ZIP: stored size mismatch"); data = d.subarray(ds, ds + en.cs); } else { try { data = zlib.inflateRawSync(d.subarray(ds, ds + en.cs), { maxOutputLength: en.us + 1 }); } catch { no("ZIP: entry does not inflate to its declared size"); } if (data.length !== en.us) no("ZIP: size mismatch"); }
    if (crc(data) !== en.crcv) no("ZIP: entry CRC mismatch");
    let end = ds + en.cs; if (en.flags & 8) { end += d.readUInt32LE(end) === 0x08074b50 ? 16 : 12; } next = end;
    const n = en.name, low = n.toLowerCase();
    if (/vbaproject|\.bin$|activex|\/embeddings\/|oleobject|\/vba|externallinks\/|macrosheets|connections\.xml|querytables\/|\.(exe|dll|js|vbs|ps1|sh|bat|jar|class|zip|7z|rar|gz|tar|msi|so|wasm)$/.test(low)) no(`OOXML: forbidden part ${n}`);
    const em = execMagic(data.subarray(0, 300)); if (em && !/\.xml$|\.rels$/.test(low)) no(`OOXML: entry ${n} is an ${em}`); if (starts(data, [0x50, 0x4b, 0x03, 0x04])) no(`OOXML: nested archive ${n}`);
    if (/\.(xml|rels)$/.test(low) || low === "[content_types].xml") {
      const x = data.toString("utf8");
      checkXmlPart(x, n); if (low.endsWith(".rels")) checkRels(x, n);
      scanSecrets(data, n);
    }
    files[n] = true;
  }
  const cdStart = d.readUInt32LE(d.length - 6); if (next !== cdStart) no("ZIP: gap before the central directory");
  if (!files["[Content_Types].xml"]) no("OOXML: [Content_Types].xml missing");
  if (!files[MAIN_PART[ext]]) no(`OOXML: ${MAIN_PART[ext]} missing (not a ${ext} document)`);
}
const PARSE = { png: pngParse, jpeg: jpegParse, gif: gifParse, webp: webpParse, ico: icoParse, pdf: pdfParse, svg: svgParse };

function matchGlob(p, g) { if (/[\[\\]/.test(g)) return false; return new RegExp("^" + g.replace(/[.+^${}()|]/g, "\\$&").replace(/\*/g, ".*").replace(/\?/g, ".") + "$").test(p); }
function classify(p, bytes, opts = {}) {
  try {
    const d = Buffer.isBuffer(bytes) ? bytes : Buffer.from(bytes);
    if (typeof p !== "string" || !/^[A-Za-z0-9_][A-Za-z0-9._/-]*$/.test(p) || p.includes("..") || p.includes("//")) no("unsafe path");
    if (p.split("/").some((c) => /^(con|prn|aux|nul|com[0-9]|lpt[0-9])(\.|$)/i.test(c) || /[. ]$/.test(c))) no("Windows device name or trailing dot/space in the path");
    if (!opts.protectedRe) no("no protected pattern supplied (fail closed)");
    if (new RegExp(opts.protectedRe, "i").test(p)) no("protected path"); if (SENSITIVE.test(p)) no("security-sensitive location");
    if (!(opts.allowed || []).some((g) => matchGlob(p, g))) no("path outside the package's authorized (allowed) paths");
    const m = /\.([^./]+)$/.exec(p); const ext = m ? m[1] : "";
    if (REFUSED_EXT.test(p)) no(`file type not allowed (${ext})`);
    const kind = EXT[ext]; if (!kind) no(ext === ext.toLowerCase() ? `unknown or disallowed binary type (.${ext})` : "extension must be lower case");
    if (!(opts.enabled || ENABLED_TYPES).includes(kind)) no(STAGED_REASON);
    if (d.length === 0) no("empty file"); if (d.length > LIMITS[KIND_LIMIT[kind]]) no(`over the ${KIND_LIMIT[kind]} size limit of ${LIMITS[KIND_LIMIT[kind]] / MiB} MiB`);
    const em = execMagic(d); if (em && !(kind === "svg" || kind === "ooxml")) no(`content is an ${em}`);
    if (kind === "ooxml") { if (!starts(d, [0x50, 0x4b, 0x03, 0x04])) no("not a ZIP-based document (magic)"); ooxmlParse(d, ext); } else {
      if (kind !== "svg" && zipEocdAtEnd(d)) no("also a ZIP archive (polyglot)");
      if (kind === "woff" || kind === "woff2" || kind === "sfnt") fontParse(d, kind); else PARSE[kind](d);
      if (kind !== "svg" && kind !== "pdf") scanSecrets(d, "file content");
    }
    return { ok: true, type: kind };
  } catch (e) { if (e instanceof Refuse) return { ok: false, reason: e.message }; return { ok: false, reason: `internal error (fail closed): ${e.message}` }; }
}

const git = (repo, args, o = {}) => execFileSync("git", ["-c", "core.attributesFile=/dev/null", "-C", repo, ...args], { maxBuffer: 1 << 28, env: { ...process.env, GIT_CONFIG_NOSYSTEM: "1" }, ...o });
const BIN_MAGIC = [[0x7f, 0x45, 0x4c, 0x46], [0xfe, 0xed, 0xfa, 0xce], [0xfe, 0xed, 0xfa, 0xcf], [0xce, 0xfa, 0xed, 0xfe], [0xcf, 0xfa, 0xed, 0xfe], [0xca, 0xfe, 0xba, 0xbe], [0, 0x61, 0x73, 0x6d], [0x50, 0x4b, 0x03, 0x04], [0x50, 0x4b, 0x05, 0x06],
  [0x1f, 0x8b, 8], [0x37, 0x7a, 0xbc, 0xaf], [0xfd, 0x37, 0x7a, 0x58], [0xd0, 0xcf, 0x11, 0xe0], [0x89, 0x50, 0x4e, 0x47], [0xff, 0xd8, 0xff], ascii("GIF8"), ascii("%PDF-"), ascii("SQLite format"), ascii("Rar!"), ascii("MSCF")];
// content decides, never git's attribute-dependent text/binary guess: NUL byte, a binary magic, or an asset/archive/key extension
const NOT_TEXT = (b) => { if (b.includes(0)) return true; try { new TextDecoder("utf-8", { fatal: true }).decode(b); } catch { return true; } return /[\x01-\x08\x0b\x0e-\x1f\x7f]/.test(b.toString("latin1")); };
const isBinaryContent = (b) => NOT_TEXT(b) || BIN_MAGIC.some((m) => starts(b, m)) || (b.length > 262 && b.toString("latin1", 257, 262) === "ustar");
const BAD_BASENAME = /(^|\/)(\.gitattributes|\.gitmodules)$/;
// checkRange classifies EVERY blob added or modified by EVERY commit of base..head (the exported bundle carries all of them), not only the final tree.
// collect: do not stop at the first refusal; results[] lists every classified file (for the owner report).
function checkRange({ repo, base, head, allowed, protectedRe, collect = false }) {
  const commits = git(repo, ["rev-list", "--reverse", "--topo-order", `${base}..${head}`]).toString().split("\n").filter(Boolean);
  let files = 0, bytes = 0; const items = [], results = [], seen = new Set(); let firstBad = null;
  const fail = (reason, p) => { results.push({ path: p, ok: false, reason }); if (!collect) throw new Refuse(`${p}: ${reason}`); if (!firstBad) firstBad = `${p}: ${reason}`; };
  try {
    for (const c of commits) {
      const out = git(repo, ["diff-tree", "-r", "--root", "--no-renames", "--no-textconv", "--no-abbrev", "-z", c]).toString("latin1").split("\0");
      let i = out[0] && !out[0].startsWith(":") ? 1 : 0;   // a bare commit id may come first
      for (; i + 1 < out.length; i += 2) {
        const [, nm, , nsha, st] = out[i].replace(/^:/, "").split(" "), p = out[i + 1];
        if (st === "D" || /^0+$/.test(nsha)) continue;
        if (BAD_BASENAME.test(p)) { fail("nested .gitattributes/.gitmodules are not allowed (attributes could hide file types)", p); continue; }
        if (nm === "160000" || nm === "120000") continue;   // finish.sh refuses these on the net diff
        let blob; try { blob = git(repo, ["cat-file", "blob", nsha]); } catch { fail("cannot read the committed blob", p); continue; }
        const ext = (/\.([^./]+)$/.exec(p) || [])[1] || "";
        if (!(isBinaryContent(blob) || EXT[ext.toLowerCase()] || ALWAYS_CHECKED.test(p))) continue;   // an ordinary text file
        const key = `${p}\0${nsha}`; if (seen.has(key)) continue; seen.add(key);
        if (nm !== "100644") { fail(`binary file mode ${nm} (only 100644)`, p); continue; }
        files++; bytes += blob.length;
        if (files > LIMITS.maxFiles) { fail(`more than ${LIMITS.maxFiles} binary files`, p); continue; }
        if (bytes > LIMITS.maxTotal) { fail(`binary files exceed ${LIMITS.maxTotal / MiB} MiB in total`, p); continue; }
        const r = classify(p, blob, { allowed, protectedRe });
        if (!r.ok) { fail(r.reason, p); continue; }
        items.push({ path: p, type: r.type, bytes: blob.length, commit: c.slice(0, 12) }); results.push({ path: p, ok: true, type: r.type, bytes: blob.length });
      }
    }
  } catch (e) { if (e instanceof Refuse) return { ok: false, reason: e.message, results }; throw e; }
  if (firstBad) return { ok: false, reason: firstBad, results };
  return { ok: true, files, bytes, items, results };
}

module.exports = { ENABLED_TYPES, STAGED_REASON, classify, checkRange, matchGlob, SECRET_RULES, LIMITS, EXT, SENSITIVE };
if (require.main === module) {
  const a = process.argv.slice(2), o = {}; if (a[0] !== "check" && a[0] !== "report") { console.error("usage: binary-policy.js check --repo D --base SHA --head SHA --allowed FILE --protected ERE"); process.exit(2); }
  for (let i = 1; i < a.length; i += 2) o[a[i].replace(/^--/, "")] = a[i + 1];
  if (!o.repo || !/^[0-9a-f]{40}$/.test(o.base || "") || !/^[0-9a-f]{40}$/.test(o.head || "") || !o.allowed || !o.protected) { console.error("missing or invalid arguments"); process.exit(2); }
  const allowed = fs.readFileSync(o.allowed, "utf8").split("\n").filter((x) => x.trim());
  const r = checkRange({ repo: o.repo, base: o.base, head: o.head, allowed, protectedRe: o.protected, collect: a[0] === "report" });
  if (a[0] === "report") { for (const x of r.results) console.log(x.ok ? `  OK      ${x.path} ${x.type} ${x.bytes}` : `  REFUSED ${x.path}: ${x.reason}`); process.exit(0); }
  if (!r.ok) { console.error(`REFUSED: binary policy: ${r.reason}`); process.exit(1); }
  for (const i of r.items) console.log(`  ACCEPTED ${i.path} ${i.type} ${i.bytes}`);
  console.log(`binary policy ok: ${r.files} binary file(s), ${r.bytes} bytes`);
}
