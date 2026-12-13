"""Installs a seccomp-bpf filter (no libseccomp, ctypes only) and execs the command: python3 -I seccomp-exec.py -- <cmd> [args...].
Runs as the UNPRIVILEGED uid after no_new_privs, inside the minimal root of the pg boundary. Filter, in order (review R3-M1):
  1. architecture check: anything but the native audit arch (i386/x32 compat entry on x86_64, 32-bit ARM...) is KILLED;
  2. system call numbers >= 0x40000000 (x32 ABI) fail with EPERM;
  3. io_uring_setup/enter/register: EPERM (io_uring can create sockets, e.g. AF_VSOCK, without the socket system call);
  4. clone with ANY CLONE_NEW* flag: EPERM (user namespace etc.); clone3: ENOSYS (glibc falls back to clone, whose flags are inspectable);
  5. socket() and socketpair(): only AF_UNIX, AF_INET, AF_INET6, AF_NETLINK, everything else (AF_VSOCK...) EPERM;
  6. EPERM: ptrace, mount and the new mount API (mount_setattr move_mount open_tree open_tree_attr listmount statmount fsopen fsconfig fsmount fspick), lsm_get_self_attr/lsm_set_self_attr/lsm_list_modules, umount2, pivot_root, chroot, unshare, setns, pidfd_open, pidfd_getfd,
     process_vm_readv/writev, kcmp, open_by_handle_at, name_to_handle_at, perf_event_open, userfaultfd, bpf, keyctl/add_key/request_key, acct, swapon/swapoff, reboot, kexec_*,
     init_module/finit_module/delete_module.
An unknown architecture or a failure to install the filter aborts the step (fail closed)."""
import ctypes, os, platform, struct, sys

M = platform.machine()
COMMON = dict(io_uring_setup=425, io_uring_enter=426, io_uring_register=427, pidfd_open=434, pidfd_getfd=438, mount_setattr=442, open_tree_attr=467, listmount=458, statmount=457, lsm_get_self_attr=459, lsm_set_self_attr=460, lsm_list_modules=461, move_mount=429, open_tree=428, fsopen=430, fsconfig=431, fsmount=432, fspick=433)
if M == 'x86_64':
    AUDIT = 0xC000003E; NR_CLONE = 56; NR_CLONE3 = 435; NR_SOCKET = 41; NR_SOCKETPAIR = 53
    NR = dict(ptrace=101, mount=165, umount2=166, pivot_root=155, chroot=161, reboot=169, swapon=167, swapoff=168, kexec_load=246, init_module=175, delete_module=176, finit_module=313,
              keyctl=250, add_key=248, request_key=249, bpf=321, perf_event_open=298, userfaultfd=323, open_by_handle_at=304, name_to_handle_at=303, unshare=272, setns=308,
              process_vm_readv=310, process_vm_writev=311, kcmp=312, acct=163, kexec_file_load=320, **COMMON)
elif M in ('aarch64', 'arm64'):
    AUDIT = 0xC00000B7; NR_CLONE = 220; NR_CLONE3 = 435; NR_SOCKET = 198; NR_SOCKETPAIR = 199
    NR = dict(ptrace=117, mount=40, umount2=39, pivot_root=41, chroot=51, reboot=142, swapon=224, swapoff=225, kexec_load=104, init_module=105, delete_module=106, finit_module=273,
              keyctl=219, add_key=217, request_key=218, bpf=280, perf_event_open=241, userfaultfd=282, open_by_handle_at=265, name_to_handle_at=264, unshare=97, setns=268,
              process_vm_readv=270, process_vm_writev=271, kcmp=272, acct=89, kexec_file_load=294, **COMMON)
else:
    sys.exit('seccomp: unsupported architecture ' + M)
EPERM = 1; ENOSYS = 38
RET_ERRNO = 0x00050000 | EPERM
RET_ENOSYS = 0x00050000 | ENOSYS
RET_ALLOW = 0x7fff0000
RET_KILL = 0x80000000
FAMILIES = (1, 2, 10, 16)      # AF_UNIX, AF_INET, AF_INET6, AF_NETLINK
CLONE_NEW_MASK = 0x00020000 | 0x02000000 | 0x04000000 | 0x08000000 | 0x10000000 | 0x20000000 | 0x40000000   # NEWNS NEWCGROUP NEWUTS NEWIPC NEWUSER NEWPID NEWNET

def ins(code, jt, jf, k): return struct.pack('HBBI', code, jt, jf, k)
LD_ARCH, LD_NR, LD_ARG0 = ins(0x20, 0, 0, 4), ins(0x20, 0, 0, 0), ins(0x20, 0, 0, 16)       # seccomp_data: nr @0, arch @4, args @16 (low word of arg0 on little endian)
prog = [LD_ARCH, ins(0x15, 1, 0, AUDIT), ins(0x06, 0, 0, RET_KILL), LD_NR]                    # 1. native architecture only
prog += [ins(0x35, 0, 1, 0x40000000), ins(0x06, 0, 0, RET_ERRNO)]                              # 2. x32 and any other number with bit 30 (jge 0x40000000)
for name, nr in NR.items():                                                                      # 3., 6.
    prog += [ins(0x15, 0, 1, nr), ins(0x06, 0, 0, RET_ERRNO)]
prog += [ins(0x15, 0, 1, NR_CLONE3), ins(0x06, 0, 0, RET_ENOSYS)]                               # 4. clone3 -> ENOSYS
clone_blk = [LD_ARG0, ins(0x54, 0, 0, CLONE_NEW_MASK), ins(0x15, 1, 0, 0), ins(0x06, 0, 0, RET_ERRNO), LD_NR]   # A=flags; A&=mask; jeq 0 -> skip the EPERM; reload the number
prog += [ins(0x15, 0, len(clone_blk), NR_CLONE)] + clone_blk
def family_block(nr):                                                                           # 5. socket(domain,...) / socketpair(domain,...): domain is arg0
    blk = [LD_ARG0]
    for i, fam in enumerate(FAMILIES):
        blk.append(ins(0x15, (len(FAMILIES) - i - 1) + 1, 0, fam))   # a matching family lands on the block's own ALLOW return (after the EPERM return)
    blk += [ins(0x06, 0, 0, RET_ERRNO), ins(0x06, 0, 0, RET_ALLOW)]
    return [ins(0x15, 0, len(blk), nr)] + blk
prog += family_block(NR_SOCKET)
prog += family_block(NR_SOCKETPAIR)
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
