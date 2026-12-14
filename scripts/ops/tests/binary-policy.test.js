'use strict';
// Binary-file policy (scripts/ops/local-worker/binary-policy.js + finish.sh): unit tests on generated files and real-git tests through finish.sh. No network.
const test = require('node:test');
const assert = require('node:assert/strict');
const { spawnSync, execFileSync } = require('node:child_process');
const fs = require('node:fs'); const os = require('node:os'); const path = require('node:path'); const zlib = require('node:zlib'); const crypto = require('node:crypto');
const KIT = path.resolve(__dirname, '..', 'local-worker');
const bp = require(path.join(KIT, 'binary-policy.js'));
const PROTECTED = /^PROTECTED='(.*)'$/m.exec(fs.readFileSync(path.join(KIT, 'finish.sh'), 'utf8'))[1];
const ALLOWED = ['docs/evidence/t1/*', 'src/frontend/assets/*', 'tests/ops/*'];
// parser tests enable every type (defence in depth behind the staged switch); the staged policy itself is tested with strict() below
const ALL = [...bp.ENABLED_TYPES, 'pdf', 'svg', 'ooxml'];
const cls = (p, b, allowed = ALLOWED) => bp.classify(p, b, { allowed, protectedRe: PROTECTED, enabled: ALL });
const strict = (p, b) => bp.classify(p, b, { allowed: ALLOWED, protectedRe: PROTECTED });
const ok = (p, b) => { const r = cls(p, b); assert.equal(r.ok, true, `${p}: ${r.reason}`); };
const bad = (p, b, re, allowed) => { const r = cls(p, b, allowed); assert.equal(r.ok, false, `${p} must be refused`); assert.match(r.reason, re, r.reason); };

// ---- builders
const crcT = (() => { const t = []; for (let n = 0; n < 256; n++) { let c = n; for (let k = 0; k < 8; k++) c = c & 1 ? 0xEDB88320 ^ (c >>> 1) : c >>> 1; t[n] = c >>> 0; } return t; })();
const crc = (b) => { let c = 0xFFFFFFFF; for (const x of b) c = crcT[(c ^ x) & 0xFF] ^ (c >>> 8); return (c ^ 0xFFFFFFFF) >>> 0; };
const u32 = (n) => { const b = Buffer.alloc(4); b.writeUInt32BE(n >>> 0); return b; };
const chunk = (type, body, badCrc = false) => { const tb = Buffer.concat([Buffer.from(type, 'latin1'), body]); return Buffer.concat([u32(body.length), tb, u32((crc(tb) ^ (badCrc ? 1 : 0)) >>> 0)]); };
const SIG = Buffer.from([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
function png({ w = 8, h = 8, extra = [], badCrc = false, trailing = null, noIend = false, noise = false, ct = 6 } = {}) {
  const ihdr = Buffer.concat([u32(w), u32(h), Buffer.from([8, ct, 0, 0, 0])]); const ch = ct === 0 ? 1 : 4; const raw = Buffer.alloc(h * (1 + w * ch));
  if (noise) crypto.randomFillSync(raw); for (let y = 0; y < h; y++) raw[y * (1 + w * ch)] = 0;
  const parts = [SIG, chunk('IHDR', ihdr, badCrc), ...extra, chunk('IDAT', zlib.deflateSync(raw, { level: noise ? 0 : 6 }))]; if (!noIend) parts.push(chunk('IEND', Buffer.alloc(0))); if (trailing) parts.push(trailing); return Buffer.concat(parts);
}
const jpeg = (trail = Buffer.alloc(0)) => Buffer.concat([Buffer.from([0xff, 0xd8, 0xff, 0xe0, 0, 4, 0x4a, 0x46, 0xff, 0xc0, 0, 11, 8, 0, 1, 0, 1, 1, 1, 0x11, 0, 0xff, 0xda, 0, 8, 1, 1, 0, 0, 0x3f, 0, 0xab, 0xcd, 0xff, 0xd9]), trail]);
const gif = (frames = 1) => Buffer.concat([Buffer.from('GIF89a'), Buffer.from([1, 0, 1, 0, 0, 0, 0]), ...Array(frames).fill(Buffer.from([0x2c, 0, 0, 0, 0, 1, 0, 1, 0, 0, 2, 2, 0x44, 1, 0])), Buffer.from([0x3b])]);
const webp = (extraChunk) => { const c = (t, b) => Buffer.concat([Buffer.from(t), Buffer.from(new Uint32Array([b.length]).buffer), b, b.length & 1 ? Buffer.alloc(1) : Buffer.alloc(0)]); const body = Buffer.concat([Buffer.from('WEBP'), c('VP8L', Buffer.from([0x2f, 0, 0, 0, 0, 0])), extraChunk ? c(extraChunk, Buffer.from('abcd')) : Buffer.alloc(0)]); return Buffer.concat([Buffer.from('RIFF'), Buffer.from(new Uint32Array([body.length]).buffer), body]); };
const ico = () => { const p = png(); const h = Buffer.alloc(22); h.writeUInt16LE(1, 2); h.writeUInt16LE(1, 4); h.writeUInt32LE(p.length, 14); h.writeUInt32LE(22, 18); return Buffer.concat([h, p]); };
const woff = (extra = 0) => { const b = Buffer.alloc(44 + 20 + 8 + extra); b.write('wOFF'); b.writeUInt32BE(b.length - extra, 8); b.writeUInt16BE(1, 12); b.writeUInt32BE(64, 44 + 4); b.writeUInt32BE(8, 44 + 8); return b; };
const ttf = (sig = [0, 1, 0, 0], tail = 0) => { const b = Buffer.alloc(12 + 16 + 8 + tail); Buffer.from(sig).copy(b); b.writeUInt16BE(1, 4); b.write('head', 12); b.writeUInt32BE(28, 20); b.writeUInt32BE(8, 24); return b; };
const pdf = (extra = '') => Buffer.from(`%PDF-1.4\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R ${extra} >>\nendobj\ntrailer\n<< /Root 1 0 R >>\n%%EOF\n`);
const svg = (inner = '', attrs = '') => Buffer.from(`<?xml version="1.0"?>\n<svg xmlns="http://www.w3.org/2000/svg" ${attrs} viewBox="0 0 4 4">${inner}<rect width="4" height="4"/></svg>\n`);
function zip(entries, { descriptor = false } = {}) {   // entries: [name, Buffer, method(8 default)]
  const loc = [], cen = []; let off = 0;
  for (const [name, data, method = 8] of entries) {
    const comp = method === 8 ? zlib.deflateRawSync(data) : data, nm = Buffer.from(name), c = crc(data);
    const l = Buffer.alloc(30); l.writeUInt32LE(0x04034b50, 0); l.writeUInt16LE(20, 4); l.writeUInt16LE(method, 8); l.writeUInt32LE(c, 14); l.writeUInt32LE(comp.length, 18); l.writeUInt32LE(data.length, 22); l.writeUInt16LE(nm.length, 26);
    loc.push(l, nm, comp);
    const e = Buffer.alloc(46); e.writeUInt32LE(0x02014b50, 0); e.writeUInt16LE(20, 4); e.writeUInt16LE(20, 6); e.writeUInt16LE(method, 10); e.writeUInt32LE(c, 16); e.writeUInt32LE(comp.length, 20); e.writeUInt32LE(data.length, 24); e.writeUInt16LE(nm.length, 28); e.writeUInt32LE(off, 42);
    cen.push(e, nm); off += 30 + nm.length + comp.length;
  }
  const cd = Buffer.concat(cen), end = Buffer.alloc(22); end.writeUInt32LE(0x06054b50, 0); end.writeUInt16LE(entries.length, 8); end.writeUInt16LE(entries.length, 10); end.writeUInt32LE(cd.length, 12); end.writeUInt32LE(off, 16);
  void descriptor; return Buffer.concat([...loc, cd, end]);
}
const CT = Buffer.from('<?xml version="1.0"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/></Types>');
const RELS = (t = '') => Buffer.from(`<?xml version="1.0"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="r1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/>${t}</Relationships>`);
const docx = (more = [], rels = RELS(), main = 'word/document.xml') => zip([['[Content_Types].xml', CT], ['_rels/.rels', rels], [main, Buffer.from('<w:document xmlns:w="x"><w:body><w:p/></w:body></w:document>')], ...more]);

test('the credential rules are the first nine rules of tools/verify/scan-secrets.js', () => {
  const ss = require(path.resolve(__dirname, '..', '..', '..', 'tools/verify/scan-secrets.js'));
  assert.deepEqual(bp.SECRET_RULES.map(([i, r]) => [i, r.source, r.flags]), ss.RULES.slice(0, 9).map(([i, r]) => [i, r.source, r.flags]));
});
test('allowed: the six LW-M12-style PNG evidence files (generated; the real files are not on origin) and every other allowed type', () => {
  for (let i = 1; i <= 6; i++) ok(`docs/evidence/t1/M-A/P4/png/shot-${i}.png`, png({ w: 640, h: 360, noise: i % 2 === 0, extra: [chunk('pHYs', Buffer.alloc(9)), chunk('tEXt', Buffer.from('Software\0hasm'))] }));
  ok('docs/evidence/t1/a.png', png({ ct: 0 })); ok('docs/evidence/t1/a.jpg', jpeg()); ok('docs/evidence/t1/a.jpeg', jpeg()); ok('docs/evidence/t1/a.gif', gif()); ok('docs/evidence/t1/a.webp', webp()); ok('src/frontend/assets/a.ico', ico()); ok('src/frontend/assets/a.cur', ico());
  ok('src/frontend/assets/a.woff', woff()); ok('src/frontend/assets/a.ttf', ttf()); ok('src/frontend/assets/a.otf', ttf([0x4f, 0x54, 0x54, 0x4f]));
  ok('docs/evidence/t1/a.pdf', pdf()); ok('src/frontend/assets/a.svg', svg('<path d="M0 0"/><use href="#a"/>'));
  ok('docs/evidence/t1/a.docx', docx()); ok('docs/evidence/t1/a.dotx', docx()); ok('docs/evidence/t1/a.xlsx', docx([], RELS(), 'xl/workbook.xml').length ? zip([['[Content_Types].xml', CT], ['_rels/.rels', RELS()], ['xl/workbook.xml', Buffer.from('<workbook/>')]]) : null);
  ok('docs/evidence/t1/a.pptx', zip([['[Content_Types].xml', CT], ['_rels/.rels', RELS('<Relationship Id="h" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink" Target="https://example.org/x" TargetMode="External"/>')], ['ppt/presentation.xml', Buffer.from('<p/>')], ['ppt/media/i.png', png()]]));
});
test('refused: executables, objects, libraries (by extension AND by magic), scripts, archives, databases, keys, unknown formats', () => {
  for (const e of ['exe', 'dll', 'so', 'dylib', 'sys', 'msi', 'jar', 'class', 'wasm', 'node']) bad(`docs/evidence/t1/a.${e}`, png(), /file type not allowed/);
  for (const e of ['zip', '7z', 'tar', 'gz', 'rar', 'bz2', 'xz', 'cab', 'iso', 'dmg', 'db', 'sqlite', 'mdb', 'pgdump', 'pfx', 'p12', 'pem', 'key', 'kdbx', 'jks', 'docm', 'xlsm', 'pptm', 'svgz']) bad(`docs/evidence/t1/a.${e}`, docx(), /file type not allowed/);
  bad('docs/evidence/t1/a.png', Buffer.concat([Buffer.from([0x4d, 0x5a, 0x90, 0]), Buffer.alloc(100)]), /PE\/DOS/); bad('docs/evidence/t1/a.png', Buffer.concat([Buffer.from([0x7f, 0x45, 0x4c, 0x46]), Buffer.alloc(100)]), /ELF/);
  bad('docs/evidence/t1/a.png', Buffer.from('#!/bin/sh\nrm -rf ~\n'), /shebang/); bad('docs/evidence/t1/a.png', Buffer.from([0x1f, 0x8b, 8, 0, 0, 0, 0, 0]), /gzip/); bad('docs/evidence/t1/a.pdf', Buffer.from('SQLite format 3\0'), /SQLite/);
  bad('docs/evidence/t1/a.bin', Buffer.from([0, 1, 2]), /unknown or disallowed/); bad('docs/evidence/t1/a.dat', png(), /unknown or disallowed/); bad('docs/evidence/t1/a.bmp', png(), /unknown or disallowed/); bad('docs/evidence/t1/a.tiff', png(), /unknown or disallowed/);
  bad('docs/evidence/t1/a.PNG', png(), /lower case/); bad('docs/evidence/t1/a.png', Buffer.alloc(0), /empty/);
});
test('refused: renamed extensions (the format decides, not the name)', () => {
  bad('docs/evidence/t1/a.png', jpeg(), /not a PNG/); bad('docs/evidence/t1/a.jpg', png(), /not a JPEG/); bad('docs/evidence/t1/a.pdf', png(), /not a PDF/); bad('docs/evidence/t1/a.png', Buffer.from([0, 1, 2, 3, 0, 255]), /not a PNG/);
  bad('docs/evidence/t1/a.docx', png(), /ZIP/); bad('docs/evidence/t1/a.woff', ttf(), /wOFF/); bad('docs/evidence/t1/a.png', svg(), /not a PNG/); bad('docs/evidence/t1/a.xlsx', docx(), /xl\/workbook.xml missing/);
});
test('refused: broken, truncated, polyglot and trailing-data variants of every format', () => {
  bad('docs/evidence/t1/a.png', png().subarray(0, 40), /PNG/); bad('docs/evidence/t1/a.png', png({ noIend: true }), /missing/); bad('docs/evidence/t1/a.png', png({ badCrc: true }), /CRC/);
  bad('docs/evidence/t1/a.png', png({ trailing: Buffer.from('#!/bin/sh\necho pwn\n') }), /after IEND/); bad('docs/evidence/t1/a.png', Buffer.concat([SIG, Buffer.from('\n#!/bin/sh\necho pwn\n')]), /PNG/);
  bad('docs/evidence/t1/a.png', Buffer.concat([png(), docx()]), /after IEND|ZIP/); bad('docs/evidence/t1/a.png', png({ w: 17000, h: 1 }), /dimensions/);
  for (const t of ['sPLT', 'zzZz', 'acTL']) bad('docs/evidence/t1/a.png', png({ extra: [chunk(t, Buffer.from('k\0\0\0\0\0v'))] }), /chunk type not allowed/);
  for (const t of ['zTXt', 'eXIf', 'iCCP']) bad('docs/evidence/t1/a.png', png({ extra: [chunk(t, Buffer.from('k\0\0\0\0\0v'))] }), /PNG/);
  bad('docs/evidence/t1/a.png', png({ extra: [chunk('tEXt', Buffer.alloc(5000, 65))] }), /over the cap/);
  bad('docs/evidence/t1/a.png', png({ extra: [chunk('tEXt', Buffer.from('k\0token ghp_' + 'a'.repeat(36)))] }), /credential pattern \(github-token\)/);
  bad('docs/evidence/t1/a.png', png({ extra: [chunk('tEXt', Buffer.from('k\0-----BEGIN RSA PRIVATE ' + 'KEY-----'))] }), /credential/);
  bad('docs/evidence/t1/a.jpg', jpeg(Buffer.from('#!/bin/sh')), /after EOI/); bad('docs/evidence/t1/a.jpg', jpeg().subarray(0, 20), /JPEG/); bad('docs/evidence/t1/a.jpg', Buffer.concat([jpeg(), zip([['a', Buffer.from('x')]])]), /after EOI|ZIP/);
  ok('docs/evidence/t1/a.gif', gif(2)); bad('docs/evidence/t1/a.gif', Buffer.concat([gif(), Buffer.from('x')]), /after trailer/); bad('docs/evidence/t1/a.gif', gif(40), /animation not small/);
  bad('docs/evidence/t1/a.webp', Buffer.concat([webp(), Buffer.from('x')]), /RIFF size/); bad('docs/evidence/t1/a.webp', webp('EXIF'), /not allowed/); bad('docs/evidence/t1/a.webp', webp('XMP '), /not allowed/);
  bad('docs/evidence/t1/a.ico', Buffer.concat([ico(), Buffer.from('x')]), /after the last image/); bad('docs/evidence/t1/a.woff', woff(3), /trailing data/); bad('docs/evidence/t1/a.ttf', ttf([0x74, 0x74, 0x63, 0x66]), /sfnt header/); bad('docs/evidence/t1/a.ttf', ttf([0, 1, 0, 0], 40), /after the last table/);
  bad('docs/evidence/t1/a.pdf', Buffer.concat([pdf(), Buffer.from('MZ junk')]), /EOF/); bad('docs/evidence/t1/a.pdf', Buffer.concat([pdf(), zip([['a', Buffer.from('x')]])]), /EOF|ZIP/);
});
test('refused: PDF with active or embedded content, obfuscated names, encryption, unknown filters', () => {
  for (const x of ['/OpenAction << /S /JavaScript /JS (app.alert(1)) >>', '/JS (x)', '/JavaScript 3 0 R', '/AA << >>', '/Launch << /F (cmd.exe) >>', '/EmbeddedFile 4 0 R', '/RichMedia 5 0 R', '/XFA 6 0 R', '/Encrypt 7 0 R', '/Names << /EmbeddedFiles 8 0 R >>']) bad('docs/evidence/t1/a.pdf', pdf(x), /PDF: active or embedded/);
  bad('docs/evidence/t1/a.pdf', pdf('/Java#53cript 1'), /obfuscated/); bad('docs/evidence/t1/a.pdf', pdf('/Filter /ASCIIHexDecode'), /filter not allowed/);
  const hidden = Buffer.from(`%PDF-1.5\n4 0 obj\n<< /Filter /FlateDecode /Type /ObjStm >>\nstream\n`); const body = zlib.deflateSync(Buffer.from('<< /S /JavaScript /JS (x) >>'));
  bad('docs/evidence/t1/a.pdf', Buffer.concat([hidden, body, Buffer.from('\nendstream\nendobj\n%%EOF\n')]), /PDF: active or embedded/);
  bad('docs/evidence/t1/a.pdf', pdf('/Producer (ghp_' + 'b'.repeat(36) + ')'), /credential/);
});
test('refused: SVG with script, handlers, foreignObject, DOCTYPE/entities, external references', () => {
  for (const [s, re] of [[svg('<script>alert(1)</script>'), /active element/], [svg('<foreignObject><div/></foreignObject>'), /active element/], [svg('', 'onload="x()"'), /event handler/], [svg('<a href="javascript:alert(1)"><rect/></a>'), /script URL|external or non-image/],
    [Buffer.from('<?xml version="1.0"?><!DOCTYPE svg [<!ENTITY x SYSTEM "file:///etc/passwd">]><svg xmlns="http://www.w3.org/2000/svg">&x;</svg>'), /DOCTYPE/], [svg('<image href="http://evil.example/a.png"/>'), /external or non-image/], [svg('<rect style="fill:url(http://e/x)"/>'), /url/],
    [svg('<animate attributeName="href" to="x"/>'), /active element/], [svg('<style>@import "x.css";</style>'), /external stylesheet/], [svg('<text>&#106;avascript</text>'), /entity or character/], [Buffer.from('<html/>'), /not an SVG/], [svg('<text>ghp_' + 'c'.repeat(36) + '</text>'), /credential/]]) bad('docs/evidence/t1/a.svg', s, re);
});
test('refused: OOXML macro-enabled, vbaProject, ActiveX, OLE, external targets, executables, nested archives, bombs, tampered ZIP structure', () => {
  bad('docs/evidence/t1/a.docm', docx(), /file type not allowed/); bad('docs/evidence/t1/a.xlsm', docx(), /file type not allowed/); bad('docs/evidence/t1/a.pptm', docx(), /file type not allowed/);
  bad('docs/evidence/t1/a.docx', docx([['word/vbaProject.bin', Buffer.from('x')]]), /forbidden part/); bad('docs/evidence/t1/a.docx', docx([['word/activeX/activeX1.xml', Buffer.from('<a/>')]]), /forbidden part/);
  bad('docs/evidence/t1/a.docx', docx([['word/embeddings/oleObject1.bin', Buffer.from('x')]]), /forbidden part/); bad('docs/evidence/t1/a.docx', docx([['word/media/x.exe', Buffer.from('x')]]), /forbidden part/);
  bad('docs/evidence/t1/a.docx', docx([['word/media/x.dat', Buffer.from([0x4d, 0x5a, 0, 0])]]), /PE\/DOS/); bad('docs/evidence/t1/a.docx', docx([['word/media/x.dat', zip([['a', Buffer.from('x')]])]]), /nested archive/);
  bad('docs/evidence/t1/a.docx', docx([], RELS('<Relationship Id="x" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/attachedTemplate" Target="https://e.example/m.dotm" TargetMode="External"/>')), /external relationship|relationship type/);
  bad('docs/evidence/t1/a.docx', docx([], RELS('<Relationship Id="x" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink" Target="http://e.example/" TargetMode="External"/>')), /external relationship|relationship type/);
  bad('docs/evidence/t1/a.docx', docx([], RELS('<Relationship Id="x" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/oleObject" Target="file:///c:/x" TargetMode="External"/>')), /external relationship|relationship type/);
  bad('docs/evidence/t1/a.docx', zip([['[Content_Types].xml', Buffer.from(CT.toString().replace('main+xml', 'macroEnabled.main+xml'))], ['word/document.xml', Buffer.from('<d/>')]]), /macro/);
  bad('docs/evidence/t1/a.docx', zip([['[Content_Types].xml', Buffer.from('<!DOCTYPE x [<!ENTITY a "b">]><Types/>')], ['word/document.xml', Buffer.from('<d/>')]]), /DOCTYPE/);
  bad('docs/evidence/t1/a.docx', zip([['[Content_Types].xml', CT], ['word/../../evil.xml', Buffer.from('x')], ['word/document.xml', Buffer.from('<d/>')]]), /unsafe entry name/); bad('docs/evidence/t1/a.docx', zip([['[Content_Types].xml', CT], ['/abs.xml', Buffer.from('x')]]), /unsafe entry name/);
  bad('docs/evidence/t1/a.docx', zip([['[Content_Types].xml', CT], ['word/document.xml', Buffer.alloc(30 * 1048576)]]), /ratio|zip bomb/);
  bad('docs/evidence/t1/a.docx', zip([['[Content_Types].xml', CT], ['word/document.xml', Buffer.from('<d/>')], ['word/x.xml', Buffer.from('<d>ghp_' + 'd'.repeat(36) + '</d>')]]), /credential/);
  bad('docs/evidence/t1/a.docx', Buffer.concat([docx(), Buffer.from('trailing')]), /end record|trailing/); bad('docs/evidence/t1/a.docx', Buffer.concat([Buffer.from('junk'), docx()]), /ZIP|magic/);
  bad('docs/evidence/t1/a.docx', docx().subarray(0, 100), /ZIP/); const tam = Buffer.from(docx()); tam[60] ^= 0xff; bad('docs/evidence/t1/a.docx', tam, /CRC|ZIP|inflate|size/);
  bad('docs/evidence/t1/a.docx', zip([['[Content_Types].xml', CT], ['word/document.xml', Buffer.from('<d/>')], ['word/document.xml', Buffer.from('<d/>')]]), /duplicate/);
  const cap = zip(Array.from({ length: 2001 }, (_, i) => [`word/p${i}.xml`, Buffer.from('<a/>'), 0])); bad('docs/evidence/t1/a.docx', cap, /too many entries/);
});
test('refused by path: outside the authorized scope, protected paths, security-sensitive roots, traversal, bad names', () => {
  bad('docs/other/a.png', png(), /outside the package/); bad('README.png', png(), /outside the package/); bad('docs/evidence/t1/a.png', png(), /outside the package/, ['docs/evidence/t2/*']);
  const all = ['*']; for (const p of ['.github/a.png', 'tools/verify/a.png', 'scripts/ops/a.png', 'docs/review-records/a.png', 'docs/owner-requests/a.png', '.claude/a.png', 'src/backend/Hasm.Api/migrations/a.png', 'a/migrations/b.png', 'a/.local-worker/b.png', 'CLAUDE.md.png'.replace('.md.png', '.md')]) { const r = cls(p, png(), all); assert.equal(r.ok, false, p); assert.match(r.reason, /protected|sensitive|unsafe path/, p); }
  bad('docs/evidence/t1/../../.github/a.png', png(), /unsafe path/, all); bad('docs/evidence/t1/a b.png', png(), /unsafe path/, all); bad('/abs/a.png', png(), /unsafe path/, all);
  assert.equal(bp.classify('docs/evidence/t1/a.png', png(), { allowed: ALLOWED }).ok, false);
});
test('size limits per type', () => {
  bad('docs/evidence/t1/a.png', png({ w: 1500, h: 1100, noise: true }), /image size limit of 5 MiB/); bad('docs/evidence/t1/a.svg', svg('<!-- ' + 'x'.repeat(1100000) + ' -->'), /svg size limit/);
  bad('docs/evidence/t1/a.pdf', Buffer.concat([Buffer.from('%PDF-1.4\n% '), Buffer.alloc(10.5 * 1048576, 65), Buffer.from('\n%%EOF\n')]), /pdf size limit of 10 MiB/);
});

// ---- real git through finish.sh
const git = (cwd, ...a) => execFileSync('git', a, { cwd, encoding: 'utf8' }).trim();
function fixture() {
  const t = fs.mkdtempSync(path.join(os.tmpdir(), 'bp-')); const origin = path.join(t, 'origin'); fs.mkdirSync(origin);
  git(origin, 'init', '-q', '-b', 'main'); git(origin, 'config', 'user.email', 'o@example.invalid'); git(origin, 'config', 'user.name', 'o');
  fs.mkdirSync(path.join(origin, 'docs/evidence/t1'), { recursive: true }); fs.writeFileSync(path.join(origin, 'docs/evidence/t1/old.png'), png()); fs.writeFileSync(path.join(origin, 'README.md'), 'x\n');
  git(origin, 'add', '.'); git(origin, 'commit', '-q', '-m', 'init'); git(origin, 'update-ref', 'refs/remotes/origin/main', 'HEAD');
  const root = path.join(t, 'root'); const s = spawnSync('bash', [path.join(KIT, 'setup.sh'), '--task', 'T1', '--origin', origin, '--root', root, '--allowed', 'docs/evidence/t1/*', '--allowed', 'tests/ops/*', '--no-venv'], { encoding: 'utf8', env: { ...process.env, HOME: t } });
  assert.equal(s.status, 0, s.stderr); assert.ok(fs.existsSync(path.join(root, 'kit/binary-policy.js')), 'setup installs the policy module into the kit');
  return { t, root, d: path.join(root, 'T1'), transfer: path.join(t, 'transfer') };
}
const put = (d, rel, buf, mode) => { fs.mkdirSync(path.dirname(path.join(d, rel)), { recursive: true }); fs.writeFileSync(path.join(d, rel), buf); if (mode) fs.chmodSync(path.join(d, rel), mode); git(d, 'add', rel); };
const fin = (f) => spawnSync('bash', [path.join(f.root, 'kit/finish.sh'), '--dir', f.d, '--transfer', f.transfer], { encoding: 'utf8' });
const commit = (d) => git(d, 'commit', '-q', '-m', 'work');
function run(mutate, expectOk, re) { const f = fixture(); mutate(f.d, f); commit(f.d); const r = fin(f); if (expectOk) assert.equal(r.status, 0, r.stderr); else { assert.equal(r.status, 1, r.stdout + r.stderr); assert.match(r.stderr, re); assert.ok(!fs.existsSync(f.transfer) || !fs.readdirSync(f.transfer).length, 'nothing exported'); } return r; }

test('finish: the six LW-M12-style PNGs plus text and an allowed modification are exported', () => {
  const r = run((d) => { for (let i = 1; i <= 6; i++) put(d, `docs/evidence/t1/M-A/P4/png/s${i}.png`, png({ w: 320, h: 200, noise: true })); put(d, 'tests/ops/a.test.js', 'ok\n'); put(d, 'docs/evidence/t1/old.png', png({ w: 9, h: 9 })); }, true);
  assert.match(r.stdout, /EXPORTED bundle=/);
});
for (const [name, mutate, re] of [
  ['binary outside the authorized scope', (d) => put(d, 'README.png', png()), /outside the allowed list|outside the package/],
  ['binary in a protected path', (d) => put(d, 'docs/evidence/t1/migrations/a.png', png()), /protected path/],
  ['ELF renamed png', (d) => put(d, 'docs/evidence/t1/a.png', Buffer.concat([Buffer.from([0x7f, 0x45, 0x4c, 0x46]), Buffer.alloc(64)])), /ELF/],
  ['unknown binary type', (d) => put(d, 'docs/evidence/t1/a.bin', Buffer.from([0, 1, 2, 0, 255])), /unknown or disallowed/],
  ['NUL-bearing script', (d) => put(d, 'tests/ops/b.test.js', Buffer.from([0, 1, 2, 0, 255, 0])), /file type not allowed/],
  ['zip archive', (d) => put(d, 'docs/evidence/t1/a.zip', docx()), /file type not allowed/],
  ['macro-enabled office file', (d) => put(d, 'docs/evidence/t1/a.docm', docx()), /file type not allowed/],
  ['docx with vbaProject.bin', (d) => put(d, 'docs/evidence/t1/a.docx', docx([['word/vbaProject.bin', Buffer.from('x')]])), /not yet hardened/],
  ['svg with script (git sees text)', (d) => put(d, 'docs/evidence/t1/a.svg', svg('<script>1</script>')), /not yet hardened/],
  ['executable mode on a png', (d) => put(d, 'docs/evidence/t1/a.png', png(), 0o755), /mode|100755/],
  ['symlink named png', (d) => { fs.mkdirSync(path.join(d, 'docs/evidence/t1'), { recursive: true }); fs.symlinkSync('/etc/passwd', path.join(d, 'docs/evidence/t1/a.png')); git(d, 'add', '.'); }, /symlink/],
  ['truncated png', (d) => put(d, 'docs/evidence/t1/a.png', png().subarray(0, 50)), /PNG/],
  ['png with trailing script', (d) => put(d, 'docs/evidence/t1/a.png', png({ trailing: Buffer.from('#!/bin/sh\n') })), /after IEND/],
  ['credential in a png text chunk', (d) => put(d, 'docs/evidence/t1/a.png', png({ extra: [chunk('tEXt', Buffer.from('k\0ghp_' + 'e'.repeat(36)))] })), /credential/],
  ['oversized png', (d) => put(d, 'docs/evidence/t1/a.png', png({ w: 1500, h: 1100, noise: true })), /size limit/],
  ['201 binary files', (d) => { for (let i = 0; i < 201; i++) put(d, `docs/evidence/t1/m/p${i}.png`, png({ w: 4 + (i % 50), h: 4 + Math.floor(i / 50) })); }, /more than 200/],
  ['aggregate over 64 MiB', (d) => { for (let i = 0; i < 14; i++) put(d, `docs/evidence/t1/m/p${i}.png`, png({ w: 1200, h: 1100, noise: true })); }, /64 MiB|size limit/],
]) test(`finish refuses: ${name}`, () => run(mutate, false, re));
test('finish refuses when the kit has no binary-policy module (fail closed)', () => {
  const f = fixture(); put(f.d, 'tests/ops/a.test.js', 'x\n'); commit(f.d); fs.rmSync(path.join(f.root, 'kit/binary-policy.js')); const r = fin(f); assert.equal(r.status, 1); assert.match(r.stderr, /binary policy module missing/);
});
test('the CLI refuses invalid arguments (exit 2)', () => { assert.equal(spawnSync('node', [path.join(KIT, 'binary-policy.js'), 'check', '--repo', '.'], { encoding: 'utf8' }).status, 2); assert.equal(spawnSync('node', [path.join(KIT, 'binary-policy.js')], { encoding: 'utf8' }).status, 2); });

// ---- owner remediation script (simulated finished workspace; PowerShell/WSL parts are NOT covered here)
const sha256 = (f) => crypto.createHash('sha256').update(fs.readFileSync(f)).digest('hex');
function remediation(env = {}, mutate = () => {}, hashes = null) {
  const f = fixture(); const old = execFileSync('git', ['show', 'origin/main:scripts/ops/local-worker/finish.sh'], { cwd: path.resolve(__dirname, '..', '..', '..'), encoding: 'utf8' });
  fs.writeFileSync(path.join(f.root, 'kit/finish.sh'), old); fs.rmSync(path.join(f.root, 'kit/binary-policy.js'));   // the old kit: blanket refusal, no module
  for (let i = 1; i <= 6; i++) put(f.d, `docs/evidence/t1/png/s${i}.png`, png({ w: 64, h: 48, noise: true })); put(f.d, 'tests/ops/a.test.js', 'ok\n'); commit(f.d);
  const first = git(f.d, 'rev-parse', 'HEAD'); git(f.d, 'branch', 'backup/full'); mutate(f.d);
  assert.equal(fin(f).status, 1, 'the OLD kit refuses the PNGs');
  const H = hashes || [sha256(path.join(KIT, 'finish.sh')), sha256(path.join(KIT, 'binary-policy.js'))]; const before = git(f.d, 'rev-parse', 'HEAD');
  const r = spawnSync('bash', [path.join(KIT, 'kit-refresh-export.sh'), 'a'.repeat(40), H[0], H[1]], { input: '', encoding: 'utf8', env: { ...process.env, HOME: f.t, HASM_ROOT: f.root, TASK: 'T1', HEAD_PREFIX: first.slice(0, 8), BACKUP_BRANCH: 'backup/full', PNG_DIR: 'docs/evidence/t1/png', HASM_KIT_SRC: KIT, ...env }, cwd: f.t });
  assert.equal(git(f.d, 'rev-parse', 'HEAD'), before, 'workspace HEAD never changes'); return { r, f };
}
test('remediation: refreshes the kit with backups, pre-checks pass, exports, lists the accepted PNGs', () => {
  const { r, f } = remediation(); assert.equal(r.status, 0, r.stderr + r.stdout);
  assert.match(r.stdout, /pre-checks ok.*6 PNG/); assert.match(r.stdout, /EXPORTED bundle=\S+ sha256=[0-9a-f]{64}/); assert.equal((r.stdout.match(/ACCEPTED docs\/evidence\/t1\/png\/s\d\.png png \d+/g) || []).length >= 6, true);
  assert.ok(fs.readdirSync(path.join(f.root, 'kit')).some((n) => n.startsWith('finish.sh.bak-'))); assert.equal(sha256(path.join(f.root, 'kit/finish.sh')), sha256(path.join(KIT, 'finish.sh')));
  assert.equal(git(f.d, 'status', '--porcelain'), '');
});
test('remediation refuses: wrong hash, dirty tree, PNGs differing from the preserved branch, HEAD not a descendant, bad arguments', () => {
  let { r } = remediation({}, () => {}, ['0'.repeat(64), '1'.repeat(64)]); assert.equal(r.status, 1); assert.match(r.stderr, /sha256 mismatch/);
  ({ r } = remediation({}, (d) => fs.writeFileSync(path.join(d, 'tests/ops/dirty.js'), 'x'))); assert.equal(r.status, 1); assert.match(r.stderr, /not clean/);
  ({ r } = remediation({}, (d) => { put(d, 'docs/evidence/t1/png/s1.png', png({ w: 9, h: 9 })); commit(d); })); assert.equal(r.status, 1); assert.match(r.stderr, /differs from/);
  ({ r } = remediation({ HEAD_PREFIX: '0123456789' })); assert.equal(r.status, 1); assert.match(r.stderr, /not in the workspace/);
  assert.equal(spawnSync('bash', [path.join(KIT, 'kit-refresh-export.sh'), 'x', 'y', 'z'], { encoding: 'utf8' }).status, 2);
});

// ---- findings of the independent review (H2 H3 H4 M1 M2 M3 M5 and the lows)
test('PNG: benign ancillary chunks of screenshot tools are accepted; every decoded text chunk is credential-scanned; data after zlib ends is refused', () => {
  const rawProf = Buffer.alloc(200, 1); rawProf.write('acsp', 36, 'latin1'); const prof = zlib.deflateSync(rawProf); const ok1 = png({ extra: [chunk('sRGB', Buffer.from([0])), chunk('gAMA', Buffer.alloc(4)), chunk('cHRM', Buffer.alloc(32)), chunk('pHYs', Buffer.alloc(9)), chunk('tIME', Buffer.alloc(7)), chunk('sBIT', Buffer.from([8, 8, 8, 8])),
    chunk('eXIf', Buffer.from([0x49, 0x49, 0x2a, 0, 8, 0, 0, 0])), chunk('iCCP', Buffer.concat([Buffer.from('sRGB profile\0\0'), prof])), chunk('tEXt', Buffer.from('Comment\0hello')), chunk('zTXt', Buffer.concat([Buffer.from('Title\0\0'), zlib.deflateSync(Buffer.from('hi'))])), chunk('iTXt', Buffer.from('Author\0\0\0\0\0Jane'))] });
  ok('docs/evidence/t1/ok.png', ok1);
  bad('docs/evidence/t1/a.png', png({ extra: [chunk('zTXt', Buffer.concat([Buffer.from('Title\0\0'), zlib.deflateSync(Buffer.from('ghp_' + 'f'.repeat(36)))]))] }), /credential/);
  bad('docs/evidence/t1/a.png', png({ extra: [chunk('iTXt', Buffer.concat([Buffer.from([0x4b, 0, 1, 0, 0, 0]), zlib.deflateSync(Buffer.from('AKIA' + 'A'.repeat(16)))]))] }), /credential/);
  bad('docs/evidence/t1/a.png', png({ extra: [chunk('iCCP', Buffer.concat([Buffer.from('p\0\0'), zlib.deflateSync(Buffer.alloc(200)), Buffer.from('MZ-hidden')]))] }), /after the end of the zlib/);
  bad('docs/evidence/t1/a.png', png({ extra: Array.from({ length: 17 }, () => chunk('tEXt', Buffer.from('k\0v'))) }), /over the cap/); bad('docs/evidence/t1/a.png', png({ extra: [chunk('eXIf', Buffer.alloc(70000, 0x49))] }), /eXIf/);
  const ihdr = Buffer.concat([u32(4), u32(4), Buffer.from([8, 6, 0, 0, 0])]); const idat = Buffer.concat([zlib.deflateSync(Buffer.alloc(4 * 17)), Buffer.from('#!/bin/sh\n')]);
  bad('docs/evidence/t1/a.png', Buffer.concat([SIG, chunk('IHDR', ihdr), chunk('IDAT', idat), chunk('IEND', Buffer.alloc(0))]), /after the end of the zlib/);
});
test('PDF: hidden JavaScript behind filter chains, predictors, undecodable streams, hex-escaped names; real repository PDFs are accepted', () => {
  const stream = (dict, data) => Buffer.concat([Buffer.from(`%PDF-1.5\n4 0 obj\n<< ${dict} /Length ${data.length} >>\nstream\n`), data, Buffer.from('\nendstream\nendobj\n%%EOF\n')]);
  const js = Buffer.from('<< /S /JavaScript /JS (x) >>'); const f1 = zlib.deflateSync(js);
  bad('docs/evidence/t1/a.pdf', stream('/Type /ObjStm /Filter [/FlateDecode /FlateDecode]', zlib.deflateSync(f1)), /PDF: active or embedded/);
  bad('docs/evidence/t1/a.pdf', stream('/Type /ObjStm /Filter /FlateDecode /DecodeParms << /Predictor 12 /Columns 4 >>', f1), /predictor/);
  bad('docs/evidence/t1/a.pdf', stream('/Type /ObjStm /Filter /FlateDecode', Buffer.from('this is not zlib JS')), /cannot be decoded/);
  bad('docs/evidence/t1/a.pdf', stream('/Type /ObjStm /Filter [/FlateDecode /FlateDecode /FlateDecode /FlateDecode]', f1), /too deep/);
  bad('docs/evidence/t1/a.pdf', stream('/Filter /LZWDecode', Buffer.from('x')), /filter not allowed/); bad('docs/evidence/t1/a.pdf', stream('/Filter /ASCII85Decode', Buffer.from('x')), /filter not allowed/);
  bad('docs/evidence/t1/a.pdf', pdf('/#4A#53 (x)'), /obfuscated/); bad('docs/evidence/t1/a.pdf', stream('/Type /ObjStm /Filter /FlateDecode', zlib.deflateSync(Buffer.from('<< /Open#41ction 1 0 R >>'))), /obfuscated/);
  ok('docs/evidence/t1/a.pdf', stream('/Filter /FlateDecode', zlib.deflateSync(Buffer.from('BT /F1 12 Tf (hello) Tj ET'))));
  const repoRoot = path.resolve(__dirname, '..', '..', '..'); const pdfs = execFileSync('git', ['ls-files', '*.pdf'], { cwd: repoRoot, encoding: 'utf8' }).split('\n').filter(Boolean); assert.ok(pdfs.length >= 3, 'the repository PDFs exist');
  for (const f of pdfs) ok('docs/evidence/t1/real.pdf', fs.readFileSync(path.join(repoRoot, f)));
});
test('OOXML: character-reference bypass of TargetMode, bad TargetMode, dangerous relationship types, DDE fields and formulas, case-duplicate names, connections', () => {
  const rel = (attrs) => RELS(`<Relationship Id="x" ${attrs}/>`); const T = 'http://schemas.openxmlformats.org/officeDocument/2006/relationships/';
  bad('docs/evidence/t1/a.docx', docx([], rel(`Type="${T}oleObject" Target="file:///c:/x" TargetMode="&#69;xternal"`)), /relationship type/);
  bad('docs/evidence/t1/a.docx', docx([], rel(`Type="${T}hyperlink" Target="http://e.example/" TargetMode="&#69;xternal"`)), /external relationship/);
  bad('docs/evidence/t1/a.docx', docx([], rel(`Type="${T}hyperlink" Target="https://e.example/" TargetMode="&#x45;xternal"`)).length ? docx([], rel(`Type="${T}hyperlink" Target="https://e.example/" TargetMode="Bogus"`)) : null, /neither Internal nor External/);
  bad('docs/evidence/t1/a.docx', docx([], rel(`Type="${T}attachedTemplate" Target="a.dotm" TargetMode="Internal"`)), /relationship type/);
  for (const ty of ['externalLink', 'oleObject', 'package', 'vbaProject']) bad('docs/evidence/t1/a.docx', docx([], rel(`Type="${T}${ty}" Target="a" TargetMode="Internal"`)), /relationship type|macro-enabled/);
  bad('docs/evidence/t1/a.docx', docx([], rel(`Type="${T}hyperlink" Target="x" TargetMode="External" Foo="&gt;"`)), /external relationship/);
  ok('docs/evidence/t1/a.docx', docx([], rel(`Type="${T}hyperlink" Target="https://example.org/a?b=1&amp;c=2" TargetMode="External"`)));
  const fld = (x) => Buffer.from(`<w:document xmlns:w="x"><w:body><w:p>${x}</w:p></w:body></w:document>`);
  bad('docs/evidence/t1/a.docx', docx([], RELS(), 'word/document.xml').length ? zip([['[Content_Types].xml', CT], ['word/document.xml', fld('<w:r><w:instrText> DDEAUTO c:\\\\windows\\\\system32\\\\cmd.exe "/k calc.exe" </w:instrText></w:r>')]]) : null, /dangerous field/);
  bad('docs/evidence/t1/a.docx', zip([['[Content_Types].xml', CT], ['word/document.xml', fld('<w:r><w:instrText>DD</w:instrText></w:r><w:r><w:instrText>E cmd</w:instrText></w:r>')]]), /dangerous field/);
  bad('docs/evidence/t1/a.docx', zip([['[Content_Types].xml', CT], ['word/document.xml', fld('<w:fldSimple w:instr=" INCLUDETEXT &quot;c:/x&quot; "/>')]]), /dangerous field/);
  ok('docs/evidence/t1/a.docx', zip([['[Content_Types].xml', CT], ['word/document.xml', fld('<w:r><w:instrText> HYPERLINK "https://example.org" </w:instrText></w:r>')]]));
  bad('docs/evidence/t1/a.xlsx', zip([['[Content_Types].xml', CT], ['xl/workbook.xml', Buffer.from('<workbook/>')], ['xl/worksheets/s.xml', Buffer.from("<worksheet><f>cmd|'/c calc'!A1</f></worksheet>")]]), /DDE-style/);
  bad('docs/evidence/t1/a.xlsx', zip([['[Content_Types].xml', CT], ['xl/workbook.xml', Buffer.from('<workbook/>')], ['xl/connections.xml', Buffer.from('<connections/>')]]), /forbidden part/);
  bad('docs/evidence/t1/a.xlsx', zip([['[Content_Types].xml', CT], ['xl/workbook.xml', Buffer.from('<workbook/>')], ['xl/worksheets/s.xml', Buffer.from('<worksheet><ddeLink/></worksheet>')]]), /external data link/);
  bad('docs/evidence/t1/a.docx', zip([['[Content_Types].xml', CT], ['word/document.xml', Buffer.from('<d/>')], ['Word/Document.xml', Buffer.from('<d/>')]]), /duplicate/);
});
test('SVG: namespaced script elements, namespaced handlers and href attributes', () => {
  bad('docs/evidence/t1/a.svg', Buffer.from('<svg xmlns="http://www.w3.org/2000/svg" xmlns:s="http://www.w3.org/2000/svg"><s:script>alert(1)</s:script></svg>'), /active element/);
  bad('docs/evidence/t1/a.svg', Buffer.from('<svg xmlns="http://www.w3.org/2000/svg" xmlns:h="x"><h:ScRiPt>1</h:ScRiPt></svg>'), /active element/);
  bad('docs/evidence/t1/a.svg', Buffer.from('<svg xmlns="http://www.w3.org/2000/svg" xmlns:h="x"><rect h:onclick="x()"/></svg>'), /event handler/);
  bad('docs/evidence/t1/a.svg', Buffer.from('<svg xmlns="http://www.w3.org/2000/svg" xmlns:q="http://www.w3.org/1999/xlink"><use q:href="http://e.example/a.svg#x"/></svg>'), /external or non-image/);
  bad('docs/evidence/t1/a.svg', Buffer.from('<svg xmlns="http://www.w3.org/2000/svg"><iframe src="x"/></svg>'), /active element/); bad('docs/evidence/t1/a.svg', Buffer.from('<svg xmlns="http://www.w3.org/2000/svg">< script >1</ script ></svg>'), /active element/);
});
test('path: Windows device names and trailing dots are refused', () => { bad('docs/evidence/t1/CON.png', png(), /Windows device/); bad('docs/evidence/t1/aux.txt.png', png(), /Windows device/); bad('docs/evidence/t1/nul/a.png', png(), /Windows device/); bad('docs/evidence/t1/a.png.', png(), /Windows device|unknown|lower/); });
test('finish through git: .gitattributes cannot hide an executable; an added-then-removed ELF in an intermediate commit is refused; DDE document refused', () => {
  const ELF = Buffer.concat([Buffer.from([0x7f, 0x45, 0x4c, 0x46, 2, 1, 1, 0]), Buffer.alloc(200, 0x41)]);
  run((d) => { put(d, 'docs/evidence/t1/.gitattributes', '* diff\n'); put(d, 'docs/evidence/t1/tool', ELF); }, false, /gitattributes|unknown or disallowed|ELF/);
  run((d) => { put(d, 'docs/evidence/t1/tool', ELF); }, false, /unknown or disallowed|ELF/);
  run((d) => { put(d, 'docs/evidence/t1/tool', Buffer.from('#!/bin/sh\necho ok\n')); }, true);   // an ordinary text script is not a binary file
  const f = fixture(); put(f.d, 'docs/evidence/t1/x.bin', ELF); commit(f.d); git(f.d, 'rm', '-q', 'docs/evidence/t1/x.bin'); put(f.d, 'tests/ops/a.test.js', 'ok\n'); commit(f.d);
  const r = fin(f); assert.equal(r.status, 1, r.stderr); assert.match(r.stderr, /x\.bin/); assert.ok(!fs.existsSync(f.transfer) || !fs.readdirSync(f.transfer).length);
  const f2 = fixture(); put(f2.d, 'docs/evidence/t1/tool.png', png()); commit(f2.d); git(f2.d, 'rm', '-q', 'docs/evidence/t1/tool.png'); put(f2.d, 'docs/evidence/t1/tool.png', png({ w: 5, h: 5 })); commit(f2.d); assert.equal(fin(f2).status, 0);   // valid PNGs removed then restored are fine
});
test('report mode lists every file with the exact reason', () => {
  const f = fixture(); put(f.d, 'docs/evidence/t1/ok.png', png()); put(f.d, 'docs/evidence/t1/bad.png', png({ badCrc: true })); commit(f.d);
  const base = fs.readFileSync(path.join(f.root, 'kit/tasks/T1.base'), 'utf8').trim();
  const r = spawnSync('node', [path.join(KIT, 'binary-policy.js'), 'report', '--repo', f.d, '--base', base, '--head', git(f.d, 'rev-parse', 'HEAD'), '--allowed', path.join(f.root, 'kit/tasks/T1.allowed'), '--protected', PROTECTED], { encoding: 'utf8' });
  assert.equal(r.status, 0); assert.match(r.stdout, /OK +docs\/evidence\/t1\/ok\.png png/); assert.match(r.stdout, /REFUSED docs\/evidence\/t1\/bad\.png: PNG: bad chunk CRC \(chunk IHDR #0\)/);
});
test('remediation: files arrive on stdin (no curl/network in WSL); the PNG count is exact; a refusal prints the per-file report', () => {
  const f = fixture(); const old = execFileSync('git', ['show', 'origin/main:scripts/ops/local-worker/finish.sh'], { cwd: path.resolve(__dirname, '..', '..', '..'), encoding: 'utf8' }); fs.writeFileSync(path.join(f.root, 'kit/finish.sh'), old);
  for (let i = 1; i <= 6; i++) put(f.d, `docs/evidence/t1/png/s${i}.png`, png({ w: 30, h: 30, noise: true })); commit(f.d); const first = git(f.d, 'rev-parse', 'HEAD'); git(f.d, 'branch', 'backup/full');
  const b = (n) => `${n} ${fs.readFileSync(path.join(KIT, n)).toString('base64')}`; const payload = `${b('finish.sh')}\r\n${b('binary-policy.js')}\r\n`;
  const env = { ...process.env, HOME: f.t, HASM_ROOT: f.root, TASK: 'T1', HEAD_PREFIX: first.slice(0, 8), BACKUP_BRANCH: 'backup/full', PNG_DIR: 'docs/evidence/t1/png' };
  const args = [path.join(KIT, 'kit-refresh-export.sh'), 'a'.repeat(40), sha256(path.join(KIT, 'finish.sh')), sha256(path.join(KIT, 'binary-policy.js'))];
  let r = spawnSync('bash', args, { encoding: 'utf8', env: { ...env, EXPECT_PNG: '5' }, input: payload }); assert.equal(r.status, 1); assert.match(r.stderr, /expected exactly 5 PNG files/);
  r = spawnSync('bash', args, { encoding: 'utf8', env, input: payload }); assert.equal(r.status, 0, r.stderr + r.stdout); assert.match(r.stdout, /EXPORTED bundle=/); assert.match(r.stdout, /ACCEPTED docs\/evidence\/t1\/png\/s1\.png png/);
  const g = fixture(); fs.writeFileSync(path.join(g.root, 'kit/finish.sh'), old); put(g.d, 'docs/evidence/t1/png/s1.png', png()); commit(g.d); const fs1 = git(g.d, 'rev-parse', 'HEAD'); git(g.d, 'branch', 'backup/full'); put(g.d, 'docs/evidence/t1/png/s2.png', png({ badCrc: true })); commit(g.d); git(g.d, 'branch', '-f', 'backup/full');
  r = spawnSync('bash', args, { encoding: 'utf8', env: { ...env, HOME: g.t, HASM_ROOT: g.root, HEAD_PREFIX: fs1.slice(0, 8), EXPECT_PNG: '2' }, input: payload }); assert.equal(r.status, 1); assert.match(r.stderr + r.stdout, /per-file policy report/); assert.match(r.stdout, /REFUSED docs\/evidence\/t1\/png\/s2\.png: PNG: bad chunk CRC/);
});

// ---- second review: N1 whole-blob classification, staged rollout, cheap lows
const ELFX = Buffer.concat([Buffer.from([0x7f, 0x45, 0x4c, 0x46, 2, 1, 1, 0]), Buffer.alloc(300, 0x41)]);
test('staged rollout: ENABLED_TYPES is pinned; pdf, ooxml and svg are refused fail closed with the staged reason, even when the content is perfectly valid', () => {
  assert.deepEqual([...bp.ENABLED_TYPES], ['png', 'jpeg', 'gif', 'webp', 'ico', 'woff', 'woff2', 'sfnt']); assert.ok(Object.isFrozen(bp.ENABLED_TYPES));
  assert.match(bp.STAGED_REASON, /allowed in principle by owner decision 2026-12-14 but its validator is not yet hardened: refused \(fail closed\)/);
  for (const [p, b] of [['a.pdf', pdf()], ['a.docx', docx()], ['a.xlsx', docx()], ['a.pptx', docx()], ['a.dotx', docx()], ['a.xltx', docx()], ['a.potx', docx()], ['a.svg', svg()]]) { const r = strict(`docs/evidence/t1/${p}`, b); assert.equal(r.ok, false, p); assert.equal(r.reason, bp.STAGED_REASON, p); }
  for (const [p, b] of [['a.png', png()], ['a.jpg', jpeg()], ['a.gif', gif()], ['a.webp', webp()], ['a.ico', ico()], ['a.woff', woff()], ['a.ttf', ttf()], ['a.otf', ttf([0x4f, 0x54, 0x54, 0x4f])]]) { const r = strict(`docs/evidence/t1/${p}`, b); assert.equal(r.ok, true, `${p}: ${r.reason}`); }
});
test('staged rollout: every reviewer bypass of the disabled validators is refused (by the switch, and where cheap by the parser too)', () => {
  const stream = (dict, data) => Buffer.concat([Buffer.from(`%PDF-1.5\n4 0 obj\n<< ${dict} >>\nstream\n`), data, Buffer.from('\nendstream\nendobj\n%%EOF\n')]); const f1 = zlib.deflateSync(Buffer.from('<< /OpenAction << /S /JavaScript /JS (x) >> >>'));
  const T = 'http://schemas.openxmlformats.org/officeDocument/2006/relationships/'; const rel = (a) => docx([], RELS(`<Relationship ${a}/>`));
  const vectors = [['a.pdf', stream('/Filter 5 0 R /Length 1', f1)], ['a.pdf', stream('/F 5 0 R /Length 1', f1)], ['a.pdf', Buffer.from('%PDF-1.5\n4 0 obj\n<< /Length 1 >>%c\nstream\nx\nendstream\n%%EOF\n')], ['a.pdf', stream('/Filter /FlateDecode /DecodeParms 7 0 R /Length 1', f1)],
    ['a.pdf', Buffer.from('%PDF-1.5\n<< /Subtype /FileAttachment /EF << /F 3 0 R >> >>\n%%EOF\n')],
    ['a.docx', rel(`Id="x" Type="${T}attachedTemplate" TargetMode="External" Target="https://evil.example/t.dotm" type="${T}hyperlink"`)], ['a.docx', rel(`Id="x" Type="${T}image" TargetMode="External" targetMode="Internal" Target="\\\\\\\\h\\\\s\\\\i.png"`)],
    ['a.docx', zip([['[Content_Types].xml', CT], ['word/document.xml', Buffer.from(`<w:document xmlns:w="x"><w:fldSimple w:instr='DDEAUTO c:\\windows\\system32\\cmd.exe "/c calc"'/></w:document>`)]])],
    ['a.svg', Buffer.from('<svg xmlns="http://www.w3.org/2000/svg"><style>@\\69mport "https://e/x.css";</style></svg>')], ['a.svg', Buffer.from('<svg xmlns="http://www.w3.org/2000/svg"><rect style="fill:u\\72l(https://e/x)"/></svg>')], ['a.svg', Buffer.from('<svg xmlns="http://www.w3.org/2000/svg"><rect style="background:image-set(\'https://e/x\' 1x)"/></svg>')]];
  for (const [p, b] of vectors) { const r = strict(`docs/evidence/t1/${p}`, b); assert.equal(r.ok, false, p); assert.equal(r.reason, bp.STAGED_REASON); }
});
test('N1: classification looks at the WHOLE blob: an ELF after 8000 text bytes, random no-NUL data and invalid UTF-8 are refused; valid UTF-8 text passes', () => {
  const tail = Buffer.concat([Buffer.alloc(8000, 0x41), ELFX]); const noNul = crypto.randomBytes(4000).map((x) => (x === 0 ? 1 : x));
  run((d) => put(d, 'docs/evidence/t1/notes.txt', tail), false, /notes\.txt/); run((d) => put(d, 'docs/evidence/t1/data.dat', noNul), false, /data\.dat.*unknown or disallowed/);
  run((d) => put(d, 'docs/evidence/t1/latin1.txt', Buffer.from([0x63, 0x61, 0x66, 0xe9, 0x0a])), false, /latin1\.txt/); run((d) => put(d, 'docs/evidence/t1/ctl.txt', Buffer.from('a\x01b\n')), false, /ctl\.txt/);
  run((d) => { put(d, 'docs/evidence/t1/ok.txt', Buffer.from('caf\u00e9 \u0627\u0644\u0639\u0631\u0628\u064a\u0629\ttab\r\nline\n')); put(d, 'tests/ops/a.test.js', 'x\n'); put(d, 'docs/evidence/t1/run.sh', '#!/bin/sh\necho ok\n'); }, true);
  const f = fixture(); put(f.d, 'docs/evidence/t1/notes.txt', tail); commit(f.d); const r = fin(f); assert.equal(r.status, 1); assert.match(r.stderr, /notes\.txt/);
});
test('lows: iCCP needs the acsp signature; GIF comment and plain-text extensions and JPEG COM are capped', () => {
  const noAcsp = zlib.deflateSync(Buffer.alloc(200, 1)); bad('docs/evidence/t1/a.png', png({ extra: [chunk('iCCP', Buffer.concat([Buffer.from('p\0\0'), noAcsp]))] }), /no acsp/);
  const big = Buffer.concat([Buffer.from('GIF89a'), Buffer.from([1, 0, 1, 0, 0, 0, 0, 0x21, 0xfe]), ...Array(5).fill(Buffer.concat([Buffer.from([255]), Buffer.alloc(255, 0x41)])), Buffer.from([0]), Buffer.from([0x2c, 0, 0, 0, 0, 1, 0, 1, 0, 0, 2, 2, 0x44, 1, 0, 0x3b])]);
  bad('docs/evidence/t1/a.gif', big, /over 1 KiB/); bad('docs/evidence/t1/a.gif', Buffer.concat([Buffer.from('GIF89a'), Buffer.from([1, 0, 1, 0, 0, 0, 0, 0x21, 0x01, 0]), Buffer.from([0x2c, 0, 0, 0, 0, 1, 0, 1, 0, 0, 2, 2, 0x44, 1, 0, 0x3b])]), /plain-text/);
  const com = Buffer.concat([Buffer.from([0xff, 0xd8, 0xff, 0xfe, 0x08, 0x00]), Buffer.alloc(2046, 0x41), jpeg().subarray(3)]); bad('docs/evidence/t1/a.jpg', com, /COM segment over 1 KiB/);
});
