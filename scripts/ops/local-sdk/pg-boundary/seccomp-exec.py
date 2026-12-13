"""Installs a seccomp-bpf filter (no libseccomp, ctypes only) and execs the command: python3 -I seccomp-exec.py -- <cmd> [args...].
Runs as the UNPRIVILEGED uid after no_new_privs, inside the minimal root of the pg boundary. Denied with EPERM: AF_VSOCK and every socket family except UNIX, INET, INET6 and
NETLINK; ptrace, mount and the new mount API, umount2, pivot_root, chroot, unshare, setns, keyctl family, bpf, perf_event_open, userfaultfd, open_by_handle_at, kexec_*, *_module,
reboot, swapon/swapoff, process_vm_*. An unknown architecture or a failure to install the filter aborts the step (fail closed)."""
import ctypes, os, platform, struct, sys

M = platform.machine()
if M == 'x86_64':
    AUDIT = 0xC000003E
    NR = dict(socket=41, ptrace=101, mount=165, umount2=166, pivot_root=155, chroot=161, reboot=169, swapon=167, swapoff=168, kexec_load=246, init_module=175, delete_module=176, finit_module=313,
              keyctl=250, add_key=248, request_key=249, bpf=321, perf_event_open=298, userfaultfd=323, open_by_handle_at=304, unshare=272, setns=308, process_vm_readv=310, process_vm_writev=311,
              kexec_file_load=320, mount_setattr=442, move_mount=429, open_tree=428, fsopen=430, fsconfig=431, fsmount=432, fspick=433)
elif M in ('aarch64', 'arm64'):
    AUDIT = 0xC00000B7
    NR = dict(socket=198, ptrace=117, mount=40, umount2=39, pivot_root=41, chroot=51, reboot=142, swapon=224, swapoff=225, kexec_load=104, init_module=105, delete_module=106, finit_module=273,
              keyctl=219, add_key=217, request_key=218, bpf=280, perf_event_open=241, userfaultfd=282, open_by_handle_at=265, unshare=97, setns=268, process_vm_readv=270, process_vm_writev=271,
              kexec_file_load=294, mount_setattr=442, move_mount=429, open_tree=428, fsopen=430, fsconfig=431, fsmount=432, fspick=433)
else:
    sys.exit('seccomp: unsupported architecture ' + M)
EPERM = 1
RET_ERRNO = 0x00050000 | EPERM
RET_ALLOW = 0x7fff0000
RET_KILL = 0x80000000
FAMILIES = (1, 2, 10, 16)      # AF_UNIX, AF_INET, AF_INET6, AF_NETLINK

def ins(code, jt, jf, k): return struct.pack('HBBI', code, jt, jf, k)
prog = [ins(0x20, 0, 0, 4), ins(0x15, 1, 0, AUDIT), ins(0x06, 0, 0, RET_KILL), ins(0x20, 0, 0, 0)]    # load arch, check, load syscall number
for name, nr in NR.items():
    if name == 'socket': continue
    prog += [ins(0x15, 0, 1, nr), ins(0x06, 0, 0, RET_ERRNO)]
# socket(domain, ...): only the listed families
# jump offsets: a matching family lands on the ALLOW return that follows the block
fam_block = [ins(0x20, 0, 0, 16)]
for i, fam in enumerate(FAMILIES):
    fam_block.append(ins(0x15, (len(FAMILIES) - i - 1) + 1, 0, fam))   # jt: skip the remaining family tests and the ERRNO return
fam_block.append(ins(0x06, 0, 0, RET_ERRNO))
prog += [ins(0x15, 0, len(fam_block), NR['socket'])] + fam_block
prog += [ins(0x06, 0, 0, RET_ALLOW)]
raw = b''.join(prog)
n = len(prog)
libc = ctypes.CDLL(None, use_errno=True)
class Fprog(ctypes.Structure):
    _fields_ = [('len', ctypes.c_ushort), ('filter', ctypes.c_void_p)]
buf = ctypes.create_string_buffer(raw, len(raw))
fp = Fprog(n, ctypes.cast(buf, ctypes.c_void_p))
if libc.prctl(38, 1, 0, 0, 0) != 0: sys.exit('seccomp: no_new_privs failed')
if libc.prctl(22, 2, ctypes.byref(fp)) != 0: sys.exit('seccomp: installing the filter failed (errno %d)' % ctypes.get_errno())
args = sys.argv[1:]
if args and args[0] == '--': args = args[1:]
if not args: sys.exit('seccomp: no command')
os.execvp(args[0], args)
