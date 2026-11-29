// Minimal HTTPS static server for the production bundle (SPA fallback to index.html). It serves the files of the real `vite build`; nothing is mocked or rewritten.
// HTTPS is required: the session cookie is `Secure` + `__Host-`, and SameSite=Strict is evaluated per scheme, so the page and the API must both be https.
import { createServer } from "node:https";
import { createReadStream, existsSync, readFileSync, statSync } from "node:fs";
import { extname, join, normalize, resolve, sep } from "node:path";

const TYPES = { ".html": "text/html; charset=utf-8", ".js": "text/javascript; charset=utf-8", ".css": "text/css; charset=utf-8", ".svg": "image/svg+xml", ".png": "image/png", ".ico": "image/x-icon", ".json": "application/json", ".woff2": "font/woff2", ".map": "application/json" };

export function startStaticServer({ root, port, host, keyFile, certFile }) {
  const base = resolve(root);
  const server = createServer({ key: readFileSync(keyFile), cert: readFileSync(certFile) }, (req, res) => {
    const url = new URL(req.url ?? "/", "https://x");
    let file = resolve(join(base, normalize(decodeURIComponent(url.pathname))));
    if (file !== base && !file.startsWith(base + sep)) { res.writeHead(403).end(); return; }
    if (!existsSync(file) || statSync(file).isDirectory()) file = join(base, "index.html");
    res.writeHead(200, { "content-type": TYPES[extname(file)] ?? "application/octet-stream", "cache-control": "no-store", "x-content-type-options": "nosniff" });
    createReadStream(file).pipe(res);
  });
  return new Promise((ok, fail) => { server.once("error", fail); server.listen(port, host, () => ok(server)); });
}
