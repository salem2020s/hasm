'use strict';
// Minimal-root sandbox of every unprivileged step (review NEW2-M2). An ALLOW-LIST design like bubblewrap, not a deny-list of paths: in a new mount + PID (+ net) namespace root builds a
// tmpfs root that contains ONLY: read-only /usr (and /bin /sbin /lib /lib64 as bind or symlink), a generated minimal /etc (passwd, group, nsswitch.conf, hosts, ld.so.cache,
// os-release, ssl certs), a minimal /dev (tmpfs with null zero full random urandom tty bind-mounted from the host and the /proc/self/fd links), a fresh /proc for the PID namespace,
// a private size-limited /tmp, and the explicitly listed step paths (rw / ro). It pivots into that root and detaches the old root. NOTHING else exists: no /mnt, /run, /init, /sys,
// /home, /var, no 9p/drvfs/virtiofs/fuse mount, no binfmt_misc mount, no interop socket, no /dev/dxg or vsock device nodes.
// Then, AS the unprivileged uid and under a seccomp-bpf filter (seccomp-exec.py: AF_VSOCK and every socket family except UNIX/INET/INET6/NETLINK, ptrace, mount, unshare, keyctl, bpf,
// perf_event_open, userfaultfd, open_by_handle_at, kexec, modules... fail with EPERM), the SELF-CHECK verifies the root by allow-list (mountinfo, paths, /dev, env, executables,
// AF_VSOCK) and the step is refused with exit 97 if anything is off. Both scripts are CONSTANTS of the root-owned release; worker input only arrives as positional arguments.
// Wall clock (review NEW2-L1): the script ends in `timeout -s KILL <s>` as the namespace init; when it expires (or the step ends) init exits and the kernel kills the whole PID namespace. A parent-death signal
// would not do: the kernel clears it when setpriv changes the uid.
// Honest residual: a binfmt_misc handler registered with the F flag (WSLInterop) cannot be hidden by a mount namespace; the defence is that the interop socket, /init and /run/WSL do not
// exist in this root, the environment is scrubbed and AF_VSOCK is denied; whether that holds on WSL2 is NOT VERIFIED (the owner self-check; wsl.conf [interop] enabled=false is recommended ONLY for a separate worker distro, never for the single kit distro that needs interop).
const fs = require('fs');
const path = require('path');

const SECCOMP_PY = fs.readFileSync(path.join(__dirname, 'seccomp-exec.py'), 'utf8');
const PROBE_PY = fs.readFileSync(path.join(__dirname, 'probe.py'), 'utf8');
// Closes every inherited descriptor above 2 (review R3-L1) and then execs the rest of argv: the launcher of the sandbox and of the root drain start through it, so a directory
// descriptor a caller leaves open can never be used to walk out of the minimal root.
const CLOSE_FDS_PY = 'import os,sys\nos.closerange(3,1<<20)\nos.execv(sys.argv[1],sys.argv[1:])';
const closeFdsArgv = (argv) => ['/usr/bin/python3', '-I', '-c', CLOSE_FDS_PY, ...argv];

const ISOLATION_CHECK = `fail() { echo "isolation check failed: $1" >&2; exit 1; }
# 1. mounts: ONLY the generated expectation list ("/" itself must be tmpfs), none of the host file system types
awk -v expf="/.expect" 'BEGIN { while ((getline l < expf) > 0) ok[l] = 1 }
  { mp = $5; ft = ""; for (i = 6; i <= NF; i++) if ($i == "-") { ft = $(i + 1); break }
    if (mp == "/") { if (ft != "tmpfs") { print "root is " ft; bad = 1 } next }
    if (!(mp in ok)) { print "unexpected mount " mp " (" ft ")"; bad = 1 }
    if (ft ~ /^(9p|drvfs|virtiofs|fuse.*|overlay|binfmt_misc|securityfs|debugfs|tracefs|cgroup2?|sysfs|devpts|mqueue|nfs.*|cifs|smb.*|autofs)$/) { print "forbidden fstype " ft " at " mp; bad = 1 } }
  END { exit bad }' /proc/self/mountinfo >&2 || fail "mount allow-list violated"
# 2. paths of the host that must not exist in this root
for p in /init /run /mnt /sys /media /boot /mnt/c /run/WSL; do if [ -e "$p" ]; then fail "$p exists"; fi; done
# /usr/lib/wsl exists as an (empty) directory on every WSL2 distribution and is NOT refused (review R3-M2): /usr is bound NON-recursively, so a DrvFs or GPU mount beneath it is invisible here
# and any mount that did appear is refused by the mountinfo allow-list above. Only CONTENT is refused: files in the two WSL mountpoint directories mean a host mount leaked in.
for p in /usr/lib/wsl/lib /usr/lib/wsl/drivers; do if [ -d "$p" ] && [ -n "$(ls -A "$p" 2>/dev/null)" ]; then fail "$p is not empty"; fi; done
# the root contains NOTHING but the expected mounts, their parent directories and the generated files (no relocated automount, no stray directory)
find / -xdev -mindepth 1 | awk -v expf="/.expect" 'BEGIN { while ((getline l < expf) > 0) { ok[l] = 1; n = split(l, a, "/"); p = ""; for (i = 2; i <= n; i++) { p = p "/" a[i]; anc[p] = 1 } } }
  { if (($0 in ok) || ($0 in anc)) next
    if ($0 ~ "^/etc(/(passwd|group|nsswitch[.]conf|hosts|resolv[.]conf|ld[.]so[.]cache|os-release|lsb-release))?$") next
    if ($0 ~ "^/([.]expect|[.]seccomp[.]py|[.]probe[.]py|bin|sbin|lib|lib64)$") next
    print "unexpected path " $0; bad = 1 }
  END { exit bad }' >&2 || fail "the root holds an unexpected path"
# 3. /dev: only the allow-list
for f in /dev/* /dev/.[!.]*; do b="\${f#/dev/}"; case "$b" in null|zero|full|random|urandom|tty|fd|stdin|stdout|stderr|'*'|'.[!.]*') ;; *) fail "/dev/$b is not allowed" ;; esac; done
# 4. no Windows executable resolves, PATH has no /mnt, no WSL variable
for c in cmd.exe powershell.exe wsl.exe pwsh.exe explorer.exe; do if command -v "$c" >/dev/null 2>&1; then fail "$c resolves"; fi; done
case ":$PATH:" in *:/mnt/*) fail "PATH contains /mnt";; esac
if env | grep -Eq '^(WSL[A-Z_]*|WSLENV)='; then fail "a WSL environment variable is set"; fi
# 5. the seccomp filter and the descriptors, probed AS the unprivileged uid (probe.py): AF_VSOCK, io_uring, clone(CLONE_NEW*), clone3, x32, setns/unshare/mount/ptrace... must all be refused
# (EPERM, clone3 ENOSYS) and no descriptor above 2 may be open; any other outcome, including success, fails
python3 -I /.probe.py >/dev/null || fail "the seccomp probe failed (a denied system call works or a descriptor above 2 is open)"
exit 0`;

const ISOLATE_SH = `set -eu
NR="$1"; uid="$2"; gid="$3"; nproc="$4"; nofile="$5"; fsize="$6"; cpu="$7"; tmpmb="$8"; tsec="$9"; RW="\${10}"; RO="\${11}"; CHECK="\${12}"; SECCOMP="\${13}"; PROBE="\${14}"; DNS="\${15}"; shift 15
umask 022
export PATH=/usr/sbin:/usr/bin:/sbin:/bin
mkdir -p "$NR"
mount --make-rprivate /
mount -t tmpfs -o size=96m,mode=0755,nosuid,nodev tmpfs "$NR"
: > "$NR/.expect"
note() { printf '%s\\n' "$1" >> "$NR/.expect"; }
bind_ro() { mkdir -p "$NR$1"; mount --bind "$1" "$NR$1"; mount -o remount,bind,ro,nosuid,nodev "$NR$1"; note "$1"; }
bind_rw() { mkdir -p "$NR$1"; mount --bind "$1" "$NR$1"; mount -o remount,bind,nosuid,nodev "$NR$1"; note "$1"; }
for d in /usr /bin /sbin /lib /lib64; do
  if [ -L "$d" ]; then ln -s "$(readlink "$d")" "$NR$d"; elif [ -d "$d" ]; then bind_ro "$d"; fi
done
mkdir -p "$NR/etc" "$NR/dev" "$NR/proc" "$NR/tmp" "$NR/.old"
printf 'root:x:0:0:root:/nonexistent:/usr/sbin/nologin\\nworker:x:%s:%s::/nonexistent:/usr/sbin/nologin\\n' "$uid" "$gid" > "$NR/etc/passwd"
printf 'root:x:0:\\nworker:x:%s:\\n' "$gid" > "$NR/etc/group"
printf 'passwd: files\\ngroup: files\\nhosts: files\\n' > "$NR/etc/nsswitch.conf"; printf '127.0.0.1 localhost\\n' > "$NR/etc/hosts"
# DNS (F-05) ONLY for the networked prefetch step (DNS=yes, never for a worker step and never with a private network namespace): glibc must consult DNS and needs the host resolver list.
# A plain read-only COPY of the host /etc/resolv.conf (a regular file, not a bind, not a symlink: nothing of the host is reachable through it). NOT VERIFIED on a real WSL2 restore.
if [ "$DNS" = yes ]; then printf 'passwd: files\\ngroup: files\\nhosts: files dns\\n' > "$NR/etc/nsswitch.conf"; if [ -r /etc/resolv.conf ]; then cat /etc/resolv.conf > "$NR/etc/resolv.conf"; chmod 0644 "$NR/etc/resolv.conf"; fi; fi
for f in /etc/ld.so.cache /etc/os-release /etc/lsb-release; do if [ -f "$f" ]; then cp "$f" "$NR$f"; fi; done
if [ -d /etc/ssl/certs ]; then bind_ro /etc/ssl/certs; fi
if [ -d /etc/alternatives ]; then bind_ro /etc/alternatives; fi      # /usr/bin entries such as awk are symlinks into it
mount -t tmpfs -o size=64k,mode=0755,nosuid tmpfs "$NR/dev"; note /dev
for n in null zero full random urandom tty; do if [ -e "/dev/$n" ]; then : > "$NR/dev/$n"; mount --bind "/dev/$n" "$NR/dev/$n"; note "/dev/$n"; fi; done
ln -s /proc/self/fd "$NR/dev/fd"; ln -s /proc/self/fd/0 "$NR/dev/stdin"; ln -s /proc/self/fd/1 "$NR/dev/stdout"; ln -s /proc/self/fd/2 "$NR/dev/stderr"
mount -t proc -o nosuid,nodev,noexec proc "$NR/proc"; note /proc
mount -t tmpfs -o "size=\${tmpmb}m,mode=1777,nosuid,nodev" tmpfs "$NR/tmp"; note /tmp
OLDIFS="$IFS"; IFS='
'
for p in $RO; do [ -n "$p" ] && bind_ro "$p"; done
for p in $RW; do [ -n "$p" ] && bind_rw "$p"; done
IFS="$OLDIFS"
printf '%s' "$SECCOMP" > "$NR/.seccomp.py"; chmod 0644 "$NR/.seccomp.py"
printf '%s' "$PROBE" > "$NR/.probe.py"; chmod 0644 "$NR/.probe.py"
cd "$NR"
mount -o remount,ro "$NR"
pivot_root . .old
cd /
umount -l /.old
mount -o remount,rw /; rmdir /.old; mount -o remount,ro /
export PATH=/usr/local/bin:/usr/bin:/bin
setpriv --reuid="$uid" --regid="$gid" --clear-groups --no-new-privs --inh-caps=-all --bounding-set=-all -- python3 -I /.seccomp.py -- /bin/sh -c "$CHECK" sh || { echo "ISOLATION_SELFCHECK_FAILED" >&2; exit 97; }
exec timeout -s KILL "$tsec" prlimit --nproc="$nproc" --nofile="$nofile" --fsize="$fsize" --cpu="$cpu" --core=0 -- setpriv --reuid="$uid" --regid="$gid" --clear-groups --no-new-privs --inh-caps=-all --bounding-set=-all -- python3 -I /.seccomp.py -- "$@"`;

// argv of one sandboxed unprivileged step. `rw`/`ro` are the ONLY host paths that exist inside (same absolute paths); `net: 'private'` adds an empty network namespace.
function sandboxArgv(cfg, argv, { net, dns = false, rw = [], ro = [], limits, timeoutS = 7200 } = {}) {
  if (dns && net === 'private') throw new Error('dns needs the host network (it is only for the prefetch step)');
  const u = cfg.unpriv; const l = limits;
  for (const p of [...rw, ...ro]) if (typeof p !== 'string' || !path.isAbsolute(p) || /[\n\0]/.test(p)) throw new Error(`bind path invalid: ${p}`);
  return ['/usr/bin/unshare', '--mount', '--pid', '--fork', '--kill-child', ...(net === 'private' ? ['--net'] : []), '--', ...closeFdsArgv(['/bin/sh', '-c', ISOLATE_SH, 'sh',
    path.join(cfg.work_root, '.newroot'), String(u.uid), String(u.gid), String(l.nproc), String(l.nofile), String(l.fsize_bytes), String(l.cpu_s), String(l.tmp_mb || 1024), String(timeoutS), rw.join('\n'), ro.join('\n'), ISOLATION_CHECK, SECCOMP_PY, PROBE_PY, dns ? 'yes' : 'no', ...argv])];
}
module.exports = { ISOLATE_SH, ISOLATION_CHECK, SECCOMP_PY, PROBE_PY, CLOSE_FDS_PY, closeFdsArgv, sandboxArgv };
