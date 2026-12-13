"""In-sandbox probe of the seccomp filter and of the inherited descriptors (review R3-M1, R3-L1). Runs as the unprivileged uid UNDER the filter, inside the minimal root.
Prints a JSON object {probe: result}; exit 0 only when EVERY probe has the expected result (EPERM for the denied calls, ENOSYS for clone3, only descriptors 0-2 open)."""
import ctypes, errno, json, os, platform, socket, sys

libc = ctypes.CDLL(None, use_errno=True)
M = platform.machine()
X86 = M == 'x86_64'
N = dict(clone=56 if X86 else 220, socket=41 if X86 else 198, ptrace=101 if X86 else 117, mount=165 if X86 else 40, unshare=272 if X86 else 97, setns=308 if X86 else 268,
         kcmp=312 if X86 else 272, name_to_handle_at=303 if X86 else 264, open_by_handle_at=304 if X86 else 265, process_vm_readv=310 if X86 else 270,
         perf_event_open=298 if X86 else 241, userfaultfd=323 if X86 else 282, bpf=321 if X86 else 280, keyctl=250 if X86 else 219, add_key=248 if X86 else 217,
         socketpair=53 if X86 else 199, io_uring_setup=425, io_uring_enter=426, io_uring_register=427, clone3=435, pidfd_open=434, pidfd_getfd=438, fsopen=430, move_mount=429, open_tree=428, mount_setattr=442, open_tree_attr=467, listmount=458, statmount=457, lsm_get_self_attr=459, lsm_set_self_attr=460, lsm_list_modules=461)

def sc(nr, *a):
    ctypes.set_errno(0)
    r = libc.syscall(ctypes.c_long(nr), *[ctypes.c_long(x) for x in a])
    return 'ok' if r != -1 else errno.errorcode.get(ctypes.get_errno(), str(ctypes.get_errno()))

res = {}
res['socketpair_af_vsock'] = sc(N['socketpair'], 40, 1, 0, 0)
res['socketpair_af_unspec'] = sc(N['socketpair'], 0, 1, 0, 0)
try:
    socket.socket(40, 1, 0); res['socket_af_vsock'] = 'ok'
except OSError as e:
    res['socket_af_vsock'] = errno.errorcode.get(e.errno, str(e.errno))
for name in ('io_uring_setup', 'io_uring_enter', 'io_uring_register', 'ptrace', 'mount', 'unshare', 'setns', 'kcmp', 'name_to_handle_at', 'open_by_handle_at', 'process_vm_readv',
             'perf_event_open', 'userfaultfd', 'bpf', 'keyctl', 'add_key', 'pidfd_open', 'pidfd_getfd', 'fsopen', 'move_mount', 'open_tree', 'mount_setattr', 'open_tree_attr', 'listmount', 'statmount', 'lsm_get_self_attr', 'lsm_set_self_attr', 'lsm_list_modules'):
    res[name] = sc(N[name], 1, 0, 0)
res['clone3'] = sc(N['clone3'], 0, 0)
pid = libc.syscall(ctypes.c_long(N['clone']), ctypes.c_long(0x10000000 | 17), 0, 0, 0, 0)       # clone(CLONE_NEWUSER|SIGCHLD)
if pid == 0: os._exit(0)
if pid > 0:
    os.waitpid(pid, 0); res['clone_newuser'] = 'ok'
else:
    res['clone_newuser'] = errno.errorcode.get(ctypes.get_errno(), '?')
if X86: res['x32_socket'] = sc(0x40000000 + N['socket'], 2, 1, 0)
extra = []
for n in os.listdir('/proc/self/fd'):                     # the descriptor of this listing is already closed again: its link no longer resolves
    try: os.readlink('/proc/self/fd/' + n)
    except OSError: continue
    if int(n) > 2: extra.append(int(n))
res['inherited_fds_above_2'] = extra
bad = {k: v for k, v in res.items() if k not in ('clone3', 'inherited_fds_above_2', 'x32_socket') and v != 'EPERM'}
if res['clone3'] != 'ENOSYS': bad['clone3'] = res['clone3']
if X86 and res['x32_socket'] != 'EPERM': bad['x32_socket'] = res['x32_socket']
if extra: bad['inherited_fds_above_2'] = extra
print(json.dumps(res))
if bad:
    sys.stderr.write('probe: unexpected results ' + json.dumps(bad) + '\n'); sys.exit(4)
