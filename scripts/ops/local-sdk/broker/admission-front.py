#!/usr/bin/env python3
"""Unprivileged admission listener (Unix domain socket). Runs as the unprivileged broker user, never as root.

For every connection: (1) the kernel-provided peer credentials (SO_PEERCRED) must name an uid of the root-owned allow-list, otherwise the connection is dropped without
reading anything; (2) a per-uid rate limit; (3) at most max_request_bytes are read (one JSON line); (4) the request is handed to admission.js as a child process
(argv array, NO shell, scrubbed environment, request on stdin); (5) the one-line answer is returned. No request field is ever executed or interpolated.
Usage: admission-front.py --config <broker.json> [--once]
"""
import json, os, re, socket, stat, struct, subprocess, sys, threading, time

def load(path):
    with open(path, 'rb') as f:
        c = json.load(f)
    ad = c.get('admission') or {}
    return c, ad

def serve(cfg_path, once=False, ready=None, stop=None):
    c, ad = load(cfg_path)
    path = ad.get('socket_path')
    if not path or not os.path.isabs(path):
        raise SystemExit('admission.socket_path is not configured')
    allowed = set(ad.get('allowed_uids') or [])
    if 0 in allowed:
        raise SystemExit('refusing an allow-list that contains root')
    max_bytes = int(ad.get('max_request_bytes', 4096)); rate = int(ad.get('rate_per_minute', 60)); tmo = int(ad.get('handler_timeout_s', 120)); maxc = int(ad.get('max_concurrent', 4))
    d = os.path.dirname(path)
    os.makedirs(d, mode=0o750, exist_ok=True)
    if ad.get('socket_group'):
        import grp
        os.chown(d, -1, grp.getgrnam(ad['socket_group']).gr_gid)       # the allowed workers reach the socket through the group only (dir 0750, socket 0660)
    st = os.lstat(d)
    if not stat.S_ISDIR(st.st_mode) or st.st_uid != os.getuid() or (st.st_mode & 0o022):
        raise SystemExit('socket directory must be a plain directory owned by the broker user and not group/other writable')
    try:
        ls = os.lstat(path)
        if not stat.S_ISSOCK(ls.st_mode) or ls.st_uid != os.getuid():
            raise SystemExit('refusing to replace a non-socket or foreign file at the socket path')
        os.unlink(path)
    except FileNotFoundError:
        pass
    s = socket.socket(socket.AF_UNIX, socket.SOCK_STREAM)
    old = os.umask(0o117)
    try:
        s.bind(path)
    finally:
        os.umask(old)
    os.chmod(path, 0o660)
    if ad.get('socket_group'):
        import grp
        os.chown(path, -1, grp.getgrnam(ad['socket_group']).gr_gid)
    s.listen(16)
    s.settimeout(0.5)
    handler = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'admission.js')
    node = os.environ.get('HASM_NODE', 'node')
    hsenv = os.environ.get('HASM_SDK_ENV', '')
    if re.search(r'/opt/hasm-sdk/releases/[0-9a-f]{16}/scripts/ops/local-sdk(/|$)', os.path.abspath(__file__)): hsenv = 'production'   # an installed release ignores a test environment
    env = {'PATH': '/usr/bin:/bin:/usr/local/bin', 'HASM_SDK_ENV': hsenv}
    hits = {}
    lock = threading.Lock()
    sem = threading.Semaphore(maxc); busy_sem = threading.Semaphore(32)

    def reply(conn, obj, drain=True):
        try:
            conn.settimeout(2)
            conn.sendall((json.dumps(obj) + '\n').encode())
            conn.shutdown(socket.SHUT_WR)                      # the client reads the answer even if it is still writing; a refused oversized request is drained, never executed
            drained = 0; t_end = time.time() + 2
            while drain and drained < (1 << 20) and time.time() < t_end:
                chunk = conn.recv(65536)
                if not chunk:
                    break
                drained += len(chunk)
        except OSError:
            pass

    def one(conn):
        try:
            deadline = time.time() + 5                         # total per-connection deadline: a half-open or slow-loris client frees its slot
            conn.settimeout(2)
            pid, uid, gid = struct.unpack('3i', conn.getsockopt(socket.SOL_SOCKET, socket.SO_PEERCRED, struct.calcsize('3i')))
            if uid not in allowed:                                   # PEER-UID CHECK (mutation-checked)
                return
            buf = b''
            while b'\n' not in buf and len(buf) <= max_bytes:
                if time.time() > deadline: raise TimeoutError('request deadline')
                chunk = conn.recv(min(4096, max_bytes + 1 - len(buf)))
                if not chunk:
                    break
                buf += chunk
            if len(buf) > max_bytes:
                reply(conn, {'ok': False, 'error': 'REQUEST_TOO_LARGE', 'code': 17}); return
            now = time.time()
            with lock:
                q = [t for t in hits.get(uid, []) if now - t < 60]
                if len(q) >= rate:
                    hits[uid] = q
                    reply(conn, {'ok': False, 'error': 'RATE_LIMITED', 'code': 17}); return
                q.append(now); hits[uid] = q
            line = buf.split(b'\n', 1)[0]
            try:
                r = subprocess.run([node, handler, '--config', cfg_path, '--peer-uid', str(uid)], input=line.decode('utf-8', 'strict'), capture_output=True, text=True, timeout=tmo, env=env, shell=False)
                out = r.stdout.strip().split('\n')[-1] if r.stdout.strip() else ''
                json.loads(out)
                conn.sendall((out[:65536] + '\n').encode())
            except subprocess.TimeoutExpired:
                reply(conn, {'ok': False, 'error': 'HANDLER_TIMEOUT', 'code': 3})
            except Exception as e:
                sys.stderr.write('admission: handler failed: %s\n' % type(e).__name__)
                reply(conn, {'ok': False, 'error': 'HANDLER_FAILED', 'code': 3})
        except Exception as e:
            sys.stderr.write('admission: connection failed: %s\n' % type(e).__name__)
        finally:
            try: conn.close()
            except OSError: pass
            sem.release()

    if ready: ready.set()
    handled = 0
    while not (stop and stop.is_set()):
        try:
            conn, _ = s.accept()
        except socket.timeout:
            continue
        if not sem.acquire(blocking=False):
            # BUSY is answered by a short-lived helper thread (bounded: 2 s, at most 32 at once; beyond that the connection is simply closed): the accept loop never waits for a client
            if busy_sem.acquire(blocking=False):
                def busy_reply(c=conn):
                    try: reply(c, {'ok': False, 'error': 'BUSY', 'code': 17})
                    finally:
                        try: c.close()
                        except OSError: pass
                        busy_sem.release()
                threading.Thread(target=busy_reply, daemon=True).start()
            else: conn.close()
            continue
        t = threading.Thread(target=one, args=(conn,), daemon=True); t.start()
        handled += 1
        if once:
            t.join(); break
    s.close()
    try: os.unlink(path)
    except OSError: pass

if __name__ == '__main__':
    a = sys.argv[1:]
    if '--config' not in a:
        raise SystemExit('usage: admission-front.py --config <broker.json> [--once]')
    serve(a[a.index('--config') + 1], once='--once' in a)
