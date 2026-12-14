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
const PNG_OK = new Set(["IHDR", "PLTE", "IDAT", "IEND", "pHYs", "sRGB", "gAMA", "cHRM", "tRNS", "bKGD", "tIME", "tEXt"]);
function pngParse(d) {
  if (!starts(d, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])) no("not a PNG (magic)");
  let i = 8, k = 0, ihdr = null, end = false; const idat = []; let lastIdat = -2; let nText = 0;
  while (i < d.length) {
    if (end) no("PNG: data after IEND");
    if (i + 12 > d.length) no("PNG: truncated chunk");
    const ln = d.readUInt32BE(i), t = d.toString("latin1", i + 4, i + 8);
    if (ln > 0x7fffffff || i + 12 + ln > d.length) no("PNG: truncated chunk");
    const body = d.subarray(i + 8, i + 8 + ln);
    if (crc(d.subarray(i + 4, i + 8 + ln)) !== d.readUInt32BE(i + 8 + ln)) no("PNG: bad chunk CRC");
    if (!PNG_OK.has(t)) no(`PNG: chunk type not allowed: ${t}`);
    if (k === 0 && t !== "IHDR") no("PNG: IHDR is not first");
    if (t === "IHDR") { if (k !== 0 || ln !== 13) no("PNG: bad IHDR"); ihdr = { w: body.readUInt32BE(0), h: body.readUInt32BE(4), bd: body[8], ct: body[9], cm: body[10], fm: body[11], il: body[12] }; }
    if (t === "tEXt") { nText++; if (ln > 1024 || nText > 8 || body.includes(0x00, body.indexOf(0x00) + 1) || !/^[\x20-\x7e\x00]*$/.test(body.toString("latin1"))) no("PNG: tEXt chunk over the small cap or not plain text"); scanSecrets(body, "PNG text chunk"); }
    if (t === "IDAT") { if (lastIdat !== -2 && lastIdat !== k - 1) no("PNG: IDAT chunks not contiguous"); lastIdat = k; idat.push(body); }
    if (t === "IEND") { if (ln !== 0) no("PNG: IEND not empty"); end = true; }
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
  let out;
  try { out = zlib.inflateSync(Buffer.concat(idat), { maxOutputLength: exp + 1 }); } catch (e) { no("PNG: IDAT is not valid zlib data or larger than the header implies"); }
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
    if (b === 0x21) { i++; skip(); } else if (b === 0x2c) {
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
function pdfScanText(t) { const m = PDF_BAD.exec(t); if (m) no(`PDF: active or embedded content (/${m[1]})`); if (/\/[A-Za-z0-9_.-]*#[0-9A-Fa-f]{2}/.test(t)) no("PDF: obfuscated name (#xx escape)"); }
function pdfParse(d) {
  if (d.toString("latin1", 0, 5) !== "%PDF-") no("not a PDF (magic)");
  const t = d.toString("latin1"); const e = t.lastIndexOf("%%EOF"); if (e < 0 || t.slice(e + 5).trim() !== "" || t.length - e > 1024) no("PDF: no %%EOF at the end (or trailing data)");
  if (zipEocdAtEnd(d)) no("PDF: also a ZIP archive (polyglot)");
  pdfScanText(t); scanSecrets(d, "PDF");
  for (const m of t.matchAll(/\/Filter\s*(\[[^\]]*\]|\/[A-Za-z0-9]+)/g)) for (const n of m[1].match(/\/[A-Za-z0-9]+/g)) if (!["/FlateDecode", "/DCTDecode", "/JPXDecode", "/CCITTFaxDecode", "/JBIG2Decode", "/Fl", "/DCT"].includes(n)) no(`PDF: filter not allowed (${n})`);
  let re = /stream\r?\n/g, m, budget = 64 * MiB;
  while ((m = re.exec(t))) {
    const s = m.index + m[0].length, en = t.indexOf("endstream", s); if (en < 0) no("PDF: stream without endstream");
    try { const o = zlib.inflateSync(d.subarray(s, en), { maxOutputLength: 32 * MiB }); budget -= o.length; if (budget < 0) no("PDF: decompressed content too large"); const ot = o.toString("latin1"); if (o.length < 4 * MiB || /^[\x09\x0a\x0d\x20-\x7e]/.test(ot)) pdfScanText(ot); scanSecrets(o.length < 4 * MiB ? o : o.subarray(0, 4 * MiB), "PDF stream"); } catch (x) { if (x instanceof Refuse) throw x; }
    re.lastIndex = en;
  }
}
// ---- SVG (text, sanitised)
function svgParse(d) {
  let t; try { t = new TextDecoder("utf-8", { fatal: true }).decode(d); } catch { no("SVG: not valid UTF-8"); }
  if (t.includes("\u0000")) no("SVG: NUL byte");
  t = t.replace(/^﻿/, "");
  const bad = [[/<!DOCTYPE|<!ENTITY|<!\[CDATA\[/i, "DOCTYPE, entity or CDATA"], [/<\s*(script|foreignObject|iframe|embed|object|animate|animateTransform|animateMotion|set|handler|listener)\b/i, "active element"],
    [/\son[a-z]+\s*=/i, "event handler attribute"], [/javascript:|vbscript:|data:text|data:application/i, "script URL"], [/<\?xml-stylesheet|@import/i, "external stylesheet"],
    [/&(?!(amp|lt|gt|quot|apos);)/, "entity or character reference"]];
  for (const [re, name] of bad) if (re.test(t)) no(`SVG: ${name}`);
  for (const m of t.matchAll(/(?:xlink:)?href\s*=\s*["']([^"']*)["']/gi)) if (!/^#|^data:image\/(png|jpeg|gif|webp);base64,[A-Za-z0-9+/=\s]*$/i.test(m[1])) no("SVG: external or non-image reference");
  for (const m of t.matchAll(/url\(\s*["']?([^)"']*)/gi)) if (!m[1].startsWith("#")) no("SVG: external url() reference");
  if (!/^\s*(<\?xml[^>]*\?>\s*)?(<!--[\s\S]*?-->\s*)*<svg[\s>]/.test(t)) no("not an SVG document");
  scanSecrets(d, "SVG");
}
// ---- OOXML (ZIP container)
const ZIP_LIMITS = { entries: 2000, total: 100 * MiB, entry: 50 * MiB, ratio: 100 };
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
function ooxmlParse(d, ext) {
  const ents = zipEntries(d); let total = 0, next = 0; const seen = new Set(), files = {};
  const sorted = [...ents].sort((a, b) => a.lo - b.lo);
  for (const en of sorted) {
    if (seen.has(en.name)) no("ZIP: duplicate entry name"); seen.add(en.name);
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
    if (/vbaproject|\.bin$|activex|\/embeddings\/|oleobject|\/vba|externallinks\/|macrosheets|\.(exe|dll|js|vbs|ps1|sh|bat|jar|class|zip|7z|rar|gz|tar|msi|so|wasm)$/.test(low)) no(`OOXML: forbidden part ${n}`);
    const em = execMagic(data.subarray(0, 300)); if (em && !/\.xml$|\.rels$/.test(low)) no(`OOXML: entry ${n} is an ${em}`); if (starts(data, [0x50, 0x4b, 0x03, 0x04])) no(`OOXML: nested archive ${n}`);
    if (/\.(xml|rels)$/.test(low) || low === "[content_types].xml") {
      const x = data.toString("utf8");
      if (/<!DOCTYPE|<!ENTITY/i.test(x)) no(`OOXML: DOCTYPE or entity in ${n}`);
      if (/macroEnabled/i.test(x) || /vbaProject/i.test(x)) no("OOXML: macro-enabled content");
      if (low.endsWith(".rels")) for (const m of x.matchAll(/<Relationship\b[^>]*>/g)) { const r = m[0]; if (/TargetMode\s*=\s*["']External["']/i.test(r)) { const ty = /Type\s*=\s*["']([^"']*)/i.exec(r), tg = /Target\s*=\s*["']([^"']*)/i.exec(r); if (!ty || !ty[1].endsWith("/hyperlink") || !tg || !/^https:\/\/[^\s"'<>]+$/i.test(tg[1])) no(`OOXML: external relationship target in ${n}`); } }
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
    if (!opts.protectedRe) no("no protected pattern supplied (fail closed)");
    if (new RegExp(opts.protectedRe, "i").test(p)) no("protected path"); if (SENSITIVE.test(p)) no("security-sensitive location");
    if (!(opts.allowed || []).some((g) => matchGlob(p, g))) no("path outside the package's authorized (allowed) paths");
    const m = /\.([^./]+)$/.exec(p); const ext = m ? m[1] : "";
    if (REFUSED_EXT.test(p)) no(`file type not allowed (${ext})`);
    const kind = EXT[ext]; if (!kind) no(ext === ext.toLowerCase() ? `unknown or disallowed binary type (.${ext})` : "extension must be lower case");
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

const git = (repo, args, o = {}) => execFileSync("git", ["-C", repo, ...args], { maxBuffer: 1 << 28, ...o });
function checkRange({ repo, base, head, allowed, protectedRe }) {
  const raw = git(repo, ["diff", "--raw", "--no-abbrev", "--no-renames", "-z", base, head]).toString("latin1").split("\0"); const modes = {};
  for (let i = 0; i + 1 < raw.length; i += 2) { const meta = raw[i].replace(/^:/, "").split(" "); modes[raw[i + 1]] = { om: meta[0], nm: meta[1], st: meta[4] }; }
  const num = git(repo, ["diff", "--numstat", "-z", "--no-renames", base, head]).toString("latin1").split("\0").filter(Boolean);
  let files = 0, bytes = 0; const items = [];
  for (const ent of num) {
    const m = /^(-|\d+)\t(-|\d+)\t(.*)$/s.exec(ent); if (!m) return { ok: false, reason: "unparsable diff entry" };
    const p = m[3]; const ext = (/\.([^./]+)$/.exec(p) || [])[1] || "";
    if (!(m[1] === "-" || EXT[ext.toLowerCase()] || ALWAYS_CHECKED.test(p))) continue;   // an ordinary text file outside the asset/refused types
    const md = modes[p]; if (!md || md.st === "D") return { ok: false, reason: `${p}: deleted or unknown entry` };
    if (md.nm !== "100644") return { ok: false, reason: `${p}: binary file mode ${md.nm} (only 100644)` };
    files++; if (files > LIMITS.maxFiles) return { ok: false, reason: `more than ${LIMITS.maxFiles} binary files` };
    let blob; try { blob = git(repo, ["cat-file", "blob", `${head}:${p}`]); } catch { return { ok: false, reason: `${p}: cannot read the committed file` }; }
    bytes += blob.length; if (bytes > LIMITS.maxTotal) return { ok: false, reason: `binary files exceed ${LIMITS.maxTotal / MiB} MiB in total` };
    const r = classify(p, blob, { allowed, protectedRe }); if (!r.ok) return { ok: false, reason: `${p}: ${r.reason}` };
    items.push({ path: p, type: r.type, bytes: blob.length });
  }
  return { ok: true, files, bytes, items };
}

module.exports = { classify, checkRange, matchGlob, SECRET_RULES, LIMITS, EXT, SENSITIVE };
if (require.main === module) {
  const a = process.argv.slice(2), o = {}; if (a[0] !== "check") { console.error("usage: binary-policy.js check --repo D --base SHA --head SHA --allowed FILE --protected ERE"); process.exit(2); }
  for (let i = 1; i < a.length; i += 2) o[a[i].replace(/^--/, "")] = a[i + 1];
  if (!o.repo || !/^[0-9a-f]{40}$/.test(o.base || "") || !/^[0-9a-f]{40}$/.test(o.head || "") || !o.allowed || !o.protected) { console.error("missing or invalid arguments"); process.exit(2); }
  const allowed = fs.readFileSync(o.allowed, "utf8").split("\n").filter((x) => x.trim());
  const r = checkRange({ repo: o.repo, base: o.base, head: o.head, allowed, protectedRe: o.protected });
  if (!r.ok) { console.error(`REFUSED: binary policy: ${r.reason}`); process.exit(1); }
  for (const i of r.items) console.log(`  ACCEPTED ${i.path} ${i.type} ${i.bytes}`);
  console.log(`binary policy ok: ${r.files} binary file(s), ${r.bytes} bytes`);
}
